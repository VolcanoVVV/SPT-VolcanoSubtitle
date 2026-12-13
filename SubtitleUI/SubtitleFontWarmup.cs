using System;
using Subtitle.Config;
using Subtitle.Utils;
using TMPro;

namespace SubtitleSystem
{
    // Only approached from the main thread outside a game world. The locale
    // worker publishes an immutable list, so playback never waits for this pass.
    internal sealed class SubtitleFontWarmup
    {
        private const int BatchSize = 8;
        private readonly ChannelState _subtitle = new ChannelState();
        private readonly ChannelState _bubble = new ChannelState();
        private readonly ChannelState _danmaku = new ChannelState();

        private sealed class ChannelState
        {
            private string _ranking, _chineseFile, _westernFile;
            private TMP_FontAsset _western, _chinese;
            private int _offset;

            internal bool Step(Settings.Channel channel, string ranking)
            {
                string chinese = Settings.GetChannelChineseFont(channel);
                string western = Settings.GetChannelWesternFont(channel);
                if (!ReferenceEquals(_ranking, ranking) || chinese != _chineseFile || western != _westernFile)
                {
                    _ranking = ranking;
                    _chineseFile = chinese;
                    _westernFile = western;
                    _offset = 0;
                    // Resolve in a separate frame. The first bind can create a raw font asset.
                    using (SubtitlePerformance.Measure(PerfPart.MenuGlyphs))
                    {
                        SubtitleChannelFonts.ResolveFonts(chinese, western, Settings.GetLegacyChannelFontSpec(channel),
                            out _western, out _chinese);
                        if (_chinese == null || _chinese.material == null) _chinese = _western;
                    }
                    return true;
                }
                if (_offset >= ranking.Length) return false;
                using (SubtitlePerformance.Measure(PerfPart.MenuGlyphs))
                {
                    int count = Math.Min(BatchSize, ranking.Length - _offset);
                    SubtitleChannelFonts.PrepareGlyphs(ranking.Substring(_offset, count), _western, _chinese, preload: true);
                    _offset += count;
                    if (_offset == ranking.Length) _western = _chinese = null;
                }
                return true;
            }
        }

        private bool _failed;
        internal bool Step(string ranking)
        {
            if (_failed || string.IsNullOrEmpty(ranking)) return false;
            try
            {
                // Do not prime the game font lookup cache before TMP is ready.
                if (TMP_Settings.defaultFontAsset == null) return false;
                return (Settings.EnableSubtitle?.Value == true && _subtitle.Step(Settings.Channel.Subtitle, ranking)) ||
                    (Settings.EnableWorld3D?.Value == true && _bubble.Step(Settings.Channel.World3D, ranking)) ||
                    (Settings.EnableDanmaku?.Value == true && _danmaku.Step(Settings.Channel.Danmaku, ranking));
            }
            catch (Exception e)
            {
                _failed = true;
                Subtitle.Plugin.Log?.LogWarning("Menu glyph preparation stopped: " + e.Message);
                return false;
            }
        }
    }
}
