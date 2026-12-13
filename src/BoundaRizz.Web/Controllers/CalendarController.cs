using BoundaRizz.Core;
using BoundaRizz.Web.Data;
using BoundaRizz.Web.Models;
using BoundaRizz.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BoundaRizz.Web.Controllers;

public class CalendarController(AppDbContext db, FleetData data, FleetClock clock) : AppController
{
    public async Task<IActionResult> Index(int? year, int? month)
    {
        var today = clock.Today;
        var shown = CalendarBuilder.Parse(year, month, new DateOnly(today.Year, today.Month, 1));
        return View(CalendarBuilder.Build(await data.BooksAsync(), shown, today));
    }

    public async Task<IActionResult> Day(DateOnly date)
    {
        if (date.Year is < 2000 or > 2100) return NotFound();
        var today = clock.Today;
        var books = await data.BooksAsync();
        var names = await data.DriverNamesAsync();
        var rows = books.Select(b =>
        {
            var ledger = Ledger.Build(b, today, date);
            var charge = ledger.On(date);
            var driverId = b.DriverOn(date);
            var carried = ledger.Days.Where(d => d.DriverId == driverId && d.Date < date && d.Date <= today).Sum(d => d.Balance);
            var mark = b.Marks.FirstOrDefault(m => m.Date == date);
            return new DayRow(b.Vehicle, driverId is int id ? names.GetValueOrDefault(id) : null, charge,
                charge?.State ?? DayState.NoCharge, carried, mark is not null, mark?.Note);
        }).ToList();
        var model = new DayDetail(date, today, rows,
            books.Sum(b => b.Payments.Where(p => p.PaymentDate == date).Sum(p => p.Amount)));
        return View(model);
    }

    /// <summary>Marks a date as rest or maintenance for one vehicle (or all), or clears the mark.</summary>
    [HttpPost]
    public async Task<IActionResult> Mark(DateOnly date, int? vehicleId, DayMark? mark, string? note)
    {
        if (date.Year is < 2000 or > 2100 || (mark is not null && !Enum.IsDefined(mark.Value))) return BadRequest();
        var today = clock.Today;
        var books = await data.BooksAsync(vehicleId);
        if (vehicleId is not null && books.Count == 0) return NotFound();
        var existing = await db.DailyBoundaryRecords.Where(r => r.Date == date).ToListAsync();
        var skipped = new List<string>();
        var changed = 0;
        foreach (var book in books)
        {
            var row = existing.FirstOrDefault(r => r.VehicleId == book.Vehicle.Id);
            if (mark is null)
            {
                if (row is not null) { db.DailyBoundaryRecords.Remove(row); changed++; }
                continue;
            }
            if (Ledger.Build(book, today, date).On(date) is { Paid: > 0 })
            {
                skipped.Add(book.Vehicle.PlateNumber);
                continue;
            }
            if (row is null)
                db.DailyBoundaryRecords.Add(row = new DailyBoundaryRecord { VehicleId = book.Vehicle.Id, Date = date });
            row.Mark = mark.Value;
            row.Note = note is { Length: > 400 } ? note[..400] : note;
            changed++;
        }
        if (await TrySaveAsync(db, "That day was changed at the same time. Please try again."))
        {
            if (changed > 0) Done(mark is null ? "Mark removed; the boundary applies again." : "Day updated.");
            if (skipped.Count > 0)
                Fail($"Not changed for {string.Join(", ", skipped)}: money is already applied to this day.");
        }
        return RedirectToAction(nameof(Day), new { date = date.ToString("yyyy-MM-dd") });
    }
}
