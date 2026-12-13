using BoundaRizz.Core;
using BoundaRizz.Web.Data;
using BoundaRizz.Web.Models;

namespace BoundaRizz.Web.Services;

/// <summary>Chart data by week, month and year. Cash is counted by the date it was received.</summary>
public static class AnalyticsBuilder
{
    public static List<AnalyticsPeriod> Build(IReadOnlyList<VehicleBook> books, IReadOnlyList<MaintenanceRecord> maintenance,
        DateOnly end, int? driverId = null)
    {
        var week = end.AddDays(-(((int)end.DayOfWeek + 6) % 7)); // Monday
        var month = new DateOnly(end.Year, end.Month, 1);
        var year = new DateOnly(end.Year, 1, 1);
        var payments = books.SelectMany(b => b.Payments.Where(p => driverId is null || p.DriverId == driverId)
            .Select(p => (Plate: b.Vehicle.PlateNumber, p.PaymentDate, p.Amount))).ToList();

        AnalyticsPeriod Period(string name, string range, int count, Func<int, DateOnly> start, string format)
        {
            var points = Enumerable.Range(0, count).Select(i =>
            {
                var (from, to) = (start(i), start(i + 1));
                return new TrendPoint(from.ToString(format),
                    payments.Where(p => p.PaymentDate >= from && p.PaymentDate < to && p.PaymentDate <= end).Sum(p => p.Amount),
                    maintenance.Where(m => m.Date >= from && m.Date < to && m.Date <= end).Sum(m => m.Cost));
            }).ToList();
            var first = start(0);
            var shares = payments.Where(p => p.PaymentDate >= first && p.PaymentDate <= end)
                .GroupBy(p => p.Plate).Select(g => new VehicleShare(g.Key, g.Sum(p => p.Amount)))
                .Where(s => s.Amount > 0).OrderByDescending(s => s.Amount).ToList();
            if (shares.Count > 5) shares = [.. shares.Take(4), new VehicleShare("Other vehicles", shares.Skip(4).Sum(s => s.Amount))];
            return new AnalyticsPeriod(name, range, points, shares);
        }

        return
        [
            Period("Weekly", "last 8 weeks", 8, i => week.AddDays((i - 7) * 7), "MMM d"),
            Period("Monthly", "last 6 months", 6, i => month.AddMonths(i - 5), "MMM yyyy"),
            Period("Yearly", "last 5 years", 5, i => year.AddYears(i - 4), "yyyy")
        ];
    }
}
