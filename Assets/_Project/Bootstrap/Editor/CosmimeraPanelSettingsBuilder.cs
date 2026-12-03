#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Cosmimera.Bootstrap.EditorTools
{
    /// <summary>Creates or updates the shared CosmimeraTheme.tss and CosmimeraPanelSettings.asset under Resources/UI.</summary>
    /// <remarks>Pre: CosmimeraTheme.uss exists at Resources/UI/CosmimeraTheme.uss. Post: PanelSettings and ThemeStyleSheet saved and linked. Side effects: editor asset I/O.</remarks>
    public static class CosmimeraPanelSettingsBuilder
    {
        private const string UiDir = "Assets/_Project/Bootstrap/Resources/UI";
        private const string TssPath = UiDir + "/CosmimeraTheme.tss";
        private const string PanelSettingsPath = UiDir + "/CosmimeraPanelSettings.asset";
        private const string TssContent = "@import url(\"unity-theme://default\");\n@import url(\"CosmimeraTheme.uss\");\n";

        /// <summary>Builds or refreshes CosmimeraTheme.tss and CosmimeraPanelSettings.asset idempotently.</summary>
        /// <remarks>Pre: running in Unity Editor outside PlayMode. Post: Resources/UI/CosmimeraPanelSettings loads cleanly with themeStyleSheet assigned. Side effects: writes and imports Unity assets.</remarks>
        [MenuItem("Cosmimera/UI/Build PanelSettings Asset")]
        public static void Build()
        {
            if (Application.isPlaying)
            {
                throw new InvalidOperationException("CosmimeraPanelSettingsBuilder.Build must not run in Play Mode.");
            }

            Directory.CreateDirectory(UiDir);

            bool wroteTss = !File.Exists(TssPath) || !string.Equals(File.ReadAllText(TssPath), TssContent, StringComparison.Ordinal);
            if (wroteTss)
            {
                File.WriteAllText(TssPath, TssContent);
            }

            AssetDatabase.ImportAsset(TssPath, ImportAssetOptions.ForceSynchronousImport);
            var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(TssPath);
            if (theme == null)
            {
                throw new InvalidOperationException("Failed to import ThemeStyleSheet at " + TssPath);
            }

            var settings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(settings, PanelSettingsPath);
            }

            settings.themeStyleSheet = theme;
            settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(1280, 720);
            settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            settings.match = 0.5f;
            settings.targetDisplay = 0;

            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[CosmimeraPanelSettingsBuilder] Built " + PanelSettingsPath + " with theme " + TssPath);
        }
    }
}
#endif
