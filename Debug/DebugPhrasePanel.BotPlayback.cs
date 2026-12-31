#if GAME_IL2CPP
using BepInEx.Unity.IL2CPP.Utils;
#endif
using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using Subtitle.Api;
using Subtitle.Config;
using Subtitle.Utils;
using UnityEngine;
using UnityEngine.UI;
#if GAME_4_1
using SpeakerClass = EFT.BaseSpeaker;
#else
using SpeakerClass = PhraseSpeakerClass;
#endif

namespace Subtitle.DebugTools
{
    public partial class DebugPhrasePanel
    {
        private sealed class BotTarget
        {
            internal GameWorld World;
            internal IPlayer Player;
            internal SpeakerClass Speaker;
            internal string Label;
        }

        private readonly struct BotClip
        {
            internal readonly EPhraseTrigger Trigger;
            internal readonly int Index;
            internal readonly int NetId;

            internal BotClip(EPhraseTrigger trigger, int index, int netId)
            {
                Trigger = trigger;
                Index = index;
                NetId = netId;
            }
        }

        private sealed class BotPlaybackResult
        {
            internal SpeakerClass Speaker;
            internal BotClip Clip;
            internal string Subtitle;
            internal string Danmaku;
            internal string World3D;
            internal SubtitleEffectPlan Effects;
        }

        private static BotPlaybackResult s_BotPlayback;
        private bool _botMode;
        private BotTarget _selectedBot;
        private BotClip? _lastBotClip;
        private Button _botModeButton;
        private Button _botReplayButton;

        private void BuildBotPlaybackControls(RectTransform bottom)
        {
            _hint.rectTransform.anchorMax = new Vector2(.68f, 1f);
            _botModeButton = UiWidgets.CreateButton(bottom, "BotMode", "",
                new Vector2(.69f, .1f), new Vector2(.84f, .9f), new Color(.25f, .25f, .25f, 1f), 13, false);
            _botReplayButton = UiWidgets.CreateButton(bottom, "ReplayBot", "",
                new Vector2(.85f, .1f), new Vector2(.99f, .9f), new Color(.25f, .25f, .25f, 1f), 13, false);

            _botModeButton.onClick.AddManagedListener(() =>
            {
                _botMode = !_botMode;
                _selectedBot = null;
                _lastBotClip = null;
                if (_src2D != null) _src2D.Stop();
                RefreshLocalizationInstance();
                RefreshVoiceKeys();
            });
            _botReplayButton.onClick.AddManagedListener(() =>
            {
                if (_lastBotClip.HasValue)
                    PlayBotClip(_selectedBot, _lastBotClip.Value);
            });
            RefreshBotPlaybackControls();
        }

        private void RefreshBotPlaybackControls()
        {
            if (_botModeButton == null || _botReplayButton == null) return;
            SetButtonText(_botModeButton, _botMode
                ? I18n.Text("Debug.Bot.BackToPreview", "返回二维试听")
                : I18n.Text("Debug.Bot.Mode", "让 Bot 播放"));
            SetButtonText(_botReplayButton, I18n.Text("Debug.Bot.Replay", "重播上句"));
            _botReplayButton.gameObject.SetActive(_botMode);
            _botReplayButton.interactable = _botMode && _lastBotClip.HasValue;
            if (_btnStop != null) _btnStop.gameObject.SetActive(!_botMode);
            if (_btnExport != null) _btnExport.gameObject.SetActive(!_botMode || _exportRoutine != null);
        }

        private void RefreshBotTargets()
        {
            var previous = _selectedBot;
            _selectedBot = null;
            _currentSpeakerBtn = null;
            UiWidgets.ClearChildren(_voiceContent);
            UiWidgets.ClearChildren(_clipContent);
            var world = Singleton<GameWorld>.Instance;
            var players = world != null ? world.AllAlivePlayersList : null;
            int count = 0;
            if (players != null)
            {
                var observer = SubtitleObserver.Read();
                for (int i = 0; i < players.Count; i++)
                {
                    IPlayer player = players[i];
                    if (!IsLivingBot(player, out var identity)) continue;
                    var speaker = GetPlayerSpeakerObject(player);
                    if (speaker == null) continue;

                    count++;
                    float? meters = observer.DistanceTo(player);
                    string distance = meters.HasValue ? Mathf.RoundToInt(meters.Value) + "m" : "?";
                    var target = new BotTarget
                    {
                        World = world,
                        Player = player,
                        Speaker = speaker,
                        Label = "#" + count + "  " + GetDisplayName(player, identity) + "  ·  " + distance
                    };

                    var button = UiWidgets.InstantiateButton(_voiceBtnTpl, _voiceContent, target.Label,
                        new Vector2(8f, 2f), new Vector2(-8f, -2f), false, 28f);
                    button.onClick.AddManagedListener(() => SelectBot(target, button));
                    if (previous != null && UnityCompat.SameObject(previous.World, world) &&
                        UnityCompat.SameObject(previous.Player, player) && UnityCompat.SameObject(previous.Speaker, speaker))
                        SelectBot(target, button, keepLastClip: true);
                }
            }

            if (_selectedBot == null)
            {
                _lastBotClip = null;
                _title.text = I18n.Text("Debug.Bot.Mode", "让 Bot 播放");
                _hint.text = count == 0
                    ? I18n.Text("Debug.Bot.NoBots", "当前没有可用的 Bot。进战局并等待刷出后点击刷新。")
                    : I18n.Text("Debug.Bot.Select", "选择左侧的 Bot，再展开右侧触发器并点击台词。");
                UiWidgets.AddInfoRow(count == 0 ? _voiceContent : _clipContent, _hint.text, false, Color.white);
            }

            RefreshBotPlaybackControls();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_voiceContent);
        }

        private void SelectBot(BotTarget target, Button button, bool keepLastClip = false)
        {
            if (_currentSpeakerBtn != null && _currentSpeakerBtn.targetGraphic != null)
                _currentSpeakerBtn.targetGraphic.color = new Color(.2f, .2f, .2f, 1f);
            _currentSpeakerBtn = button;
            button.targetGraphic.color = new Color(.35f, .35f, .35f, 1f);
            _selectedBot = target;
            _currentSpeaker = target.Speaker;
            _currentVoiceKey = GetSpeakerVoiceKey(target.Speaker);
            if (!keepLastClip) _lastBotClip = null;
            _title.text = target.Label;
            _hint.text = I18n.Text("Debug.Bot.SelectLine", "展开右侧触发器，点击剪辑让选中的 Bot 播放。");
            RefreshBotClips(target);
            RefreshBotPlaybackControls();
        }

        private void RefreshBotClips(BotTarget target)
        {
            UiWidgets.ClearChildren(_clipContent);
            var banks = target.Speaker.PhrasesBanks;
            int rows = 0;
            if (banks != null)
            {
                foreach (var entry in banks)
                {
                    var clips = entry.Value?.Clips;
                    if (clips == null || clips.Length == 0) continue;
                    var group = CreateClipGroup(entry.Key.ToString());
                    for (int i = 0; i < clips.Length; i++)
                    {
                        var clip = clips[i];
                        if (clip == null || clip.Clip == null) continue;
                        var selected = new BotClip(entry.Key, i, clip.NetId);
                        string label = "#" + clip.NetId + "   (" + clip.Length.ToString("0.00") + "s)";
                        var button = UiWidgets.InstantiateButton(_clipBtnTpl, group, label,
                            new Vector2(28f, 2f), new Vector2(-8f, -2f), false, 28f);
                        SettingsUI.SettingsWindow.UseButtonIcon(button, "play", size: 15);
                        button.onClick.AddManagedListener(() => PlayBotClip(target, selected));
                        button.gameObject.SetActive(false);
                        rows++;
                    }
                }
            }

            if (rows == 0)
                UiWidgets.AddInfoRow(_clipContent, I18n.Text("Debug.Bot.NoClips", "这个 Bot 暂无已加载的语音剪辑。"), false, Color.white);
        }

        private static bool IsLivingBot(IPlayer player, out SpeakerIdentity identity)
        {
            identity = SpeakerIdentity.Read(player, player?.IsYourPlayer == true);
            return identity.IsAi && player.HealthController?.IsAlive == true;
        }

        private static bool IsInAliveList(GameWorld world, IPlayer player)
        {
            var players = world.AllAlivePlayersList;
            if (players == null) return false;
            for (int i = 0; i < players.Count; i++)
                if (UnityCompat.SameObject(players[i], player)) return true;
            return false;
        }

        private void PlayBotClip(BotTarget target, BotClip selected)
        {
            if (!_botMode || target == null || target != _selectedBot || s_BotPlayback != null ||
                Settings.EnableDebugTools?.Value != true) return;
            try
            {
                var currentWorld = Singleton<GameWorld>.Instance;
                if (currentWorld == null || !UnityCompat.SameObject(currentWorld, target.World) ||
                    !IsLivingBot(target.Player, out _) || !IsInAliveList(currentWorld, target.Player) ||
                    !UnityCompat.SameObject(GetPlayerSpeakerObject(target.Player), target.Speaker))
                {
                    _hint.text = I18n.Text("Debug.Bot.StaleTarget", "这个 Bot 已经离场或不可用。请刷新列表。");
                    _lastBotClip = null;
                    RefreshBotPlaybackControls();
                    return;
                }

                var banks = target.Speaker.PhrasesBanks;
                var clips = banks != null && banks.TryGetValue(selected.Trigger, out var bank) ? bank?.Clips : null;
                var clip = clips != null && selected.Index >= 0 && selected.Index < clips.Length ? clips[selected.Index] : null;
                if (clip == null || clip.NetId != selected.NetId || clip.Clip == null)
                {
                    _hint.text = I18n.Text("Debug.Bot.ClipChanged", "台词库已变化。请重新选择这个 Bot 和剪辑。");
                    _lastBotClip = null;
                    RefreshBotPlaybackControls();
                    return;
                }

                _lastBotClip = selected;
                RefreshBotPlaybackControls();
                SpeakerIndex.IndexPlayer(target.Player);
                var result = new BotPlaybackResult { Speaker = target.Speaker, Clip = selected };
                s_BotPlayback = result;
                try
                {
                    target.Speaker.PlayDirect(selected.Trigger, selected.Index);
                }
                finally
                {
                    s_BotPlayback = null;
                }

                string key = selected.Trigger + " / #" + selected.NetId;
                if (result.Subtitle == null)
                {
                    _hint.text = I18n.Format("Debug.Bot.NoEvent", "{0} 已请求播放，字幕管线未收到匹配事件。", key);
                    return;
                }

                _hint.text = key + "\n" + I18n.Format("Debug.Bot.Result", "字幕 {0} · 弹幕 {1} · 气泡 {2}",
                    DiagnosticText.Localize(result.Subtitle), DiagnosticText.Localize(result.Danmaku),
                    DiagnosticText.Localize(result.World3D));
                string effects = FormatRuleEffects(result.Effects);
                if (!string.IsNullOrEmpty(effects)) _hint.text += "\n" + effects;
            }
            catch (Exception error)
            {
                _hint.text = I18n.Text("Debug.Bot.Failed", "Bot 播放失败，请查看日志。");
                s_Log.LogWarning("[BotVoice] Playback failed: " + error);
            }
        }

        private static string FormatRuleEffects(SubtitleEffectPlan plan)
        {
            if (plan == null) return null;
            var names = new List<string>(3);
            if (Array.IndexOf(plan.Glyphs, DialogueEffectKind.Shake) >= 0)
                names.Add(I18n.Text("DialogueEffect.Shake", "颤抖"));
            if (Array.IndexOf(plan.Glyphs, DialogueEffectKind.Garble) >= 0)
                names.Add(I18n.Text("DialogueEffect.Garble", "乱码"));
            if (Array.IndexOf(plan.Glyphs, DialogueEffectKind.Blur) >= 0)
                names.Add(I18n.Text("DialogueEffect.Blur", "模糊"));
            return names.Count == 0 ? null : I18n.Format("Debug.Bot.Effects", "台词特效：{0}", string.Join(", ", names));
        }

        internal static bool BotPlaybackPending => s_BotPlayback != null;

        internal static bool IsBotPlayback(SpeakerClass speaker, EPhraseTrigger trigger, string netId)
        {
            var result = s_BotPlayback;
            return result != null && result.Clip.Trigger == trigger && netId == result.Clip.NetId.ToString() &&
                UnityCompat.SameObject(result.Speaker, speaker);
        }

        internal static void ObserveBotPlayback(SpeakerClass speaker, EPhraseTrigger trigger, string netId,
            string subtitle, string danmaku, string world3D, SubtitleEffectPlan effects = null)
        {
            if (!IsBotPlayback(speaker, trigger, netId)) return;
            var result = s_BotPlayback;
            result.Subtitle = subtitle;
            result.Danmaku = danmaku;
            result.World3D = world3D;
            result.Effects = effects;
        }
    }
}
