using System;
using Subtitle.Api;

namespace Subtitle.Utils
{
    // Session-only test mode. Neither Unity's RNG nor real dialogue selection is touched.
    internal static class DebugDialogueEffects
    {
        private static Random _random;
        private static DialogueEffectKind[] _bag;
        private static int _remaining;
        internal static bool Enabled => _random != null;

        internal static void SetEnabled(bool enabled)
        {
            if (enabled == Enabled) return;
            _random = enabled ? new Random() : null;
            _remaining = 0;
            _bag = enabled ? new[] {
                DialogueEffectKind.Shake, DialogueEffectKind.Blur, DialogueEffectKind.Wave,
                DialogueEffectKind.Jitter, DialogueEffectKind.Pulse, DialogueEffectKind.Breathe
            } : null;
            SubtitlePerformance.TestModeChanged(enabled);
        }

        // Draw without replacement so even a short raid can cover every path.
        private static DialogueEffectKind Draw()
        {
            if (_remaining == 0) _remaining = _bag.Length;
            int slot = _random.Next(_remaining--);
            var kind = _bag[slot];
            _bag[slot] = _bag[_remaining];
            _bag[_remaining] = kind;
            return kind;
        }

        // A real plan may already have masking, styling or extensions. Add only a
        // vertex transform to a private copy in that case, leaving its layers intact.
        internal static SubtitleEffectPlan Apply(SubtitleEffectPlan plan, string body, string prefix = null)
        {
            if (!Enabled || Config.Settings.SubtitleEffectsEnabled?.Value != true || plan?.TestKind > 0)
                return plan;
            if (plan == null)
            {
                int length = SubtitleEffectText.VisibleGlyphCount(body);
                if (length == 0) return null;
                return SubtitleEffectPlan.TestLayer(null, length, SubtitleEffectText.VisibleGlyphCount(prefix), Draw());
            }
            int start = _random.Next(4);
            for (int i = 0; i < 4; i++)
            {
                var kind = (DialogueEffectKind)((int)DialogueEffectKind.Wave + (start + i) % 4);
                if (plan.Layers[(int)kind] == null)
                    return SubtitleEffectPlan.TestLayer(plan, plan.Glyphs.Length, plan.PrefixLength, kind);
            }
            // Even a fully populated plan gets one independent test motion.
            return SubtitleEffectPlan.TestLayer(plan, plan.Glyphs.Length, plan.PrefixLength,
                (DialogueEffectKind)((int)DialogueEffectKind.Wave + start));
        }

        // Direct API, radio and native dialogue can bypass VoicePlayback.
        internal static SubtitleEffectPlan Direct(SubtitleEffectPlan plan, string text)
        {
            if (!Enabled || plan?.TestKind > 0) return plan;
            if (plan != null) return Apply(plan, null);
            BilingualSubtitles.TrySplit(text, out string primary, out _, out string prefix);
            return Apply(null, string.IsNullOrEmpty(prefix) ? primary : primary.Substring(prefix.Length), prefix);
        }
    }
}
