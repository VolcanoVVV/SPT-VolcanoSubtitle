using BepInEx.Logging;
using Comfort.Common;
using EFT;
using HarmonyLib;
using Subtitle;
using Subtitle.Config;
using Subtitle.Utils;
using VoicePoint = Subtitle.Utils.SubtitlePerformance.VoicePoint;
using VoiceResult = Subtitle.Utils.SubtitlePerformance.VoiceResult;
using VoiceSample = Subtitle.Utils.SubtitlePerformance.VoiceSample;
using SubtitleSystem;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using static Subtitle.Config.Settings;
#if GAME_4_1
using SpeakerClass = EFT.BaseSpeaker;
#else
using SpeakerClass = PhraseSpeakerClass;
#endif

[HarmonyPatch]
public static partial class SubtitlePatch
{
    // 调试日志源（输出均由 EnableDebugTools / DanmakuDebugVerbose 等开关控制）
    private static readonly ManualLogSource s_Log =
        BepInEx.Logging.Logger.CreateLogSource("Subtitle.Debug");
    private static float s_LastZombieSubtitleTime = -999f;
    private static float s_LastZombieDanmakuTime = -999f;
    private static float s_LastZombieWorld3DTime = -999f;

    // —— 语音事件去重：同一 spkId+netId/trigger 在窗口内只处理一次 ——
    // key 结构：高 32 位 = spkId；低 31 位 = netId/trigger 值；bit31=1 表示 netId 键（避免字符串分配）
    private static readonly Dictionary<long, float> s_RecentVoiceOnce = new Dictionary<long, float>(64);
    private static bool s_VoiceGateReady;

    // Exercise the closed generic lookup once, outside the audio callback.
    // Key zero cannot be produced by a valid nonzero speaker id.
    internal static void PrepareVoiceGate()
    {
        if (s_VoiceGateReady) return;
        if (s_RecentVoiceOnce.Count == 0)
        {
            s_RecentVoiceOnce[0] = 0;
            s_RecentVoiceOnce.Remove(0);
        }
        _ = s_RecentVoiceOnce.TryGetValue(0, out _);
        _ = GetDupWindowSec();
        _ = Settings.GuessRoleKindFromAiType("assault");
        _ = Settings.IsAiRoleVisible(Settings.Channel.Subtitle, Settings.RoleKind.Scav);
        _ = VoiceLanguages.NormalizeVoiceKey("_default");
        // Exercise localized role lookup and HTML color conversion without
        // creating a playback event or caching a label across language changes.
        _ = Settings.WrapRoleTag(Settings.GetRoleLabel("assault", "Scav"),
            Settings.RoleKind.Scav, Settings.Channel.Subtitle);
        s_VoiceGateReady = true;
    }

    private static readonly List<long> ExpiredVoices = new List<long>();
    private static float _nextVoiceSweep;

    internal static void ClearRaidState()
    {
        s_RecentVoiceOnce.Clear();
        ExpiredVoices.Clear();
        _nextVoiceSweep = 0;
        s_LastZombieSubtitleTime = s_LastZombieDanmakuTime = s_LastZombieWorld3DTime = -999f;
    }

    // Performance sampling alone should not trigger player resolution. Explicit live
    // inspection, logging and bot audition still need the event even with no output.
    private static bool NeedsVoiceProcessing()
    {
        if (Settings.EnableSubtitle?.Value == true || Settings.EnableDanmaku?.Value == true ||
            Settings.EnableWorld3D?.Value != false || Settings.VoiceEventDebugLog?.Value == true ||
            Subtitle.DebugTools.DebugDiagnosticsPanel.IsOpen || Subtitle.DebugTools.DebugPhrasePanel.BotPlaybackPending)
            return true;
        SubtitlePerformance.BypassVoice();
        return false;
    }

    private static float GetDupWindowSec()
    {
        try
        {
            if (Settings.VoiceDedupWindowSec != null)
            {
                float v = Settings.VoiceDedupWindowSec.Value;
                if (v < 0f) v = 0f;
                if (v > 1.0f) v = 1.0f;
                return v;
            }
        }
        catch { }
        return 0.40f;
    }


    private static string TryGetAccountId(IPlayer p)
    {
        try
        {
            if (p == null) return null;
            // 强类型：IPlayer.AccountId（4.1.x）
            var direct = p.AccountId;
            if (!string.IsNullOrEmpty(direct)) return direct;

            // 再从 Profile 上拿（反射兜底）
            var prof = p.Profile;
            if (prof != null)
            {
                var tp = Traverse.Create(prof);
                var acc = tp.Property("AccountId")?.GetValue()?.ToString();
                if (!string.IsNullOrWhiteSpace(acc)) return acc;

                // 有些版本用 Id 作为账户/档案唯一标识
                var pid = tp.Property("Id")?.GetValue()?.ToString();
                if (!string.IsNullOrWhiteSpace(pid)) return pid;
            }
        }
        catch { }
        return null;
    }

    private static BotOwner GetBotOwnerByPlayer(IPlayer p)
    {
        if (p == null) return null;
        try
        {
            // AIData.BotOwner 直取（4.1.x 强类型）
            var bo = p.AIData != null ? p.AIData.BotOwner : null;
            if (bo != null) return bo;
        }
        catch { }

        // 兜底：遍历在场玩家，用 BotOwner.GetPlayer 反查
        // （旧实现反射 Property("Player")，该属性不存在恒为 null —— 这里修正为 GetPlayer）
        try
        {
            var gw = Singleton<GameWorld>.Instance;
            var list = gw != null ? gw.AllAlivePlayersList : null;
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var pl = list[i];
                    if (pl == null || pl.AIData == null) continue;
                    var bo = pl.AIData.BotOwner;
                    if (bo != null && UnityCompat.SameObject(bo.GetPlayer, p)) return bo;
                }
            }
        }
        catch { }
        return null;
    }

    private static string GetAITypeOrPlayer(IPlayer p, bool isAi)
    {
        if (p == null) return "unknown";
        if (!isAi) return "player";

        // 1) 强类型：Profile.Info.Settings.Role（4.x 可直接用）
        try
        {
            var role = p.Profile?.Info?.Settings?.Role;
            if (role.HasValue) return role.Value.ToString();
        }
        catch { }

        // 2) 备选：AIData.BotOwner.Profile.Info.Settings.Role（强类型）
        try
        {
            var data = p.AIData;
            if (data == null) return "ai";
            var botOwner = data.BotOwner;
            if (botOwner != null)
            {
                var role = botOwner.Profile.Info.Settings.Role;
                return role.ToString();
            }
        }
        catch { }

        // 3) 反射兜底：BotOwner.WildSpawnType / Role
        try
        {
            var aiData = Traverse.Create(p).Property("AIData")?.GetValue() ?? Traverse.Create(p).Field("AIData")?.GetValue();
            var botOwner = aiData != null
                ? (Traverse.Create(aiData).Property("BotOwner")?.GetValue() ?? Traverse.Create(aiData).Field("BotOwner")?.GetValue())
                : null;

            if (botOwner != null)
            {
                var wst = Traverse.Create(botOwner).Property("WildSpawnType")?.GetValue()
                       ?? Traverse.Create(botOwner).Field("WildSpawnType")?.GetValue()
                       ?? Traverse.Create(botOwner).Property("Role")?.GetValue()
                       ?? Traverse.Create(botOwner).Field("Role")?.GetValue();

                if (wst != null) return wst.ToString();
            }
        }
        catch { }

        return "ai";
    }

    private static string MapAITypeLabel(string aiTypeRaw)
    {
        if (string.IsNullOrEmpty(aiTypeRaw)) return "ai";
        return Settings.GetRoleLabel(aiTypeRaw, aiTypeRaw);
    }

    // voiceKey → 标签 的映射函数
    private static string MapVoiceKeyLabel(string voiceKey)
    {
        if (string.IsNullOrEmpty(voiceKey)) return I18n.Text("Speaker.Voice", "声线");
        string mapped;
        if (SubtitleEnum.DEFAULT_VOICE_KEY_LABELS.TryGetValue(voiceKey, out mapped) && !string.IsNullOrEmpty(mapped))
            return mapped;

        // 兜底：做一点点美化（不直接裸露原 key 形态）
        try
        {
            // usec_1 -> USEC-1
            var pretty = voiceKey.Replace('_', '-').ToUpperInvariant();
            return string.IsNullOrEmpty(pretty) ? I18n.Text("Speaker.Voice", "声线") : pretty;
        }
        catch { return I18n.Text("Speaker.Voice", "声线"); }
    }

    private static string GetDisplayName(IPlayer p, bool isAi)
    {
        if (p == null) return I18n.Text("Speaker.Unknown", "未知");

        // 1) 先用 Profile.Nickname（玩家/AI 都常有，4.1.x 强类型）
        try
        {
            var prof = p.Profile;
            if (prof != null && !string.IsNullOrEmpty(prof.Nickname)) return prof.Nickname;
        }
        catch { }

        // 2) AI：尝试从 PlayerOwner/BotOwner 取昵称/名字
        if (isAi)
        {
            try
            {
                // PlayerOwner.Nickname（保留反射，IAIData.PlayerOwner 无强类型保证）
                var aiData = p.AIData;
                var playerOwner = aiData != null
                    ? (Traverse.Create(aiData).Property("PlayerOwner")?.GetValue() ?? Traverse.Create(aiData).Field("PlayerOwner")?.GetValue())
                    : null;
                if (playerOwner != null)
                {
                    var ownerNickObj = Traverse.Create(playerOwner).Property("Nickname")?.GetValue();
                    var ownerNick = ownerNickObj != null ? ownerNickObj.ToString() : null;
                    if (!string.IsNullOrEmpty(ownerNick)) return ownerNick;
                }

                // BotOwner.Profile.Nickname（强类型；BotOwner 上不存在 "Name" 属性，旧探测恒空，已移除）
                var botOwner = GetBotOwnerByPlayer(p);
                if (botOwner != null)
                {
                    var boProf = botOwner.Profile;
                    if (boProf != null && !string.IsNullOrEmpty(boProf.Nickname)) return boProf.Nickname;
                }
            }
            catch { }
        }

        // 3) 兜底：AccountId → ProfileId → Profile.Id
        var acc = TryGetAccountId(p);
        if (!string.IsNullOrEmpty(acc)) return acc;

        try
        {
            var pid = p.ProfileId;
            if (!string.IsNullOrEmpty(pid)) return pid;
        }
        catch { }

        var profId = p.Profile != null ? Traverse.Create(p.Profile).Property("Id")?.GetValue() : null;
        if (profId != null) return profId.ToString();

        return I18n.Text("Speaker.Unknown", "未知");
    }

    // 实际说话层：只做 Postfix
#if GAME_IL2CPP
    [HarmonyPatch(typeof(SpeakerClass), "Play", new[] { typeof(EPhraseTrigger), typeof(ETagStatus), typeof(bool), typeof(Il2CppSystem.Nullable<int>), typeof(ETagFilter) })]
#else
    [HarmonyPatch(typeof(SpeakerClass), "Play")]
#endif
    [HarmonyPostfix]
    public static void PhraseSpeakerPlayPostfix(
        SpeakerClass __instance,
        EPhraseTrigger trigger,
        ETagStatus tags,
        TagBank __result)
    {
        using (var voice = SubtitlePerformance.Measure(PerfPart.Voice))
        {
            var trace = voice.TraceVoice(false);
            if (__result != null)
            {
                if (NeedsVoiceProcessing())
                {
                    trace?.Mark(VoicePoint.Gate);
                    OnPlayed(__instance, trigger, tags, __result, trace);
                }
                else trace?.Outcome(VoiceResult.ProcessingOff);
            }
            else trace?.Outcome(VoiceResult.NoResult);
        }
    }

    private static void OnPlayed(SpeakerClass __instance, EPhraseTrigger trigger, ETagStatus tags, TagBank __result, VoiceSample trace)
    {
        trace?.Mark(VoicePoint.CallbackEntry);
        // 1) 失败/忽略直接退出
        if (__result == null) { trace?.Outcome(VoiceResult.NoResult); return; }
        // 2) 取到已选中的具体剪辑（BaseSpeaker.Clip 是公开字段）
        TaggedClip clip = null;
        try { clip = __instance.Clip; } catch { }
        if (clip == null)
        {
            // 反射兜底（防字段变动）
            try { clip = Traverse.Create(__instance).Field("Clip").GetValue() as TaggedClip; } catch { }
        }
        if (clip == null) { trace?.Outcome(VoiceResult.NoClip); return; }

        GameWorld gw = Singleton<GameWorld>.Instance;

        trace?.Mark(VoicePoint.Source);
        IPlayer speakerPlayer;
        using (SubtitlePerformance.Measure(PerfPart.Speaker))
            speakerPlayer = ResolveSpeaker(__instance, gw);

        trace?.Mark(VoicePoint.Speaker);
        trace?.Mark(VoicePoint.BeforeEmit);
        string netIdText = clip.NetId.ToString();
        var sourceTrigger = __result.Trigger;
        trace?.Detail?.Mark(VoicePoint.ClipArguments);
        bool localSpeaker = speakerPlayer?.IsYourPlayer == true;
        var localPlayer = gw?.MainPlayer as IPlayer;
        trace?.Detail?.Mark(VoicePoint.PlayerArguments);
        EmitPhrase(__instance, speakerPlayer, netIdText, sourceTrigger,
            localSpeaker, localPlayer, clip, true, trace, tags, __result);
    }

    private static IPlayer ResolveSpeaker(SpeakerClass instance, GameWorld gw)
    {
        // 3) 解析说话者（优先：对象索引 → 再兜底）
        if (gw != null && SpeakerIndex.BeginWorld(gw)) Plugin.ClearRaidBindings();
        IPlayer speakerPlayer = SpeakerIndex.TryGetBySpeaker(instance);
        if (speakerPlayer == null && gw != null)
        {
            // Players can register before their Speaker is assigned. Only repair
            // the matching entry; never reflect over every player on a cache miss.
            var list = gw.AllAlivePlayersList;
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var player = SpeakerIndex.AsPlayer(list[i]);
                    if (player == null || !UnityCompat.SameObject(player.Speaker, instance)) continue;
                    SpeakerIndex.IndexPlayer(player);
                    speakerPlayer = player;
                    break;
                }
            }
        }

        // 失败再走 Id 映射 / 强解析 / 兜底解析
        if (speakerPlayer == null) speakerPlayer = TryResolveByProfileMap(instance);
        if (speakerPlayer == null) speakerPlayer = SpeakerResolver.TryResolveStrong(instance);
        if (speakerPlayer == null) speakerPlayer = SpeakerResolver.TryResolveFallback(instance);
        return speakerPlayer;
    }

    private static CharacterDialogue ResolveCharacter(IPlayer player, string role)
    {
        if (player == null || !CharacterDialogue.HasPacks) return null;
        var info = player.Profile?.Info;
        return CharacterDialogue.Resolve(player.ProfileId, role, (int?)info?.Settings?.Role, info?.Nickname);
    }

    // ========== 通过 BaseSpeaker.Id 直连 GameWorld 的 ProfileId→Player 映射 ==========
    private static IPlayer TryResolveByProfileMap(SpeakerClass speaker)
    {
        try
        {
            if (speaker == null) return null;

            // 先拿 speaker 的 Id（BaseSpeaker.Id 是公开属性）
            int spkId = 0;
            try { spkId = speaker.Id; } catch { }
            if (spkId == 0)
            {
                // 反射兜底
                var tr = Traverse.Create(speaker);
                object idObj = tr.Field("Id")?.GetValue() ?? tr.Property("Id")?.GetValue();
                if (idObj is int i0) spkId = i0;
                else if (idObj is string s0 && int.TryParse(s0, out var iv0)) spkId = iv0;
            }
            if (spkId == 0) return null;

            // 再从 GameWorld 拿 allAlivePlayersByID 或 AllAlivePlayersByID 映射
            var gw = Singleton<GameWorld>.Instance;
            if (gw == null) return null;

#if !GAME_IL2CPP
            var tgw = Traverse.Create(gw);

            // 私有字段或公开属性两种命名都兼容
            object dictObj =
                tgw.Field("allAlivePlayersByID")?.GetValue()
             ?? tgw.Property("AllAlivePlayersByID")?.GetValue()
             ?? tgw.Property("allAlivePlayersByID")?.GetValue();

            if (dictObj is System.Collections.IDictionary dict)
            {
                // 字典 key 可能是 int 或 string，这里都处理
                if (dict.Contains(spkId)) return dict[spkId] as IPlayer;
                var keyStr = spkId.ToString();
                if (dict.Contains(keyStr)) return dict[keyStr] as IPlayer;

                // 有些实现用 KeyValuePair<,> 迭代时更稳
                foreach (System.Collections.DictionaryEntry kv in dict)
                {
                    if (kv.Key == null || kv.Value == null) continue;
                    if (kv.Key is int ki && ki == spkId) return kv.Value as IPlayer;
                    if (kv.Key is string ks && ks == keyStr) return kv.Value as IPlayer;
                }
            }

#endif
            // 遍历 AllAlivePlayersList 比 Id / ProfileId
            var list = gw.AllAlivePlayersList;
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var ip = list[i];
                    if (ip == null) continue;

                    // 强类型：IPlayer.Id（speaker.Id 即玩家 Id）
                    try { if (ip.Id == spkId) return ip; } catch { }

                    // 兼容：ProfileId 是可转的字符串
                    try
                    {
                        var pidObj = Traverse.Create(ip).Property("ProfileId")?.GetValue()
                                  ?? Traverse.Create(ip.Profile).Property("Id")?.GetValue();
                        if (pidObj is int pi && pi == spkId) return ip;
                        if (pidObj is string ps && int.TryParse(ps, out var piv) && piv == spkId) return ip;
                    }
                    catch { }
                }
            }
        }
        catch { }
        return null;
    }

    // —— 说话者解析：合并原 Play / PlayDirect 两套实现，保留双方全部解析策略 ——
    private static class SpeakerResolver
    {
        // A. 强解析：从 Speaker 的常见 Owner/Player 成员取 IPlayer
        public static IPlayer TryResolveStrong(SpeakerClass sp)
        {
            if (sp == null) return null;
            try
            {
                var tv = Traverse.Create(sp);

                // 常见字段/属性名（取两套实现的并集）：Owner / _owner / Player / IPlayer
                object owner =
                    tv.Property("Owner")?.GetValue() ??
                    tv.Field("_owner")?.GetValue() ??
                    tv.Field("Owner")?.GetValue() ??
                    tv.Property("Player")?.GetValue() ??
                    tv.Field("Player")?.GetValue() ??
                    tv.Property("IPlayer")?.GetValue() ??
                    tv.Field("IPlayer")?.GetValue();

                // 直接是 IPlayer（Player 或 ObservedPlayer）
                var ip = owner as IPlayer;
                if (ip != null) return ip;

                // Owner 可能是 BotOwner → 取其 GetPlayer
                if (owner != null)
                {
                    var bo = owner as BotOwner;
                    if (bo != null)
                    {
                        try { return bo.GetPlayer; } catch { }
                    }
                    // 反射兜底：注意 4.1.x 是 GetPlayer 属性（旧代码取 "Player" 恒为 null）
                    var maybePlayer = Traverse.Create(owner).Property("GetPlayer")?.GetValue()
                                   ?? Traverse.Create(owner).Property("Player")?.GetValue();
                    return maybePlayer as IPlayer;
                }
            }
            catch { }
            return null;
        }

        // B. 兜底：枚举玩家列表，比较“玩家的 Speaker 与当前实例是否同一引用”，再比 Speaker.Id
        public static IPlayer TryResolveFallback(SpeakerClass sp)
        {
            if (sp == null) return null;
            try
            {
                var gw = Singleton<GameWorld>.Instance;
                if (gw == null) return null;

                // B1. 强类型快路径：AllAlivePlayersList（List<Player>）比 Player.Speaker 引用
                var list = gw.AllAlivePlayersList;
                if (list != null)
                {
                    // ResolveSpeaker has already tried exact speaker identity.
                    int spkId = SafeGetSpeakerIdFromObj(sp);
                    if (spkId != 0)
                    {
                        for (int i = 0; i < list.Count; i++)
                        {
                            var pl = list[i];
                            if (pl != null && pl.Speaker != null && pl.Speaker.Id == spkId)
                                return pl;
                        }
                    }
                }

                // B2. 反射兜底：兼容非 Player 的 IPlayer 实现（如 Fika 的观察玩家）
                foreach (var p in GetAllPlayersCompat(gw))
                {
                    if (p == null) continue;

                    var spkObj = GetPlayerSpeakerObject(p);
                    if (spkObj != null && UnityCompat.SameObject(spkObj, sp))
                        return p;
                }

                int spkId2 = SafeGetSpeakerIdFromObj(sp);
                if (spkId2 != 0)
                {
                    foreach (var p in GetAllPlayersCompat(gw))
                    {
                        var psObj = GetPlayerSpeakerObject(p);
                        int pid = SafeGetSpeakerIdFromObj(psObj);
                        if (pid != 0 && pid == spkId2) return p;
                    }
                }
            }
            catch { }

            // C. 兜底2：TrackTransform 根对象比对（原 PlayDirect 路径独有策略，现两条路径共享）
            return TryResolveByTrackRoot(sp);
        }

        // C. 兜底2：通过 TrackTransform 的根对象去比对玩家的 transform.root（极端情况下使用）
        private static IPlayer TryResolveByTrackRoot(SpeakerClass sp)
        {
            try
            {
                if (sp == null || sp.TrackTransform == null) return null;

                // 1) BifacialTransform.Original 即 UnityEngine.Transform（强类型）
                UnityEngine.Transform tf = null;
                try { tf = sp.TrackTransform.Original; } catch { }
                if (tf == null)
                {
                    // 反射兜底
                    var trB = Traverse.Create(sp.TrackTransform);
                    object tObj =
                        trB.Property("Original")?.GetValue() ??
                        trB.Field("Original")?.GetValue() ??
                        trB.Property("Transform")?.GetValue() ??
                        trB.Property("Anchor")?.GetValue();
                    tf = tObj as UnityEngine.Transform;
                }
                if (tf == null) return null;

                var root = tf.root;

                // 2) 遍历玩家，找 transform.root 相同者
                var gw = Singleton<GameWorld>.Instance;
                if (gw == null) return null;

                // 强类型快路径
                var list = gw.AllAlivePlayersList;
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        var pl = list[i];
                        if (pl == null) continue;

                        UnityEngine.Transform pt = null;
                        try { pt = pl.Transform != null ? pl.Transform.Original : null; } catch { }
                        if (pt != null && pt.root == root)
                            return pl;
                    }
                }

                // 反射兜底（非 Player 的 IPlayer 实现）
                foreach (var p in GetAllPlayersCompat(gw))
                {
                    if (p == null) continue;

                    UnityEngine.Transform pt =
                        Traverse.Create(p).Property("Transform")?.GetValue() as UnityEngine.Transform;
                    if (pt == null)
                    {
                        var go = Traverse.Create(p).Property("gameObject")?.GetValue() as UnityEngine.GameObject
                              ?? Traverse.Create(p).Field("gameObject")?.GetValue() as UnityEngine.GameObject;
                        if (go != null) pt = go.transform;
                    }

                    if (pt != null && pt.root == root)
                        return p;
                }
            }
            catch { }
            return null;
        }
    }

    private static object GetPlayerSpeakerObject(IPlayer p)
    {
        if (p == null) return null;
        try
        {
            // 强类型：Player.Speaker 是公开字段
            var pl = SpeakerIndex.AsPlayer(p);
            if (pl != null) return pl.Speaker;

            // 反射兜底（非 Player 实现）
            return Traverse.Create(p).Property("Speaker")?.GetValue()
                ?? Traverse.Create(p).Field("Speaker")?.GetValue()
                ?? Traverse.Create(p).Field("_speaker")?.GetValue();
        }
        catch { return null; }
    }

    private static int SafeGetSpeakerIdFromObj(object spkObj)
    {
        if (spkObj == null) return 0;
        try
        {
            // 强类型：BaseSpeaker.Id 是公开属性
            var bs = spkObj as SpeakerClass;
            if (bs != null) return bs.Id;

            var tr = Traverse.Create(spkObj);
            object idObj =
                tr.Property("Id")?.GetValue() ??
                tr.Field("Id")?.GetValue() ??
                tr.Field("_id")?.GetValue();

            if (idObj is int i) return i;

            int iv;
            if (idObj != null && int.TryParse(idObj.ToString(), out iv)) return iv;
        }
        catch { }
        return 0;
    }

    // —— 语音事件去重：long 复合键，避免每条语音分配字符串 key ——
    private static bool SuppressDuplicate(SpeakerClass speaker, string netIdStr, EPhraseTrigger trigger)
    {
        int spkId = SafeGetSpeakerIdFromObj(speaker);
        if (spkId == 0) return false;

        int netId = 0;
        bool hasNet = !string.IsNullOrEmpty(netIdStr) && int.TryParse(netIdStr, out netId);
        long keyNet = hasNet ? (((long)spkId << 32) | 0x80000000L | ((long)netId & 0x7FFFFFFFL)) : 0L;
        long keyTrig = ((long)spkId << 32) | ((long)(int)trigger & 0x7FFFFFFFL);
        float now = Time.unscaledTime;

        float win = GetDupWindowSec();
        if (win <= 0f)
            return false; // 允许通过（关闭去重）

        bool verbose = Settings.DanmakuDebugVerbose != null && Settings.DanmakuDebugVerbose.Value;
        float last;

        // —— 调试：打印当前检查的 Key 组合 ——
        if (verbose && LogThrottle.Allow("voice.dedup.check", 1))
        {
            try
            {
                s_Log.LogInfo("[DeDup] check spk=" + spkId
                    + " keyNet=" + (hasNet ? ("N:" + netId) : "-")
                    + " keyTrig=T:" + (int)trigger
                    + " win=" + win.ToString("0.00") + "s");
            }
            catch { }
        }

        // 命中任一键，都视为重复
        if (hasNet && s_RecentVoiceOnce.TryGetValue(keyNet, out last) && now - last < win)
        {
            if (verbose && LogThrottle.Allow("voice.dedup.hit", 1))
            {
                try { s_Log.LogInfo("[DeDup] HIT " + spkId + "|N:" + netId + " dt=" + (now - last).ToString("0.000") + " <= " + win.ToString("0.000")); } catch { }
            }
            return true;
        }
        if (s_RecentVoiceOnce.TryGetValue(keyTrig, out last) && now - last < win)
        {
            if (verbose && LogThrottle.Allow("voice.dedup.hit", 1))
            {
                try { s_Log.LogInfo("[DeDup] HIT " + spkId + "|T:" + (int)trigger + " dt=" + (now - last).ToString("0.000") + " <= " + win.ToString("0.000")); } catch { }
            }
            return true;
        }

        // 首次记录
        if (hasNet) s_RecentVoiceOnce[keyNet] = now;
        s_RecentVoiceOnce[keyTrig] = now;

        // The largest selectable dedup window is one second. Amortize expiry
        // across bursts and reuse scratch space rather than scanning per speaker.
        if (s_RecentVoiceOnce.Count > 128 && now >= _nextVoiceSweep)
        {
            _nextVoiceSweep = now + 1f;
            foreach (var kv in s_RecentVoiceOnce)
                if (now - kv.Value > 2f) ExpiredVoices.Add(kv.Key);
            foreach (var key in ExpiredVoices) s_RecentVoiceOnce.Remove(key);
            ExpiredVoices.Clear();
        }
        return false;
    }

    // —— 兼容 IPlayer 的角色标签 ——
    // aiTypeRaw / displayName / voiceKey / isFriend 由调用方每事件解析一次后传入复用
    private static string GetRoleTagFromPlayer(IPlayer p, Settings.Channel ch, bool isAi,
        string aiTypeRaw, string displayName, string voiceKey, bool isFriend)
    {
        if (p == null) return I18n.Text("Speaker.Unknown", "未知");

        if (p.IsYourPlayer)
        {
            var opt = GetSelfPronounOption(ch, false);

            if (opt == SelfPronounOption.略称) return I18n.Text("Speaker.Self", "你");
            if (opt == SelfPronounOption.玩家名)
            {
                return string.IsNullOrEmpty(displayName) ? I18n.Text("Speaker.Self", "你") : displayName;
            }
            if (opt == SelfPronounOption.声线名)
            {
                var label = MapVoiceKeyLabel(voiceKey);
                return string.IsNullOrEmpty(label) ? I18n.Text("Speaker.Self", "你") : label;
            }
        }

        // 友军玩家（队友）
        if (!isAi && isFriend && !p.IsYourPlayer)
        {
            var optTm = GetSelfPronounOption(ch, true);

            if (optTm == SelfPronounOption.略称)
            {
                // 在队友语境下，“你”按需求展示为“队友”
                return I18n.Text("Speaker.Teammate", "队友");
            }
            if (optTm == SelfPronounOption.玩家名)
            {
                return string.IsNullOrEmpty(displayName) ? I18n.Text("Speaker.Teammate", "队友") : displayName;
            }
            if (optTm == SelfPronounOption.声线名)
            {
                var label = MapVoiceKeyLabel(voiceKey);
                return string.IsNullOrEmpty(label) ? I18n.Text("Speaker.Teammate", "队友") : label;
            }
        }

        if (isAi)
        {
            var label = MapAITypeLabel(aiTypeRaw);
            return string.IsNullOrEmpty(label) ? "AI" : label;
        }

        switch (p.Side)
        {
            case EPlayerSide.Bear: return "BEAR";
            case EPlayerSide.Usec: return "USEC";
            case EPlayerSide.Savage: return "Scav";
            default: return I18n.Text("Speaker.Unknown", "未知");
        }
    }

    private static SelfPronounOption GetSelfPronounOption(Settings.Channel ch, bool teammate)
    {
        switch (ch)
        {
            case Settings.Channel.Subtitle:
                if (teammate)
                    return Subtitle.Config.Settings.SubtitleTeammateSelfPronoun != null
                        ? Subtitle.Config.Settings.SubtitleTeammateSelfPronoun.Value
                        : SelfPronounOption.玩家名;
                return Subtitle.Config.Settings.SubtitlePlayerSelfPronoun != null
                    ? Subtitle.Config.Settings.SubtitlePlayerSelfPronoun.Value
                    : SelfPronounOption.玩家名;
            case Settings.Channel.Danmaku:
                if (teammate)
                    return Subtitle.Config.Settings.DanmakuTeammateSelfPronoun != null
                        ? Subtitle.Config.Settings.DanmakuTeammateSelfPronoun.Value
                        : SelfPronounOption.玩家名;
                return Subtitle.Config.Settings.DanmakuPlayerSelfPronoun != null
                    ? Subtitle.Config.Settings.DanmakuPlayerSelfPronoun.Value
                    : SelfPronounOption.玩家名;
            case Settings.Channel.World3D:
                if (teammate)
                    return Subtitle.Config.Settings.World3DTeammateSelfPronoun != null
                        ? Subtitle.Config.Settings.World3DTeammateSelfPronoun.Value
                        : SelfPronounOption.玩家名;
                return Subtitle.Config.Settings.World3DPlayerSelfPronoun != null
                    ? Subtitle.Config.Settings.World3DPlayerSelfPronoun.Value
                    : SelfPronounOption.玩家名;
            default:
                return SelfPronounOption.玩家名;
        }
    }

    // PlayerVoice identifies the bank actually loaded by the speaker, including replicated voices.
    private static string ResolveVoiceKey(IPlayer player, SpeakerClass speaker) =>
        VoiceLanguages.NormalizeVoiceKey(TryVoiceKeyFromSpeaker(speaker)) ??
        VoiceLanguages.NormalizeVoiceKey(TryVoiceKeyFromProfile(player)) ??
        "_default";

    // 从 Profile 里各种可能的路径尝试拿 Voice
    private static string TryVoiceKeyFromProfile(IPlayer player)
    {
        if (player == null) return null;
        try
        {
            var prof = player.Profile;
            if (prof == null) return null;

            // Profile.Info 上无强类型 Voice 成员（4.1.x 编译验证），走反射多路径探测
            var tp = Traverse.Create(prof);
            var infoObj = prof.Info;
            if (infoObj != null)
            {
                var ti = Traverse.Create(infoObj);

                var v1 = ti.Property("Voice")?.GetValue() ?? ti.Field("Voice")?.GetValue();
                if (v1 != null) return v1.ToString();

                var settings = ti.Property("Settings")?.GetValue();
                if (settings != null)
                {
                    var vs = Traverse.Create(settings).Property("Voice")?.GetValue();
                    if (vs != null) return vs.ToString();
                }
            }

            var app = tp.Property("Appearance")?.GetValue();
            if (app != null)
            {
                var va = Traverse.Create(app).Property("Voice")?.GetValue();
                if (va != null) return va.ToString();
            }
        }
        catch { }
        return null;
    }

    // 从 BaseSpeaker 里拿（不同版本字段名可能不同）
    private static string TryVoiceKeyFromSpeaker(SpeakerClass spk)
    {
        if (spk == null) return null;

        // 强类型：BaseSpeaker.PlayerVoice 是公开属性
        try { if (!string.IsNullOrEmpty(spk.PlayerVoice)) return spk.PlayerVoice; } catch { }

        // 反射兜底
        try
        {
            var tr = Traverse.Create(spk);
            object pv =
                tr.Field("PlayerVoice")?.GetValue()
             ?? tr.Field("_playerVoice")?.GetValue()
             ?? tr.Property("Voice")?.GetValue();
            return pv != null ? pv.ToString() : null;
        }
        catch { return null; }
    }

    private static IEnumerable<IPlayer> GetAllPlayersCompat(GameWorld gw)
    {
        if (gw == null) yield break;

        // 强类型优先：AllAlivePlayersList（List<Player>）
        var alive = gw.AllAlivePlayersList;
        if (alive != null)
        {
            for (int i = 0; i < alive.Count; i++)
            {
                if (alive[i] != null) yield return alive[i];
            }
            yield break;
        }

#if GAME_IL2CPP
        var registered = gw.RegisteredPlayers;
        if (registered != null)
        {
            for (int i = 0; i < registered.Count; i++)
            {
                if (registered[i] != null) yield return registered[i];
            }
        }
        else if (gw.MainPlayer != null)
        {
            yield return gw.MainPlayer;
        }
#else
        var t = Traverse.Create(gw);

        // AllPlayers / AllPlayersList
        object listObj =
            t.Property("AllPlayers")?.GetValue() ??
            t.Property("AllPlayersList")?.GetValue();

        if (listObj is System.Collections.IEnumerable en1)
        {
            foreach (var o in en1)
            {
                if (o is IPlayer ip1) yield return ip1;
                else if (o != null && o.GetType().Name.Contains("Player"))
                {
                    var ip2 = o as IPlayer;
                    if (ip2 != null) yield return ip2;
                }
            }
            yield break;
        }

        // RegisteredPlayers: Dictionary<*, Player>（用反射拿值）
        var reg = t.Property("RegisteredPlayers")?.GetValue() as System.Collections.IDictionary;
        if (reg != null)
        {
            foreach (System.Collections.DictionaryEntry kv in reg)
            {
                if (kv.Value is IPlayer ip) yield return ip;
            }
            // 注意不要 return，这里还有 MainPlayer 和 Bots 可尝试
        }

        // MainPlayer
        var mainObj = t.Property("MainPlayer")?.GetValue();
        if (mainObj is IPlayer ipMain) yield return ipMain;

        // 机器人集合：_allBots / Bots / BotOwners
        var bots = t.Field("_allBots")?.GetValue() as System.Collections.IEnumerable
                ?? t.Field("Bots")?.GetValue() as System.Collections.IEnumerable
                ?? t.Property("Bots")?.GetValue() as System.Collections.IEnumerable
                ?? t.Property("BotOwners")?.GetValue() as System.Collections.IEnumerable;

        if (bots != null)
        {
            foreach (var b in bots)
            {
                // BotOwner.GetPlayer（4.1.x 强类型；旧版反射 Property("Player") 恒为 null）
                var bo = b as BotOwner;
                if (bo != null)
                {
                    IPlayer gp = null;
                    try { gp = bo.GetPlayer; } catch { }
                    if (gp != null) yield return gp;
                    continue;
                }
                var bp = Traverse.Create(b).Property("GetPlayer")?.GetValue()
                      ?? Traverse.Create(b).Property("Player")?.GetValue();
                if (bp is IPlayer ip3) yield return ip3;
            }
        }
#endif
    }

    private static float? GetDynamicHearingRange(IPlayer mainPlayer, TaggedClip clip, VoiceSample detail)
    {
        detail?.Mark(VoicePoint.HearingEntry);
        if (mainPlayer == null || clip == null)
            return null;

        try
        {
            if (!mainPlayer.IsYourPlayer) { detail?.Mark(VoicePoint.Health); return null; }
            var health = mainPlayer.HealthController;
            bool alive = health?.IsAlive == true;
            detail?.Mark(VoicePoint.Health);
            if (!alive) return null;

            var audio = Singleton<BetterAudio>.Instance;
            var listener = audio != null ? audio.ListenerPlayer : null;
            bool mismatch = listener == null || !listener.IsYourPlayer || listener.ProfileId != mainPlayer.ProfileId;
            detail?.Mark(VoicePoint.AudioListener);
            if (mismatch) return null;

            var headset = audio.CurrentHeadphonesTemplate;
            detail?.Mark(VoicePoint.Headset);
            float effectMultiplier = 1f;
            if (Settings.DynamicHearingEffectsEnabled?.Value == true)
            {
                detail?.Mark(VoicePoint.EffectsCall);
                var effects = ListenerHearingEffects.Read(audio, health, detail);
                detail?.Mark(VoicePoint.EffectsReturn);
                effectMultiplier = effects.GetRangeMultiplier(
                    Settings.DynamicHearingTinnitusRangePercent?.Value ?? DynamicHearingRange.DefaultTinnitusRangePercent,
                    Settings.DynamicHearingInfectionEffectPercent?.Value ?? DynamicHearingRange.NormalRangePercent);
                detail?.Mark(VoicePoint.Multiplier);
            }

            var falloff = clip.Falloff;
            var bonus = audio.ProtagonistHearing;
            var rolloff = headset?.RolloffMultiplier ?? 1f;
            int correction = Settings.DynamicHearingRangeCorrectionMeters?.Value ?? 0;
            detail?.Mark(VoicePoint.RangeInputs);
            var range = DynamicHearingRange.Calculate(falloff, bonus, rolloff, correction, effectMultiplier);
            detail?.Mark(VoicePoint.RangeMath);
            return range;
        }
        catch (Exception e)
        {
            if (Settings.VoiceEventDebugLog?.Value == true && LogThrottle.Allow("voice.hearing", 10))
                s_Log.LogWarning("[SubtitleDbg] dynamic hearing range unavailable: " + e.Message);
            return null;
        }
    }

    // ========== 正式补丁：统一捕捉“远端复刻语音”的播放入口 ==========
    // Fika 在对端复刻时会调用游戏本体的 BaseSpeaker.PlayDirect(trigger, index)
    // 单机/本地玩家仍由 Play(...) 后缀负责；这里仅处理“非本地玩家”，避免重复
    [HarmonyPatch(typeof(SpeakerClass), "PlayDirect")]
    internal static class Subtitle_PlayDirectPatch
    {
        static void Postfix(SpeakerClass __instance, EPhraseTrigger trigger, int index)
        {
            using (var voice = SubtitlePerformance.Measure(PerfPart.Voice))
            {
                var trace = voice.TraceVoice(true);
                if (NeedsVoiceProcessing())
                {
                    trace?.Mark(VoicePoint.Gate);
                    OnDirect(__instance, trigger, index, trace);
                }
                else trace?.Outcome(VoiceResult.ProcessingOff);
            }
        }

        internal static void OnDirect(SpeakerClass __instance, EPhraseTrigger trigger, int index, VoiceSample trace)
        {
            trace?.Mark(VoicePoint.CallbackEntry);
            try
            {
                // PlayDirect uses the bank index. Translation and targeted effects use the clip's NetId.
                if (index < 0 || __instance.PhrasesBanks?.TryGetValue(trigger, out var bank) != true)
                { trace?.Outcome(VoiceResult.InvalidBank); return; }
                var clips = bank?.Clips;
                if (clips == null || index >= clips.Length || clips[index] == null)
                { trace?.Outcome(VoiceResult.NoClip); return; }
                TaggedClip clip = clips[index];
                trigger = bank.Trigger;

                var gw = Singleton<GameWorld>.Instance;
                var main = gw?.MainPlayer;
                IPlayer mainPlayer = main as IPlayer;
                if (main != null && UnityCompat.SameObject(main.Speaker, __instance)) { trace?.Outcome(VoiceResult.LocalDirect); return; }
                trace?.Mark(VoicePoint.Source);
                IPlayer speaker;
                using (SubtitlePerformance.Measure(PerfPart.Speaker))
                    speaker = ResolveSpeaker(__instance, gw);
                trace?.Mark(VoicePoint.Speaker);
                if (speaker?.IsYourPlayer == true) { trace?.Outcome(VoiceResult.LocalDirect); return; }

                // Subtitles and danmaku can use the replicated bank while the actor is still unindexed.
                // The 3D channel needs the actor's transform and is gated in EmitPhrase.
                string netIdStr = clip.NetId.ToString();
                // —— 去重（防护 PlayDirect 自身的重复调用；本地玩家已被提前 return）——
                if (SuppressDuplicate(__instance, netIdStr, trigger))
                {
                    trace?.Outcome(VoiceResult.Duplicate);
                    const string duplicate = "FILTER: duplicate voice event";
                    Subtitle.DebugTools.DebugPhrasePanel.ObserveBotPlayback(__instance, trigger, netIdStr, duplicate, duplicate, duplicate);
                    if ((Settings.EnableDebugTools != null && Settings.EnableDebugTools.Value) ||
                        (Settings.VoiceEventDebugLog != null && Settings.VoiceEventDebugLog.Value))
                    {
                        bool ai = speaker?.IsAI == true;
                        using (SubtitlePerformance.Measure(PerfPart.VoiceHistory))
                            Subtitle.DebugTools.DebugDiagnostics.RecordVoice(ResolveVoiceKey(speaker, __instance),
                                trigger.ToString(), netIdStr, GetDisplayName(speaker, ai), GetAITypeOrPlayer(speaker, ai), null,
                                duplicate, duplicate, duplicate);
                    }
                    return;
                }
                trace?.Mark(VoicePoint.BeforeEmit);
                EmitPhrase(__instance, speaker, netIdStr, trigger, false, mainPlayer, clip, false, trace);
            }
            catch (Exception e)
            {
                trace?.Outcome(VoiceResult.DirectException);
                if (Subtitle.Utils.LogThrottle.Allow("Patch.SpeakPatch.cs.1295", 10))
                    s_Log.LogWarning("[Subtitle] PlayDirectPatch failed: " + e);
            }
        }
    }
}
