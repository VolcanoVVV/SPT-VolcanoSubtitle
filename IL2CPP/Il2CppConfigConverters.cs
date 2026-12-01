using System;
using System.Globalization;
using BepInEx.Configuration;
using UnityEngine;

namespace Subtitle
{
    internal static class Il2CppConfigConverters
    {
        internal static void Register()
        {
            if (TomlTypeConverter.CanConvert(typeof(Color))) return;

            TomlTypeConverter.AddConverter(typeof(Color), new TypeConverter
            {
                ConvertToString = (value, _) => WriteColor((Color)value),
                ConvertToObject = (value, _) => ReadColor(value)
            });
        }

        private static string WriteColor(Color color)
        {
            uint rgba = (ToByte(color.r) << 24) | (ToByte(color.g) << 16) |
                (ToByte(color.b) << 8) | ToByte(color.a);
            return rgba.ToString("X8", CultureInfo.InvariantCulture);
        }

        private static Color ReadColor(string value)
        {
            // Existing BepInEx configs store colors as hexadecimal RRGGBBAA.
            ReadOnlySpan<char> hex = value.AsSpan().Trim();
            if (!hex.IsEmpty && hex[0] == '#') hex = hex[1..];
            if ((hex.Length != 6 && hex.Length != 8) ||
                !uint.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint rgba))
                throw new FormatException("Expected a 6- or 8-digit hexadecimal color.");

            if (hex.Length == 6) rgba = (rgba << 8) | 255u;
            return new Color
            {
                r = FromByte(rgba >> 24),
                g = FromByte(rgba >> 16),
                b = FromByte(rgba >> 8),
                a = FromByte(rgba)
            };
        }

        private static uint ToByte(float value) => float.IsNaN(value) ? 0u : (uint)MathF.Round(Math.Clamp(value, 0f, 1f) * 255f);

        private static float FromByte(uint value) => (value & 255u) / 255f;
    }
}
