using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using EFT;
using EFT.UI.Matchmaker;
using EFT.UI.Screens;
using Subtitle.Api;
using Subtitle.Config;
using Subtitle.Utils;
using SubtitleSystem;
using TMPro;
using UI.Subtitles;
using UnityEngine;
using UnityEngine.UI;

namespace Subtitle
{
    internal static class NativeNarration
    {
        private const float LaneGap = 12f;
        private static readonly List<Cue> Cues = new List<Cue>();
        private static readonly List<Artwork> NativeArtwork = new List<Artwork>();
        private static readonly NativeCaptionView Caption = new NativeCaptionView(() => ReserveCaptionSpace());
        private static readonly HashSet<string> Seen = new HashSet<string>(StringComparer.Ordinal);
        private static readonly StringBuilder Lines = new StringBuilder();
        private static Task<NativeNarrationReferences> s_References;
        private static bool s_Engaged;
        private static int s_StyleVersion;

        private sealed class Cue
        {
            internal readonly Behaviour Owner;
            internal readonly TextMeshProUGUI Text;
            internal MatchmakerIntroVideoScreen Intro;
            internal SubtitlesAuthorityController Authority;
            internal Artwork Art;
            internal bool Ended;
            private string[] _keys;
            private string _compiled;
            private string _raw;
            private string _content;
            internal string UnstyledText { get; private set; }
            internal string TraderId { get; private set; }
            private string[] _usedKeys;
            private NativeNarrationReferences _usedReferences;
            private string _usedLanguage;
            private int _usedStyle;
            private bool _usedShowLabel;
            private int? _originalCharacterLimit;

            internal bool IsTraderCue =>
                Authority != null && Authority.CurrentAuthority == ESubtitlesSource.Traders &&
                _keys != null && string.Equals(Text.text, _compiled, StringComparison.Ordinal);

            internal bool IsDialogueCue(DialogueCaptionSession session) => IsTraderCue && session.Matches(_keys);

            internal string ReadMerchantOriginal()
            {
                if (!BilingualSubtitles.Enabled || _keys == null || !string.Equals(Text.text, _compiled, StringComparison.Ordinal)) return null;
                return MerchantOriginals.Find(_keys, LocalizationManager.Instance?.Culture, UnstyledText);
            }

            internal Cue(Behaviour owner, TextMeshProUGUI text)
            {
                Owner = owner;
                Text = text;
            }

            internal void RecordKeys(string[] keys)
            {
                _keys = keys.Length > 0 ? keys : null;
                _compiled = _keys != null ? Text.text : null;
                if (_keys != null && Intro == null) Ended = false;
            }

            internal string Read()
            {
                if (Ended || !Owner.isActiveAndEnabled || !Text.isActiveAndEnabled || Text.canvas == null ||
                    Text.color.a <= .001f || Text.canvasRenderer.GetInheritedAlpha() <= .001f)
                    return null;
                // A retained TMP view can outlive its controller at a screen transition.
                if ((!ReferenceEquals(Intro, null) && (Intro == null || !Intro.isActiveAndEnabled || !Intro._isSubtitlesVisible)) ||
                    (!ReferenceEquals(Authority, null) && (Authority == null || !Authority._isVisible ||
                                                          Authority.CurrentAuthority == ESubtitlesSource.None)))
                    return null;

                string raw = Text.text;
                if (string.IsNullOrWhiteSpace(raw)) return null;
                string[] keys = string.Equals(raw, _compiled, StringComparison.Ordinal) ? _keys : null;
                var references = keys != null ? GetReferences() : null;
                string language = I18n.CurrentLanguage ?? I18n.DefaultLanguage;
                bool showLabel = Settings.SubtitleShowRoleTag?.Value != false;
                if (string.Equals(raw, _raw, StringComparison.Ordinal) && keys == _usedKeys && references == _usedReferences &&
                    language == _usedLanguage && _usedStyle == s_StyleVersion && _usedShowLabel == showLabel) return _content;

                _usedLanguage = language;
                _usedStyle = s_StyleVersion;
                _usedShowLabel = showLabel;
                _raw = raw;
                _usedKeys = keys;
                _usedReferences = references;
                string text = raw.Trim();
                string narrator = I18n.Text("NativeNarration.Label", "旁白");
                string separator = language == "ch" ? "：" : ": ";
                // Wait for key metadata before labelling a potentially named dialogue.
                NativeCaptionText caption;
                if (references != null)
                    caption = references.Annotate(text, keys, language, I18n.Text("Speaker.Player", "玩家"), narrator, separator);
                else if (keys == null)
                    caption = NativeNarrationText.Describe(text, narrator, separator, NativeSpeakerGroup.Narrator);
                else
                    caption = new NativeCaptionText(text, NativeSpeakerGroup.Story);
                UnstyledText = caption.Text;
                TraderId = references?.TraderIdFor(text, keys);
                return _content = caption.Text == null ? null : Format(caption, showLabel);
            }

            internal void MaskText()
            {
                int limit = Text.maxVisibleCharacters;
                _originalCharacterLimit ??= limit;
                if (limit == 0) return;
                _originalCharacterLimit = limit;
                Text.maxVisibleCharacters = 0;
            }

            internal void RestoreText()
            {
                if (_originalCharacterLimit.HasValue && Text != null && Text.maxVisibleCharacters == 0)
                    Text.maxVisibleCharacters = _originalCharacterLimit.Value;
                _originalCharacterLimit = null;
            }
        }

        private sealed class Artwork
        {
            internal readonly Transform Root;
            private readonly HashSet<Graphic> _suppressed = new HashSet<Graphic>();
            private readonly List<Graphic> _graphics = new List<Graphic>();

            internal Artwork(Transform root) { Root = root; }

            internal void Refresh(Transform prompt, Transform video)
            {
                _graphics.Clear();
                foreach (var graphic in Root.GetComponentsInChildren<Graphic>(true))
                {
                    if (graphic == null || (graphic.TryCast<Image>() == null && graphic.TryCast<RawImage>() == null))
                        continue;
                    var node = graphic.transform;
                    if (Caption.Contains(node) || (prompt != null && node.IsChildOf(prompt)) ||
                        (video != null && node.IsChildOf(video))) continue;
                    _graphics.Add(graphic);
                }
                _suppressed.RemoveWhere(graphic =>
                {
                    if (graphic == null) return true;
                    if (_graphics.Contains(graphic)) return false;
                    graphic.enabled = true;
                    return true;
                });
            }

            internal void Mask()
            {
                foreach (var graphic in _graphics)
                {
                    if (graphic == null || !graphic.enabled) continue;
                    _suppressed.Add(graphic);
                    graphic.enabled = false;
                }
            }

            internal void Restore()
            {
                foreach (var graphic in _suppressed)
                    if (graphic != null) graphic.enabled = true;
                _suppressed.Clear();
            }

            internal RectTransform FindFrame(RectTransform text)
            {
                Vector3 center = text.TransformPoint(text.rect.center);
                RectTransform best = null;
                float smallest = float.PositiveInfinity;
                foreach (var graphic in _graphics)
                {
                    if (graphic == null || !graphic.gameObject.activeInHierarchy || (!graphic.enabled && !_suppressed.Contains(graphic))) continue;
                    var frame = graphic.rectTransform;
                    Rect rect = frame.rect;
                    if (!rect.Contains((Vector2)frame.InverseTransformPoint(center)) ||
                        rect.width < text.rect.width * .55f || rect.height < 4f || rect.height > Screen.height * .35f)
                        continue;

                    float area = rect.width * rect.height;
                    if (area >= smallest) continue;
                    best = frame;
                    smallest = area;
                }
                return best;
            }
        }

        private static Artwork RegisterArtwork(Transform root, Transform prompt = null, Transform video = null)
        {
            if (root == null || root == prompt || root == video) return null;
            var artwork = NativeArtwork.Find(candidate => candidate.Root == root);
            if (artwork == null)
            {
                artwork = new Artwork(root);
                NativeArtwork.Add(artwork);
            }
            artwork.Refresh(prompt, video);
            return artwork;
        }

        private static Cue Register(Behaviour owner, TMP_Text field)
        {
            if (owner == null || field == null) return null;
            var text = field.TryCast<TextMeshProUGUI>();
            if (text == null) return null;
            var cue = Cues.Find(candidate => candidate.Text == text);
            if (cue != null) return cue;
            cue = new Cue(owner, text);
            Cues.Add(cue);
            return cue;
        }

        internal static void Compiled(EFT.UI.SubtitlesView view, string[] keys)
        {
            var cue = Register(view, view._textField);
            if (cue == null) return;
            cue.Art ??= RegisterArtwork(view.transform);
            cue.RecordKeys(keys);
            // 5.0 inlines Init, SetVisible and StopSubtitles. Bind the matching
            // view here too and read the controller's live state in Cue.Read.
            if (cue.Authority == null && cue.Intro == null)
            {
                var authority = EFT.UI.ItemUiContext.Instance?.SubtitlesController;
                if (authority != null && authority._subtitlesView == view) ObserveAuthority(authority);
            }
        }

        internal static void ObserveAuthority(SubtitlesAuthorityController authority)
        {
            var root = authority._subtitlesRoot;
            var art = root != null ? RegisterArtwork(root.transform) : null;
            var view = authority._subtitlesView;
            if (view == null) return;
            var cue = Register(view, view._textField);
            if (cue == null) return;
            cue.Authority = authority;
            cue.Art = art ?? cue.Art;
        }

        internal static void ObserveIntro(MatchmakerIntroVideoScreen screen, bool? opened)
        {
            var root = screen._subtitlesCanvas;
            var prompt = screen._subtitlesToggleCanvas;
            var video = screen._videoCanvas;
            var art = root != null ? RegisterArtwork(root.transform,
                prompt != null ? prompt.transform : null, video != null ? video.transform : null) : null;
            var view = screen._subtitlesView;
            if (view == null) return;
            var cue = Register(view, view._textField);
            if (cue == null) return;
            if (cue.Intro != screen) cue.Ended = false;
            cue.Intro = screen;
            cue.Art = art ?? cue.Art;
            if (opened.HasValue) cue.Ended = !opened.Value;
        }

        internal static void ObserveSequence(EFT.AnimationSequencePlayer.SubtitleHandler handler, bool ended = false)
        {
            var root = handler._layoutRoot;
            var art = root != null ? RegisterArtwork(root) : null;
            var cue = Register(handler, handler._subtitle);
            if (cue == null) return;
            cue.Art = art ?? cue.Art;
            cue.Ended = ended;
        }

        internal static void InvalidateStyle()
        {
            s_StyleVersion++;
            Caption.Invalidate();
        }

        internal static void Update()
        {
            try
            {
                if (Cues.Count == 0 && NativeArtwork.Count == 0 && !s_Engaged &&
                    DialogueCaptionSession.Current == null && DialogueCaptionSession.TraderPresenter == null) return;
                Cues.RemoveAll(cue =>
                {
                    if (cue.Owner != null && cue.Text != null) return false;
                    cue.RestoreText();
                    return true;
                });
                NativeArtwork.RemoveAll(art => art.Root == null);
                bool replace = Settings.ReplaceNativeSubtitles?.Value == true;
                var dialogue = DialogueCaptionSession.Current;
                var trader = DialogueCaptionSession.TraderPresenter;
                if (!replace && dialogue == null && trader == null)
                {
                    Release();
                    return;
                }

                Lines.Clear();
                Seen.Clear();
                string firstLine = null;
                Cue lead = null;
                Cue redirected = null;
                bool presentedTrader = false;
                bool showNative = EftScreenManager.Instance?.CheckCurrentScreen(EEftScreenType.MainMenu) != true;
                bool showDialogue = dialogue != null && (showNative || dialogue.HasWindowPresenter);
                bool showTrader = trader != null && dialogue == null;
                if (showNative || showDialogue || showTrader)
                {
                    foreach (var cue in Cues)
                    {
                        bool canRedirect = redirected == null && showDialogue && cue.IsDialogueCue(dialogue);
                        bool canPresentTrader = redirected == null && showTrader && cue.IsTraderCue;
                        if ((!replace || !showNative) && !canRedirect && !canPresentTrader) continue;
                        var text = cue.Read();
                        if (text == null) continue;
                        string original = cue.ReadMerchantOriginal();
                        text = NativeNarrationText.AddOriginal(text, original);
                        if (canRedirect && dialogue.PresentCue(text, cue.UnstyledText, cue.Text, cue.TraderId, original))
                        {
                            redirected = cue;
                            continue;
                        }
                        if (canPresentTrader && trader.PresentCue(text, cue.UnstyledText, cue.Text, cue.TraderId, original))
                        {
                            redirected = cue;
                            presentedTrader = true;
                            continue;
                        }
                        if (!showNative || !replace || !Seen.Add(cue.UnstyledText)) continue;
                        if (lead == null || (lead.Intro == null && cue.Intro != null)) lead = cue;
                        if (firstLine == null) firstLine = text;
                        else
                        {
                            if (Lines.Length == 0) Lines.Append(firstLine);
                            Lines.Append('\n').Append(text);
                        }
                    }
                }
                if (showDialogue) dialogue.FinishFrame(redirected != null);
                else dialogue?.Clear();
                if (!presentedTrader) trader?.Clear();

                // The pause menu intentionally hides native captions. In a visible scene, keep
                // them unless the replacement has a valid rendered area for this frame.
                bool maskNative = replace && !showNative;
                if (lead != null)
                    maskNative = Caption.Present(lead.Text, lead.Art?.FindFrame(lead.Text.rectTransform),
                                                  Lines.Length == 0 ? firstLine : Lines.ToString()) &&
                                 ReserveCaptionSpace();
                if (lead == null || !maskNative) Hide();

                if (maskNative || redirected != null || s_Engaged)
                {
                    s_Engaged = maskNative || redirected != null;
                    foreach (var cue in Cues)
                    {
                        if (maskNative || cue == redirected) cue.MaskText();
                        else cue.RestoreText();
                    }
                    foreach (var art in NativeArtwork)
                    {
                        if (maskNative || art == redirected?.Art) art.Mask();
                        else art.Restore();
                    }
                }
            }
            catch (Exception error)
            {
                Release();
                DialogueCaptionSession.Current?.Clear();
                DialogueCaptionSession.TraderPresenter?.Clear();
                if (LogThrottle.Allow("native.subtitle.render", 30)) Plugin.Log?.LogWarning("[Native narration] " + error);
            }
        }

        private static bool ReserveCaptionSpace()
        {
            bool hasBounds = Caption.TryGetScreenBounds(out float bottom, out float top);
            SubtitleManager.Instance?.ReserveNativeNarrationSpace(hasBounds ? bottom - LaneGap : 0f, hasBounds ? top + LaneGap : 0f);
            return hasBounds;
        }

        private static void Hide()
        {
            Caption.Hide();
            SubtitleManager.Instance?.ReserveNativeNarrationSpace(0f, 0f);
        }

        private static void Release()
        {
            Hide();
            if (!s_Engaged) return;
            s_Engaged = false;
            foreach (var cue in Cues) cue.RestoreText();
            foreach (var art in NativeArtwork) art.Restore();
        }

        internal static void WarmReferences()
        {
            if (Settings.ReplaceNativeSubtitles?.Value == true) GetReferences();
        }

        private static NativeNarrationReferences GetReferences()
        {
            if (s_References == null)
            {
                string directory = Path.Combine(BepInEx.Paths.GameRootPath, "SPT_Runtime", "SPT_Data", "database", "locales", "global");
                s_References = Task.Run(() => NativeNarrationReferences.Load(directory));
            }
            return s_References.IsCompletedSuccessfully ? s_References.Result : null;
        }

        internal static string FormatNarratorPreview(string content, bool showLabel)
        {
            string separator = I18n.CurrentLanguage == "ch" ? "：" : ": ";
            return Format(NativeNarrationText.Describe(content, I18n.Text("NativeNarration.Label", "旁白"),
                separator, NativeSpeakerGroup.Narrator), showLabel);
        }

        private static string Format(NativeCaptionText caption, bool showLabel)
        {
            var body = Settings.GetTextColor(Settings.RoleKind.Narrator, Settings.Channel.Subtitle);
            return NativeNarrationText.Format(caption, showLabel, LabelColor, ColorUtility.ToHtmlStringRGBA(body));
        }

        private static string LabelColor(NativeSpeakerGroup group)
        {
            var narrator = Settings.GetRoleColor(Settings.RoleKind.Narrator, Settings.Channel.Subtitle);
            Color color = group switch
            {
                NativeSpeakerGroup.Story => Settings.SubRole_NativeStory?.Value ?? narrator,
                NativeSpeakerGroup.Merchant => Settings.SubRole_NativeMerchant?.Value ?? narrator,
                NativeSpeakerGroup.Player => Settings.GetRoleColor(Settings.RoleKind.Player, Settings.Channel.Subtitle),
                NativeSpeakerGroup.Laboratory => Settings.SubRole_LabAnnouncer?.Value ?? narrator,
                _ => narrator
            };
            return ColorUtility.ToHtmlStringRGBA(color);
        }
    }
}
