using System;
using System.IO;
using System.Text.Json;
using BepInEx.Bootstrap;
using Comfort.Common;
using EFT;
using Fika.Core.Main.FreeCamera;
using Fika.Core.Main.Players;
using Fika.Core.Main.Utils;
using Fika.Core.Modding;
using Fika.Core.Modding.Events;
using Fika.Core.Networking;
using Subtitle;
using Subtitle.Compatibility;
using Subtitle.Config;
using Subtitle.Utils;
using SubtitleSystem;
using UnityEngine;
using Channel = Subtitle.Config.Settings.Channel;
using Kind = Subtitle.Config.Settings.RoleKind;
using Role = EFT.WildSpawnType;

int checks = 0;
void Check(bool expected, string message)
{
    if (!expected) throw new Exception(message);
    checks++;
}
Profile ProfileFor(Role role) => new() { Info = new() { Settings = new() { Role = role } } };
var world = new GameWorld { MainPlayer = new Player { IsYourPlayer = true } };
Singleton<GameWorld>.Instance = world;
var player = new ObservedPlayer
{
    GameWorld = world, IsAI = false, IsObservedAI = true, Side = EPlayerSide.Savage,
    Profile = ProfileFor(Role.followerBully), Speaker = new() { Id = 23 }
};
world.Players.Add(player);
var manager = new NetworkManager();
FikaGlobals.NetworkManager = manager;
var compatibleCore = new Version(2, 4, 4);
for (int patch = 0; patch <= 7; patch++)
    Check(FikaSubtitlePlugin.Supports(new Version(2, 4, patch), compatibleCore), $"Fika 2.4.{patch}");
Check(!FikaSubtitlePlugin.Supports(null, compatibleCore) &&
    !FikaSubtitlePlugin.Supports(new(2, 3, 9), compatibleCore) &&
    !FikaSubtitlePlugin.Supports(new(3, 0, 0), compatibleCore) &&
    !FikaSubtitlePlugin.Supports(new(2, 4, 7), new(2, 4, 3)), "version guards");
Chainloader.PluginInfos.Add(Plugin.PluginGuid, new(new(compatibleCore)));
Chainloader.PluginInfos.Add("com.fika.core", new(new(new(2, 4, 0))));
var plugin = new FikaSubtitlePlugin();

// Reproduce the reported branch using identical metadata before/after enabling the adapter.
var native = SpeakerIdentity.Read(player, false);
Check(!native.IsAi && native.Kind == Kind.Scav, "An EFT-only reader sees a non-AI Savage");
plugin.Awake();
plugin.Start();
Check(FikaPlayer.OnPlayerSpawned != null, "one-time client start");
var adapter = (FikaSession)SpeakerIdentity.Coop;
adapter.Subscribe();
Check(FikaPlayer.OnPlayerSpawned.GetInvocationList().Length == 1, "no duplicate callbacks");
FikaEventDispatcher.DispatchEvent(new GameWorldStartedEvent(world));
Check(SpeakerIdentity.InCoopRaid(world) && !SpeakerIdentity.InCoopRaid(new GameWorld()) &&
    !SpeakerIdentity.InCoopRaid(null), "raid lifetime is distinct from standalone and hideout worlds");
FikaPlayer.OnPlayerSpawned(player);
var replica = player.Speaker;
Check(SpeakerIndex.TryGetBySpeaker(new BaseSpeaker { Id = replica.Id }) == null, "numeric Id never substitutes for an actor");
SpeakerIndex.IndexPlayer(player);
Check(ReferenceEquals(SpeakerIndex.TryGetBySpeaker(replica), player), "duplicate registration preserves owner");
var actor = SpeakerIndex.ResolveSpeaker(replica, world);
var resolved = SpeakerIdentity.Read(actor, false);
Check(ReferenceEquals(player, actor) && world.Reads == 0, "public spawn indexed the exact native speaker");
Check(resolved.Source == SpeakerSource.ObservedBot && resolved.RoleId == 5 &&
    resolved.Kind == Kind.BossFollower && resolved.Role == "followerBully", "replicated Reshala follower");
Console.WriteLine($"Same inputs, native IsAI=false, IsObservedAI=true, Savage, followerBully -> {native.Kind} / {resolved.Kind}");
#if FIKA_SOURCE
int callbacks = 0;
player.Speaker.Playback = (trigger, index) =>
{
    callbacks++;
    Check(trigger == EPhraseTrigger.OnFight && index == 7, "Fika forwards the phrase trigger and index");
    var received = SpeakerIdentity.Read(SpeakerIndex.ResolveSpeaker(player.Speaker, world), false);
    Check(received.Kind == Kind.BossFollower && received.Source == SpeakerSource.ObservedBot &&
        received.Visible(Channel.World3D), "Fika phrase selected the replicated follower");
};
#if FIKA_POOLED
using var packet = Fika.Core.Networking.Packets.Player.Common.SubPackets.PhrasePacket.FromValue(EPhraseTrigger.OnFight, 7);
#else
var packet = new Fika.Core.Networking.Packets.Player.Common.SubPackets.PhrasePacket(EPhraseTrigger.OnFight, 7);
#endif
packet.Execute(player);
player.HealthController.IsAlive = false;
packet.Execute(player);
player.HealthController.IsAlive = true;
player.gameObject.activeSelf = false;
packet.Execute(player);
player.gameObject.activeSelf = true;
Check(callbacks == 1, "only active and living replicas play phrases");
Console.WriteLine("Ran upstream PhrasePacket.Execute and FikaEventDispatcher with a simulated EFT speaker.");
#endif
player.GroupId = "Fika";
world.MainPlayer.GroupId = player.GroupId;

var followers = new[]
{
    Role.followerTest, Role.followerBully, Role.followerKojaniy, Role.followerGluharAssault, Role.followerGluharSecurity,
    Role.followerGluharScout, Role.followerGluharSnipe, Role.followerSanitar, Role.followerTagilla, Role.followerZryachiy,
    Role.followerBoar, Role.bossBoarSniper, Role.followerBoarClose1, Role.followerBoarClose2, Role.followerKolontayAssault,
    Role.followerKolontaySecurity, Role.tagillaHelperAgro
};
foreach (var locale in new[] { "ch", "en", "ru" })
{
    Settings.Labels.Clear();
    using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,
        "locales", locale, "RoleType.jsonc")), new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
    foreach (var label in file.RootElement.EnumerateObject())
        Settings.Labels.Add(label.Name, label.Value.ValueKind == JsonValueKind.String ?
            label.Value.GetString() : label.Value.GetProperty("Name").GetString());
    foreach (var role in Enum.GetValues<Role>())
    {
        var identity = SpeakerIdentity.Read(new FikaBot { Profile = ProfileFor(role) }, false);
        Check(identity.RoleId == (int)role && identity.Role == role.ToString() &&
            identity.IsAi && !string.IsNullOrWhiteSpace(identity.AiLabel), $"{locale} role {role}");
    }
    foreach (var role in followers)
    {
        player.Profile = ProfileFor(role);
        var bot = SpeakerIdentity.Read(player, false);
        Check(bot.Kind == Kind.BossFollower && bot.IsAi && !bot.Friendly && bot.RoleId == (int)role, $"observed {role}");
        var host = SpeakerIdentity.Read(new FikaBot { Profile = player.Profile, IsAI = false }, false);
        Check(host.Kind == bot.Kind && host.Source == SpeakerSource.HostBot, $"host {role}");
        Check(!string.IsNullOrWhiteSpace(bot.AiLabel) && bot.AiLabel != role.ToString() &&
            bot.AiLabel != Settings.Labels["assault"] && host.AiLabel == bot.AiLabel, $"{locale} label for {role}");
        foreach (var selected in Enum.GetValues<Channel>())
        {
            Settings.Show(selected, Kind.Scav, false);
            Check(bot.Visible(selected), $"Scav visibility leaked to {role} / {selected}");
            Settings.Show(selected, Kind.BossFollower, false);
            foreach (var other in Enum.GetValues<Channel>())
                Check(bot.Visible(other) == (selected != other), $"follower visibility {role} / {selected} / {other}");
            Settings.Show(selected, Kind.BossFollower, true);
            Settings.Show(selected, Kind.Scav, true);
        }
    }
}
Console.WriteLine($"Verified {followers.Length} follower roles on host and client, 3 languages, 3 channel filters.");
foreach (var (role, expected) in new[]
{
    (Role.assault, Kind.Scav), (Role.marksman, Kind.Scav), (Role.bossBully, Kind.Bosses),
    (Role.followerBigPipe, Kind.Goons), (Role.followerBirdEye, Kind.Goons), (Role.bossKnight, Kind.Goons),
    (Role.pmcBEAR, Kind.PmcBear), (Role.pmcUSEC, Kind.PmcUsec), (Role.pmcBot, Kind.Raider),
    (Role.exUsec, Kind.Rogue), (Role.infectedAssault, Kind.Zombie), (Role.sectantWarrior, Kind.Cultist),
    (Role.bossKillaAgro, Kind.Bosses), (Role.bossTagillaAgro, Kind.Bosses)
})
{
    player.Profile = ProfileFor(role);
    Check(SpeakerIdentity.Read(player, false).Kind == expected, role.ToString());
}
player.Profile = null;
Check(SpeakerIdentity.Read(player, false).Kind == Kind.Unknown, "missing role is not an assault bot");
player.AIData = new() { BotOwner = new() { Profile = ProfileFor(Role.followerBoar) } };
Check(SpeakerIdentity.Read(player, false).RoleId == 33, "public BotOwner fallback");
player.Profile = ProfileFor(Role.followerGluharSecurity);
Check(SpeakerIdentity.Read(player, false).RoleId == 13, "newly available profile now takes precedence");
var human = new ObservedPlayer { Side = EPlayerSide.Savage, IsAI = true, Profile = player.Profile };
Settings.Show(Channel.Subtitle, Kind.Scav, false);
var scav = SpeakerIdentity.Read(human, false);
Check(!scav.IsAi && scav.Kind == Kind.Scav && scav.Visible(Channel.Subtitle), "player Scav ignores AI filters");
human.GroupId = "Fika";
world.MainPlayer.GroupId = null;
Check(SpeakerIdentity.Read(human, false).Kind == Kind.Teammate, "Fika teammate before local group loads");
human.GroupId = "group";
Check(!SpeakerIdentity.Read(human, false).Friendly, "unrelated player");
world.MainPlayer.GroupId = human.GroupId;
Check(SpeakerIdentity.Read(human, false).Friendly, "group changes on same main player");
Check(SpeakerIdentity.Read(world.MainPlayer, true).Kind == Kind.Player, "local player wins");
Check(SpeakerIdentity.Read(null, false).Kind == Kind.Unknown, "no actor");
Check(SpeakerIdentity.Read(new Player { IsAI = true, Profile = player.Profile }, false).Kind == Kind.BossFollower,
    "unmodified EFT AI when companion is present");

// Simulate an actor initialized after RegisterPlayer, a reused Id, a reconnect, and a map transition.
var wrong = new ObservedPlayer { GameWorld = world, Speaker = new() { Id = 23 } };
manager.CoopHandler.Players[23] = wrong;
var late = new ObservedPlayer { GameWorld = world };
FikaPlayer.OnPlayerSpawned(late);
late.Speaker = new() { Id = 23 };
world.Players.Add(late);
Check(SpeakerIndex.ResolveSpeaker(late.Speaker, world) == late && world.Reads == 1, "Id collision repaired via native speaker");
for (int i = 0; i < 1000; i++)
    if (SpeakerIndex.ResolveSpeaker(late.Speaker, world) != late) throw new Exception("lost binding");
Check(world.Reads == 1, "hot cache avoids repeated player list scans");
// Tiered JIT can allocate once while replacing a method. Report the median
// and check that warm lookups do not allocate on a per-utterance basis.
long[] allocations = new long[5];
for (int pass = 0; pass < allocations.Length; pass++)
{
    long startBytes = GC.GetAllocatedBytesForCurrentThread();
    for (int i = 0; i < 10000; i++)
        if (SpeakerIndex.ResolveSpeaker(late.Speaker, world) != late) throw new Exception("lost binding");
    allocations[pass] = GC.GetAllocatedBytesForCurrentThread() - startBytes;
}
Console.WriteLine($"10,000 warm lookups, simulated objects, allocated bytes per run: {string.Join(", ", allocations)}");
Array.Sort(allocations);
Check(allocations[2] == 0 && world.Reads == 1, "cached speaker lookup should not allocate or scan the world");
Check(SpeakerIndex.ResolveSpeaker(wrong.Speaker, world) == wrong && world.Reads == 1, "verified registry hit");
Check(SpeakerIndex.ResolveSpeaker(new BaseSpeaker { Id = 23 }, world) == null, "no ownership by numeric ID");
var old = late.Speaker;
late.Speaker = new() { Id = 23 };
Check(SpeakerIndex.TryGetBySpeaker(old) == null, "stale audio removed without a destruction event");
FikaPlayer.OnPlayerSpawned(late);
var replacement = new ObservedPlayer { GameWorld = world, Speaker = late.Speaker };
FikaPlayer.OnPlayerSpawned(replacement);
FikaPlayer.OnPlayerDestroyed(late);
Check(SpeakerIndex.TryGetBySpeaker(replacement.Speaker) == replacement, "delayed destruction preserves new owner");
FikaPlayer.OnPlayerDestroyed(replacement);
Check(SpeakerIndex.TryGetBySpeaker(replacement.Speaker) == null, "destroyed actor released");
var registered = new ObservedPlayer { GameWorld = world, Speaker = new() { Id = 45 } };
world.RegisteredPlayers.Add(registered);
Check(SpeakerIndex.ResolveSpeaker(registered.Speaker, world) == registered, "registered spectator outside alive list");
var otherWorldActor = new ObservedPlayer { GameWorld = new GameWorld(), Speaker = new() { Id = 77 } };
manager.CoopHandler.Players[77] = otherWorldActor;
Check(SpeakerIndex.ResolveSpeaker(otherWorldActor.Speaker, world) == null, "registry cannot import a different world");
manager.CoopHandler = null;
Check(SpeakerIndex.ResolveSpeaker(new BaseSpeaker(), world) == null, "unavailable handler");
var newWorld = new GameWorld { MainPlayer = world.MainPlayer };
Singleton<GameWorld>.Instance = newWorld;
FikaGlobals.NetworkManager = new NetworkManager();
FikaEventDispatcher.DispatchEvent(new GameWorldStartedEvent(newWorld));
FikaPlayer.OnPlayerSpawned(player);
FikaEventDispatcher.DispatchEvent(new GameWorldStartedEvent(world));
Check(SpeakerIdentity.InCoopRaid(newWorld), "stale world callback cannot take ownership of the overlay");
FikaEventDispatcher.DispatchEvent(new FikaNetworkManagerDestroyedEvent(manager));
Check(Plugin.Cleared == 1 && SpeakerIndex.IsWorld(newWorld) && SpeakerIndex.TryGetBySpeaker(replica) == null,
    "world transit, old spawn and old network shutdown");
FikaEventDispatcher.DispatchEvent(new FikaGameEndedEvent(false, ExitStatus.Survived, "test"));
FikaEventDispatcher.DispatchEvent(new FikaNetworkManagerDestroyedEvent(FikaGlobals.NetworkManager));
Check(!SpeakerIdentity.InCoopRaid(newWorld) && !SpeakerIndex.HasWorld && Plugin.Cleared == 2, "idempotent raid end");
FikaEventDispatcher.DispatchEvent(new GameWorldStartedEvent(newWorld));
FikaEventDispatcher.DispatchEvent(new FikaNetworkManagerDestroyedEvent(FikaGlobals.NetworkManager));
Check(!SpeakerIndex.HasWorld && Plugin.Cleared == 3, "disconnect without game end");

var cam = new FreeCameraController { IsScriptActive = true };
Singleton<FreeCameraController>.Instance = cam;
SubtitleManager.Camera = new Camera();
SubtitleManager.Camera.transform.position = new(1, 0, 0);
var sample = SubtitleObserver.Read();
Check(sample.Spectating && sample.UsesCamera && !sample.UseDynamicHearing &&
    sample.DistanceTo(new Vector3(16, 0, 0)) == 15, "nearby Fika freecam overrides automatic heuristic");
Settings.DistanceOrigin.Value = DistanceOriginMode.Player;
Check(!SubtitleObserver.Read().UsesCamera, "explicit body origin respected");
Settings.DistanceOrigin.Value = DistanceOriginMode.Auto;
cam.IsScriptActive = false;
FikaBackendUtils.IsSpectator = true;
Time.frameCount++;
Check(SubtitleObserver.Read().UsesCamera, "spectator-only session");
FikaBackendUtils.IsSpectator = false;
Time.frameCount++;
Check(!SubtitleObserver.Read().UsesCamera && SubtitleObserver.Read().UseDynamicHearing, "return to normal view");
Settings.DistanceOrigin.Value = DistanceOriginMode.Camera;
SubtitleManager.Camera = null;
Time.frameCount++;
Check(!SubtitleObserver.Read().UsesCamera, "camera missing at scene change");

var gate = new VoiceEventGate();
gate.Prepare();
Check(!gate.Suppress(replica, 2, 5, 1, .4f) && gate.Suppress(replica, 2, 5, 1.1f, .4f), "Play / PlayDirect duplicate");
Check(!gate.Suppress(wrong.Speaker, 2, 5, 1.1f, .4f), "second speaker, same event");
Check(!gate.Suppress(replica, 3, 5, 1.1f, .4f), "same speaker, different bank");
Check(!gate.Suppress(replica, 2, 6, 1.1f, .4f), "same speaker, different clip");
Check(!gate.Suppress(replica, 2, 5, 1.6f, .4f), "window elapsed");
Check(!gate.Suppress(replica, 2, 5, 1.61f, 0), "dedup disabled");
gate.Clear();
Check(!gate.Suppress(replica, 2, 5, 1.62f, .4f), "dedup reset");
BaseSpeaker last = null;
for (int i = 1; i < 10000; i++)
    if (gate.Suppress(last = new() { Id = 42 }, 1, 2, i / 100f, .4f)) throw new Exception("unrelated voice suppressed");
Check(gate.Suppress(last, 1, 2, 100, .4f), "expiry sweep preserves recent entries");

Settings.Map("followerbully", Kind.Bosses);
Check(SpeakerIdentity.Read(new FikaBot { Profile = ProfileFor(Role.followerBully) }, false).Kind == Kind.Bosses,
    "custom exact role override preserved");
Check(SpeakerIdentity.Read(player, false).Kind == Kind.Raider, "custom prefix role override preserved");
plugin.OnDestroy();
FikaEventDispatcher.DispatchEvent(new GameWorldStartedEvent(newWorld));
Check(!SpeakerIndex.HasWorld && SpeakerIdentity.Coop == null && FikaPlayer.OnPlayerSpawned == null &&
    FikaPlayer.OnPlayerDestroyed == null, "clean unload");
FikaBackendUtils.IsHeadless = true;
plugin.Awake();
plugin.Start();
Check(SpeakerIdentity.Coop.Headless && FikaPlayer.OnPlayerSpawned == null, "local headless skips hooks");
plugin.OnDestroy();
FikaBackendUtils.IsHeadless = false;
#if !FIKA_SOURCE
plugin.Logger.ExpectFailure = true;
FikaEventDispatcher.FailSubscription = true;
plugin.Awake();
plugin.Start();
Check(SpeakerIdentity.Coop == null && FikaPlayer.OnPlayerSpawned == null &&
    FikaPlayer.OnPlayerDestroyed == null && plugin.Logger.Warnings == 1, "failed Fika subscription detaches the optional adapter");
FikaEventDispatcher.DispatchEvent(new GameWorldStartedEvent(world));
Check(!SpeakerIndex.HasWorld, "no stale world callbacks after a partial subscription");
FikaEventDispatcher.FailSubscription = false;
plugin.Logger.ExpectFailure = false;
plugin.Awake();
plugin.Start();
Check(FikaPlayer.OnPlayerSpawned.GetInvocationList().Length == 1, "recovery binds exactly once");
plugin.OnDestroy();
#endif
for (int i = 0; i < 25; i++)
{
    plugin.Awake();
    plugin.Awake();
    plugin.Start();
    plugin.Start();
    Check(FikaPlayer.OnPlayerSpawned.GetInvocationList().Length == 1 &&
        FikaPlayer.OnPlayerDestroyed.GetInvocationList().Length == 1, "resubscribe exactly once");
    FikaEventDispatcher.DispatchEvent(new GameWorldStartedEvent(newWorld));
    Check(SpeakerIdentity.InCoopRaid(newWorld), "new session bound");
    plugin.OnDestroy();
    FikaEventDispatcher.DispatchEvent(new GameWorldStartedEvent(newWorld));
    Check(!SpeakerIndex.HasWorld && FikaPlayer.OnPlayerSpawned == null &&
        FikaPlayer.OnPlayerDestroyed == null, "no stale subscriptions");
}
Console.WriteLine($"PASS: {checks} offline co-op checks. No game, server or network connection was used.");
