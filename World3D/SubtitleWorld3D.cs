using Comfort.Common;
using Subtitle.Utils;
using System.Collections;
using System.Collections.Generic;
using EFT;
#if GAME_IL2CPP
using Il2CppInterop.Runtime.InteropTypes;
#else
using HarmonyLib;
#endif
using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if GAME_4_1
using WorldCameraManager = EFT.CameraControl.CameraManager;
#else
using WorldCameraManager = CameraClass;
#endif

namespace SubtitleSystem
{
    public partial class SubtitleManager : MonoBehaviour
    {
        private const float World3DScaleDefault = 0.01f;
        private const float World3DDynamicPixelsPerUnitDefault = 20f;
        private const float World3DMaxWidthDefault = 420f;
        private const float World3DPaddingXDefault = 14f;
        private const float World3DPaddingYDefault = 8f;
        private const int World3DStackMaxLinesDefault = 3;
        private const float World3DStackOffsetYDefault = 0.18f;
        private const float World3DMaxDurationSecDefault = 20f;
        internal const float World3DHeadOffset = 0.18f;
        private const float World3DBodyOffset = 1.6f;

        private readonly Dictionary<int, World3DBubbleGroup> _world3dBubbles = new Dictionary<int, World3DBubbleGroup>(8);
        private readonly List<int> _world3dRemoveIds = new List<int>();
        private readonly Queue<World3DBubble> _world3dPool = new Queue<World3DBubble>(); // 气泡对象池（减少 GC）
#if !GAME_IL2CPP
        private readonly Dictionary<IPlayer, Transform> _headTransformCache = new Dictionary<IPlayer, Transform>(8); // 头部 Transform 缓存
#endif
        private Camera _world3dCamera;
        private float _world3dNextCamRefresh;

        // World3D 设置快照：避免每帧/每气泡重复读 ConfigEntry
        private struct World3DSettingsSnapshot
        {
            public float ExtraOffsetY;
            public float StackOffsetY;
            public bool UseOverlay;
            public bool FacePlayer;
            public float FaceUpdateInterval;
            public float BaseScale;
            public bool ShrinkWithDistance;
            public float ShrinkStart;
            public float ShrinkMinimum;
            public bool DistanceScaleEnabled;
            public float DistanceScaleReference;
            public float DistanceScaleMin;
            public float DistanceScaleMax;
            public bool SmoothingEnabled;
            public float PositionSmoothSpeed;
            public float RotationSmoothSpeed;
        }
        private World3DSettingsSnapshot _w3dSnap;

        // 刷新 World3D 设置快照（创建气泡时与设置变更时调用）
        private void RefreshWorld3DSnapshot()
        {
            bool useOverlay = Subtitle.Config.Settings.World3DOverlayEnabled?.Value != false;
            if (_w3dSnap.UseOverlay != useOverlay)
                ClearWorld3DBubbles();
            _w3dSnap.UseOverlay = useOverlay;
            _w3dSnap.ExtraOffsetY = GetWorld3DExtraOffsetY();
            _w3dSnap.StackOffsetY = GetWorld3DStackOffsetY();
            _w3dSnap.FacePlayer = ShouldFacePlayer();
            _w3dSnap.FaceUpdateInterval = GetWorld3DFaceUpdateInterval();
            _w3dSnap.BaseScale = GetWorld3DScale();
            _w3dSnap.ShrinkWithDistance = Subtitle.Config.Settings.World3DShrinkWithDistance?.Value == true;
            _w3dSnap.ShrinkStart = Mathf.Max(1f, Subtitle.Config.Settings.World3DShrinkStartMeters?.Value ?? 8f);
            _w3dSnap.ShrinkMinimum = Mathf.Clamp((Subtitle.Config.Settings.World3DShrinkMinPercent?.Value ?? 55f) / 100f, .1f, 1f);
            _w3dSnap.DistanceScaleEnabled = ShouldScaleWorld3DByDistance();
            _w3dSnap.DistanceScaleReference = GetWorld3DDistanceScaleReference();
            _w3dSnap.DistanceScaleMin = GetWorld3DDistanceScaleMin();
            _w3dSnap.DistanceScaleMax = GetWorld3DDistanceScaleMax();
            _w3dSnap.SmoothingEnabled = ShouldSmoothWorld3D();
            _w3dSnap.PositionSmoothSpeed = GetWorld3DPositionSmoothSpeed();
            _w3dSnap.RotationSmoothSpeed = GetWorld3DRotationSmoothSpeed();
        }

        // 回收气泡到对象池
        private void RecycleWorld3DBubble(World3DBubble bubble)
        {
            if (bubble == null || !bubble.IsAlive) return;
            bubble.Deactivate();
            _world3dPool.Enqueue(bubble);
        }

        private bool ReserveWorld3DCharacterSlot(World3DAnchor incomingAnchor)
        {
            int maxCharacters = GetWorld3DMaxVisibleCharacters();
            if (maxCharacters <= 0 || _world3dBubbles.Count < maxCharacters) return true;

            var origin = SubtitleObserver.Read().Position;
            int furthestKey;
            World3DBubbleGroup furthestGroup;
            float furthestDistance;
            if (!TryFindFurthestWorld3DGroup(origin, out furthestKey, out furthestGroup, out furthestDistance))
                return false;

            if (origin.HasValue && incomingAnchor.Transform != null)
            {
                float incomingDistance = (incomingAnchor.Position - origin.Value).sqrMagnitude;
                if (incomingDistance >= furthestDistance) return false;
            }

            RecycleWorld3DGroup(furthestKey, furthestGroup);
            return true;
        }

        private void TrimWorld3DCharacterLimit()
        {
            int maxCharacters = GetWorld3DMaxVisibleCharacters();
            if (maxCharacters <= 0 || _world3dBubbles.Count <= maxCharacters) return;
            var origin = SubtitleObserver.Read().Position;
            while (_world3dBubbles.Count > maxCharacters)
            {
                int furthestKey;
                World3DBubbleGroup furthestGroup;
                float furthestDistance;
                if (!TryFindFurthestWorld3DGroup(origin, out furthestKey, out furthestGroup, out furthestDistance)) break;
                RecycleWorld3DGroup(furthestKey, furthestGroup);
            }
        }

        private bool TryFindFurthestWorld3DGroup(Vector3? origin, out int key, out World3DBubbleGroup group, out float distance)
        {
            key = 0;
            group = null;
            distance = float.MinValue;
            foreach (var kv in _world3dBubbles)
            {
                var current = kv.Value;
                if (current == null || current.Anchor.Transform == null) continue;
                float currentDistance = origin.HasValue
                    ? (current.Anchor.Position - origin.Value).sqrMagnitude
                    : current.Anchor.Position.sqrMagnitude;
                if (group == null || currentDistance > distance)
                {
                    key = kv.Key;
                    group = current;
                    distance = currentDistance;
                }
            }
            return group != null;
        }

        private void RecycleWorld3DGroup(int key, World3DBubbleGroup group)
        {
            if (group != null)
            {
                for (int i = 0; i < group.Bubbles.Count; i++)
                {
                    var bubble = group.Bubbles[i];
                    if (bubble != null) RecycleWorld3DBubble(bubble);
                }
                group.Bubbles.Clear();
            }
            _world3dBubbles.Remove(key);
        }

        public void AddWorld3D(IPlayer speaker, string text, Color color, float durationSec)
        {
            TryAddWorld3D(speaker, text, color, durationSec, ignoreDistance: true);
        }

        internal bool TryAddWorld3D(IPlayer speaker, string text, Color color, float durationSec,
            float? dynamicLimit = null, bool ignoreDistance = false, SubtitleEffectPlan effects = null)
        {
            using (SubtitlePerformance.Measure(PerfPart.Bubble))
                return AddBubble(speaker, text, color, durationSec, dynamicLimit, ignoreDistance, effects);
        }

        private bool AddBubble(IPlayer speaker, string text, Color color, float durationSec,
            float? dynamicLimit, bool ignoreDistance, SubtitleEffectPlan effects)
        {
            if (_hudHidden || speaker == null || string.IsNullOrEmpty(text)) return false;
            if (Subtitle.Config.Settings.EnableWorld3D != null && !Subtitle.Config.Settings.EnableWorld3D.Value) return false;

            RefreshWorld3DSnapshot(); // 每条语音刷新一次设置快照

            var anchor = ResolveWorld3DAnchor(speaker);
            if (anchor.Transform == null) return false;

            int key = anchor.Transform.GetInstanceID();
            World3DBubbleGroup group;
            if (!_world3dBubbles.TryGetValue(key, out group) || group == null ||
                !group.Anchor.Matches(anchor) || !UnityCompat.SameObject(group.Speaker, speaker))
            {
                // A reconnect can reuse a transform. Release the previous owner
                // before checking capacity, so a full pool still accepts its replacement.
                if (group != null) RecycleWorld3DGroup(key, group);
                if (!ReserveWorld3DCharacterSlot(anchor)) return false;
                group = new World3DBubbleGroup(speaker, anchor);
                _world3dBubbles[key] = group;
            }

            float extraDur = GetWorld3DExtraDurationSec();
            float baseDur = durationSec > 0f ? durationSec : 2.5f;
            float dur = baseDur + extraDur;

            World3DBubble bubble;
            using (SubtitlePerformance.Measure(PerfPart.BubbleAcquire))
                bubble = GetWorld3DBubble(anchor);
            if (DebugDialogueEffects.Enabled) effects = DebugDialogueEffects.Direct(effects, text);
            bubble.Show(text, color, dur, dynamicLimit, ignoreDistance, _combatVisibility.World3DOpacity, effects);
            group.Bubbles.Insert(0, bubble);

            int maxLines = GetWorld3DStackMaxLines();
            while (group.Bubbles.Count > maxLines + 1)
                RecycleLastWorld3DBubble(group);
            if (group.Bubbles.Count > maxLines &&
                !group.Bubbles[maxLines].BeginEarlyFadeOut(Time.unscaledTime))
                RecycleLastWorld3DBubble(group);

            if (!_w3dSnap.UseOverlay)
                UpdateWorld3DStack(group);
            if (effects?.TestKind > 0) SubtitlePerformance.TestAccepted(2, effects.TestKind);
            return true;
        }

        private void RecycleLastWorld3DBubble(World3DBubbleGroup group)
        {
            int last = group.Bubbles.Count - 1;
            RecycleWorld3DBubble(group.Bubbles[last]);
            group.Bubbles.RemoveAt(last);
        }

        private void UpdateWorld3DBubbles()
        {
            if (_world3dBubbles.Count == 0) return;
            if (Subtitle.Config.Settings.EnableWorld3D?.Value == false)
            {
                ClearWorld3DBubbles();
                return;
            }

            float now = Time.unscaledTime;
            bool render = !_hudHidden && _combatVisibility.World3DOpacity > 0f;
            Camera cam = null;
            Canvas overlay = null;
            bool viewReady = false;
            OverlayProjection projection = default;

            float fixedMaximum = Subtitle.Config.Settings.World3DMaxDistanceMeters?.Value ?? float.MaxValue;
            float nearDistance = World3DBubbleRules.ClampNearDistance(
                Subtitle.Config.Settings.World3DMinDistanceMeters?.Value ?? 0f, fixedMaximum);
            var observer = SubtitleObserver.Read();
            bool useDynamic = observer.UseDynamicHearing &&
                Subtitle.Config.Settings.World3DIgnoreDynamicHearing?.Value != true;

            _world3dRemoveIds.Clear();
            float stackOffset = _w3dSnap.StackOffsetY; // 循环不变量，提到组循环外
            foreach (var kv in _world3dBubbles)
            {
                var group = kv.Value;
                if (group == null || group.Anchor.Transform == null)
                {
                    _world3dRemoveIds.Add(kv.Key);
                    continue;
                }

                float? sourceDistance = observer.DistanceTo(group.Speaker);
                bool anyVisible = false;
                for (int i = group.Bubbles.Count - 1; i >= 0; i--)
                {
                    var bubble = group.Bubbles[i];
                    if (bubble == null || !bubble.UpdateLifetime(now))
                    {
                        RecycleWorld3DBubble(bubble);
                        group.Bubbles.RemoveAt(i);
                    }
                    else
                    {
                        bubble.UpdateDistanceOpacity(sourceDistance, nearDistance, fixedMaximum, useDynamic,
                            _combatVisibility.World3DOpacity);
                        if (!render || !bubble.HasVisibleAlpha) bubble.HideOverlay();
                        else anyVisible = true;
                    }
                }

                if (group.Bubbles.Count == 0) _world3dRemoveIds.Add(kv.Key);
                if (!anyVisible)
                {
                    group.OverlayCamera = null;
                    group.NextOcclusionCheck = 0f;
                    continue;
                }

                // Resolve the camera once, and only if a group survived distance/fade gating.
                if (!viewReady)
                {
                    viewReady = true;
                    cam = GetWorld3DCamera();
                    if (_w3dSnap.UseOverlay) overlay = GetWorld3DOverlay();
                    if (overlay != null)
                    {
                        if (!overlay.enabled) overlay.enabled = true;
                        if (cam != null)
                            projection = new OverlayProjection(cam, _world3dOverlayRect.rect.size, overlay.scaleFactor);
                    }
                }
                if (overlay != null)
                    UpdateWorld3DOverlayGroup(group, cam, projection, now);
                else
                    for (int i = 0; i < group.Bubbles.Count; i++)
                    {
                        var bubble = group.Bubbles[i];
                        if (!bubble.HasVisibleAlpha) continue;
                        bubble.UpdateEffects(now);
                        bubble.UpdateWorldPosition(now, cam, stackOffset * i, _w3dSnap);
                    }
            }

            for (int i = 0; i < _world3dRemoveIds.Count; i++)
            {
                int id = _world3dRemoveIds[i];
                _world3dBubbles.TryGetValue(id, out var group);
                RecycleWorld3DGroup(id, group);
            }
            if (!viewReady && _world3dOverlay != null && _world3dOverlay.enabled)
                _world3dOverlay.enabled = false;
        }

        public void RefreshWorld3DStyles()
        {
            _bubbleMetrics.Clear();
            RefreshWorld3DSnapshot(); // 设置变更时同步刷新快照
            TrimWorld3DCharacterLimit();
            if (_world3dBubbles.Count == 0) return;
            foreach (var kv in _world3dBubbles)
            {
                var group = kv.Value;
                if (group == null) continue;
                for (int i = 0; i < group.Bubbles.Count; i++)
                {
                    var bubble = group.Bubbles[i];
                    if (bubble == null) continue;
                    bubble.ApplyStyle();
                    if (!_w3dSnap.UseOverlay)
                        bubble.ApplyOffset(_w3dSnap.StackOffsetY * i, _w3dSnap.ExtraOffsetY);
                }
            }
        }

        private void OnDestroy()
        {
            // 旧实例延迟销毁不能清掉同一帧创建的新实例。
            if (ReferenceEquals(_instance, this))
            {
                _instance = null;
                SubtitlePerformance.MarkBoundary(SubtitlePerformance.Boundary.ViewReleased);
            }
            ClearWorld3DBubbles();
            if (_world3dOverlay != null)
                Destroy(_world3dOverlay.gameObject);
        }

        private void OnDisable()
        {
            ResetCombatVisibility();
            foreach (var line in _activeLines)
                if (line != null)
                    line.GetComponent<SubtitleLineState>()?.Effects?.ClearWarp();
            foreach (var group in _world3dBubbles.Values)
                foreach (var bubble in group.Bubbles) bubble?.SuspendEffects();
            if (_world3dOverlay != null)
                _world3dOverlay.enabled = false;
        }

        private void ClearWorld3DBubbles()
        {
            foreach (var group in _world3dBubbles.Values)
                foreach (var bubble in group.Bubbles) bubble?.SuspendEffects();
            if (_world3dOverlay != null)
                _world3dOverlay.enabled = false;
            // 池化气泡随管理器一并销毁
            while (_world3dPool.Count > 0)
            {
                var pooled = _world3dPool.Dequeue();
                if (pooled != null) pooled.Destroy();
            }
#if !GAME_IL2CPP
            _headTransformCache.Clear();
#endif

            if (_world3dBubbles.Count == 0) return;
            foreach (var kv in _world3dBubbles)
            {
                if (kv.Value != null)
                    kv.Value.DestroyAll();
            }
            _world3dBubbles.Clear();
        }

        internal static float GetHudBubbleScale(float distance, float unitsPerMeter)
        {
            float baseScale = GetWorld3DScale();
            if (Subtitle.Config.Settings.World3DShrinkWithDistance?.Value == true)
                return Mathf.Clamp(baseScale / World3DScaleDefault, OverlayMinScale, OverlayMaxScale) *
                    World3DBubbleRules.DistanceMultiplier(distance, Mathf.Max(1f, Subtitle.Config.Settings.World3DShrinkStartMeters?.Value ?? 8f), Mathf.Clamp((Subtitle.Config.Settings.World3DShrinkMinPercent?.Value ?? 55f) / 100f, .1f, 1f));
            var settings = new World3DSettingsSnapshot
            {
                BaseScale = baseScale,
                DistanceScaleEnabled = ShouldScaleWorld3DByDistance(),
                DistanceScaleReference = GetWorld3DDistanceScaleReference(),
                DistanceScaleMin = GetWorld3DDistanceScaleMin(),
                DistanceScaleMax = GetWorld3DDistanceScaleMax()
            };
            return Mathf.Clamp(unitsPerMeter * GetWorld3DDistanceAdjustedScale(distance, settings), OverlayMinScale, OverlayMaxScale);
        }

        internal static Camera GetHudViewCamera()
        {
            if (Singleton<GameWorld>.Instance?.MainPlayer == null) return null;
            var camera = WorldCameraManager.Instance?.Camera;
            if (IsWorld3DView(camera) && camera.targetTexture == null) return camera;
            camera = Camera.main;
            return IsWorld3DView(camera) && camera.targetTexture == null ? camera : null;
        }

        internal static Camera GetGameplayCamera()
        {
            // The managed gameplay camera can render into an upscaler texture.
            // Never fall back to an arbitrary scope, preview or other off-screen camera.
            var gameCamera = WorldCameraManager.Instance?.Camera;
            if (IsWorld3DView(gameCamera)) return gameCamera;
            var camera = Camera.main;
            return IsWorld3DView(camera) && camera.targetTexture == null ? camera : null;
        }

        private Camera GetWorld3DCamera()
        {
            var camera = GetGameplayCamera();
            if (camera != null) return camera;
            if (IsWorld3DView(_world3dCamera))
                return _world3dCamera;

            float now = Time.unscaledTime;
            if (now < _world3dNextCamRefresh) return null;
            _world3dNextCamRefresh = now + 1f;
            var fallback = Object.FindObjectOfType<Camera>();
            _world3dCamera = IsWorld3DView(fallback) && fallback.targetTexture == null ? fallback : null;
            return _world3dCamera;
        }

        private static bool IsWorld3DView(Camera camera)
        {
            return camera != null && camera.isActiveAndEnabled && !camera.orthographic && camera.targetDisplay == 0;
        }

        // 优先从对象池复用气泡，池空才新建
        private World3DBubble GetWorld3DBubble(World3DAnchor anchor)
        {
            while (_world3dPool.Count > 0)
            {
                var pooled = _world3dPool.Dequeue();
                if (pooled != null && pooled.IsAlive)
                {
                    if (SubtitlePerformance.Enabled) SubtitlePerformance.Pool(true, true);
                    pooled.Reattach(anchor);
                    if (!_w3dSnap.UseOverlay)
                        pooled.ApplyOffset(0f, _w3dSnap.ExtraOffsetY);
                    return pooled;
                }
                // 跳过已销毁的池化对象。
            }
            return CreateWorld3DBubble(anchor);
        }

        private World3DBubble CreateWorld3DBubble(World3DAnchor anchor)
        {
            if (SubtitlePerformance.Enabled) SubtitlePerformance.Pool(true, false);
            var root = UnityCompat.CreateGameObject("World3DBubble", typeof(RectTransform), typeof(CanvasGroup));
            var rootRt = root.GetComponent<RectTransform>();
            Canvas canvas = null;
            CanvasScaler scaler = null;
            if (_w3dSnap.UseOverlay)
            {
                rootRt.SetParent(GetWorld3DOverlay().transform, false);
                rootRt.anchorMin = rootRt.anchorMax = new Vector2(.5f, .5f);
                rootRt.pivot = new Vector2(.5f, 0f);
            }
            else
            {
                rootRt.SetParent(anchor.Transform, false);
                canvas = root.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = GetWorld3DCamera();
                scaler = root.AddComponent<CanvasScaler>();
            }
            rootRt.sizeDelta = new Vector2(GetWorld3DMaxWidth(), 100f);

            var bubbleGo = UnityCompat.CreateGameObject("Bubble", typeof(RectTransform), typeof(Image));
            bubbleGo.transform.SetParent(root.transform, false);
            var bubbleRt = bubbleGo.GetComponent<RectTransform>();
            bubbleRt.anchorMin = new Vector2(0.5f, 0.5f);
            bubbleRt.anchorMax = new Vector2(0.5f, 0.5f);
            bubbleRt.pivot = new Vector2(0.5f, 0.5f);

            var bg = bubbleGo.GetComponent<Image>();
            bg.raycastTarget = false;

            var tmpGo = UnityCompat.CreateGameObject("TextSDF", typeof(RectTransform), typeof(TextMeshProUGUI));
            tmpGo.transform.SetParent(bubbleGo.transform, false);
            var tmpRt = tmpGo.GetComponent<RectTransform>();
            tmpRt.anchorMin = new Vector2(0.5f, 0.5f);
            tmpRt.anchorMax = new Vector2(0.5f, 0.5f);
            tmpRt.pivot = new Vector2(0.5f, 0.5f);
            var tmpText = tmpGo.GetComponent<TextMeshProUGUI>();
            tmpText.overflowMode = TextOverflowModes.Overflow;
            tmpText.richText = true;
            tmpText.raycastTarget = false;
            tmpGo.SetActive(false);

            var group = root.GetComponent<CanvasGroup>();

            var bubble = new World3DBubble(root, rootRt, bubbleRt, bg,
                tmpRt, tmpText, group, scaler, canvas, anchor, _bubbleMetrics);
            if (!_w3dSnap.UseOverlay)
                bubble.ApplyOffset(0f, _w3dSnap.ExtraOffsetY);
            return bubble;
        }

        private World3DAnchor ResolveWorld3DAnchor(IPlayer speaker)
        {
            var head = speaker.PlayerBones?.Head;
            var headTransform = head?.Original;
            if (headTransform != null)
                return new World3DAnchor(headTransform, World3DHeadOffset, head);

#if !GAME_IL2CPP
            if (head?.UseImitation != true)
            {
                var fallbackHead = TryGetHeadTransform(speaker);
                if (fallbackHead != null)
                    return new World3DAnchor(fallbackHead, World3DHeadOffset, head);
            }
#endif
            var body = speaker.Transform;
            var bodyTransform = body?.Original;
#if GAME_IL2CPP
            if (bodyTransform == null)
            {
                var component = speaker as Component ?? (speaker as Il2CppObjectBase)?.TryCast<Component>();
                if (component != null) bodyTransform = component.transform;
            }
#else
            if (bodyTransform == null)
                bodyTransform = (speaker as Component)?.transform ?? TryGetPlayerTransform(speaker);
#endif
            // A head driven by PlayerSpirit may have no Unity Transform to attach to.
            return new World3DAnchor(bodyTransform, World3DBodyOffset, body, head);
        }

#if !GAME_IL2CPP
        // 头部 Transform 按玩家缓存，失效（Unity 假空）时自动重解析
        private Transform TryGetHeadTransform(IPlayer speaker)
        {
            if (speaker == null) return null;

            Transform cached;
            if (_headTransformCache.TryGetValue(speaker, out cached))
            {
                if (cached != null) return cached;
                _headTransformCache.Remove(speaker);
            }

            var head = ResolveHeadTransform(speaker);
            if (head != null) _headTransformCache[speaker] = head;
            return head;
        }

        // Fallback for modded speakers exposing a separate head transform.
        private static Transform ResolveHeadTransform(IPlayer speaker)
        {
            try
            {
                var ts = Traverse.Create(speaker);
                var headProp = ts.Property("HeadTransform");
                var head = ExtractTransform(headProp != null ? headProp.GetValue() : null);
                if (head != null) return head;

                var bodyProp = ts.Property("PlayerBody");
                var body = bodyProp != null ? bodyProp.GetValue() : null;
                if (body != null)
                {
                    var tb = Traverse.Create(body);
                    var hb = tb.Property("Head");
                    head = ExtractTransform(hb != null ? hb.GetValue() : null);
                    if (head != null) return head;
                }
            }
            catch { }

            return null;
        }

        private static Transform TryGetPlayerTransform(IPlayer speaker)
        {
            try
            {
                var ts = Traverse.Create(speaker);
                var goProp = ts.Property("gameObject");
                var go = (goProp != null ? goProp.GetValue() : null) as GameObject;
                if (go != null) return go.transform;
            }
            catch { }

            return null;
        }

        private static Transform ExtractTransform(object obj)
        {
            if (obj == null) return null;

            var tr = obj as Transform;
            if (tr != null) return tr;

            try
            {
                var t = Traverse.Create(obj);
                object trObj =
                    (t.Property("Transform") != null ? t.Property("Transform").GetValue() : null) ??
                    (t.Field("Transform") != null ? t.Field("Transform").GetValue() : null) ??
                    (t.Property("Original") != null ? t.Property("Original").GetValue() : null) ??
                    (t.Field("Original") != null ? t.Field("Original").GetValue() : null) ??
                    (t.Property("Anchor") != null ? t.Property("Anchor").GetValue() : null) ??
                    (t.Field("Anchor") != null ? t.Field("Anchor").GetValue() : null);
                return trObj as Transform;
            }
            catch { }

            return null;
        }

#endif

        private static float GetWorld3DExtraOffsetY()
        {
            try
            {
                if (Subtitle.Config.Settings.World3DVerticalOffsetY != null)
                    return Subtitle.Config.Settings.World3DVerticalOffsetY.Value;
            }
            catch { }
            return 0f;
        }

        private static float GetWorld3DScale()
        {
            try
            {
                if (Subtitle.Config.Settings.World3DWorldScale != null)
                    return Mathf.Max(0.0005f, Subtitle.Config.Settings.World3DWorldScale.Value);
            }
            catch { }
            return World3DScaleDefault;
        }

        private static int GetWorld3DMaxVisibleCharacters()
        {
            try
            {
                if (Subtitle.Config.Settings.World3DMaxVisibleCharacters != null)
                    return Mathf.Clamp(Subtitle.Config.Settings.World3DMaxVisibleCharacters.Value, 0, 50);
            }
            catch { }
            return 0;
        }

        private static bool ShouldScaleWorld3DByDistance()
        {
            try
            {
                return Subtitle.Config.Settings.World3DDistanceScaleEnabled != null &&
                    Subtitle.Config.Settings.World3DDistanceScaleEnabled.Value;
            }
            catch { }
            return false;
        }

        private static float GetWorld3DDistanceScaleReference()
        {
            try
            {
                if (Subtitle.Config.Settings.World3DDistanceScaleReferenceMeters != null)
                    return Mathf.Clamp(Subtitle.Config.Settings.World3DDistanceScaleReferenceMeters.Value, 2f, 100f);
            }
            catch { }
            return 15f;
        }

        private static float GetWorld3DDistanceScaleMin()
        {
            try
            {
                if (Subtitle.Config.Settings.World3DDistanceScaleMinMultiplier != null)
                    return Mathf.Clamp(Subtitle.Config.Settings.World3DDistanceScaleMinMultiplier.Value, 0.1f, 1f);
            }
            catch { }
            return 0.6f;
        }

        private static float GetWorld3DDistanceScaleMax()
        {
            try
            {
                if (Subtitle.Config.Settings.World3DDistanceScaleMaxMultiplier != null)
                    return Mathf.Clamp(Subtitle.Config.Settings.World3DDistanceScaleMaxMultiplier.Value, 1f, 8f);
            }
            catch { }
            return 2.5f;
        }

        private static float GetWorld3DMaxWidth()
        {
            try
            {
                if (Subtitle.Config.Settings.World3DMaxWidthPx != null)
                    return Mathf.Clamp(Subtitle.Config.Settings.World3DMaxWidthPx.Value, 120f, 1000f);
            }
            catch { }
            return World3DMaxWidthDefault;
        }

        private static float GetWorld3DPaddingX()
        {
            try
            {
                if (Subtitle.Config.Settings.World3DPaddingX != null)
                    return Mathf.Clamp(Subtitle.Config.Settings.World3DPaddingX.Value, 0f, 80f);
            }
            catch { }
            return World3DPaddingXDefault;
        }

        private static float GetWorld3DPaddingY()
        {
            try
            {
                if (Subtitle.Config.Settings.World3DPaddingY != null)
                    return Mathf.Clamp(Subtitle.Config.Settings.World3DPaddingY.Value, 0f, 50f);
            }
            catch { }
            return World3DPaddingYDefault;
        }

        private static float GetWorld3DMaxDurationSec()
        {
            try
            {
                if (Subtitle.Config.Settings.World3DMaxDurationSec != null)
                    return Mathf.Clamp(Subtitle.Config.Settings.World3DMaxDurationSec.Value, 2f, 60f);
            }
            catch { }
            return World3DMaxDurationSecDefault;
        }

        private static bool ShouldSmoothWorld3D()
        {
            try
            {
                return Subtitle.Config.Settings.World3DSmoothingEnabled != null &&
                    Subtitle.Config.Settings.World3DSmoothingEnabled.Value;
            }
            catch { }
            return false;
        }

        private static float GetWorld3DPositionSmoothSpeed()
        {
            try
            {
                if (Subtitle.Config.Settings.World3DPositionSmoothSpeed != null)
                    return Mathf.Clamp(Subtitle.Config.Settings.World3DPositionSmoothSpeed.Value, 1f, 40f);
            }
            catch { }
            return 16f;
        }

        private static float GetWorld3DRotationSmoothSpeed()
        {
            try
            {
                if (Subtitle.Config.Settings.World3DRotationSmoothSpeed != null)
                    return Mathf.Clamp(Subtitle.Config.Settings.World3DRotationSmoothSpeed.Value, 1f, 40f);
            }
            catch { }
            return 12f;
        }

        private static float GetWorld3DDynamicPixelsPerUnit()
        {
            try
            {
                if (Subtitle.Config.Settings.World3DDynamicPixelsPerUnit != null)
                    return Mathf.Max(1f, Subtitle.Config.Settings.World3DDynamicPixelsPerUnit.Value);
            }
            catch { }
            return World3DDynamicPixelsPerUnitDefault;
        }

        private static float GetWorld3DFaceUpdateInterval()
        {
            try
            {
                if (Subtitle.Config.Settings.World3DFaceUpdateIntervalSec != null)
                    return Mathf.Max(0f, Subtitle.Config.Settings.World3DFaceUpdateIntervalSec.Value);
            }
            catch { }
            return 0f;
        }

        private static float GetWorld3DExtraDurationSec()
        {
            try
            {
                if (Subtitle.Config.Settings.World3DDisplayDelaySec != null)
                    return Mathf.Clamp(Subtitle.Config.Settings.World3DDisplayDelaySec.Value, 0f, 3f);
            }
            catch { }
            return 0f;
        }

        private static int GetWorld3DStackMaxLines()
        {
            try
            {
                if (Subtitle.Config.Settings.World3DStackMaxLines != null)
                    return Mathf.Clamp(Subtitle.Config.Settings.World3DStackMaxLines.Value, 1, 6);
            }
            catch { }
            return World3DStackMaxLinesDefault;
        }

        private static float GetWorld3DStackOffsetY()
        {
            try
            {
                if (Subtitle.Config.Settings.World3DStackOffsetY != null)
                    return Mathf.Max(0.01f, Subtitle.Config.Settings.World3DStackOffsetY.Value);
            }
            catch { }
            return World3DStackOffsetYDefault;
        }

        private static float GetWorld3DFadeInSec()
        {
            try
            {
                if (Subtitle.Config.Settings.World3DFadeInSec != null)
                    return Mathf.Clamp(Subtitle.Config.Settings.World3DFadeInSec.Value, 0f, 1.0f);
            }
            catch { }
            return World3DBubbleRules.DefaultFadeIn;
        }

        private static float GetWorld3DFadeOutSec()
        {
            try
            {
                if (Subtitle.Config.Settings.World3DFadeOutSec != null)
                    return Mathf.Clamp(Subtitle.Config.Settings.World3DFadeOutSec.Value, 0f, 1.5f);
            }
            catch { }
            return World3DBubbleRules.DefaultFadeOut;
        }

        private static string ApplyWorld3DWrap(string src)
        {
            bool wrapEnabled = Subtitle.Config.Settings.World3DWrap != null && Subtitle.Config.Settings.World3DWrap.Value;
            int limit = (Subtitle.Config.Settings.World3DWrapLength != null)
                ? Subtitle.Config.Settings.World3DWrapLength.Value
                : 0;
            return ApplyWrapBySetting(src, wrapEnabled, limit);
        }

        private static bool ShouldFacePlayer()
        {
            try
            {
                if (Subtitle.Config.Settings.World3DFacePlayer != null)
                    return Subtitle.Config.Settings.World3DFacePlayer.Value;
            }
            catch { }
            return true;
        }


        private readonly struct World3DAnchor
        {
            public readonly Transform Transform;
            private readonly float _verticalOffset;
            private readonly BifacialTransform _liveTransform;
            private readonly BifacialTransform _headWithoutAnchor;

            public World3DAnchor(Transform transform, float verticalOffset, BifacialTransform liveTransform,
                BifacialTransform headWithoutAnchor = null)
            {
                Transform = transform;
                _verticalOffset = verticalOffset;
                _liveTransform = liveTransform;
                _headWithoutAnchor = headWithoutAnchor;
            }

            public Vector3 Position => ReadPosition(out _);

            public Vector3 BubblePosition(float extraOffset)
            {
                Vector3 position = ReadPosition(out float verticalOffset);
                return position + Vector3.up * (verticalOffset + extraOffset);
            }

            private Vector3 ReadPosition(out float verticalOffset)
            {
                if (_headWithoutAnchor?.UseImitation == true || _headWithoutAnchor?.Original != null)
                {
                    verticalOffset = World3DHeadOffset;
                    return _headWithoutAnchor.position;
                }

                // PlayerSpirit updates the live position while Original can remain behind.
                verticalOffset = _verticalOffset;
                return _liveTransform?.UseImitation == true ? _liveTransform.position : Transform.position;
            }

            public bool Matches(World3DAnchor other)
            {
                return Transform == other.Transform && _verticalOffset == other._verticalOffset &&
                    UnityCompat.SameObject(_liveTransform, other._liveTransform) &&
                    UnityCompat.SameObject(_headWithoutAnchor, other._headWithoutAnchor);
            }
        }

        private sealed class World3DBubbleGroup
        {
            public readonly IPlayer Speaker;
            public readonly World3DAnchor Anchor;
            public readonly List<World3DBubble> Bubbles = new List<World3DBubble>(4);
            public Vector3 OverlayAnchor;
            public Camera OverlayCamera;
            public float NextOcclusionCheck;
            public bool Occluded;

            public World3DBubbleGroup(IPlayer speaker, World3DAnchor anchor)
            {
                Speaker = speaker;
                Anchor = anchor;
            }

            public void DestroyAll()
            {
                for (int i = 0; i < Bubbles.Count; i++)
                {
                    var b = Bubbles[i];
                    if (b != null) b.Destroy();
                }
                Bubbles.Clear();
            }
        }

        private sealed class World3DBubble
        {
            private static int s_LastLoggedRendererMode = -1;
            private World3DAnchor _anchor;
            private readonly GameObject _root;
            private readonly RectTransform _rootRt;
            private readonly RectTransform _bubbleRt;
            private readonly Image _bg;
            private RectTransform _textRt;
            private Text _text;
            private readonly RectTransform _tmpTextRt;
            private readonly TextMeshProUGUI _tmpText;
            private SubtitleEffectRenderer _effects;
            private readonly CanvasGroup _group;
            private readonly CanvasScaler _scaler;
            private readonly Canvas _canvas; // 创建时缓存，避免每帧 GetComponent
            private float _endTime;
            private float _fadeInSec;
            private float _fadeOutSec;
            private float _fadeInEndTime;
            private float _fadeOutStartTime;
            private float _fadeOutStartAlpha;
            private bool _ignoreDistance;
            private float? _dynamicLimit;
            private float _distanceOpacity;
            private float _combatOpacity = 1f;
            private Text _legacyOriginal;
            private TextAnchor _legacyAlignment;
            private HorizontalWrapMode _legacyWrap;
            private float _legacyOriginalIndent;
            private bool _fadingOutEarly;
            private string _rawText;
            private Color _textColor = Color.white;
            private bool _useTMP;
            private readonly SubtitleMetrics _metrics;
            private float _nextFaceUpdateTime;
            private Quaternion _targetRotation;
            private bool _hasTargetRotation;
            private float _lastAlpha = -1f; // 上次写入的透明度，避免重复赋值弄脏 Canvas
            private float _layoutHeight;
            private float _lastWorldScale = -1f;

            private float _fadeAlpha;
            public bool IsAlive { get { return _root != null; } } // Unity 假空检查

            public World3DBubble(GameObject root, RectTransform rootRt, RectTransform bubbleRt, Image bg,
                RectTransform tmpTextRt, TextMeshProUGUI tmpText,
                CanvasGroup group, CanvasScaler scaler, Canvas canvas, World3DAnchor anchor, SubtitleMetrics metrics)
            {
                _metrics = metrics;
                _root = root;
                _rootRt = rootRt;
                _bubbleRt = bubbleRt;
                _bg = bg;
                _tmpTextRt = tmpTextRt;
                _tmpText = tmpText;
                _group = group;
                _scaler = scaler;
                _canvas = canvas;
                _anchor = anchor;
            }

            // 复用时清理旧角色的朝向和锚点。
            public void Reattach(World3DAnchor anchor)
            {
                _anchor = anchor;
                if (_canvas == null) return;

                _root.transform.SetParent(anchor.Transform, false);
                _root.transform.localRotation = Quaternion.identity;
                _nextFaceUpdateTime = 0f;
                _hasTargetRotation = false;
            }

            // 回池前停用
            public void SuspendEffects() => _effects?.ClearWarp();

            public bool HasVisibleAlpha => _fadeAlpha > 0f && _distanceOpacity > 0f && _combatOpacity > 0f;

            public void UpdateEffects(float now)
            {
                if (_useTMP) _effects?.UpdateDialogue(now);
            }

            public void Deactivate()
            {
                _effects?.Clear();
                if (_root != null) _root.SetActive(false);
            }

            public void Show(string text, Color color, float durationSec, float? dynamicLimit, bool ignoreDistance,
                float combatOpacity, SubtitleEffectPlan effects)
            {
                if (_root == null) return;

                _rawText = text;
                _textColor = color;

                // 每次显示都重应用样式（字体/字号/描边/阴影/背景/换行/分辨率）。
                // 池化复用的气泡创建时才有样式设置，若不重应用会一直沿用回收前的旧样式
                // （曾表现为局内改字体后气泡仍是旧字体，直到重开战局清空对象池）。
                // ApplyStyle 不改文本颜色，上面的 color 赋值不受影响。
                ApplyStyle();

                float now = Time.unscaledTime;
                if (effects != null)
                {
                    if (_effects == null) _effects = new SubtitleEffectRenderer(_tmpText, Subtitle.Api.SubtitleEffectChannel.World3D);
                    _effects.SetPlan(effects, now, _root.GetInstanceID());
                }
                float dur = durationSec;
                if (float.IsNaN(dur) || float.IsInfinity(dur) || dur <= 0f)
                    dur = 2.5f;
                else if (dur > GetWorld3DMaxDurationSec())
                    dur = GetWorld3DMaxDurationSec();
                _endTime = now + dur;
                _fadeInSec = GetWorld3DFadeInSec();
                _fadeOutSec = GetWorld3DFadeOutSec();
                _fadeInEndTime = now + Mathf.Max(0f, _fadeInSec);
                _fadeOutStartTime = _endTime - Mathf.Max(0f, _fadeOutSec);
                if (_fadeOutStartTime < now) _fadeOutStartTime = now;

                _fadeOutStartAlpha = 1f;
                _ignoreDistance = ignoreDistance;
                _dynamicLimit = dynamicLimit;
                _distanceOpacity = 1f;
                _combatOpacity = combatOpacity;
                _fadingOutEarly = false;
                _fadeAlpha = _fadeInSec > 0f ? 0f : 1f;
                SetOpacity(_canvas == null ? 0f : _fadeAlpha);
                if (!_root.activeSelf) _root.SetActive(true);
                UpdateEffects(now);
            }

            public bool PrepareEffectLayer()
            {
                if (_tmpText == null || _root == null || _root.activeSelf || !_tmpText.gameObject.activeSelf) return false;
                if (_effects == null) _effects = new SubtitleEffectRenderer(_tmpText, Subtitle.Api.SubtitleEffectChannel.World3D);
                _effects.PrepareBaseLayer();
                return true;
            }

            // Most bubbles use TMP for their entire lifetime. Create the UGUI
            // fallback only on demand, retaining it for later language switches.
            private void EnsureLegacyText()
            {
                if (_text != null) return;
                var go = UnityCompat.CreateGameObject("TextLegacy", typeof(RectTransform), typeof(Text));
                _textRt = go.GetComponent<RectTransform>();
                _textRt.SetParent(_bubbleRt, false);
                _textRt.SetAsFirstSibling();
                _textRt.anchorMin = _textRt.anchorMax = _textRt.pivot = new Vector2(.5f, .5f);
                _text = go.GetComponent<Text>();
                _text.verticalOverflow = VerticalWrapMode.Overflow;
                _text.supportRichText = true;
                _text.raycastTarget = false;
            }

            public void PrimeFont(string digits)
            {
                if (_tmpText == null || _root == null || _root.activeSelf) return;
                bool useTmp = Subtitle.Config.Settings.ApplyWorld3DTMPOverrides(_tmpText, digits);
                _tmpText.text = string.Empty;
                if (!useTmp) EnsureLegacyText();
                if (_text != null) _text.gameObject.SetActive(!useTmp);
                _tmpText.gameObject.SetActive(useTmp);
                ApplyBackground();
                ApplyResolution();
                _useTMP = useTmp;
                if (useTmp) UpdateLayout(preparing: true);
            }

            public void ApplyStyle()
            {
                if (_tmpText == null) return;
                using (SubtitlePerformance.Measure(PerfPart.TextStyle))
                    SetContent();
                using (SubtitlePerformance.Measure(PerfPart.Layout))
                {
                    ApplyResolution();
                    ApplyBackground();
                    UpdateLayout();
                }
            }

            private void SetContent()
            {
                string displayText = _rawText != null ? ApplyWorld3DWrap(_rawText) : string.Empty;
                bool useTMP = Subtitle.Config.Settings.ApplyWorld3DTMPOverrides(_tmpText, displayText);
                SelectTextRenderer(displayText, useTMP);
            }

            private void SelectTextRenderer(string displayText, bool useTMP)
            {
                _useTMP = useTMP;
                if (!_useTMP) EnsureLegacyText();
                if (_legacyOriginal != null && _legacyOriginal.gameObject.activeSelf)
                {
                    _legacyOriginal.gameObject.SetActive(false);
                    _text.alignment = _legacyAlignment;
                    _text.horizontalOverflow = _legacyWrap;
                }
                // TMP 已成功时不解析旧 Text 字体，避免为隐藏的回退组件创建动态系统字体。
                if (!_useTMP)
                    Subtitle.Config.Settings.ApplyWorld3DTextOverrides(_text);
                int rendererMode = _useTMP ? 1 : 0;
                if (rendererMode != s_LastLoggedRendererMode && Subtitle.Config.Settings.VoiceEventDebugLog?.Value == true)
                {
                    s_LastLoggedRendererMode = rendererMode;
                    Subtitle.Plugin.Log?.LogInfo(_useTMP
                        ? "[World3D] Text renderer switched to TMP SDF."
                        : "[World3D] Text renderer switched to legacy UGUI Text fallback.");
                }
                if (_text != null && _text.gameObject.activeSelf == _useTMP) _text.gameObject.SetActive(!_useTMP);
                if (_tmpText.gameObject.activeSelf != _useTMP) _tmpText.gameObject.SetActive(_useTMP);
                _effects?.InvalidateStyle();
                if (!_useTMP) _effects?.ClearWarp();

                if (_useTMP)
                {
                    if (BilingualSubtitles.HasSecondary(displayText))
                    {
                        _tmpText.enableWordWrapping = true;
                        _tmpText.text = SubtitleChannelFonts.AlignBilingual(_tmpText, _tmpText.text, GetWorld3DMaxWidth());
                    }
                    _tmpText.color = _textColor;
                }
                else
                {
                    _text.color = _textColor;
                    _text.text = displayText;
                    if (BilingualSubtitles.TrySplit(displayText, out string primary, out string original, out string prefix))
                        SetLegacyBilingual(primary, original, prefix);
                }
            }

            private void SetLegacyBilingual(string primary, string original, string prefix)
            {
                if (_legacyOriginal == null)
                {
                    var go = UnityCompat.CreateGameObject("OriginalText", typeof(RectTransform), typeof(Text));
                    go.transform.SetParent(_bubbleRt, false);
                    _legacyOriginal = go.GetComponent<Text>();
                    _legacyOriginal.supportRichText = true;
                    _legacyOriginal.raycastTarget = false;
                    _legacyOriginal.verticalOverflow = VerticalWrapMode.Overflow;
                }
                Subtitle.Config.Settings.ApplyWorld3DTextOverrides(_legacyOriginal);
                _legacyOriginal.fontSize = Mathf.Max(1, Mathf.RoundToInt(_text.fontSize * BilingualSubtitles.SecondaryScale));
                _legacyOriginal.color = _textColor;
                _legacyOriginal.text = original;
                _legacyOriginal.horizontalOverflow = HorizontalWrapMode.Wrap;
                _legacyOriginal.alignment = TextAnchor.UpperLeft;
                _legacyAlignment = _text.alignment;
                _legacyWrap = _text.horizontalOverflow;
                _text.alignment = TextAnchor.UpperLeft;
                _text.horizontalOverflow = HorizontalWrapMode.Wrap;
                _legacyOriginalIndent = 0f;
                if (prefix.Length > 0 && _text.font != null)
                {
                    _text.text = prefix;
                    _legacyOriginalIndent = _text.preferredWidth;
                    if (_legacyOriginalIndent > GetWorld3DMaxWidth() - _text.fontSize * 2f)
                    {
                        primary = primary.Insert(prefix.Length, "\n");
                        _legacyOriginalIndent = 0f;
                    }
                }
                _text.text = primary;
                _legacyOriginal.gameObject.SetActive(true);
            }

            public void ApplyOffset(float stackOffsetY, float extraOffsetY)
            {
                if (_root != null && _anchor.Transform != null)
                    _root.transform.position = _anchor.BubblePosition(extraOffsetY + stackOffsetY);
            }

            public void UpdateWorldPosition(float now, Camera cam, float stackOffsetY, World3DSettingsSnapshot snap)
            {
                SetOpacity(_fadeAlpha * _distanceOpacity);

                if (_anchor.Transform != null)
                {
                    Vector3 targetPosition = _anchor.BubblePosition(snap.ExtraOffsetY + stackOffsetY);
                    if (snap.SmoothingEnabled)
                    {
                        float positionT = 1f - Mathf.Exp(-snap.PositionSmoothSpeed * Time.unscaledDeltaTime);
                        _root.transform.position = Vector3.Lerp(_root.transform.position, targetPosition, positionT);
                    }
                    else
                    {
                        _root.transform.position = targetPosition;
                    }
                }
                ApplyDistanceScale(cam, snap);

                if (cam != null && snap.FacePlayer)
                {
                    float interval = snap.FaceUpdateInterval;
                    if (interval <= 0f || now >= _nextFaceUpdateTime)
                    {
                        var dir = cam.transform.position - _root.transform.position;
                        if (dir.sqrMagnitude > 0.0001f)
                        {
                            _targetRotation = Quaternion.LookRotation(dir, Vector3.up);
                            _hasTargetRotation = true;
                        }
                        _nextFaceUpdateTime = interval <= 0f ? now : now + interval;
                    }

                    if (_hasTargetRotation)
                    {
                        if (snap.SmoothingEnabled)
                        {
                            float rotationT = 1f - Mathf.Exp(-snap.RotationSmoothSpeed * Time.unscaledDeltaTime);
                            _root.transform.rotation = Quaternion.Slerp(_root.transform.rotation, _targetRotation, rotationT);
                        }
                        else
                        {
                            _root.transform.rotation = _targetRotation;
                        }
                    }

                    if (_canvas != null && _canvas.worldCamera != cam)
                        _canvas.worldCamera = cam;
                }
            }

            public void UpdateDistanceOpacity(float? distance, float minimum, float fixedMaximum, bool useDynamic,
                float combatOpacity)
            {
                _combatOpacity = combatOpacity;
                float maximum = DynamicHearingRange.ResolveChannelLimit(fixedMaximum, _dynamicLimit, !useDynamic);
                bool visible = _ignoreDistance || !distance.HasValue ||
                    World3DBubbleRules.IsInRange(distance.Value, minimum, maximum);
                float target = visible ? 1f : 0f;
                if (_distanceOpacity == target) return;
                _distanceOpacity = Mathf.MoveTowards(_distanceOpacity, target,
                    Time.unscaledDeltaTime / (visible ? World3DBubbleRules.DefaultFadeIn : World3DBubbleRules.DefaultFadeOut));
            }

            public bool BeginEarlyFadeOut(float now)
            {
                if (_fadingOutEarly) return true;
                if (_fadeOutSec <= 0f || _fadeAlpha <= 0f || now >= _endTime) return false;

                _fadeOutStartAlpha = _fadeAlpha;
                _fadeOutStartTime = now;
                _endTime = Mathf.Min(_endTime, now + _fadeOutSec);
                _fadeOutSec = _endTime - now;
                _fadingOutEarly = true;
                return true;
            }

            public bool UpdateLifetime(float now)
            {
                if (_root == null || _anchor.Transform == null || !(now < _endTime)) return false;

                _fadeAlpha = 1f;
                if (_fadeInSec > 0f && now < _fadeInEndTime)
                    _fadeAlpha = World3DBubbleRules.SmoothOpacity(1f - (_fadeInEndTime - now) / _fadeInSec);
                if (_fadeOutSec > 0f && now >= _fadeOutStartTime)
                    _fadeAlpha = Mathf.Min(_fadeAlpha, _fadeOutStartAlpha * World3DBubbleRules.SmoothOpacity((_endTime - now) / _fadeOutSec));
                return true;
            }

            private void SetOpacity(float alpha)
            {
                alpha *= _combatOpacity;
                if (_lastAlpha == alpha) return;
                _group.alpha = alpha;
                _lastAlpha = alpha;
            }

            public void HideOverlay() => SetOpacity(0f);

            public float PlaceOnOverlay(Vector2 position, float scale)
            {
                SetOpacity(_fadeAlpha * _distanceOpacity);

                if (_rootRt.anchoredPosition != position)
                    _rootRt.anchoredPosition = position;
                if (Mathf.Abs(scale - _lastWorldScale) > .001f)
                {
                    _rootRt.localScale = new Vector3(scale, scale, 1f);
                    _lastWorldScale = scale;
                }
                return _layoutHeight * _lastWorldScale;
            }

            private void ApplyResolution()
            {
                if (_scaler == null) return;
                float scale = GetWorld3DScale();
                _root.transform.localScale = new Vector3(-scale, scale, scale);
                _lastWorldScale = scale;
                _scaler.dynamicPixelsPerUnit = GetWorld3DDynamicPixelsPerUnit();
            }

            private void ApplyDistanceScale(Camera cam, World3DSettingsSnapshot snap)
            {
                if (_root == null) return;
                float distance = cam != null
                    ? Vector3.Distance(cam.transform.position, _root.transform.position)
                    : snap.DistanceScaleReference;
                float scale = snap.ShrinkWithDistance && cam != null
                    ? Mathf.Max(.0005f, snap.BaseScale * (distance / snap.ShrinkStart) *
                        World3DBubbleRules.DistanceMultiplier(distance, snap.ShrinkStart, snap.ShrinkMinimum))
                    : GetWorld3DDistanceAdjustedScale(distance, snap);
                if (Mathf.Abs(scale - _lastWorldScale) < 0.00001f) return;
                _root.transform.localScale = new Vector3(-scale, scale, scale);
                _lastWorldScale = scale;
            }

            private void UpdateLayout(bool preparing = false)
            {
                float maxWidth = GetWorld3DMaxWidth();
                RectTransform activeTextRt = _useTMP ? _tmpTextRt : _textRt;
                // TMP measures with an explicit width. Its centered rect was
                // initialized on creation and never uses the legacy split layout.
                if (!_useTMP)
                {
                    activeTextRt.anchorMin = activeTextRt.anchorMax = activeTextRt.pivot = new Vector2(.5f, .5f);
                    activeTextRt.anchoredPosition = Vector2.zero;
                    activeTextRt.sizeDelta = new Vector2(maxWidth, 0f);
                }

                // Both renderers measure directly. The text node has no layout controller.
                float preferredWidth;
                float preferredHeight;
                if (_useTMP)
                {
                    Vector2 preferred = preparing ? _metrics.PrepareRow(_tmpText) : _metrics.Measure(_tmpText, maxWidth);
                    preferredWidth = preferred.x;
                    preferredHeight = preferred.y;
                }
                else
                {
                    preferredWidth = _text.preferredWidth;
                    preferredHeight = _text.preferredHeight;
                    if (_legacyOriginal != null && _legacyOriginal.gameObject.activeSelf)
                    {
                        var originalRect = _legacyOriginal.rectTransform;
                        originalRect.sizeDelta = new Vector2(Mathf.Max(1f, maxWidth - _legacyOriginalIndent), 0f);
                        float originalHeight = _legacyOriginal.preferredHeight;
                        preferredWidth = Mathf.Max(preferredWidth, _legacyOriginalIndent + _legacyOriginal.preferredWidth);
                        float contentWidth = Mathf.Clamp(preferredWidth, 10f, maxWidth);
                        var leftTop = new Vector2(0f, 1f);
                        activeTextRt.anchorMin = activeTextRt.anchorMax = activeTextRt.pivot = leftTop;
                        activeTextRt.anchoredPosition = new Vector2(GetWorld3DPaddingX(), -GetWorld3DPaddingY());
                        originalRect.anchorMin = originalRect.anchorMax = originalRect.pivot = leftTop;
                        originalRect.anchoredPosition = activeTextRt.anchoredPosition + new Vector2(_legacyOriginalIndent, -preferredHeight);
                        originalRect.sizeDelta = new Vector2(Mathf.Max(1f, contentWidth - _legacyOriginalIndent), originalHeight);
                        preferredHeight += originalHeight;
                    }
                }
                float textWidth = Mathf.Min(preferredWidth, maxWidth);
                float textHeight = preferredHeight;

                textWidth = Mathf.Max(10f, textWidth);
                textHeight = Mathf.Max(10f, textHeight);

                activeTextRt.sizeDelta = new Vector2(textWidth, textHeight);

                float bubbleW = textWidth + GetWorld3DPaddingX() * 2f;
                float bubbleH = textHeight + GetWorld3DPaddingY() * 2f;

                _bubbleRt.sizeDelta = new Vector2(bubbleW, bubbleH);
                _rootRt.sizeDelta = new Vector2(bubbleW, bubbleH);
                _layoutHeight = bubbleH;
            }

            public void Destroy()
            {
                _effects?.Clear();
                if (_root != null)
                    Object.Destroy(_root);
            }

            private void ApplyBackground()
            {
                if (_bg == null) return;
                bool enabled = true;
                try
                {
                    if (Subtitle.Config.Settings.World3DBGEnabled != null)
                        enabled = Subtitle.Config.Settings.World3DBGEnabled.Value;
                }
                catch { }
                _bg.enabled = enabled;
                if (!enabled) return;

                try
                {
                    if (Subtitle.Config.Settings.World3DBGColor != null)
                        _bg.color = Subtitle.Config.Settings.World3DBGColor.Value;
                }
                catch { }
            }
        }

        private static float GetWorld3DDistanceAdjustedScale(float distance, World3DSettingsSnapshot snap)
        {
            float multiplier = snap.DistanceScaleEnabled
                ? Mathf.Clamp(distance / Mathf.Max(.01f, snap.DistanceScaleReference), snap.DistanceScaleMin, snap.DistanceScaleMax)
                : 1f;
            return Mathf.Max(.0005f, snap.BaseScale * multiplier);
        }

        private void UpdateWorld3DStack(World3DBubbleGroup group)
        {
            if (group == null) return;
            float stackOffset = _w3dSnap.StackOffsetY;
            for (int i = 0; i < group.Bubbles.Count; i++)
            {
                var bubble = group.Bubbles[i];
                if (bubble != null)
                    bubble.ApplyOffset(stackOffset * i, _w3dSnap.ExtraOffsetY);
            }
        }
    }
}
