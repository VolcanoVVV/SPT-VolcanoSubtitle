using System;

namespace Subtitle.SettingsUI
{
    internal static class PreviewGeometry
    {
        // Normalized crop for a centered cover image, preserving aspect ratio.
        internal static (float Width, float Height) Crop(float width, float height, float sourceWidth, float sourceHeight)
        {
            float ratio = width * sourceHeight / (height * sourceWidth);
            return (Math.Min(1f, ratio), Math.Min(1f, 1f / ratio));
        }

        // Anchor the whole box first. Applying a small inward offset before clamping the
        // anchor would swallow it whenever the center was still outside the available area.
        internal static float Position(float extent, float box, float margin, float fraction, float offset)
        {
            float room = Math.Max(0f, (extent - box) * .5f - margin);
            float Clamp(float value) => Math.Max(-room, Math.Min(room, value));
            return Clamp(Clamp((fraction - .5f) * extent) + offset);
        }
    }
}
