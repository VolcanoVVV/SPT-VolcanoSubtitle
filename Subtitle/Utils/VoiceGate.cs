namespace Subtitle.Utils
{
    internal static class VoiceGate
    {
        internal static bool NeedsHearing(bool subtitle, bool danmaku, bool bubble, bool fixedSubtitle,
            bool fixedDanmaku, bool fixedBubble) =>
            (subtitle && !fixedSubtitle) || (danmaku && !fixedDanmaku) || (bubble && !fixedBubble);

        // A diagnostic audition may need to explain why the 3D anchor is unavailable.
        internal static bool CanResolve(bool subtitle, bool danmaku, bool bubble, bool subInRange,
            bool dmInRange, bool bubbleInRange, bool hideSelf, bool hasSpeaker, bool detailed) =>
            (subtitle && subInRange) || (danmaku && dmInRange) ||
            (bubble && bubbleInRange && !hideSelf && (hasSpeaker || detailed));

        internal static void CheckCooldown(bool enabled, int seconds, float elapsed, ref bool allowed, ref string reason)
        {
            if (!enabled)
            {
                allowed = false;
                reason = "FILTER: infected phrases disabled";
            }
            if (seconds > 0 && elapsed < seconds)
            {
                allowed = false;
                reason = "FILTER: infected cooldown";
            }
        }
    }
}
