using TMPro;
using Subtitle.Utils;
#if GAME_IL2CPP
using BepInEx.Unity.IL2CPP.Utils;
#endif
// Filename: Subtitle.Danmaku.cs
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SubtitleSystem
{
    // 注意：SubtitleManager 在 SubtitleComponent.cs 已被标记为 partial
    public partial class SubtitleManager
    {
        //Debug日志
        private static void DLog(string msg)
        {
            try
            {
                if (!Subtitle.Config.Settings.DanmakuDebugVerbose.Value ||
                    !Subtitle.Utils.LogThrottle.Allow("danmaku.verbose", 1)) return;
                Subtitle.Plugin.Log?.LogInfo(msg);
            }
            catch { }
        }

        // ===== 弹幕层字段 =====
        private RectTransform _danmakuLayer;
        private CanvasGroup _danmakuGroup;
        private bool _danmakuInited;

        // 车道（lane）控制
        private class DanmakuLane
        {
            public float lastSpawnTime;
            public float lastTextWidth;
            public float lastSpeed;
        }

        private DanmakuLane[] _lanes;
        private int _laneCount = 8;
        private float _danmakuLaneHeight;
        private float _danmakuClearAt;

        // 运动/间隔参数（会在 ApplyDanmakuSettings 重载）
        private float _speedPxPerSec = 180f;
        private int _minGapPx = 40;
        private int _fontSizeOverride = 0; // 0 表示不覆盖，用预设
        private float _densityMultiplier = 1f;
        private float _danmakuOpacity = 1f;
        private bool _lengthSpeedEnabled;
        private float _lengthSpeedMultiplier = 0.5f;
        private int _lengthSpeedStartChars = 20;
        private int _lengthSpeedStepChars = 20;
        private float _lengthSpeedMaxMultiplier = 4f;
        private float _laneVerticalSpacingPx = 8f;

        // 简单对象池（减少 GC）
        private readonly Queue<GameObject> _pool = new Queue<GameObject>();

        // === 新增：发送队列与节流 ===
        private struct DanmakuItem { public string Text; public Color Color; public SubtitleEffectPlan Effects; }
        private const int MaxQueuedDanmaku = 32;
        private readonly Queue<DanmakuItem> _danmakuQueue = new Queue<DanmakuItem>(4);
        private bool _spawnLoopRunning;
        private float _spawnDelaySec = 0.2f; // 默认 0.2s（可被设置覆盖）
        private WaitForSecondsRealtime _spawnDelayWait = new WaitForSecondsRealtime(0.2f);

        // ===== 初始化弹幕层 =====
        public void InitializeDanmakuLayer()
        {
            if (_danmakuInited) return;
            if (this == null || this.transform == null) return;

            // 创建全屏 RectTransform 容器
            var go = UnityCompat.CreateGameObject("DanmakuLayer", typeof(RectTransform), typeof(CanvasGroup));
            go.transform.SetParent(this.transform, false);
            _danmakuGroup = go.GetComponent<CanvasGroup>();
            _danmakuGroup.interactable = false;
            _danmakuGroup.blocksRaycasts = false;
            _danmakuGroup.alpha = _combatVisibility.DanmakuOpacity;
            _danmakuLayer = go.GetComponent<RectTransform>();
            _danmakuLayer.anchorMin = new Vector2(0f, 0f);
            _danmakuLayer.anchorMax = new Vector2(1f, 1f);
            _danmakuLayer.pivot = new Vector2(0.5f, 0.5f);
            _danmakuLayer.sizeDelta = Vector2.zero;

            // 读一次配置（若没有 Settings 则使用默认）
            ApplyDanmakuSettings();

            _danmakuInited = true;
            if (Subtitle.Config.Settings.DanmakuDebugVerbose?.Value == true) DLog("[Danmaku] Layer inited. lanes=" + _laneCount);
        }

        private float _danmakuTopOffsetPercent = 0.10f;  // 顶部起点，默认 10% 屏高
        private float _danmakuAreaMaxPercent = 0.35f;    // 最大占用高度，默认 35%

        // 供外部（例如 Settings 变更时）调用，实时更新配置
        public void ApplyDanmakuSettings()
        {
            try
            {
                int newLaneCount = Mathf.Max(1, Subtitle.Config.Settings.DanmakuLanes.Value);
                if (_lanes == null || _lanes.Length != newLaneCount)
                {
                    _lanes = new DanmakuLane[newLaneCount];
                    for (int i = 0; i < _lanes.Length; i++) _lanes[i] = new DanmakuLane();
                }
                _laneCount = newLaneCount;
                _speedPxPerSec = Mathf.Max(30f, Subtitle.Config.Settings.DanmakuSpeed.Value);
                _densityMultiplier = Subtitle.Config.Settings.DanmakuDensityMultiplier != null
                    ? Mathf.Clamp(Subtitle.Config.Settings.DanmakuDensityMultiplier.Value, 0.25f, 3f)
                    : 1f;
                _danmakuOpacity = Subtitle.Config.Settings.DanmakuOpacity != null
                    ? Mathf.Clamp(Subtitle.Config.Settings.DanmakuOpacity.Value, 0.1f, 1f)
                    : 1f;
                _lengthSpeedEnabled = Subtitle.Config.Settings.DanmakuLengthSpeedEnabled != null &&
                    Subtitle.Config.Settings.DanmakuLengthSpeedEnabled.Value;
                _lengthSpeedMultiplier = Subtitle.Config.Settings.DanmakuLengthSpeedMultiplier != null
                    ? Mathf.Clamp(Subtitle.Config.Settings.DanmakuLengthSpeedMultiplier.Value, 0f, 2f)
                    : 0.5f;
                _lengthSpeedStartChars = Subtitle.Config.Settings.DanmakuLengthSpeedStartChars != null
                    ? Mathf.Clamp(Subtitle.Config.Settings.DanmakuLengthSpeedStartChars.Value, 0, 200)
                    : 20;
                _lengthSpeedStepChars = Subtitle.Config.Settings.DanmakuLengthSpeedStepChars != null
                    ? Mathf.Clamp(Subtitle.Config.Settings.DanmakuLengthSpeedStepChars.Value, 1, 100)
                    : 20;
                _lengthSpeedMaxMultiplier = Subtitle.Config.Settings.DanmakuLengthSpeedMaxMultiplier != null
                    ? Mathf.Clamp(Subtitle.Config.Settings.DanmakuLengthSpeedMaxMultiplier.Value, 1f, 10f)
                    : 4f;
                _laneVerticalSpacingPx = Subtitle.Config.Settings.DanmakuLaneVerticalSpacingPx != null
                    ? Mathf.Clamp(Subtitle.Config.Settings.DanmakuLaneVerticalSpacingPx.Value, 0f, 50f)
                    : 8f;
                int baseGap = Mathf.Max(0, Subtitle.Config.Settings.DanmakuMinGapPx.Value);
                _minGapPx = Mathf.RoundToInt(baseGap / _densityMultiplier);
                _fontSizeOverride = Mathf.Max(0, Subtitle.Config.Settings.DanmakuFontSize.Value);
                // 发送间隔
                float baseSpawnDelay = Mathf.Clamp(
                    Subtitle.Config.Settings.DanmakuSpawnDelaySec != null 
                    ? Subtitle.Config.Settings.DanmakuSpawnDelaySec.Value
                    : 0.2f, 0f, 1f);
                _spawnDelaySec = baseSpawnDelay / _densityMultiplier;
                _spawnDelayWait = _spawnDelaySec > 0f ? new WaitForSecondsRealtime(_spawnDelaySec) : null;

                _danmakuTopOffsetPercent = Mathf.Clamp01(
                    Subtitle.Config.Settings.DanmakuTopOffsetPercent.Value);
                _danmakuAreaMaxPercent = Mathf.Clamp01(
                    Subtitle.Config.Settings.DanmakuAreaMaxPercent.Value);
                if (Subtitle.Config.Settings.DanmakuDebugVerbose?.Value == true) DLog("[Danmaku] ApplySettings lanes=" + _laneCount +
                    " speed=" + _speedPxPerSec +
                    " density=" + _densityMultiplier +
                    " opacity=" + _danmakuOpacity +
                    " minGap=" + _minGapPx +
                    " spawnDelay=" + _spawnDelaySec +
                    " fontOverride=" + _fontSizeOverride +
                    " top%=" + _danmakuTopOffsetPercent +
                    " area%=" + _danmakuAreaMaxPercent);
                ApplyDanmakuOpacityToItems();
            }
            catch { }
        }

        public void RefreshDanmakuStyles()
        {
            if (_danmakuLayer == null) return;
            for (int i = 0; i < _danmakuLayer.childCount; i++)
            {
                var child = _danmakuLayer.GetChild(i);
                var txt = child.GetComponent<TextMeshProUGUI>();
                if (txt == null) continue;
                Subtitle.Config.Settings.ApplyDanmakuTextOverrides(txt);
                var raw = child.GetComponent<SubtitleRawText>();
                if (raw != null)
                {
                    SubtitleChannelFonts.SetText(txt, raw.Value, Subtitle.Config.Settings.Channel.Danmaku);
                    raw.DanmakuEffects?.InvalidateStyle();
                }
            }
            ApplyDanmakuOpacityToItems();
        }

        private void ApplyDanmakuOpacityToItems()
        {
            if (_danmakuLayer == null) return;
            for (int i = 0; i < _danmakuLayer.childCount; i++)
            {
                var child = _danmakuLayer.GetChild(i);
                var group = child.GetComponent<CanvasGroup>();
                if (group == null) group = child.gameObject.AddComponent<CanvasGroup>();
                group.alpha = _danmakuOpacity;
            }
        }

        // ===== 外部 API：添加一条弹幕 =====
        public void AddDanmaku(string text, Color color)
        {
            TryAddDanmaku(text, color);
        }

        internal bool TryAddDanmaku(string text, Color color, SubtitleEffectPlan effects = null)
        {
            if (!_danmakuInited) InitializeDanmakuLayer();
            if (_hudHidden || _danmakuLayer == null || string.IsNullOrEmpty(text)) return false;
            // 弹幕优先跟上当前语音，积压时丢弃最旧的一条。
            if (_danmakuQueue.Count >= MaxQueuedDanmaku)
                _danmakuQueue.Dequeue();
            if (DebugDialogueEffects.Enabled) effects = DebugDialogueEffects.Direct(effects, text);
            _danmakuQueue.Enqueue(new DanmakuItem { Text = text, Color = color, Effects = effects });
            if (!_spawnLoopRunning) this.StartCoroutine(CoSpawnLoop());
            if (effects?.TestKind > 0) SubtitlePerformance.TestAccepted(1, effects.TestKind);
            return true;
        }

        // 逐条发送弹幕（有间隔），车道不可用时等待直到可用
        private static readonly WaitForSecondsRealtime _laneBusyWait = new WaitForSecondsRealtime(0.05f); // 车道繁忙时的重试步进（缓存避免分配）

        private IEnumerator CoSpawnLoop()
        {
            _spawnLoopRunning = true;
            try
            {
                while (_danmakuQueue.Count > 0)
                {
                    var item = _danmakuQueue.Peek();
                    bool spawned = false;
                    bool failed = false;
                    try
                    {
                        using (SubtitlePerformance.Measure(PerfPart.Danmaku))
                            spawned = TrySpawnDanmaku(item);
                    }
                    catch (Exception error)
                    {
                        failed = true;
                        if (LogThrottle.Allow("danmaku.spawn", 10))
                            Subtitle.Plugin.Log?.LogWarning("[Danmaku] Could not display queued line: " + error);
                    }

                    if (spawned || failed)
                        _danmakuQueue.Dequeue();

                    if (!spawned)
                        yield return _laneBusyWait;
                    else if (_spawnDelayWait != null)
                        yield return _spawnDelayWait;
                }
            }
            finally
            {
                _spawnLoopRunning = false;
            }
        }

        // ===== 内部：移动协程（右→左） =====
        private IEnumerator CoMoveLeft(GameObject go, float x, float endX, float speedPxPerSec, int lane, float parentHeight)
        {
            var rt = (RectTransform)go.transform;
            bool first = true;
            var effects = go.GetComponent<SubtitleRawText>()?.DanmakuEffects;
            while (x > endX)
            {
                using (SubtitlePerformance.Measure(PerfPart.Danmaku))
                {
                    if (!_hudHidden && _combatVisibility.DanmakuOpacity > 0f) effects?.UpdateDialogue(Time.unscaledTime);
                    x -= speedPxPerSec * Time.unscaledDeltaTime;
                    rt.anchoredPosition = new Vector2(x, GetDanmakuLaneY(lane, parentHeight));
                    if (first && Subtitle.Config.Settings.DanmakuDebugVerbose?.Value == true)
                        DLog("[Danmaku] moving... x=" + x + " y=" + rt.anchoredPosition.y);
                    first = false;
                }
                yield return null;
            }
            DLog("[Danmaku] recycle");
            Recycle(go);
        }

        private float GetDanmakuLaneY(int lane, float parentHeight) =>
            parentHeight * (0.5f - _danmakuTopOffsetPercent) - (lane + 0.5f) * _danmakuLaneHeight;

        private int PickLaneGreedy(int laneCountEffective, float incomingSpeed, float parentWidth)
        {
            float now = Time.unscaledTime;
            if (_lanes == null || _lanes.Length == 0) return 0;
            if (laneCountEffective < 1) laneCountEffective = 1;
            if (laneCountEffective > _lanes.Length) laneCountEffective = _lanes.Length;
            // 从 0 开始顺序找——最大化复用低编号车道
            for (int i = 0; i < laneCountEffective; i++)
            {
                float previousSpeed = _lanes[i].lastSpeed > 0f ? _lanes[i].lastSpeed : _speedPxPerSec;
                float minInterval;
                if (incomingSpeed > previousSpeed + 0.01f)
                {
                    // 后一条更快时会持续追近前一条；保守等待前一条完全离屏，避免同车道追尾重叠
                    minInterval = (parentWidth + _lanes[i].lastTextWidth + 40f) / Mathf.Max(1f, previousSpeed);
                }
                else
                {
                    minInterval = (_lanes[i].lastTextWidth + _minGapPx) / Mathf.Max(1f, previousSpeed);
                }
                if (now - _lanes[i].lastSpawnTime >= minInterval) return i;
            }
            return -1;
        }

        // 真的去生成一条弹幕；成功 true，车道忙 false  
        private bool TrySpawnDanmaku(DanmakuItem item)
        {
            // A busy lane used to reapply fonts and measure the same queued item every 50 ms.
            float speed = GetDanmakuItemSpeed(item.Text);
            var area = _danmakuLayer.rect;
            float width = area.width < 1f ? Screen.width : area.width;
            float height = area.height < 1f ? Screen.height : area.height;
            int lanes = _laneCount;
            if (_danmakuLaneHeight > 0f && Time.unscaledTime < _danmakuClearAt)
                lanes = Mathf.Clamp(Mathf.FloorToInt(height * _danmakuAreaMaxPercent / _danmakuLaneHeight), 1, lanes);
            int lane = PickLaneGreedy(lanes, speed, width);
            if (lane < 0) return false;

            var go = GetDanmakuItem();
            try
            {
                return TrySpawnDanmaku(go, item.Text, item.Color, item.Effects, speed, width, height, lane);
            }
            catch
            {
                if (go != null) Destroy(go);
                throw;
            }
        }

        private bool TrySpawnDanmaku(GameObject go, string text, Color color, SubtitleEffectPlan effects,
            float itemSpeed, float parentW, float parentH, int lane)
        {
            var rt = (RectTransform)go.transform;
            var txt = go.GetComponent<TextMeshProUGUI>();
            var raw = go.GetComponent<SubtitleRawText>() ?? go.AddComponent<SubtitleRawText>();
            raw.Value = text;
            // Resolve fonts once against the new line, never the previous pool occupant.
            using (SubtitlePerformance.Measure(PerfPart.TextStyle))
            {
                Subtitle.Config.Settings.ApplyDanmakuTextOverrides(txt, text);
                if (BilingualSubtitles.HasSecondary(txt.text))
                    txt.text = SubtitleChannelFonts.AlignBilingual(txt, txt.text, float.PositiveInfinity);
            }
            txt.richText = true;
            txt.enableWordWrapping = false;
            txt.overflowMode = TextOverflowModes.Overflow;
            txt.raycastTarget = false;



            // ★ 最终颜色：由调用方传入（稍后来自 Settings.DanmakuTextColor）
            txt.color = color;

            // 计算尺寸（preferred* 按需计算，无需强制重建所有 Canvas）
            float textWidth = txt.preferredWidth;
            float textHeight = txt.preferredHeight;

            // 区域与车道
            float laneH = Mathf.Max(textHeight, txt.fontSize) + _laneVerticalSpacingPx;
            if (BilingualSubtitles.Mode(Subtitle.Config.Settings.Channel.Danmaku) != BilingualMode.Off)
                laneH = Mathf.Max(laneH, SubtitleChannelFonts.MeasureFragment(txt, "Aa\n<size=82%>Aa</size>").y + _laneVerticalSpacingPx);
            if (Time.unscaledTime >= _danmakuClearAt) _danmakuLaneHeight = 0f;
            laneH = Mathf.Max(laneH, _danmakuLaneHeight);
            float maxAreaH = Mathf.Max(laneH, parentH * _danmakuAreaMaxPercent);

            int maxByArea = Mathf.Max(1, Mathf.FloorToInt(maxAreaH / laneH));
            int laneCountEffective = Mathf.Min(_laneCount, maxByArea);

            // This frame's first free lane is still the first free one after measuring.
            // A taller row can only remove lanes from the end of the range.
            if (lane >= laneCountEffective)
            {
                // 车道暂不可用：把对象放回池里，告诉上层“稍后再来”
                Recycle(go);
                return false;
            }

            // Single and bilingual rows share the same lane spacing.
            _danmakuLaneHeight = laneH;

            // 起止点（右进左出）
            float margin = 20f;
            float startX = +(parentW * 0.5f) + (textWidth * 0.5f) + margin;
            float endX = -(parentW * 0.5f) - (textWidth * 0.5f) - margin;

            // 放置起点
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(textWidth, textHeight);
            rt.anchoredPosition = new Vector2(startX, GetDanmakuLaneY(lane, parentH));
            go.SetActive(true);

            if (effects != null)
            {
                if (raw.DanmakuEffects == null) raw.DanmakuEffects = new SubtitleEffectRenderer(txt, Subtitle.Api.SubtitleEffectChannel.Danmaku);
                raw.DanmakuEffects.SetPlan(effects, Time.unscaledTime, go.GetInstanceID());
            }

            // 占用记录
            _lanes[lane].lastSpawnTime = Time.unscaledTime;
            _lanes[lane].lastTextWidth = textWidth;
            _lanes[lane].lastSpeed = itemSpeed;

            // 开始移动
            _danmakuClearAt = Mathf.Max(_danmakuClearAt, Time.unscaledTime + (startX - endX) / itemSpeed);
            this.StartCoroutine(CoMoveLeft(go, startX, endX, itemSpeed, lane, parentH));
            return true;
        }

        private float GetDanmakuItemSpeed(string text)
        {
            if (!_lengthSpeedEnabled) return _speedPxPerSec;
            int visibleChars = CountVisibleChars(text);
            float extraUnits = Mathf.Max(0f, visibleChars - _lengthSpeedStartChars) / _lengthSpeedStepChars;
            float factor = Mathf.Clamp(1f + extraUnits * _lengthSpeedMultiplier, 1f, _lengthSpeedMaxMultiplier);
            return _speedPxPerSec * factor;
        }

        // ===== 对象池 =====
        private GameObject GetDanmakuItem()
        {
            GameObject go = null;
            if (_pool.Count > 0) go = _pool.Dequeue();

            if (go == null)
            {
                go = UnityCompat.CreateGameObject("DanmakuItem", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(CanvasGroup));
                go.transform.SetParent(_danmakuLayer, false);

                var txt = go.GetComponent<TextMeshProUGUI>();
                txt.alignment = TextAlignmentOptions.Left;
                txt.enableWordWrapping = false;
                txt.overflowMode = TextOverflowModes.Overflow;
                txt.raycastTarget = false;
            }

            var group = go.GetComponent<CanvasGroup>();
            if (group == null) group = go.AddComponent<CanvasGroup>();
            group.alpha = _danmakuOpacity;

            return go;
        }

        private void Recycle(GameObject go)
        {
            if (go == null) return;
            // Pool ownership ends here even if the parent is already inactive
            // and Unity does not deliver another OnDisable to the child.
            go.GetComponent<SubtitleRawText>()?.DanmakuEffects?.Clear();
            go.SetActive(false);
            _pool.Enqueue(go);
        }

    }
}
