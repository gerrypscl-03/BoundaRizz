namespace BoundaRizz.Core;

public record ReportFilter(int Year, int Month, int? VehicleId = null, int? DriverId = null, VehicleType? Type = null);

public record ReportRow(
    int VehicleId, string Plate, VehicleType Type, string Drivers,
    decimal BroughtForward, decimal Expected, decimal Collected,
    decimal Outstanding, decimal Credit, decimal Maintenance)
{
    public decimal NetIncome => Collected - Maintenance;
}

public record Report(ReportFilter Filter, DateOnly From, DateOnly AsOf, IReadOnlyList<ReportRow> Rows)
{
    public ReportRow Total => new(0, "TOTAL", default, "",
        Rows.Sum(r => r.BroughtForward), Rows.Sum(r => r.Expected), Rows.Sum(r => r.Collected),
        Rows.Sum(r => r.Outstanding), Rows.Sum(r => r.Credit), Rows.Sum(r => r.Maintenance));
}

/// <summary>
/// Expected = charges dated in the month (up to today). Collected = cash received in the month.
/// Outstanding = everything still unpaid at the month's end (or today). Net = Collected - Maintenance.
/// </summary>
public static class Reporting
{
    public static Report Build(
        ReportFilter filter, DateOnly today,
        IEnumerable<VehicleBook> books,
        IEnumerable<MaintenanceRecord> maintenance,
        IReadOnlyDictionary<int, string> driverNames)
    {
        var from = new DateOnly(filter.Year, filter.Month, 1);
        var monthEnd = from.AddMonths(1).AddDays(-1);
        var asOf = monthEnd < today ? monthEnd : today;
        var costs = maintenance.ToList();
        var rows = new List<ReportRow>();
        var driver = filter.DriverId;

        foreach (var book in books.OrderBy(b => b.Vehicle.PlateNumber))
        {
            var v = book.Vehicle;
            if (filter.VehicleId is int id && v.Id != id) continue;
            if (filter.Type is VehicleType t && v.Type != t) continue;

            bool InPeriod(DateOnly d) => d >= from && d <= asOf;
            var ledger = asOf >= from ? Ledger.Build(book, asOf) : null;
            var prior = from.AddDays(-1);
            var before = Ledger.Build(book, prior < today ? prior : today);

            var days = ledger?.Days.Where(d => InPeriod(d.Date) && (driver is null || d.DriverId == driver)).ToList() ?? [];
            var payments = book.Payments.Where(p => InPeriod(p.PaymentDate) && (driver is null || p.DriverId == driver)).ToList();
            // Maintenance is a vehicle cost; under a driver filter it counts for the dates that driver held the unit.
            var cost = costs.Where(m => m.VehicleId == v.Id && InPeriod(m.Date) && (driver is null || book.DriverOn(m.Date) == driver))
                            .Sum(m => m.Cost);

            var row = new ReportRow(v.Id, v.PlateNumber, v.Type,
                string.Join(", ", days.Where(d => d.DriverId is not null).Select(d => d.DriverId!.Value)
                    .Concat(payments.Select(p => p.DriverId)).Distinct()
                    .Select(x => driverNames.GetValueOrDefault(x, "Unknown"))),
                before.Outstanding(driver),
                days.Sum(d => d.Expected),
                payments.Sum(p => p.Amount),
                ledger?.Outstanding(driver) ?? before.Outstanding(driver),
                ledger?.Credit(driver) ?? before.Credit(driver),
                cost);

            var empty = row.Expected == 0 && row.Collected == 0 && row.Maintenance == 0 && row.Outstanding == 0 && row.Credit == 0;
            if (driver is not null && empty && row.Drivers == "") continue;
            rows.Add(row);
        }
        return new Report(filter, from, asOf, rows);
    }
}
