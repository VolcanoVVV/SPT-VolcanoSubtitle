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
            // The ranking covers the primary voice tables only. Keep the original
            // alphabet separate so it never displaces frequent primary glyphs.
            private const string English = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";
            private const string Russian = "абвгдеёжзийклмнопрстуфхцчшщъыьэюяАБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯ";
            private string _ranking, _chineseFile, _russianFile, _westernFile;
            private string _glyphs, _language;
            private BilingualMode _mode;
            private TMP_FontAsset _western, _chinese, _russian;
            private int _offset;

            internal bool Step(Settings.Channel channel, string ranking)
            {
                string chinese = Settings.GetChannelChineseFont(channel);
                string russian = SubtitleChannelFonts.RussianFile(channel);
                string western = Settings.GetChannelWesternFont(channel);
                string language = BilingualSubtitles.PrimaryLanguage;
                var mode = BilingualSubtitles.Mode(channel);
                if (!ReferenceEquals(_ranking, ranking) || chinese != _chineseFile || western != _westernFile ||
                    russian != _russianFile || language != _language || mode != _mode)
                {
                    _ranking = ranking;
                    _language = language;
                    _mode = mode;
                    _chineseFile = chinese;
                    _russianFile = russian;
                    _westernFile = western;
                    _offset = 0;
                    // Resolve in a separate frame. The first bind can create a raw font asset.
                    using (SubtitlePerformance.Measure(PerfPart.MenuGlyphs))
                    {
                        _glyphs = ranking;
                        if (BilingualSubtitles.ShouldShow(mode, language, "en")) _glyphs += English;
                        if (BilingualSubtitles.ShouldShow(mode, language, "ru")) _glyphs += Russian;
                        SubtitleChannelFonts.ResolveFonts(channel, ranking, chinese, western, null,
                            out _western, out _chinese);
                        _russian = SubtitleChannelFonts.ResolveRussian(russian, _western);
                        if (_chinese != null && _chinese.material == null) _chinese = _western;
                    }
                    return true;
                }
                if (_offset >= _glyphs.Length) return false;
                using (SubtitlePerformance.Measure(PerfPart.MenuGlyphs))
                {
                    int count = Math.Min(BatchSize, _glyphs.Length - _offset);
                    SubtitleChannelFonts.PrepareGlyphs(_glyphs.Substring(_offset, count), _western, _chinese, preload: true, russian: _russian);
                    _offset += count;
                    if (_offset == _glyphs.Length) _western = _chinese = _russian = null;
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
