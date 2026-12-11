using System.Collections.Generic;
using BepInEx;
using Newtonsoft.Json.Linq;
using Subtitle.Api;
using UnityEngine;
using UnityEngine.UI;

namespace VolcanoSubtitleExample
{
    [BepInPlugin("com.volcano.subtitle.example.ink", "Volcano Subtitle Ink Drop Example", "1.0.0")]
    [BepInDependency("com.volcano.subtitle")]
    public sealed class InkDropPlugin :
#if GAME_IL2CPP
        BepInEx.Unity.IL2CPP.BasePlugin
#else
        BaseUnityPlugin
#endif
    {
#if GAME_IL2CPP
        public override void Load() => Register();
#else
        private void Awake() => Register();
#endif
        private static void Register()
        {
            SubtitleEffects.Register("volcano.example.ink-drop", json => new InkDrop(JObject.Parse(json)),
                new Dictionary<string, string> { ["ch"] = "墨滴（扩展示例）", ["en"] = "Ink drop (example)", ["ru"] = "Капли чернил (пример)" },
                "{\"color\":\"#72D1C5\",\"period\":0.86,\"gravity\":150}");
        }
    }

    internal sealed class InkDrop : CustomSubtitleEffect
    {
        private const int MaxDrops = 20;
        private static Sprite s_sprite;
        private readonly List<Image> _drops = new List<Image>();
        private readonly Color _color;
        private readonly float _period;
        private readonly float _gravity;
        private RectTransform _overlay;

        internal InkDrop(JObject settings)
        {
            string tint = (string)settings["color"] ?? "#72D1C5";
            _color = ColorUtility.TryParseHtmlString(tint, out var color) ? color : Color.white;
            _period = Clamped((float?)settings["period"] ?? .86f, .4f, 3f, .86f);
            _gravity = Clamped((float?)settings["gravity"] ?? 150f, 20f, 480f, 150f);
        }

        private static float Clamped(float value, float min, float max, float fallback) =>
            float.IsNaN(value) ? fallback : Mathf.Clamp(value, min, max);

        public override void Start(SubtitleEffectContext context)
        {
            _overlay = context.Overlay;
            if (s_sprite != null) return;

            // A small procedural droplet sprite. The example needs no external artwork or shader.
            var texture = new Texture2D(32, 48, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < 48; y++)
            for (int x = 0; x < 32; x++)
            {
                float vertical = ((y + .5f) / 48f - .39f) / .53f;
                float taper = Mathf.Lerp(1f, .23f, Mathf.Clamp01(vertical));
                float horizontal = ((x + .5f) / 32f - .5f) / (.47f * taper);
                float distance = horizontal * horizontal + vertical * vertical;
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((1f - distance) * 8f)));
            }
            texture.Apply(false, true);
            s_sprite = Sprite.Create(texture, new Rect(0, 0, 32, 48), new Vector2(.5f, .5f));
        }

        public override void ModifyGlyph(SubtitleEffectFrame frame, ref SubtitleEffectGlyph glyph)
        {
            var stain = (Color32)_color;
            glyph.BottomLeftColor = Blend(glyph.BottomLeftColor, stain);
            glyph.BottomRightColor = Blend(glyph.BottomRightColor, stain);
        }

        private static Color32 Blend(Color32 original, Color32 tint) =>
            new Color32((byte)((original.r * 2 + tint.r) / 3), (byte)((original.g * 2 + tint.g) / 3),
                (byte)((original.b * 2 + tint.b) / 3), original.a);

        public override void Draw(SubtitleEffectFrame frame, IReadOnlyList<SubtitleEffectGlyph> glyphs)
        {
            int used = 0;
            const float startDelay = .12f;
            for (int i = 0; i < glyphs.Count && used < MaxDrops; i++)
            {
                var glyph = glyphs[i];
                if ((glyph.Index & 1) != 0 && glyphs.Count > 3) continue;
                float offset = glyph.Index % 7 * .083f;
                float age = frame.Elapsed - offset;
                if (age < 0f) continue;
                age %= _period;
                float fall = Mathf.Max(0, age - startDelay);
                float opacity = Mathf.Clamp01(1f - fall / (_period - startDelay));
                var bottom = (glyph.BottomLeft + glyph.BottomRight) * .5f;
                var drop = Drop(used++);
                drop.gameObject.SetActive(true);
                drop.rectTransform.localPosition = bottom + new Vector3(0, -4f - .5f * _gravity * fall * fall, 0);
                drop.rectTransform.sizeDelta = new Vector2(5, 7 + fall * 8);
                var tint = _color;
                tint.a *= opacity * Mathf.Clamp01(age / startDelay);
                drop.color = tint;
            }
            for (int i = used; i < _drops.Count; i++)
                _drops[i].gameObject.SetActive(false);
        }

        private Image Drop(int index)
        {
            if (index < _drops.Count) return _drops[index];
            var go = new GameObject("InkDrop");
            var rect = go.AddComponent<RectTransform>();
            rect.SetParent(_overlay, false);
            var image = go.AddComponent<Image>();
            image.sprite = s_sprite;
            image.raycastTarget = false;
            _drops.Add(image);
            return image;
        }
    }
}
