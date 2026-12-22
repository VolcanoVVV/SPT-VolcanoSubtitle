using Comfort.Common;
using EFT;
using Subtitle.Config;
using Subtitle.Utils;
using UnityEngine;

namespace SubtitleSystem
{
    public partial class SubtitleManager
    {
        private readonly CombatSubtitleVisibility _combatVisibility = new CombatSubtitleVisibility();
        private Player.FirearmController _shotSource;
        private CanvasGroup _stackCombatGroup;

        internal float CombatStackOpacity => _combatVisibility.StackOpacity;

        private void UpdateCombatVisibility()
        {
            var player = Settings.CombatSubtitleEnabled.Value ? Singleton<GameWorld>.Instance?.MainPlayer : null;
            bool localPlayer = player != null && player.IsYourPlayer && player.HealthController?.IsAlive == true;
            Player.FirearmController firearm = null;
            if (localPlayer)
            {
#if GAME_IL2CPP
                firearm = player.HandsController?.TryCast<Player.FirearmController>();
#else
                firearm = player.HandsController as Player.FirearmController;
#endif
            }

            bool trackFire = Settings.CombatSubtitleOnFire.Value &&
                (Settings.CombatSubtitleStack.Value != CombatSubtitleMode.Off ||
                    Settings.CombatSubtitleDanmaku.Value != CombatSubtitleMode.Off ||
                    Settings.CombatSubtitleWorld3D.Value != CombatSubtitleMode.Off);
            SetShotSource(trackFire ? firearm : null);
            if (!localPlayer)
            {
                _combatVisibility.Reset();
            }
            else
            {
                float now = Time.unscaledTime;
                bool active = firearm != null && (firearm.IsAiming ||
                    (trackFire && _combatVisibility.IsSustainedFire(now, Settings.CombatSubtitleFireDelay.Value)));
                _combatVisibility.Update(now, active, Settings.CombatSubtitleStack.Value, Settings.CombatSubtitleDanmaku.Value,
                    Settings.CombatSubtitleWorld3D.Value, Settings.CombatSubtitleOpacity.Value / 100f,
                    Settings.CombatSubtitleFadeOut.Value, Settings.CombatSubtitleFadeIn.Value);
            }

            ApplyCombatOpacity();
        }

        internal void RestorePlaybackVisibility()
        {
            SyncHudVisibility();
            _canvas?.RestoreVisibility();
            _combatVisibility.Reset();
            ApplyCombatOpacity();
        }

        private void ApplyCombatOpacity()
        {
            if (_stackCombatGroup != null && _stackCombatGroup.alpha != CombatStackOpacity)
                _stackCombatGroup.alpha = CombatStackOpacity;
            if (_danmakuGroup != null && _danmakuGroup.alpha != _combatVisibility.DanmakuOpacity)
                _danmakuGroup.alpha = _combatVisibility.DanmakuOpacity;
        }

        private void SetShotSource(Player.FirearmController firearm)
        {
            if (UnityCompat.SameObject(_shotSource, firearm)) return;

            if (_shotSource != null) _shotSource.OnShot -= RecordCombatShot;
            _combatVisibility.ResetFire();
            _shotSource = firearm;
            if (_shotSource != null) _shotSource.OnShot += RecordCombatShot;
        }

        private void RecordCombatShot() => _combatVisibility.RecordShot(Time.unscaledTime);

        private void ResetCombatVisibility()
        {
            SetShotSource(null);
            _combatVisibility.Reset();
        }
    }
}
