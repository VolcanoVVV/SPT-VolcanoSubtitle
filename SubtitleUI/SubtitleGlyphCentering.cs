using TMPro;
using UnityEngine;

namespace SubtitleSystem
{
    internal static class SubtitleGlyphCentering
    {
        internal static float GetVerticalOffset(TextMeshProUGUI text)
        {
            if (text == null || text.font == null || string.IsNullOrWhiteSpace(text.text)) return 0f;
            var align = text.alignment;
            if (align != TextAlignmentOptions.Left && align != TextAlignmentOptions.Center &&
                align != TextAlignmentOptions.Right) return 0f;

            text.ForceMeshUpdate(true);
            return ReadOffset(text);
        }

        internal static float ReadOffset(TextMeshProUGUI text)
        {
            var align = text.alignment;
            if (align != TextAlignmentOptions.Left && align != TextAlignmentOptions.Center &&
                align != TextAlignmentOptions.Right) return 0f;
            if (text.textInfo == null || text.textInfo.characterCount == 0) return 0f;
            float center = text.textBounds.center.y;
            return float.IsNaN(center) || float.IsInfinity(center) ? 0f : -center;
        }
    }
}
