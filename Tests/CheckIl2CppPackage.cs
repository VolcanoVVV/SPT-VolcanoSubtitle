// Run with the .NET 10 SDK in a separate process so the host's JSON library
// cannot satisfy an assembly request on behalf of the game or plugin.
#:property TargetFramework=net10.0
#:property PublishAot=false

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Threading;

if (args.Length != 2)
    throw new ArgumentException("Expected the SPT game root and the unpacked package root.");

string loader = Path.Combine(Path.GetFullPath(args[0]), "BepInEx");
string plugins = Path.Combine(Path.GetFullPath(args[1]), "BepInEx", "plugins");
string subtitle = Path.Combine(plugins, "subtitle");
string interop = Path.Combine(loader, "interop");
if (Directory.EnumerateFiles(plugins, "Newtonsoft.Json.dll", SearchOption.AllDirectories).Any())
    throw new InvalidDataException("The package would shadow the game's Newtonsoft.Json interop assembly.");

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
var jsonRef = mod.GetReferencedAssemblies().Single(a => a.Name == "Volcano.Subtitle.Json");
if (mod.GetReferencedAssemblies().Any(a => a.Name == "Newtonsoft.Json"))
    throw new InvalidDataException("Subtitle still references the game's JSON identity.");
var json = Assembly.Load(jsonRef);
var parse = json.GetType("Newtonsoft.Json.Linq.JObject", true)!
    .GetMethod("Parse", new[] { typeof(string) }) ?? throw new MissingMethodException("JObject.Parse");
foreach (string locale in new[] { "ch", "en", "ru" })
{
    string file = Path.Combine(subtitle, "locales", locale, "UI.jsonc");
    parse.Invoke(null, new object[] { File.ReadAllText(file) });
}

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
Console.WriteLine($"PASS: {gameTypes} EFT types, {modTypes} Subtitle types, isolated JSON libraries, 3 locales and playback preparation for {version}.");
