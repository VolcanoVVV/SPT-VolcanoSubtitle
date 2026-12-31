#if GAME_IL2CPP
using BepInEx.Unity.IL2CPP.Utils;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
#endif
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using Comfort.Common;
using EFT;
using BepInEx.Logging;
using Subtitle.Config;
using Subtitle.Utils;
#if GAME_4_1
using SpeakerClass = EFT.BaseSpeaker;
#else
using SpeakerClass = PhraseSpeakerClass;
#endif

namespace Subtitle.DebugTools
{
    public partial class DebugPhrasePanel : MonoBehaviour
    {
#if GAME_IL2CPP
        public DebugPhrasePanel(System.IntPtr pointer) : base(pointer) { }
#endif
        private static DebugPhrasePanel s_Instance;
        private static readonly ManualLogSource s_Log =
        BepInEx.Logging.Logger.CreateLogSource("Subtitle.PhraseDebug");

        // UI 根
        private Canvas _canvas;
        private RectTransform _root;
        private GameObject _panelBg;
        private Button _currentSpeakerBtn;

        // 左侧：VoiceKey 列表
        private ScrollRect _voiceScroll;
        private RectTransform _voiceContent;
        private Button _voiceBtnTpl;

        // 右侧：Trigger/NetId 列表
        private ScrollRect _clipScroll;
        private RectTransform _clipContent;
        private Button _clipBtnTpl;

        // 顶部：标题/关闭/刷新
        private Text _title;
        private Button _btnExport;
        private Button _btnStop;
        private Button _btnClose;
        private Button _btnRefresh;
        private Text _hint;

        // 播放（2D）
        private AudioSource _src2D;
        private AudioSource _exportSource;
        private AudioPcmCapture _exportCapture;

        // 当前所选 voiceKey
        private string _currentVoiceKey;
        private SpeakerClass _currentSpeaker;
        private Coroutine _exportRoutine;
        private bool _exportCancelRequested;

        void Awake()
        {
            // ★ 若未开启调试，直接自毁，省内存与 UI 构建
            if (Subtitle.Config.Settings.EnableDebugTools == null ||
                !Subtitle.Config.Settings.EnableDebugTools.Value)
            {
                Destroy(this.gameObject);
                return;
            }

            try
            {
                BuildUI();
                OverlaySafety.Voice.Bind(_canvas, _panelBg, _debugPanelGroup);
                s_Instance = this;
            }
            catch (Exception error)
            {
                if (_canvas != null) _canvas.gameObject.SetActive(false);
                OverlaySafety.Failure("debug build", error);
            }
        }

        void OnDestroy()
        {
            OverlaySafety.Voice.Detach(_canvas);
            if (s_Instance == this) s_Instance = null;
        }

        public static void RefreshLocalization()
        {
            if (s_Instance == null) return;
            s_Instance.RefreshLocalizationInstance();
            if (s_Instance._panelBg != null && s_Instance._panelBg.activeSelf)
                s_Instance.RefreshVoiceKeys();
        }

        public void ToggleVisible()
        {
            // ★ 若未开启调试，直接无效
            if (Subtitle.Config.Settings.EnableDebugTools == null ||
                !Subtitle.Config.Settings.EnableDebugTools.Value)
                return;

            if (!IsDebugVisible) Show();
            else if (_observingRaid) EndRaidObservation();
            else Hide();
        }

        private void Hide()
        {
            OverlaySafety.Voice.Hide();
            Suspend();
        }

        internal static void Suspend()
        {
            if (s_Instance != null) s_Instance.ResetObservation();
        }

        private void ResetObservation()
        {
            _observingRaid = false;
            _observingAltHeld = false;
            _previousBotHint = null;
        }

        // ===== UI 构建 =====

        private void BuildUI()
        {
            // Canvas
            var goCanvas = new GameObject("PhraseCanvas");
            goCanvas.SetActive(false);
            goCanvas.transform.SetParent(this.transform, false);
            _canvas = goCanvas.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 5000;
            goCanvas.AddComponent<CanvasScaler>();
            goCanvas.AddComponent<GraphicRaycaster>();

            // 半透明背景
            _panelBg = new GameObject("PanelBg");
            _panelBg.transform.SetParent(goCanvas.transform, false);
            var bgRT = _panelBg.AddComponent<RectTransform>();
            bgRT.anchorMin = new Vector2(0f, 0f);
            bgRT.anchorMax = new Vector2(1f, 1f);
            bgRT.offsetMin = new Vector2(0f, 0f);
            bgRT.offsetMax = new Vector2(0f, 0f);
            _debugBackdrop = _panelBg.AddComponent<Image>();
            _debugBackdrop.color = new Color(0f, 0f, 0f, 0.4f);

            // 主面板
            var panel = new GameObject("Panel");
            panel.transform.SetParent(_panelBg.transform, false);
            _root = panel.AddComponent<RectTransform>();
            ApplyWindowBounds();
            var imgPanel = panel.AddComponent<Image>();
            imgPanel.color = new Color(0.1f, 0.1f, 0.1f, 0.9f);
            _debugPanelGroup = panel.AddComponent<CanvasGroup>();

            // 顶部栏
            var top = UiWidgets.CreateRect(panel.transform, "TopBar", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(8f, -48f), new Vector2(-8f, -8f));
            var topImg = top.gameObject.AddComponent<Image>();
            topImg.color = new Color(0.15f, 0.15f, 0.15f, 1f);

            _title = UiWidgets.CreateText(top, "Title", I18n.Text("Debug.Title", "Phrase Debug (2D)"), 18, TextAnchor.MiddleLeft, new Vector2(8f, 4f), new Vector2(-8f, -4f));
            var titleRT = _title.rectTransform;
            titleRT.anchorMin = new Vector2(0f, 0f);
            titleRT.anchorMax = new Vector2(0.45f, 1f);
            titleRT.offsetMin = new Vector2(10f, 0f);
            titleRT.offsetMax = new Vector2(-10f, 0f);

            _btnExport = UiWidgets.CreateButton(top, "ExportVoice", I18n.Text("Debug.ExportVoice", "导出声线"), new Vector2(0.46f, 0.1f), new Vector2(0.60f, 0.9f), new Color(0.25f, 0.25f, 0.25f, 1f), 14, false);
            _btnExport.interactable = false;
            _btnExport.onClick.AddManagedListener(ExportSelectedVoice);

            _btnStop = UiWidgets.CreateButton(top, "Stop", I18n.Text("Debug.StopPlayback", "停止播放"), new Vector2(0.61f, 0.1f), new Vector2(0.72f, 0.9f), new Color(0.25f, 0.25f, 0.25f, 1f), 13, false);
            _btnStop.onClick.AddManagedListener(delegate { if (_src2D != null) _src2D.Stop(); });

            _btnRefresh = UiWidgets.CreateButton(top, "Refresh", I18n.Text("BtnRefresh", "刷新"), new Vector2(0.73f, 0.1f), new Vector2(0.84f, 0.9f), new Color(0.25f, 0.25f, 0.25f, 1f), 14, false);
            _btnRefresh.onClick.AddManagedListener(RefreshVoiceKeys);

            _btnClose = UiWidgets.CreateButton(top, "Close", I18n.Text("Close", "关闭"), new Vector2(0.85f, 0.1f), new Vector2(0.97f, 0.9f), new Color(0.25f, 0.25f, 0.25f, 1f), 14, false);
            _btnClose.onClick.AddManagedListener(Hide);
            BuildBotViewingControls(top);

            // 底部提示
            var bottom = UiWidgets.CreateRect(panel.transform, "BottomBar", Vector2.zero, new Vector2(1f, 0f), new Vector2(8f, 8f), new Vector2(-26f, 40f));
            var bottomImg = bottom.gameObject.AddComponent<Image>();
            bottomImg.color = new Color(0.15f, 0.15f, 0.15f, 1f);
            _hint = UiWidgets.CreateText(bottom, "Hint", I18n.Text("Debug.Hint", "选择一个 VoiceKey（跨声线） → 右侧选择 trigger/netId → 点击播放"), 14, TextAnchor.MiddleLeft, new Vector2(8f, 4f), new Vector2(-8f, -4f));
            _hint.rectTransform.offsetMin = new Vector2(10f, 0f);
            BuildBotPlaybackControls(bottom);

            // 左：VoiceKey 列表
            var left = UiWidgets.CreateRect(panel.transform, "Left", Vector2.zero, new Vector2(.35f, 1f), new Vector2(8f, 48f), new Vector2(-8f, -56f));
            var leftImg = left.gameObject.AddComponent<Image>();
            leftImg.color = new Color(0.12f, 0.12f, 0.12f, 1f);

            UiWidgets.MakeScrollWithContent(left, out _voiceScroll, out _voiceContent, false);
            _voiceBtnTpl = UiWidgets.CreateFlatButtonTemplate(this.transform, "VoiceBtnTpl", 28f, new Color(0.2f, 0.2f, 0.2f, 1f), true,
                new Color(0.3f, 0.3f, 0.3f, 1f), new Color(0.1f, 0.1f, 0.1f, 1f), 14, "Button", new Vector2(8f, 4f), new Vector2(-8f, -4f), false);

            // 右：Trigger/NetId 列表
            var right = UiWidgets.CreateRect(panel.transform, "Right", new Vector2(.35f, 0f), Vector2.one, new Vector2(8f, 48f), new Vector2(-8f, -56f));
            var rightImg = right.gameObject.AddComponent<Image>();
            rightImg.color = new Color(0.12f, 0.12f, 0.12f, 1f);

            UiWidgets.MakeScrollWithContent(right, out _clipScroll, out _clipContent, false);
            _clipBtnTpl = UiWidgets.CreateFlatButtonTemplate(this.transform, "ClipBtnTpl", 28f, new Color(0.2f, 0.2f, 0.2f, 1f), true,
                new Color(0.3f, 0.3f, 0.3f, 1f), new Color(0.1f, 0.1f, 0.1f, 1f), 14, "Button", new Vector2(8f, 4f), new Vector2(-8f, -4f), false);

            BuildWindowDragControls();

            // 播放器（2D）
            _src2D = this.gameObject.AddComponent<AudioSource>();
            _src2D.spatialBlend = 0f; // 强制 2D
            _src2D.playOnAwake = false;
            _src2D.loop = false;
            _src2D.volume = 1f;

            // 流式 AudioClip 无法调用 GetData；单独建立静音的实时捕获链作为导出兜底。
            // AudioPcmCapture 在音频线程中复制 PCM 后将输出清零，因此不会把几百条
            // 导出语音实际播放给用户听。
            var exportAudio = new GameObject("VoiceExportAudioCapture");
            exportAudio.transform.SetParent(this.transform, false);
            _exportSource = exportAudio.AddComponent<AudioSource>();
            _exportSource.spatialBlend = 0f;
            _exportSource.playOnAwake = false;
            _exportSource.loop = false;
            _exportSource.volume = 1f;
            _exportSource.ignoreListenerPause = true;
            // 保持默认的 DSP 路径，让 OnAudioFilterRead 拿到解码后的样本。
            _exportCapture = exportAudio.AddComponent<AudioPcmCapture>();
        }

        public void Show()
        {
            if (s_Instance != this || _panelBg == null || Settings.EnableDebugTools?.Value != true) return;
            SettingsUI.SettingsWindow.CloseIfOpen();
            if (_observingRaid)
            {
                EndRaidObservation();
                return;
            }

            try
            {
                OverlaySafety.Voice.Show();
                RefreshLocalizationInstance();
                RefreshVoiceKeys();
            }
            catch (Exception error)
            {
                Hide();
                OverlaySafety.Failure("debug open", error);
            }
        }

        private void RefreshLocalizationInstance()
        {
            if (_title != null)
                _title.text = string.IsNullOrEmpty(_currentVoiceKey)
                    ? I18n.Text("Debug.Title", "Phrase Debug (2D)")
                    : I18n.Text("Debug.Title", "Phrase Debug (2D)") + "  -  " + _currentVoiceKey;
            SetButtonText(_btnRefresh, I18n.Text("BtnRefresh", "刷新"));
            SetButtonText(_btnExport, _exportRoutine != null
                ? I18n.Text("Debug.CancelExport", "取消导出")
                : I18n.Text("Debug.ExportVoice", "导出声线"));
            SetButtonText(_btnStop, I18n.Text("Debug.StopPlayback", "停止播放"));
            SetButtonText(_btnClose, I18n.Text("Close", "关闭"));
            RefreshBotPlaybackControls();
            if (_hint != null)
                _hint.text = I18n.Text("Debug.Hint", "选择一个 VoiceKey（跨声线） → 右侧选择 trigger/netId → 点击播放");
            ApplyBotViewingLayout();
        }

        private static void SetButtonText(Button button, string text)
        {
            if (button == null) return;
            var label = button.GetComponentInChildren<Text>(true);
            if (label != null) label.text = text;
        }

        // ===== 数据刷新 =====

        private void RefreshVoiceKeys()
        {
            if (_botMode)
            {
                RefreshBotTargets();
                return;
            }

            _currentSpeakerBtn = null;
            UiWidgets.ClearChildren(_voiceContent);
            UiWidgets.ClearChildren(_clipContent);
            _currentVoiceKey = null;
            _currentSpeaker = null;
            if (_btnExport != null) _btnExport.interactable = true; // 导出期间按钮改作“取消”

            var ps = FindPhraseSounds();
            if (ps != null && ps.Voices != null && ps.Voices.Length > 0)
            {
                // 有 PhraseSounds → 按 VoiceKey 列表
                int count = 0;
                for (int i = 0; i < ps.Voices.Length; i++)
                {
                    var v = ps.Voices[i];
                    if (v == null) continue;
                    string name = GetVoiceName(v);
                    if (string.IsNullOrEmpty(name)) continue;
                    count++;

                    var btn = UiWidgets.InstantiateButton(_voiceBtnTpl, _voiceContent, name, new Vector2(8f, 2f), new Vector2(-8f, -2f), false, 28f);
                    var capturedName = name;
                    btn.onClick.AddManagedListener(delegate { OnSelectVoiceKey(capturedName); });
                }
                if (count == 0) UiWidgets.AddInfoRow(_voiceContent, I18n.Text("Debug.EmptyVoices", "PhraseSounds.Voices 为空。"), false, new Color(0.9f, 0.9f, 0.9f, 1f));
                UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(_voiceContent);
                return;
            }

            // —— 没有 PhraseSounds：退回“Speaker 模式” —— //
            AddHeaderRow(_voiceContent, I18n.Text("Debug.SceneSpeakers", "当前场景说话者（Speaker）"));

            int sc = 0;
            SpeakerClass first = null;

            foreach (var sp in GetAllSpeakers())
            {
                var ip = GetSpeakerOwner(sp);
                // ★ 优先：直接从 Speaker 拿 voiceKey（更稳）
                string vk = GetSpeakerVoiceKey(sp);

                string displayName = GetDisplayName(ip, SpeakerIdentity.Read(ip, ip?.IsYourPlayer == true));
                string label;
                if (ip != null)
                {
                    label = string.IsNullOrEmpty(vk) ? displayName : displayName + "  [" + vk + "]";
                }
                else
                {
                    int speakerId = GetSpeakerId(sp);
                    string fallback = speakerId == int.MinValue ? "Speaker" : "Speaker #" + speakerId;
                    label = string.IsNullOrEmpty(vk) ? fallback : fallback + "  [" + vk + "]";
                }

                var btn = UiWidgets.InstantiateButton(_voiceBtnTpl, _voiceContent, label, new Vector2(8f, 2f), new Vector2(-8f, -2f), false, 28f);
                var capturedSpeaker = sp;
                var capturedVoiceKey = vk;
                var capturedLabel = label;
                btn.onClick.AddManagedListener(delegate {
                    if (_currentSpeakerBtn != null) _currentSpeakerBtn.targetGraphic.color = new Color(0.2f, 0.2f, 0.2f, 1f);
                    _currentSpeakerBtn = btn;
                    _currentSpeakerBtn.targetGraphic.color = new Color(0.35f, 0.35f, 0.35f, 1f);

                    OnSelectSpeaker(capturedSpeaker, capturedVoiceKey, capturedLabel);
                });

                if (first == null) first = sp;
                sc++;
            }

            if (sc == 0)
            {
                UiWidgets.AddInfoRow(_voiceContent, I18n.Text("Debug.NoSpeakers", "未找到 PhraseSounds；且当前没有可用的 Speaker。请进入藏身处/离线局。"), false, new Color(0.9f, 0.9f, 0.9f, 1f));
            }
            else
            {
                UiWidgets.AddInfoRow(_voiceContent, string.Format(I18n.Text("Debug.SpeakerCount", "发现 Speaker 数量: {0}"), sc), false, new Color(0.9f, 0.9f, 0.9f, 1f));
                if (first != null) RefreshClipsForSpeaker(first);
                UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(_voiceContent);
            }
        }

        private static IPlayer GetSpeakerOwner(SpeakerClass speaker) =>
            SpeakerIndex.ResolveSpeaker(speaker, Singleton<GameWorld>.Instance);

        private static string GetSpeakerVoiceKey(SpeakerClass speaker) => speaker?.PlayerVoice;

        private static string GetDisplayName(IPlayer player, SpeakerIdentity identity)
        {
            if (player == null) return I18n.Text("Speaker.Generic", "说话者");
            var name = player.Profile?.Nickname;
            if (!identity.IsAi) return string.IsNullOrEmpty(name) ? I18n.Text("Speaker.Player", "玩家") : name;
            var role = identity.AiLabel;
            return string.IsNullOrEmpty(name) ? role : name + " · " + role;
        }

        private static SpeakerClass GetPlayerSpeakerObject(IPlayer player) => SpeakerIndex.AsPlayer(player)?.Speaker;

        private static int GetSpeakerId(SpeakerClass speaker) => speaker?.Id ?? int.MinValue;

        private void RefreshClipsForSpeaker(SpeakerClass speaker)
        {
            UiWidgets.ClearChildren(_clipContent);
            if (speaker == null)
            {
                UiWidgets.AddInfoRow(_clipContent, I18n.Text("Debug.InvalidSpeaker", "无效的 Speaker。"), false, new Color(0.9f, 0.9f, 0.9f, 1f));
                return;
            }

            var map = GetTriggerBankMap(speaker);
            if (map == null)
            {
                UiWidgets.AddInfoRow(_clipContent, I18n.Text("Debug.NoSpeakerMap", "未能读取该 Speaker 的短句映射。"), false, new Color(0.9f, 0.9f, 0.9f, 1f));
                return;
            }

            foreach (System.Collections.DictionaryEntry de in map)
            {
                if (de.Key == null || de.Value == null) continue;
                string trigger = de.Key.ToString();
                var bank = de.Value;

                var groupRT = CreateClipGroup(trigger);

                // Clips
                var clips = GetClipsFromBank(bank);
                int count = 0;

                if (clips != null)
                {
                    foreach (var tagged in clips)
                    {
                        if (tagged == null) continue;

                        var ac = GetAudioClipFromTagged(tagged);

                        // 先拿 AudioClip，再算时长兜底
                        int? netId = GetNetIdRobust(tagged);
                        float? lenSec = GetLengthSecRobust(tagged, ac);

                        string nidStr = netId.HasValue ? netId.Value.ToString() : "?";
                        string lenStr = lenSec.HasValue ? lenSec.Value.ToString("F2") : "?";

                        var row = UiWidgets.InstantiateButton(_clipBtnTpl, groupRT,
                            "#" + nidStr + "   (" + lenStr + "s)", new Vector2(28f, 2f), new Vector2(-8f, -2f), false, 28f);
                        SettingsUI.SettingsWindow.UseButtonIcon(row, ac != null ? "play" : "alert", size: 15);

                        // 没有 AudioClip 的行置灰 & 不可点
                        if (ac == null)
                        {
                            row.interactable = false;
                            var g = row.targetGraphic as Graphic;
                            if (g != null) g.color = new Color(0.12f, 0.12f, 0.12f, 1f);
                        }
                        else
                        {
                            var clipToPlay = ac;
row.onClick.AddManagedListener(delegate {
    if (_src2D != null && clipToPlay != null)
    {
        _src2D.PlayOneShot(clipToPlay);

        // 组合更详细的日志
        var owner = GetSpeakerOwner(speaker);
        string voiceKey = GetSpeakerVoiceKey(speaker);
        if (string.IsNullOrEmpty(voiceKey)) voiceKey = "?";
        var identity = SpeakerIdentity.Read(owner, owner?.IsYourPlayer == true);
        string aiType = identity.Role;
        string nameForLog = GetDisplayName(owner, identity);
        string bankName = (bank as TagBank)?.name ?? trigger;

        // 输出到 BepInEx 控制台
        try
        {
            s_Log.LogInfo(
                "[PhraseDbg] voiceKey=" + voiceKey +
                " trigger=" + trigger +
                " netId=" + nidStr +
                " len=" + lenStr + "s " +
                " bank=" + bankName +
                " aiType=" + aiType +
                " name=" + nameForLog
            );
        }
        catch (System.Exception e)
        {
            s_Log.LogWarning("[PhraseDbg] log failed: " + e);
        }
    }
});
                        }
                        count++;
                    }
                }

                if (count == 0)
                {
                    var empty = UiWidgets.InstantiateButton(_clipBtnTpl, groupRT, I18n.Text("Debug.NoClipsForTrigger", "（此 Trigger 下未找到剪辑）"), new Vector2(8f, 2f), new Vector2(-8f, -2f), false, 28f);
                    empty.interactable = false;
                    var g = empty.targetGraphic as Graphic;
                    if (g != null) g.color = new Color(0.12f, 0.12f, 0.12f, 1f);
                }

                // 初始状态：收起（只显示 header）
                for (int i = 1; i < groupRT.childCount; i++) groupRT.GetChild(i).gameObject.SetActive(false);
            }
        }

        private RectTransform CreateClipGroup(string trigger)
        {
            // 组容器
            var group = new GameObject("Group_" + trigger);
            group.transform.SetParent(_clipContent, false);
            var groupRT = group.AddComponent<RectTransform>();
            var groupLayout = group.AddComponent<VerticalLayoutGroup>();
            groupLayout.childForceExpandHeight = false;
            groupLayout.childControlHeight = true;
            groupLayout.spacing = 2f;

            // Header（可折叠）
            var headerBtn = UiWidgets.InstantiateButton(_clipBtnTpl, groupRT, trigger, new Vector2(8f, 2f), new Vector2(-8f, -2f), false, 28f);
            var chevron = SettingsUI.SettingsWindow.UseButtonIcon(headerBtn, "chevron-right", size: 17);
            headerBtn.onClick.AddManagedListener(delegate {
                // 切换子项显隐
                bool anyActive = false;
                for (int i = 1; i < groupRT.childCount; i++)
                    if (groupRT.GetChild(i).gameObject.activeSelf) { anyActive = true; break; }
                bool newActive = !anyActive;
                for (int i = 1; i < groupRT.childCount; i++)
                    groupRT.GetChild(i).gameObject.SetActive(newActive);

                chevron.localRotation = Quaternion.Euler(0f, 0f, newActive ? -90f : 0f);
            });
            return groupRT;
        }

        private void OnSelectVoiceKey(string voiceKey)
        {
            _currentVoiceKey = voiceKey;
            _currentSpeaker = null;
            _title.text = I18n.Text("Debug.Title", "Phrase Debug (2D)") + "  -  " + voiceKey;
            if (_btnExport != null && _exportRoutine == null) _btnExport.interactable = true;
            RefreshClipsForVoice(voiceKey);
        }

        private void OnSelectSpeaker(SpeakerClass speaker, string voiceKey, string label)
        {
            _currentSpeaker = speaker;
            _currentVoiceKey = voiceKey;
            if (string.IsNullOrEmpty(_currentVoiceKey))
            {
                int speakerId = GetSpeakerId(speaker);
                _currentVoiceKey = speakerId == int.MinValue ? "Speaker" : "Speaker_" + speakerId;
            }

            _title.text = I18n.Text("Debug.Title", "Phrase Debug (2D)") + "  -  " + label;
            if (_btnExport != null && _exportRoutine == null) _btnExport.interactable = speaker != null;
            RefreshClipsForSpeaker(speaker);
        }

        private sealed class VoiceExportItem
        {
            public AudioClip Clip;
            public string Trigger;
            public int NetId;
            public string FilePath;
        }

#if GAME_IL2CPP
        internal static void RegisterAudioCaptureComponent()
        {
            Il2CppInterop.Runtime.Injection.ClassInjector.RegisterTypeInIl2Cpp<AudioPcmCapture>();
        }
#endif

        private sealed class AudioPcmCapture : MonoBehaviour
        {
#if GAME_IL2CPP
            public AudioPcmCapture(IntPtr pointer) : base(pointer) { }
#endif
            private readonly object _sync = new object();
            private List<float> _samples = new List<float>();
            private bool _recording;
            private int _channels;

            public void Begin(int expectedSampleCount)
            {
                lock (_sync)
                {
                    _samples = new List<float>(Math.Max(1024, expectedSampleCount));
                    _channels = 0;
                    _recording = true;
                }
            }

            public float[] End(out int channels)
            {
                lock (_sync)
                {
                    _recording = false;
                    channels = _channels;
                    return _samples.ToArray();
                }
            }

            public void Cancel()
            {
                lock (_sync)
                {
                    _recording = false;
                    _samples.Clear();
                }
            }

            // Unity 在音频线程调用；这里只进行加锁复制，不访问其他 Unity 对象。
#if GAME_IL2CPP
            private void OnAudioFilterRead(Il2CppStructArray<float> data, int channels)
#else
            private void OnAudioFilterRead(float[] data, int channels)
#endif
            {
                if (data == null || data.Length == 0) return;
                lock (_sync)
                {
                    if (!_recording) return;
                    if (_channels == 0) _channels = channels;
#if GAME_IL2CPP
                    for (int i = 0; i < data.Length; i++)
                    {
                        _samples.Add(data[i]);
                        data[i] = 0f;
                    }
#else
                    _samples.AddRange(data);

                    // 捕获用 AudioSource 必须实际进入 DSP 管线，但不应被用户听见。
                    Array.Clear(data, 0, data.Length);
#endif
                }
            }
        }

        private void ExportSelectedVoice()
        {
            if (_exportRoutine != null)
            {
                _exportCancelRequested = true;
                if (_hint != null) _hint.text = I18n.Text("Debug.ExportCancelPending", "正在取消导出…");
                return;
            }
            if (string.IsNullOrEmpty(_currentVoiceKey)) return;
            _exportCancelRequested = false;
            _exportRoutine = this.StartCoroutine(ExportVoiceCoroutine(_currentVoiceKey, _currentSpeaker));
            SetButtonText(_btnExport, I18n.Text("Debug.CancelExport", "取消导出"));
        }

        private IEnumerator ExportVoiceCoroutine(string voiceKey, SpeakerClass speaker)
        {
            // 导出期间这个按钮本身就是“取消导出”，必须保持可点击。
            if (_btnExport != null) _btnExport.interactable = true;

            // 确保 StartCoroutine 先把句柄写入 _exportRoutine；否则极短/空声线可能
            // 在首次 yield 前同步结束，随后又被赋回一个非空的已完成句柄。
            yield return null;

            int exported = 0;
            int skipped = 0;
            var failures = new List<string>();
            bool canceled = false;
            string outputDir = null;
            List<VoiceExportItem> items = null;

            try
            {
                outputDir = GetVoiceExportDirectory(voiceKey);
                Directory.CreateDirectory(outputDir);
                items = speaker != null
                    ? CollectSpeakerExportItems(speaker, voiceKey, outputDir, ref skipped, failures)
                    : CollectVoiceExportItems(voiceKey, outputDir, ref skipped, failures);
            }
            catch (Exception e)
            {
                RecordExportFailure(failures, null, null, I18n.Format("Debug.Error.ExportPreparation", "准备导出失败（{0}）", e.Message));
            }

            int total = items != null ? items.Count : 0;
            for (int i = 0; i < total; i++)
            {
                if (_exportCancelRequested) { canceled = true; break; }
                var item = items[i];
                if (item.Clip == null)
                {
                    RecordExportFailure(failures, item.Trigger, item.NetId, I18n.Text("Debug.Error.NullClip", "AudioClip 为空。"));
                    continue;
                }

                if (File.Exists(item.FilePath))
                {
                    skipped++;
                    continue;
                }

                // 大部分短句已由 PhraseSounds 加载；未加载时请求加载并分帧等待。
                try
                {
                    if (item.Clip.loadState == AudioDataLoadState.Unloaded)
                        item.Clip.LoadAudioData();
                }
                catch { }

                int waitFrames = 0;
                while (item.Clip != null &&
                       item.Clip.loadState == AudioDataLoadState.Loading &&
                       waitFrames < 600 && !_exportCancelRequested)
                {
                    waitFrames++;
                    yield return null;
                }

                if (_exportCancelRequested) { canceled = true; break; }
                string directError;
                if (TryWritePcm16Wav(item.Clip, item.FilePath, out directError))
                {
                    exported++;
                }
                else
                {
                    // Streaming / CompressedInMemory 等资源可正常播放，但禁止 GetData。
                    // 让专用 AudioSource 播放一次，并从 OnAudioFilterRead 捕获解码后的 PCM。
                    if (_hint != null)
                    {
                        _hint.text = string.Format(
                            I18n.Text("Debug.ExportCapture", "正在实时捕获流式音频 {0}/{1}：{2} / {3} / #{4}"),
                            i + 1, total, voiceKey, item.Trigger, item.NetId);
                    }

                    bool captureSucceeded = false;
                    string captureError = null;
                    var capture = CaptureClipToWavCoroutine(item, delegate (bool ok, string err)
                    {
                        captureSucceeded = ok;
                        captureError = err;
                    });
                    // Unity 的嵌套协程抛出异常时不会把异常传给外层迭代器。
                    while (true)
                    {
                        object frame;
                        try
                        {
                            if (!capture.MoveNext()) break;
                            frame = capture.Current;
                        }
                        catch (Exception e)
                        {
                            captureError = e.GetType().Name + ": " + e.Message;
                            _exportCapture?.Cancel();
                            if (_exportSource != null)
                            {
                                _exportSource.Stop();
                                _exportSource.clip = null;
                            }
                            break;
                        }
                        yield return frame;
                    }

                    if (_exportCancelRequested)
                    {
                        canceled = true;
                        break;
                    }

                    if (captureSucceeded)
                    {
                        exported++;
                        if (LogThrottle.Allow("export.capture", 2)) s_Log.LogInfo(
                            "[VoiceExport] 已通过实时捕获导出 " + voiceKey + "/" +
                            item.Trigger + "/" + item.NetId + " clip=" + item.Clip.name);
                    }
                    else
                    {
                        RecordExportFailure(failures, item.Trigger, item.NetId,
                            I18n.Format("Debug.Error.ExportMethods", "直接导出={0} | 实时捕获={1}", directError ?? "?", captureError ?? "?"));
                    }
                }

                if (_hint != null)
                {
                    _hint.text = string.Format(
                        I18n.Text("Debug.ExportProgress", "正在导出 {0}：{1}/{2}（已导出 {3}，跳过 {4}，失败 {5}）"),
                        voiceKey, i + 1, total, exported, skipped, failures.Count);
                }

                // 分散磁盘写入，避免数百条短句在同一帧完成而冻结界面。
                if ((i & 3) == 3) yield return null;
            }

            string summary = string.Format(
                I18n.Text("Debug.ExportDone", "导出完成：{0}；已导出 {1}，跳过 {2}，失败 {3}\n目录：{4}"),
                voiceKey, exported, skipped, failures.Count, outputDir ?? "?");
            if (canceled)
                summary = I18n.Text("Debug.ExportCanceled", "导出已取消。\n") + summary;
            if (_hint != null) _hint.text = summary;
            s_Log.LogInfo("[VoiceExport] " + summary.Replace('\n', ' '));

            var report = FormatVoiceExportReport(voiceKey, exported, skipped, canceled, failures);
            try
            {
                if (string.IsNullOrEmpty(outputDir))
                    s_Log.LogWarning("[VoiceExport]\n" + report);
                else
                    File.WriteAllText(Path.Combine(outputDir, "VoiceExportReport.txt"), report, System.Text.Encoding.UTF8);
            }
            catch (Exception e)
            {
                s_Log.LogWarning("[VoiceExport] report write failed: " + e.Message + "\n" + report);
            }

            _exportRoutine = null;
            _exportCancelRequested = false;
            SetButtonText(_btnExport, I18n.Text("Debug.ExportVoice", "导出声线"));
            if (_btnExport != null && !string.IsNullOrEmpty(_currentVoiceKey))
                _btnExport.interactable = true;
        }

        private static void RecordExportFailure(List<string> failures, string trigger, int? netId, string reason)
        {
            string detail = "Trigger=" + (trigger ?? "?") +
                " | NetId=" + (netId?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "?") +
                " | " + reason.Replace('\r', ' ').Replace('\n', ' ');
            failures.Add(detail);
            if (LogThrottle.Allow("export.failed", 5)) s_Log.LogWarning("[VoiceExport] " + detail);
        }

        private static string FormatVoiceExportReport(string voiceKey, int exported, int skipped, bool canceled, List<string> failures)
        {
            string summary = I18n.Format("Debug.ExportReport", "声线：{0}\n已导出：{1}\n跳过：{2}\n失败：{3}\n已取消：{4}\n",
                voiceKey, exported, skipped, failures.Count, canceled ? I18n.Text("Bool.On", "是") : I18n.Text("Bool.Off", "否"));
            if (failures.Count == 0) return summary;
            return summary + "\n" + I18n.Text("Debug.ExportFailureDetails", "失败明细") + "\n" +
                string.Join("\n", failures) + "\n";
        }

        private IEnumerator CaptureClipToWavCoroutine(
            VoiceExportItem item,
            Action<bool, string> completed)
        {
            if (item == null || item.Clip == null || _exportSource == null || _exportCapture == null)
            {
                completed(false, I18n.Text("Debug.Error.CaptureUnavailable", "实时捕获组件不可用。"));
                yield break;
            }

            if (File.Exists(item.FilePath))
            {
                completed(true, null);
                yield break;
            }

            int outputRate = AudioSettings.outputSampleRate;
            int estimatedChannels = Math.Max(1, item.Clip.channels);
            int expectedSamples = Mathf.CeilToInt(
                Math.Max(0.1f, item.Clip.length) * Math.Max(1, outputRate) * estimatedChannels);

            _exportSource.Stop();
            _exportSource.clip = item.Clip;
            _exportCapture.Begin(expectedSamples);
            _exportSource.Play();

            float timeoutAt = Time.realtimeSinceStartup + Math.Max(5f, item.Clip.length + 5f);
            // 至少等待一帧，让 Play 请求进入音频线程。
            yield return null;
            while (_exportSource != null && _exportSource.isPlaying && Time.realtimeSinceStartup < timeoutAt)
            {
                if (_exportCancelRequested)
                {
                    _exportSource.Stop();
                    break;
                }
                yield return null;
            }

            bool timedOut = _exportSource != null && _exportSource.isPlaying;
            if (_exportSource != null) _exportSource.Stop();

            // 让最后一个 DSP buffer 有机会完成 OnAudioFilterRead。
            yield return null;
            int capturedChannels;
            float[] captured = _exportCapture.End(out capturedChannels);
            _exportSource.clip = null;

            // 用户主动取消时丢弃本次不完整捕获，避免留下一个看似有效的残缺 WAV。
            if (_exportCancelRequested)
            {
                completed(false, I18n.Text("Debug.ExportCanceled", "导出已取消。"));
                yield break;
            }

            if (timedOut)
            {
                completed(false, I18n.Format("Debug.Error.CaptureTimeout", "播放超时。捕获样本={0}", captured != null ? captured.Length : 0));
                yield break;
            }
            if (captured == null || captured.Length == 0 || capturedChannels <= 0)
            {
                completed(false, I18n.Text("Debug.Error.NoPcm", "音频回调没有捕获到 PCM 数据。"));
                yield break;
            }

            string error;
            bool written = TryWritePcm16Wav(
                captured, capturedChannels, outputRate, item.FilePath, out error);
            completed(written, error);
        }

        private static List<VoiceExportItem> CollectVoiceExportItems(
            string voiceKey, string outputDir, ref int skipped, List<string> failures)
        {
            var result = new List<VoiceExportItem>();
            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var ps = FindPhraseSounds();
            if (ps == null) throw new InvalidOperationException(I18n.Text("Debug.Error.NoPhraseSounds", "找不到 PhraseSounds。"));

            TagBank[] banks = ps.GetVoice(voiceKey, EPlayerSide.Usec);
            if (banks == null || banks.Length == 0)
                throw new InvalidOperationException(I18n.Text("Debug.Error.NoTagBank", "该 VoiceKey 没有可用的 TagBank。"));

            string outputPrefix = Path.Combine(outputDir, SanitizePathPart(voiceKey, "Voice") + "_");
            foreach (var bank in banks)
            {
                if (bank == null) continue;
                CollectTaggedExportItems(GetClipsFromBank(bank), GetTriggerName(bank), outputPrefix,
                    result, seenPaths, ref skipped, failures);
            }
            return result;
        }

        private static List<VoiceExportItem> CollectSpeakerExportItems(
            SpeakerClass speaker, string voiceKey, string outputDir, ref int skipped, List<string> failures)
        {
            var result = new List<VoiceExportItem>();
            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var map = GetTriggerBankMap(speaker);
            if (map == null) throw new InvalidOperationException(I18n.Text("Debug.Error.NoPhraseMap", "未能读取该 Speaker 的短句映射。"));

            string outputPrefix = Path.Combine(outputDir, SanitizePathPart(voiceKey, "Voice") + "_");
            foreach (DictionaryEntry entry in map)
            {
                if (entry.Key == null || entry.Value == null) continue;
                CollectTaggedExportItems(GetClipsFromBank(entry.Value), entry.Key.ToString(), outputPrefix,
                    result, seenPaths, ref skipped, failures);
            }
            return result;
        }

        private static void CollectTaggedExportItems(IEnumerable clips, string trigger, string outputPrefix,
            List<VoiceExportItem> result, HashSet<string> seenPaths, ref int skipped, List<string> failures)
        {
            if (clips == null) return;
            string safeTrigger = SanitizePathPart(trigger, "UnknownTrigger");
            foreach (var tagged in clips)
            {
                if (tagged == null) continue;
                int? netId = GetNetIdRobust(tagged);
                var clip = GetAudioClipFromTagged(tagged);
                if (!netId.HasValue || clip == null)
                {
                    string reason = !netId.HasValue
                        ? I18n.Text("Debug.Error.MissingNetId", "无法读取 NetId。")
                        : I18n.Text("Debug.Error.NullClip", "AudioClip 为空。");
                    RecordExportFailure(failures, string.IsNullOrEmpty(trigger) ? null : trigger, netId, reason);
                    continue;
                }

                string filePath = outputPrefix + safeTrigger + "_" + netId.Value + ".wav";
                if (!seenPaths.Add(filePath) || File.Exists(filePath))
                {
                    skipped++;
                    continue;
                }

                result.Add(new VoiceExportItem
                {
                    Clip = clip,
                    Trigger = string.IsNullOrEmpty(trigger) ? "UnknownTrigger" : trigger,
                    NetId = netId.Value,
                    FilePath = filePath
                });
            }
        }

        private static string GetVoiceExportDirectory(string voiceKey)
        {
            string pluginDir = Path.GetFullPath(Path.Combine(
                Application.dataPath, "..", "BepInEx", "plugins", "subtitle"));
            return Path.Combine(pluginDir, "VoiceExports", SanitizePathPart(voiceKey, "Voice"));
        }

        private static string SanitizePathPart(string value, string fallback)
        {
            if (string.IsNullOrWhiteSpace(value)) return fallback;
            char[] invalid = Path.GetInvalidFileNameChars();
            var chars = value.Trim().ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (Array.IndexOf(invalid, chars[i]) >= 0) chars[i] = '_';
            }
            string safe = new string(chars).Trim().TrimEnd('.');
            return string.IsNullOrEmpty(safe) ? fallback : safe;
        }

        private static bool TryWritePcm16Wav(AudioClip clip, string destinationPath, out string error)
        {
            error = null;
            if (clip == null)
            {
                error = I18n.Text("Debug.Error.NullClip", "AudioClip 为空。");
                return false;
            }
            if (clip.loadState != AudioDataLoadState.Loaded)
            {
                error = I18n.Format("Debug.Error.AudioNotLoaded", "音频数据未加载，状态={0}", clip.loadState);
                return false;
            }

            string tempPath = destinationPath + ".tmp";
            try
            {
                if (clip.loadType == AudioClipLoadType.Streaming)
                    throw new InvalidOperationException(I18n.Text("Debug.Error.Streaming", "AudioClip 使用 Streaming 加载，GetData 不可用。"));

                int channels = clip.channels;
                int sampleRate = clip.frequency;
                int sampleCount = checked(clip.samples * channels);
                if (channels <= 0 || sampleRate <= 0 || sampleCount <= 0)
                    throw new InvalidDataException(I18n.Text("Debug.Error.AudioParameters", "无效的音频参数。"));

                var samples = new float[sampleCount];
                if (!clip.GetData(samples, 0))
                    throw new InvalidOperationException(I18n.Text("Debug.Error.GetData", "AudioClip.GetData 返回失败；该资源可能采用不可读取的流式/压缩加载方式。"));

                return TryWritePcm16Wav(samples, channels, sampleRate, destinationPath, out error);
            }
            catch (Exception e)
            {
                error = e.Message;
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                return false;
            }
        }

        private static bool TryWritePcm16Wav(
            float[] samples,
            int channels,
            int sampleRate,
            string destinationPath,
            out string error)
        {
            error = null;
            string tempPath = destinationPath + ".tmp";
            try
            {
                if (samples == null || samples.Length == 0)
                    throw new InvalidDataException(I18n.Text("Debug.Error.EmptyPcm", "PCM 样本为空。"));
                if (channels <= 0 || sampleRate <= 0)
                    throw new InvalidDataException(I18n.Text("Debug.Error.PcmParameters", "无效的 PCM 参数。"));
                if (File.Exists(destinationPath)) return true;

                using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var writer = new BinaryWriter(stream))
                {
                    int dataLength = checked(samples.Length * 2);
                    writer.Write(new byte[] { 0x52, 0x49, 0x46, 0x46 }); // RIFF
                    writer.Write(36 + dataLength);
                    writer.Write(new byte[] { 0x57, 0x41, 0x56, 0x45 }); // WAVE
                    writer.Write(new byte[] { 0x66, 0x6D, 0x74, 0x20 }); // fmt
                    writer.Write(16);
                    writer.Write((short)1);
                    writer.Write((short)channels);
                    writer.Write(sampleRate);
                    writer.Write(sampleRate * channels * 2);
                    writer.Write((short)(channels * 2));
                    writer.Write((short)16);
                    writer.Write(new byte[] { 0x64, 0x61, 0x74, 0x61 }); // data
                    writer.Write(dataLength);

                    for (int i = 0; i < samples.Length; i++)
                    {
                        float value = samples[i];
                        if (float.IsNaN(value) || float.IsInfinity(value)) value = 0f;
                        value = Mathf.Clamp(value, -1f, 1f);
                        writer.Write((short)Mathf.RoundToInt(value * 32767f));
                    }
                }

                if (File.Exists(destinationPath))
                {
                    File.Delete(tempPath);
                    return true;
                }
                File.Move(tempPath, destinationPath);
                return true;
            }
            catch (Exception e)
            {
                error = e.Message;
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                return false;
            }
        }

        private void RefreshClipsForVoice(string voiceKey)
        {
            UiWidgets.ClearChildren(_clipContent);

            var ps = FindPhraseSounds();
            if (ps == null)
            {
                UiWidgets.AddInfoRow(_clipContent, I18n.Text("Debug.NoPhraseSounds", "找不到 PhraseSounds（跨声线资源）。"), false, new Color(0.9f, 0.9f, 0.9f, 1f));
                return;
            }

            // 用阵营推默认回退（Usec 作为默认）
            TagBank[] banks = null;
            try { banks = ps.GetVoice(voiceKey, EPlayerSide.Usec); } catch { }
            if (banks == null || banks.Length == 0)
            {
                UiWidgets.AddInfoRow(_clipContent, I18n.Text("Debug.NoTagBank", "该 VoiceKey 没有可用的 TagBank。"), false, new Color(0.9f, 0.9f, 0.9f, 1f));
                return;
            }

            // 按 Trigger 分组展示
            for (int i = 0; i < banks.Length; i++)
            {
                var bank = banks[i];
                if (bank == null) continue;

                string trigger = GetTriggerName(bank);
                if (string.IsNullOrEmpty(trigger)) trigger = "(UnknownTrigger)";

                // 分组标题
                AddHeaderRow(_clipContent, trigger);

                var clips = GetClipsFromBank(bank);
                if (clips == null) continue;

                foreach (var tagged in clips)
                {
                    if (tagged == null) continue;

                    var ac = GetAudioClipFromTagged(tagged);
                    string nid = GetNetIdRobust(tagged)?.ToString() ?? "?";
                    string len = GetLengthSecRobust(tagged, ac)?.ToString() ?? "?";
                    if (ac == null)
                    {
                        UiWidgets.AddInfoRow(_clipContent, string.Format(I18n.Text("Debug.NoAudioClip", "  (无 AudioClip) #{0}"), nid), false, new Color(0.9f, 0.9f, 0.9f, 1f));
                        continue;
                    }

                    var text = trigger + "   #" + nid + "   (" + len + "s)";
                    var btn = UiWidgets.InstantiateButton(_clipBtnTpl, _clipContent, text, new Vector2(8f, 2f), new Vector2(-8f, -2f), false, 28f);

                    var clipToPlay = ac; // 闭包捕获
                    btn.onClick.AddManagedListener(delegate {
                        if (clipToPlay != null && _src2D != null)
                        {
                            _src2D.PlayOneShot(clipToPlay);
                        }
                    });
                }
            }
        }

        // ===== PhraseSounds 访问 & 反射工具 =====

        private static PhraseSounds FindPhraseSounds()
        {
            var arr = Resources.FindObjectsOfTypeAll<PhraseSounds>();
            if (arr != null && arr.Length > 0) return arr[0];
            return null;
        }

        private static string GetVoiceName(Voice voice) => voice?.Name;

        private static string GetTriggerName(object tagBank) => (tagBank as TagBank)?.Trigger.ToString() ?? "?";

        private static System.Collections.IEnumerable GetClipsFromBank(object bank)
        {
            if (bank == null) return null;

            // TagBank 在部分声线中同时保存：
            //   1) 顶层 Clips；
            //   2) SpreadGroups[].Clips。
            // 某些顶层 TaggedClip 只有 NetId 而 Clip 为空，真正的 AudioClip 位于
            // SpreadGroup 的同 NetId 项中。只返回顶层集合会造成 OnMutter/OnBreath
            // 等分组出现可见 NetId 却无法导出的情况。
            var merged = new List<object>();
            var indexByNetId = new Dictionary<int, int>();

            if (!(bank is TagBank nativeBank)) return null;

            MergeTaggedClips(nativeBank.Clips, merged, indexByNetId);
            var groups = nativeBank.SpreadGroups;
            if (groups != null)
            {
                foreach (var group in groups)
                {
                    if (group != null) MergeTaggedClips(group.Clips, merged, indexByNetId);
                }
            }

            return merged.Count > 0 ? merged : null;
        }

        private static void MergeTaggedClips(
            System.Collections.IEnumerable source,
            List<object> merged,
            Dictionary<int, int> indexByNetId)
        {
            if (source == null || merged == null || indexByNetId == null) return;
            foreach (object tagged in source)
            {
                if (tagged == null) continue;
                int? netId = GetNetIdRobust(tagged);
                if (!netId.HasValue)
                {
                    if (!merged.Contains(tagged)) merged.Add(tagged);
                    continue;
                }

                int existingIndex;
                if (!indexByNetId.TryGetValue(netId.Value, out existingIndex))
                {
                    indexByNetId.Add(netId.Value, merged.Count);
                    merged.Add(tagged);
                    continue;
                }

                // 同 NetId 在顶层和 SpreadGroup 同时出现时，保留真正带音频的版本。
                object existing = merged[existingIndex];
                if (GetAudioClipFromTagged(existing) == null &&
                    GetAudioClipFromTagged(tagged) != null)
                {
                    merged[existingIndex] = tagged;
                }
            }
        }

        private static AudioClip GetAudioClipFromTagged(object taggedClip) => (taggedClip as TaggedClip)?.Clip;

        private static void AddHeaderRow(RectTransform parent, string text)
        {
            // 父：带背景的容器（只挂 Image，不挂 Text）
            var box = new GameObject("Header");
            box.transform.SetParent(parent, false);

            var rt = box.AddComponent<RectTransform>();
            rt.sizeDelta = new Vector2(100f, 26f);

            var img = box.AddComponent<Image>();
            img.color = new Color(0.18f, 0.18f, 0.18f, 1f);
            SettingsUI.SettingsWindow.DrawIcon(rt, "key-value", 16, 16, UiWidgets.DialogueAccent);

            // 可选：固定高度，配合 VerticalLayoutGroup 更稳定
            var le = box.AddComponent<LayoutElement>();
            le.preferredHeight = 26f;
            le.minHeight = 26f;

            // 子：真正的文本（只能让子物体挂 Text）
            var label = new GameObject("Label");
            label.transform.SetParent(box.transform, false);

            var tr = label.AddComponent<RectTransform>();
            tr.anchorMin = new Vector2(0f, 0f);
            tr.anchorMax = new Vector2(1f, 1f);
            tr.offsetMin = new Vector2(30f, 2f);
            tr.offsetMax = new Vector2(-8f, -2f);

            var t = label.AddComponent<Text>();
            t.font = UiWidgets.DefaultFont;
            t.text = text;
            t.fontSize = 14;
            t.color = new Color(0.95f, 0.95f, 0.95f, 1f);
            t.alignment = TextAnchor.MiddleLeft;
        }

        private static IDictionary GetTriggerBankMap(SpeakerClass speaker) => speaker?.PhrasesBanks;

        private static IEnumerable<SpeakerClass> GetAllSpeakers()
        {
            var result = new List<SpeakerClass>();
            var world = Singleton<GameWorld>.Instance;
            if (world == null) return result;
            if (SpeakerIndex.BeginWorld(world)) Plugin.ClearRaidBindings();
            var seen = new HashSet<SpeakerClass>();
            void Add(SpeakerClass speaker)
            {
                if (speaker != null && seen.Add(speaker)) result.Add(speaker);
            }
            void AddPlayer(IPlayer player)
            {
                if (player == null) return;
                SpeakerIndex.IndexPlayer(player);
                Add(GetPlayerSpeakerObject(player));
            }

            var players = world.AllAlivePlayersList;
            if (players != null)
                for (int i = 0; i < players.Count; i++) AddPlayer(players[i]);
            var registered = world.RegisteredPlayers;
            if (registered != null)
                for (int i = 0; i < registered.Count; i++) AddPlayer(registered[i]);
            AddPlayer(world.MainPlayer);
            var speakers = world.SpeakerManager?.Speakers;
            if (speakers != null)
                foreach (var speaker in speakers) Add(speaker);
            return result;
        }

        private static int? GetNetIdRobust(object tagged) => (tagged as TaggedClip)?.NetId;

        private static float? GetLengthSecRobust(object tagged, AudioClip clipIfKnown) =>
            (tagged as TaggedClip)?.Length ?? clipIfKnown?.length;
    }
}
