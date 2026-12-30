using Subtitle.Config;
using Subtitle.Utils;
using UnityEngine;

namespace Subtitle.SettingsUI
{
    internal static class HudLayout
    {
        internal const float ReferenceDistance = 15f;
        internal static readonly Vector2 WarehouseHead = new Vector2(1936f / 3840f, 1f - 1042f / 2160f);

        internal static Rect SubtitleSafeArea()
        {
            if (Settings.SubtitleLayoutSafeArea?.Value != true || Screen.width <= 0 || Screen.height <= 0)
                return new Rect(0, 0, 1, 1);
            Rect safe = UnityCompat.GetScreenSafeArea();
            return new Rect(safe.x / Screen.width, safe.y / Screen.height,
                safe.width / Screen.width, safe.height / Screen.height);
        }

        internal static Vector2 CustomSubtitlePosition()
        {
            return FromSafeArea(new Vector2(Settings.SubtitleCustomPositionX?.Value ?? .5f,
                Settings.SubtitleCustomPositionY?.Value ?? .12f));
        }

        internal static Vector2 FromSafeArea(Vector2 fraction)
        {
            Rect area = SubtitleSafeArea();
            return new Vector2(Mathf.Lerp(area.xMin, area.xMax, fraction.x),
                Mathf.Lerp(area.yMin, area.yMax, fraction.y));
        }

        internal static Vector2 ToSafeArea(Vector2 viewport)
        {
            Rect area = SubtitleSafeArea();
            return new Vector2(Mathf.InverseLerp(area.xMin, area.xMax, viewport.x),
                Mathf.InverseLerp(area.yMin, area.yMax, viewport.y));
        }

        internal static Vector2 AtPresetAnchor(Settings.TextAnchorOption option, Vector2 viewportSize, Vector2 boxSize,
            float stackBottomOffset, Vector2 offset)
        {
            int anchor = (int)option;
            if (anchor < 0 || anchor > 8) anchor = 7;
            int column = anchor % 3;
            int row = anchor / 3;
            var safe = SubtitleSafeArea();
            float halfWidth = boxSize.x * .5f / viewportSize.x;
            float halfHeight = boxSize.y * .5f / viewportSize.y;
            float x = column == 0 ? safe.xMin + halfWidth : column == 2 ? safe.xMax - halfWidth : .5f;
            float y = row == 0 ? safe.yMax - halfHeight : row == 2 ? safe.yMin + stackBottomOffset + halfHeight : .5f;
            return new Vector2(x + offset.x / viewportSize.x, y + offset.y / viewportSize.y);
        }
    }
}
