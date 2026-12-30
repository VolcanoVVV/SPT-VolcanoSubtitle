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

using BepInEx.Unity.IL2CPP;
using static UnityEngine.Object;

namespace Subtitle
{
    [BepInPlugin(Plugin.PluginGuid, "Volcano-Subtitle", Plugin.PluginVersion)]
    [BepInDependency("com.sptushonka.core")]
    [BepInDependency("com.fika.core", BepInDependency.DependencyFlags.SoftDependency)]
    public partial class Plugin : BasePlugin
    {
        public const string PluginGuid = "com.volcano.subtitle";
        internal const string PluginVersion = "2.4.4";
        public static Plugin Instance { get; private set; }
        public new static ManualLogSource Log => ((BasePlugin)Instance)?.Log;

        public GameObject SubtitleGO { get; private set; }
        public SubtitleManager SubtitleComponent { get; private set; }
        private GameObject _debugUiGo;
        private readonly SubtitleCanvas _subtitleCanvas = new SubtitleCanvas();
        private readonly SubtitleFontWarmup _fontWarmup = new SubtitleFontWarmup();
        private WarmupPacing _menuPacing;
        private int _nextMenuWarmup = 60;
        private string _dialogueLanguage;
        private int _dialogueStep, _dialogueGeneration;
        private EftBattleUIScreen _battleScreen;
        private bool _battleScreenHidden;
        private GameWorld _subtitleWorld;
        private readonly List<SubtitleManager.SubtitlePlayback> _battleSubtitlePlayback =
            new List<SubtitleManager.SubtitlePlayback>();

        public override void Load()
        {
            Instance = this;
            // The companion depends on this plugin. Wait for the entire chain only
            // in Fika so the companion and the optional headless host can initialize.
            if (IL2CPPChainloader.Instance.Plugins.ContainsKey("com.fika.core"))
            {
                IL2CPPChainloader.Instance.Finished += StartCoopClient;
                return;
            }
            StartClient();
        }

        private void StartCoopClient()
        {
            IL2CPPChainloader.Instance.Finished -= StartCoopClient;
            try
            {
                if (SpeakerIdentity.Coop == null)
                    Log.LogWarning("[Subtitle] Fika detected without an active Volcano.Subtitle.Fika.dll. Using EFT player data only.");
                else if (SpeakerIdentity.Coop.Headless)
                {
                    Log.LogInfo("[Subtitle] Fika headless host, skipping UI, playback and patches.");
                    return;
                }
            }
            catch (Exception error)
            {
                // A future Fika build may change the public headless API. The optional
                // adapter must not prevent the independent subtitle client from loading.
                SpeakerIdentity.Coop = null;
                Log.LogWarning("[Subtitle] Fika client check failed. Using EFT player data only. " + error);
            }
            try { StartClient(); }
            catch (Exception error) { Log.LogError("[Subtitle] Client initialization failed: " + error); }
        }

        private static void EnablePatch<T>() where T : SPTushonka.Reflection.Patching.ModulePatch, new()
        {
            try { new T().Enable(); }
            catch (Exception e) { Log.LogError($"[Subtitle] Could not enable {typeof(T).Name}: {e}"); }
        }

        private void StartClient()
        {
            Il2CppConfigConverters.Register();
            if (SubtitleUserFiles.Migrate(Config.ConfigFilePath))
                Config.Reload();

            Settings.Init(Config);
            VoiceLanguages.Initialize();
            _ = PhraseSubtitle.WarmCurrentLocaleAsync();
            MerchantOriginals.WarmUp();
            Subtitle.Api.SubtitleApi.Initialize();
            RegisterUnityComponents();
            AddComponent<SubtitleUpdateBehaviour>();

            // UI canvases are created only on explicit user requests.
            SubtitleSystem.SubtitleTextPreset.Current = null;

            GetOrCreateSubtitleManagerAnyScene();

            // 预设默认值已在 Settings.Init 时绑定，启动时保留 cfg 中保存的值。

            if (Subtitle.Config.Settings.EnableDebugTools != null)
            {
                Subtitle.Config.Settings.EnableDebugTools.SettingChanged += (s, e) =>
                {
                    if (Subtitle.Config.Settings.EnableDebugTools.Value) return;
                    ReleaseVoicePanel();
                    Subtitle.DebugTools.DebugDiagnosticsPanel.CloseAndDestroy();
                };
            }

            // This diagnostic option is temporary and must not remain active
            // after the user hides development settings or disables effects.
            Settings.ShowDeveloperOptions.SettingChanged += (s, e) =>
            {
                if (!Settings.ShowDeveloperOptions.Value) DebugDialogueEffects.SetEnabled(false);
            };
            Settings.SubtitleEffectsEnabled.SettingChanged += (s, e) =>
            {
                if (!Settings.SubtitleEffectsEnabled.Value) DebugDialogueEffects.SetEnabled(false);
            };
            EnablePatches();
            PlaybackPreparation.Start();
        }

        private void EnablePatches()
        {
            EnableIl2CppPatches();
            EnablePatch<SubtitlePatch.SpeakerPlayPatch>();
            EnablePatch<SubtitlePatch.Subtitle_PlayDirectPatch>();
            EnablePatch<GameWorldRegisterPlayerPatch>();
            EnablePatch<GameWorldUnregisterPlayerPatch>();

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

            BindBattleView(Singleton<GameWorld>.Instance, screen);
        }

        private void BindBattleView(GameWorld world, EftBattleUIScreen screen)
        {
            if (SpeakerIndex.BeginWorld(world)) ClearRaidBindings();
            if (!UnityCompat.SameObject(_subtitleWorld, world))
            {
                if (!ReferenceEquals(_subtitleWorld, null)) OverlaySafety.LeaveWorld();
                SubtitleChannelFonts.ResetGameFontLookup(keepLoaded: true);
                _battleSubtitlePlayback.Clear();
                if (_battleScreen != null) DestroySubtitleView();
                _subtitleWorld = world;
            }
            _battleScreenHidden = screen == null;
            if (UnityCompat.SameObject(_battleScreen, screen) && SubtitleComponent != null && screen != null) return;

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
            var panel = GetVoicePanel();
            if (panel == null) return false;
            panel.Show();
            return panel.IsDebugVisible;
        }

        private DebugTools.DebugPhrasePanel GetVoicePanel()
        {
            if (_debugUiGo != null)
            {
                var existing = _debugUiGo.GetComponent<DebugTools.DebugPhrasePanel>();
                if (existing != null && existing.IsReady) return existing;
                ReleaseVoicePanel();
            }
            _debugUiGo = new GameObject("Subtitle.DebugUI");
            _debugUiGo.hideFlags = HideFlags.DontSave;
            DontDestroyOnLoad(_debugUiGo);
            var panel = _debugUiGo.AddComponent<DebugTools.DebugPhrasePanel>();
            if (panel != null && panel.IsReady) return panel;
            ReleaseVoicePanel();
            return null;
        }

        private void ReleaseVoicePanel()
        {
            if (_debugUiGo == null) return;
            _debugUiGo.SetActive(false);
            Destroy(_debugUiGo);
            _debugUiGo = null;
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
            bool detached = ReferenceEquals(_battleScreen, null) && ReferenceEquals(_subtitleWorld, null);
            if (detached && !SpeakerIndex.HasWorld) return;
            var world = Singleton<GameWorld>.Instance;
            if (!ReferenceEquals(_subtitleWorld, null) && !UnityCompat.SameObject(world, _subtitleWorld))
            {
                if (SpeakerIndex.EndWorld(_subtitleWorld)) ClearRaidBindings();
                DestroySubtitle();
                return;
            }

            // On death/extraction Fika can deactivate BattleUI before enabling
            // its camera. Keep the independent canvas for the lifetime of this
            // raid. A spectator may also join without ever opening BattleUI.
            if (SpeakerIdentity.InCoopRaid(world))
            {
                if (_battleScreen == null && (SubtitleComponent == null || _subtitleWorld == null) &&
                    SubtitleObserver.Read().Spectating)
                    BindBattleView(world, null);
                else if (_battleScreen != null && _subtitleWorld == null)
                    _subtitleWorld = world;
                return;
            }
            if (detached)
            {
                if (SpeakerIndex.EndIfDetached(world))
                {
                    OverlaySafety.LeaveWorld();
                    ClearRaidBindings();
                }
                return;
            }
            if (ReferenceEquals(_battleScreen, null)) return;
            if (_battleScreen == null)
            {
                _battleScreen = null;
                DestroySubtitleView();
                return;
            }
            if (_subtitleWorld == null) _subtitleWorld = world;
            var observer = SubtitleObserver.Read();
            if (!_battleScreenHidden || observer.Spectating) return;
            _battleScreen = null;
            DestroySubtitleView();
        }

        internal static void EndCoopWorld(GameWorld world)
        {
            if (SpeakerIndex.EndWorld(world)) ClearRaidBindings();
            if (Instance != null && UnityCompat.SameObject(Instance._subtitleWorld, world))
                Instance.DestroySubtitle();
        }

        internal void DestroySubtitle()
        {
            OverlaySafety.LeaveWorld();
            _battleScreen = null;
            _subtitleWorld = null;
            SubtitleObserver.Reset();
            _battleSubtitlePlayback.Clear();
            DestroySubtitleView();
            LabRadioPatch.ResetPlaybackState();
        }

        internal static void ClearRaidBindings()
        {
            SubtitleObserver.Reset();
            SubtitlePatch.ClearRaidState();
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


        // Resolve one lazy metadata cache per menu slice, before the first voice.
        // Do not simulate a voice, touch the listener, or roll any random dialogue.
        private bool PrepareDialogueStep()
        {
            if (Settings.EnableSubtitle?.Value != true && Settings.EnableDanmaku?.Value != true &&
                Settings.EnableWorld3D?.Value != true) return false;
            string language = BilingualSubtitles.PrimaryLanguage;
            if (_dialogueLanguage != language || _dialogueGeneration != PhraseSubtitle.Generation)
            {
                _dialogueGeneration = PhraseSubtitle.Generation;
                _dialogueLanguage = language;
                _dialogueStep = 0;
            }
            if (_dialogueStep >= 8 || PhraseSubtitle.FrequentGlyphs == null)
            {
                return false;
            }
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
                        case 4: SubtitleEffectRules.WarmRules(); break;
                        case 5: CharacterDialogue.EnsureLoaded(); break;
                        case 6: StreamerFilter.WarmExisting(); break;
                        case 7: NativeNarration.WarmReferences(); break;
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
            if (OverlaySafety.Poll()) return;
            if (SubtitlePerformance.Enabled)
            {
                if (Settings.ShowDeveloperOptions?.Value != true) SubtitlePerformance.Stop();
                else
                {
                    SubtitlePerformance.Tick();
                    if (SubtitleComponent != null) SubtitleComponent.SampleResources();
                }
            }
            using (SubtitlePerformance.Measure(PerfPart.Observer))
                UpdateBattleObserver();
            if (_battleScreen == null && Time.frameCount >= _nextMenuWarmup)
            {
                // A slow menu frame is a deferral, not the end of the queue.
                // Retry soon without running any preparation on that frame.
                int wait = 60;
                if (Singleton<GameWorld>.Instance == null)
                {
                    if (!_menuPacing.Ready(Time.unscaledDeltaTime)) wait = 2;
                    else if (PrepareDialogueStep() || _fontWarmup.Step(PhraseSubtitle.FrequentGlyphs)) wait = 3;
                }
                _nextMenuWarmup = Time.frameCount + wait;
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

            if (!shouldEnable)
                ReleaseVoicePanel();
            else if (Settings.DebugPanelHotkey != null && Settings.DebugPanelHotkey.Value.IsDown())
            {
                var panel = GetVoicePanel();
                if (panel != null) panel.ToggleVisible();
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
    public sealed class LegacySubtitleDependency : BasePlugin
    {
        public override void Load() { }
    }

}
