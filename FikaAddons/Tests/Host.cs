// Public surfaces used by the offline tests. The shipping projects compile
// against SPT and the official Fika DLL, never against this test assembly.
using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using EFT;
using Fika.Core.Main.Players;
using Fika.Core.Networking;
using Subtitle.Utils;
using UnityEngine;

namespace BepInEx.Configuration
{
    public sealed class ConfigEntry<T> { public T Value { get; set; } }
}

namespace BepInEx
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class BepInPlugin : Attribute { public BepInPlugin(string id, string name, string version) { } }
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public sealed class BepInDependency : Attribute { public BepInDependency(string id, string version) { } }
    public sealed class Logger
    {
        public void LogInfo(string message) { }
        public void LogDebug(string message) { }
        public bool ExpectFailure;
        public int Warnings;
        public void LogWarning(string message)
        {
            if (!ExpectFailure) throw new InvalidOperationException(message);
            Warnings++;
        }
    }
}

namespace BepInEx
{
    public abstract class BaseUnityPlugin : Component
    {
        public Logger Logger { get; } = new();
    }
}

namespace BepInEx.Bootstrap
{
    public static class Chainloader
    {
        public sealed record Details(Version Version);
        public sealed record PluginInfo(Details Metadata, Component Instance = null);
        public static Dictionary<string, PluginInfo> PluginInfos { get; } = new();
    }
}

namespace Comfort.Common
{
    public static class Singleton<T> where T : class { public static T Instance { get; set; } }
}

namespace UnityEngine
{
    public class Component { }
    public readonly record struct Vector3(float x, float y, float z)
    {
        public float sqrMagnitude => x * x + y * y + z * z;
        public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x - b.x, a.y - b.y, a.z - b.z);
        public static float Distance(Vector3 a, Vector3 b) => MathF.Sqrt((a - b).sqrMagnitude);
    }
    public class Transform
    {
        public Vector3 position;
        public bool UseImitation;
        public Transform Original;
    }
    public sealed class Camera { public Transform transform = new(); }
    public static class Time { public static int frameCount; public static float unscaledTime; }
}

namespace EFT
{
    // EFT 0.16.9.40743, including non-contiguous public values.
    public enum WildSpawnType
    {
        marksman = 0, assault = 1, bossTest = 2, bossBully = 3,
        followerTest = 4, followerBully = 5, bossKilla = 6, bossKojaniy = 7,
        followerKojaniy = 8, pmcBot = 9, cursedAssault = 10, bossGluhar = 11,
        followerGluharAssault = 12, followerGluharSecurity = 13, followerGluharScout = 14, followerGluharSnipe = 15,
        followerSanitar = 16, bossSanitar = 17, test = 18, assaultGroup = 19,
        sectantWarrior = 20, sectantPriest = 21, bossTagilla = 22, followerTagilla = 23,
        exUsec = 24, gifter = 25, bossKnight = 26, followerBigPipe = 27,
        followerBirdEye = 28, bossZryachiy = 29, followerZryachiy = 30, bossBoar = 32,
        followerBoar = 33, arenaFighter = 34, arenaFighterEvent = 35, bossBoarSniper = 36,
        crazyAssaultEvent = 37, peacefullZryachiyEvent = 38, sectactPriestEvent = 39, ravangeZryachiyEvent = 40,
        followerBoarClose1 = 41, followerBoarClose2 = 42, bossKolontay = 43, followerKolontayAssault = 44,
        followerKolontaySecurity = 45, shooterBTR = 46, bossPartisan = 47, spiritWinter = 48,
        spiritSpring = 49, peacemaker = 50, pmcBEAR = 51, pmcUSEC = 52,
        skier = 53, sectantPredvestnik = 57, sectantPrizrak = 58, sectantOni = 59,
        infectedAssault = 60, infectedPmc = 61, infectedCivil = 62, infectedLaborant = 63,
        infectedTagilla = 64, bossTagillaAgro = 65, bossKillaAgro = 66, tagillaHelperAgro = 67
    }
    public enum EPlayerSide { Bear, Usec, Savage }
    public enum EPointOfView { FirstPerson, FreeCamera }
    public enum ExitStatus { Survived }
    public class BaseSpeaker
    {
        public int Id;
#if FIKA_SOURCE
        public Action<EPhraseTrigger, int> Playback;
        public void PlayDirect(EPhraseTrigger trigger, int index) => Playback(trigger, index);
#endif
    }
    public class BotSettings { public WildSpawnType Role; }
    public class Info { public BotSettings Settings; public string GroupId; }
    public class Profile { public Info Info; }
    public class Bot { public Profile Profile; }
    public class AIData { public Bot BotOwner; }
    public class Bones { public Transform Head; }
    public class Body { public ConfigEntry<EPointOfView> PointOfView = new(); }

    public interface IPlayer
    {
        bool IsAI { get; }
        bool IsYourPlayer { get; }
        string GroupId { get; }
        EPlayerSide Side { get; }
        Profile Profile { get; }
        AIData AIData { get; }
        Transform Transform { get; }
        Vector3 Position { get; }
    }

    public class Player : IPlayer
    {
        public bool IsAI { get; set; }
        public bool IsYourPlayer { get; set; }
        public string GroupId { get; set; }
        public EPlayerSide Side { get; set; } = EPlayerSide.Savage;
        public Profile Profile { get; set; }
        public AIData AIData { get; set; }
        public Transform Transform { get; set; } = new();
        public Vector3 Position => Transform.position;
        public EPointOfView PointOfView;
        public Body PlayerBody;
        public Bones PlayerBones;
        public BaseSpeaker Speaker;
        public GameWorld GameWorld;
    }

    public class GameWorld
    {
        public int Reads;
        public Player MainPlayer;
        public readonly List<Player> Players = new();
        public readonly List<IPlayer> RegisteredPlayers = new();
        public List<Player> AllAlivePlayersList { get { Reads++; return Players; } }
    }
}

namespace Fika.Core.Main.Players
{
    public class FikaPlayer : Player
    {
        public bool IsObservedAI;
#if FIKA_SOURCE
        public sealed class ActiveObject { public bool activeSelf = true; }
        public sealed class Health { public bool IsAlive = true; }
        public ActiveObject gameObject = new();
        public Health HealthController = new();
#endif
        public static Action<FikaPlayer> OnPlayerSpawned { get; set; }
        public static Action<FikaPlayer> OnPlayerDestroyed { get; set; }
    }
    public sealed class FikaBot : FikaPlayer { }
    public sealed class ObservedPlayer : FikaPlayer { }
}

namespace Fika.Core.Main.FreeCamera
{
    public class FreeCameraController { public bool IsScriptActive; }
}

namespace Fika.Core.Main.Components
{
    public class CoopHandler
    {
        public Dictionary<int, FikaPlayer> Players = new();
        public static bool TryGetCoopHandler(out CoopHandler coop)
        {
            var manager = Utils.FikaGlobals.NetworkManager;
            coop = manager?.CoopHandler;
            return manager != null;
        }
    }
}

namespace Fika.Core.Networking
{
    public interface IFikaNetworkManager { Main.Components.CoopHandler CoopHandler { get; } }
    public sealed class NetworkManager : IFikaNetworkManager
    {
        public Main.Components.CoopHandler CoopHandler { get; set; } = new();
    }
}

namespace Fika.Core.Main.Utils
{
    public static class FikaBackendUtils
    {
        public static bool IsHeadless;
        public static bool IsSpectator;
    }

    public static class FikaGlobals
    {
        public static IFikaNetworkManager NetworkManager
        {
            get => Comfort.Common.Singleton<IFikaNetworkManager>.Instance;
            set => Comfort.Common.Singleton<IFikaNetworkManager>.Instance = value;
        }
        public static bool IsGroupMember(Player player) => player.GroupId == "Fika";
    }
}

#if FIKA_SOURCE
// The upstream Execute path does not touch the wire. Fail loudly if that changes.
public enum EPhraseTrigger { None, OnFight }

#if FIKA_POOLED
// Only the storage boundary is simulated for the original 2.4 packet API.
// CreateInstance, FromValue, Execute and Dispose come from the supplied source.
namespace Fika.Core.Networking.Pooling
{
    using Packets.Player.Common.SubPackets;
    public interface IPoolSubPacket : IDisposable { }
    public enum ECommonSubPacketType { Phrase }
    public sealed class CommonSubPacketPoolManager
    {
        public static CommonSubPacketPoolManager Instance { get; } = new();
        public T GetPacket<T>(ECommonSubPacketType type) => (T)(object)PhrasePacket.CreateInstance();
    }
}
#endif
public sealed class NetDataReader
{
    public T GetEnum<T>() => throw new NotSupportedException();
    public int GetInt() => throw new NotSupportedException();
}
public sealed class NetDataWriter
{
    public void PutEnum<T>(T value) => throw new NotSupportedException();
    public void Put(int value) => throw new NotSupportedException();
}
#else
namespace Fika.Core.Modding.Events
{
    public abstract class FikaEvent { }
    public sealed class GameWorldStartedEvent(GameWorld world) : FikaEvent { public GameWorld GameWorld { get; } = world; }
    public sealed class FikaGameEndedEvent : FikaEvent
    {
        public FikaGameEndedEvent(bool isServer, ExitStatus status, string exitName) { }
    }
    public sealed class FikaNetworkManagerDestroyedEvent(IFikaNetworkManager manager) : FikaEvent
    {
        public IFikaNetworkManager Manager { get; } = manager;
    }
}

namespace Fika.Core.Modding
{
    public static class FikaEventDispatcher
    {
        public delegate void FikaEventHandler(Events.FikaEvent e);
        private static FikaEventHandler _callback;
        public static bool FailSubscription;
        public static event FikaEventHandler OnFikaEvent
        {
            add
            {
                if (FailSubscription) throw new MissingMethodException("Simulated event registration failure");
                _callback += value;
            }
            remove => _callback -= value;
        }
        public static void DispatchEvent<T>(T e) where T : Events.FikaEvent => _callback?.Invoke(e);
    }
}

#endif

namespace SubtitleSystem
{
    internal static class SubtitleManager
    {
        internal static Camera Camera;
        internal static Camera GetGameplayCamera() => Camera;
    }
}

namespace Subtitle.Config
{
    internal partial class Settings
    {
        internal static ConfigEntry<DistanceOriginMode> DistanceOrigin = new();
        internal static ConfigEntry<bool> DynamicHearingRangeEnabled = new() { Value = true };
        internal static Dictionary<string, string> Labels = new(StringComparer.OrdinalIgnoreCase);
        internal static void EnsureUserRoleMapLoaded() { }
        internal static string GetRoleLabel(string role, string fallback) => Labels.GetValueOrDefault(role, fallback);
        internal static void Map(string role, RoleKind kind)
        {
            s_UserRoleKindMapExact = new(StringComparer.OrdinalIgnoreCase) { [role] = kind };
            s_UserRoleKindMapPrefix = new() { new("followergluhar", RoleKind.Raider) };
        }
        internal static void Show(Channel channel, RoleKind kind, bool visible) =>
            s_AiRoleVisibility[(int)channel * RoleSlots + (int)kind] = new() { Value = visible };
    }
}

namespace Subtitle.Utils
{
    internal static class UnityCompat
    {
        internal static bool SameObject(object a, object b) => ReferenceEquals(a, b);
        internal static object ObjectIdentity(object instance) => instance;
    }
}

namespace Subtitle
{
    public static class Plugin
    {
        public const string PluginGuid = "com.volcano.subtitle", PluginVersion = "2.4.4";
        public static BepInEx.Logger Log { get; } = new();
        public static int Cleared;
        public static void ClearRaidBindings() { Cleared++; SubtitleObserver.Reset(); }
        public static void EndCoopWorld(GameWorld world)
        {
            if (SpeakerIndex.EndWorld(world)) ClearRaidBindings();
        }
    }
}
