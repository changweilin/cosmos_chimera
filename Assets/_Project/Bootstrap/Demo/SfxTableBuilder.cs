#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Cosmimera.Core.Audio;
using UnityEditor;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Builds and updates the <see cref="SfxTable"/> ScriptableObject from <c>Assets/_Project/Audio/SFX</c> (P7-03).
    /// </summary>
    /// <remarks>
    /// Pre: Unity Editor context with <c>Assets/_Project/Audio/SFX</c> present.
    /// Post: <c>Assets/_Project/Audio/SfxTable.asset</c> contains all discovered SFX and ambient clips sorted by ID.
    /// Side effects: creates or updates <c>SfxTable.asset</c> and saves AssetDatabase.
    /// </remarks>
    public static class SfxTableBuilder
    {
        /// <summary>Root folder scanned for SFX and ambient AudioClips.</summary>
        public const string SfxDirectory = "Assets/_Project/Audio/SFX";

        /// <summary>Output asset path for the generated <see cref="SfxTable"/>.</summary>
        public const string TableAssetPath = "Assets/_Project/Audio/SfxTable.asset";

        /// <summary>Scans <see cref="SfxDirectory"/> and rebuilds <see cref="TableAssetPath"/>.</summary>
        /// <remarks>
        /// Pre: called in Unity Editor.
        /// Post: returns the built or updated <see cref="SfxTable"/>.
        /// Side effects: creates/modifies <see cref="TableAssetPath"/> and writes to AssetDatabase.
        /// </remarks>
        [MenuItem("COSMIMERA/Build SFX Table")]
        public static SfxTable Build()
        {
            if (!Directory.Exists(SfxDirectory))
            {
                Debug.LogWarning($"[SfxTableBuilder] Directory not found: {SfxDirectory}");
                return AssetDatabase.LoadAssetAtPath<SfxTable>(TableAssetPath);
            }

            var entries = new List<SfxEntry>();
            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { SfxDirectory });

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null)
                {
                    continue;
                }

                string id = Path.GetFileNameWithoutExtension(path);
                entries.Add(new SfxEntry(id, clip));
            }

            entries.Sort((a, b) => string.CompareOrdinal(a.id, b.id));

            var table = AssetDatabase.LoadAssetAtPath<SfxTable>(TableAssetPath);
            if (table == null)
            {
                table = ScriptableObject.CreateInstance<SfxTable>();
                table.SetEntries(entries);
                AssetDatabase.CreateAsset(table, TableAssetPath);
            }
            else
            {
                table.SetEntries(entries);
                EditorUtility.SetDirty(table);
            }

            AssetDatabase.SaveAssets();

            int missingElements = 0;
            foreach (AudioElement elem in Enum.GetValues(typeof(AudioElement)))
            {
                if (table.FindElement(elem, "windup") == null || table.FindElement(elem, "impact") == null)
                {
                    missingElements++;
                    Debug.LogWarning($"[SfxTableBuilder] Missing windup/impact clip for element: {elem}");
                }
            }

            Debug.Log($"[SfxTableBuilder] Updated {TableAssetPath} with {entries.Count} clips (missing element slots: {missingElements}).");
            return table;
        }
    }
}
#endif
