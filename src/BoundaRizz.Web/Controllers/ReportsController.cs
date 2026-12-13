using BoundaRizz.Core;
using BoundaRizz.Core.Export;
using BoundaRizz.Web.Data;
using BoundaRizz.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BoundaRizz.Web.Controllers;

public class ReportsController(AppDbContext db, FleetData data, FleetClock clock) : AppController
{
    public async Task<IActionResult> Index(int? year, int? month, int? vehicleId, int? driverId, VehicleType? type)
    {
        var report = await Build(year, month, vehicleId, driverId, type);
        ViewData["Vehicles"] = Options((await db.Vehicles.ToListAsync()).OrderBy(v => v.PlateNumber).Select(v => (v.Id, v.PlateNumber)));
        ViewData["Drivers"] = Options((await data.DriverNamesAsync()).OrderBy(n => n.Value).Select(n => (n.Key, n.Value)));
        return View(report);
    }

    public async Task<IActionResult> Excel(int? year, int? month, int? vehicleId, int? driverId, VehicleType? type)
    {
        var report = await Build(year, month, vehicleId, driverId, type);
        return File(XlsxWriter.Write(report), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"BoundaRizz-{report.From:yyyy-MM}.xlsx");
    }

    public async Task<IActionResult> Pdf(int? year, int? month, int? vehicleId, int? driverId, VehicleType? type)
    {
        var report = await Build(year, month, vehicleId, driverId, type);
        return File(PdfWriter.Write(report), "application/pdf", $"BoundaRizz-{report.From:yyyy-MM}.pdf");
    }

    private async Task<Report> Build(int? year, int? month, int? vehicleId, int? driverId, VehicleType? type)
    {
        var today = clock.Today;
        var from = CalendarBuilder.Parse(year, month, new DateOnly(today.Year, today.Month, 1));
        return Reporting.Build(new ReportFilter(from.Year, from.Month, vehicleId, driverId, type), today,
            await data.BooksAsync(), await db.MaintenanceRecords.ToListAsync(), await data.DriverNamesAsync());
    }
}
