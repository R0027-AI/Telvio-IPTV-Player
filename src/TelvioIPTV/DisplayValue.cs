using System.Globalization;
namespace TelvioIPTV;
internal static class DisplayValue
{
    internal static string Fps(string raw) =>
        double.TryParse(raw,NumberStyles.Float,CultureInfo.InvariantCulture,out var fps) && double.IsFinite(fps) && fps>0
        ? fps.ToString("0.##",CultureInfo.InvariantCulture)+" FPS" : "";
}
