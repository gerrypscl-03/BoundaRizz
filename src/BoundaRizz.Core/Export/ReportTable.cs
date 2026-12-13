using System.Globalization;

namespace BoundaRizz.Core.Export;

public static class ReportTable
{
    public static readonly string[] Headers =
        ["Vehicle", "Type", "Driver(s)", "Brought forward", "Expected", "Collected", "Outstanding", "Credit", "Maintenance", "Net income"];

    public static string TypeName(VehicleType t) => t == VehicleType.UvExpress ? "UV Express" : t.ToString();

    public static string Title(Report r) =>
        $"BoundaRizz monthly report - {r.From.ToString("MMMM yyyy", CultureInfo.InvariantCulture)}";

    /// <summary>Text cells are strings and money cells are decimals.</summary>
    public static List<object[]> Rows(Report r) => r.Rows.Append(r.Total).Select(x => new object[]
    {
        x.Plate, x.VehicleId == 0 ? "" : TypeName(x.Type), x.Drivers,
        x.BroughtForward, x.Expected, x.Collected, x.Outstanding, x.Credit, x.Maintenance, x.NetIncome
    }).ToList();
}
