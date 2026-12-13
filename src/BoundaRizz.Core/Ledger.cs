namespace BoundaRizz.Core;

public enum DayState { NoCharge, Upcoming, Unpaid, Partial, Paid, Rest, Maintenance, Inactive, NoDriver }

/// <summary>Everything needed to work out one vehicle's balances.</summary>
public record VehicleBook(
    Vehicle Vehicle,
    IReadOnlyList<DriverAssignment> Assignments,
    IReadOnlyList<BoundarySchedule> Schedules,
    IReadOnlyList<DailyBoundaryRecord> Marks,
    IReadOnlyList<InactivePeriod> Inactive,
    IReadOnlyList<BoundaryPayment> Payments)
{
    public int? DriverOn(DateOnly d) => Assignments.FirstOrDefault(a => a.Covers(d))?.DriverId;

    public decimal RateOn(DateOnly d) => Schedules
        .Where(s => s.EffectiveFrom <= d)
        .OrderByDescending(s => s.EffectiveFrom)
        .FirstOrDefault()?.RateFor(d.DayOfWeek) ?? 0m;

    /// <summary>The amount owed for a date, and why it is zero when it is.</summary>
    public (decimal Expected, DayState Reason, int? DriverId) ChargeFor(DateOnly d)
    {
        var driver = DriverOn(d);
        if (d < Vehicle.BoundaryStartDate) return (0, DayState.NoCharge, driver);
        var mark = Marks.FirstOrDefault(m => m.Date == d);
        if (mark is not null)
            return (0, mark.Mark == DayMark.RestDay ? DayState.Rest : DayState.Maintenance, driver);
        if (Inactive.Any(p => p.Covers(d))) return (0, DayState.Inactive, driver);
        var rate = RateOn(d);
        if (rate <= 0)
            return (0, Schedules.Any(s => s.EffectiveFrom <= d) ? DayState.Rest : DayState.NoCharge, driver);
        if (driver is null) return (0, DayState.NoDriver, null);
        return (rate, DayState.Unpaid, driver);
    }
}

public class DayCharge
{
    public required int VehicleId { get; init; }
    public required DateOnly Date { get; init; }
    public int? DriverId { get; init; }
    public decimal Expected { get; init; }
    public decimal Paid { get; internal set; }
    public decimal Balance => Expected - Paid;
    public DayState State { get; internal set; }
}

public record Allocation(int PaymentId, int DriverId, DateOnly Date, decimal Amount);

public record LedgerResult(
    IReadOnlyList<DayCharge> Days,
    IReadOnlyList<Allocation> Allocations,
    IReadOnlyDictionary<int, decimal> CreditByDriver,
    DateOnly AsOf)
{
    public DayCharge? On(DateOnly d) => Days.FirstOrDefault(x => x.Date == d);
    public decimal Outstanding(int? driverId = null) =>
        Days.Where(x => x.Date <= AsOf && (driverId is null || x.DriverId == driverId)).Sum(x => x.Balance);
    public decimal Credit(int? driverId = null) =>
        driverId is null ? CreditByDriver.Values.Sum() : CreditByDriver.GetValueOrDefault(driverId.Value);
}

/// <summary>
/// Spreads payments over daily charges. Rules:
/// 1. Debts belong to the driver assigned on that date; a driver's money never pays another driver's days.
/// 2. A payment with a ForDate settles that date first.
/// 3. Whatever is left settles the oldest unpaid days up to <c>asOf</c> (carry-over).
/// 4. Anything still left is credit, used automatically when later days fall due.
/// Nothing is stored, so balances are always consistent with the source records.
/// </summary>
public static class Ledger
{
    public static LedgerResult Build(VehicleBook book, DateOnly asOf, DateOnly? showThrough = null)
    {
        var payments = book.Payments.Where(p => p.PaymentDate <= asOf)
            .OrderBy(p => p.PaymentDate).ThenBy(p => p.Id).ToList();

        var end = new[] { asOf, showThrough ?? asOf }
            .Concat(payments.Where(p => p.ForDate is not null).Select(p => p.ForDate!.Value)).Max();

        var days = new List<DayCharge>();
        for (var d = book.Vehicle.BoundaryStartDate; d <= end; d = d.AddDays(1))
        {
            var (expected, reason, driver) = book.ChargeFor(d);
            days.Add(new DayCharge { VehicleId = book.Vehicle.Id, Date = d, DriverId = driver, Expected = expected, State = reason });
        }
        var byDate = days.ToDictionary(x => x.Date);
        var allocations = new List<Allocation>();
        var left = payments.Select(p => p.Amount).ToArray();

        void Apply(int i, DayCharge day)
        {
            var amount = Math.Min(left[i], day.Balance);
            if (amount <= 0) return;
            day.Paid += amount;
            left[i] -= amount;
            allocations.Add(new Allocation(payments[i].Id, payments[i].DriverId, day.Date, amount));
        }

        // Pass 1: targeted days (advance payments for a chosen future date are honoured too).
        for (var i = 0; i < payments.Count; i++)
            if (payments[i].ForDate is DateOnly target && byDate.TryGetValue(target, out var day)
                && day.DriverId == payments[i].DriverId)
                Apply(i, day);

        // Pass 2: oldest unpaid first, per driver.
        for (var i = 0; i < payments.Count; i++)
            foreach (var day in days)
            {
                if (left[i] <= 0 || day.Date > asOf) break;
                if (day.DriverId == payments[i].DriverId) Apply(i, day);
            }

        var credit = payments.Select((p, i) => (p.DriverId, Amount: left[i]))
            .GroupBy(x => x.DriverId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

        foreach (var day in days.Where(x => x.Expected > 0))
            day.State = day.Balance == 0 ? DayState.Paid
                : day.Paid > 0 ? DayState.Partial
                : day.Date > asOf ? DayState.Upcoming
                : DayState.Unpaid;

        return new LedgerResult(days, allocations, credit, asOf);
    }
}
