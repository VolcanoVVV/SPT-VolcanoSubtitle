using System;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using Subtitle.Utils;

namespace Subtitle.Compatibility
{
    [BepInPlugin("com.volcano.subtitle.fika", "Volcano Subtitle - Fika Addons", "1.0.0")]
    // BepInEx 6 treats a bare version as an exact match. Fika's public API
    // and the subtitle client bridge have separate compatibility windows.
    [BepInDependency("com.fika.core", ">=3.0.0 <4.0.0")]
    [BepInDependency(Plugin.PluginGuid, ">=2.4.4 <2.5.0")]
    public sealed class FikaSubtitlePlugin : BasePlugin
    {
        private readonly FikaSession _session = new();

        public override void Load()
        {
            SpeakerIdentity.Coop = _session;
            IL2CPPChainloader.Instance.Finished += Start;
        }

        private void Start()
        {
            IL2CPPChainloader.Instance.Finished -= Start;
            try
            {
                if (!ReferenceEquals(SpeakerIdentity.Coop, _session) || _session.Headless) return;
                _session.Subscribe();
                Log.LogInfo("Fika client enabled. Using replicated roles and public player events.");
            }
            catch (Exception error)
            {
                if (ReferenceEquals(SpeakerIdentity.Coop, _session)) SpeakerIdentity.Coop = null;
                _session.Dispose();
                Log.LogWarning("Fika events unavailable, using EFT player data: " + error);
            }
        }

        public override bool Unload()
        {
            IL2CPPChainloader.Instance.Finished -= Start;
            if (ReferenceEquals(SpeakerIdentity.Coop, _session)) SpeakerIdentity.Coop = null;
            _session.Dispose();
            return true;
        }
    }
}
