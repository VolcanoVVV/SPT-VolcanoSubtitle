using BepInEx.Unity.IL2CPP.Utils;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using EFT;
using Subtitle.Utils;
using Shell = Subtitle.SettingsUI.SettingsWindow;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Subtitle.Config
{
    public partial class PhraseFilterPanel : MonoBehaviour
    {
        public PhraseFilterPanel(System.IntPtr pointer) : base(pointer) { }
        private static PhraseFilterPanel s_instance;
        private Action _returnToDialogue;

        private Canvas _canvas;
        private CanvasScaler _canvasScaler;
        private GameObject _panelBg;
        private CanvasGroup _panelCanvasGroup;
        private RectTransform _root;

        private Image _channelAccent;
        private Image _rightHeaderBg;
        private Text _editScopeLabel;
        private Text _voiceHeaderText;
        private Text _rightHeaderText;
        private Text _statusText;
        private InputField _voiceSearch, _eventSearch;
        private Text _eventHint;
        private float _filterAt = -1;
        private string EventQuery => _eventSearch == null ? "" : _eventSearch.text.Trim();
        private static string Ui(string key) => I18n.Text("Player." + key, key);

        private ScrollRect _voiceScroll;
        private RectTransform _voiceContent;
        private Button _voiceBtnTpl;

        private ScrollRect _lineScroll;
        private RectTransform _lineContent;
        private Button _lineBtnTpl;

        private Text _title;
        private Text _hint;
        private GameObject _tooltipGo;
        private RectTransform _tooltipRt;
        private Text _tooltipText;
        private readonly Dictionary<string, bool> _triggerExpanded =
            new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        // 顶部：频道 3 按钮
        private Button _btnChSubtitle;
        private Button _btnChDanmaku;
        private Button _btnChWorld3D;
        private Button _btnScopeCurrent;
        private Button _btnScopeAll;

        private Button _btnApply;
        private Button _btnRefresh;
        private Button _btnClose;
        private Button _btnFilterAll;
        private Button _btnFilterEnabled;
        private Button _btnFilterDisabled;
        private Button _btnExpandAll;
        private Button _btnCollapseAll;
        private Text _applyLabel;
        private Text _refreshLabel;

        // 选择状态
        private string _currentVoiceKey;
        private readonly Dictionary<string, Vector2> _voiceScrollPositions =
            new Dictionary<string, Vector2>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Vector2> _lineScrollPositions =
            new Dictionary<string, Vector2>(StringComparer.OrdinalIgnoreCase);

        private enum VoiceListFilter
        {
            All,
            Enabled,
            Disabled
        }

        private VoiceListFilter _voiceListFilter = VoiceListFilter.All;
        private bool _editAllChannels;
        private readonly HashSet<string> _dirtyChannels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private int _pendingChangeCount;
        private float _refreshArmedAt = -999f;
        private string _temporaryStatus;
        private float _temporaryStatusUntil = -999f;

        // 用于高亮：voiceKey -> button
        private readonly Dictionary<string, Button> _voiceButtons =
            new Dictionary<string, Button>(StringComparer.OrdinalIgnoreCase);

        // 自动刷新（等待资源加载）
        private Coroutine _autoRefresh;
        private int _lastVoiceCount = -1;
        private const float AutoRefreshInterval = 1f;

        // 与新版设置窗口共用的中性底色；频道只使用局部强调色，不改变整窗背景。
        private static readonly Color WindowBg = Shell.ShellBase;
        private static readonly Color PanelBg = Shell.ShellPanel;
        private static readonly Color HeaderBg = Shell.ShellHeader;
        private static readonly Color ButtonNormal = UiWidgets.DialogueButton;
        private static readonly Color VoiceRowNormal = UiWidgets.DialogueRow;
        private static readonly Color VoiceRowDisabled = new Color(0.145f, 0.145f, 0.145f, 1f);
        private static readonly Color VoiceRowSelected = UiWidgets.DialogueSelected;
        private static readonly Color MutedText = new Color(0.66f, 0.66f, 0.66f, 1f);
        private static readonly Color SubtitleAccent = UiWidgets.DialogueAccent;
        private static readonly Color DanmakuAccent = new Color(0.82f, 0.59f, 0.24f, 1f);
        private static readonly Color World3DAccent = new Color(0.30f, 0.66f, 0.48f, 1f);

        private const float ConfirmWindowSec = 3f;
        private const float TooltipMaxWidth = 420f;
        private static readonly Vector2 TooltipOffset = new Vector2(14f, -14f);

        internal static bool IsOpen =>
            s_instance != null && s_instance._panelBg != null && s_instance._panelBg.activeInHierarchy;

        internal static bool HasPendingChanges => s_instance != null && s_instance._dirtyChannels.Count > 0;

        internal static void OpenForDialogue(string voiceKey, string eventName, Action onReturn)
        {
            if (s_instance == null)
            {
                var go = new GameObject("PhraseFilterPanel");
                DontDestroyOnLoad(go);
                var panel = go.AddComponent<PhraseFilterPanel>();
                if (panel == null || !panel._ready)
                {
                    go.SetActive(false);
                    Destroy(go);
                    throw new InvalidOperationException("Could not create the phrase filter panel.");
                }
                s_instance = panel;
            }
            s_instance._currentVoiceKey = voiceKey;
            s_instance._returnToDialogue = onReturn;
            if (IsOpen) return;
            try { s_instance.Show(eventName); }
            catch (Exception error)
            {
                s_instance._returnToDialogue = null;
                OverlaySafety.Filter.Hide("open failed");
                OverlaySafety.Failure("filter open", error);
                throw;
            }
        }

        internal static void CloseForDialogue()
        {
            if (s_instance == null || s_instance._returnToDialogue == null) return;
            s_instance._returnToDialogue = null;
            s_instance.Hide();
        }

        internal static bool TryReturnToDialogue()
        {
            if (!IsOpen || s_instance._returnToDialogue == null) return false;
            s_instance.ReturnToDialogue();
            return true;
        }

        public static void ApplyOpacity()
        {
            if (s_instance != null) s_instance.ApplyOpacityInstance();
        }

        public static void ApplyScale()
        {
            if (s_instance != null) s_instance.ApplyScaleInstance();
        }

        public static void RefreshLocalization()
        {
            if (s_instance != null) s_instance.RefreshLocalizationInstance();
        }

        private bool _ready;

        private void Awake()
        {
            try
            {
                BuildUI();
                OverlaySafety.Filter.Bind(_canvas, _panelBg, _panelCanvasGroup);
                _ready = true;
            }
            catch (Exception error)
            {
                if (_canvas != null) _canvas.gameObject.SetActive(false);
                OverlaySafety.Failure("filter build", error);
            }
        }

        internal static void Suspend()
        {
            if (s_instance == null) return;
            s_instance.HideTooltip();
            s_instance.StopAutoRefresh();
        }

        internal static void Resume()
        {
            if (s_instance == null || s_instance._returnToDialogue == null) return;
            s_instance.ApplyOpacityInstance();
            OverlaySafety.Filter.Show();
            s_instance.StartAutoRefresh();
        }

        private void OnDestroy()
        {
            OverlaySafety.Filter.Detach(_canvas);
            if (s_instance == this) s_instance = null;
            StopAutoRefresh();
        }

        private void Show(string eventName)
        {
            if (_panelBg == null) return;
            ApplyOpacityInstance();
            OverlaySafety.Filter.Show();
            _filterAt = -1;
            _eventSearch.SetTextWithoutNotify(eventName ?? "");
            if (!string.IsNullOrEmpty(eventName) && !string.IsNullOrEmpty(_currentVoiceKey))
                _triggerExpanded[PhraseFilterManager.CurrentChannel + "|" + _currentVoiceKey + "|" + eventName] = true;
            _voiceSearch.SetTextWithoutNotify("");
            _voiceListFilter = VoiceListFilter.All;
            _editAllChannels = false;
            UpdateChannelButtonsVisual(PhraseFilterManager.CurrentChannel);
            RefreshVoiceList(true);
            RefreshLinesForVoice(_currentVoiceKey, true);
            StartAutoRefresh();
        }

        private void ReturnToDialogue()
        {
            if (HasPendingChanges)
            {
                SetTemporaryStatus(I18n.Text("DialogueManager.BatchUnsaved", "请先保存批量规则，或点击刷新以放弃修改。"), 4f);
                return;
            }
            var callback = _returnToDialogue;
            _returnToDialogue = null;
            Hide();
            callback?.Invoke();
        }

        private void Hide()
        {
            OverlaySafety.Filter.Hide();
            Suspend();
            SaveCurrentScrollPositions(PhraseFilterManager.CurrentChannel, _currentVoiceKey);
        }

        private void StartAutoRefresh()
        {
            if (_autoRefresh != null) return;
            _autoRefresh = this.StartCoroutine(AutoRefreshLoop());
        }

        private void StopAutoRefresh()
        {
            if (_autoRefresh == null) return;
            StopCoroutine(_autoRefresh);
            _autoRefresh = null;
        }

        private IEnumerator AutoRefreshLoop()
        {
            while (_panelBg != null && _panelBg.activeSelf)
            {
                if (_lastVoiceCount <= 0)
                {
                    // 资源没加载到时反复刷
                    RefreshVoiceList(true);
                    if (!string.IsNullOrEmpty(_currentVoiceKey))
                        SetVoiceSelectionVisual(_currentVoiceKey);
                    RefreshLinesForVoice(_currentVoiceKey);
                }
                else
                {
                    _autoRefresh = null;
                    yield break;
                }
                yield return new WaitForSecondsRealtime(AutoRefreshInterval);
            }
            _autoRefresh = null;
        }

        private void BuildUI()
        {
            var goCanvas = new GameObject("PhraseFilterCanvas");
            goCanvas.SetActive(false);
            goCanvas.transform.SetParent(transform, false);
            _canvas = goCanvas.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // 高于设置窗口（5002）：从设置页打开时台词面板显示在最上层，关闭后返回设置页。
            _canvas.sortingOrder = 5003;
            _canvas.pixelPerfect = true;
            _canvasScaler = goCanvas.AddComponent<CanvasScaler>();
            _canvasScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            _canvasScaler.referenceResolution = new Vector2(1920f, 1080f);
            _canvasScaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            goCanvas.AddComponent<GraphicRaycaster>();

            _panelBg = new GameObject("PanelBg");
            _panelBg.transform.SetParent(goCanvas.transform, false);
            var bgRT = _panelBg.AddComponent<RectTransform>();
            bgRT.anchorMin = new Vector2(0f, 0f);
            bgRT.anchorMax = new Vector2(1f, 1f);
            bgRT.offsetMin = Vector2.zero;
            bgRT.offsetMax = Vector2.zero;
            var imgBg = _panelBg.AddComponent<Image>();
            imgBg.color = new Color(0f, 0f, 0f, 0.4f);
            _panelCanvasGroup = _panelBg.AddComponent<CanvasGroup>();

            var panel = new GameObject("Panel");
            panel.transform.SetParent(_panelBg.transform, false);
            _root = panel.AddComponent<RectTransform>();
            _root.anchorMin = Vector2.zero;
            _root.anchorMax = Vector2.one;
            _root.offsetMin = _root.offsetMax = Vector2.zero;
            var imgPanel = panel.AddComponent<Image>();
            imgPanel.color = WindowBg;

            // ---------- 标题栏 ----------
            var top = UiWidgets.CreateRect(panel.transform, "TitleBar",
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -88f), Vector2.zero);
            var topImg = top.gameObject.AddComponent<Image>();
            topImg.color = PanelBg;
            Shell.DrawIcon(top, "brand", 51, 62, Color.white);
            Shell.Panel(top, "Rule", Vector2.zero, Vector2.right, Vector2.zero, new Vector2(0, 1), Shell.Rule);

            _title = UiWidgets.CreateText(top, "Title", I18n.Text("PhraseFilter.Title", "显示规则 · 批量过滤"), 24,
                TextAnchor.MiddleLeft, new Vector2(88, 0), new Vector2(-402, 0));
            _title.color = Shell.Gold;
            Shell.Fit(_title,24);
            var titleRT = _title.rectTransform;
            titleRT.anchorMin = new Vector2(0f, 0f);
            titleRT.anchorMax = new Vector2(1f, 1f);

            _btnApply = Shell.ActionButton(top, "Apply", I18n.Text("PhraseFilter.Save", "保存"), -382, -253, out _applyLabel);
            _btnRefresh = Shell.ActionButton(top, "Refresh", I18n.Text("PhraseFilter.Refresh", "刷新"), -243, -132, out _refreshLabel);
            _btnClose = Shell.ActionButton(top, "Close", I18n.Text("DialogueManager.Back", "返回"), -122, -18, out _);

            _btnApply.onClick.AddManagedListener(ApplyAndSave);
            _btnRefresh.onClick.AddManagedListener(OnClickRefresh);
            _btnClose.onClick.AddManagedListener(ReturnToDialogue);

            var toolbar = Shell.Panel(panel.transform, "Subnav", Vector2.up, Vector2.one,
                new Vector2(0, -159), new Vector2(0, -88), PanelBg);
            var tabs = UiWidgets.CreateRect(toolbar, "ChannelTabs", Vector2.zero, Vector2.one,
                new Vector2(22, 9), new Vector2(-565, -9));
            Button ChannelTab(string id, string icon, int index)
            {
                var button = UiWidgets.CreateButton(tabs, id, GetChannelDisplayName(id), new Vector2(index / 3f, 0),
                    new Vector2((index + 1) / 3f, 1), PanelBg, 20, false);
                var rect = (RectTransform)button.transform;
                rect.offsetMin = new Vector2(2, 0);
                rect.offsetMax = new Vector2(-2, 0);
                Shell.DecorateTab(button, icon);
                return button;
            }
            _btnChSubtitle = ChannelTab("Subtitle", "font", 0);
            _btnChDanmaku = ChannelTab("Danmaku", "format", 1);
            _btnChWorld3D = ChannelTab("World3D", "bubble-", 2);
            _channelAccent = Shell.Panel(toolbar, "Rule", Vector2.zero, Vector2.right, Vector2.zero, new Vector2(0,1), Shell.Rule)
                .GetComponent<Image>();

            _btnChSubtitle.onClick.AddManagedListener(delegate { OnClickChannel("Subtitle"); });
            _btnChDanmaku.onClick.AddManagedListener(delegate { OnClickChannel("Danmaku"); });
            _btnChWorld3D.onClick.AddManagedListener(delegate { OnClickChannel("World3D"); });

            var scopeTools = UiWidgets.CreateRect(toolbar, "Scope", Vector2.right, Vector2.one,
                new Vector2(-533, 12), new Vector2(-18,-12));
            _editScopeLabel = UiWidgets.CreateText(scopeTools, "EditScopeLabel", I18n.Text("PhraseFilter.EditScope", "编辑范围："), 13, TextAnchor.MiddleLeft,
                Vector2.zero, Vector2.zero);
            var scopeLabelRt = _editScopeLabel.rectTransform;
            scopeLabelRt.anchorMin = new Vector2(0f, 0f);
            scopeLabelRt.anchorMax = new Vector2(0f, 1f);
            scopeLabelRt.offsetMin = new Vector2(4, 0);
            scopeLabelRt.offsetMax = new Vector2(150, 0);
            _btnScopeCurrent = CreateFixedButton(scopeTools, "ScopeCurrent", I18n.Text("PhraseFilter.ScopeCurrent", "当前类型"), 154f, 315f, ButtonNormal, 12);
            _btnScopeAll = CreateFixedButton(scopeTools, "ScopeAll", I18n.Text("PhraseFilter.ScopeAll", "三种类型"), 325f, 509f, ButtonNormal, 12);
            _btnScopeCurrent.onClick.AddManagedListener(delegate { SetEditScope(false); });
            _btnScopeAll.onClick.AddManagedListener(delegate { SetEditScope(true); });

            // ---------- 状态栏 ----------
            var bottom = UiWidgets.CreateRect(panel.transform, "StatusBar",
                new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0,59));
            var bottomImg = bottom.gameObject.AddComponent<Image>();
            bottomImg.color = PanelBg;
            Shell.DrawIcon(bottom,"alert",35,26,Shell.Muted);
            _statusText = UiWidgets.CreateText(bottom, "Status", "", 16, TextAnchor.MiddleLeft,
                new Vector2(60, 4), new Vector2(-20, -4));
            _statusText.color = Shell.Muted;
            Shell.Fit(_statusText, 16);
            _hint = _statusText;

            // ---------- 左栏：角色与声线 ----------
            var left = UiWidgets.CreateRect(panel.transform, "Left",
                new Vector2(0f, 0f), new Vector2(.415f, 1), new Vector2(20, 71), new Vector2(-7, -170));
            var leftImg = left.gameObject.AddComponent<Image>();
            leftImg.color = PanelBg;

            var leftHead = UiWidgets.CreateRect(left, "LeftHeader",
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(2f, -74f), new Vector2(-2f, -2f));
            var leftHeadImg = leftHead.gameObject.AddComponent<Image>();
            leftHeadImg.color = HeaderBg;
            Shell.DrawIcon(leftHead,"user",24,24,Shell.Gold);
            _voiceHeaderText = UiWidgets.CreateText(leftHead, "Title", I18n.Text("PhraseFilter.Voices", "角色与声线"), 18, TextAnchor.MiddleLeft,
                new Vector2(47, 38), new Vector2(-8f, 0f));

            _voiceSearch = CreateSearchInput(leftHead, new Vector2(8f, 6f), new Vector2(-184f, 34f));
            _voiceSearch.onValueChanged.AddManagedListener(delegate { RefreshVoiceList(true, true); });
            _btnFilterAll = CreateBottomRightButton(leftHead, "FilterAll", I18n.Text("PhraseFilter.FilterAll", "全部"), -178f, -122f);
            _btnFilterEnabled = CreateBottomRightButton(leftHead, "FilterEnabled", I18n.Text("PhraseFilter.FilterEnabled", "启用"), -118f, -62f);
            _btnFilterDisabled = CreateBottomRightButton(leftHead, "FilterDisabled", I18n.Text("PhraseFilter.FilterDisabled", "停用"), -58f, -4f);
            _btnFilterAll.onClick.AddManagedListener(delegate { SetVoiceListFilter(VoiceListFilter.All); });
            _btnFilterEnabled.onClick.AddManagedListener(delegate { SetVoiceListFilter(VoiceListFilter.Enabled); });
            _btnFilterDisabled.onClick.AddManagedListener(delegate { SetVoiceListFilter(VoiceListFilter.Disabled); });

            var voiceScrollWrap = UiWidgets.CreateRect(left, "VoiceScrollWrap", Vector2.zero, Vector2.one,
                new Vector2(2f, 2f), new Vector2(-2f, -78f));
            UiWidgets.MakeScrollWithContent(voiceScrollWrap, out _voiceScroll, out _voiceContent, true);
            _voiceBtnTpl = UiWidgets.CreateFlatButtonTemplate(panel.transform, "VoiceBtnTpl", 28f, VoiceRowNormal, false,
                new Color(0.38f, 0.38f, 0.38f, 1f), new Color(0.20f, 0.20f, 0.20f, 1f), 13, "", new Vector2(6f, 0f), new Vector2(-6f, 0f), true);

            // ---------- 右栏：事件与台词 ID ----------
            var right = UiWidgets.CreateRect(panel.transform, "Right",
                new Vector2(.415f, 0), Vector2.one, new Vector2(7,71), new Vector2(-20,-170));
            var rightImg = right.gameObject.AddComponent<Image>();
            rightImg.color = PanelBg;

            var rightHead = UiWidgets.CreateRect(right, "RightHeader",
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(2f, -36f), new Vector2(-2f, -2f));
            _rightHeaderBg = rightHead.gameObject.AddComponent<Image>();
            Shell.DrawIcon(rightHead,"key-value",24,22,Shell.Gold);
            _rightHeaderText = UiWidgets.CreateText(rightHead, "Context", "", 14, TextAnchor.MiddleLeft,
                new Vector2(47, 0), new Vector2(-220f, 0f));
            _btnExpandAll = CreateRightAnchoredButton(rightHead, "ExpandAll", I18n.Text("PhraseFilter.ExpandAll", "全部展开"), -208f, -108f, ButtonNormal, 12);
            _btnCollapseAll = CreateRightAnchoredButton(rightHead, "CollapseAll", I18n.Text("PhraseFilter.CollapseAll", "全部收起"), -104f, -4f, ButtonNormal, 12);
            _btnExpandAll.onClick.AddManagedListener(delegate { SetAllTriggersExpanded(true); });
            _btnCollapseAll.onClick.AddManagedListener(delegate { SetAllTriggersExpanded(false); });

            var tools = UiWidgets.CreateRect(right, "EventTools", Vector2.up, Vector2.one,
                new Vector2(6,-77), new Vector2(-6,-38));
            var search = UiWidgets.CreateRect(tools, "EventFilter", Vector2.zero, new Vector2(.43f,1), Vector2.zero, Vector2.zero);
            _eventSearch = CreateSearchInput(search, new Vector2(0,4), new Vector2(-36,35), Ui("FindEvent"));
            _eventSearch.onValueChanged.AddManagedListener(delegate { _filterAt = Time.unscaledTime + .16f; });
            var clear = CreateRightAnchoredButton(search, "Clear", "", -32, 0, ButtonNormal, 15);
            Shell.UseButtonIcon(clear, "close", iconOnly: true, size: 16);
            clear.onClick.AddManagedListener(() => _eventSearch.text = "");
            _eventHint = UiWidgets.CreateText(tools, "EventHint", "", 12, TextAnchor.MiddleLeft,
                new Vector2(12,0), new Vector2(-2,0));
            _eventHint.rectTransform.anchorMin = new Vector2(.43f,0);
            var lineScrollWrap = UiWidgets.CreateRect(right, "LineScrollWrap", Vector2.zero, Vector2.one,
                new Vector2(2f, 2f), new Vector2(-2f, -78f));
            UiWidgets.MakeScrollWithContent(lineScrollWrap, out _lineScroll, out _lineContent, true);
            _lineBtnTpl = UiWidgets.CreateFlatButtonTemplate(panel.transform, "LineBtnTpl", 28f, VoiceRowNormal, false,
                new Color(0.38f, 0.38f, 0.38f, 1f), new Color(0.20f, 0.20f, 0.20f, 1f), 13, "", new Vector2(6f, 0f), new Vector2(-6f, 0f), true);

            CreateTooltip(goCanvas.transform);
            ApplyOpacityInstance();
            ApplyScaleInstance();
            UpdateChannelButtonsVisual(PhraseFilterManager.CurrentChannel);
            UpdateEditScopeButtons();
            UpdateVoiceFilterButtons();
            ShowRightEmptyState(I18n.Text("PhraseFilter.Empty", "从左侧选择角色或声线。"));
            UpdateTitle();
        }

        private void ApplyOpacityInstance()
        {
            if (_panelCanvasGroup == null || Settings.SettingsWindowOpacity == null) return;
            _panelCanvasGroup.alpha = OverlaySafety.Opacity(Settings.SettingsWindowOpacity.Value);
        }

        private void ApplyScaleInstance()
        {
            if (_canvasScaler == null) return;
            float scale = Settings.InterfaceScale == null ? 1f : Mathf.Clamp(Settings.InterfaceScale.Value, 0.75f, 1.30f);
            _canvasScaler.referenceResolution = new Vector2(1920f / scale, 1080f / scale);
            Canvas.ForceUpdateCanvases();
        }

        private void RefreshLocalizationInstance()
        {
            if (_eventSearch != null) _eventSearch.placeholder.GetComponent<Text>().text = Ui("FindEvent");
            if (_editScopeLabel != null) _editScopeLabel.text = I18n.Text("PhraseFilter.EditScope", "编辑范围：");
            SetButtonLabel(_btnClose, I18n.Text("DialogueManager.Back", "返回"));
            SetButtonLabel(_btnScopeCurrent, I18n.Text("PhraseFilter.ScopeCurrent", "当前类型"));
            SetButtonLabel(_btnScopeAll, I18n.Text("PhraseFilter.ScopeAll", "三种类型"));
            SetButtonLabel(_btnFilterAll, I18n.Text("PhraseFilter.FilterAll", "全部"));
            SetButtonLabel(_btnFilterEnabled, I18n.Text("PhraseFilter.FilterEnabled", "启用"));
            SetButtonLabel(_btnFilterDisabled, I18n.Text("PhraseFilter.FilterDisabled", "停用"));
            SetButtonLabel(_btnExpandAll, I18n.Text("PhraseFilter.ExpandAll", "全部展开"));
            SetButtonLabel(_btnCollapseAll, I18n.Text("PhraseFilter.CollapseAll", "全部收起"));
            if (_voiceSearch != null && _voiceSearch.placeholder != null)
            {
                var placeholder = _voiceSearch.placeholder as Text;
                if (placeholder != null)
                    placeholder.text = I18n.Text("PhraseFilter.SearchPlaceholder", "搜索角色或声线");
            }

            UpdateChannelButtonsVisual(PhraseFilterManager.CurrentChannel);
            if (_panelBg != null && _panelBg.activeSelf)
            {
                RefreshVoiceList(true, false, false);
                RefreshLinesForVoice(_currentVoiceKey);
            }
            else
            {
                UpdateTitle();
            }
        }

        private void Update()
        {
            if (_filterAt >= 0 && IsOpen && Time.unscaledTime >= _filterAt)
            {
                _filterAt = -1;
                RefreshLinesForVoice(_currentVoiceKey, true);
            }
            if (_tooltipGo != null && _tooltipGo.activeSelf)
                UpdateTooltipPosition();

            if (_refreshArmedAt > -900f && Time.unscaledTime - _refreshArmedAt > ConfirmWindowSec)
            {
                _refreshArmedAt = -999f;
                if (_refreshLabel != null) _refreshLabel.text = I18n.Text("PhraseFilter.Refresh", "刷新");
            }

            if (!string.IsNullOrEmpty(_temporaryStatus) && Time.unscaledTime > _temporaryStatusUntil)
            {
                _temporaryStatus = null;
                UpdateStatus();
            }
        }

        private void OnClickRefresh()
        {
            if (_dirtyChannels.Count > 0 && Time.unscaledTime - _refreshArmedAt > ConfirmWindowSec)
            {
                _refreshArmedAt = Time.unscaledTime;
                if (_refreshLabel != null) _refreshLabel.text = I18n.Text("PhraseFilter.RefreshConfirm", "确认刷新？");
                SetTemporaryStatus(I18n.Text("PhraseFilter.RefreshWarning", "再次点击刷新将放弃未保存修改。"), ConfirmWindowSec);
                return;
            }

            _refreshArmedAt = -999f;
            if (_refreshLabel != null) _refreshLabel.text = I18n.Text("PhraseFilter.Refresh", "刷新");
            bool loaded = PhraseFilterManager.TryLoadPreset(PhraseFilterManager.CurrentPresetName);
            if (loaded)
            {
                _dirtyChannels.Clear();
                _pendingChangeCount = 0;
                SetTemporaryStatus(I18n.Text("PhraseFilter.Refreshed", "已从文件重新载入。"), 2f);
            }
            else
            {
                SetTemporaryStatus(I18n.Text("PhraseFilter.RefreshFailed", "重新载入失败，请查看日志。"), 3f);
            }

            UpdateChannelButtonsVisual(PhraseFilterManager.CurrentChannel);
            RefreshVoiceList(true, false, false);

            if (!string.IsNullOrEmpty(_currentVoiceKey))
            {
                SetVoiceSelectionVisual(_currentVoiceKey);
            }
            RefreshLinesForVoice(_currentVoiceKey);
        }

        private void OnClickChannel(string channel)
        {
            if (string.IsNullOrEmpty(channel)) return;
            if (string.Equals(channel, PhraseFilterManager.CurrentChannel, StringComparison.OrdinalIgnoreCase)) return;

            string previousChannel = PhraseFilterManager.CurrentChannel;
            SaveCurrentScrollPositions(previousChannel, _currentVoiceKey);
            PhraseFilterManager.SetCurrentChannel(channel);

            UpdateChannelButtonsVisual(channel);

            RefreshVoiceList(true, false, false);

            if (!string.IsNullOrEmpty(_currentVoiceKey))
            {
                SetVoiceSelectionVisual(_currentVoiceKey);
            }
            RefreshLinesForVoice(_currentVoiceKey);
            Shell.FadePage(_lineContent);
        }

        private void SetEditScope(bool allChannels)
        {
            _editAllChannels = allChannels;
            UpdateEditScopeButtons();
            UpdateTitle();
        }

        private void UpdateEditScopeButtons()
        {
            Color accent = GetChannelAccent(PhraseFilterManager.CurrentChannel);
            SetButtonBg(_btnScopeCurrent, !_editAllChannels ? accent : ButtonNormal);
            SetButtonBg(_btnScopeAll, _editAllChannels ? accent : ButtonNormal);
        }

        private void ApplyAndSave()
        {
            var preset = PhraseFilterManager.GetOrCreateCurrent();
            bool saved = PhraseFilterManager.SavePreset(PhraseFilterManager.CurrentPresetName, preset);
            if (saved)
            {
                _dirtyChannels.Clear();
                _pendingChangeCount = 0;
                SetTemporaryStatus(I18n.Text("PhraseFilter.Saved", "修改已保存。"), 2f);
            }
            else
            {
                SetTemporaryStatus(I18n.Text("PhraseFilter.SaveFailed", "保存失败，请查看日志。"), 3f);
            }

            UpdateChannelButtonsVisual(PhraseFilterManager.CurrentChannel);
            RefreshVoiceList(true);
            if (!string.IsNullOrEmpty(_currentVoiceKey))
            {
                SetVoiceSelectionVisual(_currentVoiceKey);
                RefreshLinesForVoice(_currentVoiceKey);
            }
            UpdateTitle();
        }

        private void RefreshVoiceList(bool keepSelection, bool resetScroll = false, bool captureCurrentScroll = true)
        {
            string channel = PhraseFilterManager.CurrentChannel;
            if (captureCurrentScroll && !resetScroll && _voiceScroll != null && _voiceScroll.content != null)
                _voiceScrollPositions[channel] = _voiceScroll.content.anchoredPosition;

            UiWidgets.ClearChildren(_voiceContent);
            _voiceButtons.Clear();

            if (!keepSelection)
                _currentVoiceKey = null;

            var voices = PhraseFilterManager.ListVoiceKeys();
            _lastVoiceCount = voices.Count;
            var global = UiWidgets.InstantiateButton(_voiceBtnTpl, _voiceContent, GlobalRulesLabel,
                new Vector2(8f, 0f), new Vector2(-6f, 0f), true, 0f);
            global.onClick.AddManagedListener(() => OnSelectVoice(null));
            SetButtonBg(global, string.IsNullOrEmpty(_currentVoiceKey) ? UiWidgets.DialogueSelected : VoiceRowNormal);

            if (voices.Count == 0)
            {
                UiWidgets.AddInfoRow(_voiceContent, I18n.Text("PhraseFilter.NoVoices", "未加载声线资源，稍后重试。"), true, Color.white);
                LayoutRebuilder.ForceRebuildLayoutImmediate(_voiceContent);
                if (_voiceHeaderText != null)
                    _voiceHeaderText.text = string.Format(I18n.Text("PhraseFilter.VoiceCount", "角色与声线 · {0}/{1}"), 0, 0);
                ShowRightEmptyState(I18n.Text("PhraseFilter.NoVoices", "未加载声线资源，稍后重试。"));
                return;
            }

            // 如果当前已选声线不在列表里，就清空（理论上不会发生）
            if (keepSelection && !string.IsNullOrEmpty(_currentVoiceKey))
            {
                bool exists = voices.Any(v => string.Equals(v, _currentVoiceKey, StringComparison.OrdinalIgnoreCase));
                if (!exists)
                {
                    _currentVoiceKey = null;
                    ShowRightEmptyState(I18n.Text("PhraseFilter.Empty", "从左侧选择角色或声线。"));
                }
            }

            string query = _voiceSearch == null ? string.Empty : (_voiceSearch.text ?? string.Empty).Trim();
            int visibleCount = 0;
            for (int i = 0; i < voices.Count; i++)
            {
                var vk = voices[i];
                bool enabled = IsVoiceEnabled(vk);
                if (_voiceListFilter == VoiceListFilter.Enabled && !enabled) continue;
                if (_voiceListFilter == VoiceListFilter.Disabled && enabled) continue;

                string displayName = GetVoiceDisplayName(vk);
                if (!string.IsNullOrEmpty(query) &&
                    displayName.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                    vk.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                var btn = UiWidgets.InstantiateButton(_voiceBtnTpl, _voiceContent, displayName, new Vector2(8f, 0f), new Vector2(-6f, 0f), true, 0f);
                Shell.UseButtonIcon(btn, enabled ? "check" : "close", size: 16);
                _voiceButtons[vk] = btn;
                visibleCount++;

                var captured = vk;
                btn.onClick.AddManagedListener(delegate { OnSelectVoice(captured); });
                ApplyVoiceButtonVisual(btn, enabled,
                    !string.IsNullOrEmpty(_currentVoiceKey) && string.Equals(_currentVoiceKey, vk, StringComparison.OrdinalIgnoreCase));
            }

            if (visibleCount == 0)
                UiWidgets.AddInfoRow(_voiceContent, I18n.Text("PhraseFilter.NoMatchingVoices", "没有符合当前搜索或筛选条件的声线。"), true, MutedText);

            if (_voiceHeaderText != null)
                _voiceHeaderText.text = string.Format(I18n.Text("PhraseFilter.VoiceCount", "角色与声线 · {0}/{1}"), visibleCount, voices.Count);

            LayoutRebuilder.ForceRebuildLayoutImmediate(_voiceContent);
            Canvas.ForceUpdateCanvases();
            if (_voiceScroll != null)
            {
                if (resetScroll)
                    _voiceScroll.verticalNormalizedPosition = 1f;
                else
                {
                    Vector2 savedPos;
                    if (_voiceScrollPositions.TryGetValue(channel, out savedPos))
                        this.StartCoroutine(RestoreScrollPositionNextFrame(_voiceScroll, savedPos));
                }
            }
        }

        private void OnSelectVoice(string voiceKey)
        {
            SaveCurrentScrollPositions(PhraseFilterManager.CurrentChannel, _currentVoiceKey);
            _currentVoiceKey = voiceKey;
            _eventSearch.SetTextWithoutNotify("");
            _filterAt = -1;
            RefreshVoiceList(true);
            RefreshLinesForVoice(voiceKey);
        }

        private void UpdateTitle()
        {
            string channel = PhraseFilterManager.CurrentChannel;
            string channelName = GetChannelDisplayName(channel);
            if (_title != null) _title.text = I18n.Text("PhraseFilter.Title", "显示规则 · 批量过滤");
            if (_eventHint != null)
            {
                _eventHint.text = Ui(_editAllChannels ? "AllHint" : string.IsNullOrEmpty(_currentVoiceKey) ? "GlobalHint" : "EventHint");
                _eventHint.color = _editAllChannels ? UiWidgets.DialogueAccent : new Color(.76f,.79f,.76f,1);
            }
            if (_rightHeaderText != null)
            {
                _rightHeaderText.text = string.IsNullOrEmpty(_currentVoiceKey)
                    ? channelName + " / " + GlobalRulesLabel
                    : channelName + " / " + GetVoiceDisplayName(_currentVoiceKey);
            }
            UpdateStatus();
        }

        private void SetVoiceSelectionVisual(string voiceKey)
        {
            foreach (var kv in _voiceButtons)
            {
                bool sel = string.Equals(kv.Key, voiceKey, StringComparison.OrdinalIgnoreCase);
                ApplyVoiceButtonVisual(kv.Value, IsVoiceEnabled(kv.Key), sel);
            }
        }

        private void UpdateChannelButtonsVisual(string channel)
        {
            Color accent = GetChannelAccent(channel);
            Shell.StyleTab(_btnChSubtitle, channel == "Subtitle", underline: false);
            Shell.StyleTab(_btnChDanmaku, channel == "Danmaku", underline: false);
            Shell.StyleTab(_btnChWorld3D, channel == "World3D", underline: false);
            var selected = channel == "Danmaku" ? _btnChDanmaku : channel == "World3D" ? _btnChWorld3D : _btnChSubtitle;
            Shell.SlideTabUnderline((RectTransform)selected.transform.parent, selected);
            UpdateEditScopeButtons();
            SetButtonBg(_btnApply, _dirtyChannels.Count > 0 ? accent : ButtonNormal);
            if (_channelAccent != null) _channelAccent.color = accent;
            if (_rightHeaderBg != null) _rightHeaderBg.color = Color.Lerp(HeaderBg, accent, 0.16f);

            SetButtonLabel(_btnChSubtitle, GetChannelDisplayName("Subtitle") + (_dirtyChannels.Contains("Subtitle") ? "  •" : string.Empty));
            SetButtonLabel(_btnChDanmaku, GetChannelDisplayName("Danmaku") + (_dirtyChannels.Contains("Danmaku") ? "  •" : string.Empty));
            SetButtonLabel(_btnChWorld3D, GetChannelDisplayName("World3D") + (_dirtyChannels.Contains("World3D") ? "  •" : string.Empty));
            if (_applyLabel != null)
                _applyLabel.text = I18n.Text("PhraseFilter.Save", "保存") + (_dirtyChannels.Count > 0 ? "  •" : string.Empty);
            UpdateVoiceFilterButtons();
            UpdateTitle();
        }

        private static void SetButtonBg(Button btn, Color c)
        {
            if (c == SubtitleAccent || c == DanmakuAccent || c == World3DAccent)
                c = Color.Lerp(HeaderBg, c, .34f);
            UiWidgets.SetDialogueRowColor(btn, c);
        }

        private static string GlobalRulesLabel => I18n.Text("DialogueManager.GlobalRules", "全局语音事件");

        private static bool IsVoiceEnabled(string voiceKey)
        {
            var preset = PhraseFilterManager.GetOrCreateCurrent();
            return !preset.Voices.TryGetValue(voiceKey, out var rule) || rule.Enabled;
        }

        private void BuildGlobalRules()
        {
            var preset = PhraseFilterManager.GetOrCreateCurrent();
            string query = EventQuery;
            var triggers = Enum.GetNames(typeof(EPhraseTrigger)).Concat(preset.GlobalTriggers.Keys)
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(FormatTriggerLabel, StringComparer.CurrentCulture);
            foreach (string trigger in triggers)
            {
                var label = EventLabel(trigger);
                if (!MatchesEvent(label, query)) continue;
                var row = UiWidgets.InstantiateButton(_lineBtnTpl, _lineContent, "", new Vector2(12f, 0f), new Vector2(-6f, 0f), true, 0f);
                bool enabled = !preset.GlobalTriggers.TryGetValue(trigger, out var rule) || rule.Enabled;
                StyleToggleButton(row, enabled, label, false);
                AttachScrollHandlers(row.gameObject, _lineScroll);
                row.onClick.AddManagedListener(() =>
                {
                    enabled = !enabled;
                    var channels = _editAllChannels ? PhraseFilterManager.Channels : new[] { PhraseFilterManager.CurrentChannel };
                    foreach (string channel in channels)
                    {
                        var rules = PhraseFilterManager.GetOrCreateCurrent(channel).GlobalTriggers;
                        if (!rules.TryGetValue(trigger, out var existing)) rules[trigger] = existing = new TriggerFilter();
                        existing.Enabled = enabled;
                    }
                    StyleToggleButton(row, enabled, label, false);
                    MarkFilterDirty();
                });
            }
            if (_lineContent.childCount == 0) UiWidgets.AddInfoRow(_lineContent, Ui("NoEvents"), true, MutedText);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_lineContent);
        }

        private static string EventLabel(string trigger)
        {
            string full = FormatTriggerLabel(trigger);
            int separator = full.IndexOf(" - ", StringComparison.Ordinal);
            return separator < 0 ? full : full.Substring(separator + 3) + "    ·    " + trigger;
        }

        private static bool MatchesEvent(string label, string query) =>
            query.Length == 0 || label.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;

        private void RefreshLinesForVoice(string voiceKey, bool resetScroll = false)
        {
            HideTooltip();
            UiWidgets.ClearChildren(_lineContent);
            _lineScroll.StopMovement();
            if (resetScroll) _lineScroll.content.anchoredPosition = Vector2.zero;
            UpdateTitle();
            _btnExpandAll.gameObject.SetActive(!string.IsNullOrEmpty(voiceKey));
            _btnCollapseAll.gameObject.SetActive(!string.IsNullOrEmpty(voiceKey));
            if (string.IsNullOrEmpty(voiceKey))
            {
                BuildGlobalRules();
                if (resetScroll) _lineScroll.verticalNormalizedPosition = 1;
                return;
            }

            var preset = PhraseFilterManager.GetOrCreateCurrent();
            if (!preset.Voices.TryGetValue(voiceKey, out var vf)) vf = new VoiceFilter();

            var voiceToggle = UiWidgets.InstantiateButton(_lineBtnTpl, _lineContent, "", new Vector2(12f, 0f), new Vector2(-6f, 0f), true, 0f);
            StyleToggleButton(voiceToggle, vf.Enabled, I18n.Text("PhraseFilter.VoiceEnabled", "声线启用"), true);
            AttachScrollHandlers(voiceToggle.gameObject, _lineScroll);
            voiceToggle.onClick.AddManagedListener(delegate {
                SetVoiceEnabledForEditScope(voiceKey, !vf.Enabled);
                vf = PhraseFilterManager.GetOrCreateVoice(PhraseFilterManager.CurrentChannel, voiceKey);
                StyleToggleButton(voiceToggle, vf.Enabled, I18n.Text("PhraseFilter.VoiceEnabled", "声线启用"), true);
                MarkFilterDirty();

                RefreshVoiceList(true);
                SetVoiceSelectionVisual(_currentVoiceKey);
            });

            var map = PhraseFilterManager.LoadVoiceTriggerNetIds(voiceKey);
            if (map.Count == 0)
            {
                UiWidgets.AddInfoRow(_lineContent, I18n.Text("PhraseFilter.NoTriggers", "未找到该声线的触发器。"), true, Color.white);
                LayoutRebuilder.ForceRebuildLayoutImmediate(_lineContent);
                return;
            }

            string query = EventQuery;
            int visible = 0;
            foreach (var kv in map)
            {
                var trigger = kv.Key;
                string triggerLabel = EventLabel(trigger);
                if (!MatchesEvent(triggerLabel, query)) continue;
                visible++;
                if (!vf.Triggers.TryGetValue(trigger, out var tf)) tf = new TriggerFilter();

                string expKey = PhraseFilterManager.CurrentChannel + "|" + voiceKey + "|" + trigger;
                bool expanded;
                if (!_triggerExpanded.TryGetValue(expKey, out expanded))
                {
                    expanded = false;
                    _triggerExpanded[expKey] = false;
                }

                var triggerRt = UiWidgets.CreateDialogueGroupRow(_lineContent);
                var expandBtn = UiWidgets.CreateDialogueFoldButton(_lineBtnTpl, triggerRt, expanded,
                    GetChannelAccent(PhraseFilterManager.CurrentChannel));
                AttachScrollHandlers(expandBtn.gameObject, _lineScroll);
                void FoldEvent()
                {
                    _triggerExpanded[expKey] = !_triggerExpanded[expKey];
                    Vector2 prevPos = Vector2.zero;
                    if (_lineScroll != null && _lineScroll.content != null)
                        prevPos = _lineScroll.content.anchoredPosition;
                    SaveCurrentScrollPositions(PhraseFilterManager.CurrentChannel, voiceKey);
                    RefreshLinesForVoice(voiceKey);
                    if (_lineScroll != null)
                        this.StartCoroutine(RestoreScrollPositionNextFrame(_lineScroll, prevPos));
                }
                expandBtn.onClick.AddManagedListener(FoldEvent);
                var header = UiWidgets.InstantiateButton(_lineBtnTpl, triggerRt, triggerLabel,
                    new Vector2(10,0), new Vector2(-6,0), true, 28f);
                header.GetComponent<LayoutElement>().flexibleWidth = 1f;
                var caption = header.GetComponentInChildren<Text>(true);
                caption.supportRichText = false;
                caption.horizontalOverflow = HorizontalWrapMode.Overflow;
                header.gameObject.AddComponent<RectMask2D>();
                SetButtonBg(header, expanded ? UiWidgets.DialogueSelected : VoiceRowNormal);
                AttachScrollHandlers(header.gameObject, _lineScroll);
                header.onClick.AddManagedListener(FoldEvent);

                var state = UiWidgets.InstantiateButton(_lineBtnTpl, triggerRt, "", Vector2.zero, Vector2.zero, true, 28f);
                var stateWidth = state.GetComponent<LayoutElement>();
                stateWidth.minWidth = stateWidth.preferredWidth = 104;
                void UpdateState()
                {
                    var text = state.GetComponentInChildren<Text>(true);
                    text.alignment = TextAnchor.MiddleCenter;
                    text.text = Ui(tf.Enabled ? "Enabled" : "Disabled");
                    caption.color = tf.Enabled ? Color.white : MutedText;
                    SetButtonBg(state, tf.Enabled ? new Color(.18f,.30f,.21f,1) : new Color(.36f,.19f,.17f,1));
                }
                UpdateState();
                AttachScrollHandlers(state.gameObject, _lineScroll);
                state.onClick.AddManagedListener(delegate {
                    SetTriggerEnabledForEditScope(voiceKey, trigger, !tf.Enabled);
                    tf = PhraseFilterManager.GetOrCreateTrigger(PhraseFilterManager.CurrentChannel, voiceKey, trigger);
                    UpdateState();
                    MarkFilterDirty();
                });

                if (!expanded) continue;
                var ids = new List<string>(kv.Value ?? new List<string>());
                ids.RemoveAll(s => string.Equals(s, "General", StringComparison.OrdinalIgnoreCase));
                ids.Insert(0, "General");
                SubtitleSystem.PhraseSubtitle.SortNetIdList(ids);

                bool IsLineEnabled(string id) => tf.Allows(id, tf.DefaultAllow ?? vf.DefaultAllow ?? preset.DefaultAllow);

                var rows = new Dictionary<string, Button>(StringComparer.OrdinalIgnoreCase);
                var rowLabels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string key in ids)
                {
                    var entry = SubtitleSystem.PhraseSubtitle.GetEditorText(I18n.CurrentLanguage, voiceKey, trigger, key);
                    string sample = entry.Edited ?? entry.Original?.FirstOrDefault();
                    bool random = key == "General" && entry.Edited == null && entry.Original?.Count > 1;
                    rowLabels[key] = (key == "General" ? Ui("Fallback") : GetNetIdLabel(key)) + (random ? "  ·  " + Ui("Random") + " ×" + entry.Original.Count : "") +
                        (string.IsNullOrWhiteSpace(sample) ? "" : "    " + sample.Replace('\n',' ').Replace('\r',' '));
                }

                Action refreshRows = delegate
                {
                    for (int r = 0; r < ids.Count; r++)
                    {
                        string rid = ids[r];
                        Button btn;
                        if (!rows.TryGetValue(rid, out btn) || btn == null) continue;
                        btn.interactable = !tf.GeneralOnly;
                        StyleToggleButton(btn, IsLineEnabled(rid), rowLabels[rid], false);
                    }
                };

                var generalOnlyBtn = UiWidgets.InstantiateButton(_lineBtnTpl, _lineContent, "", new Vector2(48f, 0f), new Vector2(-6f, 0f), true, 0f);
                StyleToggleButton(generalOnlyBtn, tf.GeneralOnly, I18n.Text("PhraseFilter.GeneralOnly", "仅使用全局默认台词"), false);
                AttachScrollHandlers(generalOnlyBtn.gameObject, _lineScroll);
                generalOnlyBtn.onClick.AddManagedListener(delegate {
                    tf = PhraseFilterManager.GetOrCreateTrigger(PhraseFilterManager.CurrentChannel, voiceKey, trigger);
                    tf.SetGeneralOnly(!tf.GeneralOnly, ids);
                    SyncTriggerToEditScope(voiceKey, trigger, tf);
                    StyleToggleButton(generalOnlyBtn, tf.GeneralOnly, I18n.Text("PhraseFilter.GeneralOnly", "仅使用全局默认台词"), false);
                    refreshRows();
                    MarkFilterDirty();
                });
                AttachTooltip(generalOnlyBtn, delegate {
                    return PhraseFilterManager.GetGlobalLineText(voiceKey, trigger);
                });

                for (int i = 0; i < ids.Count; i++)
                {
                    var id = ids[i];
                    bool enabled = IsLineEnabled(id);

                    var row = UiWidgets.InstantiateButton(_lineBtnTpl, _lineContent, "", new Vector2(64f, 0f), new Vector2(-6f, 0f), true, 0f);
                    StyleToggleButton(row, enabled, rowLabels[id], false);
                    rows[id] = row;
                    AttachScrollHandlers(row.gameObject, _lineScroll);

                    var capturedId = id;
                    row.interactable = !tf.GeneralOnly;
                    row.onClick.AddManagedListener(delegate {
                        tf = PhraseFilterManager.GetOrCreateTrigger(PhraseFilterManager.CurrentChannel, voiceKey, trigger);
                        tf.SetLine(capturedId, !IsLineEnabled(capturedId), ids);
                        SyncTriggerToEditScope(voiceKey, trigger, tf);
                        refreshRows();
                        MarkFilterDirty();
                    });
                    AttachTooltip(row, delegate {
                        return PhraseFilterManager.GetVoiceLineText(voiceKey, trigger, capturedId);
                    });
                }
            }
            if (visible == 0) UiWidgets.AddInfoRow(_lineContent, Ui("NoEvents"), true, MutedText);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_lineContent);
            Canvas.ForceUpdateCanvases();
            Vector2 savedLinePos;
            if (resetScroll) _lineScroll.verticalNormalizedPosition = 1;
            else if (_lineScrollPositions.TryGetValue(GetLineScrollKey(PhraseFilterManager.CurrentChannel, voiceKey), out savedLinePos))
                this.StartCoroutine(RestoreScrollPositionNextFrame(_lineScroll, savedLinePos));
        }

        private Button CreateRightAnchoredButton(RectTransform parent, string name, string label,
            float left, float right, Color color, int fontSize)
        {
            var button = UiWidgets.CreateButton(parent, name, label,
                new Vector2(1f, 0.15f), new Vector2(1f, 0.85f), color, fontSize, true);
            var rt = (RectTransform)button.transform;
            rt.offsetMin = new Vector2(left, 0f);
            rt.offsetMax = new Vector2(right, 0f);
            return button;
        }

        private Button CreateFixedButton(RectTransform parent, string name, string label,
            float left, float right, Color color, int fontSize)
        {
            var button = UiWidgets.CreateButton(parent, name, label,
                new Vector2(0f, 0.15f), new Vector2(0f, 0.85f), color, fontSize, true);
            var rt = (RectTransform)button.transform;
            rt.offsetMin = new Vector2(left, 0f);
            rt.offsetMax = new Vector2(right, 0f);
            return button;
        }

        private Button CreateBottomRightButton(RectTransform parent, string name, string label, float left, float right)
        {
            var button = UiWidgets.CreateButton(parent, name, label,
                new Vector2(1f, 0f), new Vector2(1f, 0f), ButtonNormal, 11, false);
            var rt = (RectTransform)button.transform;
            rt.offsetMin = new Vector2(left, 6f);
            rt.offsetMax = new Vector2(right, 34f);
            return button;
        }

        private InputField CreateSearchInput(RectTransform parent, Vector2 offsetMin, Vector2 offsetMax, string hint = null)
        {
            var rt = UiWidgets.CreateRect(parent, "VoiceSearch",
                new Vector2(0f, 0f), new Vector2(1f, 0f), offsetMin, offsetMax);
            var bg = rt.gameObject.AddComponent<Image>();
            bg.color = new Color(0.08f, 0.08f, 0.08f, 1f);

            var input = rt.gameObject.AddComponent<InputField>();
            input.targetGraphic = bg;
            input.lineType = InputField.LineType.SingleLine;
            input.characterLimit = 80;

            var text = UiWidgets.CreateText(rt, "Text", "", 12, TextAnchor.MiddleLeft,
                new Vector2(8f, 0f), new Vector2(-8f, 0f));
            text.supportRichText = false;
            input.textComponent = text;

            var placeholder = UiWidgets.CreateText(rt, "Placeholder", hint ?? I18n.Text("PhraseFilter.SearchPlaceholder", "搜索角色或声线"), 12, TextAnchor.MiddleLeft,
                new Vector2(8f, 0f), new Vector2(-8f, 0f));
            placeholder.color = MutedText;
            input.placeholder = placeholder;

            var colors = input.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            colors.selectedColor = Color.white;
            input.colors = colors;
            Shell.StyleSearchField(input);
            return input;
        }

        private void SetVoiceListFilter(VoiceListFilter filter)
        {
            if (_voiceListFilter == filter) return;
            _voiceListFilter = filter;
            UpdateVoiceFilterButtons();
            RefreshVoiceList(true, true);
        }

        private void UpdateVoiceFilterButtons()
        {
            Color accent = GetChannelAccent(PhraseFilterManager.CurrentChannel);
            SetButtonBg(_btnFilterAll, _voiceListFilter == VoiceListFilter.All ? accent : ButtonNormal);
            SetButtonBg(_btnFilterEnabled, _voiceListFilter == VoiceListFilter.Enabled ? accent : ButtonNormal);
            SetButtonBg(_btnFilterDisabled, _voiceListFilter == VoiceListFilter.Disabled ? accent : ButtonNormal);
        }

        private void SetAllTriggersExpanded(bool expanded)
        {
            if (string.IsNullOrEmpty(_currentVoiceKey)) return;
            SaveCurrentScrollPositions(PhraseFilterManager.CurrentChannel, _currentVoiceKey);
            var map = PhraseFilterManager.LoadVoiceTriggerNetIds(_currentVoiceKey);
            string query = EventQuery;
            foreach (var kv in map)
            {
                if (!MatchesEvent(EventLabel(kv.Key), query)) continue;
                string key = PhraseFilterManager.CurrentChannel + "|" + _currentVoiceKey + "|" + kv.Key;
                _triggerExpanded[key] = expanded;
            }
            RefreshLinesForVoice(_currentVoiceKey);
        }

        private void SetVoiceEnabledForEditScope(string voiceKey, bool enabled)
        {
            if (_editAllChannels)
            {
                var channels = PhraseFilterManager.Channels;
                for (int i = 0; i < channels.Count; i++)
                    PhraseFilterManager.GetOrCreateVoice(channels[i], voiceKey).Enabled = enabled;
                return;
            }

            PhraseFilterManager.GetOrCreateVoice(PhraseFilterManager.CurrentChannel, voiceKey).Enabled = enabled;
        }

        private void SetTriggerEnabledForEditScope(string voiceKey, string trigger, bool enabled)
        {
            if (_editAllChannels)
            {
                var channels = PhraseFilterManager.Channels;
                for (int i = 0; i < channels.Count; i++)
                    PhraseFilterManager.GetOrCreateTrigger(channels[i], voiceKey, trigger).Enabled = enabled;
                return;
            }

            PhraseFilterManager.GetOrCreateTrigger(PhraseFilterManager.CurrentChannel, voiceKey, trigger).Enabled = enabled;
        }

        // 触发器细项存在互斥和备份状态，联动时按一次完整状态复制，避免三个频道内部状态不一致。
        private void SyncTriggerToEditScope(string voiceKey, string trigger, TriggerFilter source)
        {
            if (!_editAllChannels || source == null) return;
            var channels = PhraseFilterManager.Channels;
            for (int i = 0; i < channels.Count; i++)
            {
                if (string.Equals(channels[i], PhraseFilterManager.CurrentChannel, StringComparison.OrdinalIgnoreCase))
                    continue;

                TriggerFilter target = PhraseFilterManager.GetOrCreateTrigger(channels[i], voiceKey, trigger);
                target.Enabled = source.Enabled;
                target.DefaultAllow = source.DefaultAllow;
                target.GeneralOnly = source.GeneralOnly;
                target.NetIds = CloneToggleMap(source.NetIds);
                target.NetIdsBackup = source.NetIdsBackup == null ? null : CloneToggleMap(source.NetIdsBackup);
            }
        }

        private static Dictionary<string, bool> CloneToggleMap(Dictionary<string, bool> source)
        {
            var result = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            if (source == null) return result;
            foreach (var kv in source) result[kv.Key] = kv.Value;
            return result;
        }

        private void MarkFilterDirty()
        {
            string channel = PhraseFilterManager.CurrentChannel;
            if (_editAllChannels)
            {
                var channels = PhraseFilterManager.Channels;
                for (int i = 0; i < channels.Count; i++)
                    _dirtyChannels.Add(channels[i]);
            }
            else if (!string.IsNullOrEmpty(channel))
            {
                _dirtyChannels.Add(channel);
            }
            _pendingChangeCount++;
            _refreshArmedAt = -999f;
            if (_refreshLabel != null) _refreshLabel.text = I18n.Text("PhraseFilter.Refresh", "刷新");
            UpdateChannelButtonsVisual(channel);
        }

        private void SetTemporaryStatus(string text, float duration)
        {
            _temporaryStatus = text;
            _temporaryStatusUntil = Time.unscaledTime + Mathf.Max(0.1f, duration);
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            if (_statusText == null) return;
            Color accent = GetChannelAccent(PhraseFilterManager.CurrentChannel);
            _statusText.color = accent;
            if (!string.IsNullOrEmpty(_temporaryStatus) && Time.unscaledTime <= _temporaryStatusUntil)
            {
                _statusText.text = _temporaryStatus;
                return;
            }

            string status = string.Format(I18n.Text("PhraseFilter.CurrentEdit", "当前编辑：{0}"),
                GetChannelDisplayName(PhraseFilterManager.CurrentChannel));
            status += _editAllChannels
                ? "  ·  " + I18n.Text("PhraseFilter.StatusAllChannels", "同步三种类型")
                : "  ·  " + I18n.Text("PhraseFilter.StatusCurrentChannel", "仅当前类型");
            if (!string.IsNullOrEmpty(_currentVoiceKey))
                status += "  ·  " + GetVoiceDisplayName(_currentVoiceKey);
            status += _dirtyChannels.Count > 0
                ? "  ·  " + string.Format(I18n.Text("PhraseFilter.StatusUnsaved", "未保存修改 {0} 项"), _pendingChangeCount)
                : "  ·  " + I18n.Text("PhraseFilter.StatusSaved", "已保存");
            _statusText.text = status;
        }

        private void ApplyVoiceButtonVisual(Button button, bool enabled, bool selected)
        {
            if (button == null) return;
            Color color;
            if (selected)
                color = Color.Lerp(VoiceRowSelected, GetChannelAccent(PhraseFilterManager.CurrentChannel), 0.30f);
            else
                color = enabled ? VoiceRowNormal : VoiceRowDisabled;
            SetButtonBg(button, color);
            var label = button.GetComponentInChildren<Text>(true);
            if (label != null) label.color = enabled || selected ? Color.white : MutedText;
        }

        private void StyleToggleButton(Button button, bool enabled, string label, bool emphasize)
        {
            if (button == null) return;
            Color color = enabled ? VoiceRowNormal : VoiceRowDisabled;
            if (emphasize) color = enabled ? new Color(.17f,.25f,.19f,1) : new Color(.27f,.17f,.16f,1);
            SetButtonBg(button, color);
            var text = button.GetComponentInChildren<Text>(true);
            if (text != null)
            {
                text.supportRichText = false;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                if (button.GetComponent<RectMask2D>() == null) button.gameObject.AddComponent<RectMask2D>();
                text.text = (enabled ? Ui("Enabled") : Ui("Disabled")) + "    ·    " + label;
                text.color = enabled ? Color.white : new Color(.91f,.68f,.60f,1);
            }
        }

        private static void SetButtonLabel(Button button, string label)
        {
            if (button == null) return;
            var text = button.GetComponentInChildren<Text>(true);
            if (text != null) text.text = label;
        }

        internal static string GetChannelDisplayName(string channel)
        {
            if (string.Equals(channel, "Danmaku", StringComparison.OrdinalIgnoreCase))
                return I18n.Text("PhraseFilter.Channel.Danmaku", "弹幕");
            if (string.Equals(channel, "World3D", StringComparison.OrdinalIgnoreCase))
                return I18n.Text("PhraseFilter.Channel.World3D", "3D气泡");
            return I18n.Text("PhraseFilter.Channel.Subtitle", "字幕");
        }

        private static Color GetChannelAccent(string channel)
        {
            if (string.Equals(channel, "Danmaku", StringComparison.OrdinalIgnoreCase)) return DanmakuAccent;
            if (string.Equals(channel, "World3D", StringComparison.OrdinalIgnoreCase)) return World3DAccent;
            return SubtitleAccent;
        }

        private void ShowRightEmptyState(string message)
        {
            if (_lineContent == null) return;
            UiWidgets.ClearChildren(_lineContent);
            UiWidgets.AddInfoRow(_lineContent, message, true, MutedText);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_lineContent);
            UpdateTitle();
        }

        private void SaveCurrentScrollPositions(string channel, string voiceKey)
        {
            if (string.IsNullOrEmpty(channel)) return;
            if (_voiceScroll != null && _voiceScroll.content != null)
                _voiceScrollPositions[channel] = _voiceScroll.content.anchoredPosition;
            if (!string.IsNullOrEmpty(voiceKey) && _lineScroll != null && _lineScroll.content != null)
                _lineScrollPositions[GetLineScrollKey(channel, voiceKey)] = _lineScroll.content.anchoredPosition;
        }

        private static string GetLineScrollKey(string channel, string voiceKey)
        {
            return (channel ?? string.Empty) + "|" + (voiceKey ?? string.Empty);
        }

        // ---------- UI helpers ----------

        internal static string GetVoiceDisplayName(string voiceKey)
        {
            if (string.IsNullOrEmpty(voiceKey)) return voiceKey;
            if (string.Equals(voiceKey, PhraseFilterManager.DefaultVoiceKey, StringComparison.OrdinalIgnoreCase))
                return I18n.Text("PhraseFilter.DefaultVoice", "全局默认台词");
            if (s_voiceNameMap.TryGetValue(voiceKey, out var mapped) && !string.IsNullOrEmpty(mapped))
                return mapped + " - " + voiceKey;
            return voiceKey;
        }

        internal static string GetNetIdLabel(string id)
        {
            if (string.Equals(id, "General", StringComparison.OrdinalIgnoreCase))
                return I18n.Text("PhraseFilter.DefaultLine", "默认台词");
            return "NetId: " + id;
        }

        private static readonly Dictionary<string, string> s_voiceNameMap =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "Usec_1", "Michael" },
                { "Usec_2", "Chris" },
                { "Usec_3", "Josh" },
                { "Usec_4", "Brent" },
                { "Usec_5", "Patrick" },
                { "Usec_6", "Charlie" },
                { "Usec_7", "Bob" },
                { "Bear_1", "Alex" },
                { "Bear_2", "Mikhail" },
                { "Bear_3", "Sergei" },
                { "Bear_1_Eng", "Alex" },
                { "Bear_2_Eng", "Sergei" },
                { "Bear_4", "Vitaly" },
            };

        private static readonly Dictionary<string, string> s_triggerNameMap =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "None", "无" },
                { "Mooing", "哞叫" },
                { "Look", "警戒" },
                { "PhraseNone", "无事件" },
                { "OnAgony", "痛苦死亡  (不推荐开启，否则会导致无法正常显示台词)" },
                { "OnGoodWork", "好配合" },
                { "OnEnemyGrenade", "敌方手雷" },
                { "OnFirstContact", "首次遇敌" },
                { "OnLostVisual", "敌人消失" },
                { "OnFriendlyDown", "队友阵亡" },
                { "OnBeingHurt", "受伤疼叫  (不推荐开启，否则会导致无法正常显示台词)" },
                { "OnBeingHurtDissapoinment", "受伤状态" },
                { "OnEnemyConversation", "发现敌人" },
                { "OnEnemyDown", "击毙敌人" },
                { "OnEnemyShot", "命中敌人" },
                { "OnOutOfAmmo", "缺少弹药" },
                { "OnRepeatedContact", "再次遇敌" },
                { "OnGrenade", "投掷手雷" },
                { "OnWeaponReload", "装填弹药" },
                { "OnWeaponJammed", "武器卡壳" },
                { "OnWeaponMisfired", "武器失火" },
                { "OnCough", "咳嗽" },
                { "OnTearGasCough", "催泪瓦斯引起的咳嗽" },
                { "Frozen", "受冻" },
                { "OnDeath", "濒死留言" },
                { "OnFight", "激情对喷" },
                { "OnMutter", "自言自语" },
                { "OnBreath", "呼吸声   (不推荐开启，否则会导致无法正常显示台词)" },
                { "CoverMe", "掩护我" },
                { "FollowMe", "跟随我" },
                { "GetBack", "撤退" },
                { "GoForward", "向前走" },
                { "Gogogo", "冲锋" },
                { "Attention", "警戒" },
                { "HoldPosition", "原地驻守" },
                { "GoLoot", "去搜刮" },
                { "Stop", "停下" },
                { "LocateHostiles", "定位敌人" },
                { "OnSwitchToMeleeWeapon", "切换至近战" },
                { "Silence", "保持安静" },
                { "OnYourOwn", "各自行动" },
                { "Fire", "开火" },
                { "HoldFire", "停火" },
                { "Suppress", "压制" },
                { "Spreadout", "分散" },
                { "GetInCover", "寻找掩体" },
                { "KnifesOnly", "只用刀" },
                { "Regroup", "集合" },
                { "HandBroken", "断手" },
                { "LegBroken", "断腿" },
                { "Bleeding", "流血状态" },
                { "Dehydrated", "脱水状态" },
                { "Exhausted", "饥饿状态" },
                { "HurtLight", "轻微受伤" },
                { "HurtMedium", "中度受伤" },
                { "HurtHeavy", "严重受伤" },
                { "HurtNearDeath", "接近死亡" },
                { "StartHeal", "开始治疗" },
                { "DontKnow", "不知道" },
                { "Clear", "区域安全" },
                { "Going", "离开" },
                { "Covering", "掩护" },
                { "BadWork", "烂配合" },
                { "Negative", "拒绝" },
                { "Ready", "准备" },
                { "OnPosition", "已就位" },
                { "OnLoot", "在搜刮" },
                { "GoodWork", "好配合" },
                { "Roger", "收到" },
                { "Repeat", "请求重复" },
                { "Toxic", "垃圾话" },
                { "Greetings", "问好" },
                { "Warning", "警告" },
                { "Mine", "拌雷" },
                { "LeftFlank", "左侧" },
                { "Scav", "对话Scav" },
                { "SniperPhrase", "狙击手" },
                { "RightFlank", "右侧" },
                { "InTheFront", "前方" },
                { "OnSix", "后方" },
                { "UnderFire", "被压制" },
                { "EnemyDown", "敌人击毙" },
                { "ScavDown", "Scav击毙" },
                { "LostVisual", "敌人消失" },
                { "EnemyHit", "命中敌人" },
                { "KnifeKill", "近战击杀" },
                { "NoisePhrase", "保持安静" },
                { "LowKarmaAttack", "低业力攻击" },
                { "Provocation", "挑衅" },
                { "FriendlyFire", "友伤" },
                { "Rat", "叛徒" },
                { "Down", "击毙" },
                { "Hit", "命中" },
                { "NeedFrag", "需要手雷" },
                { "NeedSniper", "需要狙击掩护" },
                { "NeedAmmo", "需要弹药" },
                { "NeedHelp", "需要帮助" },
                { "NeedWeapon", "需要武器" },
                { "NeedMedkit", "需要医疗" },
                { "ExitLocated", "找到撤离点" },
                { "LootKey", "搜刮到钥匙" },
                { "LockedDoor", "门上锁" },
                { "LootBody", "搜刮尸体" },
                { "LootContainer", "搜刮容器" },
                { "LootGeneric", "正常搜刮" },
                { "LootMoney", "搜刮货币" },
                { "LootWeapon", "搜刮武器" },
                { "Cooperation", "请求合作" },
                { "LootNothing", "搜刮无果" },
                { "WeaponBroken", "武器破损" },
                { "OpenDoor", "打开门" },
                { "CheckHim", "搜身检查" },
                { "MumblePhrase", "含糊低语" }
            };

        internal static string FormatTriggerLabel(string trigger)
        {
            if (string.IsNullOrEmpty(trigger)) return trigger;
            if (s_triggerNameMap.TryGetValue(trigger, out var mapped) && !string.IsNullOrEmpty(mapped))
                return trigger + " - " + I18n.Text("PhraseFilter.Trigger." + trigger, mapped);
            return trigger;
        }

        private void CreateTooltip(Transform parent)
        {
            _tooltipGo = new GameObject("Tooltip");
            _tooltipGo.transform.SetParent(parent, false);
            _tooltipRt = _tooltipGo.AddComponent<RectTransform>();
            _tooltipRt.anchorMin = Vector2.zero;
            _tooltipRt.anchorMax = Vector2.zero;
            _tooltipRt.pivot = new Vector2(0f, 1f);
            _tooltipRt.sizeDelta = new Vector2(TooltipMaxWidth, 100f);

            var bg = _tooltipGo.AddComponent<Image>();
            bg.color = new Color(0f, 0f, 0f, 0.92f);
            bg.raycastTarget = false;

            var textGo = new GameObject("Text");
            textGo.transform.SetParent(_tooltipGo.transform, false);
            _tooltipText = textGo.AddComponent<Text>();
            _tooltipText.font = UiWidgets.DefaultFont;
            _tooltipText.fontSize = 14;
            _tooltipText.color = Color.white;
            _tooltipText.alignment = TextAnchor.UpperLeft;
            _tooltipText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _tooltipText.verticalOverflow = VerticalWrapMode.Overflow;
            _tooltipText.raycastTarget = false;

            var textRt = _tooltipText.rectTransform;
            textRt.anchorMin = new Vector2(0f, 0f);
            textRt.anchorMax = new Vector2(1f, 1f);
            textRt.offsetMin = new Vector2(8f, 6f);
            textRt.offsetMax = new Vector2(-8f, -6f);

            _tooltipGo.SetActive(false);
        }

        private void AttachTooltip(Button btn, System.Func<string> textProvider)
        {
            if (btn == null || textProvider == null) return;
            var trigger = btn.gameObject.GetComponent<EventTrigger>();
            if (trigger == null) trigger = btn.gameObject.AddComponent<EventTrigger>();

            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddManagedListener(delegate { ShowTooltip(textProvider()); });
            trigger.triggers.Add(enter);

            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddManagedListener(delegate { HideTooltip(); });
            trigger.triggers.Add(exit);
        }

        private static void AttachScrollHandlers(GameObject go, ScrollRect scroll)
        {
            if (go == null || scroll == null) return;
            var trigger = go.GetComponent<EventTrigger>();
            if (trigger == null) trigger = go.AddComponent<EventTrigger>();

            AddScrollEvent(trigger, EventTriggerType.BeginDrag, delegate(BaseEventData d) {
                var ped = d as PointerEventData;
                if (ped != null) scroll.OnBeginDrag(ped);
            });
            AddScrollEvent(trigger, EventTriggerType.Drag, delegate(BaseEventData d) {
                var ped = d as PointerEventData;
                if (ped != null) scroll.OnDrag(ped);
            });
            AddScrollEvent(trigger, EventTriggerType.EndDrag, delegate(BaseEventData d) {
                var ped = d as PointerEventData;
                if (ped != null) scroll.OnEndDrag(ped);
            });
            AddScrollEvent(trigger, EventTriggerType.Scroll, delegate(BaseEventData d) {
                var ped = d as PointerEventData;
                if (ped != null) scroll.OnScroll(ped);
            });
        }

        private static void AddScrollEvent(EventTrigger trigger, EventTriggerType type, System.Action<BaseEventData> handler)
        {
            if (trigger == null || handler == null) return;
            var entry = new EventTrigger.Entry { eventID = type };
            entry.callback.AddManagedListener(data => handler(data));
            trigger.triggers.Add(entry);
        }

        private IEnumerator RestoreScrollPositionNextFrame(ScrollRect scroll, Vector2 prevContentPos)
        {
            yield return null;
            if (scroll == null || scroll.content == null) yield break;
            Canvas.ForceUpdateCanvases();
            scroll.StopMovement();
            scroll.content.anchoredPosition = ClampContentPosition(scroll, prevContentPos);
        }

        private static Vector2 ClampContentPosition(ScrollRect scroll, Vector2 pos)
        {
            if (scroll == null || scroll.content == null || scroll.viewport == null)
                return pos;

            float contentHeight = scroll.content.rect.height;
            float viewHeight = scroll.viewport.rect.height;
            float maxY = Mathf.Max(0f, contentHeight - viewHeight);
            float y = Mathf.Clamp(pos.y, 0f, maxY);
            return new Vector2(pos.x, y);
        }

        private void ShowTooltip(string text)
        {
            if (_tooltipGo == null || _tooltipText == null || _tooltipRt == null) return;
            string display = string.IsNullOrEmpty(text) ? I18n.Text("PhraseFilter.TooltipEmpty", "（空）") : text;
            _tooltipText.text = display;

            var widthSettings = _tooltipText.GetGenerationSettings(new Vector2(TooltipMaxWidth, 0f));
            float preferredWidth = _tooltipText.cachedTextGeneratorForLayout.GetPreferredWidth(display, widthSettings) /
                _tooltipText.pixelsPerUnit;
            float textWidth = Mathf.Min(Mathf.Ceil(preferredWidth), TooltipMaxWidth);
            var heightSettings = _tooltipText.GetGenerationSettings(new Vector2(textWidth, 0f));
            float preferredHeight = _tooltipText.cachedTextGeneratorForLayout.GetPreferredHeight(display, heightSettings) /
                _tooltipText.pixelsPerUnit;
            _tooltipRt.sizeDelta = new Vector2(textWidth + 16f, Mathf.Clamp(Mathf.Ceil(preferredHeight) + 12f, 40f, 360f));
            _tooltipGo.SetActive(true);
            UpdateTooltipPosition();
        }

        private void HideTooltip()
        {
            if (_tooltipGo != null) _tooltipGo.SetActive(false);
        }

        private void UpdateTooltipPosition()
        {
            if (_tooltipRt == null || _canvas == null) return;
            float scale = _canvas.scaleFactor <= 0f ? 1f : _canvas.scaleFactor;
            Vector2 mouse = (Vector2)Input.mousePosition / scale;
            Vector2 size = _tooltipRt.sizeDelta;
            float screenWidth = Screen.width / scale;
            float screenHeight = Screen.height / scale;

            float x = mouse.x + TooltipOffset.x;
            float y = mouse.y + TooltipOffset.y;
            if (x + size.x > screenWidth - 4f)
                x = mouse.x - TooltipOffset.x - size.x;
            if (y - size.y < 4f)
                y = mouse.y - TooltipOffset.y + size.y;

            x = Mathf.Clamp(x, 4f, Mathf.Max(4f, screenWidth - size.x - 4f));
            y = Mathf.Clamp(y, size.y + 4f, Mathf.Max(size.y + 4f, screenHeight - 4f));
            _tooltipRt.anchoredPosition = new Vector2(x, y);
        }
    }
}









