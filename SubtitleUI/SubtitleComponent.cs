using TMPro;
using Subtitle.Utils;
#if GAME_IL2CPP
using BepInEx.Unity.IL2CPP.Utils;
#endif
using EFT.UI;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using static SubtitleSystem.TextStyle;
using SubtitleSystem;

namespace SubtitleSystem
{
    public partial class SubtitleManager : MonoBehaviour
    {
#if GAME_IL2CPP
        public SubtitleManager(System.IntPtr pointer) : base(pointer) { }

        internal static void RegisterLineComponents()
        {
            Il2CppInterop.Runtime.Injection.ClassInjector.RegisterTypeInIl2Cpp<SubtitleRawText>();
            Il2CppInterop.Runtime.Injection.ClassInjector.RegisterTypeInIl2Cpp<SubtitleMarqueeState>();
            Il2CppInterop.Runtime.Injection.ClassInjector.RegisterTypeInIl2Cpp<SubtitleLineState>();
        }
#endif
        // 单例模式实例，用于全局访问 SubtitleManager
        private static SubtitleManager _instance;

        // 字幕面板和当前显示行列表
        private GameObject _subtitlePanel; // 字幕面板对象
#if GAME_IL2CPP || GAME_4_1
        private float _stackNaturalY;
        private float _narrationReserveOffset;
#endif
        private readonly Stack<GameObject> _linePool = new Stack<GameObject>(); // 字幕行对象池（减少 GC）
        private readonly List<GameObject> _activeLines = new List<GameObject>(); // 当前显示的字幕行
        private List<SubtitlePlayback> _battlePlayback;

        // 纯播放状态由战局会话持有，BattleUI 重建时可以用原来的时间轴恢复。
        internal sealed class SubtitlePlayback
        {
            internal string Text;
            internal Color Color;
            internal SubtitleEffectPlan Effects;
            internal long Sequence;
            internal int Priority;
            internal float VoiceDuration, StartedAt, StartedAtUnscaled, FadeIn, HoldDuration;
            internal float MarqueeUntil;

            internal float Elapsed => VoiceDuration > 0f && !float.IsInfinity(VoiceDuration)
                ? Time.unscaledTime - StartedAtUnscaled
                : Time.time - StartedAt;

            internal bool IsComplete(float elapsed) => elapsed >= Mathf.Max(FadeIn + HoldDuration, MarqueeUntil);
        }

        // 常量定义，用于控制字幕行为
        private const float FadeInTimeDefault = 0.15f; // 字幕淡入与行高展开默认时间
        private const float FadeOutTimeDefault = 0.25f; // 字幕淡出与行高收缩默认时间
        private const float LineDuration = 3.0f; // 兜底默认：未传入时使用
        private const int MaxVisibleLinesDefault = 4; // 最多可见的字幕行数默认值
        private const int MaxExitingLines = 2; // 极端并发时最多保留的过渡退出行

        // 超长滚动（marquee）相关常量
        private const float MarqueeEndHoldSecDefault = 0.8f;          // 滚动到句尾后的默认停留时间
        private const float MarqueeSpeedPerFontSizeDefault = 2.5f;    // 默认滚动速度 = 字号 × 此系数（px/秒）
        private const float MarqueeMinSpeedPx = 10f;           // 滚动速度下限（防除零/过慢）

        // 文本测量余量：加粗等渲染的实际宽度/高度可能比 TextGenerator 一次性估计略大，
        // 适当放宽保证“文本一定装得进盒子”（修复：不换行时台词超出背景框 / 换行时台词被截断）
        private const float MeasureSlackMinX = 2f;             // 宽度最小余量（px）
        private const float MeasureSlackRatioX = 0.05f;        // 宽度比例余量（按测量宽的 5%）
        private const float MeasureSlackY = 2f;                // 高度余量（吸收行高取整误差）

        // 位置相关
        private float _stackBottomOffsetPercent = 0.12f; // 默认 12%

        private sealed class SubtitleRawText : MonoBehaviour
        {
#if GAME_IL2CPP
            public SubtitleRawText(System.IntPtr pointer) : base(pointer) { }
#endif
            public string Value;
            internal SubtitleEffectRenderer DanmakuEffects;
            private void OnDisable() => DanmakuEffects?.Clear();
        }

        // 超长滚动的几何信息随行复用，重新排版时继续使用该行原来的播放起点。
        private sealed class SubtitleMarqueeState : MonoBehaviour
        {
#if GAME_IL2CPP
            public SubtitleMarqueeState(System.IntPtr pointer) : base(pointer) { }
#endif
            public bool Active;
            public RectTransform TextRect;
            public RectTransform OriginalRect;
            public float StartX, EndX, Y, EndHold;
            public float OriginalStartX, OriginalEndX, OriginalY;
            internal SubtitleMarqueeTiming Timing;
        }

        // 字幕行生命周期状态随对象池复用；版本号用于让旧协程安全退出
        private sealed class SubtitleLineState : MonoBehaviour
        {
#if GAME_IL2CPP
            public SubtitleLineState(System.IntPtr pointer) : base(pointer) { }
#endif
            public int Version;
            internal SubtitlePlayback Playback;
            public int Priority => Playback.Priority;
            public long Sequence => Playback.Sequence;
            public float TargetHeight;
            public TextMeshProUGUI Primary, Original;
            public int CheckSizeAfterFrame;
            public bool HeightAnimating;
            public bool Exiting;
            internal SubtitleEffectRenderer Effects;
            internal SubtitleRowCenter Center;
            private void OnDestroy() => Effects?.Clear();
        }

        private readonly SubtitleMetrics _rowMetrics = new SubtitleMetrics();
        private readonly SubtitleMetrics _bubbleMetrics = new SubtitleMetrics();
        private long _lineSequence;

        // 单例访问器
        public static SubtitleManager Instance => _instance;

        internal Newtonsoft.Json.Linq.JObject PlaybackState() => new Newtonsoft.Json.Linq.JObject {
            ["canvas"] = _canvas?.IsVisible == true, ["hudHidden"] = _hudHidden,
            ["stackAlpha"] = _stackCombatGroup != null ? _stackCombatGroup.alpha : 1f,
            ["danmakuAlpha"] = _danmakuGroup != null ? _danmakuGroup.alpha : 1f,
            ["bubbleCombatAlpha"] = _combatVisibility.World3DOpacity,
            ["bubbleCanvas"] = _world3dOverlay != null && _world3dOverlay.isActiveAndEnabled,
            ["rowPool"] = _linePool.Count, ["danmakuPool"] = _pool.Count,
            ["bubblePool"] = _world3dPool.Count, ["activeLines"] = _activeLines.Count,
            ["queued"] = _danmakuQueue.Count, ["speakers"] = _world3dBubbles.Count
        };

        internal void SampleResources()
        {
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            SubtitlePerformance.PendingResources(now)?.Record(SubtitlePerformance.Frames, now,
                _linePool.Count, _pool.Count, _world3dPool.Count, _activeLines.Count,
                _danmakuQueue.Count, _world3dBubbles.Count);
        }

        internal string GetDiagnosticsSummary()
        {
            return Subtitle.Utils.I18n.Format("Diagnostic.Runtime", "字幕行：{0}；弹幕队列：{1}；3D 角色：{2}",
                _activeLines.Count, _danmakuQueue.Count, _world3dBubbles.Count);
        }

        // Destroy 在帧末才执行；主动退休时立即释放单例并停止旧实例更新。
        internal void ReleaseInstance()
        {
            if (UnityCompat.SameObject(_instance, this))
            {
                _instance = null;
                SubtitlePerformance.MarkBoundary(SubtitlePerformance.Boundary.ViewReleased);
            }
            gameObject.SetActive(false);
        }

        private void Awake()
        {
            // 如果实例未初始化，则初始化；否则销毁重复实例
            if (_instance == null)
            {
                _instance = this;
                InitializePanel(); // 初始化字幕面板
                SubtitlePerformance.MarkBoundary(SubtitlePerformance.Boundary.ViewCreated);
            }
            else
            {
                Destroy(gameObject);
            }
        }

        private void ApplyStackSettings()
        {
            try
            {
                float p = 0.12f;
                if (Subtitle.Config.Settings.SubtitleLayoutStackOffsetPercent != null)
                    p = Subtitle.Config.Settings.SubtitleLayoutStackOffsetPercent.Value;
                _stackBottomOffsetPercent = Mathf.Clamp01(p);
                if (_stackBottomOffsetPercent > 0.5f) _stackBottomOffsetPercent = 0.5f;
            }
            catch { _stackBottomOffsetPercent = 0.12f; }
        }

        private static TextAnchor ParseLayoutAnchor(string raw)
        {
            TextAnchor ta;
            if (!string.IsNullOrEmpty(raw) && SubtitleSystem.EnumUtil.TryParseTextAnchor(raw, out ta))
                return ta;
            return TextAnchor.LowerCenter;
        }

        private static float AnchorY(TextAnchor ta)
        {
            switch (ta)
            {
                case TextAnchor.UpperLeft:
                case TextAnchor.UpperCenter:
                case TextAnchor.UpperRight:
                    return 1f;
                case TextAnchor.MiddleLeft:
                case TextAnchor.MiddleCenter:
                case TextAnchor.MiddleRight:
                    return 0.5f;
                default:
                    return 0f;
            }
        }

        private static bool IsLeft(TextAnchor ta)
        {
            return ta == TextAnchor.UpperLeft || ta == TextAnchor.MiddleLeft || ta == TextAnchor.LowerLeft;
        }

        private static bool IsRight(TextAnchor ta)
        {
            return ta == TextAnchor.UpperRight || ta == TextAnchor.MiddleRight || ta == TextAnchor.LowerRight;
        }

        private static bool IsUpper(TextAnchor ta)
        {
            return ta == TextAnchor.UpperLeft || ta == TextAnchor.UpperCenter || ta == TextAnchor.UpperRight;
        }

        public void ApplySubtitleLayoutSettings()
        {
            if (_subtitlePanel == null) return;

            ApplyStackSettings();

            var layout = Subtitle.Config.Settings.BuildSubtitleLayoutSpec();
            bool custom = Subtitle.Config.Settings.SubtitleLayoutAnchor?.Value == Subtitle.Config.Settings.TextAnchorOption.Custom;
            var anchor = custom ? TextAnchor.MiddleCenter : ParseLayoutAnchor(layout != null ? layout.anchor : null);

            float offsetX = 0f;
            float offsetY = 0f;
            if (layout != null && layout.offset != null)
            {
                if (layout.offset.Length > 0) offsetX = (float)layout.offset[0];
                if (layout.offset.Length > 1) offsetY = (float)layout.offset[1];
            }

            float safeX = 0f;
            float safeY = 0f;
            if (layout != null && layout.safeArea)
            {
                var safe = Subtitle.Utils.UnityCompat.GetScreenSafeArea();
                var canvas = GetComponentInParent<Canvas>();
                float scale = canvas != null && canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;
                float leftPad = safe.xMin / scale;
                float rightPad = Mathf.Max(0f, Screen.width - safe.xMax) / scale;
                float bottomPad = safe.yMin / scale;
                float topPad = Mathf.Max(0f, Screen.height - safe.yMax) / scale;

                if (IsLeft(anchor)) safeX += leftPad;
                else if (IsRight(anchor)) safeX -= rightPad;

                if (IsUpper(anchor)) safeY -= topPad;
                else if (AnchorY(anchor) <= 0.001f) safeY += bottomPad;
            }

            var selfRt = GetComponent<RectTransform>();
            float parentH = selfRt != null ? selfRt.rect.height : Screen.height;
            float baseY = AnchorY(anchor) <= 0.001f ? Mathf.Round(parentH * _stackBottomOffsetPercent) : 0f;

            var rt = _subtitlePanel.GetComponent<RectTransform>();
            if (rt != null)
            {
                float ay = AnchorY(anchor);
                rt.anchorMin = new Vector2(0f, ay);
                rt.anchorMax = new Vector2(1f, ay);
                rt.pivot = new Vector2(0.5f, ay);
                rt.anchoredPosition = new Vector2(offsetX + safeX, baseY + offsetY + safeY);
                if (custom)
                {
                    var position = Subtitle.SettingsUI.HudLayout.CustomSubtitlePosition();
                    rt.anchorMin = new Vector2(0f, position.y);
                    rt.anchorMax = new Vector2(1f, position.y);
                    rt.anchoredPosition = new Vector2((position.x - .5f) * (selfRt != null ? selfRt.rect.width : Screen.width), 0f);
                }
#if GAME_IL2CPP || GAME_4_1
                _stackNaturalY = rt.anchoredPosition.y;
                _narrationReserveOffset = 0f;
#endif
            }

            var vlg = _subtitlePanel.GetComponent<VerticalLayoutGroup>();
            if (vlg != null)
            {
                vlg.childAlignment = anchor;

                float styleLineSpacing = (Subtitle.Config.Settings.SubtitleLayoutLineSpacing != null)
                    ? Subtitle.Config.Settings.SubtitleLayoutLineSpacing.Value
                    : 0f;
                vlg.spacing = styleLineSpacing + GetSubtitleStyleMarginY() * 2f;
            }

            _stackLayoutDirty = true;
        }

#if GAME_IL2CPP || GAME_4_1
        internal void ReserveNativeNarrationSpace(float screenBottom, float screenTop)
        {
            if (_subtitlePanel == null || (screenTop <= 0f && _narrationReserveOffset == 0f)) return;
            var panel = _subtitlePanel.GetComponent<RectTransform>();
            float offset = 0f;
#if GAME_IL2CPP
            if (screenTop > 0f && _subtitlePanel.activeInHierarchy && panel.parent.TryCast<RectTransform>() is RectTransform parent)
#else
            if (screenTop > 0f && _subtitlePanel.activeInHierarchy && panel.parent is RectTransform parent)
#endif
            {
                var canvas = _subtitlePanel.GetComponentInParent<Canvas>();
                Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, new Vector2(Screen.width * .5f, screenTop), cam, out var upper) &&
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, new Vector2(Screen.width * .5f, screenBottom), cam, out var lower))
                {
                    float naturalBottom = parent.rect.yMin + parent.rect.height * panel.anchorMin.y +
                        _stackNaturalY - panel.rect.height * panel.pivot.y;
                    float naturalTop = naturalBottom + panel.rect.height;
                    if (naturalBottom < upper.y && naturalTop > lower.y) offset = upper.y - naturalBottom;
                }
            }
            if (Mathf.Approximately(offset, _narrationReserveOffset)) return;
            _narrationReserveOffset = offset;
            panel.anchoredPosition = new Vector2(panel.anchoredPosition.x, _stackNaturalY + offset);
        }
#endif

        // 初始化字幕面板
        private void InitializePanel()
        {
            var selfRt = GetComponent<RectTransform>();
            if (selfRt != null)
            {
                selfRt.anchorMin = new Vector2(0f, 0f);
                selfRt.anchorMax = new Vector2(1f, 1f);
                selfRt.pivot = new Vector2(0.5f, 0.5f);
                selfRt.sizeDelta = Vector2.zero;
                selfRt.anchoredPosition = Vector2.zero;
            }
            _subtitlePanel = new GameObject("SubtitleStackPanel");
            _subtitlePanel.transform.SetParent(transform, false);
            _stackCombatGroup = _subtitlePanel.AddComponent<CanvasGroup>();
            _stackCombatGroup.interactable = false;
            _stackCombatGroup.blocksRaycasts = false;

            // —— 底部堆叠字幕面板（拉满宽度，锚到底部）——
            var rectTransform = _subtitlePanel.AddComponent<RectTransform>();
            rectTransform.anchorMin = new Vector2(0f, 0f);    // 底部左
            rectTransform.anchorMax = new Vector2(1f, 0f);    // 底部右（水平拉伸）
            rectTransform.pivot = new Vector2(0.5f, 0f);  // 以“底边”为基准
            rectTransform.sizeDelta = new Vector2(0f, 240f);  // 高度给个能容 3~4 行的值
                                                              // 用“距屏幕底部的百分比”来抬高（默认 12%）
            ApplyStackSettings();

            // 添加背景图像并设置颜色（可选）
            var panelImage = _subtitlePanel.AddComponent<Image>();

            //panelImage.color = new Color(0, 0, 0, 0.5f); // 半透明黑色背景
            panelImage.color = new Color(0, 0, 0, 0); // 透明背景
            panelImage.raycastTarget = false; // 全透明背景不拦截点击

            // ★关键：布局器（从下往上堆）
            var vlg = _subtitlePanel.GetComponent<VerticalLayoutGroup>();
            if (vlg == null) vlg = _subtitlePanel.AddComponent<VerticalLayoutGroup>();

            vlg.childControlWidth = false;        // 不强行拉满宽度（我们要根据测量宽度左右延展）
            vlg.childControlHeight = true;        // 让 VLG 接管子项高度（关键）
            vlg.childForceExpandWidth = false;
            vlg.childForceExpandHeight = false;
            vlg.childAlignment = TextAnchor.LowerCenter; // 从下方居中堆叠
            vlg.padding = new RectOffset(6, 6, 6, 6);

            var fitter = _subtitlePanel.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            EnforceSubtitleVisibleLimit();
            ApplySubtitleLayoutSettings();

            _subtitlePanel.SetActive(true);
            // 并列初始化弹幕层（如果没初始化过）
            InitializeDanmakuLayer();
        }

        private int _lastW = -1, _lastH = -1;
        private void LateUpdate()
        {
            if (_subtitlePanel == null) return;
            bool resized = _lastW != Screen.width || _lastH != Screen.height;
            bool reflow = resized && _lastW >= 0;
            if (resized)
            {
                _rowMetrics.Clear();
                _bubbleMetrics.Clear();
                _lastW = Screen.width; _lastH = Screen.height;
                ApplySubtitleLayoutSettings();
            }
            using (SubtitlePerformance.Measure(PerfPart.Observer))
            {
                SyncHudVisibility();
                UpdateCombatVisibility();
            }
            if (_world3dBubbles.Count != 0)
            {
                if (SubtitlePerformance.Enabled)
                {
                    using (SubtitlePerformance.Measure(PerfPart.Bubble))
                    using (SubtitlePerformance.Measure(PerfPart.BubbleUpdate))
                        UpdateWorld3DBubbles();
                }
                else UpdateWorld3DBubbles();
            }
            if (_activeLines.Count != 0)
            {
                if (SubtitlePerformance.Enabled)
                {
                    using (SubtitlePerformance.Measure(PerfPart.Stack))
                    using (SubtitlePerformance.Measure(PerfPart.StackUpdate))
                        UpdateSubtitleLines(reflow);
                }
                else UpdateSubtitleLines(reflow);
            }
            if (_warmStep < WarmSteps && _battlePlayback != null && Time.frameCount >= _nextWarmFrame)
                WarmIdlePool();
            if (_stackLayoutDirty)
            {
                _stackLayoutDirty = false;
                LayoutRebuilder.MarkLayoutForRebuild(_subtitlePanel.GetComponent<RectTransform>());
            }
        }

        internal void CapturePreparation(SubtitlePerformance.DispatchSample sample)
        {
#if GAME_IL2CPP
            sample.MenuMethods = "n/a";
#else
            sample.MenuMethods = Subtitle.VoiceMethodWarmup.Status;
#endif
            sample.PoolStep = _warmStep;
            sample.PoolSteps = WarmSteps;
            sample.Rows = _linePool.Count;
            sample.DanmakuItems = _pool.Count;
            sample.Bubbles = _world3dPool.Count;
            sample.ListenerProbes = (int)_listenerProbes;
            sample.OverlayPrepared = _overlayPrepared;
            sample.EffectLayerPrepared = _preparedLayers != 0;
            sample.PreparedLayers = _preparedLayers;
            sample.GatePrepared = _gatePrepared;
            sample.HearingPrepared = _hearingPrepared;
        }

        // Alternate channels. No fake playback, forced geometry or canvas rebuild.
        private WarmupPacing _poolPacing;
        private int _nextWarmFrame, _warmStep;
        private ListenerSubtitleStatus.Probe _listenerProbes;
        private bool _overlayPrepared, _gatePrepared, _hearingPrepared;
        private int _preparedLayers;
        private enum WarmStage
        {
            Gate, RowShell, Row, Overlay, Bubble, Danmaku, RowFont, BubbleFont, DanmakuFont,
            DanmakuEffect, Hearing, Tremor, Stun, Contusion, Projection, RowLayout,
            RowEffect, BubbleEffect, Mask, SpareRow, SpareBubble, Count
        }
        private const int WarmSteps = (int)WarmStage.Count;
        private void WarmIdlePool()
        {
            // Front-load first-use work after a view rebind. Leave extra
            // space between spares and back off when playback is active.
            _nextWarmFrame = Time.frameCount + 8;
            if (_activeLines.Count != 0 || _world3dBubbles.Count != 0 || _danmakuQueue.Count != 0 ||
                _danmakuClearAt > Time.unscaledTime) return;
            if (!_poolPacing.Ready(Time.unscaledDeltaTime))
            {
                _nextWarmFrame = Time.frameCount + 3;
                return;
            }
            bool subOn = Subtitle.Config.Settings.EnableSubtitle?.Value == true;
            bool dmOn = Subtitle.Config.Settings.EnableDanmaku?.Value == true;
            bool bubbleOn = Subtitle.Config.Settings.EnableWorld3D?.Value == true;
            if (!subOn && !dmOn && !bubbleOn) return;
            // Skip disabled stages without spending an idle slot. At most one
            // stage that actually touches the game can run per checkpoint.
            WarmStage step;
            bool danmaku, bubble;
            do
            {
                if (_warmStep >= WarmSteps) return;
                step = (WarmStage)_warmStep++;
                danmaku = step == WarmStage.Danmaku || step == WarmStage.DanmakuFont || step == WarmStage.DanmakuEffect;
                bubble = step == WarmStage.Bubble || step == WarmStage.BubbleFont || step == WarmStage.Overlay ||
                    step == WarmStage.Projection || step == WarmStage.BubbleEffect || step == WarmStage.SpareBubble;
                if (step == WarmStage.Gate || step == WarmStage.Hearing || step == WarmStage.Mask) break;
                if ((step == WarmStage.DanmakuEffect || step == WarmStage.RowEffect || step == WarmStage.BubbleEffect) &&
                    Subtitle.Config.Settings.SubtitleEffectsEnabled?.Value != true) continue;
                if (danmaku ? dmOn : bubble ? bubbleOn : subOn) break;
            } while (true);
            if (step < WarmStage.SpareRow) _nextWarmFrame = Time.frameCount + 2;

            using (SubtitlePerformance.Measure(PerfPart.Warmup))
            {
                try
                {
                    switch (step)
                    {
                        case WarmStage.RowShell:
                            if (_linePool.Count == 0 && !_pendingRowClip)
                                _pendingRowClip = CreateRowShell();
                            return;
                        case WarmStage.Mask:
                            if (_preparedLayers != 0) SubtitleEffectText.PrepareMask();
                            return;
                        case WarmStage.Gate:
                            SubtitlePatch.PrepareVoiceGate();
                            _gatePrepared = true;
                            return;
                        case WarmStage.Hearing:
                            if (VoiceGate.NeedsHearing(subOn, dmOn, bubbleOn,
                                Subtitle.Config.Settings.SubtitleIgnoreDynamicHearing?.Value == true,
                                Subtitle.Config.Settings.DanmakuIgnoreDynamicHearing?.Value == true,
                                Subtitle.Config.Settings.World3DIgnoreDynamicHearing?.Value == true))
                                _hearingPrepared = ListenerHearingEffects.PrepareListener();
                            return;
                        case WarmStage.Overlay:
                            // Creating the scaler/canvas and the text hierarchy in one
                            // frame made the first pooled bubble the most expensive slice.
                            RefreshWorld3DSnapshot();
                            if (_w3dSnap.UseOverlay) GetWorld3DOverlay();
                            return;
                        case WarmStage.DanmakuEffect:
                        case WarmStage.BubbleEffect:
                        case WarmStage.RowEffect:
                            if (Subtitle.Config.Settings.SubtitleEffectsEnabled?.Value == true && PrepareEffectLayer(step))
                                _preparedLayers |= danmaku ? 2 : bubble ? 4 : 1;
                            return;
                        case WarmStage.Projection:
                            _overlayPrepared = PrepareOverlayProjection();
                            return;
                        case WarmStage.Tremor: PrepareStatus(ListenerSubtitleStatus.Probe.Tremor); return;
                        case WarmStage.Stun: PrepareStatus(ListenerSubtitleStatus.Probe.Stun); return;
                        case WarmStage.Contusion: PrepareStatus(ListenerSubtitleStatus.Probe.Contusion); return;
                    }
                    const string digits = "0123456789m";
                    if (danmaku)
                    {
                        if (_danmakuLayer == null) return;
                        if (_pool.Count == 0) Recycle(GetDanmakuItem());
                        var item = _pool.Peek();
                        if (!item) return;
                        var raw = item.GetComponent<SubtitleRawText>() ?? item.AddComponent<SubtitleRawText>();
                        raw.Value = string.Empty;
                        if (step == WarmStage.DanmakuFont)
                        {
                            var text = item.GetComponent<TextMeshProUGUI>();
                            try
                            {
                                Subtitle.Config.Settings.ApplyDanmakuTextOverrides(text, digits);
                                if (text.font != null)
                                {
                                    _ = text.preferredWidth;
                                    _ = text.preferredHeight;
                                }
                            }
                            finally { text.text = string.Empty; }
                        }
                    }
                    else if (step == WarmStage.RowFont || step == WarmStage.BubbleFont)
                    {
                        if (bubble)
                        {
                            if (_world3dPool.Count > 0) _world3dPool.Peek().PrimeFont(digits);
                        }
                        else if (_linePool.Count > 0 && _linePool.Peek())
                        {
                            var text = _linePool.Peek().GetComponent<SubtitleLineState>().Primary;
                            Subtitle.Config.Settings.ApplySubtitleTextOverrides(text, digits);
                            text.text = string.Empty;
                        }
                    }
                    else if (step == WarmStage.RowLayout)
                    {
                        if (_linePool.Count == 0) return;
                        var row = _linePool.Peek();
                        if (!row || row.activeSelf) return;
                        if (Subtitle.Config.Settings.SubtitleBgEnabled?.Value == true) GetOrCreateRowBackground(row);
                        // Exercise only the inactive rects. No playback, centering
                        // callback, marquee timer or stack rebuild is scheduled.
                        var state = row.GetComponent<SubtitleLineState>();
                        if (state.Playback == null)
                            ApplyRowLayoutAndBackground(row, state.Primary, preparing: true);
                    }
                    else if (bubble)
                    {
                        RefreshWorld3DSnapshot();
                        if (_world3dPool.Count >= 2) return;
                        var anchor = new World3DAnchor(transform, 0f, null);
                        RecycleWorld3DBubble(CreateWorld3DBubble(anchor));
                    }
                    else if (_linePool.Count < Math.Min(2, GetSubtitleMaxVisibleLines()))
                    {
                        var row = AcquireRow(true);
                        row.SetActive(false);
                        // This pool is LIFO. Keep the primed row above the spare.
                        var first = _linePool.Count > 0 ? _linePool.Pop() : null;
                        _linePool.Push(row);
                        if (first) _linePool.Push(first);
                    }
                }
                catch (Exception ex)
                {
                    // Optional game state may disappear during a view transition.
                    // Let the remaining independent stages run even if a probe failed.
                    Subtitle.Plugin.Log?.LogWarning("Caption warmup skipped " + step + ": " + ex.Message);
                }
            }
        }

        private void PrepareStatus(ListenerSubtitleStatus.Probe probe)
        {
            if (ListenerSubtitleStatus.Prepare(probe)) _listenerProbes |= probe;
        }

        private bool PrepareEffectLayer(WarmStage step)
        {
            // Limit the hidden base to one item per enabled channel. No
            // coroutine, playback history or extension callbacks run here.
            if (step == WarmStage.DanmakuEffect)
            {
                if (_pool.Count == 0) return false;
                var item = _pool.Peek();
                if (item && !item.activeSelf)
                {
                    var raw = item.GetComponent<SubtitleRawText>();
                    if (raw.DanmakuEffects == null)
                        raw.DanmakuEffects = new SubtitleEffectRenderer(item.GetComponent<TextMeshProUGUI>(),
                            Subtitle.Api.SubtitleEffectChannel.Danmaku);
                    raw.DanmakuEffects.PrepareBaseLayer();
                    return true;
                }
                return false;
            }
            if (step == WarmStage.BubbleEffect)
                return _world3dPool.Count > 0 && _world3dPool.Peek().PrepareEffectLayer();
            if (_linePool.Count == 0) return false;
            var row = _linePool.Peek();
            if (!row || row.activeSelf) return false;
            var state = row.GetComponent<SubtitleLineState>();
            if (state.Effects == null) state.Effects = new SubtitleEffectRenderer(state.Primary);
            state.Effects.PrepareBaseLayer();
            return true;
        }

        private readonly ListenerSubtitleStatus _listenerSubtitleStatus = new ListenerSubtitleStatus();

        private bool _stackLayoutDirty;

        // Cold glyphs can change the first rendered bounds. Check once after rendering,
        // and only lay out a second time if the text actually outgrew its box.
        private static bool ExceedsRect(TextMeshProUGUI text)
        {
            if (text == null) return false;
            var size = text.textBounds.size;
            var rect = text.rectTransform.rect;
            return size.x > rect.width + 1f || size.y > rect.height + 1f;
        }

        private void UpdateSubtitleLines(bool reflow)
        {
            if (_activeLines.Count == 0 || !_subtitlePanel.activeInHierarchy) return;
            bool visible = !_hudHidden && CombatStackOpacity > 0f;
            bool enabled = Subtitle.Config.Settings.SubtitleEffectsEnabled?.Value == true;
            float now = Time.unscaledTime;
            SubtitleStatusVisual status = default;
            if (visible)
            {
                if (SubtitlePerformance.Enabled)
                {
                    using (SubtitlePerformance.Measure(PerfPart.ListenerStatus))
                        status = _listenerSubtitleStatus.Read(now, enabled);
                }
                else status = _listenerSubtitleStatus.Read(now, enabled);
            }
            int frame = Time.frameCount;
            foreach (var line in _activeLines)
            {
                if (line == null || !line.activeSelf) continue;
                var state = line.GetComponent<SubtitleLineState>();
                if (state == null || state.Primary == null) continue;
                if (reflow && !state.Exiting)
                {
                    ApplyRowLayoutAndBackground(line, state.Primary);
                    state.Effects?.InvalidateStyle();
                }
                if (!visible) continue;
                if (state.CheckSizeAfterFrame >= 0 && frame > state.CheckSizeAfterFrame)
                {
                    state.CheckSizeAfterFrame = -1;
                    if (!state.Exiting && (ExceedsRect(state.Primary) || ExceedsRect(state.Original)))
                    {
                        _rowMetrics.Clear();
                        ApplyRowLayoutAndBackground(line, state.Primary, checkSize: false);
                        state.Effects?.InvalidateStyle();
                    }
                }
                if (state.Effects == null && status.HasEffect)
                    state.Effects = new SubtitleEffectRenderer(state.Primary);
                state.Effects?.Update(now, status, enabled);
            }
        }

        public void SetVisible(bool visible)
        {
            if (_subtitlePanel != null)
                _subtitlePanel.SetActive(visible);
        }

        internal void RestoreBattlePlayback(List<SubtitlePlayback> playback)
        {
            if (ReferenceEquals(_battlePlayback, playback)) return;
            _battlePlayback = playback;
            SubtitlePerformance.MarkBoundary(SubtitlePerformance.Boundary.BattlePlaybackBound);
            _poolPacing = default;
            _warmStep = 0;
            _listenerProbes = 0;
            _preparedLayers = 0;
            _overlayPrepared = _gatePrepared = _hearingPrepared = false;
            _nextWarmFrame = Time.frameCount + 5;
            if (Subtitle.Config.Settings.EnableSubtitle?.Value != true)
            {
                playback.Clear();
                return;
            }

            foreach (var entry in playback.ToArray())
            {
                if (entry.IsComplete(entry.Elapsed) || !ReserveSubtitleSlot(entry.Priority))
                    playback.Remove(entry);
                else
                    ShowPlayback(entry);
            }
        }

        public void RefreshSubtitleStyles()
        {
            _rowMetrics.Clear();
            if (_subtitlePanel == null) return;
            for (int i = 0; i < _activeLines.Count; i++)
            {
                var line = _activeLines[i];
                if (line == null) continue;
                var text = line.GetComponentInChildren<TextMeshProUGUI>();
                if (text == null) continue;

                Subtitle.Config.Settings.ApplySubtitleTextOverrides(text);

                if (Subtitle.Config.Settings.SubtitleBgEnabled != null &&
                    Subtitle.Config.Settings.SubtitleBgEnabled.Value)
                    Subtitle.Config.Settings.NormalizeTextRectForBackground(text);

                string raw = null;
                var rawHolder = line.GetComponent<SubtitleRawText>();
                if (rawHolder != null && !string.IsNullOrEmpty(rawHolder.Value))
                    raw = rawHolder.Value;
                if (string.IsNullOrEmpty(raw)) raw = text.text;

                try
                {
                    if (!BilingualSubtitles.HasSecondary(raw))
                        SubtitleChannelFonts.SetText(text, ApplySubtitleWrap(raw), Subtitle.Config.Settings.Channel.Subtitle);
                }
                catch { }

                ApplyRowLayoutAndBackground(line, text);
                line.GetComponent<SubtitleLineState>()?.Effects?.InvalidateStyle();
            }

            EnforceSubtitleVisibleLimit();
            ApplySubtitleLayoutSettings();
        }
        // Preserve the public entry point used by older extensions.
        public static GameObject TryAttachToBattleUIScreen(EftBattleUIScreen screen)
        {
            if (screen == null || Subtitle.Plugin.Instance == null) return null;
            Subtitle.Plugin.Instance.TryAttachToBattleUIScreen(screen);
            return Subtitle.Plugin.Instance.SubtitleGO;
        }

        private SubtitleCanvas _canvas;
        private bool _hudHidden;

        internal void BindCanvas(SubtitleCanvas canvas)
        {
            _canvas = canvas;
            SyncHudVisibility();
        }

        private void SyncHudVisibility()
        {
            if (_canvas == null) return;
            bool hidden = _canvas.SyncVisibility(Subtitle.Config.Settings.FollowBattleHud?.Value == true);
            if (hidden && !_hudHidden) _danmakuQueue.Clear();
            _hudHidden = hidden;
        }

        // 兼容旧调用：无法提供角色类别时按“其他角色”优先级处理
        public void AddSubtitle(string text, Color color, float durationSec)
        {
            AddSubtitle(text, color, durationSec, Subtitle.Config.Settings.RoleKind.Unknown);
        }

        // 带角色类别的普通字幕入口：满行时由优先级决定是否抢占
        internal void AddSubtitle(string text, Color color, float durationSec, Subtitle.Config.Settings.RoleKind roleKind)
        {
            TryAddSubtitle(text, color, durationSec, roleKind);
        }

        internal bool TryAddSubtitle(string text, Color color, float durationSec, Subtitle.Config.Settings.RoleKind roleKind,
            SubtitleEffectPlan effects = null, float voiceDurationSec = 0f)
        {
            return TryAddSubtitle(text, color, durationSec, roleKind, effects, out _, voiceDurationSec);
        }

#if GAME_IL2CPP
        internal bool CanPresentDialogue => isActiveAndEnabled && _subtitlePanel != null &&
            _subtitlePanel.activeInHierarchy && _subtitlePanel.GetComponentInParent<Canvas>() is { isActiveAndEnabled: true };

        internal bool HasDialogueLine(long sequence)
        {
            var line = FindDialogueLine(sequence);
            return line != null && line.GetComponent<SubtitleLineState>() is { Exiting: false };
        }

        internal void RemoveDialogueLine(long sequence)
        {
            var line = FindDialogueLine(sequence);
            if (line == null) return;
            _activeLines.Remove(line);
            RecycleSubtitleLine(line);
        }

        private GameObject FindDialogueLine(long sequence)
        {
            foreach (var line in _activeLines)
                if (line != null && line.activeSelf && line.GetComponent<SubtitleLineState>()?.Sequence == sequence)
                    return line;
            return null;
        }
#endif

        internal bool TryAddSubtitle(string text, Color color, float durationSec, Subtitle.Config.Settings.RoleKind roleKind,
            SubtitleEffectPlan effects, out long sequence, float voiceDurationSec = 0f)
        {
            sequence = 0;
            if (_hudHidden || _subtitlePanel == null || string.IsNullOrEmpty(text)) return false;

            int priority = Subtitle.Config.Settings.GetSubtitleRolePriority(roleKind);
            if (!ReserveSubtitleSlot(priority)) return false;

            float extraSec = 0f;
            try
            {
                if (Subtitle.Config.Settings.SubtitleDisplayDelaySec != null)
                    extraSec = Mathf.Clamp(Subtitle.Config.Settings.SubtitleDisplayDelaySec.Value, 0f, 3f);
            }
            catch { }

            float dur = durationSec > 0f ? durationSec : LineDuration;
            dur += extraSec;

            if (DebugDialogueEffects.Enabled) effects = DebugDialogueEffects.Direct(effects, text);
            var playback = new SubtitlePlayback
            {
                Text = text,
                Color = color,
                Effects = effects,
                Priority = priority,
                Sequence = ++_lineSequence,
                VoiceDuration = voiceDurationSec,
                StartedAt = Time.time,
                StartedAtUnscaled = Time.unscaledTime,
                FadeIn = GetSubtitleFadeInSec(),
                HoldDuration = Mathf.Max(dur, GetMinimumReadingTime(text))
            };
            ShowPlayback(playback);
            // 由原生对话会话显式清理的常驻行仍由该会话管理。
            if (!float.IsInfinity(dur)) _battlePlayback?.Add(playback);
            sequence = playback.Sequence;
            if (effects?.TestKind > 0) SubtitlePerformance.TestAccepted(0, effects.TestKind);
            return true;
        }

        private void ShowPlayback(SubtitlePlayback playback)
        {
            using (SubtitlePerformance.Measure(PerfPart.Stack))
                DisplayPlayback(playback);
        }

        private void DisplayPlayback(SubtitlePlayback playback)
        {
            _lineSequence = Math.Max(_lineSequence, playback.Sequence);
            var line = CreateSubtitleLine(playback);
            var state = line.GetComponent<SubtitleLineState>();
            if (playback.Effects != null)
            {
                if (state.Effects == null)
                    state.Effects = new SubtitleEffectRenderer(state.Primary);
                state.Effects.SetPlan(playback.Effects, playback.StartedAtUnscaled, unchecked((int)playback.Sequence));
            }

            _activeLines.Add(line);
            this.StartCoroutine(SubtitleLifecycleCoroutine(line, state, state.Version));
        }

        // 添加新字幕
        public void AddSubtitle(string text, Color color)
        {
            AddSubtitle(text, color, LineDuration);
        }

        private bool ReserveSubtitleSlot(int incomingPriority)
        {
            int visibleCount = 0;
            GameObject victim = null;
            SubtitleLineState victimState = null;

            for (int i = 0; i < _activeLines.Count; i++)
            {
                var line = _activeLines[i];
                if (line == null || !line.activeSelf) continue;
                var state = line.GetComponent<SubtitleLineState>();
                if (state == null || state.Exiting) continue;
                visibleCount++;

                if (victimState == null || state.Priority < victimState.Priority ||
                    (state.Priority == victimState.Priority && state.Sequence < victimState.Sequence))
                {
                    victim = line;
                    victimState = state;
                }
            }

            if (visibleCount < GetSubtitleMaxVisibleLines()) return true;
            if (victimState == null || incomingPriority < victimState.Priority) return false;

            BeginSubtitleExit(victim);
            TrimExitingLines();
            return true;
        }

        private void EnforceSubtitleVisibleLimit()
        {
            int maxLines = GetSubtitleMaxVisibleLines();
            while (true)
            {
                int visibleCount = 0;
                GameObject victim = null;
                SubtitleLineState victimState = null;
                for (int i = 0; i < _activeLines.Count; i++)
                {
                    var line = _activeLines[i];
                    if (line == null || !line.activeSelf) continue;
                    var state = line.GetComponent<SubtitleLineState>();
                    if (state == null || state.Exiting) continue;
                    visibleCount++;
                    if (victimState == null || state.Priority < victimState.Priority ||
                        (state.Priority == victimState.Priority && state.Sequence < victimState.Sequence))
                    {
                        victim = line;
                        victimState = state;
                    }
                }
                if (visibleCount <= maxLines || victim == null) break;
                BeginSubtitleExit(victim);
            }
            TrimExitingLines();
        }

        private static int GetSubtitleMaxVisibleLines()
        {
            try
            {
                if (Subtitle.Config.Settings.SubtitleMaxVisibleLines != null)
                    return Mathf.Clamp(Subtitle.Config.Settings.SubtitleMaxVisibleLines.Value, 1, 10);
            }
            catch { }
            return MaxVisibleLinesDefault;
        }

        private void TrimExitingLines()
        {
            while (true)
            {
                int exitingCount = 0;
                GameObject oldest = null;
                long oldestSequence = long.MaxValue;
                for (int i = 0; i < _activeLines.Count; i++)
                {
                    var line = _activeLines[i];
                    if (line == null || !line.activeSelf) continue;
                    var state = line.GetComponent<SubtitleLineState>();
                    if (state == null || !state.Exiting) continue;
                    exitingCount++;
                    if (state.Sequence < oldestSequence)
                    {
                        oldest = line;
                        oldestSequence = state.Sequence;
                    }
                }
                if (exitingCount <= MaxExitingLines || oldest == null) return;
                _activeLines.Remove(oldest);
                RecycleSubtitleLine(oldest);
            }
        }

        private GameObject _pendingRowClip;
        private GameObject CreateRowShell()
        {
            // Row 容器
            var row = UnityCompat.CreateGameObject("SubtitleRow", typeof(RectTransform));
            row.SetActive(false);
            row.transform.SetParent(_subtitlePanel.transform, false);

            // 裁剪窗口节点（RectMask2D 默认关闭；仅超长滚动时启用，把文本限制在固定宽窗口内）
            var clipGo = UnityCompat.CreateGameObject("Clip", typeof(RectTransform), typeof(RectMask2D));
            clipGo.transform.SetParent(row.transform, false);
            clipGo.GetComponent<RectMask2D>().enabled = false;

            return clipGo;
        }

        private GameObject AcquireRow(bool warmup)
        {
            while (!warmup && _linePool.Count > 0)
            {
                var pooled = _linePool.Pop();
                if (!pooled) continue;
                if (SubtitlePerformance.Enabled) SubtitlePerformance.Pool(false, true);
                return pooled;
            }

            if (SubtitlePerformance.Enabled) SubtitlePerformance.Pool(false, false);
            // A real line may arrive between RowShell and Row. Finish that
            // exact object synchronously, never expose it in the pool half-built.
            var clipGo = _pendingRowClip ? _pendingRowClip : CreateRowShell();
            _pendingRowClip = null;
            var row = clipGo.transform.parent.gameObject;
            var textGo = UnityCompat.CreateGameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(clipGo.transform, false);
            var state = row.AddComponent<SubtitleLineState>();
            state.Primary = textGo.GetComponent<TextMeshProUGUI>();
            var marquee = row.AddComponent<SubtitleMarqueeState>();
            state.Center = new SubtitleRowCenter(state.Primary, y => marquee.Y = y);
            row.AddComponent<CanvasGroup>();
            row.AddComponent<LayoutElement>();
            row.AddComponent<SubtitleRawText>();
            return row;
        }

        private GameObject CreateSubtitleLine(SubtitlePlayback playback)
        {
            GameObject row;
            using (SubtitlePerformance.Measure(PerfPart.RowAcquire))
                row = AcquireRow(false);
            ConfigureRow(row, playback);
            return row;
        }

        private void ConfigureRow(GameObject row, SubtitlePlayback playback)
        {
            var lineState = row.GetComponent<SubtitleLineState>();
            var textComponent = lineState.Primary;
            // A primed, single-language row already has its font. Complete changes
            // while inactive so the layout group sees only the finished dimensions.
            bool configureHidden = textComponent.font != null && !BilingualSubtitles.HasSecondary(playback.Text);
            if (!configureHidden) row.SetActive(true);
            lineState.Version++;
            lineState.Exiting = false;
            lineState.HeightAnimating = false;
            lineState.Playback = playback;

            // ResizeRowByMeasure sets the final centered anchors, pivot and size.
            // No temporary stretched size is required for explicit-width TMP measurement.
            row.GetComponent<SubtitleRawText>().Value = playback.Text;
            using (SubtitlePerformance.Measure(PerfPart.TextStyle))
            {
                string content = playback.Text;
                try { content = ApplySubtitleWrap(content); } catch { }
                // Bilingual lines are split by the layout pass. Never reprocess the
                // previous occupant's text or resolve the same font twice.
                Subtitle.Config.Settings.ApplySubtitleTextOverrides(textComponent,
                    BilingualSubtitles.HasSecondary(content) ? string.Empty : content);
                if (Subtitle.Config.Settings.SubtitleBgEnabled?.Value == true)
                    Subtitle.Config.Settings.NormalizeTextRectForBackground(textComponent);
                textComponent.color = playback.Color;
            }

            // 套用布局/背景（会根据测量结果调整行盒宽度，实现“围绕锚点左右延展”或背景条）
            using (SubtitlePerformance.Measure(PerfPart.Layout))
                ApplyRowLayoutAndBackground(row, textComponent);
            if (configureHidden) row.SetActive(true);
        }

        // 回收字幕行到对象池
        private void RecycleSubtitleLine(GameObject line)
        {
            if (line == null || !line.activeSelf) return;
            var state = line.GetComponent<SubtitleLineState>();
            if (state != null)
            {
                _battlePlayback?.Remove(state.Playback);
                state.Version++;
                state.Exiting = true;
                state.HeightAnimating = false;
                state.Effects?.Clear();
            }
            var mq = line.GetComponent<SubtitleMarqueeState>();
            if (mq != null) mq.Active = false;
            line.SetActive(false);
            _stackLayoutDirty = true;
            _linePool.Push(line);
        }

        private float GetSubtitleStyleMarginY()
        {
            try
            {
                return (Subtitle.Config.Settings.SubtitleBgMarginY != null)
                    ? Subtitle.Config.Settings.SubtitleBgMarginY.Value
                    : 0f;
            }
            catch { return 0f; }
        }

        private static Transform GetOrCreateRowBackground(GameObject row)
        {
            var existing = row.transform.Find("BG");
            if (existing != null) return existing;
            var bg = UnityCompat.CreateGameObject("BG", typeof(RectTransform), typeof(Image));
            bg.GetComponent<Image>().raycastTarget = false;
            bg.transform.SetParent(row.transform, false);
            bg.transform.SetAsFirstSibling();
            return bg.transform;
        }

        // 计算并应用布局/背景（subtitle 样式）
        private void ApplyRowLayoutAndBackground(GameObject row, TextMeshProUGUI txt, bool checkSize = true, bool preparing = false)
        {
            if (row == null || txt == null) return;

            var bgSpec = Subtitle.Config.Settings.ReadRowBackground();

            var rowRt = row.GetComponent<RectTransform>();
            var panelRt = _subtitlePanel != null ? _subtitlePanel.GetComponent<RectTransform>() : null;
            if (rowRt == null || panelRt == null) return;

            // The nine built-in options map directly to Unity's TextAnchor.
            var alignment = Subtitle.Config.Settings.SubtitleLayoutOverrideAlign?.Value
                ?? Subtitle.Config.Settings.TextAnchorOption.None;
            if ((uint)alignment <= (uint)TextAnchor.LowerRight)
                txt.alignment = Subtitle.Config.Settings.ToTMPAlignment((TextAnchor)alignment);

            // 1) 计算最大宽度
            float parentW = panelRt.rect.width;
            if (parentW <= 0f)
                parentW = Screen.height > 0 ? Screen.width * 1080f / Screen.height : 1920f;
            float maxPct = Mathf.Clamp01(Subtitle.Config.Settings.SubtitleLayoutMaxWidthPercent?.Value ?? .9f);
            if (maxPct <= 0f) maxPct = 0.9f;
            float maxWidth = parentW * maxPct;

            // 2) 读取长度上限/滚动设置，并把垂直溢出改为 Overflow：
            //    即使测量仍有细微偏差也不再硬截断台词（超长滚动模式由 RectMask2D 负责裁剪）
            int capChars = GetSubtitleMaxLineChars();
            bool wrapOn = Subtitle.Config.Settings.SubtitleWrap != null && Subtitle.Config.Settings.SubtitleWrap.Value;
            bool marqueeOn = Subtitle.Config.Settings.SubtitleMarqueeEnabled == null
                || Subtitle.Config.Settings.SubtitleMarqueeEnabled.Value;
            var rawHolder = row.GetComponent<SubtitleRawText>();
            string raw = preparing ? string.Empty : rawHolder != null ? rawHolder.Value : txt.text;
            bool bilingual = BilingualSubtitles.TrySplit(raw, out string primary, out string original, out string prefix);
            bool forceLongMarquee = ShouldUseAutoLongMarquee(primary) || (bilingual && ShouldUseAutoLongMarquee(original));
            var originalNode = row.transform.Find("Clip/Original");
            TextMeshProUGUI originalText = null;
            if (bilingual && (forceLongMarquee || (!wrapOn && marqueeOn && capChars > 0)))
            {
                if (originalNode == null)
                {
                    var obj = UnityCompat.CreateGameObject("Original", typeof(RectTransform), typeof(TextMeshProUGUI));
                    obj.transform.SetParent(txt.transform.parent, false);
                    originalNode = obj.transform;
                }
                originalNode.gameObject.SetActive(true);
                originalText = originalNode.GetComponent<TextMeshProUGUI>();
                Subtitle.Config.Settings.ApplySubtitleTextOverrides(originalText);
                originalText.color = txt.color;
                originalText.raycastTarget = false;
                originalText.richText = true;
                originalText.fontSize = txt.fontSize * BilingualSubtitles.SecondaryScale;
                originalText.overflowMode = TextOverflowModes.Overflow;
                originalText.enableWordWrapping = false;
                originalText.alignment = txt.alignment = TextAlignmentOptions.MidlineLeft;
                txt.enableWordWrapping = false;
                SubtitleChannelFonts.SetText(txt, CollapseLineBreaks(primary), Subtitle.Config.Settings.Channel.Subtitle);
                SubtitleChannelFonts.SetText(originalText, CollapseLineBreaks(original), Subtitle.Config.Settings.Channel.Subtitle);
            }
            else if (bilingual)
            {
                wrapOn = true;
                marqueeOn = false;
                txt.enableWordWrapping = true;
                SubtitleChannelFonts.SetText(txt, raw, Subtitle.Config.Settings.Channel.Subtitle,
                    capChars > 0 ? Mathf.Min(maxWidth, capChars * txt.fontSize) : maxWidth);
            }
            if (originalNode != null && originalText == null) originalNode.gameObject.SetActive(false);
            if (forceLongMarquee)
            {
                wrapOn = false;
                marqueeOn = true;
                capChars = GetLongLineWindowChars();
                txt.enableWordWrapping = false;
            }
            // 长度上限的近似像素宽：中文等宽字每字约 1 个字号宽，拉丁字符更窄（估算偏保守，不会裁字）
            float capPx = capChars > 0 ? capChars * txt.fontSize : 0f;
            txt.overflowMode = TextOverflowModes.Overflow;

            float padX = bgSpec.Padding.x, padY = bgSpec.Padding.y;

            // 3.5) 额外视觉边距：把描边/阴影的位移计入盒子（对称加入，保持视觉居中）
            float extraX = 0f, extraY = 0f;
            float shadowDx = 0f, shadowDy = 0f;
            try
            {
                if (Subtitle.Config.Settings.SubtitleOutlineEnabled != null && Subtitle.Config.Settings.SubtitleOutlineEnabled.Value)
                {
                    var dx = (Subtitle.Config.Settings.SubtitleOutlineDistX != null) ? Subtitle.Config.Settings.SubtitleOutlineDistX.Value : 0f;
                    var dy = (Subtitle.Config.Settings.SubtitleOutlineDistY != null) ? Subtitle.Config.Settings.SubtitleOutlineDistY.Value : 0f;
                    // Outline 是四向对称膨胀，只影响盒子，不需要位移矫正
                    extraX = Mathf.Max(extraX, Mathf.Abs(dx));
                    extraY = Mathf.Max(extraY, Mathf.Abs(dy));
                }
                if (Subtitle.Config.Settings.SubtitleShadowEnabled != null && Subtitle.Config.Settings.SubtitleShadowEnabled.Value)
                {
                    shadowDx = (Subtitle.Config.Settings.SubtitleShadowDistX != null) ? Subtitle.Config.Settings.SubtitleShadowDistX.Value : 0f;
                    shadowDy = (Subtitle.Config.Settings.SubtitleShadowDistY != null) ? Subtitle.Config.Settings.SubtitleShadowDistY.Value : 0f;

                    // 投影是单向位移：既要把极值计入盒子，又要用 1/2 反向位移让视觉居中
                    extraX = Mathf.Max(extraX, Mathf.Abs(shadowDx));
                    extraY = Mathf.Max(extraY, Mathf.Abs(shadowDy));
                }
            }
            catch { /* ignore */ }

            var rr = ResizeRowByMeasure(row, txt, rowRt, maxWidth, wrapOn, marqueeOn, capPx,
                padX, padY, extraX, extraY, shadowDx, shadowDy, bgSpec.Fit, originalText, prefix, preparing);
            if (preparing) return;

            var state = row.GetComponent<SubtitleLineState>();
            state.Original = originalText;
            state.CheckSizeAfterFrame = checkSize ? Time.frameCount : -1;
            state.Center.Schedule(bgSpec.Enabled && originalText == null, rr.posY);

            // 尺寸可能已变化：标记堆叠面板重建，保证行位置/堆叠正确
            _stackLayoutDirty = true;


            // 7.5) 用当前窗口的起止位置重新计算滚动坐标，播放进度取自字幕首次出现时。
            var mq = row.GetComponent<SubtitleMarqueeState>();
            if (mq == null) mq = row.AddComponent<SubtitleMarqueeState>();
            mq.Active = rr.marquee;
            var playback = state.Playback;
            playback.MarqueeUntil = 0f;
            if (mq.Active)
            {
                float charsPerSec = forceLongMarquee ? GetLongLineCharsPerSecond() : GetSubtitleMarqueeCharsPerSecond();
                float travel = Mathf.Max(rr.posX0 - rr.posX1, rr.originalX0 - rr.originalX1);
                float fallback = travel / Mathf.Max(MarqueeMinSpeedPx, txt.fontSize * charsPerSec);
                mq.Timing = new SubtitleMarqueeTiming(playback.VoiceDuration, playback.FadeIn, fallback);
                mq.EndHold = forceLongMarquee ? GetLongLineEndHoldSec() : GetSubtitleMarqueeEndHoldSec();
                playback.MarqueeUntil = mq.Timing.EndAfter(mq.EndHold);
                mq.TextRect = txt.rectTransform;
                mq.OriginalRect = originalText != null ? originalText.rectTransform : null;
                mq.StartX = rr.posX0;
                mq.EndX = rr.posX1;
                mq.Y = rr.posY;
                mq.OriginalStartX = rr.originalX0;
                mq.OriginalEndX = rr.originalX1;
                mq.OriginalY = rr.originalY;
                UpdateMarqueePosition(mq, playback.Elapsed);
            }

            // 8) 背景（可选）
            if (bgSpec.Enabled)
            {
                var bgTr = GetOrCreateRowBackground(row);
                var bgRt = (RectTransform)bgTr;
                bgRt.anchorMin = bgRt.anchorMax = new Vector2(0.5f, 0.5f);
                bgRt.pivot = new Vector2(0.5f, 0.5f);
                bgRt.sizeDelta = new Vector2(rr.boxW, rr.boxH);
                bgRt.anchoredPosition = Vector2.zero;

                var img = bgTr.GetComponent<Image>();
                img.color = bgSpec.Tint.HasValue ? (Color)(Color32)bgSpec.Tint.Value : new Color(0f, 0f, 0f, .35f);

                // 可选：九宫格 sprite（若资源存在）
                if (!string.IsNullOrEmpty(bgSpec.Sprite))
                {
                    var sp = Resources.Load<Sprite>(bgSpec.Sprite);
                    if (sp != null)
                    {
                        img.sprite = sp;
                        img.type = Image.Type.Sliced;
                    }
                }
                else
                {
                    img.sprite = null;
                    img.type = Image.Type.Simple;
                }

                // 背景阴影（可选）
                if (bgSpec.Shadow)
                {
                    Shadow s = bgTr.GetComponent<Shadow>();
                    if (s == null) s = bgTr.gameObject.AddComponent<Shadow>();
                    s.useGraphicAlpha = bgSpec.UseGraphicAlpha;
                    s.effectColor = (Color32)bgSpec.ShadowColor;
                    s.effectDistance = bgSpec.ShadowDistance;
                }
                else
                {
                    var s = bgTr.GetComponent<Shadow>();
                    if (s != null) Destroy(s);
                }
            }
            else
            {
                var bgTr = row.transform.Find("BG");
                if (bgTr != null) Destroy(bgTr.gameObject);
            }
        }

        // 行盒测量/铺设结果（ApplyRowLayoutAndBackground 与滚动协程共用）
        private struct RowMeasureResult
        {
            public bool marquee;            // 是否超长滚动模式
            public float boxW, boxH;        // 行盒（背景盒）尺寸
            public float windowW;           // 滚动窗口宽（仅 marquee 有效）
            public float clipW, innerH;     // 裁剪窗口尺寸
            public float fullTextW;         // 文本矩形宽
            public float posX0, posX1, posY; // 文本位置：滚动起点/终点/垂直（含投影半值补偿）
            public float originalX0, originalX1, originalY;
        }

        // 测量文本并铺设 行/LayoutElement/裁剪窗/文本 矩形。
        // 背景盒只需最终尺寸，由调用方在末尾统一处理。
        private RowMeasureResult ResizeRowByMeasure(
            GameObject row, TextMeshProUGUI txt, RectTransform rowRt,
            float maxWidth, bool wrapOn, bool marqueeOn, float capPx,
            float padX, float padY, float extraX, float extraY,
            float shadowDx, float shadowDy,
            string backgroundFit, TextMeshProUGUI original, string prefix, bool preparing = false)
        {
            var r = new RowMeasureResult();

            // 不换行时测完整文本。滚动窗口的宽度不能反过来限制测量结果。
            float measureCap = wrapOn ? maxWidth : float.PositiveInfinity;
            if (wrapOn && capPx > 0f) measureCap = Mathf.Min(maxWidth, capPx);
            Vector2 pref1 = preparing ? _rowMetrics.PrepareRow(txt) : MeasurePreferredSize(txt, measureCap);
            // 抗低估余量：加粗等渲染比生成器估计略宽，按测量宽 5%（至少 2px）放宽，避免文本超出背景盒
            float textW = Mathf.Ceil(pref1.x) + Mathf.Max(MeasureSlackMinX, Mathf.Ceil(pref1.x * MeasureSlackRatioX));
            float mainW = textW;
            float originalW = 0f, originalH = 0f, originalIndent = 0f;

            float windowW = 0f;
            if (!wrapOn && marqueeOn && (maxWidth > 0f || capPx > 0f))
            {
                // 长度上限为 0 时，仍以布局可用宽度判断单行是否溢出。
                // 首帧面板尚无宽度时，先沿用明确的长度上限，之后随布局重测。
                windowW = maxWidth > 0f ? Mathf.Max(1f, maxWidth - padX * 2f - extraX * 2f) : capPx;
                if (capPx > 0f) windowW = Mathf.Min(capPx, windowW);
                if (original != null)
                {
                    Vector2 originalSize = MeasurePreferredSize(original, float.PositiveInfinity);
                    originalW = originalSize.x + Mathf.Max(MeasureSlackMinX, Mathf.Ceil(originalSize.x * MeasureSlackRatioX));
                    originalH = originalSize.y + MeasureSlackY;
                    originalIndent = string.IsNullOrEmpty(prefix) ? 0f : SubtitleChannelFonts.MeasureFragment(txt, prefix).x;
                    if (originalIndent > Mathf.Max(0f, windowW - 2f * txt.fontSize)) originalIndent = 0f;
                    textW = Mathf.Max(mainW, originalW + originalIndent);
                }
                r.marquee = textW > windowW;
            }
            r.windowW = windowW;

            // 第二遍测量：按“最终文本宽”复测高度。
            // 渲染时会按最终宽度重新换行，行数可能多于第一遍（按 maxWidth 测）的结果；
            // 高度取两遍的大者，否则多出的行会超出盒高（换行台词的第二行不被背景覆盖）
            Vector2 pref2 = !preparing && wrapOn && textW < measureCap ? MeasurePreferredSize(txt, Mathf.Max(1f, textW)) : pref1;
            float textH = Mathf.Ceil(Mathf.Max(pref1.y, pref2.y)) + MeasureSlackY;
            float mainH = textH;
            textH += originalH;

            // 行盒尺寸（决定“看起来从锚点左右延展”的宽度）
            if (string.Equals(backgroundFit, "fullRow", StringComparison.OrdinalIgnoreCase))
            {
                r.boxW = maxWidth;
                r.boxH = textH + padY * 2f + extraY * 2f;
            }
            else if (r.marquee)
            {
                // 滚动模式：背景盒按“可见窗口”尺寸，而不是完整文本宽
                r.boxW = windowW + padX * 2f + extraX * 2f;
                r.boxH = textH + padY * 2f + extraY * 2f;
            }
            else
            {
                // fit=text
                r.boxW = textW + padX * 2f + extraX * 2f;
                r.boxH = textH + padY * 2f + extraY * 2f;
            }

            // 行节点尺寸与 pivot（交给 VerticalLayoutGroup 做纵向堆叠，横向居中）
            rowRt.anchorMin = new Vector2(0.5f, 0.5f);
            rowRt.anchorMax = new Vector2(0.5f, 0.5f);
            rowRt.pivot = new Vector2(0.5f, 0.5f);
            rowRt.sizeDelta = new Vector2(r.boxW, r.boxH);

            // LayoutElement —— 让 VLG 正确垂直排版的关键
            var le = row.GetComponent<LayoutElement>();
            if (le == null) le = row.gameObject.AddComponent<LayoutElement>();
            le.minWidth = 0f;
            le.preferredWidth = r.boxW;
            le.flexibleWidth = 0f;
            var lineState = row.GetComponent<SubtitleLineState>();
            if (lineState != null) lineState.TargetHeight = r.boxH;
            if (lineState == null || !lineState.HeightAnimating)
            {
                le.minHeight = r.boxH;
                le.preferredHeight = r.boxH;
            }
            le.flexibleHeight = 0f;

            // 裁剪窗口 + Text 节点（Clip 居中铺在 row 内，Text 居中铺在 Clip 内；
            // 不启用裁剪时与旧版“Text 直接挂 row 下”几何完全一致）
            var clipRt = row.transform.Find("Clip") as RectTransform;
            RectMask2D clipMask = null;
            if (clipRt == null)
            {
                // 兜底：旧池化对象可能缺 Clip 节点，懒建并把 Text 挂进去
                var clipGo = UnityCompat.CreateGameObject("Clip", typeof(RectTransform), typeof(RectMask2D));
                clipGo.transform.SetParent(row.transform, false);
                clipRt = (RectTransform)clipGo.transform;
                clipMask = clipGo.GetComponent<RectMask2D>();
            }
            else
            {
                clipMask = clipRt.GetComponent<RectMask2D>();
            }
            if (txt.transform.parent != clipRt)
                txt.transform.SetParent(clipRt, false);

            r.clipW = (r.marquee ? windowW : textW) + extraX * 2f;
            r.innerH = textH + extraY * 2f;
            clipRt.anchorMin = clipRt.anchorMax = new Vector2(0.5f, 0.5f);
            clipRt.pivot = new Vector2(0.5f, 0.5f);
            clipRt.anchoredPosition = Vector2.zero;
            clipRt.sizeDelta = new Vector2(r.clipW, r.innerH);
            if (clipMask != null) clipMask.enabled = r.marquee;

            var txtRt = txt.rectTransform;
            txtRt.anchorMin = txtRt.anchorMax = new Vector2(0.5f, 0.5f);
            txtRt.pivot = new Vector2(0.5f, 0.5f);
            // 放大到文字首选尺寸 + 额外边距，避免描边/投影裁切
            r.fullTextW = textW + extraX * 2f;
            txtRt.sizeDelta = new Vector2(r.fullTextW, r.innerH);

            // 滚动起点显示句首（文本左边缘对齐窗口左边缘），终点显示句尾；非滚动时居中（0）
            float startX = r.marquee ? (r.fullTextW - r.clipW) * 0.5f : 0f;
            float endX = -startX;
            // 关键：把文本按“投影向量的一半”做反向平移，修正视觉中心（滚动时起终点同样叠加该补偿）
            r.posX0 = startX - shadowDx * 0.5f;
            r.posX1 = endX - shadowDx * 0.5f;
            r.posY = -shadowDy * 0.5f;
            if (original != null)
            {
                // 两行共用窗口和播放进度，但各自只滚动超出窗口的距离。
                float left = -r.clipW * 0.5f + extraX - shadowDx * 0.5f;
                float visibleWidth = r.clipW - extraX * 2f;
                txtRt.sizeDelta = new Vector2(mainW, mainH);
                r.posX0 = left + mainW * 0.5f;
                r.posX1 = r.posX0 - Mathf.Max(0f, mainW - visibleWidth);
                r.posY += originalH * 0.5f;

                var originalRt = original.rectTransform;
                originalRt.anchorMin = originalRt.anchorMax = originalRt.pivot = new Vector2(0.5f, 0.5f);
                originalRt.sizeDelta = new Vector2(originalW, originalH);
                r.originalX0 = left + originalIndent + originalW * 0.5f;
                r.originalX1 = r.originalX0 - Mathf.Max(0f, originalW + originalIndent - visibleWidth);
                r.originalY = -mainH * 0.5f - shadowDy * 0.5f;
                originalRt.anchoredPosition = new Vector2(r.originalX0, r.originalY);
            }
            txtRt.anchoredPosition = new Vector2(r.posX0, r.posY);

            return r;
        }

        private Vector2 MeasurePreferredSize(TextMeshProUGUI text, float maxWidth)
        {
            if (text == null) return Vector2.zero;
            var preferred = _rowMetrics.Measure(text, maxWidth);
            return new Vector2(Mathf.Ceil(preferred.x), Mathf.Ceil(preferred.y));
        }

        // 单行完整生命周期：快速淡入并展开行高，停留结束后淡出并收缩行高
        private IEnumerator SubtitleLifecycleCoroutine(GameObject line, SubtitleLineState state, int version)
        {
            var canvasGroup = line.GetComponent<CanvasGroup>();
            if (canvasGroup == null) canvasGroup = line.AddComponent<CanvasGroup>();
            var layout = line.GetComponent<LayoutElement>();
            state.HeightAnimating = true;

            var playback = state.Playback;
            var marquee = line.GetComponent<SubtitleMarqueeState>();
            float fadeInSec = playback.FadeIn;
            while (playback.Elapsed < fadeInSec)
            {
                if (!LineStateValid(line, state, version) || state.Exiting) yield break;
                using (SubtitlePerformance.Measure(PerfPart.Stack))
                {
                    float elapsed = playback.Elapsed;
                    float k = EaseOutCubic(Mathf.Clamp01(elapsed / fadeInSec));
                    canvasGroup.alpha = k;
                    SetAnimatedLineHeight(layout, state.TargetHeight * k);
                    UpdateMarqueePosition(marquee, elapsed);
                }
                yield return null;
            }

            if (!LineStateValid(line, state, version) || state.Exiting) yield break;
            canvasGroup.alpha = 1f;
            state.HeightAnimating = false;
            SetAnimatedLineHeight(layout, state.TargetHeight);

            while (LineStateValid(line, state, version) && !state.Exiting)
            {
                using (SubtitlePerformance.Measure(PerfPart.Stack))
                {
                    float elapsed = playback.Elapsed;
                    UpdateMarqueePosition(marquee, elapsed);
                    if (playback.IsComplete(elapsed))
                    {
                        BeginSubtitleExit(line);
                        yield break;
                    }
                }
                yield return null;
            }
        }

        private void BeginSubtitleExit(GameObject line)
        {
            if (line == null || !line.activeSelf) return;
            var state = line.GetComponent<SubtitleLineState>();
            if (state == null || state.Exiting) return;

            _battlePlayback?.Remove(state.Playback);
            state.Exiting = true;
            state.Version++;
            int version = state.Version;

            this.StartCoroutine(SubtitleExitCoroutine(line, state, version));
        }

        private IEnumerator SubtitleExitCoroutine(GameObject line, SubtitleLineState state, int version)
        {
            var canvasGroup = line.GetComponent<CanvasGroup>();
            if (canvasGroup == null) canvasGroup = line.AddComponent<CanvasGroup>();
            var layout = line.GetComponent<LayoutElement>();
            float startAlpha = canvasGroup.alpha;
            float startHeight = layout != null ? Mathf.Max(0f, layout.preferredHeight) : state.TargetHeight;
            state.HeightAnimating = true;

            float fadeOutSec = GetSubtitleFadeOutSec();
            float elapsed = 0f;
            while (elapsed < fadeOutSec)
            {
                if (!LineStateValid(line, state, version)) yield break;
                using (SubtitlePerformance.Measure(PerfPart.Stack))
                {
                    elapsed += Time.deltaTime;
                    float k = EaseOutCubic(Mathf.Clamp01(elapsed / fadeOutSec));
                    canvasGroup.alpha = Mathf.Lerp(startAlpha, 0f, k);
                    SetAnimatedLineHeight(layout, Mathf.Lerp(startHeight, 0f, k));
                }
                yield return null;
            }

            if (!LineStateValid(line, state, version)) yield break;
            _activeLines.Remove(line);
            RecycleSubtitleLine(line);
        }

        private static bool LineStateValid(GameObject line, SubtitleLineState state, int version)
        {
            return line != null && line.activeSelf && state != null && state.Version == version;
        }

        private void SetAnimatedLineHeight(LayoutElement layout, float height)
        {
            if (layout == null) return;
            height = Mathf.Max(0f, height);
            layout.minHeight = height;
            layout.preferredHeight = height;
            _stackLayoutDirty = true;
        }

        private static float EaseOutCubic(float value)
        {
            float inv = 1f - Mathf.Clamp01(value);
            return 1f - inv * inv * inv;
        }

        private static float GetMinimumReadingTime(string text)
        {
            try
            {
                if (Subtitle.Config.Settings.SubtitleReadingTimeEnabled != null &&
                    !Subtitle.Config.Settings.SubtitleReadingTimeEnabled.Value)
                    return 0f;
            }
            catch { }

            int chars = CountVisibleChars(text);
            float minSec = 1.2f;
            float leadSec = 0.5f;
            float charsPerSec = 10f;
            float maxSec = 6f;
            try
            {
                if (Subtitle.Config.Settings.SubtitleMinReadingSec != null)
                    minSec = Mathf.Clamp(Subtitle.Config.Settings.SubtitleMinReadingSec.Value, 0.3f, 5f);
                if (Subtitle.Config.Settings.SubtitleReadingLeadSec != null)
                    leadSec = Mathf.Clamp(Subtitle.Config.Settings.SubtitleReadingLeadSec.Value, 0f, 3f);
                if (Subtitle.Config.Settings.SubtitleReadingCharsPerSec != null)
                    charsPerSec = Mathf.Clamp(Subtitle.Config.Settings.SubtitleReadingCharsPerSec.Value, 2f, 30f);
                if (Subtitle.Config.Settings.SubtitleMaxReadingSec != null)
                    maxSec = Mathf.Clamp(Subtitle.Config.Settings.SubtitleMaxReadingSec.Value, 2f, 20f);
            }
            catch { }
            maxSec = Mathf.Max(minSec, maxSec);
            if (chars <= 0) return minSec;
            return Mathf.Clamp(leadSec + chars / charsPerSec, minSec, maxSec);
        }

        private static float GetSubtitleFadeInSec()
        {
            try
            {
                if (Subtitle.Config.Settings.SubtitleAnimationEnabled != null &&
                    !Subtitle.Config.Settings.SubtitleAnimationEnabled.Value)
                    return 0f;
                if (Subtitle.Config.Settings.SubtitleFadeInSec != null)
                    return Mathf.Clamp(Subtitle.Config.Settings.SubtitleFadeInSec.Value, 0f, 0.8f);
            }
            catch { }
            return FadeInTimeDefault;
        }

        private static float GetSubtitleFadeOutSec()
        {
            try
            {
                if (Subtitle.Config.Settings.SubtitleAnimationEnabled != null &&
                    !Subtitle.Config.Settings.SubtitleAnimationEnabled.Value)
                    return 0f;
                if (Subtitle.Config.Settings.SubtitleFadeOutSec != null)
                    return Mathf.Clamp(Subtitle.Config.Settings.SubtitleFadeOutSec.Value, 0f, 1f);
            }
            catch { }
            return FadeOutTimeDefault;
        }

        private static float GetSubtitleMarqueeCharsPerSecond()
        {
            try
            {
                if (Subtitle.Config.Settings.SubtitleMarqueeCharsPerSecond != null)
                    return Mathf.Clamp(Subtitle.Config.Settings.SubtitleMarqueeCharsPerSecond.Value, 1f, 20f);
            }
            catch { }
            return MarqueeSpeedPerFontSizeDefault;
        }

        private static float GetSubtitleMarqueeEndHoldSec()
        {
            try
            {
                if (Subtitle.Config.Settings.SubtitleMarqueeEndHoldSec != null)
                    return Mathf.Clamp(Subtitle.Config.Settings.SubtitleMarqueeEndHoldSec.Value, 0.2f, 3f);
            }
            catch { }
            return MarqueeEndHoldSecDefault;
        }

 

        private static string ForceWrapByLength(string src, int limit)
        {
            if (string.IsNullOrEmpty(src) || limit <= 0) return src;

            System.Text.StringBuilder sb = new System.Text.StringBuilder(src.Length + 16);
            bool inTag = false;
            int count = 0;

            for (int i = 0; i < src.Length; i++)
            {
                char c = src[i];

                if (c == '<')
                {
                    inTag = true;
                    sb.Append(c);
                    continue;
                }
                if (inTag)
                {
                    sb.Append(c);
                    if (c == '>') inTag = false;
                    continue;
                }

                // 可见字符
                sb.Append(c);
                if (c != '\n' && c != '\r')
                {
                    count++;
                    if (count >= limit)
                    {
                        sb.Append('\n');
                        count = 0;
                    }
                }
            }
            return sb.ToString();
        }

        // 共用的强制换行入口：Subtitle 与 World3D 仅设置来源不同
        private static string ApplyWrapBySetting(string src, bool wrapEnabled, int limit)
        {
            if (string.IsNullOrEmpty(src) || !wrapEnabled) return src;
            return (limit > 0) ? ForceWrapByLength(src, limit) : src;
        }

        private static void UpdateMarqueePosition(SubtitleMarqueeState marquee, float elapsed)
        {
            if (marquee == null || !marquee.Active || marquee.TextRect == null) return;
            float progress = marquee.Timing.Progress(elapsed);
            float x = Mathf.Lerp(marquee.StartX, marquee.EndX, progress);
            marquee.TextRect.anchoredPosition = new Vector2(x, marquee.Y);
            if (marquee.OriginalRect != null)
                marquee.OriginalRect.anchoredPosition = new Vector2(
                    Mathf.Lerp(marquee.OriginalStartX, marquee.OriginalEndX, progress), marquee.OriginalY);
        }

        private static bool ShouldUseAutoLongMarquee(string src)
        {
            try
            {
                if (Subtitle.Config.Settings.SubtitleLongLineMarqueeEnabled == null ||
                    !Subtitle.Config.Settings.SubtitleLongLineMarqueeEnabled.Value)
                    return false;
                int threshold = Subtitle.Config.Settings.SubtitleLongLineThresholdChars != null
                    ? Mathf.Clamp(Subtitle.Config.Settings.SubtitleLongLineThresholdChars.Value, 40, 300)
                    : 80;
                return CountVisibleChars(src) >= threshold;
            }
            catch
            {
                return false;
            }
        }

        private static int GetLongLineWindowChars()
        {
            try
            {
                if (Subtitle.Config.Settings.SubtitleLongLineWindowChars != null)
                    return Mathf.Clamp(Subtitle.Config.Settings.SubtitleLongLineWindowChars.Value, 20, 100);
            }
            catch { }
            return 42;
        }

        private static float GetLongLineCharsPerSecond()
        {
            try
            {
                if (Subtitle.Config.Settings.SubtitleLongLineCharsPerSecond != null)
                    return Mathf.Clamp(Subtitle.Config.Settings.SubtitleLongLineCharsPerSecond.Value, 2f, 20f);
            }
            catch { }
            return 8f;
        }

        private static float GetLongLineEndHoldSec()
        {
            try
            {
                if (Subtitle.Config.Settings.SubtitleLongLineEndHoldSec != null)
                    return Mathf.Clamp(Subtitle.Config.Settings.SubtitleLongLineEndHoldSec.Value, 0.3f, 3f);
            }
            catch { }
            return 1f;
        }

        private static int CountVisibleChars(string src)
        {
            if (string.IsNullOrEmpty(src)) return 0;
            bool inTag = false;
            int count = 0;
            for (int i = 0; i < src.Length; i++)
            {
                char c = src[i];
                if (c == '<')
                {
                    inTag = true;
                    continue;
                }
                if (inTag)
                {
                    if (c == '>') inTag = false;
                    continue;
                }
                if (c != '\n' && c != '\r') count++;
            }
            return count;
        }

        private static string CollapseLineBreaks(string src)
        {
            if (string.IsNullOrEmpty(src)) return src;
            return src.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
        }

        // 字幕长度上限（可见字符数，0 不限制）
        private static int GetSubtitleMaxLineChars()
        {
            try
            {
                if (Subtitle.Config.Settings.SubtitleMaxLineChars != null)
                    return Mathf.Clamp(Subtitle.Config.Settings.SubtitleMaxLineChars.Value, 0, 200);
            }
            catch { }
            return 0;
        }

        // 按可见字符数截断（跳过富文本标签）；超限时保留 cap-1 个可见字符并追加“…”
        private static string TruncateVisibleChars(string src, int cap)
        {
            if (string.IsNullOrEmpty(src) || cap <= 0) return src;

            // 先数一遍可见字符，未超限原样返回
            bool inTag = false;
            int count = 0;
            for (int i = 0; i < src.Length; i++)
            {
                char c = src[i];
                if (c == '<') { inTag = true; continue; }
                if (inTag) { if (c == '>') inTag = false; continue; }
                if (c == '\n' || c == '\r') continue;
                count++;
                if (count > cap) break;
            }
            if (count <= cap) return src;

            // 超限：保留 cap-1 个可见字符（留 1 个字符位给省略号），标签照常拷贝
            int keep = Mathf.Max(1, cap - 1);
            var sb = new System.Text.StringBuilder(src.Length + 1);
            inTag = false;
            count = 0;
            for (int i = 0; i < src.Length; i++)
            {
                char c = src[i];
                if (c == '<') { inTag = true; sb.Append(c); continue; }
                if (inTag)
                {
                    sb.Append(c);
                    if (c == '>') inTag = false;
                    continue;
                }
                if (count >= keep) break; // 截断点之后的闭合标签一并丢弃（Unity 富文本容忍未闭合标签）
                sb.Append(c);
                if (c != '\n' && c != '\r') count++;
            }
            sb.Append('…');
            return sb.ToString();
        }

        // 字幕通道的文本处理入口：自动换行 / 长度上限 / 截断省略号（滚动模式保留全文，由滚动展示完整台词）
        private static string ApplySubtitleWrap(string src)
        {
            if (BilingualSubtitles.HasSecondary(src)) return src;
            if (ShouldUseAutoLongMarquee(src))
                return CollapseLineBreaks(src);

            bool wrapEnabled = Subtitle.Config.Settings.SubtitleWrap != null && Subtitle.Config.Settings.SubtitleWrap.Value;
            int limit = (Subtitle.Config.Settings.SubtitleWrapLength != null)
                ? Subtitle.Config.Settings.SubtitleWrapLength.Value
                : 0;
            int cap = GetSubtitleMaxLineChars();

            if (wrapEnabled)
            {
                // 换行模式下长度上限充当换行宽度：与原换行阈值取较小值（0 表示该项不限制）
                int eff = limit > 0 ? (cap > 0 ? Mathf.Min(limit, cap) : limit) : cap;
                return ApplyWrapBySetting(src, true, eff);
            }

            // 不换行：超出上限且未开滚动 → 截断并补省略号；开滚动则保留全文
            bool marquee = Subtitle.Config.Settings.SubtitleMarqueeEnabled == null
                || Subtitle.Config.Settings.SubtitleMarqueeEnabled.Value;
            if (cap > 0 && !marquee)
                return TruncateVisibleChars(src, cap);
            return src;
        }

    }
}
