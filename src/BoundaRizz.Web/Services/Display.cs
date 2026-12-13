using System.ComponentModel.DataAnnotations;
using System.Reflection;
using BoundaRizz.Core;

namespace BoundaRizz.Web;

public static class Display
{
    public static string Peso(this decimal v) => (v < 0 ? "-₱" : "₱") + Math.Abs(v).ToString("N2");
    public static string Short(this DateOnly d) => d.ToString("MMM d, yyyy");
    public static string Iso(this DateOnly d) => d.ToString("yyyy-MM-dd");
    public static string Name(this Enum e) =>
        e.GetType().GetField(e.ToString())?.GetCustomAttribute<DisplayAttribute>()?.Name ?? e.ToString();

    public static string Label(this DayState s) => s switch
    {
        DayState.NoCharge => "No charge", DayState.NoDriver => "No driver", DayState.Rest => "Rest day", _ => s.ToString()
    };
    public static string Css(this DayState s) => "state state-" + s.ToString().ToLowerInvariant();
}
