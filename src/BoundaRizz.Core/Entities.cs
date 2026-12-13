using System.ComponentModel.DataAnnotations;

namespace BoundaRizz.Core;

public enum VehicleType { Jeepney, Tricycle, [Display(Name = "UV Express")] UvExpress }
public enum DayMark { RestDay = 1, Maintenance = 2 }
public enum DocumentType
{
    [Display(Name = "LTO registration")] LtoRegistration,
    [Display(Name = "LTFRB franchise")] LtfrbFranchise,
    [Display(Name = "Vehicle insurance")] Insurance,
    [Display(Name = "Preventive maintenance")] PreventiveMaintenance
}
public enum ReminderStage { DueSoon = 1, DueThisWeek = 2, Overdue = 3 }

/// <summary>Every row belonging to a user implements this; the DbContext filters on it.</summary>
public interface IOwned
{
    int Id { get; set; }
    string OwnerId { get; set; }
}

public abstract class Owned : IOwned
{
    public int Id { get; set; }
    public string OwnerId { get; set; } = "";
}

public class Vehicle : Owned
{
    public string PlateNumber { get; set; } = "";
    public VehicleType Type { get; set; }
    /// <summary>First date on which a boundary can be charged.</summary>
    public DateOnly BoundaryStartDate { get; set; }
    public string? Notes { get; set; }
}

public class Driver : Owned
{
    public string FullName { get; set; } = "";
    public string? LicenseNumber { get; set; }
    public string? Phone { get; set; }
    public bool IsArchived { get; set; }
}

/// <summary>Who drove a vehicle from StartDate to EndDate (both inclusive; null = still assigned).</summary>
public class DriverAssignment : Owned
{
    public int VehicleId { get; set; }
    public int DriverId { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public bool Covers(DateOnly d) => d >= StartDate && (EndDate is null || d <= EndDate);
}

/// <summary>A weekly rate table that applies from EffectiveFrom until the next one. 0 = regular rest day.</summary>
public class BoundarySchedule : Owned
{
    public int VehicleId { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public decimal Monday { get; set; }
    public decimal Tuesday { get; set; }
    public decimal Wednesday { get; set; }
    public decimal Thursday { get; set; }
    public decimal Friday { get; set; }
    public decimal Saturday { get; set; }
    public decimal Sunday { get; set; }

    public decimal RateFor(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => Monday,
        DayOfWeek.Tuesday => Tuesday,
        DayOfWeek.Wednesday => Wednesday,
        DayOfWeek.Thursday => Thursday,
        DayOfWeek.Friday => Friday,
        DayOfWeek.Saturday => Saturday,
        _ => Sunday
    };
}

/// <summary>An exception for one vehicle on one date: no boundary is charged.</summary>
public class DailyBoundaryRecord : Owned
{
    public int VehicleId { get; set; }
    public DateOnly Date { get; set; }
    public DayMark Mark { get; set; }
    public string? Note { get; set; }
}

/// <summary>Dates on which a vehicle was Inactive (inclusive; To = null means still inactive).</summary>
public class InactivePeriod : Owned
{
    public int VehicleId { get; set; }
    public DateOnly From { get; set; }
    public DateOnly? To { get; set; }
    public bool Covers(DateOnly d) => d >= From && (To is null || d <= To);
}

/// <summary>Money received. How it is spread over daily charges is calculated by <see cref="Ledger"/>.</summary>
public class BoundaryPayment : Owned
{
    public int VehicleId { get; set; }
    public int DriverId { get; set; }
    public DateOnly PaymentDate { get; set; }
    /// <summary>Optional boundary date to settle first; otherwise the oldest unpaid day is settled first.</summary>
    public DateOnly? ForDate { get; set; }
    public decimal Amount { get; set; }
    public string? Notes { get; set; }
    /// <summary>Unique per form submission so a double click cannot record a payment twice.</summary>
    public Guid ClientToken { get; set; }
}

public class MaintenanceRecord : Owned
{
    public int VehicleId { get; set; }
    public DateOnly Date { get; set; }
    public decimal Cost { get; set; }
    public string Description { get; set; } = "";
    public string? Notes { get; set; }
    public string? ReceiptFile { get; set; }
}

public class VehicleDocument : Owned
{
    public int VehicleId { get; set; }
    public DocumentType Type { get; set; }
    public DateOnly ExpiryDate { get; set; }
    public string? ReferenceNumber { get; set; }
    public string? Notes { get; set; }
}

public class Reminder : Owned
{
    public int VehicleDocumentId { get; set; }
    public DateOnly DueDate { get; set; }
    public ReminderStage Stage { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? ReadAtUtc { get; set; }
}
