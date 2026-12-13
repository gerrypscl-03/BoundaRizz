using BoundaRizz.Core;
using BoundaRizz.Web.Data;
using BoundaRizz.Web.Models;
using BoundaRizz.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BoundaRizz.Web.Controllers;

public class DriversController(AppDbContext db, FleetData data, FleetClock clock) : AppController
{
    public async Task<IActionResult> Index() =>
        View((await db.Drivers.ToListAsync()).OrderBy(d => d.IsArchived).ThenBy(d => d.FullName).ToList());

    [HttpGet] public IActionResult Create() => View("Form", new DriverInput());

    [HttpPost]
    public async Task<IActionResult> Create(DriverInput input)
    {
        if (!ModelState.IsValid) return View("Form", input);
        db.Drivers.Add(new Driver { FullName = input.FullName.Trim(), LicenseNumber = input.LicenseNumber, Phone = input.Phone });
        if (!await TrySaveAsync(db, "The driver could not be saved.")) return View("Form", input);
        Done("Driver added.");
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var d = await db.Drivers.FirstOrDefaultAsync(x => x.Id == id);
        return d is null ? NotFound() : View("Form", new DriverInput { Id = d.Id, FullName = d.FullName, LicenseNumber = d.LicenseNumber, Phone = d.Phone });
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int id, DriverInput input)
    {
        var d = await db.Drivers.FirstOrDefaultAsync(x => x.Id == id);
        if (d is null) return NotFound();
        input.Id = id;
        if (!ModelState.IsValid) return View("Form", input);
        (d.FullName, d.LicenseNumber, d.Phone) = (input.FullName.Trim(), input.LicenseNumber, input.Phone);
        if (!await TrySaveAsync(db, "The driver could not be saved.")) return View("Form", input);
        Done("Driver saved.");
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Details(int id)
    {
        var driver = await db.Drivers.FirstOrDefaultAsync(x => x.Id == id);
        if (driver is null) return NotFound();
        var books = await data.BooksAsync();
        var history = books.SelectMany(b => b.Assignments.Where(a => a.DriverId == id).Select(a => (b.Vehicle.PlateNumber, a)))
            .OrderByDescending(x => x.a.StartDate).ToList();
        var balances = books.Where(b => b.Assignments.Any(a => a.DriverId == id)).Select(b =>
        {
            var l = Ledger.Build(b, clock.Today);
            return (b.Vehicle.PlateNumber, l.Outstanding(id), l.Credit(id));
        }).ToList();
        var payments = books.SelectMany(b => b.Payments.Where(p => p.DriverId == id).Select(p => (b.Vehicle.PlateNumber, p)))
            .OrderByDescending(x => x.p.PaymentDate).ToList();
        return View(new DriverDetails(driver, history, balances, payments));
    }

    [HttpPost]
    public async Task<IActionResult> Archive(int id, bool archived)
    {
        var d = await db.Drivers.FirstOrDefaultAsync(x => x.Id == id);
        if (d is null) return NotFound();
        var today = clock.Today;
        if (archived && await db.DriverAssignments.AnyAsync(a => a.DriverId == id && (a.EndDate == null || a.EndDate >= today)))
            Fail("This driver is still assigned. End the assignment on the vehicle page first.");
        else
        {
            d.IsArchived = archived;
            if (await TrySaveAsync(db, "The driver could not be updated.")) Done(archived ? "Driver archived. History is kept." : "Driver restored.");
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        var d = await db.Drivers.FirstOrDefaultAsync(x => x.Id == id);
        if (d is null) return NotFound();
        if (await db.DriverAssignments.AnyAsync(a => a.DriverId == id) || await db.BoundaryPayments.AnyAsync(p => p.DriverId == id))
            Fail("This driver has history, so it cannot be deleted. Archive the driver instead.");
        else
        {
            db.Drivers.Remove(d);
            if (await TrySaveAsync(db, "The driver could not be deleted.")) Done("Driver deleted.");
        }
        return RedirectToAction(nameof(Index));
    }
}
