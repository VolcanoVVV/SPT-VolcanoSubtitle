using System;
using Subtitle.Patch;
using Subtitle.Utils;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace Subtitle
{
    public partial class Plugin
    {
        private static void RegisterUnityComponents()
        {
            ClassInjector.RegisterTypeInIl2Cpp<SubtitleSystem.SubtitleManager>();
            SubtitleSystem.SubtitleManager.RegisterLineComponents();
            ClassInjector.RegisterTypeInIl2Cpp<SettingsUI.SettingsWindow>();
            ClassInjector.RegisterTypeInIl2Cpp<SettingsUI.SettingsPreviewPanel>();
            ClassInjector.RegisterTypeInIl2Cpp<Config.PhraseFilterPanel>();
            ClassInjector.RegisterTypeInIl2Cpp<DebugTools.DebugPhrasePanel>();
            DebugTools.DebugPhrasePanel.RegisterAudioCaptureComponent();
            ClassInjector.RegisterTypeInIl2Cpp<DebugTools.DebugDiagnosticsPanel>();
            ClassInjector.RegisterTypeInIl2Cpp<UIStateListener>();
        }

        private static void EnableIl2CppPatches()
        {
            EnablePatch<LabQueuePatch>();
            EnablePatch<RaidBattleScreenPatch>();
            EnablePatch<HideoutBattleScreenPatch>();
            EnablePatch<VoiceDebugInputPatch>();
            EnablePatch<NativeSubtitlesViewPatch>();
            EnablePatch<MerchantBilingualPatch>();
            EnablePatch<NativeAuthorityPatch>();
            EnablePatch<NativeAuthorityAsyncPatch>();
            EnablePatch<NativeIntroActionPatch>();
            EnablePatch<NativeIntroControllerPatch>();
            EnablePatch<NativeIntroVisiblePatch>();
            EnablePatch<NativeIntroClosePatch>();
            EnablePatch<NativeIntroErrorPatch>();
            EnablePatch<NativeSequenceAwakePatch>();
            EnablePatch<NativeSequenceChangedPatch>();
            EnablePatch<NativeSequenceDestroyedPatch>();
            EnablePatch<NativeQueueBroadcastPatch>();
            EnablePatch<NativeAdvancedBroadcastPatch>();
        }

        public sealed class SubtitleUpdateBehaviour : MonoBehaviour
        {
            public SubtitleUpdateBehaviour(IntPtr pointer) : base(pointer) { }

            private void Update() => Instance?.Update();
            private void OnDisable() => Subtitle.Utils.OverlaySafety.Recover("plugin disabled");
            private void LateUpdate()
            {
                using (SubtitlePerformance.Measure(PerfPart.NativeCaptions))
                {
                    NativeNarration.Update();
                    NativeBroadcastDedup.Update();
                }
            }
        }
    }
}
