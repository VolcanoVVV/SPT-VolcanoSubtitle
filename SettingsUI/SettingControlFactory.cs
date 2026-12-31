using Newtonsoft.Json.Linq;
#if GAME_IL2CPP
using KeyboardShortcut = BepInEx.Unity.IL2CPP.Configuration.KeyboardShortcut;
#endif
using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using Subtitle.Config;
using Subtitle.Utils;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Subtitle.SettingsUI
{
    /// <summary>
    /// 按 ConfigEntry 的 SettingType 自动生成对应控件。
    /// 所有控件只读写 entry.Value（BoxedValue），SettingChanged → 运行期刷新走现有链路。
    /// </summary>
    // partial：*FontFamilyCsv 字体列表编辑器在 SettingControlFactory.FontListEditor.cs
    internal static partial class SettingControlFactory
    {
        private static readonly Color RowBg = new Color(.105f,.13f,.133f,1);
        private static readonly Color BtnNormal = new Color(.18f,.211f,.215f,1);
        private static readonly Color BtnOn = new Color(.21f, .37f, .25f, 1f);
        private static readonly Color SliderBg = new Color(0.30f, 0.30f, 0.30f, 1f);
        private static readonly Color SliderHandle = UiWidgets.DialogueAccent;
        private static readonly Color InputBg = new Color(.14f,.166f,.175f,1);
        private static readonly Color HintGray = new Color(0.65f, 0.65f, 0.65f, 1f);

        // 键名里冗余的频道前缀，显示时剥掉（仅外观，不改实际 Key）
        private static readonly string[] s_ChannelPrefixes = { "字幕 ", "弹幕 ", "3D气泡 ", "主播模式 " };

        // 各 section 名与 Setting.cs 中 private const 保持一致（字面量副本）
        private const string DebugSectionName = "99. 测试";

        // ---------- 过滤 ----------

        internal static bool ShouldSkip(ConfigEntryBase entry)
        {
            if (entry == null || entry.Definition == null) return true;
            var font = Settings.ChannelFontSlot(entry);
            if (font.HasValue && !FontLanguage.Visible(font.Value, I18n.CurrentLanguage)) return true;
            // 图形化设置入口仍是 F12 的 IMGUI 按钮，不在设置窗口内重复生成。
            // 注意："99. 测试" 调试区不再整体跳过，作为普通分类进 GUI。
            var attrs = GetCmAttributes(entry);
            if (attrs != null && attrs.CustomDrawer != null) return true;
            // 以下值由 布局中的专用行渲染，普通列表里不再生成泛型字符串控件。
            if (ReferenceEquals(entry, Settings.UiLanguage) ||
                ReferenceEquals(entry, Settings.TextPresetName) ||
                ReferenceEquals(entry, Settings.SubtitleFontBundleName) ||
                ReferenceEquals(entry, Settings.DanmakuFontBundleName) ||
                ReferenceEquals(entry, Settings.World3DFontBundleName) ||
                ReferenceEquals(entry, Settings.World3DPreferSdfText) || IsFontFamilyCsvEntry(entry)) return true;
            // Preserve old cfg/preset keys. TMP underlay inherits the text alpha,
            // and Lab broadcasts have no actor anchor for a 3D bubble.
            if (ReferenceEquals(entry, Settings.SubtitleShadowUseGraphicAlpha) ||
                ReferenceEquals(entry, Settings.DanmakuShadowUseGraphicAlpha) ||
                ReferenceEquals(entry, Settings.World3DShadowUseGraphicAlpha) ||
                ReferenceEquals(entry, Settings.W3dRole_LabAnnouncer) ||
                ReferenceEquals(entry, Settings.W3dText_LabAnnouncer)) return true;
            return false;
        }

        internal static string GetDisplaySection(ConfigEntryBase entry)
        {
            // 继续使用旧配置键，界面内按用途显示。
            if (ReferenceEquals(entry, Settings.SettingsWindowOpacity)) return Settings.InterfaceSection;
            if (ReferenceEquals(entry, Settings.VoiceDedupWindowSec)) return Settings.CompatibilitySection;
#if GAME_4_1 && !GAME_IL2CPP
            if (ReferenceEquals(entry, Settings.ReplaceNativeSubtitles) ||
                ReferenceEquals(entry, Settings.SubRole_NativeStory) ||
                ReferenceEquals(entry, Settings.SubText_Narrator)) return Settings.ModIntegrationSection;
#endif
            if (ReferenceEquals(entry, Settings.World3DShortFadesMigrated)) return Settings.DebugSection;
            if (IsVoiceRangeEntry(entry) || entry.SettingType == typeof(BilingualMode) ||
                ReferenceEquals(entry, Settings.CombatSubtitleEnabled) ||
                ReferenceEquals(entry, Settings.CombatSubtitleOnFire) ||
                entry.Definition.Key.StartsWith("瞄准简化 ", StringComparison.Ordinal))
                return Settings.GeneralSection;
            return entry.Definition.Section;
        }

        private static bool IsVoiceRangeEntry(ConfigEntryBase entry)
        {
            return ReferenceEquals(entry, Settings.SubtitleMaxDistanceMeters) ||
                   ReferenceEquals(entry, Settings.DanmakuMaxDistanceMeters) ||
                   ReferenceEquals(entry, Settings.World3DMinDistanceMeters) ||
                   ReferenceEquals(entry, Settings.World3DMaxDistanceMeters) ||
                   ReferenceEquals(entry, Settings.SubtitleIgnoreDynamicHearing) ||
                   ReferenceEquals(entry, Settings.DanmakuIgnoreDynamicHearing) ||
                   ReferenceEquals(entry, Settings.World3DIgnoreDynamicHearing);
        }

        internal enum SettingTier
        {
            Basic,
            Advanced,
            Developer
        }

        internal static SettingTier GetSettingTier(ConfigEntryBase entry)
        {
            if (s_LayoutAppearance != null && ReferenceEquals(s_LayoutAppearance.Option.Entry, entry))
                return (SettingTier)s_LayoutAppearance.Tier;
            var attributes = GetCmAttributes(entry);
            string section = GetDisplaySection(entry);
            if (attributes?.IsDeveloperOnly == true || section == DebugSectionName)
                return SettingTier.Developer;
            if (attributes?.IsAdvanced == true ||
                section.EndsWith(" - 进阶", StringComparison.Ordinal) ||
                section.EndsWith(" - 角色颜色", StringComparison.Ordinal) ||
                section.EndsWith(" - 角色文本颜色", StringComparison.Ordinal))
                return SettingTier.Advanced;
            return SettingTier.Basic;
        }

        internal static ConfigurationManagerAttributes GetCmAttributes(ConfigEntryBase entry)
        {
            var tags = entry != null && entry.Description != null ? entry.Description.Tags : null;
            if (tags == null) return null;
            for (int i = 0; i < tags.Length; i++)
            {
                var attrs = tags[i] as ConfigurationManagerAttributes;
                if (attrs != null) return attrs;
            }
            return null;
        }

        internal static string FormatEntryLabel(string key)
        {
            if (string.IsNullOrEmpty(key)) return key;
            for (int i = 0; i < s_ChannelPrefixes.Length; i++)
            {
                var p = s_ChannelPrefixes[i];
                if (key.StartsWith(p, StringComparison.Ordinal) && key.Length > p.Length)
                    return key.Substring(p.Length);
            }
            return key;
        }

        // 子选项缩进：Config 侧在 ConfigurationManagerAttributes.Indent 标记从属级别（0=普通项），
        // 这里按级别给整行/整块左侧加布局留白（不动标签文本 —— 标签在 I18n 等处也按原文查找）
        private const int IndentPxPerLevel = 24;

        private static int GetIndentLevel(ConfigEntryBase entry)
        {
            if (s_LayoutAppearance != null && ReferenceEquals(s_LayoutAppearance.Option.Entry, entry)) return 0;
            var attrs = GetCmAttributes(entry);
            return attrs != null && attrs.Indent > 0 ? attrs.Indent : 0;
        }

        // ---------- 入口 ----------

        // requestRebuild updates related rows when a setting changes their state or structure.
        internal static void Build(ConfigEntryBase entry, RectTransform parent, Action<string> setHint, Action requestRebuild = null)
        {
            // 显示名/悬停说明走 I18n；语言表缺失时回落到 剥频道前缀的键 / ConfigDescription 原文
            string key = GetEntryTextKey(entry);
            string label = s_LayoutAppearance?.Name ?? I18n.SettingName(key, FormatEntryLabel(key));
            string tooltip = I18n.SettingDesc(key, entry.Description != null ? entry.Description.Description : null);
            var type = entry.SettingType;
            if (type == typeof(BilingualMode))
                tooltip += "\n" + I18n.Text("Bilingual.CoverageHint", "角色原声台词资源暂未补齐，随包目前仅部分英语角色支持双语。");

            if (type == typeof(bool))
            {
                BuildBool(entry, parent, label, tooltip, setHint, requestRebuild);
            }
            else if (type == typeof(Color))
            {
                BuildColor(entry, parent, label, tooltip, setHint);
            }
            else if (type.IsEnum)
            {
                BuildEnumPicker(entry, parent, label, tooltip, setHint);
            }
            else if (type == typeof(KeyboardShortcut))
            {
                BuildShortcut(entry, parent, label, tooltip, setHint);
            }
            else if (type == typeof(string))
            {
                if (Settings.IsChannelFontEntry(entry))
                    BuildFontBundleRow(parent, (ConfigEntry<string>)entry, label, setHint, requestRebuild);
                else
                {
                    var list = GetAcceptableList(entry);
                    if (list != null) BuildListPicker(entry, parent, label, tooltip, setHint, list);
                    else BuildStringInput(entry, parent, label, tooltip, setHint);
                }
            }
            else if (type == typeof(int) || type == typeof(float))
            {
                var list = GetAcceptableList(entry);
                if (list != null) BuildListPicker(entry, parent, label, tooltip, setHint, list);
                else BuildNumber(entry, parent, label, tooltip, setHint);
            }
            else
            {
                BuildUnsupported(entry, parent, label, tooltip, setHint);
            }
        }

        private static string GetEntryTextKey(ConfigEntryBase entry)
        {
            string key = entry.Definition.Key;
#if GAME_4_1 && !GAME_IL2CPP
            if (ReferenceEquals(entry, Settings.ReplaceNativeSubtitles)) key = "VisitAPI 接管游戏原生字幕";
            if (ReferenceEquals(entry, Settings.SubText_Narrator)) key = "兼容字幕 文本颜色";
            if (ReferenceEquals(entry, Settings.SubRole_NativeStory)) key = "兼容字幕 角色名颜色";
#endif
            return key;
        }

        // ---------- 子选项组（Indent 折叠） ----------

        // 记录本次游戏会话中展开的组。相同角色名在不同颜色页各用独立状态。
        private static readonly HashSet<string> s_ExpandedGroups = new HashSet<string>(StringComparer.Ordinal);

        internal static void ExpandLayoutGroup(string id) => s_ExpandedGroups.Add("layout:" + id);

        private static string GetCollapseKey(ConfigEntryBase entry) => entry.Definition.ToString();

#if GAME_4_1 && !GAME_IL2CPP
        private static bool IsVisitApiOption(ConfigEntryBase entry) =>
            ReferenceEquals(entry, Settings.SubText_Narrator) ||
            ReferenceEquals(entry, Settings.SubRole_NativeStory) ||
            ReferenceEquals(entry, Settings.IntegrationChineseFont) ||
            ReferenceEquals(entry, Settings.IntegrationWesternFont) ||
            ReferenceEquals(entry, Settings.IntegrationFontSize) ||
            ReferenceEquals(entry, Settings.IntegrationBackground) ||
            ReferenceEquals(entry, Settings.IntegrationBackgroundColor) ||
            ReferenceEquals(entry, Settings.IntegrationPaddingX) ||
            ReferenceEquals(entry, Settings.IntegrationPaddingY) ||
            ReferenceEquals(entry, Settings.IntegrationOffsetX) ||
            ReferenceEquals(entry, Settings.IntegrationOffsetY) ||
            ReferenceEquals(entry, Settings.IntegrationTypewriter) ||
            ReferenceEquals(entry, Settings.IntegrationCharactersPerSecond);
#endif

        // 按显示顺序构建整个分类的普通条目，并把连续的 Indent>=1 条目归到最近一个 bool 开关父项下：
        // - 子项始终构建（默认收起），父行最左侧始终带 ▼/▶ 折叠按钮；
        // - 父开关为 false：子项整组置灰不可编辑（CanvasGroup 半透明 + 禁交互），开启后恢复正常；
        // - 孤儿（缩进条目上方最近的非缩进项不是 bool 开关，如 4.1 进阶的“朝向更新间隔”——
        //   它真正的父项“朝向玩家”在 4.0 分类）：不建组、不置灰，按原样缩进渲染。
        // requestRebuild：父开关被切换/重置后由 SettingsWindow 重建中栏（保留滚动位置），
        // 子项置灰状态在重建构建时按父开关当前值统一应用，无需额外的实时联动。
        private static Dictionary<int, List<int>> FindSettingGroups(IList<ConfigEntryBase> entries)
        {
            // 第一遍：识别分组。父项必须是 bool 开关 —— 当前配置里所有合法父项都是启用类开关；
            // 非 bool 的非缩进项（数值/枚举等）不构成父项，其后的缩进条目按孤儿处理
            var childrenOf = new Dictionary<int, List<int>>();
            int lastHead = -1;  // 最近一个 Indent==0 条目下标
            int openGroup = -1; // 当前已开组的父项下标（-1 = 不在组内）
            for (int i = 0; i < entries.Count; i++)
            {
                if (IsVoiceRangeEntry(entries[i])) continue;
                if (GetIndentLevel(entries[i]) <= 0)
                {
                    lastHead = i;
                    openGroup = -1;
                    continue;
                }
                if (openGroup >= 0)
                {
                    childrenOf[openGroup].Add(i); // 组已开：后续缩进条目延续本组
                    continue;
                }
                if (lastHead >= 0 && entries[lastHead].SettingType == typeof(bool))
                {
                    var list = new List<int> { i };
                    childrenOf.Add(lastHead, list);
                    openGroup = lastHead;
                }
                // 否则：孤儿，不建组
            }

            return childrenOf;
        }

        // 父开关关闭时子项整组置灰：半透明 + 不可交互 + 不接收射线（悬停提示也随之失效，属预期：
        // 功能已关闭，子项不可改也不需要说明）；父开关开启后完全恢复。
        // 折叠按钮在父行上，不在 childRows 里，永远不会被置灰。
        private const float GroupDisabledAlpha = 0.4f;

        private static void ApplyGroupGrayState(RectTransform rows, bool groupOn)
        {
            var group = rows.GetComponent<CanvasGroup>();
            if (group == null) group = rows.gameObject.AddComponent<CanvasGroup>();
            group.alpha = groupOn ? 1f : GroupDisabledAlpha;
            group.interactable = groupOn;
            group.blocksRaycasts = groupOn;
        }

        private static void AddGroupCollapseButton(Transform header, string key, RectTransform rows)
        {
            var button = CreateLayoutButton((RectTransform)header, "GroupFold", "", 28f);
            button.transform.SetSiblingIndex(0);
            var arrow = SettingsWindow.DrawIcon((RectTransform)button.transform, "chevron-right", 14f, 20f, Color.white);
            var layout = rows.gameObject.AddComponent<LayoutElement>();
            var stack = rows.GetComponent<VerticalLayoutGroup>();
            rows.gameObject.AddComponent<RectMask2D>();
            var input = rows.gameObject.AddComponent<CanvasGroup>();

            bool expanded = s_ExpandedGroups.Contains(key);
            rows.gameObject.SetActive(expanded);
            arrow.localRotation = Quaternion.Euler(0f, 0f, expanded ? -90f : 0f);

            button.onClick.AddManagedListener(() =>
            {
                expanded = !expanded;
                if (expanded) s_ExpandedGroups.Add(key);
                else s_ExpandedGroups.Remove(key);
                if (!expanded) SettingsWindow.HideFloatingHint();

                float startHeight = rows.gameObject.activeSelf
                    ? (layout.preferredHeight >= 0f ? layout.preferredHeight : LayoutUtility.GetPreferredHeight(rows))
                    : 0f;
                var startRotation = arrow.localRotation;
                var endRotation = Quaternion.Euler(0f, 0f, expanded ? -90f : 0f);
                rows.gameObject.SetActive(true);
                input.blocksRaycasts = input.interactable = false;
                LayoutRebuilder.ForceRebuildLayoutImmediate(rows);

                SettingsWindow.Animate(button, SettingsWindow.FoldDuration, progress =>
                {
                    float endHeight = expanded ? stack.preferredHeight : 0f;
                    arrow.localRotation = Quaternion.Slerp(startRotation, endRotation, progress);
                    if (progress < 1f)
                    {
                        layout.minHeight = layout.preferredHeight = Mathf.Lerp(startHeight, endHeight, progress);
                    }
                    else
                    {
                        layout.minHeight = layout.preferredHeight = -1f;
                        rows.gameObject.SetActive(expanded);
                        input.blocksRaycasts = input.interactable = true;
                    }
                });
            });
        }

        private static void BuildVoiceRangeChannel(RectTransform parent, string channel, ConfigEntry<bool> ignoreDynamic,
            ConfigEntry<float> fixedDistance, bool useDynamic, Action<string> setHint, Action requestRebuild)
        {
            bool worldBubbles = ReferenceEquals(fixedDistance, Settings.World3DMaxDistanceMeters);
            var origin = Settings.DistanceOrigin.Value;
            useDynamic &= origin != DistanceOriginMode.Camera;
            if (useDynamic)
            {
                BuildBool(ignoreDynamic, parent,
                    I18n.Format("VoiceRange.ChannelOverride", "{0} · 无视动态听力限制", channel),
                    I18n.Text("VoiceRange.OverrideHint", "开启后始终使用该频道的固定距离。关闭后，仅在以玩家为基准时应用动态听力。"),
                    setHint, requestRebuild);
                if (!ignoreDynamic.Value && origin == DistanceOriginMode.Player)
                {
                    if (worldBubbles) BuildWorld3DRange(parent, false, setHint, 2);
                    return;
                }
            }
            bool cameraOnly = useDynamic && !ignoreDynamic.Value;
            if (worldBubbles)
            {
                BuildWorld3DRange(parent, true, setHint, useDynamic ? 2 : 1, cameraOnly);
                return;
            }

            string label = cameraOnly ? I18n.Text("VoiceRange.CameraDistance", "摄像机固定距离（米）")
                : useDynamic ? I18n.Text("VoiceRange.FixedDistance", "固定距离（米）")
                : I18n.Format("VoiceRange.ChannelDistance", "{0} · 固定距离（米）", channel);
            string tooltip = I18n.SettingDesc(fixedDistance.Definition.Key, fixedDistance.Description.Description);
            BuildNumber(fixedDistance, parent, label, tooltip, setHint, useDynamic ? 2 : 1);
        }

        private static void BuildWorld3DRange(RectTransform parent, bool fixedMaximum, Action<string> setHint, int indent, bool cameraOnly = false)
        {
            var minimum = Settings.World3DMinDistanceMeters;
            var maximum = Settings.World3DMaxDistanceMeters;
            var outerRange = (AcceptableValueRange<float>)maximum.Description.AcceptableValues;
            float rangeEnd = outerRange.MaxValue;

            string label = fixedMaximum
                ? I18n.Text("VoiceRange.BubbleRange", "3D气泡 · 显示范围（米）")
                : I18n.Text("VoiceRange.BubbleNear", "3D气泡 · 近距离隐藏（米）");
            string hint = cameraOnly ? I18n.Text("VoiceRange.CameraBubbleHint", "最近距离对两种基准都生效。使用摄像机时，最远距离由右侧手柄控制。")
                : fixedMaximum
                ? I18n.Text("VoiceRange.BubbleRangeHint", "两个手柄分别控制最近与最远距离。最近距离为 0 时不隐藏近处气泡。")
                : I18n.Text("VoiceRange.BubbleNearHint", "远端跟随动态听力。近端为 0 时不限制；当听力上限低于近端时不显示气泡。");
            CreateRow(parent, label, hint, 30f, setHint, out var area, indent);

            var control = UiWidgets.CreateRect(area, "BubbleRangeSlider", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var layout = control.gameObject.AddComponent<LayoutElement>();
            layout.minWidth = 68f;
            layout.flexibleWidth = 1f;
            layout.preferredHeight = 24f;
            control.gameObject.AddComponent<Image>().color = new Color(1f, 1f, 1f, .01f);

            var track = UiWidgets.CreateRect(control, "Track", Vector2.zero, Vector2.one,
                new Vector2(7f, 0f), new Vector2(-7f, 0f));
            var background = UiWidgets.CreateRect(track, "Background", new Vector2(0f, .5f), new Vector2(1f, .5f),
                new Vector2(0f, -3f), new Vector2(0f, 3f)).gameObject.AddComponent<Image>();
            background.color = SliderBg;
            background.raycastTarget = false;

            var fill = UiWidgets.CreateRect(track, "Range", new Vector2(0f, .5f), new Vector2(1f, .5f),
                new Vector2(0f, -2f), new Vector2(0f, 2f));
            var fillImage = fill.gameObject.AddComponent<Image>();
            fillImage.color = new Color(.31f, .63f, .60f, 1f);
            fillImage.raycastTarget = false;
            fillImage.enabled = fixedMaximum;

            RectTransform CreateThumb(string name, Color color)
            {
                var thumb = UiWidgets.CreateRect(track, name, Vector2.zero, Vector2.zero,
                    new Vector2(-6f, -6f), new Vector2(6f, 6f));
                var image = thumb.gameObject.AddComponent<Image>();
                image.color = color;
                image.raycastTarget = false;
                return thumb;
            }

            var nearThumb = CreateThumb("Near", new Color(.51f, .83f, .79f, 1f));
            var farThumb = fixedMaximum ? CreateThumb("Far", SliderHandle) : null;
            var valueLabel = AddAreaText(area, fixedMaximum ? 99f : 54f);

            void Refresh()
            {
                float near = World3DBubbleRules.ClampNearDistance(minimum.Value, maximum.Value);
                float n = near / rangeEnd;
                float f = maximum.Value / rangeEnd;
                nearThumb.anchorMin = nearThumb.anchorMax = new Vector2(n, fixedMaximum ? .3f : .5f);
                if (farThumb != null) farThumb.anchorMin = farThumb.anchorMax = new Vector2(f, .7f);
                fill.anchorMin = new Vector2(n, .5f);
                fill.anchorMax = new Vector2(f, .5f);
                valueLabel.text = fixedMaximum
                    ? I18n.Format("VoiceRange.BubbleRangeValues", "{0:0.#}–{1:0.#} 米", near, maximum.Value)
                    : I18n.Format("VoiceRange.BubbleNearValue", "{0:0.#} 米", near);
            }

            bool dragFar = false;
            void MoveThumb(BaseEventData data, bool selectThumb)
            {
#if GAME_IL2CPP
                var pointer = data?.TryCast<PointerEventData>();
#else
                var pointer = data as PointerEventData;
#endif
                if (pointer == null || pointer.button != PointerEventData.InputButton.Left ||
                    !RectTransformUtility.ScreenPointToLocalPointInRectangle(track, pointer.position,
                        pointer.pressEventCamera, out var point)) return;

                Rect bounds = track.rect;
                if (bounds.width <= 0f) return;
                float normalized = Mathf.InverseLerp(bounds.xMin, bounds.xMax, point.x);
                float meters = Mathf.Round(normalized * rangeEnd);
                if (selectThumb && fixedMaximum)
                {
                    float pixelNear = Mathf.Abs(normalized - minimum.Value / rangeEnd) * bounds.width;
                    float pixelFar = Mathf.Abs(normalized - maximum.Value / rangeEnd) * bounds.width;
                    dragFar = pixelNear < 8f && pixelFar < 8f ? point.y >= bounds.center.y : pixelFar < pixelNear;
                }

                if (dragFar)
                    maximum.Value = Mathf.Clamp(meters, Mathf.Max(outerRange.MinValue, minimum.Value), rangeEnd);
                else
                    minimum.Value = Mathf.Clamp(meters, 0f, maximum.Value);
                Refresh();
            }

            var trigger = control.gameObject.AddComponent<EventTrigger>();
            var down = new EventTrigger.Entry { eventID = EventTriggerType.PointerDown };
            down.callback.AddManagedListener((BaseEventData data) => MoveThumb(data, true));
            trigger.triggers.Add(down);
            var drag = new EventTrigger.Entry { eventID = EventTriggerType.Drag };
            drag.callback.AddManagedListener((BaseEventData data) => MoveThumb(data, false));
            trigger.triggers.Add(drag);

            var reset = CreateLayoutButton(area, "Reset", I18n.Text("Reset.Option", "重置"), 40f);
            reset.onClick.AddManagedListener(delegate
            {
                Settings.ResetEntryToDefault(minimum);
                if (fixedMaximum) Settings.ResetEntryToDefault(maximum);
                Refresh();
            });
            Refresh();
        }

        // ---------- 特殊行（原 F12 CustomDrawer 功能的 GUI 等价物） ----------

        // 单按钮操作行（台词面板 / 测试按钮）
        private static void BuildActionRow(RectTransform parent, string label, string buttonText, string tooltip,
            Action<string> setHint, Action onClick, SettingTier tier, string icon = null)
        {
            RectTransform area;
            CreateRow(parent, label, tooltip, 30f, setHint, out area, tier: tier);
            var btn = CreateLayoutButton(area, "Action", buttonText, 120f);
            if (icon != null) SettingsWindow.UseButtonIcon(btn, icon, size: 17);
            if (onClick != null) btn.onClick.AddManagedListener(delegate { onClick(); });
        }

        // 语言的本地名称（native name，非翻译文本，故写死在代码里）：已知代码映射，未知目录显示原始目录名
        internal static string LanguageDisplayName(string code)
        {
            switch (code)
            {
                case "ch": return "简体中文";
                case "en": return "English";
                case "ru": return "Русский";
                case "ja": return "日本語";
                case "ko": return "한국어";
                case "de": return "Deutsch";
                case "fr": return "Français";
                case "es": return "Español";
                case "it": return "Italiano";
                default: return code;
            }
        }

        private static void BuildLanguageRow(RectTransform parent, Action<string> setHint)
        {
            var entry = Settings.UiLanguage;
            if (entry == null) return;
            var langs = new List<string>(I18n.ScanLanguages());
            CreateRow(parent, I18n.SettingName(entry.Definition.Key, "语言"),
                I18n.SettingDesc(entry.Definition.Key, entry.Description?.Description), 35f, setHint, out var area);
            var picker = CreatePicker(area);
            var options = picker.options;
            foreach (string code in langs) options.Add(new Dropdown.OptionData(LanguageDisplayName(code)));
            picker.SetValueWithoutNotify(Math.Max(0, langs.FindIndex(code => string.Equals(code, entry.Value, StringComparison.OrdinalIgnoreCase))));
            picker.RefreshShownValue();
            picker.onValueChanged.AddManagedListener<int>(i => { if (i >= 0 && i < langs.Count) entry.Value = langs[i]; });
        }

        private static void BuildPresetPickerRow(RectTransform parent, Action<string> setHint, Action requestRebuild)
        {
            RectTransform area;
            CreateRow(parent, I18n.Text("PresetPicker.Label", "文本样式预设"),
                I18n.Text("PresetPicker.Tooltip", "从 presets 文件夹读取所有 .jsonc 预设文件。点击“应用”后，会将预设中所有包含选项一次性导入本配置。"),
                30f, setHint, out area);

            Settings.SyncPresetSelectionToCurrent();

            var picker = CreatePicker(area);
            var refresh = CreateLayoutButton(area, "Refresh", I18n.Text("BtnRefresh", "刷新"), 62f);
            var apply = CreateLayoutButton(area, "Apply", I18n.Text("BtnApply", "应用"), 68f);
            UiWidgets.SetDialogueRowColor(apply, BtnOn);
            void Reload()
            {
                picker.ClearOptions();
                var options = picker.options;
                foreach (var name in Settings.GetPresetNames())
                    options.Add(new Dropdown.OptionData(Settings.FormatPresetLabel(name)));
                apply.interactable = picker.interactable = options.Count > 0;
                if (options.Count == 0) options.Add(new Dropdown.OptionData(I18n.Text("PresetPicker.Empty", "(无预设)")));
                picker.SetValueWithoutNotify(Math.Max(0, Settings.GetSelectedPresetIndex()));
                picker.RefreshShownValue();
            }
            Reload();
            picker.onValueChanged.AddManagedListener<int>(Settings.SetSelectedPresetIndex);
            refresh.onClick.AddManagedListener(delegate { Settings.RefreshPresetList(); Reload(); });
            apply.onClick.AddManagedListener(delegate
            {
                var pick = Settings.ApplySelectedPreset();
                SettingsWindow.ShowApplyResult(pick != null);
                if (pick == null) { setHint?.Invoke(I18n.Text("PresetShare.Error", "预设操作失败，请查看日志。")); return; }
                // 预设批量改写了大量 entry：重建当前分类，让中栏已建控件重新读取最新值
                if (requestRebuild != null) requestRebuild();
            });
        }

        // 保存预设行：预设名输入框 + “保存为预设”按钮（旧抽屉 保存预设/确定 流程的 GUI 等价物）
        private static void BuildSavePresetRow(RectTransform parent, Action<string> setHint, Action requestRebuild)
        {
            RectTransform area;
            CreateRow(parent, I18n.Text("SavePreset.Label", "保存当前为预设"),
                I18n.Text("SavePreset.Tooltip", "把当前所有设置保存为 presets 文件夹下的 .jsonc 预设文件（同名覆盖）。保存成功后上面的预设选择器即可选到新预设。"),
                30f, setHint, out area);

            // 输入框（样式与 BuildStringInput 一致）
            var go = new GameObject("Input");
            go.transform.SetParent(area, false);
            var rt = go.AddComponent<RectTransform>();
            var le = go.AddComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.preferredHeight = 32f;
            var img = go.AddComponent<Image>();
            img.color = InputBg;

            var input = go.AddComponent<InputField>();
            var text = CreateFullChildText(rt, "Text", 16, Color.white);
            text.supportRichText = false;
            var ph = CreateFullChildText(rt, "Placeholder", 13, HintGray);
            ph.text = I18n.Text("SavePreset.Placeholder", "新预设名…");
            input.textComponent = text;
            input.placeholder = ph;

            string pendingName = null;
            var save = CreateLayoutButton(area, "Save", I18n.Text("SavePreset.Button", "保存为预设"), 84f);
            var folder = CreateLayoutButton(area, "Folder", I18n.Text("PresetShare.CopyFolder", "复制目录"), 86f);
            folder.onClick.AddManagedListener(() =>
            {
                try
                {
                    System.IO.Directory.CreateDirectory(PresetFiles.Styles);
                    GUIUtility.systemCopyBuffer = PresetFiles.Styles;
                    setHint?.Invoke(I18n.Format("PresetShare.Drop", "将 JSON 或 JSONC 放到该目录，再刷新列表：{0}", PresetFiles.Styles));
                }
                catch (Exception error)
                {
                    Plugin.Log?.LogWarning("[Presets] " + error);
                    setHint?.Invoke(I18n.Text("PresetShare.Error", "预设操作失败，请查看日志。"));
                }
            });
            input.onValueChanged.AddManagedListener(delegate
            {
                pendingName = null;
                save.GetComponentInChildren<Text>(true).text = I18n.Text("SavePreset.Button", "保存为预设");
            });
            save.onClick.AddManagedListener(delegate
            {
                var name = input.text != null ? input.text.Trim() : "";
                if (string.IsNullOrEmpty(name))
                {
                    if (setHint != null) setHint(I18n.Text("SavePreset.HintEmpty", "请输入预设名。"));
                    return;
                }
                if (pendingName != name && Settings.StylePresetExists(name))
                {
                    pendingName = name;
                    save.GetComponentInChildren<Text>(true).text = I18n.Text("Player.Overwrite", "确认覆盖？");
                    return;
                }
                var saved = Settings.SavePresetAs(name);
                if (saved == null)
                {
                    if (setHint != null) setHint(I18n.Text("SavePreset.HintFail", "保存失败，请查看日志。"));
                    return;
                }
                // 成功后列表已重扫：重建中栏，预设选择行立即包含新预设
                // （选择回同步到当前 cfg 值，不自动选中新预设 —— 与旧抽屉行为一致）
                if (requestRebuild != null) requestRebuild();
            });
        }

        private static void BuildShareRows(RectTransform parent, Action<string> hint, bool dialogue)
        {
            string folder = dialogue ? PresetFiles.Dialogue : PresetFiles.Filters;
            string title = dialogue ? I18n.Text("PresetShare.Dialogue", "台词与特效包") : I18n.Text("PresetShare.Filters", "显示规则预设");
            string description = I18n.Format("PresetShare.Drop", "将 JSON 或 JSONC 放到该目录，再刷新列表：{0}", folder);

            CreateRow(parent, title, description, 47f, hint, out var pickArea);
            var picker = CreatePicker(pickArea);
            var refresh = CreateLayoutButton(pickArea, "Refresh", I18n.Text("BtnRefresh", "刷新"), 62);
            var load = CreateLayoutButton(pickArea, "Load", I18n.Text("PresetShare.Load", "载入"), 82);
            UiWidgets.SetDialogueRowColor(load, BtnOn);

            CreateRow(parent, I18n.Text("PresetShare.Create", "创建分享文件"), description, 47f, hint, out var saveArea);
            var name = CreateSettingInput(saveArea, "Name", 0);
            name.characterLimit = 80;
            var placeholder = CreateFullChildText((RectTransform)name.transform, "Placeholder", 15, HintGray);
            placeholder.text = I18n.Text("SavePreset.Placeholder", "新预设名…");
            placeholder.raycastTarget = false;
            name.placeholder = placeholder;
            var save = CreateLayoutButton(saveArea, "Save", I18n.Text("PhraseFilter.Save", "保存"), 72);
            var copy = CreateLayoutButton(saveArea, "Folder", I18n.Text("PresetShare.CopyFolder", "复制目录"), 86);
            string[] paths = Array.Empty<string>();
            string waiting = null;
            var loadLabel = load.GetComponentInChildren<Text>(true);

            void ClearConfirmation()
            {
                waiting = null;
                loadLabel.text = I18n.Text("PresetShare.Load", "载入");
            }

            void Reload(string selected = null)
            {
                paths = PresetFiles.List(folder);
                picker.ClearOptions();
                foreach (string path in paths)
                {
                    string fallback = System.IO.Path.GetFileNameWithoutExtension(path);
                    string label = fallback;
                    try { label = PresetFiles.Title(PresetFiles.Read(path) as JObject, I18n.CurrentLanguage, fallback); }
                    catch (Exception error) { Plugin.Log?.LogWarning("[Presets] " + error.Message); }
                    picker.options.Add(new Dropdown.OptionData(label));
                }
                if (paths.Length == 0) picker.options.Add(new Dropdown.OptionData(I18n.Text("PresetPicker.Empty", "(无预设)")));
                picker.SetValueWithoutNotify(Math.Max(0, Array.IndexOf(paths, selected)));
                picker.RefreshShownValue();
                load.interactable = picker.interactable = paths.Length > 0;
                ClearConfirmation();
            }

            void Run(Action action)
            {
                try { action(); }
                catch (Exception error)
                {
                    Plugin.Log?.LogWarning("[Presets] " + error);
                    hint?.Invoke(I18n.Text("PresetShare.Error", "预设操作失败，请查看日志。"));
                }
            }

            picker.onValueChanged.AddManagedListener<int>(_ => ClearConfirmation());
            refresh.onClick.AddManagedListener(() => Run(() => Reload()));
            copy.onClick.AddManagedListener(() => Run(() =>
            {
                System.IO.Directory.CreateDirectory(folder);
                GUIUtility.systemCopyBuffer = folder;
                hint?.Invoke(description);
            }));
            save.onClick.AddManagedListener(() => Run(() =>
            {
                string text = name.text.Trim();
                if (text.Length == 0) { hint?.Invoke(I18n.Text("SavePreset.HintEmpty", "请输入预设名。")); return; }
                string path = dialogue ? SubtitleEffectRules.Export(text, SubtitleSystem.PhraseSubtitle.ExportEditedLines())
                    : PhraseFilterManager.ExportShare(text);
                if (path == null) { hint?.Invoke(I18n.Text("PresetShare.Empty", "没有已保存的台词或特效可分享。")); return; }
                Reload(path);
                hint?.Invoke(I18n.Format("Toast.PresetSaved", "已保存预设：{0}", path));
            }));
            load.onClick.AddManagedListener(() => Run(() =>
            {
                int index = picker.value;
                if (index < 0 || index >= paths.Length) return;
                string path = paths[index];
                if (dialogue)
                {
                    var (added, skipped) = SubtitleEffectRules.Import(path, SubtitleSystem.PhraseSubtitle.ExportEditedLines());
                    hint?.Invoke(I18n.Format("PresetShare.Merged", "新增 {0} 条，保留本地或已载入的 {1} 条。", added, skipped));
                }
                else
                {
                    if (waiting != path)
                    {
                        waiting = path;
                        loadLabel.text = I18n.Text("Player.Confirm", "确认？");
                        hint?.Invoke(I18n.Text("PresetShare.FilterConfirm", "再点一次以替换预设包含的频道，原规则会自动备份。"));
                        return;
                    }
                    ClearConfirmation();
                    PhraseFilterManager.ImportShare(path);
                    hint?.Invoke(I18n.Text("PhraseFilter.Saved", "修改已保存。"));
                }
            }));
            Run(() => Reload());
        }

        private static void BuildFontBundleRow(RectTransform parent, ConfigEntry<string> entry, string label,
            Action<string> setHint, Action requestRebuild)
        {
            if (entry == null) return;
            RectTransform area;
            // 行标题即该隐藏条目的配置键显示名（走 I18n.SettingName，与 GUI 普通行一致）
            string tooltip = I18n.Text("FontBundle.RawTooltip",
                "字幕本地：BepInEx\\plugins\\subtitle\\Fonts\nVolcano Font Replacer：BepInEx\\plugins\\FontReplace\\Font\nCustom UI Fonts：其 DLL 同级的 Fonts（通常为 BepInEx\\plugins\\CustomUIFonts\\Fonts），读取 .bundle。\n前两个目录也支持 TTF、OTF。留空使用默认字体。");
            CreateRow(parent, I18n.SettingName(entry.Definition.Key, label), tooltip,
                30f, setHint, out area, tier: GetSettingTier(entry));
            var dropdown = CreatePicker(area);
            var refresh = CreateLayoutButton(area, "Refresh", I18n.Text("BtnRefresh", "刷新"), 56f);
            var apply = CreateLayoutButton(area, "Apply", I18n.Text("BtnApply", "应用"), 56f);

            void ReloadOptions()
            {
                dropdown.ClearOptions();
                var options = dropdown.options;
                foreach (string name in Settings.GetFontBundleNames(entry))
                    options.Add(new Dropdown.OptionData(Settings.FormatFontBundleLabel(name)));
                dropdown.SetValueWithoutNotify(Settings.GetFontBundleSelection(entry, entry.Value));
                dropdown.RefreshShownValue();
            }
            ReloadOptions();
            dropdown.onValueChanged.AddManagedListener<int>(index => Settings.SetFontBundleSelection(entry, index, entry.Value));

            refresh.onClick.AddManagedListener(delegate
            {
                Settings.RefreshFontBundles(entry);
                // All visible font pickers share the same scan, so rebuild them together.
                if (requestRebuild != null) requestRebuild();
                else ReloadOptions();
            });
            apply.onClick.AddManagedListener(delegate
            {
                try
                {
                    string applied = Settings.ApplyFontBundleSelection(entry);
                    SettingsWindow.ShowApplyResult(applied != null);
                }
                catch (Exception ex)
                {
                    Plugin.Log?.LogError(ex);
                    setHint?.Invoke(I18n.Text("Apply.FontError", "字体应用失败，请查看日志。"));
                    SettingsWindow.ShowApplyResult(false);
                }
            });
        }

        internal static Dropdown CreatePicker(RectTransform parent)
        {
            const float itemHeight = 32f;
            const int visibleItems = 8;
            var root = UiWidgets.CreateRect(parent, "OptionPicker", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var layout = root.gameObject.AddComponent<LayoutElement>();
            layout.flexibleWidth = 1f;
            layout.preferredHeight = itemHeight;
            var face = root.gameObject.AddComponent<Image>();
            var dropdown = root.gameObject.AddComponent<Dropdown>();
            dropdown.targetGraphic = face;
            var colors = dropdown.colors;
            face.color = BtnNormal;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.3f, 1.27f, 1.2f, 1f);
            colors.selectedColor = colors.highlightedColor;
            colors.pressedColor = InputBg;
            dropdown.colors = colors;
            var caption = UiWidgets.CreateText(root, "Caption", "", 16, TextAnchor.MiddleLeft,
                new Vector2(8f, 0f), new Vector2(-24f, 0f));
            caption.resizeTextForBestFit = true;
            caption.resizeTextMinSize = 11;
            caption.resizeTextMaxSize = 16;
            caption.raycastTarget = false;
            caption.supportRichText = false;
            dropdown.captionText = caption;
            var arrowSlot = UiWidgets.CreateRect(root, "Arrow", Vector2.right, Vector2.one, new Vector2(-22, 0), Vector2.zero);
            SettingsWindow.DrawCenteredIcon(arrowSlot, "chevron-right", 16, Color.white, -90);

            var template = UiWidgets.CreateRect(root, "Template", Vector2.zero, Vector2.right,
                Vector2.zero, Vector2.zero);
            // Anchor the top edge to the picker before Dropdown resizes the list.
            template.pivot = new Vector2(.5f, 1f);
            template.sizeDelta = new Vector2(0f, itemHeight * visibleItems);
            template.anchoredPosition = Vector2.zero;
            template.gameObject.AddComponent<Image>().color = InputBg;
            var scroll = template.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            var viewport = UiWidgets.CreateRect(template, "Viewport", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = UiWidgets.CreateRect(viewport, "Content", Vector2.up, Vector2.one,
                Vector2.zero, Vector2.zero);
            content.pivot = new Vector2(.5f, 1f);
            content.sizeDelta = new Vector2(0f, itemHeight);
            content.anchoredPosition = Vector2.zero;
            scroll.viewport = viewport;
            scroll.content = content;

            var item = UiWidgets.CreateRect(content, "Item", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var itemBackground = item.gameObject.AddComponent<Image>();
            itemBackground.color = BtnNormal;
            var toggle = item.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = itemBackground;
            toggle.colors = colors;
            var selected = UiWidgets.CreateRect(item, "Selected", Vector2.zero, Vector2.up,
                new Vector2(0f, 3f), new Vector2(3f, -3f)).gameObject.AddComponent<Image>();
            selected.color = new Color(0.46f, 0.72f, 0.48f, 1f);
            selected.raycastTarget = false;
            toggle.graphic = selected;
            var itemLabel = UiWidgets.CreateText(item, "ItemLabel", "", 15, TextAnchor.MiddleLeft,
                new Vector2(8f, 0f), new Vector2(-4f, 0f));
            itemLabel.supportRichText = false;
            itemLabel.raycastTarget = false;
            dropdown.template = template;
            dropdown.itemText = itemLabel;
            template.gameObject.SetActive(false);
            return dropdown;
        }

        // ---------- 各类型控件 ----------

        // Reusable switch for configuration rows and the dialogue effects editor.
        internal static Action<bool, bool> BuildSwitchVisual(Button button, bool on)
        {
            var text = button.GetComponentInChildren<Text>(true);
            var background = button.GetComponent<Image>();
            var thumb = UiWidgets.CreateRect(button.transform, "Thumb", Vector2.one * .5f, Vector2.one * .5f,
                Vector2.zero, Vector2.zero).gameObject.AddComponent<Image>();
            thumb.raycastTarget = false;
            thumb.rectTransform.sizeDelta = new Vector2(18f, 18f);
            float position = on ? 1f : 0f;
            bool current = on;

            void Paint(float progress)
            {
                position = progress;
                background.color = Color.Lerp(BtnNormal, BtnOn, progress);
                thumb.color = Color.Lerp(HintGray, new Color(.83f, .91f, .71f, 1f), progress);
                thumb.rectTransform.anchorMin = thumb.rectTransform.anchorMax = new Vector2(progress, .5f);
                thumb.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(14f, -14f, progress), 0f);
                text.rectTransform.offsetMin = new Vector2(Mathf.Lerp(23f, 0f, progress), 0f);
                text.rectTransform.offsetMax = new Vector2(Mathf.Lerp(0f, -23f, progress), 0f);
            }

            void Label(bool enabled) => text.text = enabled ? I18n.Text("ToggleOn", "开") : I18n.Text("ToggleOff", "关");
            Label(on);
            Paint(position);
            return (enabled, animate) =>
            {
                if (current == enabled) return;
                current = enabled;
                Label(enabled);
                float start = position;
                float end = enabled ? 1f : 0f;
                SettingsWindow.Animate(thumb, animate ? SettingsWindow.SwitchDuration : 0f,
                    progress => Paint(Mathf.Lerp(start, end, progress)));
            };
        }

        private static void BuildBool(ConfigEntryBase entry, RectTransform parent, string label, string tooltip,
            Action<string> setHint, Action requestRebuild = null)
        {
            CreateSettingRow(entry, parent, label, tooltip, setHint, out var area);
            var button = CreateLayoutButton(area, "Toggle", "", 92f);
            var setVisual = BuildSwitchVisual(button, entry.BoxedValue is bool initial && initial);

            void Refresh()
            {
                setVisual(entry.BoxedValue is bool value && value, true);
                if (entry == Settings.ShowAdvancedOptions || entry == Settings.ShowDeveloperOptions)
                    SettingsWindow.DeferCategoryRebuild();

                if (requestRebuild == null) return;
                if (entry == Settings.DynamicHearingRangeEnabled || IsVoiceRangeEntry(entry))
                    SettingsWindow.Animate(button, SettingsWindow.SwitchDuration, _ => { }, requestRebuild);
                else
                    requestRebuild();
            }

            button.onClick.AddManagedListener(() =>
            {
                entry.BoxedValue = !(entry.BoxedValue is bool value && value);
                Refresh();
            });
            AddResetButton(area, entry, Refresh);
        }

        private static void BuildNumber(ConfigEntryBase entry, RectTransform parent, string label, string tooltip,
            Action<string> setHint, int? indentLevel = null)
        {
            bool isInt = entry.SettingType == typeof(int);
            bool hasRange = TryGetRange(entry, isInt, out float min, out float max);
            bool percent = hasRange && IsShowAsPercent(entry);
            CreateRow(parent, label, tooltip, 30f, setHint, out var area,
                indentLevel ?? GetIndentLevel(entry), GetSettingTier(entry));

            var slider = hasRange ? CreateSlider(area, min, max, isInt) : null;
            var minus = hasRange ? null : CreateLayoutButton(area, "Minus", "-", 30f);
            var input = CreateSettingInput(area, "NumberInput", hasRange ? 64f : 80f);
            var plus = hasRange ? null : CreateLayoutButton(area, "Plus", "+", 30f);
            input.textComponent.alignment = TextAnchor.MiddleCenter;

            string FormatValue()
            {
                if (percent)
                    return ((GetNumber(entry, isInt) - min) / (max - min)).ToString("P0");
                if (isInt) return ((int)entry.BoxedValue).ToString();
                return NumericSettingValue.Format((float)entry.BoxedValue);
            }

            void WriteValue(string text)
            {
                if (isInt && !percent)
                {
                    if (NumericSettingValue.TryParseInteger(text, out int integer)) entry.BoxedValue = integer;
                    return;
                }

                if (percent) text = text.Trim().TrimEnd('%');
                if (!NumericSettingValue.TryParseFloat(text, out float value)) return;
                if (percent) value = Mathf.Lerp(min, max, value / 100f);
                if (isInt) entry.BoxedValue = Mathf.RoundToInt(value);
                else entry.BoxedValue = value;
            }

            var refresh = BindNumericInput(input, FormatValue, WriteValue, delegate
            {
                if (slider != null) slider.SetValueWithoutNotify(GetNumber(entry, isInt));
            });
            if (hasRange)
            {
                slider.onValueChanged.AddManagedListener(delegate (float value)
                {
                    if (isInt) entry.BoxedValue = (int)value;
                    else entry.BoxedValue = value;
                    refresh();
                });
            }
            else
            {
                float step = isInt ? 1f : 0.1f;
                minus.onClick.AddManagedListener(delegate { StepNumber(entry, isInt, -step); refresh(); });
                plus.onClick.AddManagedListener(delegate { StepNumber(entry, isInt, step); refresh(); });
            }
            AddResetButton(area, entry, refresh);
        }

        private static void BuildEnumPicker(ConfigEntryBase entry, RectTransform parent, string label, string tooltip, Action<string> setHint)
        {
            RectTransform area;
            CreateSettingRow(entry, parent, label, tooltip, setHint, out area);

            bool bilingual = entry.SettingType == typeof(BilingualMode);
            Array values = bilingual ? BilingualSubtitles.Options(BilingualSubtitles.PrimaryLanguage) : Enum.GetValues(entry.SettingType);
            if (entry.SettingType == typeof(Settings.TextAnchorOption) && entry != Settings.SubtitleLayoutAnchor)
                values = Array.FindAll((Settings.TextAnchorOption[])values, option => option != Settings.TextAnchorOption.Custom);
            BindChoices(entry, area, values, bilingual);
        }

        private static void BuildListPicker(ConfigEntryBase entry, RectTransform parent, string label, string tooltip,
            Action<string> setHint, object[] values)
        {
            CreateSettingRow(entry, parent, label, tooltip, setHint, out var area);
            BindChoices(entry, area, values, false);
        }

        private static void BindChoices(ConfigEntryBase entry, RectTransform area, Array values, bool bilingual)
        {
            var picker = CreatePicker(area);
            var options = picker.options;
            foreach (object choice in values)
            {
                string name = choice?.ToString() ?? "—";
                if (entry.SettingType.IsEnum) name = I18n.Text("Enum." + entry.SettingType.Name + "." + name, name);
                options.Add(new Dropdown.OptionData(name));
            }
            void Refresh()
            {
                int index = Array.IndexOf(values, entry.BoxedValue);
                if (index < 0 && bilingual && (BilingualMode)entry.BoxedValue == BilingualMode.EnglishAndRussian) index = 1;
                picker.SetValueWithoutNotify(Math.Max(0, index));
                picker.RefreshShownValue();
            }
            Refresh();
            picker.onValueChanged.AddManagedListener<int>(i =>
            {
                if (i >= 0 && i < values.Length) entry.BoxedValue = values.GetValue(i);
            });
            AddResetButton(area, entry, Refresh);
        }

        private static void BuildStringInput(ConfigEntryBase entry, RectTransform parent, string label, string tooltip, Action<string> setHint)
        {
            RectTransform area;
            CreateSettingRow(entry, parent, label, tooltip, setHint, out area);

            var input = CreateSettingInput(area, "Input", 0f);
            var rt = (RectTransform)input.transform;
            var ph = CreateFullChildText(rt, "Placeholder", 13, HintGray);
            ph.text = I18n.Text("InputPlaceholder", "输入文本…");
            input.placeholder = ph;
            input.SetTextWithoutNotify(entry.BoxedValue as string ?? string.Empty);
            input.onEndEdit.AddManagedListener(delegate (string v) { entry.BoxedValue = v; });

            AddResetButton(area, entry, delegate
            {
                input.SetTextWithoutNotify(entry.BoxedValue as string ?? string.Empty);
            });
        }

        private static InputField CreateSettingInput(RectTransform parent, string name, float width)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            var le = go.AddComponent<LayoutElement>();
            if (width > 0f) le.minWidth = le.preferredWidth = width;
            else le.flexibleWidth = 1f;
            le.preferredHeight = 32f;
            var img = go.AddComponent<Image>();
            img.color = InputBg;

            var input = go.AddComponent<InputField>();
            input.targetGraphic = img;
            var text = CreateFullChildText(rt, "Text", 16, Color.white);
            text.supportRichText = false;
            input.textComponent = text;
            return input;
        }

        private static Action BindNumericInput(InputField input, Func<string> read, Action<string> write, Action sync)
        {
            string displayed = null;
            void Refresh()
            {
                displayed = read();
                input.SetTextWithoutNotify(displayed);
                sync();
            }

            Refresh();
            input.onEndEdit.AddManagedListener(delegate (string value)
            {
                if (!input.wasCanceled && !string.Equals(value, displayed, StringComparison.Ordinal)) write(value);
                Refresh();
            });
            return Refresh;
        }

        private static void BuildColor(ConfigEntryBase entry, RectTransform parent, string label, string tooltip, Action<string> setHint)
        {
            // 颜色块：标题行（名称 + 色板）+ 4 行 RGBA 滑条
            var blockGo = new GameObject("ColorBlock");
            blockGo.transform.SetParent(parent, false);
            var blockRt = blockGo.AddComponent<RectTransform>();
            var bg = blockGo.AddComponent<Image>();
            bg.color = RowBg;

            var v = blockGo.AddComponent<VerticalLayoutGroup>();
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
            v.spacing = 2f;
            v.padding = new RectOffset(8 + GetIndentLevel(entry) * IndentPxPerLevel, 8, 2, 2);

            // 标题行
            var head = CreateInnerRow(blockRt, 39f);
            AddSettingTag(head, GetSettingTier(entry));
            CreateLayoutLabel(head, label, 0f, 17, TextAnchor.MiddleLeft, Color.white);

            var swGo = new GameObject("Swatch");
            swGo.transform.SetParent(head, false);
            swGo.AddComponent<RectTransform>();
            var swLe = swGo.AddComponent<LayoutElement>();
            swLe.preferredWidth = 48f;
            swLe.minWidth = 48f;
            swLe.preferredHeight = 18f;
            var swatch = swGo.AddComponent<Image>();
            swatch.color = GetColor(entry);

            AttachHint(blockGo, tooltip, setHint);

            string[] names = { "R", "G", "B", "A" };
            var refreshChannels = new List<Action>(4);
            var channelRows = UiWidgets.CreateNestedRows(blockRt, "Channels", 0);
            for (int ch = 0; ch < 4; ch++)
            {
                var row = CreateInnerRow(channelRows, 24f);
                CreateLayoutLabel(row, names[ch], 20f, 12, TextAnchor.MiddleCenter, HintGray);

                int captured = ch;
                var slider = CreateSlider(row, 0f, 1f, false);
                var input = CreateSettingInput(row, "ChannelInput", 64f);
                input.textComponent.alignment = TextAnchor.MiddleCenter;

                void WriteChannel(float value)
                {
                    entry.BoxedValue = SetChannel(GetColor(entry), captured, Mathf.Clamp01(value));
                }

                var refresh = BindNumericInput(input,
                    () => NumericSettingValue.Format(GetChannel(GetColor(entry), captured)),
                    text =>
                    {
                        if (NumericSettingValue.TryParseFloat(text, out float value)) WriteChannel(value);
                    },
                    delegate
                    {
                        var color = GetColor(entry);
                        slider.SetValueWithoutNotify(GetChannel(color, captured));
                        swatch.color = color;
                    });
                refreshChannels.Add(refresh);
                slider.onValueChanged.AddManagedListener(delegate (float value)
                {
                    WriteChannel(value);
                    refresh();
                });
            }

            AddGroupCollapseButton(head, GetCollapseKey(entry), channelRows);

            // 整块重置（标题行右端）：色板 + 4 条 RGBA 滑条一并回同步到默认值
            AddResetButton(head, entry, delegate
            {
                foreach (var refresh in refreshChannels) refresh();
            });
        }

        private static void BuildShortcut(ConfigEntryBase entry, RectTransform parent, string label, string tooltip, Action<string> setHint)
        {
            RectTransform area;
            CreateSettingRow(entry, parent, label, tooltip, setHint, out area);

            // 第一阶段不在界面内捕获按键改绑，只显示当前绑定；改键仍走 F12
            var txt = AddAreaText(area, 160f);
            txt.color = HintGray;
            Action refresh = delegate
            {
                var v = entry.BoxedValue;
                txt.text = v != null ? v.ToString() : "?";
            };
            refresh();
            AddResetButton(area, entry, refresh);
        }

        private static void BuildUnsupported(ConfigEntryBase entry, RectTransform parent, string label, string tooltip, Action<string> setHint)
        {
            RectTransform area;
            CreateSettingRow(entry, parent, label, tooltip, setHint, out area);
            var txt = AddAreaText(area, 160f);
            txt.text = I18n.Text("Unsupported", "暂不支持在GUI编辑");
            txt.color = HintGray;
        }

        // ---------- 单项重置 ----------

        // 行最右端 小按钮：把该 entry 恢复默认值（BoxedValue=DefaultValue 触发 SettingChanged → 既有刷新链路），
        // 再调用 refresh 让本行控件立即显示默认值。单项重置无需确认。
        private static void AddResetButton(RectTransform area, ConfigEntryBase entry, Action refresh)
        {
            if (!Settings.IsResettable(entry)) return;

            var btn = CreateLayoutButton(area, "Reset", I18n.Text("Reset.Option", "重置"), 52f);
            UiWidgets.SetDialogueRowColor(btn, RowBg);
            btn.GetComponentInChildren<Text>(true).color = new Color(.67f,.72f,.71f,1);
            btn.onClick.AddManagedListener(delegate
            {
                Settings.ResetEntryToDefault(entry);
                if (refresh != null) refresh();
            });
        }

        // ---------- 数值辅助 ----------

        private static float GetNumber(ConfigEntryBase entry, bool isInt)
        {
            var v = entry.BoxedValue;
            if (v == null) return 0f;
            return isInt ? (int)v : (float)v;
        }

        private static void StepNumber(ConfigEntryBase entry, bool isInt, float delta)
        {
            if (isInt)
            {
                long stepped = (long)(int)entry.BoxedValue + (int)delta;
                entry.BoxedValue = (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, stepped));
            }
            else entry.BoxedValue = (float)entry.BoxedValue + delta;
        }

        private static bool TryGetRange(ConfigEntryBase entry, bool isInt, out float min, out float max)
        {
            min = 0f;
            max = 0f;
            var av = entry.Description != null ? entry.Description.AcceptableValues : null;
            if (av == null) return false;

            if (isInt)
            {
                var r = av as AcceptableValueRange<int>;
                if (r == null) return false;
                min = r.MinValue;
                max = r.MaxValue;
            }
            else
            {
                var r = av as AcceptableValueRange<float>;
                if (r == null) return false;
                min = r.MinValue;
                max = r.MaxValue;
            }
            return max > min;
        }

        private static bool IsShowAsPercent(ConfigEntryBase entry)
        {
            var attrs = GetCmAttributes(entry);
            return attrs != null && attrs.ShowRangeAsPercent == true;
        }

        // AcceptableValueList<T> 只在泛型子类上暴露 GetAcceptableValues()，反射取一次
        private static object[] GetAcceptableList(ConfigEntryBase entry)
        {
            var av = entry.Description != null ? entry.Description.AcceptableValues : null;
            if (av == null) return null;
            var t = av.GetType();
            if (!t.IsGenericType || t.GetGenericTypeDefinition() != typeof(AcceptableValueList<>)) return null;

            var m = t.GetMethod("GetAcceptableValues");
            var arr = m != null ? m.Invoke(av, null) as Array : null;
            if (arr == null || arr.Length == 0) return null;

            var result = new object[arr.Length];
            for (int i = 0; i < arr.Length; i++) result[i] = arr.GetValue(i);
            return result;
        }

        // ---------- 颜色辅助 ----------

        private static Color GetColor(ConfigEntryBase entry)
        {
            var v = entry.BoxedValue;
            return v is Color ? (Color)v : Color.white;
        }

        private static float GetChannel(Color c, int ch)
        {
            switch (ch)
            {
                case 0: return c.r;
                case 1: return c.g;
                case 2: return c.b;
                default: return c.a;
            }
        }

        private static Color SetChannel(Color c, int ch, float v)
        {
            switch (ch)
            {
                case 0: c.r = v; break;
                case 1: c.g = v; break;
                case 2: c.b = v; break;
                default: c.a = v; break;
            }
            return c;
        }

        // ---------- 布局小件 ----------

        private static RectTransform CreateSettingRow(ConfigEntryBase entry, RectTransform parent, string label,
            string tooltip, Action<string> setHint, out RectTransform area)
        {
            return CreateRow(parent, label, tooltip, 30f, setHint, out area, GetIndentLevel(entry), GetSettingTier(entry));
        }

        private static void AddSettingTag(RectTransform parent, SettingTier tier)
        {
            if (tier == SettingTier.Basic) return;

            bool developer = tier == SettingTier.Developer;
            var badge = new GameObject(developer ? "DeveloperTag" : "AdvancedTag");
            badge.transform.SetParent(parent, false);
            var rect = badge.AddComponent<RectTransform>();
            var layout = badge.AddComponent<LayoutElement>();
            layout.minWidth = layout.preferredWidth = developer ? 38f : 24f;
            layout.minHeight = layout.preferredHeight = 24f;
            var background = badge.AddComponent<Image>();
            background.color = developer
                ? new Color(0.36f, 0.25f, 0.47f, 1f)
                : new Color(0.24f, 0.34f, 0.50f, 1f);
            background.raycastTarget = false;

            var text = CreateFullChildText(rect, "Label", 10, Color.white);
            text.rectTransform.offsetMin = Vector2.zero;
            text.rectTransform.offsetMax = Vector2.zero;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.text = developer
                ? I18n.Text("Settings.DeveloperTag", "开发者")
                : I18n.Text("Settings.AdvancedTag", "进阶");
            text.alignment = TextAnchor.MiddleCenter;
            text.fontStyle = FontStyle.Bold;
            text.raycastTarget = false;
        }

        // 一行：左侧名称 + 右侧控件区；整行挂悬停提示。indentLevel>0 时左侧按级别留白（子选项缩进）
        private static RectTransform CreateRow(RectTransform parent, string label, string tooltip, float height,
            Action<string> setHint, out RectTransform controlArea, int indentLevel = 0, SettingTier tier = SettingTier.Basic)
        {
            var appearance = s_LayoutAppearance;
            if (appearance != null && !appearance.RowCreated && UnityCompat.SameObject(appearance.Parent, parent))
            {
                appearance.RowCreated = true;
                label = appearance.Name ?? label;
                tier = (SettingTier)appearance.Tier;
            }
            var entry = appearance?.Option.Entry;
            string note = entry != null && entry == Settings.DynamicHearingRangeEnabled
                ? Settings.DistanceOrigin.Value == DistanceOriginMode.Camera
                    ? I18n.Text("Player.HearingCamera", "摄像机模式使用固定距离，暂不应用动态听力。")
                    : I18n.Text("Player.HearingInline", "") : entry != null && entry == Settings.StreamerModeEnabled
                ? I18n.Text("Player.StreamerInline", "") : "";
            height = Mathf.Max(height, note.Length > 0 ? 64f : 47f);
            var rowGo = new GameObject("Row");
            rowGo.transform.SetParent(parent, false);
            var rowRt = rowGo.AddComponent<RectTransform>();
            var le = rowGo.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
            // 整行接收悬停事件。
            var bg = rowGo.AddComponent<Image>();
            bg.color = RowBg;

            var h = rowGo.AddComponent<HorizontalLayoutGroup>();
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            h.spacing = 6f;
            h.padding = new RectOffset(18 + indentLevel * IndentPxPerLevel, 12, 3, 3);
            h.childAlignment = TextAnchor.MiddleLeft;

            AddSettingTag(rowRt, tier);
            var labelBox = UiWidgets.CreateRect(rowRt, "Description", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var titleLayout = labelBox.gameObject.AddComponent<LayoutElement>();
            titleLayout.flexibleWidth = 1;
            titleLayout.minWidth = 110;
            titleLayout.preferredHeight = height - 6;
            var title = UiWidgets.CreateText(labelBox, "Label", label, 18, TextAnchor.MiddleLeft,
                new Vector2(0,note.Length > 0 ? 25 : 0), Vector2.zero);
            title.supportRichText = false;
            title.resizeTextForBestFit = true;
            title.resizeTextMinSize = 12;
            title.resizeTextMaxSize = 18;
            if (note.Length > 0)
            {
                var detail = UiWidgets.CreateText(labelBox, "Summary", note, 14, TextAnchor.MiddleLeft,
                    Vector2.zero, new Vector2(0,-29));
                detail.color = new Color(.73f,.77f,.76f,1);
                detail.resizeTextForBestFit = true;
                detail.resizeTextMinSize = 11;
                detail.resizeTextMaxSize = 14;
                titleLayout.flexibleWidth = 2.6f;
            }

            var areaGo = new GameObject("Controls");
            areaGo.transform.SetParent(rowRt, false);
            controlArea = areaGo.AddComponent<RectTransform>();
            var areaLe = areaGo.AddComponent<LayoutElement>();
            areaLe.flexibleWidth = 1.45f;
            areaLe.preferredWidth = 0;
            var areaLayout = areaGo.AddComponent<HorizontalLayoutGroup>();
            areaLayout.childControlWidth = true;
            areaLayout.childControlHeight = true;
            areaLayout.childForceExpandWidth = false;
            areaLayout.childForceExpandHeight = false;
            areaLayout.spacing = 4f;
            areaLayout.childAlignment = TextAnchor.MiddleRight;

            AttachHint(rowGo, tooltip, setHint);
            return rowRt;
        }

        private static RectTransform CreateInnerRow(RectTransform parent, float height)
        {
            var go = new GameObject("Row");
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            var le = go.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
            var h = go.AddComponent<HorizontalLayoutGroup>();
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            h.spacing = 4f;
            h.childAlignment = TextAnchor.MiddleLeft;
            return rt;
        }

        // width > 0 → 固定宽；width <= 0 → 弹性宽
        private static Text CreateLayoutLabel(RectTransform parent, string text, float width, int size,
            TextAnchor align, Color color)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            var le = go.AddComponent<LayoutElement>();
            if (width > 0f)
            {
                le.preferredWidth = width;
                le.minWidth = width;
            }
            else
            {
                le.flexibleWidth = 1f;
            }
            var t = go.AddComponent<Text>();
            t.font = UiWidgets.DefaultFont;
            t.supportRichText = false;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            return t;
        }

        private static Text AddAreaText(RectTransform parent, float width)
        {
            return CreateLayoutLabel(parent, "", width, 13, TextAnchor.MiddleCenter, Color.white);
        }

        private static Button CreateLayoutButton(RectTransform parent, string name, string label, float width)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            var le = go.AddComponent<LayoutElement>();
            if (width > 0f)
            {
                le.preferredWidth = width;
                le.minWidth = width;
            }
            else
            {
                le.flexibleWidth = 1f;
            }
            le.preferredHeight = 32f;

            var img = go.AddComponent<Image>();
            img.color = BtnNormal;

            var btn = go.AddComponent<Button>();
            var colors = btn.colors;
            colors.highlightedColor = new Color(1.3f, 1.27f, 1.2f, 1f);
            colors.pressedColor = new Color(0.20f, 0.20f, 0.20f, 1f);
            btn.colors = colors;

            btn.targetGraphic = img;
            var caption = UiWidgets.CreateText(rt, "Label", label, 15, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero);
            caption.resizeTextForBestFit = true;
            caption.resizeTextMinSize = 10;
            caption.resizeTextMaxSize = 15;
            return btn;
        }

        internal static Slider CreateSlider(RectTransform parent, float min, float max, bool wholeNumbers)
        {
            var go = new GameObject("Slider");
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            var le = go.AddComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.minWidth = 60f;
            le.preferredHeight = 24f;

            // 底条
            var bgGo = new GameObject("Background");
            bgGo.transform.SetParent(rt, false);
            var bgRt = bgGo.AddComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0f, 0.5f);
            bgRt.anchorMax = new Vector2(1f, 0.5f);
            bgRt.sizeDelta = new Vector2(0f, 6f);
            bgRt.anchoredPosition = Vector2.zero;
            var bgImg = bgGo.AddComponent<Image>();
            bgImg.color = SliderBg;

            // 手柄滑动区
            var areaGo = new GameObject("Handle Slide Area");
            areaGo.transform.SetParent(rt, false);
            var areaRt = areaGo.AddComponent<RectTransform>();
            areaRt.anchorMin = Vector2.zero;
            areaRt.anchorMax = Vector2.one;
            areaRt.offsetMin = new Vector2(7f, 0f);
            areaRt.offsetMax = new Vector2(-7f, 0f);

            var handleGo = new GameObject("Handle");
            handleGo.transform.SetParent(areaRt, false);
            var handleRt = handleGo.AddComponent<RectTransform>();
            handleRt.sizeDelta = new Vector2(19f, 0f);
            var handleImg = handleGo.AddComponent<Image>();
            handleImg.color = SliderHandle;

            var fill = UiWidgets.CreateRect(bgRt, "Value", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            fill.gameObject.AddComponent<Image>().color = new Color(.79f,.67f,.45f,1);
            var slider = go.AddComponent<Slider>();
            slider.fillRect = fill;
            slider.handleRect = handleRt;
            slider.targetGraphic = handleImg;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = wholeNumbers;

            return slider;
        }

        private static Text CreateFullChildText(RectTransform parent, string name, int size, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.font = UiWidgets.DefaultFont;
            t.fontSize = size;
            t.color = color;
            t.alignment = TextAnchor.MiddleLeft;
            var rt = t.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(6f, 0f);
            rt.offsetMax = new Vector2(-6f, 0f);
            return t;
        }

        // 悬停时把 Description.Description 显示到中栏底部说明栏，同时弹出跟随鼠标的浮动说明框
        // （浮动框文本为空时 SettingsWindow 内部自动不显示，说明栏默认文本行为不变）
        private static void AttachHint(GameObject go, string tooltip, Action<string> setHint)
        {
            if (go == null || setHint == null) return;
            var trigger = go.AddComponent<EventTrigger>();

            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddManagedListener(delegate (BaseEventData d)
            {
                setHint(tooltip);
                SettingsWindow.ShowFloatingHint(tooltip);
            });
            trigger.triggers.Add(enter);

            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddManagedListener(delegate (BaseEventData d)
            {
                setHint(null);
                SettingsWindow.HideFloatingHint();
            });
            trigger.triggers.Add(exit);
        }
    }
}
