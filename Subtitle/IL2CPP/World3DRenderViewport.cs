using Il2CppInterop.Runtime.InteropTypes;
using RenderStackStructure.Core;
using UnityEngine;

namespace SubtitleSystem
{
    internal static class World3DRenderViewport
    {
        internal static Rect GetOutputRect(Camera camera)
        {
            var renderer = RenderStackInstance.Instance?.FindRenderer(camera);
            var display = (renderer?._presenter as Il2CppObjectBase)?.TryCast<DisplayPresenter>();
            var viewport = (display?._presenter as Il2CppObjectBase)?.TryCast<ViewportPresenter>();

            // The viewport presenter shrinks Camera.rect for rendering and stretches that input
            // to FullViewport before the overlay canvas draws.
            return viewport?._isUpscaling == true ? ViewportPresenter.FullViewport : camera.rect;
        }
    }
}
