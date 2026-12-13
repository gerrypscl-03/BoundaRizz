using BoundaRizz.Core;
using BoundaRizz.Web.Data;
using BoundaRizz.Web.Models;
using BoundaRizz.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BoundaRizz.Web.Controllers;

public class RemindersController(AppDbContext db, FleetClock clock, ReminderService reminders, ICurrentUser current) : AppController
{
    public async Task<IActionResult> Index()
    {
        await reminders.GenerateAsync(current.Id);
        var today = clock.Today;
        var plates = (await db.Vehicles.ToListAsync()).ToDictionary(v => v.Id, v => v.PlateNumber);
        var documents = await db.VehicleDocuments.ToListAsync();
        var byId = documents.ToDictionary(d => d.Id);
        var unread = (await db.Reminders.Where(r => r.ReadAtUtc == null).ToListAsync())
            .Where(r => byId.ContainsKey(r.VehicleDocumentId))
            .OrderByDescending(r => r.CreatedAtUtc)
            .Select(r => new Notice(r, byId[r.VehicleDocumentId], plates.GetValueOrDefault(byId[r.VehicleDocumentId].VehicleId, ""))).ToList();
        var rows = documents.Select(d => new Deadline(d, plates.GetValueOrDefault(d.VehicleId, ""), d.ExpiryDate.DayNumber - today.DayNumber))
            .OrderBy(d => d.Days).ToList();
        return View(new RemindersPage(rows, unread));
    }

    [HttpPost]
    public async Task<IActionResult> MarkRead(int? id)
    {
        foreach (var r in await db.Reminders.Where(r => r.ReadAtUtc == null && (id == null || r.Id == id)).ToListAsync())
            r.ReadAtUtc = DateTime.UtcNow;
        await TrySaveAsync(db, "The notification could not be updated.");
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Create(int? vehicleId) =>
        await Form(new DocumentInput { VehicleId = vehicleId ?? 0, ExpiryDate = clock.Today.AddYears(1) });

    [HttpPost]
    public async Task<IActionResult> Create(DocumentInput input) => await Save(input, new VehicleDocument());

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var d = await db.VehicleDocuments.FirstOrDefaultAsync(x => x.Id == id);
        return d is null ? NotFound() : await Form(new DocumentInput
        { Id = d.Id, VehicleId = d.VehicleId, Type = d.Type, ExpiryDate = d.ExpiryDate, ReferenceNumber = d.ReferenceNumber, Notes = d.Notes });
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int id, DocumentInput input)
    {
        var d = await db.VehicleDocuments.FirstOrDefaultAsync(x => x.Id == id);
        if (d is null) return NotFound();
        input.Id = id;
        return await Save(input, d);
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        var d = await db.VehicleDocuments.FirstOrDefaultAsync(x => x.Id == id);
        if (d is null) return NotFound();
        db.Reminders.RemoveRange(await db.Reminders.Where(r => r.VehicleDocumentId == id).ToListAsync());
        db.VehicleDocuments.Remove(d);
        if (await TrySaveAsync(db, "The record could not be deleted.")) Done("Document deadline deleted.");
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> Save(DocumentInput input, VehicleDocument document)
    {
        if (!await db.Vehicles.AnyAsync(v => v.Id == input.VehicleId)) ModelState.AddModelError(nameof(input.VehicleId), "Choose one of your vehicles.");
        if (input.ExpiryDate.Year is < 2000 or > 2100) ModelState.AddModelError(nameof(input.ExpiryDate), "Enter a valid date.");
        if (!Enum.IsDefined(input.Type)) ModelState.AddModelError(nameof(input.Type), "Choose a type.");
        if (!ModelState.IsValid) return await Form(input);
        // Renewing (a new date) clears notifications about the old one.
        if (document.Id != 0 && document.ExpiryDate != input.ExpiryDate)
            db.Reminders.RemoveRange(await db.Reminders.Where(r => r.VehicleDocumentId == document.Id).ToListAsync());
        (document.VehicleId, document.Type, document.ExpiryDate, document.ReferenceNumber, document.Notes) =
            (input.VehicleId, input.Type, input.ExpiryDate, input.ReferenceNumber, input.Notes);
        if (document.Id == 0) db.VehicleDocuments.Add(document);
        if (!await TrySaveAsync(db, "The deadline could not be saved.")) return await Form(input);
        await reminders.GenerateAsync(current.Id);
        Done("Deadline saved.");
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> Form(DocumentInput input)
    {
        ViewData["Vehicles"] = Options((await db.Vehicles.ToListAsync()).OrderBy(v => v.PlateNumber).Select(v => (v.Id, v.PlateNumber)));
        return View("Form", input);
    }
}
