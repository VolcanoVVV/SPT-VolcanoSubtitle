using System;
using System.Collections.Generic;
using Subtitle.Config;
using Subtitle.Utils;
using SubtitleSystem;
using TMPro;
using UnityEngine;

namespace Subtitle.Api
{
    /// <summary>A localized dialogue cue, with an optional, independently filtered original line.</summary>
    public readonly struct DialogueCaption
    {
        public TextMeshProUGUI Source { get; }
        public string TraderId { get; }
        public string Speaker { get; }
        public string Body { get; }
        public string Original { get; }

        internal DialogueCaption(TextMeshProUGUI source, string traderId, string speaker, string body, string original)
        {
            Source = source;
            TraderId = traderId;
            Speaker = speaker;
            Body = body;
            Original = original;
        }
    }

    /// <summary>One local dialogue view. Use on Unity's main thread.</summary>
    public sealed class DialogueCaptionSession : IDisposable
    {
        public const int ApiVersion = 5;
        private readonly HashSet<string> _cueKeys = new HashSet<string>(StringComparer.Ordinal);
        private readonly Func<string, string, bool> _presenter;
        private readonly Func<TextMeshProUGUI, string, string, string, bool> _traderPresenter;
        private readonly Func<DialogueCaption, bool> _captionPresenter;
        private readonly Action _clearPresenter;
        private readonly bool _acceptUnmappedTraderCues;
        private readonly bool _traderRegistration;
        private SubtitleManager _manager;
        private long _sequence;
        private string _presented;
        private string _speaker;
        private string _fallback;
        private bool _active = true;
        private float _retryAfter;
        private bool _presentedInView;
        private string _lastCue;
        private string _lastSpeaker;
        private string _lastBody;

        internal static DialogueCaptionSession Current { get; private set; }
        internal static DialogueCaptionSession TraderPresenter { get; private set; }

        public DialogueCaptionSession()
        {
            Current?.Dispose();
            Current = this;
        }

        /// <summary>Use a window-owned renderer. The two arguments are speaker and body.</summary>
        public DialogueCaptionSession(Func<string, string, bool> presenter, Action clearPresenter)
        {
            _presenter = presenter ?? throw new ArgumentNullException(nameof(presenter));
            _clearPresenter = clearPresenter ?? throw new ArgumentNullException(nameof(clearPresenter));
            Current?.Dispose();
            Current = this;
        }

        public DialogueCaptionSession(Func<string, string, bool> presenter, Action clearPresenter,
            bool acceptUnmappedTraderCues) : this(presenter, clearPresenter)
        {
            _acceptUnmappedTraderCues = acceptUnmappedTraderCues;
        }

        private DialogueCaptionSession(Func<TextMeshProUGUI, string, string, string, bool> present, Action clear)
        {
            _traderPresenter = present ?? throw new ArgumentNullException(nameof(present));
            _clearPresenter = clear ?? throw new ArgumentNullException(nameof(clear));
            _traderRegistration = true;
        }

        private DialogueCaptionSession(Func<DialogueCaption, bool> present, Action clear,
            bool traderRegistration, bool acceptUnmappedTraderCues)
        {
            _captionPresenter = present ?? throw new ArgumentNullException(nameof(present));
            _clearPresenter = clear ?? throw new ArgumentNullException(nameof(clear));
            _traderRegistration = traderRegistration;
            _acceptUnmappedTraderCues = acceptUnmappedTraderCues;
        }

        /// <summary>Open a window-owned session that receives primary and original text separately.</summary>
        public static DialogueCaptionSession CreateCaptionPresenter(Func<DialogueCaption, bool> present, Action clear,
            bool acceptUnmappedTraderCues = false)
        {
            var session = new DialogueCaptionSession(present, clear, false, acceptUnmappedTraderCues);
            Current?.Dispose();
            Current = session;
            return session;
        }

        /// <summary>Present timed trader cues outside a dialogue window, including their optional original text.</summary>
        public static IDisposable RegisterTraderCaptionPresenter(Func<DialogueCaption, bool> present, Action clear)
        {
            var registration = new DialogueCaptionSession(present, clear, true, false);
            TraderPresenter?.Dispose();
            TraderPresenter = registration;
            return registration;
        }

        /// <summary>Prefer this renderer for trader subtitle cues outside a dialog window.</summary>
        public static IDisposable RegisterTraderPresenter(Func<TextMeshProUGUI, string, string, bool> present, Action clear)
        {
            if (present == null) throw new ArgumentNullException(nameof(present));
            return RegisterTraderPresenter((source, _, speaker, body) => present(source, speaker, body), clear);
        }

        /// <summary>Passes source text, known trader ID, speaker name and body to the renderer.</summary>
        public static IDisposable RegisterTraderPresenter(Func<TextMeshProUGUI, string, string, string, bool> present, Action clear)
        {
            var registration = new DialogueCaptionSession(present, clear);
            TraderPresenter?.Dispose();
            TraderPresenter = registration;
            return registration;
        }

        internal bool HasWindowPresenter => _presenter != null || (_captionPresenter != null && !_traderRegistration);

        public bool IsPresentationEnabled => _active && Settings.EnableSubtitle?.Value == true;

        public bool HasVisibleSubtitle => IsPresentationEnabled &&
            (HasWindowPresenter || _traderRegistration ? _presentedInView :
                _manager != null && _manager.CanPresentDialogue && _manager.HasDialogueLine(_sequence));

        public void SetLine(string speaker, string fallbackText, string[] nativeCueKeys)
        {
            if (!_active) return;
            Clear();
            _retryAfter = 0;
            _speaker = speaker;
            _fallback = fallbackText;
            _cueKeys.Clear();
            if (nativeCueKeys != null)
                foreach (string key in nativeCueKeys)
                    if (!string.IsNullOrEmpty(key)) _cueKeys.Add(key);
            if (HasWindowPresenter) FinishFrame(false);
        }

        internal bool Matches(string[] keys)
        {
            if (!_active || keys == null || keys.Length == 0) return false;
            if (_acceptUnmappedTraderCues && _cueKeys.Count == 0) return true;
            foreach (string key in keys)
                if (!_cueKeys.Contains(key)) return false;
            return true;
        }

        internal void FinishFrame(bool displayedNative)
        {
            if (displayedNative) return;
            if (string.IsNullOrWhiteSpace(_fallback))
            {
                Clear();
                return;
            }
            if (HasWindowPresenter)
            {
                PresentInWindow(_speaker, _fallback);
                return;
            }
            string prefix = Settings.SubtitleShowRoleTag?.Value == false || string.IsNullOrWhiteSpace(_speaker)
                ? string.Empty
                : _speaker.Replace('<', '＜').Replace('>', '＞') + (I18n.CurrentLanguage == "ch" ? "：" : ": ");
            Present(prefix + _fallback);
        }

        internal bool PresentCue(string formatted, string unstyled, TextMeshProUGUI source = null,
            string traderId = null, string original = null)
        {
            if (!HasWindowPresenter && !_traderRegistration) return Present(formatted, alreadyFiltered: true);
            if (string.IsNullOrWhiteSpace(unstyled)) return false;
            if (_lastCue != unstyled)
            {
                _lastCue = unstyled;
                _lastSpeaker = null;
                _lastBody = unstyled;
                int firstBreak = unstyled.IndexOf('\n');
                string firstLine = firstBreak >= 0 ? unstyled.Substring(0, firstBreak) : unstyled;
                if (NativeNarrationText.TryReadSpeaker(firstLine, out string label, out int prefixLength))
                {
                    _lastSpeaker = label.TrimEnd(':', '：');
                    _lastBody = unstyled.Substring(prefixLength).TrimStart();
                }
            }
            return PresentInWindow(_lastSpeaker ?? _speaker, _lastBody, source, traderId, original);
        }

        private bool PresentInWindow(string speaker, string body, TextMeshProUGUI source = null,
            string traderId = null, string original = null)
        {
            if (!_active || Settings.EnableSubtitle?.Value != true)
            {
                Clear();
                return false;
            }
            string name = Settings.SubtitleShowRoleTag?.Value == false ? null : speaker;
            string filtered = StreamerFilter.ApplyToRichText(body);
            bool accepted = false;
            try
            {
                if (_captionPresenter != null)
                    accepted = _captionPresenter(new DialogueCaption(source, traderId, name, filtered, original));
                else if (_traderPresenter != null)
                    accepted = _traderPresenter(source, traderId, name, filtered);
                else
                    accepted = _presenter(name, filtered);
            }
            catch (Exception error) { ReportPresenterError(error); }
            if (accepted)
            {
                _presentedInView = true;
                return true;
            }
            Clear();
            return false;
        }

        private bool Present(string text, bool alreadyFiltered = false)
        {
            if (!_active || Settings.EnableSubtitle?.Value != true)
            {
                Clear();
                return false;
            }
            if (HasVisibleSubtitle && string.Equals(_presented, text, StringComparison.Ordinal)) return true;
            if (Time.unscaledTime < _retryAfter) return false;
            Clear();
            var manager = SubtitleManager.Instance;
            if (manager == null || !manager.CanPresentDialogue ||
                !manager.TryAddSubtitle(alreadyFiltered ? text : StreamerFilter.ApplyToRichText(text),
                    Settings.GetTextColor(Settings.RoleKind.Narrator, Settings.Channel.Subtitle),
                    float.PositiveInfinity, Settings.RoleKind.Narrator, null, out _sequence))
            {
                _retryAfter = Time.unscaledTime + .15f;
                return false;
            }
            _manager = manager;
            _presented = text;
            return true;
        }

        internal void Clear()
        {
            if (_presentedInView)
            {
                _presentedInView = false;
                try { _clearPresenter(); }
                catch (Exception error) { ReportPresenterError(error); }
            }
            if (_manager != null) _manager.RemoveDialogueLine(_sequence);
            _manager = null;
            _presented = null;
            _sequence = 0;
        }

        private static void ReportPresenterError(Exception error)
        {
            if (LogThrottle.Allow("dialogue.caption.presenter", 10))
                Plugin.Log?.LogWarning("[Dialogue captions] " + error);
        }

        public void Dispose()
        {
            _active = false;
            if (ReferenceEquals(Current, this)) Current = null;
            if (ReferenceEquals(TraderPresenter, this)) TraderPresenter = null;
            Clear();
        }
    }
}
