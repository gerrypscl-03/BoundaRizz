namespace BoundaRizz.Core;

public static class AssignmentRules
{
    public static bool Overlaps(DriverAssignment a, DriverAssignment b) =>
        a.StartDate <= (b.EndDate ?? DateOnly.MaxValue) && b.StartDate <= (a.EndDate ?? DateOnly.MaxValue);

    /// <summary>
    /// Returns an error if changing the assignment history would break existing records.
    /// Money already applied to a date must stay with the same driver.
    /// </summary>
    public static string? Validate(VehicleBook current, IReadOnlyList<DriverAssignment> proposed, DateOnly today)
    {
        for (var i = 0; i < proposed.Count; i++)
        {
            var a = proposed[i];
            if (a.EndDate < a.StartDate) return "The end date cannot be before the start date.";
            if (proposed.Skip(i + 1).Any(b => Overlaps(a, b)))
                return "These dates overlap another driver assignment for this vehicle.";
        }

        var after = current with { Assignments = proposed };
        foreach (var paid in Ledger.Build(current, today).Allocations)
            if (after.DriverOn(paid.Date) != paid.DriverId)
                return $"Payments are already applied to {paid.Date:MMM d, yyyy} under the current driver. " +
                       "Choose dates that keep that day with the same driver, or remove those payments first.";

        foreach (var p in current.Payments)
            if (proposed.All(a => a.DriverId != p.DriverId))
                return "This would leave recorded payments from a driver with no assignment to this vehicle.";
        return null;
    }
}

public static class ReminderRules
{
    public const int SoonDays = 30;
    public const int WeekDays = 7;

    public static ReminderStage? StageFor(DateOnly due, DateOnly today)
    {
        var days = due.DayNumber - today.DayNumber;
        if (days < 0) return ReminderStage.Overdue;
        if (days <= WeekDays) return ReminderStage.DueThisWeek;
        if (days <= SoonDays) return ReminderStage.DueSoon;
        return null;
    }
}

/// <summary>Checks receipt uploads by size, extension and file signature (not the browser's content type).</summary>
public static class ReceiptRules
{
    public const long MaxBytes = 5 * 1024 * 1024;

    public static (string? Extension, string? Error) Check(string fileName, long length, byte[] header)
    {
        if (length <= 0) return (null, "The file is empty.");
        if (length > MaxBytes) return (null, "Receipts must be 5 MB or smaller.");
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        bool Starts(params byte[] sig) => header.Length >= sig.Length && header.Take(sig.Length).SequenceEqual(sig);
        var ok = ext switch
        {
            ".jpg" or ".jpeg" => Starts(0xFF, 0xD8, 0xFF),
            ".png" => Starts(0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A),
            ".webp" => Starts(0x52, 0x49, 0x46, 0x46) && header.Length >= 12
                       && header.AsSpan(8, 4).SequenceEqual("WEBP"u8),
            _ => false
        };
        return ok ? (ext == ".jpeg" ? ".jpg" : ext, null) : (null, "Upload a real JPG, PNG or WEBP photo.");
    }
}
