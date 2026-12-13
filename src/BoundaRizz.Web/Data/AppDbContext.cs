using BoundaRizz.Core;
using BoundaRizz.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace BoundaRizz.Web.Data;

public class ApplicationUser : IdentityUser
{
    public string FleetName { get; set; } = "";
}

public class AppDbContext(DbContextOptions<AppDbContext> options, ICurrentUser user)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Vehicle> Vehicles => Set<Vehicle>();
    public DbSet<Driver> Drivers => Set<Driver>();
    public DbSet<DriverAssignment> DriverAssignments => Set<DriverAssignment>();
    public DbSet<BoundarySchedule> BoundarySchedules => Set<BoundarySchedule>();
    public DbSet<DailyBoundaryRecord> DailyBoundaryRecords => Set<DailyBoundaryRecord>();
    public DbSet<InactivePeriod> InactivePeriods => Set<InactivePeriod>();
    public DbSet<BoundaryPayment> BoundaryPayments => Set<BoundaryPayment>();
    public DbSet<MaintenanceRecord> MaintenanceRecords => Set<MaintenanceRecord>();
    public DbSet<VehicleDocument> VehicleDocuments => Set<VehicleDocument>();
    public DbSet<Reminder> Reminders => Set<Reminder>();

    /// <summary>Read by the query filters on every query. Null (no signed-in user) matches nothing.</summary>
    public string? CurrentUserId => user.Id;

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        b.Properties<decimal>().HavePrecision(18, 2);
        b.Properties<string>().HaveMaxLength(450);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        Own<Vehicle>(b);
        Own<Driver>(b);
        Own<DriverAssignment>(b);
        Own<BoundarySchedule>(b);
        Own<DailyBoundaryRecord>(b);
        Own<InactivePeriod>(b);
        Own<BoundaryPayment>(b);
        Own<MaintenanceRecord>(b);
        Own<VehicleDocument>(b);
        Own<Reminder>(b);

        // Restrict everywhere: SQL Server rejects multiple cascade paths, and history must not vanish silently.
        Child<DriverAssignment>(b);
        Child<BoundarySchedule>(b);
        Child<DailyBoundaryRecord>(b);
        Child<InactivePeriod>(b);
        Child<BoundaryPayment>(b);
        Child<MaintenanceRecord>(b);
        Child<VehicleDocument>(b);
        b.Entity<DriverAssignment>().HasOne<Driver>().WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<BoundaryPayment>().HasOne<Driver>().WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Reminder>().HasOne<VehicleDocument>().WithMany().HasForeignKey(x => x.VehicleDocumentId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<Vehicle>().Property(x => x.PlateNumber).HasMaxLength(20);
        b.Entity<Vehicle>().HasIndex(x => new { x.OwnerId, x.PlateNumber }).IsUnique();
        b.Entity<DriverAssignment>().HasIndex(x => new { x.VehicleId, x.StartDate }).IsUnique();
        b.Entity<BoundarySchedule>().HasIndex(x => new { x.VehicleId, x.EffectiveFrom }).IsUnique();
        b.Entity<DailyBoundaryRecord>().HasIndex(x => new { x.VehicleId, x.Date }).IsUnique();
        b.Entity<BoundaryPayment>().HasIndex(x => new { x.OwnerId, x.ClientToken }).IsUnique();
        b.Entity<BoundaryPayment>().ToTable(t => t.HasCheckConstraint("CK_Payment_Amount", "[Amount] > 0"));
        b.Entity<MaintenanceRecord>().ToTable(t => t.HasCheckConstraint("CK_Maintenance_Cost", "[Cost] >= 0"));
        b.Entity<Reminder>().HasIndex(x => new { x.VehicleDocumentId, x.DueDate, x.Stage }).IsUnique();
    }

    private void Own<T>(ModelBuilder b) where T : Owned
    {
        b.Entity<T>().HasQueryFilter(x => x.OwnerId == CurrentUserId);
        b.Entity<T>().HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
    }

    private static void Child<T>(ModelBuilder b) where T : Owned
    {
        var property = typeof(T).GetProperty("VehicleId")!.Name;
        b.Entity<T>().HasOne<Vehicle>().WithMany().HasForeignKey(property).OnDelete(DeleteBehavior.Restrict);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        Guard();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        Guard();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    /// <summary>Second line of defence behind the query filters: stamp and verify ownership on writes.</summary>
    private void Guard()
    {
        foreach (var entry in ChangeTracker.Entries<IOwned>())
        {
            if (entry.State is EntityState.Unchanged or EntityState.Detached) continue;
            if (entry.State == EntityState.Added && string.IsNullOrEmpty(entry.Entity.OwnerId))
                entry.Entity.OwnerId = CurrentUserId ?? throw new InvalidOperationException("No owner for new record.");
            if (CurrentUserId is not null && entry.Entity.OwnerId != CurrentUserId)
                throw new UnauthorizedAccessException("Record belongs to another account.");
        }
    }
}
