using System;
using System.Collections.Generic;
using Subtitle.Utils;
using TMPro;
using UnityEngine;

namespace Subtitle.Patch
{
    internal static class SubtitleTextWarpPatch
    {
        private readonly struct WarpFrame
        {
            internal readonly float Pixels;
            internal readonly float Phase;
            internal readonly float Em;

            internal WarpFrame(float pixels, float phase, float em)
            {
                Pixels = pixels;
                Phase = phase;
                Em = em;
            }
        }

        private static readonly Dictionary<int, WarpFrame> Active = new Dictionary<int, WarpFrame>();

        internal static void Attach(TextMeshProUGUI text)
        {
            int id = text.GetInstanceID();
            Action<TMP_TextInfo> callback = info => Apply(id, info);
            text.OnPreRenderText += callback;
        }

        internal static void Request(int id, TextMeshProUGUI target, float pixels, float phase)
        {
            Active[id] = new WarpFrame(pixels, phase, Mathf.Max(12f, target.fontSize));
            target.SetVerticesDirty();
        }

        internal static void Forget(int id) => Active.Remove(id);

        private static void Apply(int id, TMP_TextInfo info)
        {
            if (info == null || !Active.TryGetValue(id, out var frame)) return;
            var meshes = info.meshInfo;
            for (int m = 0; m < info.materialCount; m++)
            {
                var mesh = meshes[m];
                var vertices = mesh.vertices;
                int count = mesh.vertexCount;
                for (int i = 0; i < count; i++)
                {
                    var position = vertices[i];
                    SubtitleStatusAnimation.Warp(position.x, position.y, frame.Pixels, frame.Phase, frame.Em,
                        out float dx, out float dy);
                    vertices[i] = new Vector3(position.x + dx, position.y + dy, position.z);
                }
            }
        }
    }
}
