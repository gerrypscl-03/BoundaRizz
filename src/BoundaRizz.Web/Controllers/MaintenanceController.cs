using BoundaRizz.Core;
using BoundaRizz.Web.Data;
using BoundaRizz.Web.Models;
using BoundaRizz.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BoundaRizz.Web.Controllers;

public class MaintenanceController(AppDbContext db, FleetData data, FleetClock clock, ReceiptStore receipts, ICurrentUser current) : AppController
{
    public async Task<IActionResult> Index(int? vehicleId)
    {
        var plates = (await db.Vehicles.ToListAsync()).ToDictionary(v => v.Id, v => v.PlateNumber);
        var rows = (await db.MaintenanceRecords.Where(m => vehicleId == null || m.VehicleId == vehicleId).ToListAsync())
            .OrderByDescending(m => m.Date).Select(m => new MaintenanceRow(m, plates.GetValueOrDefault(m.VehicleId, ""))).ToList();
        ViewData["Vehicles"] = Options(plates.OrderBy(p => p.Value).Select(p => (p.Key, p.Value)));
        ViewData["VehicleId"] = vehicleId;
        return View(rows);
    }

    [HttpGet]
    public async Task<IActionResult> Create(int? vehicleId) =>
        await Form(new MaintenanceInput { VehicleId = vehicleId ?? 0, Date = clock.Today });

    [HttpPost, RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> Create(MaintenanceInput input) => await Save(input, new MaintenanceRecord());

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var m = await db.MaintenanceRecords.FirstOrDefaultAsync(x => x.Id == id);
        if (m is null) return NotFound();
        ViewData["HasReceipt"] = m.ReceiptFile is not null;
        return await Form(new MaintenanceInput { Id = m.Id, VehicleId = m.VehicleId, Date = m.Date, Cost = m.Cost, Description = m.Description, Notes = m.Notes });
    }

    [HttpPost, RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> Edit(int id, MaintenanceInput input)
    {
        var m = await db.MaintenanceRecords.FirstOrDefaultAsync(x => x.Id == id);
        if (m is null) return NotFound();
        input.Id = id;
        return await Save(input, m);
    }

    private async Task<IActionResult> Save(MaintenanceInput input, MaintenanceRecord record)
    {
        var book = await data.BookAsync(input.VehicleId);
        if (book is null) ModelState.AddModelError(nameof(input.VehicleId), "Choose one of your vehicles.");
        if (input.Date.Year is < 2000 or > 2100 || input.Date > clock.Today)
            ModelState.AddModelError(nameof(input.Date), "Enter a date that is not in the future.");
        if (input.MarkDay && book is not null && Ledger.Build(book, clock.Today, input.Date).On(input.Date) is { Paid: > 0 })
            ModelState.AddModelError(nameof(input.MarkDay), "Money is already applied to that day, so it cannot become a maintenance day.");
        ViewData["HasReceipt"] = record.ReceiptFile is not null;
        if (!ModelState.IsValid) return await Form(input);

        var oldFile = record.ReceiptFile;
        string? newFile = null;
        if (input.Receipt is not null)
        {
            (newFile, var error) = await receipts.SaveAsync(input.Receipt, current.Id!);
            if (newFile is null)
            {
                ModelState.AddModelError(nameof(input.Receipt), error!);
                return await Form(input);
            }
            record.ReceiptFile = newFile;
        }
        (record.VehicleId, record.Date, record.Cost, record.Description, record.Notes) =
            (input.VehicleId, input.Date, Math.Round(input.Cost, 2), input.Description.Trim(), input.Notes);
        if (record.Id == 0) db.MaintenanceRecords.Add(record);
        if (input.MarkDay && book!.Marks.All(x => x.Date != input.Date))
            db.DailyBoundaryRecords.Add(new DailyBoundaryRecord { VehicleId = input.VehicleId, Date = input.Date, Mark = DayMark.Maintenance, Note = record.Description });

        if (!await TrySaveAsync(db, "The maintenance record could not be saved."))
        {
            receipts.Delete(current.Id!, newFile);
            return await Form(input);
        }
        if (newFile is not null) receipts.Delete(current.Id!, oldFile);
        Done("Maintenance record saved.");
        return RedirectToAction(nameof(Index), new { vehicleId = record.VehicleId });
    }

    public async Task<IActionResult> Receipt(int id)
    {
        var m = await db.MaintenanceRecords.FirstOrDefaultAsync(x => x.Id == id);
        var path = m is null ? null : receipts.PathOf(current.Id!, m.ReceiptFile);
        if (path is null) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        var type = Path.GetExtension(path) switch { ".png" => "image/png", ".webp" => "image/webp", _ => "image/jpeg" };
        return PhysicalFile(path, type);
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        var m = await db.MaintenanceRecords.FirstOrDefaultAsync(x => x.Id == id);
        if (m is null) return NotFound();
        db.MaintenanceRecords.Remove(m);
        if (await TrySaveAsync(db, "The record could not be deleted."))
        {
            receipts.Delete(current.Id!, m.ReceiptFile);
            Done("Maintenance record deleted.");
        }
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> Form(MaintenanceInput input)
    {
        ViewData["Vehicles"] = Options((await db.Vehicles.ToListAsync()).OrderBy(v => v.PlateNumber).Select(v => (v.Id, v.PlateNumber)));
        return View("Form", input);
    }
}
