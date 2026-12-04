using System.Globalization;

namespace Subtitle.SettingsUI
{
    internal static class NumericSettingValue
    {
        internal static string Format(float value) => value.ToString("R", CultureInfo.CurrentCulture);

        internal static bool TryParseInteger(string text, out int value) =>
            int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out value) ||
            int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);

        internal static bool TryParseFloat(string text, out float value)
        {
            bool parsed = float.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value) ||
                          float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
            return parsed && !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
