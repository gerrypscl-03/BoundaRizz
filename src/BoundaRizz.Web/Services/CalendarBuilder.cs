using BoundaRizz.Core;
using BoundaRizz.Web.Models;

namespace BoundaRizz.Web.Services;

public static class CalendarBuilder
{
    public static DateOnly Parse(int? year, int? month, DateOnly fallback) =>
        year is >= 2000 and <= 2100 && month is >= 1 and <= 12 ? new DateOnly(year.Value, month.Value, 1) : fallback;

    public static CalendarMonth Build(IReadOnlyList<VehicleBook> books, DateOnly month, DateOnly today)
    {
        var end = month.AddMonths(1).AddDays(-1);
        var charges = books.SelectMany(b => Ledger.Build(b, today, end).Days)
            .Where(d => d.Date >= month && d.Date <= end).ToLookup(d => d.Date);
        var days = Enumerable.Range(0, end.Day).Select(i =>
        {
            var date = month.AddDays(i);
            var list = charges[date].ToList();
            int Count(DayState s) => list.Count(x => x.State == s);
            return new CalendarDay(date, list.Sum(x => x.Expected), list.Sum(x => x.Paid), list.Sum(x => x.Balance),
                Count(DayState.Paid), Count(DayState.Partial), Count(DayState.Unpaid), Count(DayState.Upcoming),
                Count(DayState.Rest), Count(DayState.Maintenance));
        }).ToList();
        return new CalendarMonth(month, today, days);
    }
}
