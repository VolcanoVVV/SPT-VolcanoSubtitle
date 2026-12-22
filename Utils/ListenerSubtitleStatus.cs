using System;
using BepInEx.Configuration;
using Comfort.Common;
using EFT;
using EFT.HealthSystem;
using UnityEngine;
#if GAME_3_11
using ContusionEffect = GInterface326;
using StunEffect = GInterface334;
using TremorEffect = GInterface335;
using GameCameraManager = CameraClass;
#elif GAME_4_0
using ContusionEffect = GInterface352;
using StunEffect = GInterface360;
using TremorEffect = GInterface361;
using GameCameraManager = CameraClass;
#else
using ContusionEffect = EFT.HealthSystem.IContusion;
using StunEffect = EFT.HealthSystem.IStun;
using TremorEffect = EFT.HealthSystem.ITremor;
using GameCameraManager = EFT.CameraControl.CameraManager;
#endif

namespace Subtitle.Utils
{
    internal readonly struct SubtitleStatusVisual
    {
        internal readonly Vector2 Motion;
        private readonly bool _tremorActive;
        internal readonly float Ghost;
        internal readonly float Blur;
        internal readonly Vector2 LeftGhostMotion;
        internal readonly Vector2 RightGhostMotion;
        internal readonly float WarpAmplitude;
        internal readonly float WarpPhase;

        internal SubtitleStatusVisual(Vector2 motion, float ghost, float blur, bool tremorActive,
            Vector2 leftGhostMotion, Vector2 rightGhostMotion, float warpAmplitude, float warpPhase)
        {
            Motion = motion;
            _tremorActive = tremorActive;
            Ghost = ghost;
            Blur = blur;
            LeftGhostMotion = leftGhostMotion;
            RightGhostMotion = rightGhostMotion;
            WarpAmplitude = warpAmplitude;
            WarpPhase = warpPhase;
        }

        internal bool HasEffect => _tremorActive || Ghost > .002f || Blur > .002f;
    }

    internal sealed class ListenerSubtitleStatus
    {
        private Player _player;
        private Vector2 _lastHandOffset;
        private float _tremorReleasedAt = -1f;
        private bool _wasTrembling;
        private Camera _camera;
        private CC_Wiggle _wiggle;
        private float _nextWiggleLookup;
        private float _phase;
        private float _stunGhost;
        private float _contusion;
        private float _lastSampleTime = -1f;
        private double _ghostPhase;
        private float _warpPhase;

        [Flags]
        internal enum Probe { Tremor = 1, Stun = 2, Contusion = 4 }

        // Each health lookup is a different closed generic call in EFT.
        // Exercise one read per idle slice without advancing animation state,
        // caching health values or retaining a player across view changes.
        internal static bool Prepare(Probe probe)
        {
            if (Config.Settings.SubtitleEffectsEnabled?.Value != true) return false;
            var player = Singleton<GameWorld>.Instance?.MainPlayer;
            var health = player != null && player.IsYourPlayer ? player.HealthController : null;
            if (health == null || !health.IsAlive) return false;
            switch (probe)
            {
                case Probe.Tremor when Config.Settings.SubtitleTremorEffect?.Value == true:
                    _ = health.FindActiveEffect<TremorEffect>(EBodyPart.Common);
                    break;
                case Probe.Stun when Config.Settings.SubtitleStunEffect?.Value == true:
                    _ = health.FindActiveEffect<StunEffect>(EBodyPart.Common);
                    break;
                case Probe.Contusion when Config.Settings.SubtitleTinnitusBlur?.Value == true:
                    _ = health.FindActiveEffect<ContusionEffect>(EBodyPart.Common);
                    _ = ListenerHearingEffects.ReadLocalTinnitus();
                    break;
                default:
                    return false;
            }
            return true;
        }

        internal SubtitleStatusVisual Read(float now, bool enabled)
        {
            try
            {
                return ReadEffects(now, enabled);
            }
            catch (Exception error)
            {
                Reset(null);
                if (Config.Settings.VoiceEventDebugLog?.Value == true && LogThrottle.Allow("subtitle.status", 10))
                    Plugin.Log?.LogWarning("[Subtitle] Could not read local status effects: " + error.Message);
                return default;
            }
        }

        private SubtitleStatusVisual ReadEffects(float now, bool enabled)
        {
            var player = enabled ? Singleton<GameWorld>.Instance?.MainPlayer : null;
            var health = player != null && player.IsYourPlayer ? player.HealthController : null;
            if (health == null || !health.IsAlive)
            {
                if (_player != null) Reset(null);
                return default;
            }
            if (_player != player) Reset(player);

            float delta = _lastSampleTime >= 0f ? Mathf.Max(0f, now - _lastSampleTime) : 1f;
            _lastSampleTime = now;
            bool tremorEnabled = Config.Settings.SubtitleTremorEffect?.Value == true;
            var tremor = tremorEnabled ? health.FindActiveEffect<TremorEffect>(EBodyPart.Common) : null;
            bool trembling = tremor != null && tremor.State == EEffectState.Started;
            Vector2 shake = Vector2.zero;
            // A disabled effect can still have a release tail. Advance it even while hidden.
            if (trembling || _wasTrembling)
            {
                var offset = ReadTremor(player, trembling, now);
                if (tremorEnabled)
                    shake = offset * ReadTuning(Config.Settings.SubtitleTremorMotionScale, SubtitleStatusAnimation.DefaultTremorMotionScale);
            }

            bool stunEnabled = Config.Settings.SubtitleStunEffect?.Value == true;
            var stun = stunEnabled ? health.FindActiveEffect<StunEffect>(EBodyPart.Common) : null;
            float stunTarget = stun != null && stun.State == EEffectState.Started
                ? SubtitleStatusAnimation.StunGhost(stun.CurrentStrength, stun.CurStateTimeLeft)
                : 0f;
            _stunGhost = stunEnabled ? Mathf.MoveTowards(_stunGhost, stunTarget, delta * 7f) : 0f;

            bool contusionEnabled = Config.Settings.SubtitleTinnitusBlur?.Value == true;
            float contusionTarget = 0f;
            if (contusionEnabled)
            {
                var effect = health.FindActiveEffect<ContusionEffect>(EBodyPart.Common);
                float healthStrength = effect != null && effect.State == EEffectState.Started
                    ? effect.CurrentStrength : 0f;
                contusionTarget = Mathf.Max(SubtitleStatusAnimation.Smooth01(healthStrength),
                    ListenerHearingEffects.ReadLocalTinnitus());
            }
            _contusion = contusionEnabled ? Mathf.MoveTowards(_contusion, contusionTarget, delta * 4.5f) : 0f;

            // Only exact rest is neutral. Sub-threshold values can still affect other renderers.
            // The normal inactive path resets warp but preserves the accumulated ghost phase.
            if (!_wasTrembling && _stunGhost == 0f && _contusion == 0f)
            {
                _warpPhase = 0f;
                return default;
            }
            return ComposeVisual(now, delta, shake, tremorEnabled);
        }

        private SubtitleStatusVisual ComposeVisual(float now, float delta, Vector2 shake, bool tremorEnabled)
        {
            if (_contusion > .002f)
            {
                float sway = ReadTuning(Config.Settings.SubtitleContusionSwayScale, SubtitleStatusAnimation.DefaultContusionSwayScale);
                shake += ReadContusionMotion(now, delta) * (_contusion * sway);
                float warpRate = ReadTuning(Config.Settings.SubtitleContusionWarpRate, SubtitleStatusAnimation.DefaultContusionWarpRate);
                _warpPhase = Mathf.Repeat(_warpPhase + Mathf.Min(delta, .05f) * warpRate * (2f * Mathf.PI), 2f * Mathf.PI);
            }
            else
            {
                _warpPhase = 0f;
            }

            float contusionGhost = _contusion * .7f;
            float ghost = Mathf.Max(_stunGhost, contusionGhost);
            Vector2 leftGhost = Vector2.zero;
            Vector2 rightGhost = Vector2.zero;
            if (ghost > .002f)
            {
                float stunJitter = ReadTuning(Config.Settings.SubtitleStunGhostJitter, SubtitleStatusAnimation.DefaultStunGhostJitter);
                float contusionJitter = ReadTuning(Config.Settings.SubtitleContusionGhostJitter, SubtitleStatusAnimation.DefaultContusionGhostJitter);
                float amplitude = Mathf.Max(_stunGhost * stunJitter, contusionGhost * contusionJitter);
                float rate = ReadTuning(Config.Settings.SubtitleGhostJitterRate, SubtitleStatusAnimation.DefaultGhostJitterRate);
                _ghostPhase += Mathf.Min(delta, .05f) * rate;
                leftGhost = Vector2.ClampMagnitude(new Vector2(SubtitleStatusAnimation.GhostNoise(_ghostPhase, 17),
                    SubtitleStatusAnimation.GhostNoise(_ghostPhase, 73) * .7f), 1f) * amplitude;
                rightGhost = Vector2.ClampMagnitude(new Vector2(SubtitleStatusAnimation.GhostNoise(_ghostPhase, 113),
                    SubtitleStatusAnimation.GhostNoise(_ghostPhase, 191) * .7f), 1f) * amplitude;
            }

            float warp = ReadTuning(Config.Settings.SubtitleContusionWarp, SubtitleStatusAnimation.DefaultContusionWarp);
            return new SubtitleStatusVisual(shake, ghost, _contusion, tremorEnabled && _wasTrembling,
                leftGhost, rightGhost, _contusion * warp, _warpPhase);
        }

        private static float ReadTuning(ConfigEntry<float> entry, float fallback)
        {
            float value = entry?.Value ?? fallback;
            return float.IsNaN(value) || float.IsInfinity(value) ? fallback : value;
        }

        private Vector2 ReadTremor(Player player, bool active, float now)
        {
            if (active)
            {
                _wasTrembling = true;
                _tremorReleasedAt = -1f;
                var animation = player.ProceduralWeaponAnimation;
                var hand = animation?.Shootingg?.CurrentRecoilEffect?.HandRotationRecoilEffect;
                if (animation?.Breath?.TremorOn == true && hand != null)
                {
                    // Offset is the same rotation channel that the game's BreathEffector writes.
                    Vector3 offset = hand.Offset;
                    _lastHandOffset = Vector2.ClampMagnitude(new Vector2(offset.y + offset.z * .22f, -offset.x) * 1.45f, 4f);
                }
                else
                {
                    // Unarmed or native hand sway suppressed, for example during painkiller use.
                    _lastHandOffset = new Vector2(Mathf.Sin(now * 41f), Mathf.Sin(now * 57f)) * .55f;
                }
                return _lastHandOffset;
            }

            if (!_wasTrembling) return Vector2.zero;
            if (_tremorReleasedAt < 0f) _tremorReleasedAt = now;
            float elapsed = now - _tremorReleasedAt;
            float gain = SubtitleStatusAnimation.TremorTail(elapsed);
            if (gain <= 0f)
            {
                _wasTrembling = false;
                return Vector2.zero;
            }
            float angle = elapsed * 42f;
            float sin = Mathf.Sin(angle);
            float cos = Mathf.Cos(angle);
            return new Vector2(_lastHandOffset.x * cos - _lastHandOffset.y * sin,
                _lastHandOffset.x * sin + _lastHandOffset.y * cos) * gain;
        }

        private Vector2 ReadContusionMotion(float now, float delta)
        {
            var camera = GameCameraManager.Instance?.Camera;
            if (camera == null || !camera.isActiveAndEnabled) camera = Camera.main;
            if (_camera != camera || (_wiggle == null && now >= _nextWiggleLookup))
            {
                _camera = camera;
                _wiggle = camera != null ? camera.GetComponent<CC_Wiggle>() : null;
                _nextWiggleLookup = now + 1f;
            }

            bool native = _wiggle != null && _wiggle.isActiveAndEnabled;
            float speed = native ? Mathf.Clamp(_wiggle.speed, .2f, 1.6f) : .8f;
            float gain = native ? Mathf.Lerp(.45f, 1f, Mathf.Clamp01(_wiggle.scale / 8f)) : .7f;
            _phase = Mathf.Repeat(_phase + Mathf.Min(delta, .05f) * (2f + speed * 4f), Mathf.PI * 20f);
            return new Vector2(Mathf.Sin(_phase) * 2.8f, Mathf.Sin(_phase * .7f) * 1.5f) * gain;
        }

        private void Reset(Player player)
        {
            _player = player;
            _wasTrembling = false;
            _tremorReleasedAt = -1f;
            _camera = null;
            _wiggle = null;
            _nextWiggleLookup = 0f;
            _phase = _stunGhost = _contusion = _warpPhase = 0f;
            _ghostPhase = 0d;
            _lastSampleTime = -1f;
        }
    }
}
