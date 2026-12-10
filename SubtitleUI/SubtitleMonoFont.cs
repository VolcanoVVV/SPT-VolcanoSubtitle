#if !GAME_IL2CPP
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace SubtitleSystem
{
    internal static class SubtitleMonoFont
    {
        private const int MonoRawFontSize = 90;
        private static readonly ConditionalWeakTable<Font, MonoRawFontSource> MonoRawFontSources =
            new ConditionalWeakTable<Font, MonoRawFontSource>();
        private static readonly MethodInfo MonoLoadUnityFontFace = AccessTools.Method(
            typeof(FontEngine), nameof(FontEngine.LoadFontFace), new[] { typeof(Font), typeof(int) });
        private static readonly MethodInfo MonoGetDefaultSdfShader = AccessTools.PropertyGetter(
            typeof(ShaderUtilities), "ShaderRef_MobileSDF");
        private static readonly Func<Shader> MonoDefaultSdfShader =
            AccessTools.MethodDelegate<Func<Shader>>(MonoGetDefaultSdfShader);
        private static Harmony _monoRawFontHarmony;

        private sealed class MonoRawFontSource
        {
            internal readonly string Path;
            internal readonly Shader Shader;
            internal readonly byte[] FontBytes;

            internal MonoRawFontSource(string path, Shader shader, byte[] fontBytes)
            {
                Path = path;
                Shader = shader;
                FontBytes = fontBytes;
            }
        }

        internal static TMP_FontAsset Load(string path, string picked, out Font sourceFont)
        {
            sourceFont = null;
            var shader = MonoDefaultSdfShader();
            if (shader == null || !shader.isSupported)
            {
                shader = Shader.Find("TextMeshPro/Distance Field");
            }
            if (shader == null || !shader.isSupported)
            {
                shader = TMP_Settings.defaultFontAsset?.material?.shader;
            }
            if (shader == null || !shader.isSupported ||
                shader.name.IndexOf("Distance Field", StringComparison.OrdinalIgnoreCase) < 0)
            {
                Subtitle.Plugin.Log?.LogWarning("[SubtitleFonts] No supported TextMesh Pro SDF shader for: " + picked);
                return null;
            }

            FontEngine.InitializeFontEngine();
            byte[] fontBytes = null;
            var pathResult = FontEngine.LoadFontFace(path, MonoRawFontSize);
            if (pathResult != FontEngineError.Success)
            {
                // A byte-backed face also supports files whose paths the native loader cannot open.
                fontBytes = File.ReadAllBytes(path);
                var bytesResult = FontEngine.LoadFontFace(fontBytes, MonoRawFontSize);
                if (bytesResult != FontEngineError.Success)
                {
                    Subtitle.Plugin.Log?.LogWarning("[SubtitleFonts] FontEngine could not read: " + picked +
                        " (path=" + pathResult + ", bytes=" + bytesResult + ")");
                    return null;
                }
            }

            PatchMonoRawFontLoading();

            // Legacy TMP requires a Font reference. Only this placeholder resolves to the raw file.
            sourceFont = new Font { name = Path.GetFileNameWithoutExtension(picked) };
            MonoRawFontSources.Add(sourceFont, new MonoRawFontSource(path, shader, fontBytes));
            var fontAsset = TMP_FontAsset.CreateFontAsset(sourceFont, MonoRawFontSize, 9, GlyphRenderMode.SDFAA, 1024, 1024);
            if (fontAsset == null)
            {
                Subtitle.Plugin.Log?.LogWarning("[SubtitleFonts] Legacy TextMesh Pro could not create a font asset from: " + picked);
                return null;
            }

            Subtitle.Plugin.Log?.LogDebug("[SubtitleFonts] FontEngine loaded a raw font on Mono: " + picked +
                ", shader=" + shader.name + ", source=" + (fontBytes == null ? "path" : "bytes"));
            return fontAsset;
        }

        private static void PatchMonoRawFontLoading()
        {
            if (_monoRawFontHarmony != null)
            {
                return;
            }

            var tmpType = typeof(TMP_FontAsset);
            var factory = AccessTools.Method(tmpType, nameof(TMP_FontAsset.CreateFontAsset), new[]
            {
                typeof(Font), typeof(int), typeof(int), typeof(GlyphRenderMode), typeof(int), typeof(int),
                typeof(AtlasPopulationMode), typeof(bool)
            });
            var targets = new[]
            {
                factory,
                AccessTools.Method(tmpType, "AddSynthesizedCharactersAndFaceMetrics"),
                AccessTools.Method(tmpType, "GetGlyphIndex", new[] { typeof(uint) }),
                AccessTools.Method(tmpType, nameof(TMP_FontAsset.TryAddCharacters),
                    new[] { typeof(uint[]), typeof(uint[]).MakeByRefType(), typeof(bool) }),
                AccessTools.Method(tmpType, nameof(TMP_FontAsset.TryAddCharacters),
                    new[] { typeof(string), typeof(string).MakeByRefType(), typeof(bool) }),
                AccessTools.Method(tmpType, "TryAddCharacterInternal"),
                AccessTools.Method(tmpType, "TryGetCharacter_and_QueueRenderToTexture")
            };
            if (targets.Any(method => method == null || !PatchProcessor.ReadMethodBody(method)
                .Any(instruction => Equals(instruction.Value, MonoLoadUnityFontFace))) ||
                !PatchProcessor.ReadMethodBody(factory).Any(instruction => Equals(instruction.Value, MonoGetDefaultSdfShader)))
            {
                throw new InvalidOperationException("当前 Mono TMP 缺少可适配的字体创建入口。");
            }

            var harmony = new Harmony(Subtitle.Plugin.PluginGuid + ".mono-raw-font");
            var transpiler = new HarmonyMethod(typeof(SubtitleMonoFont), nameof(UseMonoRawFontSource))
            {
                priority = Priority.Last
            };
            try
            {
                foreach (var target in targets)
                {
                    harmony.Patch(target, transpiler: transpiler);
                }

                _monoRawFontHarmony = harmony;
            }
            catch
            {
                harmony.UnpatchSelf();
                throw;
            }
        }

        private static IEnumerable<CodeInstruction> UseMonoRawFontSource(IEnumerable<CodeInstruction> instructions,
            MethodBase original, ILGenerator generator)
        {
            var loadSource = AccessTools.Method(typeof(SubtitleMonoFont), nameof(LoadMonoRawFontFace));
            var getShader = AccessTools.Method(typeof(SubtitleMonoFont), nameof(GetMonoRawFontShader));
            bool factory = original.IsStatic && original.Name == nameof(TMP_FontAsset.CreateFontAsset);
            foreach (var instruction in instructions)
            {
                if (instruction.operand is MethodInfo called && called.IsStatic)
                {
                    var parameters = called.GetParameters();
                    bool loadsFace = called.ReturnType == typeof(FontEngineError) && parameters.Length == 2 &&
                        parameters[0].ParameterType == typeof(Font) && parameters[1].ParameterType == typeof(int);
                    bool shader = factory && (called == MonoGetDefaultSdfShader ||
                        (called.ReturnType == typeof(Shader) && parameters.Length == 1 && parameters[0].ParameterType == typeof(Font)));
                    if (loadsFace || shader)
                    {
                        foreach (var step in GuardExistingCall(instruction, parameters, called.ReturnType,
                            loadsFace ? loadSource : getShader, generator))
                            yield return step;
                        continue;
                    }
                }
                yield return instruction;
            }
        }

        // Keep the preceding loader as the fallback, including when another mod has supplied it.
        private static IEnumerable<CodeInstruction> GuardExistingCall(CodeInstruction call, ParameterInfo[] parameters,
            Type returnType, MethodInfo handler, ILGenerator generator)
        {
            var args = parameters.Select(p => generator.DeclareLocal(p.ParameterType)).ToArray();
            var value = generator.DeclareLocal(returnType);
            var handled = generator.DefineLabel();
            var end = generator.DefineLabel();
            var instructions = new List<CodeInstruction>();
            for (int i = args.Length - 1; i >= 0; i--)
                instructions.Add(new CodeInstruction(OpCodes.Stloc, args[i]));

            if (args.Length == 0)
                instructions.Add(new CodeInstruction(OpCodes.Ldarg_0));
            else
                foreach (var arg in args) instructions.Add(new CodeInstruction(OpCodes.Ldloc, arg));
            instructions.Add(new CodeInstruction(OpCodes.Ldloca, value));
            instructions.Add(new CodeInstruction(OpCodes.Call, handler));
            instructions.Add(new CodeInstruction(OpCodes.Brtrue, handled));
            foreach (var arg in args) instructions.Add(new CodeInstruction(OpCodes.Ldloc, arg));
            instructions.Add(call);
            instructions.Add(new CodeInstruction(OpCodes.Br, end));
            instructions.Add(new CodeInstruction(OpCodes.Ldloc, value).WithLabels(handled));
            instructions.Add(new CodeInstruction(OpCodes.Nop).WithLabels(end));
            call.MoveLabelsTo(instructions[0]);
            call.MoveBlocksTo(instructions[0]);
            return instructions;
        }

        private static bool LoadMonoRawFontFace(Font font, int pointSize, out FontEngineError result)
        {
            if (!ReferenceEquals(font, null) && MonoRawFontSources.TryGetValue(font, out var source))
            {
                result = source.FontBytes != null
                    ? FontEngine.LoadFontFace(source.FontBytes, pointSize)
                    : FontEngine.LoadFontFace(source.Path, pointSize);
                return true;
            }
            result = default;
            return false;
        }

        private static bool GetMonoRawFontShader(Font font, out Shader shader)
        {
            if (!ReferenceEquals(font, null) && MonoRawFontSources.TryGetValue(font, out var source))
            {
                shader = source.Shader;
                return true;
            }
            shader = null;
            return false;
        }
    }
}
#endif
