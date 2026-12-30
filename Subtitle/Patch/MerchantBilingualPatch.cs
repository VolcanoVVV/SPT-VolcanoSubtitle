using System;
using System.Collections.Generic;
using EFT;
using EFT.Dialogs;
using EFT.UI;
using HarmonyLib;
using System.Reflection;
using SPTushonka.Reflection.Patching;
using SubtitleSystem;
using Subtitle.Utils;

namespace Subtitle.Patch
{
    internal sealed class MerchantBilingualPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(TraderDialogWindow), nameof(TraderDialogWindow.Redraw));

        [PatchPostfix]
        public static void Postfix(TraderDialogWindow __instance, BaseTraderDialog __0)
        {
            try
            {
                if (!BilingualSubtitles.Enabled || __0 == null || __instance == null || __instance._traderText == null) return;
                var line = __instance.dialogController?.LastNpcLine;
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
