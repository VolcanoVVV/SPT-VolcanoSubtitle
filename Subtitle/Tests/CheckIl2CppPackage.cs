// Run with the .NET 10 SDK in a separate process so the host's JSON library
// cannot satisfy an assembly request on behalf of the game or plugin.
#:property TargetFramework=net10.0
#:property PublishAot=false

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Text.Json;

if (args.Length is not (2 or 4))
    throw new ArgumentException("Expected game root, core package root, optionally add-on package root and Fika.Core.dll.");

string loader = Path.Combine(Path.GetFullPath(args[0]), "BepInEx");
string plugins = Path.Combine(Path.GetFullPath(args[1]), "BepInEx", "plugins");
string subtitle = Path.Combine(plugins, "subtitle");
string interop = Path.Combine(loader, "interop");
if (Directory.EnumerateFiles(plugins, "Newtonsoft.Json.dll", SearchOption.AllDirectories).Any())
    throw new InvalidDataException("The package would shadow the game's Newtonsoft.Json interop assembly.");

const string addonFile = "Volcano.Subtitle.Fika.dll";
if (Directory.EnumerateFiles(plugins, addonFile, SearchOption.AllDirectories).Any() ||
    Directory.EnumerateFiles(plugins, "Fika.Core.dll", SearchOption.AllDirectories).Any())
    throw new InvalidDataException("The subtitle core must ship separately from the add-on and Fika.");

// Reproduce plugin-first lookup without loading other mods or starting Unity.
var paths = new[] { Path.Combine(loader, "core"), plugins, subtitle,
    Path.Combine(loader, "plugins", "sptushonka"), interop };
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    foreach (string path in paths)
    {
        string file = Path.Combine(path, name.Name + ".dll");
        if (File.Exists(file)) return context.LoadFromAssemblyPath(file);
    }
    return null;
};

var mod = Assembly.LoadFrom(Path.Combine(subtitle, "Subtitle.dll"));
if (mod.GetReferencedAssemblies().Any(a => a.Name == "Fika.Core"))
    throw new InvalidDataException("The standalone plugin has a binary dependency on Fika.");
var jsonRef = mod.GetReferencedAssemblies().Single(a => a.Name == "Volcano.Subtitle.Json");
if (mod.GetReferencedAssemblies().Any(a => a.Name == "Newtonsoft.Json"))
    throw new InvalidDataException("Subtitle still references the game's JSON identity.");
var json = Assembly.Load(jsonRef);
var parse = json.GetType("Newtonsoft.Json.Linq.JObject", true)!
    .GetMethod("Parse", new[] { typeof(string) }) ?? throw new MissingMethodException("JObject.Parse");
var triggerType = Assembly.Load("PlayerEnums").GetType("EPhraseTrigger", true)!;
string[] triggerNames = Enum.GetNames(triggerType);
var jsonc = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
foreach (string locale in new[] { "ch", "en", "ru" })
{
    string dir = Path.Combine(subtitle, "locales", locale);
    foreach (string file in new[] { "UI.jsonc", "RoleType.jsonc", "Default_Voice.jsonc" }
        .Select(name => Path.Combine(dir, name)).Concat(Directory.EnumerateFiles(Path.Combine(dir, "voices"), "*.jsonc")))
        parse.Invoke(null, new object[] { File.ReadAllText(file) });

    using var ui = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "UI.jsonc")), jsonc);
    using var bank = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "Default_Voice.jsonc")), jsonc);
    var common = ui.RootElement.GetProperty("Common");
    foreach (string trigger in triggerNames)
    {
        if (!common.TryGetProperty("PhraseFilter.Trigger." + trigger, out var label) ||
            string.IsNullOrWhiteSpace(label.GetString()))
            throw new InvalidDataException($"{locale}: missing UI name for {trigger}.");
        if (!bank.RootElement.TryGetProperty(trigger, out var row) || !row.TryGetProperty("General", out var lines) ||
            lines.ValueKind != JsonValueKind.Array || lines.GetArrayLength() == 0 ||
            lines.EnumerateArray().Any(line => line.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(line.GetString())))
            throw new InvalidDataException($"{locale}: missing or empty Default_Voice/{trigger}/General.");
    }
}
Console.WriteLine($"PASS: all {triggerNames.Length} EPhraseTrigger defaults and UI names for three packaged locales.");

var game = Assembly.Load("Assembly-CSharp");
int gameTypes = game.GetTypes().Length;
int modTypes = mod.GetTypes().Length;
var gameJson = Assembly.Load("Newtonsoft.Json");
if (!string.Equals(gameJson.Location, Path.Combine(interop, "Newtonsoft.Json.dll"), StringComparison.OrdinalIgnoreCase)
    || !string.Equals(json.Location, Path.Combine(subtitle, "Volcano.Subtitle.Json.dll"), StringComparison.OrdinalIgnoreCase))
    throw new InvalidDataException("Unexpected JSON assembly location.");
// Verify the real private/nested method names against the packaged plugin.
// This path must be safe before any Unity engine or game singleton exists.
const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
var preparation = mod.GetType("Subtitle.PlaybackPreparation", true)!;
var start = preparation.GetMethod("Start", flags) ?? throw new MissingMethodException("PlaybackPreparation.Start");
var status = preparation.GetProperty("Status", flags) ?? throw new MissingMemberException("PlaybackPreparation.Status");
start.Invoke(null, null);
start.Invoke(null, null);
if (!SpinWait.SpinUntil(() => (string?)status.GetValue(null) != "running", 10000) ||
    (string?)status.GetValue(null) != "ready")
    throw new InvalidOperationException($"Managed playback preparation failed ({status.GetValue(null)}).");

var version = mod.GetType("Subtitle.Plugin", true)!.GetField("PluginVersion", flags)?.GetRawConstantValue() as string;
if (version == null || mod.GetName().Version?.ToString(3) != version)
    throw new InvalidDataException("Assembly and plugin versions disagree.");
// Only inspect our own patch targets. Never install a patch or call a game method here.
var hooks = mod.GetTypes().Where(t => t.BaseType?.FullName == "SPTushonka.Reflection.Patching.ModulePatch").ToArray();
if (hooks.Length == 0) throw new InvalidDataException("No SPT patch targets.");
var targets = new System.Collections.Generic.HashSet<MethodBase>();
foreach (var hook in hooks)
{
    var instance = Activator.CreateInstance(hook)!;
    var method = hook.GetMethod("GetTargetMethod", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
    if (method?.Invoke(instance, null) is not MethodBase target ||
        target.DeclaringType?.Assembly != game || !targets.Add(target))
        throw new InvalidDataException("Missing or duplicate EFT target for " + hook.FullName);
    var patches = hook.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly)
        .Where(m => m.CustomAttributes.Any(a => a.AttributeType.Name is "PatchPostfix" or "PatchPrefix" or
            "PatchPostfixAttribute" or "PatchPrefixAttribute")).ToArray();
    if (patches.Length == 0) throw new InvalidDataException("Missing SPT callback for " + hook.FullName);
    var original = target.GetParameters();
    foreach (var callback in patches)
    {
        foreach (var parameter in callback.GetParameters())
        {
            string parameterName = parameter.Name!;
            if (parameterName == "__state") continue;
            Type? expected = parameterName switch
            {
                "__instance" => target.DeclaringType,
                "__result" => (target as MethodInfo)?.ReturnType,
                _ when parameterName.StartsWith("__") && int.TryParse(parameterName[2..], out int i)
                    => original[i].ParameterType,
                _ => original.SingleOrDefault(p => p.Name == parameterName)?.ParameterType
            };
            static Type ValueType(Type type) => type.IsByRef ? type.GetElementType()! : type;
            if (expected == null || !ValueType(parameter.ParameterType).IsAssignableFrom(ValueType(expected)))
                throw new InvalidDataException($"Incompatible {hook.Name}.{parameterName}, game={expected}, patch={parameter.ParameterType}.");
        }
        RuntimeHelpers.PrepareMethod(callback.MethodHandle);
    }
}
Console.WriteLine($"PASS: {targets.Count} SPT patch targets and callback signatures verified against the game assemblies.");

if (args.Length == 4)
{
    string addon = Path.GetFullPath(args[2]);
    string companion = Path.Combine(addon, "BepInEx", "plugins", "subtitle", addonFile);
    if (!File.Exists(companion) || Directory.EnumerateFiles(addon, "*", SearchOption.AllDirectories).Count() != 1)
        throw new InvalidDataException("The add-on archive must contain only the companion DLL.");
    var fika = Assembly.LoadFrom(Path.GetFullPath(args[3]));
    var bridge = Assembly.LoadFrom(companion);
    var minimum = bridge.GetReferencedAssemblies().Single(a => a.Name == "Fika.Core");
    if (fika.GetName().Name != "Fika.Core" || fika.GetName().Version!.Major != 3 ||
        minimum.Version!.Major != 3 || fika.GetName().Version < minimum.Version)
        throw new InvalidDataException("The installed Fika.Core cannot satisfy this add-on assembly reference.");

    static string PluginVersion(Type type) => (string)type.CustomAttributes
        .Single(a => a.AttributeType.Name == "BepInPlugin").ConstructorArguments[2].Value!;
    var plugin = bridge.GetType("Subtitle.Compatibility.FikaSubtitlePlugin", true)!;
    if (PluginVersion(plugin) != bridge.GetName().Version!.ToString(3))
        throw new InvalidDataException("Add-on assembly and plugin versions differ.");
    // Instantiate the real BepInEx 6 attributes. A bare version means equality,
    // so checking only assembly names would miss a patch-release lockout.
    var dependency = Assembly.Load("BepInEx.Core").GetType("BepInEx.BepInDependency", true)!;
    var requirements = plugin.GetCustomAttributes(dependency, false)
        .ToDictionary(a => (string)((dynamic)a).DependencyGUID);
    if (requirements.Count != 2) throw new InvalidDataException("Unexpected add-on dependencies.");
    void CheckRange(string guid, string installed, string[] accepted, string[] rejected)
    {
        dynamic range = ((dynamic)requirements[guid]).VersionRange;
        bool Allows(string candidate) => range.IsSatisfied(candidate, false, false);
        if (!Allows(installed) || !accepted.All(Allows) || rejected.Any(Allows))
            throw new InvalidDataException($"Unexpected {guid} range {range} for installed version {installed}.");
        Console.WriteLine($"PASS: BepInEx accepts {guid} {installed}, checked {accepted.Length + rejected.Length} range cases.");
    }
    CheckRange("com.fika.core", PluginVersion(fika.GetType("Fika.Core.FikaPlugin", true)!),
        ["3.0.0", "3.0.1", "3.1.0", "3.99.5"], ["2.4.3", "3.1.0-beta.1", "4.0.0"]);
    CheckRange("com.volcano.subtitle", version,
        ["2.4.4", "2.4.5", "2.4.99"], ["2.4.3", "2.5.0", "3.0.0"]);
    int prepared = 0;
    foreach (var type in bridge.GetTypes())
        foreach (var method in type.GetMethods(BindingFlags.DeclaredOnly | BindingFlags.Public |
                     BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance))
        {
            RuntimeHelpers.PrepareMethod(method.MethodHandle);
            prepared++;
        }
    Console.WriteLine($"PASS: prepared {prepared} companion methods against Fika.Core {fika.GetName().Version}.");
}
Console.WriteLine($"PASS: {gameTypes} EFT types, {modTypes} Subtitle types, isolated JSON libraries, 3 locales and playback preparation for {version}.");
