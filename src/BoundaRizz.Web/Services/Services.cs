using System.Security.Claims;
using BoundaRizz.Core;
using BoundaRizz.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace BoundaRizz.Web.Services;

public interface ICurrentUser { string? Id { get; } }

public class CurrentUser(IHttpContextAccessor http) : ICurrentUser
{
    public string? Id => http.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
}

/// <summary>"Today" in the operator's time zone, not the server's.</summary>
public class FleetClock(IConfiguration config)
{
    private readonly TimeZoneInfo _zone = TimeZoneInfo.FindSystemTimeZoneById(config["App:TimeZone"] ?? "Asia/Manila");
    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, _zone));
}

/// <summary>Loads the signed-in user's records into the shape the ledger works on.</summary>
public class FleetData(AppDbContext db)
{
    public async Task<List<VehicleBook>> BooksAsync(int? vehicleId = null)
    {
        var vehicles = await db.Vehicles.Where(x => vehicleId == null || x.Id == vehicleId).ToListAsync();
        var assignments = (await db.DriverAssignments.Where(x => vehicleId == null || x.VehicleId == vehicleId).ToListAsync()).ToLookup(x => x.VehicleId);
        var schedules = (await db.BoundarySchedules.Where(x => vehicleId == null || x.VehicleId == vehicleId).ToListAsync()).ToLookup(x => x.VehicleId);
        var marks = (await db.DailyBoundaryRecords.Where(x => vehicleId == null || x.VehicleId == vehicleId).ToListAsync()).ToLookup(x => x.VehicleId);
        var inactive = (await db.InactivePeriods.Where(x => vehicleId == null || x.VehicleId == vehicleId).ToListAsync()).ToLookup(x => x.VehicleId);
        var payments = (await db.BoundaryPayments.Where(x => vehicleId == null || x.VehicleId == vehicleId).ToListAsync()).ToLookup(x => x.VehicleId);
        return vehicles.OrderBy(v => v.PlateNumber).Select(v => new VehicleBook(v,
            assignments[v.Id].OrderBy(a => a.StartDate).ToList(), schedules[v.Id].OrderBy(s => s.EffectiveFrom).ToList(),
            marks[v.Id].ToList(), inactive[v.Id].OrderBy(p => p.From).ToList(), payments[v.Id].ToList())).ToList();
    }

    public async Task<VehicleBook?> BookAsync(int vehicleId) => (await BooksAsync(vehicleId)).FirstOrDefault();

    public async Task<Dictionary<int, string>> DriverNamesAsync() =>
        (await db.Drivers.ToListAsync()).ToDictionary(d => d.Id, d => d.FullName);
}

public class ReminderService(AppDbContext db, FleetClock clock)
{
    /// <summary>Creates any missing notifications. Safe to run repeatedly. A null owner means all accounts.</summary>
    public async Task GenerateAsync(string? ownerId)
    {
        var today = clock.Today;
        var documents = await db.VehicleDocuments.IgnoreQueryFilters().Where(d => ownerId == null || d.OwnerId == ownerId).ToListAsync();
        var existing = (await db.Reminders.IgnoreQueryFilters().Where(r => ownerId == null || r.OwnerId == ownerId).ToListAsync())
            .Select(r => (r.VehicleDocumentId, r.DueDate, r.Stage)).ToHashSet();
        var added = false;
        foreach (var d in documents)
            if (ReminderRules.StageFor(d.ExpiryDate, today) is ReminderStage stage && !existing.Contains((d.Id, d.ExpiryDate, stage)))
            {
                db.Reminders.Add(new Reminder { OwnerId = d.OwnerId, VehicleDocumentId = d.Id, DueDate = d.ExpiryDate, Stage = stage, CreatedAtUtc = DateTime.UtcNow });
                added = true;
            }
        if (!added) return;
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException) { db.ChangeTracker.Clear(); } // another run inserted the same reminder first
    }
}

/// <summary>Scheduled reminder check: on start-up and then hourly while the site is running.</summary>
public class ReminderWorker(IServiceScopeFactory scopes, ILogger<ReminderWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<ReminderService>().GenerateAsync(null);
            }
            catch (Exception e) { log.LogError(e, "Reminder check failed"); }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}

/// <summary>Receipts are kept outside wwwroot and only served through an authorised action.</summary>
public class ReceiptStore(IWebHostEnvironment env)
{
    private string Folder(string ownerId) => Path.Combine(env.ContentRootPath, "App_Data", "receipts", Path.GetFileName(ownerId));

    public async Task<(string? File, string? Error)> SaveAsync(IFormFile upload, string ownerId)
    {
        var header = new byte[12];
        await using (var s = upload.OpenReadStream()) _ = await s.ReadAtLeastAsync(header, header.Length, false);
        var (ext, error) = ReceiptRules.Check(upload.FileName, upload.Length, header);
        if (ext is null) return (null, error);
        Directory.CreateDirectory(Folder(ownerId));
        var name = $"{Guid.NewGuid():N}{ext}";
        await using var target = File.Create(Path.Combine(Folder(ownerId), name));
        await upload.CopyToAsync(target);
        return (name, null);
    }

    public string? PathOf(string ownerId, string? file)
    {
        if (file is null) return null;
        var path = Path.Combine(Folder(ownerId), Path.GetFileName(file));
        return File.Exists(path) ? path : null;
    }

    public void Delete(string ownerId, string? file)
    {
        if (PathOf(ownerId, file) is string path) File.Delete(path);
    }
}
