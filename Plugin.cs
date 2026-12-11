using Subtitle.Utils;
using BepInEx;
using BepInEx.Logging;
using Comfort.Common;
using EFT;
using EFT.UI;
using Subtitle.Config;
using Subtitle.Patch;
using SubtitleSystem;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;
using Subtitle;

#if GAME_IL2CPP
using BepInEx.Unity.IL2CPP;
using static UnityEngine.Object;
#endif

namespace Subtitle
{
    [BepInPlugin(Plugin.PluginGuid, "Volcano-Subtitle", Plugin.PluginVersion)]
#if !GAME_IL2CPP
    [BepInDependency(CustomUiFontsCompatibility.PluginGuid, BepInDependency.DependencyFlags.SoftDependency)]
#endif
#if GAME_4_1 && !GAME_IL2CPP
    [BepInDependency(MonoCompatibility.VisitApiSubtitles.PluginGuid, BepInDependency.DependencyFlags.SoftDependency)]
#endif
#if GAME_IL2CPP
    public partial class Plugin : BasePlugin
#else
    public partial class Plugin : BaseUnityPlugin
#endif
    {
        public const string PluginGuid = "com.volcano.subtitle";
        internal const string PluginVersion = "2.4.0";
        public static Plugin Instance { get; private set; }
#if GAME_IL2CPP
        public new static ManualLogSource Log => ((BasePlugin)Instance)?.Log;
#else
        public static ManualLogSource Log => Instance?.Logger;
#endif

        public GameObject SubtitleGO { get; private set; }
        public SubtitleManager SubtitleComponent { get; private set; }
        private GameObject _debugUiGo;
        private GameObject _standaloneCanvasGO;
        private EftBattleUIScreen _battleScreen;
        private GameWorld _subtitleWorld;
        private readonly List<SubtitleManager.SubtitlePlayback> _battleSubtitlePlayback =
            new List<SubtitleManager.SubtitlePlayback>();

#if GAME_IL2CPP
        public override void Load()
#else
        private void Awake()
#endif
        {
#if GAME_IL2CPP
            Il2CppConfigConverters.Register();
#endif
            if (SubtitleUserFiles.Migrate(Config.ConfigFilePath))
                Config.Reload();

            var harmony = new HarmonyLib.Harmony(PluginGuid);
#if !GAME_IL2CPP
            CustomUiFontsCompatibility.Install(harmony, Logger);
#endif
            Settings.Init(Config);
            VoiceLanguages.Initialize();
#if GAME_4_1 || GAME_IL2CPP
            MerchantOriginals.WarmUp();
#endif
            Subtitle.Api.SubtitleApi.Initialize();
            Instance = this;
#if GAME_IL2CPP
            RegisterUnityComponents();
            AddComponent<SubtitleUpdateBehaviour>();
#else
            DontDestroyOnLoad(this);
#endif

            // 图形化设置窗口：常驻创建（默认隐藏），热键轮询在下方 Plugin.Update 中
            SettingsUI.SettingsWindow.EnsureCreated();


            SubtitleSystem.SubtitleTextPreset.Current = null;

            // 刷新一次运行期层（此处 Instance 刚赋值为 this，直接调用即可）
            var mgr = GetOrCreateSubtitleManagerAnyScene();
            if (mgr != null)
            {
                mgr.ApplyDanmakuSettings();
                mgr.InitializeDanmakuLayer();
            }

            // 预设默认值已在 Settings.Init 时绑定，启动时保留 cfg 中保存的值。

            if (Subtitle.Config.Settings.EnableDebugTools != null)
            {
                Subtitle.Config.Settings.EnableDebugTools.SettingChanged += (s, e) =>
                {
                    if (!Subtitle.Config.Settings.EnableDebugTools.Value && _debugUiGo != null)
                    {
                        Destroy(_debugUiGo);
                        _debugUiGo = null;
                    }
                    if (!Subtitle.Config.Settings.EnableDebugTools.Value)
                        Subtitle.DebugTools.DebugDiagnosticsPanel.CloseAndDestroy();
                };
            }

            EnablePatches(harmony);
        }

        private void EnablePatches(HarmonyLib.Harmony harmony)
        {
#if GAME_IL2CPP
            EnableIl2CppHarmonyPatches(harmony);
#else
            // 先 PatchAll 整个程序集（包含嵌套类与独立 patch 类）
            try
            {
                harmony.PatchAll(Assembly.GetExecutingAssembly());
            }
            catch (Exception e)
            {
                Log?.LogError("[Subtitle] PatchAll failed (continue): " + e);
            }

            new BattleUIScreenShowPatch().Enable();
#if GAME_4_1
            MonoCompatibility.NativeSubtitleCompatibility.Install(harmony);
#endif
#endif
            new GameWorldRegisterPlayerPatch().Enable();
            new GameWorldUnregisterPlayerPatch().Enable();

            // ====== LabRadioPatch 启动：预热广播文本映射 ======
            try
            {
                Subtitle.LabRadioPatch.Bootstrap();
            }
            catch (Exception e)
            {
                Log?.LogWarning("[LabBroadcast] bootstrap failed: " + e);
            }
        }

        internal void TryAttachToBattleUIScreen(EftBattleUIScreen screen)
        {
            if (screen == null) return;
            if (screen.GetComponent<UIStateListener>() == null)
                screen.gameObject.AddComponent<UIStateListener>();
            if (!screen.gameObject.activeInHierarchy) return;

            var world = Singleton<GameWorld>.Instance;
            if (!UnityCompat.SameObject(_subtitleWorld, world))
            {
                _battleSubtitlePlayback.Clear();
                if (_battleScreen != null) DestroySubtitleView();
                _subtitleWorld = world;
            }
            if (UnityCompat.SameObject(_battleScreen, screen) && SubtitleComponent != null) return;

            // 只复用当前单例。已经退休的子对象可能还在等待 Unity 帧末销毁。
            var manager = SubtitleManager.Instance;
            if (manager == null)
            {
                var root = SubtitleManager.TryAttachToBattleUIScreen(screen);
                manager = root.GetComponent<SubtitleManager>();
            }
            if (manager != null)
                manager.transform.SetParent(screen.transform, false);
            _battleScreen = screen;
            SubtitleComponent = manager;
            SubtitleGO = manager != null ? manager.gameObject : null;

            if (_standaloneCanvasGO != null)
            {
                Destroy(_standaloneCanvasGO);
                _standaloneCanvasGO = null;
            }

            if (SubtitleComponent != null)
            {
                SubtitleComponent.ApplySubtitleLayoutSettings();
                SubtitleComponent.SetVisible(true);
                SubtitleComponent.RestoreBattlePlayback(_battleSubtitlePlayback);
                Log.LogDebug("SubtitleManager successfully attached to BattleUI.");
            }
            else
            {
                Log.LogError("Failed to attach SubtitleManager to BattleUI.");
            }
        }

        internal bool OpenVoiceDebugPanel()
        {
            if (Singleton<GameWorld>.Instance == null) return false;
            if (_debugUiGo == null)
            {
                _debugUiGo = new GameObject("Subtitle.DebugUI");
                _debugUiGo.hideFlags = HideFlags.DontSave;
                DontDestroyOnLoad(_debugUiGo);
                _debugUiGo.AddComponent<Subtitle.DebugTools.DebugPhrasePanel>();
            }
            var panel = _debugUiGo.GetComponent<Subtitle.DebugTools.DebugPhrasePanel>();
            if (panel == null) return false;
            panel.Show();
            return true;
        }

        internal void SuspendBattleSubtitle(EftBattleUIScreen screen)
        {
            if (ReferenceEquals(screen, null) || !UnityCompat.SameObject(_battleScreen, screen)) return;
            if (ReferenceEquals(_subtitleWorld, null))
                _subtitleWorld = Singleton<GameWorld>.Instance;
            _battleScreen = null;
            DestroySubtitleView();
        }

        internal void DestroySubtitle()
        {
            _battleScreen = null;
            _subtitleWorld = null;
            _battleSubtitlePlayback.Clear();
            DestroySubtitleView();
            LabRadioPatch.ResetPlaybackState();
            CharacterDialogue.ClearBindings();
        }

        private void DestroySubtitleView()
        {
            var manager = SubtitleComponent != null ? SubtitleComponent : SubtitleManager.Instance;
            SubtitleGO = null;
            SubtitleComponent = null;
            if (manager != null)
            {
                manager.ReleaseInstance();
                Destroy(manager.gameObject);
                Log.LogDebug("SubtitleManager destroyed.");
            }
            if (_standaloneCanvasGO != null)
            {
                Destroy(_standaloneCanvasGO);
                _standaloneCanvasGO = null;
            }
        }

#if GAME_4_1 && !GAME_IL2CPP
        private void OnDestroy() => MonoCompatibility.NativeSubtitleCompatibility.Shutdown();
#endif

        void Update()
        {
            // 设置界面热键：轮询放在这里（与调试面板同一条已验证可靠的路径）；SettingsWindow 自身不再轮询，避免双触发
            if (Subtitle.Config.Settings.SettingsWindowHotkey != null &&
                Subtitle.Config.Settings.SettingsWindowHotkey.Value.IsDown())
            {
                Log?.LogInfo("[SettingsUI] Settings hotkey pressed.");
                SettingsUI.SettingsWindow.ToggleVisible();
            }

            // 只在 Debug 开启且有 GameWorld（藏身处/离线局）时运行
            bool shouldEnable =
                Subtitle.Config.Settings.EnableDebugTools != null &&
                Subtitle.Config.Settings.EnableDebugTools.Value &&
                Singleton<GameWorld>.Instance != null;

            if (shouldEnable)
            {
                if (_debugUiGo == null)
                {
                    _debugUiGo = new GameObject("Subtitle.DebugUI");
                    _debugUiGo.hideFlags = HideFlags.DontSave;
                    DontDestroyOnLoad(_debugUiGo);
                    _debugUiGo.AddComponent<Subtitle.DebugTools.DebugPhrasePanel>();
                }

                if (Subtitle.Config.Settings.DebugPanelHotkey != null &&
                    Subtitle.Config.Settings.DebugPanelHotkey.Value.IsDown())
                {
                    var panel = _debugUiGo.GetComponent<Subtitle.DebugTools.DebugPhrasePanel>();
                    if (panel != null) panel.ToggleVisible();
                }
            }
            else
            {
                if (_debugUiGo != null)
                {
                    _debugUiGo.SetActive(false);
                    Destroy(_debugUiGo);
                    _debugUiGo = null;
                }
            }

            Subtitle.Utils.SubtitleInterfaceCursor.Update();
        }

        public SubtitleSystem.SubtitleManager GetOrCreateSubtitleManagerAnyScene()
        {
            // 1) 已存在
            if (SubtitleSystem.SubtitleManager.Instance != null)
            {
                SubtitleComponent = SubtitleSystem.SubtitleManager.Instance;
                SubtitleGO = SubtitleComponent.gameObject;
                return SubtitleComponent;
            }

            // 2) 战斗UI存在 → 挂在战斗UI下
            var ui = UnityEngine.Object.FindObjectOfType<EFT.UI.EftBattleUIScreen>();
            if (ui != null)
            {
                TryAttachToBattleUIScreen(ui);
                return SubtitleComponent;
            }

            // 3) 创建独立 Canvas（仅用于测试）
            if (_standaloneCanvasGO == null)
            {
                _standaloneCanvasGO = UnityCompat.CreateGameObject("SubtitleStandaloneCanvas",
                    typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                var cvs = _standaloneCanvasGO.GetComponent<Canvas>();
                cvs.renderMode = RenderMode.ScreenSpaceOverlay;
                var scaler = _standaloneCanvasGO.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080);
            }

            // 在 Canvas 下新建一个 Panel + SubtitleManager
            var panel = UnityCompat.CreateGameObject("SubtitleRoot", typeof(RectTransform));
            panel.transform.SetParent(_standaloneCanvasGO.transform, false);
            var rt = panel.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = Vector2.zero;
            rt.anchoredPosition = Vector2.zero;

            var mgr = panel.AddComponent<SubtitleSystem.SubtitleManager>();
            SubtitleGO = panel;
            SubtitleComponent = mgr;
            mgr.InitializeDanmakuLayer();
            Subtitle.Plugin.Log?.LogInfo("[Danmaku] TestCanvas root ready.");
            return mgr;
        }
    }

    // Existing extensions such as GalgameDialogue depend on the previous plugin ID.
    // This entry provides dependency ordering and leaves all work to the main plugin.
    [BepInPlugin(SubtitleUserFiles.LegacyGuid, "Volcano Subtitle Legacy Dependency", Plugin.PluginVersion)]
    [BepInDependency(Plugin.PluginGuid)]
#if GAME_IL2CPP
    public sealed class LegacySubtitleDependency : BasePlugin
    {
        public override void Load() { }
    }
#else
    public sealed class LegacySubtitleDependency : BaseUnityPlugin { }
#endif

}
