#if !GAME_IL2CPP
using Subtitle.Utils;
using UnityEngine;

namespace SubtitleSystem
{
    internal static class World3DRenderViewport
    {
        private static readonly Rect FullDisplay = new Rect(0f, 0f, 1f, 1f);

        internal static Rect GetOutputRect(Camera camera)
        {
            Rect viewport = camera.rect;
            if (viewport == FullDisplay) return viewport;

            // The Mono render path uses SSAA for DLSS, FSR and sub-native resampling.
            // It renders into a reduced bottom-left viewport and presents to the full display.
            var sampling = camera.GetComponent<SSAA>();
            if (sampling != null && sampling.isActiveAndEnabled &&
                World3DBubbleRules.IsScaledInputViewport(viewport.x, viewport.y, viewport.width, viewport.height,
                    sampling.GetCurrentSSRatio()))
                return FullDisplay;

            return viewport;
        }
    }
}
#endif
