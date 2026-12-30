// Model only the TMP pre-render contract used by SubtitleTextWarpPatch.
namespace UnityEngine
{
    public readonly struct Vector2
    {
        public readonly float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }
    public class RectTransform { public Vector2 anchoredPosition; }
    public static class Mathf
    {
        public static float Max(float a, float b) => System.Math.Max(a, b);
        public static float Clamp(float x, float min, float max) => System.Math.Clamp(x, min, max);
    }
    public struct Color32 { public byte a; }
    public readonly struct Vector3
    {
        public readonly float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x - b.x, a.y - b.y, a.z - b.z);
        public static Vector3 operator *(Vector3 a, float k) => new(a.x * k, a.y * k, a.z * k);
    }
}

namespace TMPro
{
    using UnityEngine;

    public enum FontStyles { Normal, Bold }
    public partial class TextMeshProUGUI
    {
        public event System.Action<TMP_TextInfo> OnPreRenderText;
        public float fontSize = 24;
        public RectTransform rectTransform = new();
        public bool enableAutoSizing, enableWordWrapping, richText;
        public FontStyles fontStyle;
        public float wordSpacing, lineSpacing, characterSpacing;
        public int Measurements;
        public Vector2 GetPreferredValues(string s, float w, float h)
        {
            Measurements++;
            return new Vector2(System.Math.Min(s.Length, w), fontSize);
        }
        public bool havePropertiesChanged;
        private bool scheduled;
        public int GetInstanceID() => 123;
        public void SetVerticesDirty() => scheduled = true;
        public void Render(TMP_TextInfo info)
        {
            if (scheduled && havePropertiesChanged) OnPreRenderText?.Invoke(info);
            scheduled = havePropertiesChanged = false;
        }
    }

    public class TMP_TextInfo
    {
        public struct Glyph
        {
            public char character;
            public int vertexIndex, materialReferenceIndex;
            public bool isVisible;
        }
        public class Mesh
        {
            public int vertexCount => vertices.Length;
            public Vector3[] vertices;
            public Color32[] colors32;
        }
        public int materialCount => meshInfo.Length;
        public int characterCount => characterInfo.Length;
        public Mesh[] meshInfo;
        public Glyph[] characterInfo;
        public TMP_TextInfo(string text)
        {
            characterInfo = new Glyph[text.Length];
            meshInfo = new Mesh[2];
            for (int m = 0; m < 2; m++)
                meshInfo[m] = new Mesh { vertices = new Vector3[4*text.Length], colors32 = new Color32[4*text.Length] };
            for (int i = 0; i < text.Length; i++)
            {
                int m = text[i] > 127 ? 1 : 0;
                characterInfo[i] = new Glyph { character = text[i], vertexIndex = 4*i,
                    materialReferenceIndex = m, isVisible = !char.IsWhiteSpace(text[i]) };
                for (int j = 0; j < 4; j++)
                {
                    meshInfo[m].vertices[4*i+j] = new Vector3(j >= 2 ? 1 : -1, j == 1 || j == 2 ? 1 : -1, 0);
                    meshInfo[m].colors32[4*i+j].a = 200;
                }
            }
        }
    }
}

namespace SubtitleSystem
{
    internal static class SubtitleGlyphCentering
    {
        internal static float ReadOffset(TMPro.TextMeshProUGUI text) => 0;
    }
}
