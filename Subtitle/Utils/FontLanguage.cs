using System;

namespace Subtitle.Utils
{
    // Keep the existing Western configuration key for English. Other scripts
    // get independent choices so switching languages never rewrites a preset.
    internal enum FontSlot { Western, Chinese, Russian, Japanese }

    internal static class FontLanguage
    {
        internal static FontSlot Primary(string locale)
        {
            if (string.Equals(locale, "ch", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(locale, "zh", StringComparison.OrdinalIgnoreCase)) return FontSlot.Chinese;
            if (string.Equals(locale, "ru", StringComparison.OrdinalIgnoreCase)) return FontSlot.Russian;
            // Reserved for a future Japanese locale. No Japanese resources are advertised yet.
            if (string.Equals(locale, "ja", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(locale, "jp", StringComparison.OrdinalIgnoreCase)) return FontSlot.Japanese;
            return FontSlot.Western;
        }

        internal static bool Visible(FontSlot slot, string locale) =>
            slot == FontSlot.Western || slot == Primary(locale);
    }
}
