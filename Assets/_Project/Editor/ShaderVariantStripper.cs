using System;
using System.Collections.Generic;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace Cosmimera.EditorTools
{
    /// <summary>
    /// Strips unused URP lightmap, debug, and built-in fog shader variants at player build time (P7-08).
    /// Cosmimera uses fully procedural spherical planets with custom atmospheric fog, so baked lightmaps and
    /// Unity built-in fog variants are never sampled at runtime.
    /// </summary>
    /// <remarks>
    /// Pre: invoked automatically by Unity's build pipeline.
    /// Post: matching variants removed from <c>data</c>.
    /// Side effects: mutates the shader variant list passed by Unity's build pipeline.
    /// </remarks>
    public sealed class ShaderVariantStripper : IPreprocessShaders
    {
        // Kept in sync with Cosmimera.Lobby.ShaderWarmupPolicy (Assembly-CSharp-Editor does not reference autoReferenced:false asmdefs).
        private static readonly HashSet<string> StripKeywords = new HashSet<string>(StringComparer.Ordinal)
        {
            "DEBUG_DISPLAY",
            "LIGHTMAP_ON",
            "DIRLIGHTMAP_COMBINED",
            "DYNAMICLIGHTMAP_ON",
            "LIGHTMAP_SHADOW_MIXING",
            "SHADOWS_SHADOWMASK",
            "_DETAIL_MULX2",
            "_PARALLAXMAP",
            "FOG_LINEAR",
            "FOG_EXP",
            "FOG_EXP2",
        };

        /// <summary>Build callback execution order (runs after URP's own stripper).</summary>
        public int callbackOrder => 100;

        /// <summary>Removes shader variants containing unused keywords.</summary>
        /// <remarks>
        /// Pre: data non-null.
        /// Post: no remaining element in data carries a stripped keyword.
        /// Side effects: mutates <paramref name="data"/> in-place.
        /// </remarks>
        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
        {
            if (data == null || data.Count == 0) return;

            for (int i = data.Count - 1; i >= 0; i--)
            {
                ShaderKeyword[] keywords = data[i].shaderKeywordSet.GetShaderKeywords();
                bool strip = false;
                for (int k = 0; k < keywords.Length; k++)
                {
                    string name = keywords[k].name;
                    if (!string.IsNullOrEmpty(name) && StripKeywords.Contains(name))
                    {
                        strip = true;
                        break;
                    }
                }

                if (strip)
                {
                    data.RemoveAt(i);
                }
            }
        }
    }
}
