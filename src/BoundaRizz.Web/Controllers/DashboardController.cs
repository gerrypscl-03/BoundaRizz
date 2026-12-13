using BoundaRizz.Core;
using BoundaRizz.Web.Data;
using BoundaRizz.Web.Models;
using BoundaRizz.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BoundaRizz.Web.Controllers;

public class DashboardController(AppDbContext db, FleetData data, FleetClock clock, ReminderService reminders,
    ICurrentUser current, UserManager<ApplicationUser> users) : AppController
{
    public async Task<IActionResult> Index(int? year, int? month)
    {
        var today = clock.Today;
        await reminders.GenerateAsync(current.Id);
        var books = await data.BooksAsync();
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var maintenance = await db.MaintenanceRecords.ToListAsync();
        var report = Reporting.Build(new ReportFilter(today.Year, today.Month), today, books,
            maintenance, new Dictionary<int, string>()).Total;
        var ledgers = books.Select(b => Ledger.Build(b, today)).ToList();

        var plates = books.ToDictionary(b => b.Vehicle.Id, b => b.Vehicle.PlateNumber);
        var deadlines = (await db.VehicleDocuments.ToListAsync())
            .Select(d => new Deadline(d, plates.GetValueOrDefault(d.VehicleId, ""), d.ExpiryDate.DayNumber - today.DayNumber))
            .Where(d => d.Days <= ReminderRules.SoonDays).OrderBy(d => d.Days).ToList();
        var unread = await db.Reminders.CountAsync(r => r.ReadAtUtc == null);

        var shown = CalendarBuilder.Parse(year, month, monthStart);
        return View(new DashboardModel(
            (await users.GetUserAsync(User))?.FleetName ?? "My fleet",
            books.Count,
            books.Count(b => !b.Inactive.Any(p => p.Covers(today))),
            ledgers.Sum(l => l.On(today)?.Expected ?? 0),
            books.Sum(b => b.Payments.Where(p => p.PaymentDate == today).Sum(p => p.Amount)),
            report.Expected, report.Collected, report.Maintenance, report.Outstanding,
            CalendarBuilder.Build(books, shown, today), deadlines, unread) { Analytics = AnalyticsBuilder.Build(books, maintenance, today) });
    }
}
