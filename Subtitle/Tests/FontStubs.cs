// Minimal TMP font contracts for the production channel resolver and menu warmup.
namespace UnityEngine
{
    public static class Resources
    {
        public static TMPro.TMP_FontAsset[] Fonts = System.Array.Empty<TMPro.TMP_FontAsset>();
        public static int Searches;
        public static T[] FindObjectsOfTypeAll<T>() { Searches++; return (T[])(object)Fonts; }
    }
}

namespace TMPro
{
    public partial class TextMeshProUGUI
    {
        public TMP_FontAsset font;
        public string text;
        public object fontMaterial => font.material;
        public static bool operator !(TextMeshProUGUI t) => t == null;
        public UnityEngine.Vector2 GetPreferredValues(string s) => GetPreferredValues(s, float.PositiveInfinity, float.PositiveInfinity);
    }

    public enum AtlasPopulationMode { Static, Dynamic }
    public class TMP_FontAsset
    {
        public int hashCode, materialHashCode, atlasWidth, atlasHeight;
        public bool isMultiAtlasTexturesEnabled, HasCjk;
        public int CjkQueries;
        public object material = new object();
        public AtlasPopulationMode atlasPopulationMode;
        public System.Collections.Generic.List<TMP_FontAsset> fallbackFontAssetTable;
        public int GetInstanceID() => GetHashCode();
        public bool HasCharacter(int ch, bool fallback = false, bool add = false)
        {
            if (ch == '中') CjkQueries++;
            return ch < 0x2e80 ? atlasPopulationMode == AtlasPopulationMode.Static || Added.Contains((char)ch) : HasCjk;
        }
        public string Added = "";
        public bool TryAddCharacters(string chars, bool features) { Added += chars; return true; }
    }
    public static class TMP_Settings
    {
        public static TMP_FontAsset defaultFontAsset;
        public static bool getFontFeaturesAtRuntime;
    }
    public static class TMP_TextUtilities
    {
        public static int GetSimpleHashCode(string s) => s.GetHashCode();
    }
    public static class MaterialReferenceManager
    {
        public static void AddFontAsset(TMP_FontAsset font) { }
        public static bool TryGetFontAsset(int key, out object result) { result = null; return false; }
        public static bool TryGetMaterial(int key, out object result) { result = null; return false; }
    }
}

namespace SubtitleSystem
{
    public class FontSpec { }
    internal static class SubtitleFontLoader
    {
        internal static TMPro.TMP_FontAsset East;
        internal static int ChineseLookups;
        internal static System.Func<string, TMPro.TMP_FontAsset> FileResolver;
        internal static System.Func<FontSpec, TMPro.TMP_FontAsset> LegacyResolver;
        internal static TMPro.TMP_FontAsset ResolveChannelFontFile(string name)
        {
            if (FileResolver != null) return FileResolver(name);
            if (name == "west") return TMPro.TMP_Settings.defaultFontAsset;
            ChineseLookups++;
            return East;
        }
        internal static TMPro.TMP_FontAsset ResolveTMPFont(FontSpec spec) => LegacyResolver?.Invoke(spec);
    }
}
