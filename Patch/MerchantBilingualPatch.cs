#if GAME_4_1 || GAME_IL2CPP
using System;
using System.Collections.Generic;
using EFT;
using EFT.Dialogs;
using EFT.UI;
using HarmonyLib;
using SubtitleSystem;
using Subtitle.Utils;

namespace Subtitle.Patch
{
    [HarmonyPatch(typeof(TraderDialogWindow), nameof(TraderDialogWindow.Redraw))]
    internal static class MerchantBilingualPatch
    {
#if !GAME_IL2CPP
        private static readonly System.Reflection.FieldInfo ControllerField =
            AccessTools.DeclaredField(typeof(TraderDialogWindow), "_dialogController");
#endif
        [HarmonyPostfix]
        private static void Postfix(TraderDialogWindow __instance, BaseTraderDialog __0)
        {
            if (!BilingualSubtitles.Enabled || __0 == null || __instance == null || __instance._traderText == null) return;
            try
            {
#if GAME_IL2CPP
                var line = __instance.dialogController?.LastNpcLine;
#else
                var line = (ControllerField?.GetValue(__instance) as ClientDialogController)?.LastNpcLine;
#endif
                if (line == null) return;
                var text = __instance._traderText;
                string main = line.LineTextConstructor.GetDialogLine();
                if (string.IsNullOrWhiteSpace(main) || !string.Equals(text.text, main, StringComparison.Ordinal)) return;
                string culture = LocalizationManager.Instance?.Culture;
                string original = MerchantOriginals.Find(new[] { line.LineTextConstructor.GetDialogLineKey() }, culture, main);
                if (original == null && line.AnimationData?.subtitleKeysWithParams != null)
                {
                    var keys = new List<string>();
                    foreach (var cue in line.AnimationData.subtitleKeysWithParams)
                        if (!string.IsNullOrEmpty(cue?.Key)) keys.Add(cue.Key);
                    original = MerchantOriginals.Find(keys, culture, main);
                }
                if (original != null)
                    text.SetText(SubtitleChannelFonts.AlignBilingual(text,
                        BilingualSubtitles.Append(StreamerFilter.ApplyToRichText(main), original), text.rectTransform.rect.width));
            }
            catch (Exception error)
            {
                if (LogThrottle.Allow("bilingual.trader", 30))
                    Plugin.Log?.LogWarning("[Bilingual subtitles] " + error.Message);
            }
        }
    }
}
#endif
