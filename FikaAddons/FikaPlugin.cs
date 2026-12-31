using System;
using BepInEx;
using BepInEx.Bootstrap;
using Subtitle.Utils;

namespace Subtitle.Compatibility
{
    [BepInPlugin("com.volcano.subtitle.fika", "Volcano's subtitle fika addons", "1.0.0")]
    [BepInDependency("com.fika.core", "2.4.0")]
    [BepInDependency(Plugin.PluginGuid, "2.4.4")]
    public sealed class FikaSubtitlePlugin : BaseUnityPlugin
    {
        private FikaSession _session;

        // BepInEx 5 attributes specify minimum versions. Do not accept an
        // unrelated client generation solely because its version is higher.
        internal static bool Supports(Version fika, Version core) =>
            fika != null && fika.Major == 2 && fika.Minor == 4 && fika.Build >= 0 &&
            core != null && core.Major == 2 && core.Minor == 4 && core.Build >= 4;

        internal void Awake()
        {
            if (_session != null) return;
            if (!Chainloader.PluginInfos.TryGetValue("com.fika.core", out var fika) ||
                !Chainloader.PluginInfos.TryGetValue(Plugin.PluginGuid, out var core) ||
                !Supports(fika.Metadata.Version, core.Metadata.Version))
            {
                Logger.LogWarning("Requires SPT 4.1, Fika 2.4.x and Volcano Subtitle 2.4.4 or later 2.4.x.");
                return;
            }
            _session = new FikaSession();
            SpeakerIdentity.Coop = _session;
        }

        internal void Start()
        {
            if (_session == null || !ReferenceEquals(SpeakerIdentity.Coop, _session)) return;
            try
            {
                if (_session.Headless) return;
                _session.Subscribe();
                Logger.LogInfo("Fika client enabled. Using replicated roles and public player events.");
            }
            catch (Exception error)
            {
                Disconnect();
                Logger.LogWarning("Fika events unavailable. Using EFT player data: " + error.Message);
            }
        }

        internal void OnDestroy() => Disconnect();

        private void Disconnect()
        {
            if (_session == null) return;
            if (ReferenceEquals(SpeakerIdentity.Coop, _session)) SpeakerIdentity.Coop = null;
            _session.Dispose();
            _session = null;
        }
    }
}
