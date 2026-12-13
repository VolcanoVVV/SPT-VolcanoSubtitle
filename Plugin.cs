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
        internal const string PluginVersion = "2.4.2";
        public static Plugin Instance { get; private set; }
#if GAME_IL2CPP
        public new static ManualLogSource Log => ((BasePlugin)Instance)?.Log;
#else
        public static ManualLogSource Log => Instance?.Logger;
#endif

        public GameObject SubtitleGO { get; private set; }
        public SubtitleManager SubtitleComponent { get; private set; }
        private GameObject _debugUiGo;
        private readonly SubtitleCanvas _subtitleCanvas = new SubtitleCanvas();
        private readonly SubtitleFontWarmup _fontWarmup = new SubtitleFontWarmup();
        private int _nextMenuWarmup = 180;
        private string _dialogueLanguage;
        private int _dialogueStep;
        private EftBattleUIScreen _battleScreen;
        private bool _battleScreenHidden;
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
            _ = PhraseSubtitle.WarmCurrentLocaleAsync();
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

            GetOrCreateSubtitleManagerAnyScene();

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
            _battleScreenHidden = false;
            if (UnityCompat.SameObject(_battleScreen, screen) && SubtitleComponent != null) return;

            // The screen owns the session only. Never parent our Canvas under BattleUIScreen.
            _battleScreen = screen;
            var manager = EnsureSubtitleView();
            _subtitleCanvas.BindBattleHud(screen);
            manager.BindCanvas(_subtitleCanvas);
            manager.ApplySubtitleLayoutSettings();
            manager.SetVisible(true);
            manager.RestoreBattlePlayback(_battleSubtitlePlayback);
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
            // Some spectator controllers deactivate the whole screen just before
            // enabling their free camera. Resolve the new state on the next Update.
            _battleScreenHidden = true;
        }

        private void UpdateBattleObserver()
        {
            if (ReferenceEquals(_battleScreen, null)) return;
            var world = Singleton<GameWorld>.Instance;
            if (_battleScreen == null || (!ReferenceEquals(_subtitleWorld, null) && !UnityCompat.SameObject(world, _subtitleWorld)))
            {
                DestroySubtitle();
                return;
            }
            if (_subtitleWorld == null) _subtitleWorld = world;
            var observer = SubtitleObserver.Read();
            if (!_battleScreenHidden || observer.Spectating) return;
            _battleScreen = null;
            DestroySubtitleView();
        }

        internal void DestroySubtitle()
        {
            _battleScreen = null;
            _subtitleWorld = null;
            SubtitleObserver.Reset();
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
            }
            _subtitleCanvas.Release();
        }

#if !GAME_IL2CPP
        private void OnDestroy()
        {
            DestroySubtitleView();
#if GAME_4_1
            MonoCompatibility.NativeSubtitleCompatibility.Shutdown();
#endif
        }
#endif

        // Resolve one lazy metadata cache per menu slice, before the first voice.
        // Do not simulate a voice, touch the listener, or roll any random dialogue.
        private bool PrepareDialogueStep()
        {
            if (Settings.EnableSubtitle?.Value != true && Settings.EnableDanmaku?.Value != true &&
                Settings.EnableWorld3D?.Value != true) return false;
            string language = BilingualSubtitles.PrimaryLanguage;
            if (_dialogueLanguage != language)
            {
                _dialogueLanguage = language;
                _dialogueStep = 0;
            }
            if (_dialogueStep >= 4 || PhraseSubtitle.FrequentGlyphs == null) return false;
            using (SubtitlePerformance.Measure(PerfPart.MenuDialogue))
            {
                try
                {
                    switch (_dialogueStep++)
                    {
                        case 0: Settings.EnsureUserRoleMapLoaded(); break;
                        case 1: PhraseFilterManager.WarmExisting(); break;
                        case 2: PhraseSubtitle.WarmCustomDialogue(language); break;
                        case 3: SubtitleEffectRules.WarmSharedLines(); break;
                    }
                }
                catch (Exception error)
                {
                    Log?.LogWarning("Dialogue cache warmup skipped: " + error.Message);
                }
            }
            return true;
        }

        void Update()
        {
            if (SubtitlePerformance.Enabled)
            {
                if (Settings.ShowDeveloperOptions?.Value != true) SubtitlePerformance.Stop();
                else SubtitlePerformance.Tick();
            }
            using (SubtitlePerformance.Measure(PerfPart.Observer))
                UpdateBattleObserver();
            if (_battleScreen == null && Time.frameCount >= _nextMenuWarmup)
            {
                bool canWarm = Singleton<GameWorld>.Instance == null && Time.unscaledDeltaTime <= .04f;
                bool working = canWarm && (PrepareDialogueStep() || _fontWarmup.Step(PhraseSubtitle.FrequentGlyphs));
                _nextMenuWarmup = Time.frameCount + (working ? 3 : 60);
            }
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
            if (SubtitleManager.Instance != null) return SubtitleManager.Instance;
            var ui = UnityEngine.Object.FindObjectOfType<EftBattleUIScreen>();
            if (ui != null) TryAttachToBattleUIScreen(ui);
            return EnsureSubtitleView();
        }

        private SubtitleManager EnsureSubtitleView()
        {
            if (SubtitleManager.Instance != null) return SubtitleManager.Instance;
            var canvas = _subtitleCanvas.Create();
            DontDestroyOnLoad(canvas.gameObject);
            SubtitleGO = UnityCompat.CreateGameObject("SubtitleRoot", typeof(RectTransform));
            SubtitleGO.transform.SetParent(canvas.transform, false);
            SubtitleComponent = SubtitleGO.AddComponent<SubtitleManager>();
            return SubtitleComponent;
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
