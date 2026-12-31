// Public API and plugin discovery checks. Run once per official Fika.Core.dll,
// always pointing at the same pair of shipping binaries. No game code is executed.
using BepInEx;
using Mono.Cecil;
using System.Runtime.Loader;
using System.Runtime.CompilerServices;
using System.Reflection;
using System.Security.Cryptography;

if (args.Length != 4) throw new ArgumentException("Expected SPT root, Subtitle.dll, add-on DLL, Fika.Core.dll");
var paths = args.Select(Path.GetFullPath).ToArray();
var managed = Path.Combine(paths[0], "EscapeFromTarkov_Data", "Managed");
var dirs = new[] { Path.GetDirectoryName(paths[3]), Path.GetDirectoryName(paths[2]), Path.GetDirectoryName(paths[1]),
    managed, Path.Combine(paths[0], "BepInEx", "core"), Path.Combine(paths[0], "BepInEx", "plugins", "spt") };
using var resolver = new DefaultAssemblyResolver();
foreach (var dir in dirs) resolver.AddSearchDirectory(dir);
var options = new ReaderParameters { AssemblyResolver = resolver };
using var core = AssemblyDefinition.ReadAssembly(paths[1], options);
using var addon = AssemblyDefinition.ReadAssembly(paths[2], options);
using var fika = AssemblyDefinition.ReadAssembly(paths[3], options);
using var eft = AssemblyDefinition.ReadAssembly(Path.Combine(managed, "Assembly-CSharp.dll"), options);

static void Require(bool ok, string issue)
{
    if (!ok) throw new InvalidDataException(issue);
}

AssemblyLoadContext.Default.Resolving += (ctx, name) =>
{
    foreach (var dir in dirs)
    {
        var file = Path.Combine(dir, name.Name + ".dll");
        if (File.Exists(file)) return ctx.LoadFromAssemblyPath(file);
    }
    return null;
};
var context = AssemblyLoadContext.Default;
var client = context.LoadFromAssemblyPath(paths[3]);
var main = context.LoadFromAssemblyPath(paths[1]);
var extension = context.LoadFromAssemblyPath(paths[2]);

static (BepInPlugin Metadata, BepInDependency[] Dependencies) Discover(AssemblyDefinition ass, Assembly runtime, string id)
{
    var type = ass.MainModule.Types.Single(t => t.IsPublic && t.CustomAttributes.Any(a =>
        a.AttributeType.FullName == "BepInEx.BepInPlugin" && (string)a.ConstructorArguments[0].Value == id));
    var plugin = runtime.GetType(type.FullName, true);
    var metadata = MetadataHelper.GetMetadata(plugin);
    Require(metadata?.GUID == id && typeof(BaseUnityPlugin).IsAssignableFrom(plugin), "BepInEx metadata for " + id);
    return (metadata, MetadataHelper.GetDependencies(plugin).ToArray());
}

const string coreId = "com.volcano.subtitle", fikaId = "com.fika.core";
var coreInfo = Discover(core, main, coreId);
var addonInfo = Discover(addon, extension, "com.volcano.subtitle.fika");
var fikaInfo = Discover(fika, client, fikaId);
Require(coreInfo.Dependencies.Any(d => d.DependencyGUID == fikaId &&
    d.Flags == BepInDependency.DependencyFlags.SoftDependency), "Fika must be optional in the core");
Require(!core.MainModule.AssemblyReferences.Any(r => r.Name.StartsWith("Fika", StringComparison.OrdinalIgnoreCase)),
    "A vanilla client would require Fika");
Require(!addon.MainModule.AssemblyReferences.Any(r => r.Name.StartsWith("0Harmony") ||
    r.Name.StartsWith("Il2Cpp") || r.Name.Contains("Newtonsoft")), "Unexpected add-on dependency");
foreach (var info in new[] { coreInfo, fikaInfo })
{
    var dep = addonInfo.Dependencies.Single(d => d.DependencyGUID == info.Metadata.GUID);
    Require(dep.Flags == BepInDependency.DependencyFlags.HardDependency &&
        info.Metadata.Version >= dep.MinimumVersion, "Incompatible " + info.Metadata.GUID);
}
Require(fikaInfo.Metadata.Version.Major == 2 && fikaInfo.Metadata.Version.Minor == 4, "Expected a Fika 2.4.x client");
Require(coreInfo.Metadata.Version.Major == 2 && coreInfo.Metadata.Version.Minor == 4, "Expected a Subtitle 2.4.x client");

int publicTypes = 0, publicMembers = 0;
foreach (var type in addon.MainModule.GetTypeReferences().Where(t => t.Scope.Name == "Fika.Core"))
{
    var resolved = type.Resolve();
    Require(resolved != null && (resolved.IsPublic || resolved.IsNestedPublic) &&
        resolved.Module.Mvid == fika.MainModule.Mvid, "Missing public type " + type.FullName);
    publicTypes++;
}
foreach (var member in addon.MainModule.GetMemberReferences().Where(m => m.DeclaringType.Scope.Name == "Fika.Core"))
{
    bool ok = member switch
    {
        MethodReference m => m.Resolve() is { IsPublic: true } method &&
            m.HasThis == method.HasThis && method.Module.Mvid == fika.MainModule.Mvid,
        FieldReference f => f.Resolve() is { IsPublic: true } field && field.Module.Mvid == fika.MainModule.Mvid,
        _ => false
    };
    Require(ok, "Missing public member " + member.FullName);
    publicMembers++;
}
Require(publicTypes > 0 && publicMembers > 0, "No Fika references were verified");

void Target(string type, string name, string result, params string[] args)
{
    var method = eft.MainModule.GetType(type).Methods.Single(m => m.IsPublic && m.Name == name);
    Require(method.ReturnType.FullName == result && method.Parameters.Take(args.Length)
        .Select(p => p.Name + " " + p.ParameterType.FullName).SequenceEqual(args), "EFT hook signature " + name);
}
Target("EFT.BaseSpeaker", "Play", "TagBank", "trigger EPhraseTrigger", "tags ETagStatus");
Target("EFT.BaseSpeaker", "PlayDirect", "System.Void", "trigger EPhraseTrigger", "index System.Int32");
Target("EFT.GameWorld", "RegisterPlayer", "System.Void", "iPlayer EFT.IPlayer");
Target("EFT.GameWorld", "UnregisterPlayer", "System.Void", "iPlayer EFT.IPlayer");

// Link our own methods against the supplied Mono assemblies under the offline CLR.
// This checks the compiled call sites, it does not run the Unity lifecycle.
int prepared = 0;
foreach (var type in extension.GetTypes().Concat(new[] {
    main.GetType("Subtitle.Utils.SpeakerIdentity", true), main.GetType("Subtitle.Utils.SpeakerIndex", true),
    main.GetType("Subtitle.Utils.VoiceEventGate", true), main.GetType("Subtitle.Utils.FriendlyUtils", true)
}))
{
    foreach (var method in type.GetMethods(BindingFlags.DeclaredOnly | BindingFlags.Static | BindingFlags.Instance |
        BindingFlags.Public | BindingFlags.NonPublic))
    {
        if (method.IsAbstract || method.ContainsGenericParameters) continue;
        RuntimeHelpers.PrepareMethod(method.MethodHandle);
        prepared++;
    }
}
Require(client.ManifestModule.ModuleVersionId == fika.MainModule.Mvid, "Client assembly mismatch");
var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(paths[2])));
Console.WriteLine($"PASS Fika {fikaInfo.Metadata.Version} | core {coreInfo.Metadata.Version} | add-on {addonInfo.Metadata.Version} | " +
    $"BepInEx metadata, {publicTypes} types, {publicMembers} members, 4 hook signatures, {prepared} methods | {hash}");
