using Subtitle.Utils;
using UnityEngine;
using UnityEngine.UI;
#if GAME_4_1
using WorldGeometryLayers = LayersMaskController;
#else
using WorldGeometryLayers = LayerMaskClass;
#endif

namespace SubtitleSystem
{
    public partial class SubtitleManager
    {
        private const float OverlayReferenceHeight = 1080f;
        private const float OverlayMinScale = .80f;
        private const float OverlayMaxScale = 1.35f;
        private const float OverlayOcclusionInterval = .08f;

        private Canvas _world3dOverlay;
        private RectTransform _world3dOverlayRect;

        private Canvas GetWorld3DOverlay()
        {
            if (_world3dOverlay != null) return _world3dOverlay;

            // Unity requires a root Canvas for Screen Space - Overlay.
            var root = UnityCompat.CreateGameObject("VolcanoWorld3DOverlay",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            _world3dOverlayRect = root.GetComponent<RectTransform>();
            _world3dOverlay = root.GetComponent<Canvas>();
            _world3dOverlay.renderMode = RenderMode.ScreenSpaceOverlay;
            _world3dOverlay.sortingOrder = -1;
            _world3dOverlay.pixelPerfect = true;
            _world3dOverlay.enabled = false;

            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, OverlayReferenceHeight);
            scaler.matchWidthOrHeight = 1f;
            return _world3dOverlay;
        }

        // Touch only the current view. Do not retain a loading camera, do a
        // physics query or enable the overlay before there is a real speaker.
        private bool PrepareOverlayProjection()
        {
            if (!_w3dSnap.UseOverlay || _world3dOverlay == null || _world3dOverlayRect == null) return false;
            var camera = GetGameplayCamera();
            if (camera == null) return false;
            _ = new OverlayProjection(camera, _world3dOverlayRect.rect.size, _world3dOverlay.scaleFactor);
            return true;
        }

        private readonly struct OverlayProjection
        {
            private readonly Matrix4x4 _view;
            private readonly Matrix4x4 _projection;
            private readonly Rect _viewport;
            private readonly float _nearClip;
            private readonly float _farClip;
            private readonly Vector2 _canvasSize;

            public readonly Vector3 Eye;
            private readonly float _pixelScale;

            public OverlayProjection(Camera camera, Vector2 canvasSize, float pixelScale)
            {
                _view = camera.worldToCameraMatrix;
                var projection = camera.nonJitteredProjectionMatrix;
                _projection = projection.m00 != 0f && projection.m11 != 0f ? projection : camera.projectionMatrix;
                _viewport = World3DRenderViewport.GetOutputRect(camera);
                _nearClip = camera.nearClipPlane;
                _farClip = camera.farClipPlane;
                _canvasSize = canvasSize;
                Eye = camera.transform.position;
                _pixelScale = Mathf.Max(.01f, pixelScale);
            }

            public bool TryProject(Vector3 world, out Vector2 point, out float unitsPerMeter)
            {
                point = default;
                unitsPerMeter = 0f;
                var cameraPoint = _view.MultiplyPoint3x4(world);
                float depth = -cameraPoint.z;
                if (!(depth > _nearClip && depth < _farClip) ||
                    _canvasSize.x <= 0f || _canvasSize.y <= 0f) return false;

                var clip = _projection * new Vector4(cameraPoint.x, cameraPoint.y, cameraPoint.z, 1f);
                if (!(clip.w > .0001f)) return false;

                float x = .5f + .5f * clip.x / clip.w;
                float y = .5f + .5f * clip.y / clip.w;
                if (!(x >= 0f && x <= 1f && y >= 0f && y <= 1f)) return false;

                // Map normalized camera coordinates into the final image drawn under the overlay.
                point = new Vector2(
                    (_viewport.x + _viewport.width * x - .5f) * _canvasSize.x,
                    (_viewport.y + _viewport.height * y - .5f) * _canvasSize.y);
                unitsPerMeter = .5f * _canvasSize.y * _viewport.height * Mathf.Abs(_projection.m11) / depth;
                return true;
            }

            public Vector2 SnapToPixel(Vector2 point)
            {
                return new Vector2(Mathf.Round(point.x * _pixelScale), Mathf.Round(point.y * _pixelScale)) / _pixelScale;
            }
        }

        private void UpdateWorld3DOverlayGroup(World3DBubbleGroup group, Camera cam, in OverlayProjection projection, float now)
        {
            var world = group.Anchor.BubblePosition(_w3dSnap.ExtraOffsetY);
            if (group.OverlayCamera != cam)
            {
                group.OverlayCamera = cam;
                group.OverlayAnchor = world;
                group.NextOcclusionCheck = 0f;
            }
            if (_w3dSnap.SmoothingEnabled)
            {
                float t = 1f - Mathf.Exp(-_w3dSnap.PositionSmoothSpeed * Time.unscaledDeltaTime);
                group.OverlayAnchor = Vector3.Lerp(group.OverlayAnchor, world, t);
            }
            else
            {
                group.OverlayAnchor = world;
            }

            Vector2 point = default;
            float unitsPerMeter = 0f;
            bool visible = cam != null && projection.TryProject(group.OverlayAnchor, out point, out unitsPerMeter);
            if (!visible)
                group.NextOcclusionCheck = 0f;
            else if (now >= group.NextOcclusionCheck)
            {
                group.Occluded = IsWorld3DOverlayOccluded(projection.Eye, world);
                group.NextOcclusionCheck = now + OverlayOcclusionInterval;
            }
            if (!visible || group.Occluded)
            {
                foreach (var bubble in group.Bubbles)
                    bubble.HideOverlay();
                return;
            }

            float distance = Vector3.Distance(projection.Eye, group.OverlayAnchor);
            float scale = _w3dSnap.ShrinkWithDistance
                ? Mathf.Clamp(_w3dSnap.BaseScale / World3DScaleDefault, OverlayMinScale, OverlayMaxScale) *
                    World3DBubbleRules.DistanceMultiplier(distance, _w3dSnap.ShrinkStart, _w3dSnap.ShrinkMinimum)
                : Mathf.Clamp(unitsPerMeter * GetWorld3DDistanceAdjustedScale(distance, _w3dSnap), OverlayMinScale, OverlayMaxScale);
            float gap = Mathf.Clamp(unitsPerMeter * _w3dSnap.StackOffsetY, 4f, 18f);
            for (int i = 0; i < group.Bubbles.Count; i++)
            {
                // Keep stack spacing for fading lines, but only animate projected, unoccluded text.
                var bubble = group.Bubbles[i];
                if (bubble.HasVisibleAlpha) bubble.UpdateEffects(now);
                float height = bubble.PlaceOnOverlay(projection.SnapToPixel(point), scale);
                point.y += height + gap;
            }
        }

        private static bool IsWorld3DOverlayOccluded(Vector3 eye, Vector3 anchor)
        {
            // Check scenery and doors. Player and trigger colliders should not hide a bubble.
            int mask = WorldGeometryLayers.HighPolyWithTerrainMask.value | WorldGeometryLayers.DefaultLayerMask.value;
            int doorLayer = WorldGeometryLayers.DoorLayer;
            if (doorLayer >= 0)
                mask |= 1 << doorLayer;
            return Physics.Linecast(eye, anchor, mask, QueryTriggerInteraction.Ignore);
        }
    }
}
