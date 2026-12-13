using BoundaRizz.Core;
using BoundaRizz.Web.Data;
using BoundaRizz.Web.Models;
using BoundaRizz.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BoundaRizz.Web.Controllers;

public class VehiclesController(AppDbContext db, FleetData data, FleetClock clock, ReceiptStore receipts, ICurrentUser current) : AppController
{
    public async Task<IActionResult> Index(VehicleType? type)
    {
        var today = clock.Today;
        var names = await data.DriverNamesAsync();
        var rows = (await data.BooksAsync()).Where(b => type is null || b.Vehicle.Type == type).Select(b =>
        {
            var ledger = Ledger.Build(b, today);
            return new VehicleRow(b.Vehicle, b.DriverOn(today) is int d ? names.GetValueOrDefault(d) : null,
                !b.Inactive.Any(p => p.Covers(today)), ledger.Outstanding(), ledger.Credit(), b.RateOn(today));
        }).ToList();
        ViewData["Type"] = type;
        return View(rows);
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        await LoadDrivers();
        return View("Form", new VehicleInput { BoundaryStartDate = clock.Today });
    }

    [HttpPost]
    public async Task<IActionResult> Create(VehicleInput input)
    {
        await Validate(input);
        if (input.DriverId is int d && !await db.Drivers.AnyAsync(x => x.Id == d && !x.IsArchived))
            ModelState.AddModelError(nameof(input.DriverId), "Choose one of your drivers.");
        if (!ModelState.IsValid) { await LoadDrivers(); return View("Form", input); }

        var vehicle = new Vehicle { PlateNumber = Plate(input.PlateNumber), Type = input.Type, BoundaryStartDate = input.BoundaryStartDate, Notes = input.Notes };
        await using var tx = await db.Database.BeginTransactionAsync();
        db.Vehicles.Add(vehicle);
        if (!await TrySaveAsync(db, "That plate number is already registered.")) { await LoadDrivers(); return View("Form", input); }
        if (input.DailyRate is decimal rate && rate > 0)
            db.BoundarySchedules.Add(new BoundarySchedule
            {
                VehicleId = vehicle.Id, EffectiveFrom = input.BoundaryStartDate,
                Monday = rate, Tuesday = rate, Wednesday = rate, Thursday = rate, Friday = rate, Saturday = rate, Sunday = rate
            });
        if (input.DriverId is int driver)
            db.DriverAssignments.Add(new DriverAssignment { VehicleId = vehicle.Id, DriverId = driver, StartDate = input.BoundaryStartDate });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        Done("Vehicle added.");
        return RedirectToAction(nameof(Details), new { id = vehicle.Id });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var v = await db.Vehicles.FirstOrDefaultAsync(x => x.Id == id);
        if (v is null) return NotFound();
        return View("Form", new VehicleInput { Id = v.Id, PlateNumber = v.PlateNumber, Type = v.Type, BoundaryStartDate = v.BoundaryStartDate, Notes = v.Notes });
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int id, VehicleInput input)
    {
        var v = await db.Vehicles.FirstOrDefaultAsync(x => x.Id == id);
        if (v is null) return NotFound();
        input.Id = id;
        await Validate(input);
        if (!ModelState.IsValid) return View("Form", input);
        (v.PlateNumber, v.Type, v.BoundaryStartDate, v.Notes) = (Plate(input.PlateNumber), input.Type, input.BoundaryStartDate, input.Notes);
        if (!await TrySaveAsync(db, "That plate number is already registered.")) return View("Form", input);
        Done("Vehicle saved.");
        return RedirectToAction(nameof(Details), new { id });
    }

    public async Task<IActionResult> Details(int id)
    {
        var book = await data.BookAsync(id);
        if (book is null) return NotFound();
        var today = clock.Today;
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var maintenance = (await db.MaintenanceRecords.Where(m => m.VehicleId == id).ToListAsync()).OrderByDescending(m => m.Date).ToList();
        var documents = (await db.VehicleDocuments.Where(m => m.VehicleId == id).ToListAsync()).OrderBy(m => m.ExpiryDate).ToList();
        var drivers = (await db.Drivers.Where(d => !d.IsArchived).ToListAsync()).OrderBy(d => d.FullName).ToList();
        return View(new VehicleDetails(book, Ledger.Build(book, today), await data.DriverNamesAsync(), drivers, maintenance, documents, today,
            !book.Inactive.Any(p => p.Covers(today)),
            book.Payments.Where(p => p.PaymentDate >= monthStart && p.PaymentDate <= today).Sum(p => p.Amount),
            maintenance.Where(m => m.Date >= monthStart && m.Date <= today).Sum(m => m.Cost)));
    }

    /// <summary>Active/Inactive is recorded as date ranges so past charges are not rewritten.</summary>
    [HttpPost]
    public async Task<IActionResult> SetStatus(int id, bool active)
    {
        if (!await db.Vehicles.AnyAsync(v => v.Id == id)) return NotFound();
        var today = clock.Today;
        var periods = await db.InactivePeriods.Where(p => p.VehicleId == id).ToListAsync();
        var open = periods.FirstOrDefault(p => p.To is null);
        if (active && open is not null)
        {
            if (open.From >= today) db.InactivePeriods.Remove(open);
            else open.To = today.AddDays(-1);
        }
        else if (!active && open is null)
        {
            var book = (await data.BookAsync(id))!;
            var from = Ledger.Build(book, today).On(today) is { Paid: > 0 } ? today.AddDays(1) : today;
            db.InactivePeriods.Add(new InactivePeriod { VehicleId = id, From = from });
        }
        if (await TrySaveAsync(db, "The status could not be changed.")) Done(active ? "Vehicle set to Active." : "Vehicle set to Inactive. No boundary is charged while inactive.");
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Assigns or replaces the driver. The previous assignment is closed, never deleted.</summary>
    [HttpPost]
    public async Task<IActionResult> Assign(AssignmentInput input)
    {
        var book = await data.BookAsync(input.VehicleId);
        if (book is null) return NotFound();
        if (!await db.Drivers.AnyAsync(d => d.Id == input.DriverId && !d.IsArchived)) Fail("Choose one of your active drivers.");
        else if (input.StartDate.Year is < 2000 or > 2100) Fail("Enter a valid start date.");
        else
        {
            var proposed = book.Assignments.Select(Copy).ToList();
            var open = proposed.FirstOrDefault(a => a.EndDate is null && a.StartDate < input.StartDate);
            if (open is not null) open.EndDate = input.StartDate.AddDays(-1);
            var added = new DriverAssignment { VehicleId = input.VehicleId, DriverId = input.DriverId, StartDate = input.StartDate };
            proposed.Add(added);
            if (AssignmentRules.Validate(book, proposed, clock.Today) is string error) Fail(error);
            else
            {
                if (open is not null)
                    (await db.DriverAssignments.FirstAsync(a => a.Id == open.Id)).EndDate = open.EndDate;
                db.DriverAssignments.Add(added);
                if (await TrySaveAsync(db, "The assignment could not be saved.")) Done("Driver assigned.");
            }
        }
        return RedirectToAction(nameof(Details), new { id = input.VehicleId });
    }

    [HttpGet]
    public async Task<IActionResult> Assignment(int id)
    {
        var a = await db.DriverAssignments.FirstOrDefaultAsync(x => x.Id == id);
        if (a is null) return NotFound();
        await LoadDrivers(includeArchived: true);
        return View(new AssignmentInput { Id = a.Id, VehicleId = a.VehicleId, DriverId = a.DriverId, StartDate = a.StartDate, EndDate = a.EndDate });
    }

    /// <summary>Corrects a history entry, including ending it (driver removal).</summary>
    [HttpPost]
    public async Task<IActionResult> Assignment(int id, AssignmentInput input)
    {
        var row = await db.DriverAssignments.FirstOrDefaultAsync(x => x.Id == id);
        if (row is null) return NotFound();
        (input.Id, input.VehicleId) = (row.Id, row.VehicleId);
        var book = (await data.BookAsync(row.VehicleId))!;
        if (!await db.Drivers.AnyAsync(d => d.Id == input.DriverId)) ModelState.AddModelError(nameof(input.DriverId), "Choose one of your drivers.");
        if (ModelState.IsValid)
        {
            var proposed = book.Assignments.Select(Copy).ToList();
            var edited = proposed.First(a => a.Id == id);
            (edited.DriverId, edited.StartDate, edited.EndDate) = (input.DriverId, input.StartDate, input.EndDate);
            if (AssignmentRules.Validate(book, proposed, clock.Today) is string error) ModelState.AddModelError("", error);
            else
            {
                (row.DriverId, row.StartDate, row.EndDate) = (input.DriverId, input.StartDate, input.EndDate);
                if (await TrySaveAsync(db, "The assignment could not be saved."))
                {
                    Done("Assignment updated.");
                    return RedirectToAction(nameof(Details), new { id = row.VehicleId });
                }
            }
        }
        await LoadDrivers(includeArchived: true);
        return View(input);
    }

    [HttpPost]
    public async Task<IActionResult> DeleteAssignment(int id)
    {
        var row = await db.DriverAssignments.FirstOrDefaultAsync(x => x.Id == id);
        if (row is null) return NotFound();
        var book = (await data.BookAsync(row.VehicleId))!;
        var proposed = book.Assignments.Where(a => a.Id != id).ToList();
        if (AssignmentRules.Validate(book, proposed, clock.Today) is string error) Fail(error);
        else
        {
            db.DriverAssignments.Remove(row);
            if (await TrySaveAsync(db, "The entry could not be removed.")) Done("Assignment entry removed.");
        }
        return RedirectToAction(nameof(Details), new { id = row.VehicleId });
    }

    [HttpPost]
    public async Task<IActionResult> Schedule(ScheduleInput input)
    {
        if (!await db.Vehicles.AnyAsync(v => v.Id == input.VehicleId)) return NotFound();
        if (!ModelState.IsValid || input.EffectiveFrom.Year is < 2000 or > 2100)
        {
            Fail("Rates must be between 0 and 100,000 with a valid effective date.");
            return RedirectToAction(nameof(Details), new { id = input.VehicleId });
        }
        var row = await db.BoundarySchedules.FirstOrDefaultAsync(s => s.VehicleId == input.VehicleId && s.EffectiveFrom == input.EffectiveFrom);
        if (row is null)
            db.BoundarySchedules.Add(row = new BoundarySchedule { VehicleId = input.VehicleId, EffectiveFrom = input.EffectiveFrom });
        var f = input.FlatRate;
        (row.Monday, row.Tuesday, row.Wednesday, row.Thursday, row.Friday, row.Saturday, row.Sunday) =
            (R(f ?? input.Monday), R(f ?? input.Tuesday), R(f ?? input.Wednesday), R(f ?? input.Thursday),
             R(f ?? input.Friday), R(f ?? input.Saturday), R(f ?? input.Sunday));
        if (await TrySaveAsync(db, "The schedule could not be saved.")) Done("Boundary schedule saved.");
        return RedirectToAction(nameof(Details), new { id = input.VehicleId });
    }

    [HttpPost]
    public async Task<IActionResult> DeleteSchedule(int id)
    {
        var row = await db.BoundarySchedules.FirstOrDefaultAsync(x => x.Id == id);
        if (row is null) return NotFound();
        db.BoundarySchedules.Remove(row);
        if (await TrySaveAsync(db, "The schedule could not be removed.")) Done("Schedule removed. Balances were recalculated.");
        return RedirectToAction(nameof(Details), new { id = row.VehicleId });
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id)
    {
        var v = await db.Vehicles.FirstOrDefaultAsync(x => x.Id == id);
        return v is null ? NotFound() : View(v);
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id, string? confirmPlate)
    {
        var v = await db.Vehicles.FirstOrDefaultAsync(x => x.Id == id);
        if (v is null) return NotFound();
        if (!string.Equals(Plate(confirmPlate ?? ""), v.PlateNumber, StringComparison.Ordinal))
        {
            ModelState.AddModelError("", "The plate number does not match.");
            return View(v);
        }
        var maintenance = await db.MaintenanceRecords.Where(x => x.VehicleId == id).ToListAsync();
        var documents = await db.VehicleDocuments.Where(x => x.VehicleId == id).ToListAsync();
        var documentIds = documents.Select(d => d.Id).ToList();
        db.Reminders.RemoveRange(await db.Reminders.Where(r => documentIds.Contains(r.VehicleDocumentId)).ToListAsync());
        db.VehicleDocuments.RemoveRange(documents);
        db.MaintenanceRecords.RemoveRange(maintenance);
        db.BoundaryPayments.RemoveRange(await db.BoundaryPayments.Where(x => x.VehicleId == id).ToListAsync());
        db.DriverAssignments.RemoveRange(await db.DriverAssignments.Where(x => x.VehicleId == id).ToListAsync());
        db.BoundarySchedules.RemoveRange(await db.BoundarySchedules.Where(x => x.VehicleId == id).ToListAsync());
        db.DailyBoundaryRecords.RemoveRange(await db.DailyBoundaryRecords.Where(x => x.VehicleId == id).ToListAsync());
        db.InactivePeriods.RemoveRange(await db.InactivePeriods.Where(x => x.VehicleId == id).ToListAsync());
        db.Vehicles.Remove(v);
        if (!await TrySaveAsync(db, "The vehicle could not be deleted.")) return View(v);
        foreach (var m in maintenance) receipts.Delete(current.Id!, m.ReceiptFile);
        Done("Vehicle and its records deleted.");
        return RedirectToAction(nameof(Index));
    }

    private async Task Validate(VehicleInput input)
    {
        if (input.BoundaryStartDate.Year is < 2000 or > 2100 || input.BoundaryStartDate < clock.Today.AddYears(-5))
            ModelState.AddModelError(nameof(input.BoundaryStartDate), "Enter a date within the last five years or later.");
        if (!Enum.IsDefined(input.Type)) ModelState.AddModelError(nameof(input.Type), "Choose a vehicle type.");
        var plate = Plate(input.PlateNumber ?? "");
        if (await db.Vehicles.AnyAsync(v => v.PlateNumber == plate && v.Id != input.Id))
            ModelState.AddModelError(nameof(input.PlateNumber), "You already have a vehicle with this plate number.");
    }

    private async Task LoadDrivers(bool includeArchived = false) =>
        ViewData["Drivers"] = Options((await db.Drivers.Where(d => includeArchived || !d.IsArchived).ToListAsync())
            .OrderBy(d => d.FullName).Select(d => (d.Id, d.FullName)));

    private static string Plate(string s) => string.Join(' ', s.ToUpperInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    private static decimal R(decimal d) => Math.Round(d, 2);
    private static DriverAssignment Copy(DriverAssignment a) => new()
    { Id = a.Id, OwnerId = a.OwnerId, VehicleId = a.VehicleId, DriverId = a.DriverId, StartDate = a.StartDate, EndDate = a.EndDate };
}
