using System;
using System.Collections.Generic;
using Subtitle.Config;
using Subtitle.Utils;
using UnityEngine;
using UnityEngine.UI;

namespace Subtitle.SettingsUI
{
    public partial class SettingsWindow
    {
        internal static readonly Color ShellBase = new Color(.074f,.094f,.097f,1);
        internal static readonly Color ShellHeader = new Color(.14f,.166f,.17f,1);
        internal static readonly Color ShellPanel = new Color(.101f,.124f,.127f,1);
        internal static readonly Color Gold = new Color(.96f,.82f,.56f,1);
        internal static readonly Color Muted = new Color(.72f,.76f,.75f,1);
        internal static readonly Color Rule = new Color(.8f,.81f,.78f,.29f);
        private static readonly string[] Sections = { "General", "Display", Library, "Effects", "Presets", "Preferences" };
        private readonly Dictionary<string, Button> _mainTabs = new Dictionary<string, Button>();
        private readonly Dictionary<int, Button> _subTabs = new Dictionary<int, Button>();
        private RectTransform _primary, _secondary;
        private Text _saveLabel, _liveLabel, _brandLine;
        private Button _saveButton, _resetButton;
        private RectTransform _applyCheck, _applyAlert, _applySweep;
        private Color _applyRestColor;
        private string _activeSection;

        private static string SectionFor(string page)
        {
            switch (page)
            {
                case Quick: case "Hearing": case "Combat": case "Language": case "Streamer": return "General";
                case Roles: case "channel0": case "channel1": case "channel2": return "Display";
                case "EffectDemo": return "Effects";
                case Library: case "Effects": case "Presets": return page;
                default: return "Preferences";
            }
        }

        internal static RectTransform Panel(Transform parent, string name, Vector2 a, Vector2 b,
            Vector2 min, Vector2 max, Color color)
        {
            var rt = UiWidgets.CreateRect(parent, name, a, b, min, max);
            var image = rt.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return rt;
        }

        internal static void Fit(Text label, int max)
        {
            label.supportRichText = false;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = Math.Min(12, max);
            label.resizeTextMaxSize = label.fontSize = max;
            label.raycastTarget = false;
        }

        private static readonly Dictionary<string, Texture2D> IconTextures = new Dictionary<string, Texture2D>();

        private static string TabIcon(string section)
        {
            switch (section)
            {
                case Quick: return "settings";
                case "Hearing": return "volume-high";
                case "Combat": return "locate";
                case "Language": return "globe";
                case "Streamer": return "eye";
                case "channel0": return "font";
                case "channel1": return "format";
                case "channel2": case Library: return "bubble-";
                case Roles: return "user";
                case "Effects": return "sparkle";
                case "EffectDemo": return "play";
                case "Presets": return "files";
                case "System": return "gear";
                case "Compat": return "diagram";
                default: return section == Settings.DebugSection ? "cpu" : null;
            }
        }

        internal static RectTransform DrawIcon(RectTransform parent, string name, float x, float size, Color color)
        {
            if (!IconTextures.TryGetValue(name, out var texture))
            {
                try
                {
                    using (var stream = typeof(SettingsWindow).Assembly.GetManifestResourceStream("Volcano.Subtitle.Icon." + name + ".png"))
                    using (var reader = new System.IO.BinaryReader(stream ?? throw new InvalidOperationException("Missing icon resource")))
                    {
                        texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                        if (!ImageConversion.LoadImage(texture, reader.ReadBytes(checked((int)stream.Length)), true))
                            throw new InvalidOperationException("Could not decode " + name);
                        texture.wrapMode = TextureWrapMode.Clamp;
                    }
                }
                catch (Exception error)
                {
                    if (texture != null) Destroy(texture);
                    texture = null;
                    Plugin.Log?.LogWarning("[SettingsUI] Icon " + name + ": " + error.Message);
                }
                IconTextures.Add(name, texture);
            }
            var center = new Vector2(0, .5f);
            float half = size / 2;
            var rect = UiWidgets.CreateRect(parent, "Icon", center, center, new Vector2(x - half, -half), new Vector2(x + half, half));
            if (texture == null) return rect;
            var image = rect.gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.color = color;
            image.raycastTarget = false;
            return rect;
        }

        internal static RectTransform DrawCenteredIcon(RectTransform parent, string name, float size, Color color, float rotation = 0)
        {
            var icon = DrawIcon(parent, name, 0, size, color);
            icon.anchorMin = icon.anchorMax = new Vector2(.5f, .5f);
            icon.anchoredPosition = Vector2.zero;
            icon.localRotation = Quaternion.Euler(0, 0, rotation);
            return icon;
        }

        internal static RectTransform UseButtonIcon(Button button, string name, bool iconOnly = false, float rotation = 0, float size = 19)
        {
            var rect = (RectTransform)button.transform;
            var label = button.GetComponentInChildren<Text>(true);
            if (iconOnly)
            {
                if (label != null) label.enabled = false;
                return DrawCenteredIcon(rect, name, size, Color.white, rotation);
            }

            var icon = DrawIcon(rect, name, 16, size, Color.white);
            icon.localRotation = Quaternion.Euler(0, 0, rotation);
            if (label != null)
            {
                var inset = label.rectTransform.offsetMin;
                label.rectTransform.offsetMin = new Vector2(Mathf.Max(inset.x, 31), inset.y);
            }
            return icon;
        }

        internal static void StyleSearchField(InputField input)
        {
            var rect = (RectTransform)input.transform;
            DrawIcon(rect, "search", 17, 19, Muted);
            var background = input.GetComponent<Image>();
            background.color = ShellHeader;
            Panel(rect, "Edge", Vector2.zero, Vector2.right, Vector2.zero, new Vector2(0, 1), Rule);

            void Inset(Text text)
            {
                if (text == null) return;
                var inset = text.rectTransform.offsetMin;
                text.rectTransform.offsetMin = new Vector2(33, inset.y);
            }
            Inset(input.textComponent);
            Inset(input.placeholder?.GetComponent<Text>());
        }

        private void AddPreviewBackdrop(RectTransform stage, float tint)
        {
            stage.gameObject.AddComponent<RectMask2D>();
            var texture = _previewPanel.GetSceneTexture();
            if (texture == null) return;
            var photo = UiWidgets.CreateRect(stage, "SceneImage", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var image = photo.gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.color = new Color(tint, tint, tint, 1);
            image.raycastTarget = false;
            var aspect = photo.gameObject.AddComponent<AspectRatioFitter>();
            aspect.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            aspect.aspectRatio = (float)texture.width / texture.height;
        }

        private static void ReleaseIcons()
        {
            foreach (var texture in IconTextures.Values)
                if (texture != null) Destroy(texture);
            IconTextures.Clear();
        }

        internal static void DecorateTab(Button button, string icon)
        {
            var rect = (RectTransform)button.transform;
            var label = button.GetComponentInChildren<Text>(true);
            Fit(label, icon == null ? 25 : 20);
            label.fontStyle = FontStyle.Bold;
            label.rectTransform.offsetMin = new Vector2(icon == null ? 6 : 46,3);
            label.rectTransform.offsetMax = new Vector2(-8,-2);
            if (icon != null) DrawIcon(rect, icon, 25, 26, Color.white);
            Panel(rect,"Selection",Vector2.zero,Vector2.right,Vector2.zero,new Vector2(0,4),Gold);
            Panel(rect,"Divider",new Vector2(1,.22f),new Vector2(1,.78f),new Vector2(-1,0),Vector2.zero,Rule);
        }

        internal static void StyleTab(Button button, bool active, bool underline = true)
        {
            UiWidgets.SetDialogueRowColor(button, active ? new Color(.39f,.32f,.215f,1) : ShellPanel);
            button.transform.Find("Selection").gameObject.SetActive(active && underline);
            button.GetComponentInChildren<Text>(true).color = active ? Gold : Color.white;
        }

        private void BuildCategoryList()
        {
            UiWidgets.ClearChildren(_primary);
            UiWidgets.ClearChildren(_secondary);
            _mainTabs.Clear();
            _subTabs.Clear();
            _activeSection = null;
            _settingsSearch.placeholder.GetComponent<Text>().text = PlayerText("Search");
            for (int i=0; i<Sections.Length; i++)
            {
                string section = Sections[i];
                string title = section == Library ? I18n.Text("DialogueManager.Title","台词管理") : PlayerText("Tab" + section);
                var tab = DialogueButton(_primary, section, title, new Vector2((float)i/Sections.Length,0),
                    new Vector2((float)(i+1)/Sections.Length,1),new Vector2(2,0),new Vector2(-2,0));
                DecorateTab(tab, section == Library ? TabIcon(section) : null);
                _mainTabs.Add(section,tab);
                tab.onClick.AddManagedListener(() =>
                {
                    if (section == Library) { OpenCustomDialogue(); return; }
                    if (_customDialogue != null)
                    {
                        if (_canCloseCustomDialogue != null && !_canCloseCustomDialogue()) return;
                        CloseCustomDialogue();
                    }
                    NavigateTo(_categories.FindIndex(c => SectionFor(c.Section) == section));
                });
            }
        }

        private void NavigateTo(int index)
        {
            _settingsSearch.SetTextWithoutNotify("");
            _searchAt = -1;
            SelectCategory(index, animate: true);
        }

        private void UpdateCategoryHighlight()
        {
            bool library = _customDialogue != null;
            _saveButton.gameObject.SetActive(!library);
            _resetButton.gameObject.SetActive(!library);
            if (_currentCategory < 0 || _currentCategory >= _categories.Count) return;
            string section = library ? Library : SectionFor(_categories[_currentCategory].Section);
            foreach (var pair in _mainTabs) StyleTab(pair.Value, pair.Key == section, underline: false);
            SlideTabUnderline(_primary, _mainTabs[section]);
            if (library) return;
            if (_activeSection != section)
            {
                _activeSection = section;
                UiWidgets.ClearChildren(_secondary);
                _subTabs.Clear();
                int slot = 0;
                for (int i=0; i<_categories.Count; i++)
                {
                    var category = _categories[i];
                    if (SectionFor(category.Section) != section) continue;
                    int index = i;
                    var tab = DialogueButton(_secondary, category.Section, category.DisplayName,
                        new Vector2(slot/5f,0),new Vector2((slot+1)/5f,1),new Vector2(1,0),new Vector2(-1,0));
                    DecorateTab(tab, TabIcon(category.Section));
                    tab.onClick.AddManagedListener(() => NavigateTo(index));
                    _subTabs.Add(i,tab);
                    slot++;
                }
            }
            foreach (var pair in _subTabs) StyleTab(pair.Value, pair.Key == _currentCategory, underline: false);
            _subTabs.TryGetValue(_currentCategory, out var currentTab);
            SlideTabUnderline(_secondary, currentTab);
        }

        internal static Button ActionButton(RectTransform parent, string id, string caption, float left, float right, out Text label, float margin = 21)
        {
            var btn = DialogueButton(parent,id,caption,Vector2.right,Vector2.one,new Vector2(left,margin),new Vector2(right,-margin));
            var face = id == "Apply" ? new Color(.23f,.38f,.25f,1) : new Color(.19f,.22f,.22f,1);
            UiWidgets.SetDialogueRowColor(btn,face);
            var rt = (RectTransform)btn.transform;
            string icon = id == "Reset" || id == "Refresh" ? "refresh" : id == "Apply" ? "check" : "close";
            DrawIcon(rt, icon, 21, 25, Color.white);
            Panel(rt,"Edge",Vector2.zero,Vector2.right,Vector2.zero,new Vector2(0,2),id=="Apply" ? new Color(.55f,.78f,.51f,1) : Rule);
            label = btn.GetComponentInChildren<Text>(true);
            Fit(label,17);
            label.rectTransform.offsetMin = new Vector2(36,1);
            label.rectTransform.offsetMax = new Vector2(-6,-1);
            return btn;
        }

        private void BindApplyFeedback()
        {
            var face = (RectTransform)_saveButton.transform;
            _applyRestColor = _saveButton.image.color;
            _applyCheck = (RectTransform)face.Find("Icon");
            _applyAlert = DrawIcon(face, "alert", 21, 24, Color.white);
            _applyAlert.gameObject.SetActive(false);
            _applySweep = Panel(face, "ApplySweep", Vector2.zero, Vector2.right, Vector2.zero,
                new Vector2(0, 4), Color.white);
            _applySweep.gameObject.SetActive(false);
            _saveButton.onClick.AddManagedListener(SaveSettings);
        }

        private void SaveSettings()
        {
            try { Settings.Config.Save(); }
            catch (Exception ex)
            {
                Plugin.Log?.LogError(ex);
                SetHint(I18n.Text("Apply.SaveError", "设置保存失败，请查看日志。"));
                ShowApplyResult(false);
                return;
            }
            SetHint(PlayerText("Saved"));
            ShowApplyResult(true, saved: true);
        }

        // The header survives preset-driven row rebuilds. Its motion is replaced on
        // repeat clicks and finishes when F9 closes, even if the library hides Apply.
        internal static void ShowApplyResult(bool success, bool saved = false)
        {
            var window = s_instance;
            if (window == null || !window.IsVisible || !window._saveButton) return;
            window.PlayApplyResult(success, saved);
        }

        private void PlayApplyResult(bool success, bool saved)
        {
            var face = _saveButton.image;
            var icon = success ? _applyCheck : _applyAlert;
            var tint = success ? new Color(.18f, .52f, .31f, 1f) : new Color(.65f, .21f, .15f, 1f);
            _saveLabel.text = !success ? I18n.Text("Apply.Failed", "失败") :
                saved ? I18n.Text("Apply.Saved", "已保存") : I18n.Text("Apply.Done", "已应用");
            _applyCheck.gameObject.SetActive(success);
            _applyAlert.gameObject.SetActive(!success);
            _applySweep.GetComponent<Image>().color = success ?
                new Color(.70f, 1f, .76f, 1f) : new Color(1f, .72f, .50f, 1f);
            _applySweep.gameObject.SetActive(true);

            Animate(_saveButton.transform.parent, success ? 1.45f : 2.1f, t =>
            {
                // Animate the graphic only, keeping the button's hit area fixed.
                float pop = Mathf.Clamp01(t / .075f);
                float fade = Mathf.InverseLerp(.86f, 1f, t);
                float scale = Mathf.Lerp(.55f, 1f, pop) + .36f * Mathf.Sin(Mathf.PI * pop);
                icon.localScale = Vector3.one * scale;
                face.color = Color.Lerp(tint, _applyRestColor, fade);
                _applySweep.anchorMax = new Vector2(Mathf.Clamp01(t / .11f), 0);
                _applySweep.offsetMax = new Vector2(0, 4f * (1f - fade));
                if (t < 1f) return;
                _applyCheck.localScale = _applyAlert.localScale = Vector3.one;
                _applySweep.gameObject.SetActive(false);
                _applyAlert.gameObject.SetActive(false);
                _applyCheck.gameObject.SetActive(true);
                _saveLabel.text = I18n.Text("BtnApply", "应用");
            });
        }

        private void RefreshShellLabels()
        {
            _brandLine.text = PlayerText("Tagline");
            _saveLabel.text = I18n.Text("BtnApply","应用");
            _liveLabel.text = PlayerText("Live");
        }

        private void ArmReset(bool all)
        {
            var label = all ? _resetAllLabel : _resetCatLabel;
            bool confirm = Time.unscaledTime - (all ? _resetAllArmedAt : _resetCatArmedAt) <= ConfirmWindowSec;
            float armed = confirm ? -999f : Time.unscaledTime;
            if (all) _resetAllArmedAt = armed;
            else _resetCatArmedAt = armed;
            label.text = all ? (confirm ? ResetAllText : ResetAllConfirmText)
                : (confirm ? ResetCategoryText : ResetCategoryConfirmText);
            if (!confirm) return;
            if (all) ResetAllEntries();
            else ResetCurrentCategoryEntries();
        }

        private void BuildShell()
        {
            var top = Panel(_windowRt,"Top",Vector2.up,Vector2.one,new Vector2(0,-88),Vector2.zero,ShellPanel);
            DrawIcon(top, "brand", 51, 62, Color.white);
            var brand = UiWidgets.CreateRect(top,"Brand",Vector2.zero,Vector2.up,new Vector2(88,10),new Vector2(305,-10));
            _titleText = DialogueLabel(brand,"Title",PlayerText("Brand"),24,new Vector2(0,25),Vector2.zero);
            Fit(_titleText,24);
            _titleText.color = Gold;
            _titleText.fontStyle = FontStyle.Bold;
            _brandLine = DialogueLabel(brand,"Tagline","",15,Vector2.zero,new Vector2(0,-38));
            _brandLine.color = Muted;
            Fit(_brandLine,15);
            _primary = UiWidgets.CreateRect(top,"Primary",Vector2.zero,Vector2.one,new Vector2(319,13),new Vector2(-397,-13));
            _resetButton = ActionButton(top,"Reset",ResetAllText,-378,-232,out _resetAllLabel);
            _resetButton.onClick.AddManagedListener(() => ArmReset(true));
            _saveButton = ActionButton(top,"Apply","",-222,-123,out _saveLabel);
            BindApplyFeedback();
            ActionButton(top,"Close",I18n.Text("Close","关闭"),-113,-16,out _closeLabel).onClick.AddManagedListener(Toggle);
            Panel(top,"Rule",Vector2.zero,Vector2.right,Vector2.zero,new Vector2(0,1),Rule);

            var strip = Panel(_windowRt,"Subnav",Vector2.up,Vector2.one,new Vector2(0,-159),new Vector2(0,-88),ShellPanel);
            _secondary = UiWidgets.CreateRect(strip,"Secondary",Vector2.zero,Vector2.one,new Vector2(22,9),new Vector2(-306,-9));
            _settingsSearch = DialogueField(strip,"Search",PlayerText("Search"),Vector2.right,Vector2.one,
                new Vector2(-282,16),new Vector2(-21,-16));
            StyleSearchField(_settingsSearch);
            _settingsSearch.textComponent.fontSize = 16;
            _settingsSearch.placeholder.GetComponent<Text>().fontSize = 16;
            _settingsSearch.onValueChanged.AddManagedListener(delegate { _searchAt = Time.unscaledTime + .18f; });
            Panel(strip,"Rule",Vector2.zero,Vector2.right,Vector2.zero,new Vector2(0,1),Rule);
            _catBtnTpl = UiWidgets.CreateFlatButtonTemplate(_windowRt,"SearchResult",40,ShellHeader,false,
                new Color(1.32f,1.29f,1.2f,1),UiWidgets.DialogueRow,16,"",new Vector2(8,0),new Vector2(-6,0),true);

            var body = UiWidgets.CreateRect(_windowRt,"Body",Vector2.zero,Vector2.one,new Vector2(20,71),new Vector2(-20,-170));
            var left = Panel(body,"Options",Vector2.zero,new Vector2(.415f,1),Vector2.zero,new Vector2(-7,0),ShellPanel);
            var head = Panel(left,"Page",Vector2.up,Vector2.one,new Vector2(0,-50),Vector2.zero,ShellHeader);
            _currentCategoryTitle = DialogueLabel(head,"CurrentCategory","",20,new Vector2(20,0),new Vector2(-160,0));
            Fit(_currentCategoryTitle,20);
            var reset = DialogueButton(head,"ResetPage",ResetCategoryText,Vector2.right,Vector2.one,new Vector2(-151,8),new Vector2(-10,-8));
            _resetCatLabel = reset.GetComponentInChildren<Text>(true);
            Fit(_resetCatLabel,15);
            reset.onClick.AddManagedListener(() => ArmReset(false));
            var scroll = UiWidgets.CreateRect(left,"Settings",Vector2.zero,Vector2.one,Vector2.zero,new Vector2(0,-50));
            UiWidgets.MakeScrollWithContent(scroll,out _centerScroll,out _centerContent,true);
            _centerScroll.GetComponent<Image>().color = new Color(.21f,.24f,.24f,1);
            _centerScroll.scrollSensitivity = 40;
            var stack = _centerContent.GetComponent<VerticalLayoutGroup>();
            stack.spacing = 1;
            stack.padding = new RectOffset(0,0,0,0);

            var right = Panel(body,"Preview",new Vector2(.415f,0),Vector2.one,new Vector2(7,0),Vector2.zero,ShellPanel);
            var header = Panel(right,"PreviewHeader",Vector2.up,Vector2.one,new Vector2(0,-50),Vector2.zero,ShellHeader);
            DrawIcon(header, "play", 27, 24, Gold);
            _previewTitleText = DialogueLabel(header,"PreviewTitle",I18n.Text("PreviewTitle","效果预览"),21,
                new Vector2(52,0),new Vector2(-385,0));
            _previewTitleText.color = Gold;
            _previewTitleText.fontStyle = FontStyle.Bold;
            var openHud = DialogueButton(header, "OpenHud", "", Vector2.zero, Vector2.up,
                Vector2.zero, new Vector2(269, 0));
            openHud.image.color = new Color(1f, 1f, 1f, .025f);
            openHud.onClick.AddManagedListener(OpenHud);
            DrawIcon((RectTransform)openHud.transform, "locate", 245, 20, Gold);
            HudTooltip(openHud.gameObject, () => I18n.Text("Hud.Open", "打开全景 HUD 编辑器"));
            _liveLabel = DialogueLabel(header,"Live","",16,new Vector2(280,0),new Vector2(-18,0));
            _liveLabel.alignment = TextAnchor.MiddleRight;
            _liveLabel.color = Muted;
            Fit(_liveLabel,16);
            // FontReplace excludes TMP descendants of this exact root name.
            var preview = UiWidgets.CreateRect(right,"SubtitlePreviewPane",Vector2.zero,Vector2.one,Vector2.zero,new Vector2(0,-50));
            preview.gameObject.AddComponent<RectMask2D>();
            _previewPanel = preview.gameObject.AddComponent<SettingsPreviewPanel>();
            // The canvas stays inactive while the initial page is built.
            _previewPanel.EnsureBuilt();

            var footer = Panel(_windowRt,"Footer",Vector2.zero,Vector2.right,Vector2.zero,new Vector2(0,59),ShellPanel);
            Panel(footer,"Rule",Vector2.up,Vector2.one,new Vector2(0,-1),Vector2.zero,Rule);
            DrawIcon(footer, "alert", 35, 26, Muted);
            _hintText = DialogueLabel(footer,"Hint",DefaultHint,16,new Vector2(60,4),new Vector2(-383,-4));
            _hintText.color = Muted;
            Fit(_hintText,16);
            BuildLanguageShortcut(footer);
            RefreshShellLabels();
        }
    }
}
