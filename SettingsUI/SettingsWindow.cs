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
    /// 图形化设置窗口：全屏双层导航，左侧设置与说明，右侧实时预览。
    /// 数据来源为 Settings.ConfigEntries（Bind 顺序即显示顺序）；控件只读写 entry.Value，
    /// 下游 SettingChanged → 运行期刷新沿用现有链路，F12 ConfigurationManager 不受影响。
    /// </summary>
    public partial class SettingsWindow : MonoBehaviour
    {
#if GAME_IL2CPP
        public SettingsWindow(System.IntPtr pointer) : base(pointer) { }
#endif
        private static SettingsWindow s_instance;

        private static readonly KeyboardShortcut HudBack = new KeyboardShortcut(KeyCode.Escape);

        private Canvas _canvas;
        private CanvasScaler _canvasScaler;
        private GameObject _windowRoot;
        private RectTransform _windowRt;
        // 整窗透明度（含全屏暗背景）：对应 Settings.SettingsWindowOpacity，仅视觉透明，不影响射线拦截
        private CanvasGroup _windowCanvasGroup;

        private Button _catBtnTpl;
        private RectTransform _centerContent;
        private ScrollRect _centerScroll;
        private Text _hintText;
        private Text _titleText;
        private Text _closeLabel;
        private Text _currentCategoryTitle;
        private Text _previewTitleText;
        private SettingsPreviewPanel _previewPanel;

        // 跟随鼠标的浮动说明框：作为 Canvas 直接子节点（不挂在 _windowRoot/CanvasGroup 下），
        // 因此不受“设置界面 不透明度”影响；且在 BuildUI 最后创建，同级顺序最高，渲染在窗口之上
        private RectTransform _floatingHintRt;
        private Text _floatingHintText;
        // 文本超过该宽度（参考分辨率单位）自动换行，面板按内容自适应
        private const float FloatingHintMaxWidth = 360f;
        // 默认显示在光标右下方
        private static readonly Vector2 FloatingHintOffset = new Vector2(14f, -14f);
        private const float FloatingHintScreenMargin = 4f;

        // 破坏性重置的二次确认：第一次点击只改文案并记录时间戳，ConfirmWindowSec 秒内再点才真正执行，
        // 超时未再点则由 Update 自动把文案还原（时间戳检查，不用协程）
        private const float ConfirmWindowSec = 3f;
        private Text _resetAllLabel;
        private Text _resetCatLabel;
        private float _resetAllArmedAt = -999f;
        private float _resetCatArmedAt = -999f;

        private static string ResetAllText { get { return I18n.Text("Reset.All", "全部重置"); } }
        private static string ResetAllConfirmText { get { return I18n.Text("Reset.AllConfirm", "确认全部重置？"); } }
        private static string ResetCategoryText { get { return I18n.Text("Reset.Category", "重置本板块"); } }
        private static string ResetCategoryConfirmText { get { return I18n.Text("Reset.CategoryConfirm", "确认重置？"); } }
        // 说明栏默认文本走 I18n（中文原文作回落值）
        private static string DefaultHint
        {
            get { return I18n.Text("HintBarDefault", "将鼠标悬停在设置项上查看说明。"); }
        }

        // 分类：section 原名 + 显示名 + 过滤后的可见条目；切换分类时仅重建设置栏
        private class Category
        {
            public string Section;
            public string DisplayName;
            public List<ConfigEntryBase> Entries;
            public List<LayoutRow> Rows = new List<LayoutRow>();
        }

        private readonly List<Category> _categories = new List<Category>();
        private int _currentCategory = -1;
        private bool _showAdvancedOptions;
        private bool _showDeveloperOptions;
        private DistanceOriginMode _displayedOrigin;

        private bool SettingVisibilityChanged =>
            _displayedOrigin != (Settings.DistanceOrigin?.Value ?? DistanceOriginMode.Auto) ||
            _showAdvancedOptions != (Settings.ShowAdvancedOptions?.Value == true) ||
            _showDeveloperOptions != (Settings.ShowDeveloperOptions?.Value == true);


        public bool IsVisible
        {
            get { return _windowRoot != null && _windowRoot.activeInHierarchy; }
        }

        /// <summary>首次打开时构建，此后复用完好的窗口。</summary>
        public static void EnsureCreated()
        {
            if (s_instance != null)
            {
                if (s_instance._windowRoot != null && s_instance._canvas != null && s_instance._windowRt != null)
                    return;
                // A scene repair or foreign UI rebuild may have removed a child.
                OverlaySafety.Recover("settings tree lost");
                PhraseFilterPanel.CloseForDialogue();
                var stale = s_instance.gameObject;
                ReleaseIcons();
                s_instance = null;
                stale.SetActive(false);
                Destroy(stale);
            }
            var go = new GameObject("SubtitleSettingsWindow");
            DontDestroyOnLoad(go);
            var window = go.AddComponent<SettingsWindow>();
            if (window != null && window._ready) s_instance = window;
            else { go.SetActive(false); Destroy(go); }
        }

        public static void ToggleVisible()
        {
            EnsureCreated();
            if (s_instance != null) s_instance.Toggle();
        }

        private bool _ready;

        internal static bool HasVisibleContent => s_instance != null && s_instance.isActiveAndEnabled &&
            ((s_instance._windowRt != null && s_instance._windowRt.gameObject.activeInHierarchy) ||
             (s_instance._hudRoot != null && s_instance._hudRoot.gameObject.activeInHierarchy));

        internal static Newtonsoft.Json.Linq.JObject EditorState() => new Newtonsoft.Json.Linq.JObject {
            ["panoramic"] = s_instance != null && s_instance._hudRoot != null,
            ["dialogue"] = s_instance != null && s_instance._customDialogue != null,
            ["filterPending"] = PhraseFilterPanel.HasPendingChanges
        };

        // Recovery suspends a draft, without committing or discarding it.
        internal static void Suspend()
        {
            var window = s_instance;
            if (window == null) return;
            OverlaySafety.Attempt("panoramic", window.CloseHud);
            OverlaySafety.Attempt("animations", window.FinishMotions);
            OverlaySafety.Attempt("tooltip", window.HideFloatingHintInstance);
            window._resetAllArmedAt = window._resetCatArmedAt = -999f;
        }

        private void Awake()
        {
            // 诊断：构建失败时窗口会永远打不开（Toggle 因 _windowRoot 为空而静默返回），必须落日志
            try
            {
                BuildCategories();
                BuildUI();
                if (_categories.Count > 0) SelectCategory(0);
                OverlaySafety.SettingsPanel.Bind(_canvas, _windowRoot, _windowCanvasGroup);
                _ready = true;
                Subtitle.Plugin.Log?.LogInfo($"[SettingsUI] Settings window created with {_categories.Count} categories.");
            }
            catch (Exception e)
            {
                if (_canvas != null) _canvas.gameObject.SetActive(false);
                OverlaySafety.Failure("settings build", e);
            }
        }

        private void OnDestroy()
        {
            OverlaySafety.SettingsPanel.Detach(_canvas);
            if (s_instance != this) return;
            s_instance = null;
            OverlaySafety.Attempt("filter detach", PhraseFilterPanel.CloseForDialogue);
            ReleaseIcons();
        }

        private void Update()
        {
            if (!IsVisible) return;
            try { UpdateVisible(); }
            catch (Exception error)
            {
                OverlaySafety.Recover("settings update failed");
                OverlaySafety.Failure("settings update", error);
            }
        }

        private void UpdateVisible()
        {
            if (_hudRoot != null)
            {
                if (HudBack.IsDown()) CloseHud();
                else UpdateHudBackground();
                return;
            }
            UpdateMotions();
            _tickLibrary?.Invoke();
            _tickPerformance?.Invoke();
            if (SettingVisibilityChanged && Time.unscaledTime >= _categoryRebuildAt)
                RebuildCategoryNavigation();
            else if (_searchAt >= 0 && Time.unscaledTime >= _searchAt) SearchSettings();
            // 浮动说明框每帧跟随鼠标（窗口隐藏时它也必然隐藏，无需处理）
            if (_floatingHintRt != null && _floatingHintRt.gameObject.activeSelf)
                FollowFloatingHint();
            // 二次确认文案超时自动还原（两个破坏性按钮各自独立计时）
            if (_resetAllLabel != null && Time.unscaledTime - _resetAllArmedAt > ConfirmWindowSec
                && _resetAllLabel.text != ResetAllText)
            {
                _resetAllArmedAt = -999f;
                _resetAllLabel.text = ResetAllText;
            }
            if (_resetCatLabel != null && Time.unscaledTime - _resetCatArmedAt > ConfirmWindowSec
                && _resetCatLabel.text != ResetCategoryText)
            {
                _resetCatArmedAt = -999f;
                _resetCatLabel.text = ResetCategoryText;
            }
        }

        private void Toggle()
        {
            try { ToggleCore(); }
            catch (Exception error)
            {
                OverlaySafety.Recover("settings toggle failed");
                OverlaySafety.Failure("settings toggle", error);
            }
        }

        private void ToggleCore()
        {
            if (_windowRoot == null)
            {
                Subtitle.Plugin.Log?.LogWarning("[SettingsUI] Cannot toggle the settings window before it is created.");
                return;
            }
            if (IsVisible)
            {
                if (_hudRoot != null) { CloseHud(); return; }
                if (PhraseFilterPanel.TryReturnToDialogue()) return;
                if (_canCloseCustomDialogue == null || _canCloseCustomDialogue()) Hide();
            }
            else Show();
            Subtitle.Plugin.Log?.LogInfo(IsVisible ? "[SettingsUI] Settings window opened." : "[SettingsUI] Settings window closed.");
        }

        internal static bool IsOpen => s_instance != null && s_instance.IsVisible;

        internal static void CloseIfOpen()
        {
            if (s_instance == null || !s_instance.IsVisible) return;
            if (s_instance._customDialogue == null) { s_instance.Hide(); return; }
            OverlaySafety.SettingsPanel.Hide("switch to voice");
            OverlaySafety.Filter.Hide("switch to voice");
            PhraseFilterPanel.Suspend();
            Suspend();
        }

        private void Show()
        {
            DebugTools.DebugPhrasePanel.CloseForSettings();
            if (_hudRoot == null)
            {
                _windowRoot.GetComponent<Image>().enabled = true;
                _windowRt.gameObject.SetActive(true);
            }
            OverlaySafety.SettingsPanel.Show();
            ApplyScaleInstance();
            // 打开时重新应用一次不透明度（窗口关闭期间若从 F12 改过值也能立即生效）
            ApplyOpacityInstance();
            if (_customDialogue != null)
            {
                PhraseFilterPanel.Resume();
                return;
            }
            // 每次打开都重建一次设置栏，让控件读到的 entry.Value 是最新的
            RefreshCurrentCategory();
        }

        private void Hide()
        {
            OverlaySafety.SettingsPanel.Hide();
            Suspend();
            OverlaySafety.Attempt("dialogue close", CloseCustomDialogue);
            if (_resetAllLabel != null) _resetAllLabel.text = ResetAllText;
        }

        // ---------- 分类 ----------

        private void BuildCategories()
        {
            _categories.Clear();
            _showAdvancedOptions = Settings.ShowAdvancedOptions?.Value == true;
            _showDeveloperOptions = Settings.ShowDeveloperOptions?.Value == true;
            _displayedOrigin = Settings.DistanceOrigin?.Value ?? DistanceOriginMode.Auto;
            BuildPlayerCategories();
        }

        private static int GetCategorySortOrder(string section)
        {
            if (string.Equals(section, Settings.GeneralSection, StringComparison.Ordinal)) return 100;
            if (string.Equals(section, Settings.InterfaceSection, StringComparison.Ordinal)) return 110;
            if (string.Equals(section, Settings.CompatibilitySection, StringComparison.Ordinal)) return 120;

            if (string.Equals(section, "2 字幕 - 通用", StringComparison.Ordinal)) return 200;
            if (string.Equals(section, "2.1 字幕 - 进阶", StringComparison.Ordinal)) return 210;
            if (string.Equals(section, "2.2 字幕 - 角色颜色", StringComparison.Ordinal)) return 220;
            if (string.Equals(section, "2.3 字幕 - 角色文本颜色", StringComparison.Ordinal)) return 230;

            if (string.Equals(section, "3 弹幕 - 通用", StringComparison.Ordinal)) return 300;
            if (string.Equals(section, "3.1 弹幕 - 进阶", StringComparison.Ordinal)) return 310;
            if (string.Equals(section, "3.2 弹幕 - 角色颜色", StringComparison.Ordinal)) return 320;
            if (string.Equals(section, "3.3 弹幕 - 角色文本颜色", StringComparison.Ordinal)) return 330;

            if (string.Equals(section, "4 3D气泡 - 通用", StringComparison.Ordinal)) return 400;
            if (string.Equals(section, "4.1 3D气泡 - 进阶", StringComparison.Ordinal)) return 410;
            if (string.Equals(section, "4.2 3D气泡 - 角色颜色", StringComparison.Ordinal)) return 420;
            if (string.Equals(section, "4.3 3D气泡 - 角色文本颜色", StringComparison.Ordinal)) return 430;
#if GAME_4_1 && !GAME_IL2CPP
            if (string.Equals(section, Settings.ModIntegrationSection, StringComparison.Ordinal)) return 500;
#endif

            if (string.Equals(section, "99. 测试", StringComparison.Ordinal)) return 9900;
            return 9000;
        }

        private void RebuildCategoryNavigation()
        {
            string selectedSection = _currentCategory >= 0 && _currentCategory < _categories.Count
                ? _categories[_currentCategory].Section : null;
            BuildCategories();
            BuildCategoryList();

            int index = _categories.FindIndex(c => c.Section == selectedSection);
            if (_categories.Count == 0)
            {
                _currentCategory = -1;
                _currentCategoryTitle.text = PlayerText("NoResults");
                UiWidgets.ClearChildren(_centerContent);
                _resetCatLabel.transform.parent.gameObject.SetActive(false);
            }
            else SelectCategory(Math.Max(0, index));
        }

        private void SelectCategory(int index, bool animate = false)
        {
            if (index < 0 || index >= _categories.Count) return;
            _resetCatArmedAt = -999f;
            _resetCatLabel.text = ResetCategoryText;
            _resetCatLabel.transform.parent.gameObject.SetActive(true);
            _currentCategory = index;
            UpdateCategoryHighlight();
            if (_currentCategoryTitle != null)
                _currentCategoryTitle.text = _categories[index].DisplayName;
            if (!string.IsNullOrWhiteSpace(_settingsSearch.text)) SearchSettings();
            else RebuildCenter(_categories[index]);
            if (animate) FadePage(_centerContent);
            SetHint(null);
        }

        // ---------- 设置栏 ----------

        private void RebuildCenter(Category cat)
        {
            _tickPerformance = null;
            HideFloatingHintInstance(); // 防御：行被销毁后 PointerExit 不会再触发，先收起浮动说明框
            UiWidgets.ClearChildren(_centerContent);
            if (cat == null || cat.Entries == null) return;

            if (cat.Section != "EffectDemo") _previewPanel.SetDemo(null);
            BuildPlayerPage(cat);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_centerContent);
            if (_centerScroll != null) _centerScroll.verticalNormalizedPosition = 1f;
            Canvas.ForceUpdateCanvases();
        }

        // 应用预设后大量 entry 被批量改写：重建当前分类设置栏，让已建控件重新读取最新值
        internal void RefreshCurrentCategory()
        {
            if (SettingVisibilityChanged)
                RebuildCategoryNavigation();
            else
                SelectCategory(Math.Max(0, _currentCategory));
        }

        // 组父开关切换后的整栏重建：与 RefreshCurrentCategory 相同，但保留滚动位置（不回顶）
        private void RefreshCurrentCategoryKeepScroll()
        {
            float pos = _centerScroll != null ? _centerScroll.verticalNormalizedPosition : 1f;
            RefreshCurrentCategory();
            if (_centerScroll != null) _centerScroll.verticalNormalizedPosition = pos;
        }

        // 重置本板块：只重置当前板块列表中可重置的条目，包括当前已展开的进阶模式条目。
        // 全部重置仍遍历配置项，不受显示过滤影响。
        private void ResetCurrentCategoryEntries()
        {
            if (_currentCategory < 0 || _currentCategory >= _categories.Count) return;
            var entries = _categories[_currentCategory].Entries;
            if (entries != null)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    var e = entries[i];
                    if (e == null || e.Definition == null) continue;
                    if (!Settings.IsResettable(e)) continue;
                    Settings.ResetEntryToDefault(e);
                }
            }
            RefreshCurrentCategory();
        }

        // 全部重置：所有 section 的可重置条目恢复默认值。
        // 语言条目被重置时会触发其 SettingChanged 钩子（I18n 重载 + RebuildAll 整体重建），
        // 循环结束后再统一 ApplyChromeTexts + RefreshCurrentCategory 收尾，
        // 保证设置栏/标题栏显示的是全部重置完成后的最终状态（不会产生额外的重复重建）。
        private void ResetAllEntries()
        {
            var entries = Settings.ConfigEntries;
            if (entries != null)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    var e = entries[i];
                    if (!Settings.IsResettable(e)) continue;
                    Settings.ResetEntryToDefault(e);
                }
            }
            ApplyChromeTexts();
            RefreshCurrentCategory();
        }

        /// <summary>
        /// 整体重建（语言切换时调用）：标题栏文本 + 分类列表 + 当前分类设置栏全部按最新语言表重建。
        /// </summary>
        public static void RebuildAll()
        {
            if (s_instance == null) return;
            s_instance.RebuildAllInstance();
        }

        /// <summary>
        /// 把“设置界面 不透明度”应用到整窗 CanvasGroup（由该 entry 的 SettingChanged 钩子调用）。
        /// 窗口尚未构建时静默忽略（构建时会自行应用一次）。
        /// </summary>
        public static void ApplyOpacity()
        {
            if (s_instance == null) return;
            s_instance.ApplyOpacityInstance();
        }

        public static void ApplyScale()
        {
            if (s_instance == null) return;
            s_instance.ApplyScaleInstance();
        }

        private void ApplyOpacityInstance()
        {
            if (_windowCanvasGroup == null || Settings.SettingsWindowOpacity == null) return;
            // 再钳一次（防御 cfg 手改越界值）；blocksRaycasts 不动 —— 只是视觉透明
            _windowCanvasGroup.alpha = OverlaySafety.Opacity(Settings.SettingsWindowOpacity.Value);
            if (IsVisible) OverlaySafety.SettingsPanel.Record("opacity");
        }

        private void ApplyScaleInstance()
        {
            if (_canvasScaler == null) return;
            float scale = Settings.InterfaceScale == null ? 1f : Mathf.Clamp(Settings.InterfaceScale.Value, 0.75f, 1.30f);
            _canvasScaler.referenceResolution = new Vector2(1920f / scale, 1080f / scale);
            Canvas.ForceUpdateCanvases();
        }

        private void RebuildAllInstance()
        {
            if (_windowRoot == null) return;
            try
            {
                ApplyChromeTexts();
                RebuildCategoryNavigation();
                if (_previewPanel != null) _previewPanel.RefreshLocalization();
            }
            catch (Exception e)
            {
                Subtitle.Plugin.Log?.LogError("[SettingsUI] Could not rebuild settings window: " + e);
            }
        }

        private void SetHint(string text)
        {
            if (_hintText == null) return;
            _hintText.text = string.IsNullOrEmpty(text) ? DefaultHint : text;
        }

        // ---------- 浮动说明框（跟随鼠标） ----------

        /// <summary>行悬停进入时由 SettingControlFactory.AttachHint 调用；文本为空时不显示（说明栏默认文本逻辑不受影响）。</summary>
        public static void ShowFloatingHint(string text)
        {
            if (s_instance != null) s_instance.ShowFloatingHintInstance(text);
        }

        /// <summary>行悬停离开时由 SettingControlFactory.AttachHint 调用。</summary>
        public static void HideFloatingHint()
        {
            if (s_instance != null) s_instance.HideFloatingHintInstance();
        }

        private void ShowFloatingHintInstance(string text)
        {
            if (_floatingHintRt == null || _floatingHintText == null) return;
            if (string.IsNullOrEmpty(text))
            {
                HideFloatingHintInstance();
                return;
            }

            _floatingHintText.text = text;
            // 与 SettingsPreviewPanel 同一套测量：先按最大宽度测首选宽，再按最终宽度测一次高（宽度收窄会增加换行行数）
            var settingsW = _floatingHintText.GetGenerationSettings(new Vector2(FloatingHintMaxWidth, 0f));
            float prefW = _floatingHintText.cachedTextGeneratorForLayout.GetPreferredWidth(text, settingsW) / _floatingHintText.pixelsPerUnit;
            float textW = Mathf.Min(Mathf.Ceil(prefW), FloatingHintMaxWidth);
            var settingsH = _floatingHintText.GetGenerationSettings(new Vector2(textW, 0f));
            float prefH = _floatingHintText.cachedTextGeneratorForLayout.GetPreferredHeight(text, settingsH) / _floatingHintText.pixelsPerUnit;
            // 面板 = 文本 + 内边距（横 8×2 / 纵 6×2，与 BuildFloatingHint 中文本偏移一致）
            _floatingHintRt.sizeDelta = new Vector2(textW + 16f, Mathf.Ceil(prefH) + 12f);

            _floatingHintRt.gameObject.SetActive(true);
            FollowFloatingHint(); // 立即定位一次，避免首帧闪在旧位置
        }

        private void HideFloatingHintInstance()
        {
            if (_floatingHintRt != null) _floatingHintRt.gameObject.SetActive(false);
        }

        // 每帧跟随：屏幕坐标 ÷ scaleFactor 换算成画布单位；
        // 默认在光标右下方，靠近屏幕右/下边缘时翻转到左/上方，最终钳制在屏幕内
        private void FollowFloatingHint()
        {
            if (_floatingHintRt == null || _canvas == null) return;
            float scale = _canvas.scaleFactor;
            if (scale <= 0f) scale = 1f;

            Vector2 mouse = Input.mousePosition / scale;
            Vector2 size = _floatingHintRt.sizeDelta;
            float screenW = Screen.width / scale;
            float screenH = Screen.height / scale;

            // pivot(0,1)：anchoredPosition 即面板左上角
            float x = mouse.x + FloatingHintOffset.x;
            float y = mouse.y + FloatingHintOffset.y;
            if (x + size.x > screenW - FloatingHintScreenMargin)
                x = mouse.x - FloatingHintOffset.x - size.x; // 右侧放不下 → 翻到光标左边
            if (y - size.y < FloatingHintScreenMargin)
                y = mouse.y - FloatingHintOffset.y + size.y; // 下方放不下 → 翻到光标上方

            x = Mathf.Clamp(x, FloatingHintScreenMargin,
                Mathf.Max(FloatingHintScreenMargin, screenW - FloatingHintScreenMargin - size.x));
            y = Mathf.Clamp(y, FloatingHintScreenMargin + size.y,
                Mathf.Max(FloatingHintScreenMargin + size.y, screenH - FloatingHintScreenMargin));
            _floatingHintRt.anchoredPosition = new Vector2(x, y);
        }

        private void BuildFloatingHint(Transform canvasTransform)
        {
            var rt = UiWidgets.CreateRect(canvasTransform, "FloatingHint",
                Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            rt.pivot = new Vector2(0f, 1f); // 左上角对齐锚点，定位时直接用面板左上角
            var img = rt.gameObject.AddComponent<Image>();
            img.color = new Color(0f, 0f, 0f, 0.92f);
            img.raycastTarget = false; // 不拦截射线，避免挡住行的悬停/点击

            // 文本相对面板四边内缩（横 8 / 纵 6）：offsetMin 是相对左下锚点的“左/下”内边距，
            // offsetMax 是相对右上锚点的“右/上”内边距（取负值），纵向写反会让文本框比面板高 12px 并整体上移
            _floatingHintText = UiWidgets.CreateText(rt, "Text", "", 13, TextAnchor.UpperLeft,
                new Vector2(8f, 6f), new Vector2(-8f, -6f));
            _floatingHintText.raycastTarget = false;
            _floatingHintText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _floatingHintText.verticalOverflow = VerticalWrapMode.Overflow;

            _floatingHintRt = rt;
            rt.gameObject.SetActive(false); // 默认隐藏
        }

        // 标题栏/说明栏等界面文本按当前语言表重刷（语言切换时由 RebuildAll 调用）
        private void ApplyChromeTexts()
        {
            SyncLanguageShortcut();
            RefreshShellLabels();
            if (_titleText != null) _titleText.text = PlayerText("Brand");
            if (_closeLabel != null) _closeLabel.text = I18n.Text("Close", "关闭");
            if (_previewTitleText != null) _previewTitleText.text = I18n.Text("PreviewTitle", "预览");
            // 两个重置按钮的文案也随语言重刷，并顺带解除可能挂着的二次确认状态
            if (_resetAllLabel != null) { _resetAllArmedAt = -999f; _resetAllLabel.text = ResetAllText; }
            if (_resetCatLabel != null) { _resetCatArmedAt = -999f; _resetCatLabel.text = ResetCategoryText; }
            if (_currentCategoryTitle != null && _currentCategory >= 0 && _currentCategory < _categories.Count)
                _currentCategoryTitle.text = _categories[_currentCategory].DisplayName;
            SetHint(null);
        }

        // ---------- UI 构建 ----------

        private void BuildUI()
        {
            // 独立 Canvas：ScreenSpaceOverlay；台词控制面板使用 5003，可从本窗口上层打开。
            var goCanvas = new GameObject("SettingsWindowCanvas");
            goCanvas.SetActive(false);
            goCanvas.transform.SetParent(transform, false);
            _canvas = goCanvas.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 5002;
            _canvas.pixelPerfect = true;
            _canvasScaler = goCanvas.AddComponent<CanvasScaler>();
            _canvasScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            _canvasScaler.referenceResolution = new Vector2(1920f, 1080f);
            _canvasScaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            ApplyScaleInstance();
            goCanvas.AddComponent<GraphicRaycaster>();

            // 全屏暗背景
            _windowRoot = new GameObject("WindowRoot");
            _windowRoot.transform.SetParent(goCanvas.transform, false);
            var rootRt = _windowRoot.AddComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;
            var rootImg = _windowRoot.AddComponent<Image>();
            rootImg.color = new Color(0f, 0f, 0f, 0.4f);
            // 整窗透明度（设置界面 不透明度）：blocksRaycasts 保持默认 true，只调 alpha
            _windowCanvasGroup = _windowRoot.AddComponent<CanvasGroup>();
            ApplyOpacity();

            _windowRt = UiWidgets.CreateRect(rootRt, "Window", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _windowRt.gameObject.AddComponent<Image>().color = ShellBase;
            BuildShell();
            BuildCategoryList();
            BuildFloatingHint(goCanvas.transform);
            ApplyScaleInstance();
        }
    }
}
