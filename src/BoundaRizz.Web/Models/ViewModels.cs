using System.ComponentModel.DataAnnotations;
using BoundaRizz.Core;

namespace BoundaRizz.Web.Models;

public class RegisterInput
{
    [Required, StringLength(100), Display(Name = "Fleet or business name")] public string FleetName { get; set; } = "";
    [Required, EmailAddress, StringLength(200)] public string Email { get; set; } = "";
    [Required, DataType(DataType.Password), StringLength(100, MinimumLength = 8)] public string Password { get; set; } = "";
    [Required, DataType(DataType.Password), Compare(nameof(Password)), Display(Name = "Confirm password")] public string ConfirmPassword { get; set; } = "";
}

public class LoginInput
{
    [Required, EmailAddress] public string Email { get; set; } = "";
    [Required, DataType(DataType.Password)] public string Password { get; set; } = "";
    [Display(Name = "Keep me signed in")] public bool RememberMe { get; set; }
}

public class ForgotPasswordInput
{
    [Required, EmailAddress] public string Email { get; set; } = "";
}

public class ResetPasswordInput
{
    [Required, EmailAddress] public string Email { get; set; } = "";
    [Required, StringLength(6, MinimumLength = 6), Display(Name = "6-digit code")] public string Code { get; set; } = "";
    [Required, DataType(DataType.Password), StringLength(100, MinimumLength = 8), Display(Name = "New password")] public string Password { get; set; } = "";
    [Required, DataType(DataType.Password), Compare(nameof(Password)), Display(Name = "Confirm new password")] public string ConfirmPassword { get; set; } = "";
}

public class VehicleInput
{
    public int Id { get; set; }
    [Required, StringLength(20), RegularExpression(@"^[A-Za-z0-9 \-]+$", ErrorMessage = "Use letters, numbers, spaces and hyphens."), Display(Name = "Plate number")]
    public string PlateNumber { get; set; } = "";
    public VehicleType Type { get; set; }
    [Display(Name = "Charge boundaries from")] public DateOnly BoundaryStartDate { get; set; }
    [StringLength(400)] public string? Notes { get; set; }
    // Only used when adding a vehicle.
    [Range(0, 100000), Display(Name = "Daily boundary (PHP)")] public decimal? DailyRate { get; set; }
    [Display(Name = "Assigned driver")] public int? DriverId { get; set; }
}

public class ScheduleInput
{
    public int VehicleId { get; set; }
    [Display(Name = "Effective from")] public DateOnly EffectiveFrom { get; set; }
    [Range(0, 100000), Display(Name = "Same rate every day")] public decimal? FlatRate { get; set; }
    [Range(0, 100000)] public decimal Monday { get; set; }
    [Range(0, 100000)] public decimal Tuesday { get; set; }
    [Range(0, 100000)] public decimal Wednesday { get; set; }
    [Range(0, 100000)] public decimal Thursday { get; set; }
    [Range(0, 100000)] public decimal Friday { get; set; }
    [Range(0, 100000)] public decimal Saturday { get; set; }
    [Range(0, 100000)] public decimal Sunday { get; set; }
}

public class DriverInput
{
    public int Id { get; set; }
    [Required, StringLength(120), Display(Name = "Full name")] public string FullName { get; set; } = "";
    [StringLength(40), Display(Name = "License number")] public string? LicenseNumber { get; set; }
    [StringLength(30), Phone] public string? Phone { get; set; }
}

public class AssignmentInput
{
    public int Id { get; set; }
    public int VehicleId { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Choose a driver."), Display(Name = "Driver")] public int DriverId { get; set; }
    [Display(Name = "From")] public DateOnly StartDate { get; set; }
    [Display(Name = "To (blank = current)")] public DateOnly? EndDate { get; set; }
}

public class PaymentInput
{
    public int Id { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Choose a vehicle."), Display(Name = "Vehicle")] public int VehicleId { get; set; }
    [Display(Name = "Paid by")] public int? DriverId { get; set; }
    [Display(Name = "Date received")] public DateOnly PaymentDate { get; set; }
    [Display(Name = "Boundary date (optional)")] public DateOnly? ForDate { get; set; }
    [Range(0.01, 1000000), Display(Name = "Amount (PHP)")] public decimal Amount { get; set; }
    [StringLength(400)] public string? Notes { get; set; }
    public Guid ClientToken { get; set; }
}

public class MaintenanceInput
{
    public int Id { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Choose a vehicle."), Display(Name = "Vehicle")] public int VehicleId { get; set; }
    public DateOnly Date { get; set; }
    [Range(0, 10000000), Display(Name = "Cost (PHP)")] public decimal Cost { get; set; }
    [Required, StringLength(200)] public string Description { get; set; } = "";
    [StringLength(450)] public string? Notes { get; set; }
    [Display(Name = "Receipt photo (JPG, PNG, WEBP, up to 5 MB)")] public IFormFile? Receipt { get; set; }
    [Display(Name = "No boundary that day (maintenance day)")] public bool MarkDay { get; set; }
}

public class DocumentInput
{
    public int Id { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Choose a vehicle."), Display(Name = "Vehicle")] public int VehicleId { get; set; }
    public DocumentType Type { get; set; }
    [Display(Name = "Expiry or due date")] public DateOnly ExpiryDate { get; set; }
    [StringLength(80), Display(Name = "Reference number")] public string? ReferenceNumber { get; set; }
    [StringLength(400)] public string? Notes { get; set; }
}

public record VehicleRow(Vehicle Vehicle, string? Driver, bool Active, decimal Outstanding, decimal Credit, decimal TodayRate);
public record VehicleDetails(VehicleBook Book, LedgerResult Ledger, IReadOnlyDictionary<int, string> Drivers,
    IReadOnlyList<Driver> AvailableDrivers, IReadOnlyList<MaintenanceRecord> Maintenance, IReadOnlyList<VehicleDocument> Documents,
    DateOnly Today, bool Active, decimal MonthCollected, decimal MonthCost);
public record DriverDetails(Driver Driver, IReadOnlyList<(string Plate, DriverAssignment Assignment)> History,
    IReadOnlyList<(string Plate, decimal Outstanding, decimal Credit)> Balances, IReadOnlyList<(string Plate, BoundaryPayment Payment)> Payments);

public record CalendarDay(DateOnly Date, decimal Expected, decimal Paid, decimal Balance, int PaidCount, int Partial, int Unpaid,
    int Upcoming, int Rest, int Maintenance);
public record CalendarMonth(DateOnly Month, DateOnly Today, IReadOnlyList<CalendarDay> Days);

public record DayRow(Vehicle Vehicle, string? Driver, DayCharge? Charge, DayState State, decimal Carried, bool Marked, string? Note);
public record DayDetail(DateOnly Date, DateOnly Today, IReadOnlyList<DayRow> Rows, decimal Received);

public record Deadline(VehicleDocument Document, string Plate, int Days);
public record Notice(Reminder Reminder, VehicleDocument Document, string Plate);
public record RemindersPage(IReadOnlyList<Deadline> Documents, IReadOnlyList<Notice> Unread);

public record DashboardModel(string FleetName, int FleetSize, int ActiveCount, decimal TodayExpected, decimal TodayCollected,
    decimal MonthExpected, decimal MonthCollected, decimal MonthMaintenance, decimal Outstanding,
    CalendarMonth Calendar, IReadOnlyList<Deadline> Deadlines, int UnreadNotices)
{
    public decimal MonthNet => MonthCollected - MonthMaintenance;
    public IReadOnlyList<AnalyticsPeriod> Analytics { get; init; } = [];
}

public record TrendPoint(string Label, decimal Collected, decimal Maintenance);
public record AnalyticsPeriod(string Name, string Range, IReadOnlyList<TrendPoint> Trend, IReadOnlyList<VehicleShare> Shares);
public record VehicleShare(string Plate, decimal Amount);

public record PaymentRow(BoundaryPayment Payment, string Plate, string Driver, decimal Applied);
public record MaintenanceRow(MaintenanceRecord Record, string Plate);
