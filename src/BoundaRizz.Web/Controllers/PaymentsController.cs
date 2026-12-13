using BoundaRizz.Core;
using BoundaRizz.Web.Data;
using BoundaRizz.Web.Models;
using BoundaRizz.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BoundaRizz.Web.Controllers;

public class PaymentsController(AppDbContext db, FleetData data, FleetClock clock) : AppController
{
    public async Task<IActionResult> Index(int? vehicleId, int? driverId, int? year, int? month)
    {
        var today = clock.Today;
        var from = CalendarBuilder.Parse(year, month, new DateOnly(today.Year, today.Month, 1));
        var to = from.AddMonths(1).AddDays(-1);
        var books = await data.BooksAsync();
        var names = await data.DriverNamesAsync();
        var rows = books.Where(b => vehicleId is null || b.Vehicle.Id == vehicleId).SelectMany(b =>
        {
            var applied = Ledger.Build(b, today).Allocations.ToLookup(a => a.PaymentId, a => a.Amount);
            return b.Payments.Where(p => p.PaymentDate >= from && p.PaymentDate <= to && (driverId is null || p.DriverId == driverId))
                .Select(p => new PaymentRow(p, b.Vehicle.PlateNumber, names.GetValueOrDefault(p.DriverId, "Unknown"), applied[p.Id].Sum()));
        }).OrderByDescending(r => r.Payment.PaymentDate).ThenByDescending(r => r.Payment.Id).ToList();
        ViewData["Vehicles"] = Options(books.Select(b => (b.Vehicle.Id, b.Vehicle.PlateNumber)));
        ViewData["Drivers"] = Options(names.OrderBy(n => n.Value).Select(n => (n.Key, n.Value)));
        ViewData["VehicleId"] = vehicleId;
        ViewData["DriverId"] = driverId;
        ViewData["Month"] = from;
        return View(rows);
    }

    [HttpGet]
    public async Task<IActionResult> Create(int? vehicleId, DateOnly? forDate)
    {
        var input = new PaymentInput { VehicleId = vehicleId ?? 0, ForDate = forDate, PaymentDate = clock.Today, ClientToken = Guid.NewGuid() };
        if (vehicleId is int id && forDate is DateOnly date && await data.BookAsync(id) is { } book
            && Ledger.Build(book, clock.Today, date).On(date) is { Balance: > 0 } day)
            (input.Amount, input.DriverId) = (day.Balance, day.DriverId);
        await LoadLists();
        return View("Form", input);
    }

    [HttpPost]
    public async Task<IActionResult> Create(PaymentInput input)
    {
        // A repeated submit of the same form is acknowledged without recording the money again.
        if (await db.BoundaryPayments.AnyAsync(p => p.ClientToken == input.ClientToken))
        {
            Done("That payment was already recorded.");
            return RedirectToAction(nameof(Index));
        }
        var payment = new BoundaryPayment { ClientToken = input.ClientToken == Guid.Empty ? Guid.NewGuid() : input.ClientToken };
        if (!await Apply(input, payment)) return await Form(input);
        db.BoundaryPayments.Add(payment);
        if (!await TrySaveAsync(db, "The payment was not saved. Check the payments list before trying again.")) return await Form(input);
        Done($"Payment of PHP {payment.Amount:N2} recorded.");
        return RedirectToAction(nameof(Index), new { vehicleId = payment.VehicleId, year = payment.PaymentDate.Year, month = payment.PaymentDate.Month });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var p = await db.BoundaryPayments.FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        return await Form(new PaymentInput
        {
            Id = p.Id, VehicleId = p.VehicleId, DriverId = p.DriverId, PaymentDate = p.PaymentDate,
            ForDate = p.ForDate, Amount = p.Amount, Notes = p.Notes, ClientToken = p.ClientToken
        });
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int id, PaymentInput input)
    {
        var p = await db.BoundaryPayments.FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        input.Id = id;
        if (!await Apply(input, p)) return await Form(input);
        if (!await TrySaveAsync(db, "The payment could not be saved.")) return await Form(input);
        Done("Payment updated. Balances were recalculated.");
        return RedirectToAction(nameof(Index), new { vehicleId = p.VehicleId, year = p.PaymentDate.Year, month = p.PaymentDate.Month });
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        var p = await db.BoundaryPayments.FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        db.BoundaryPayments.Remove(p);
        if (await TrySaveAsync(db, "The payment could not be deleted.")) Done("Payment deleted. Balances were recalculated.");
        return RedirectToAction(nameof(Index), new { year = p.PaymentDate.Year, month = p.PaymentDate.Month });
    }

    /// <summary>Validates the form against the ledger and, only if valid, copies it onto the entity.</summary>
    private async Task<bool> Apply(PaymentInput input, BoundaryPayment target)
    {
        if (!ModelState.IsValid) return false;
        var today = clock.Today;
        var book = await data.BookAsync(input.VehicleId);
        if (book is null) return Error(nameof(input.VehicleId), "Choose one of your vehicles.");
        if (decimal.Round(input.Amount, 2) != input.Amount) return Error(nameof(input.Amount), "Use at most two decimal places.");
        if (input.PaymentDate > today || input.PaymentDate < book.Vehicle.BoundaryStartDate.AddYears(-1))
            return Error(nameof(input.PaymentDate), "The received date cannot be in the future or long before the vehicle started.");
        if (input.ForDate > today.AddDays(60)) return Error(nameof(input.ForDate), "Advance payments can be at most 60 days ahead.");

        var driver = input.DriverId ?? book.DriverOn(input.ForDate ?? input.PaymentDate);
        if (driver is null) return Error(nameof(input.DriverId), "No driver was assigned on that date. Choose who paid.");
        if (book.Assignments.All(a => a.DriverId != driver))
            return Error(nameof(input.DriverId), "That driver has never been assigned to this vehicle.");

        if (input.ForDate is DateOnly date)
        {
            var others = book with { Payments = book.Payments.Where(p => p.Id != target.Id || target.Id == 0).ToList() };
            var day = Ledger.Build(others, today, date).On(date);
            if (day is null || day.Expected <= 0) return Error(nameof(input.ForDate), "No boundary is due on that date.");
            if (day.DriverId != driver) return Error(nameof(input.ForDate), "That date belongs to a different driver.");
            // Keeping an existing payment on its own date is always allowed (it has priority there).
            var unchanged = target.Id != 0 && target.ForDate == date && target.VehicleId == input.VehicleId && target.DriverId == driver;
            if (day.Balance <= 0 && !unchanged) return Error(nameof(input.ForDate), "That day is already fully paid. Leave the boundary date blank to apply this money to other days.");
        }

        (target.VehicleId, target.DriverId, target.PaymentDate, target.ForDate, target.Amount, target.Notes) =
            (input.VehicleId, driver.Value, input.PaymentDate, input.ForDate, input.Amount, input.Notes);
        return true;

        bool Error(string field, string message)
        {
            ModelState.AddModelError(field, message);
            return false;
        }
    }

    private async Task<IActionResult> Form(PaymentInput input)
    {
        await LoadLists();
        return View("Form", input);
    }

    private async Task LoadLists()
    {
        ViewData["Vehicles"] = Options((await db.Vehicles.ToListAsync()).OrderBy(v => v.PlateNumber).Select(v => (v.Id, v.PlateNumber)));
        ViewData["Drivers"] = Options((await data.DriverNamesAsync()).OrderBy(n => n.Value).Select(n => (n.Key, n.Value)));
    }
}
