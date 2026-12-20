using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Cosmimera.Bootstrap.Demo.UI
{
    /// <summary>Creates and manages runtime UI Toolkit UIDocuments and PanelSettings.</summary>
    internal static class UitkRuntimeHost
    {
        private static PanelSettings _sharedPanelSettings;
        private static Font _fallbackUiFont;
        private static bool _fontResolved;

        internal static PanelSettings SharedPanelSettings()
        {
            if (_sharedPanelSettings != null)
            {
                return _sharedPanelSettings;
            }

            _sharedPanelSettings = Resources.Load<PanelSettings>("UI/CosmimeraPanelSettings");
            if (_sharedPanelSettings == null)
            {
                _sharedPanelSettings = ScriptableObject.CreateInstance<PanelSettings>();
                _sharedPanelSettings.name = "CosmimeraRuntimePanelSettings";
                _sharedPanelSettings.themeStyleSheet = ScriptableObject.CreateInstance<ThemeStyleSheet>();
                _sharedPanelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                _sharedPanelSettings.referenceResolution = new Vector2Int(1280, 720);
                _sharedPanelSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
                _sharedPanelSettings.match = 0.5f;
            }

            return _sharedPanelSettings;
        }

        internal static UIDocument CreateDocument(string objectName, string resourcePath, int sortingOrder, Transform parent = null)
        {
            var go = new GameObject(objectName);
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
            }

            UIDocument doc = go.AddComponent<UIDocument>();
            doc.panelSettings = SharedPanelSettings();
            doc.sortingOrder = sortingOrder;
            VisualTreeAsset tree = Resources.Load<VisualTreeAsset>(resourcePath);
            if (tree != null)
            {
                doc.visualTreeAsset = tree;
            }
            else
            {
                Debug.LogError($"UitkRuntimeHost: missing VisualTreeAsset at Resources/{resourcePath}");
            }

            Font uiFont = TryResolveUiFont();
            if (doc.rootVisualElement != null)
            {
                doc.rootVisualElement.pickingMode = PickingMode.Ignore;
                doc.rootVisualElement.style.position = Position.Absolute;
                doc.rootVisualElement.style.left = 0f;
                doc.rootVisualElement.style.top = 0f;
                doc.rootVisualElement.style.right = 0f;
                doc.rootVisualElement.style.bottom = 0f;
                if (uiFont != null)
                {
                    doc.rootVisualElement.style.unityFontDefinition = FontDefinition.FromFont(uiFont);
                }
            }

            return doc;
        }

        internal static void ApplyTextScale(int uiTextScalePercent)
        {
            PanelSettings ps = SharedPanelSettings();
            if (ps == null) return;
            int clamped = Mathf.Clamp(uiTextScalePercent, 100, 135);
            ps.scale = clamped / 100f;
        }

        internal static void DestroyDocument(UIDocument doc)
        {
            if (doc == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(doc.gameObject);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(doc.gameObject);
            }
        }

        private static Font TryResolveUiFont()
        {
            if (_fontResolved)
            {
                return _fallbackUiFont;
            }

            _fontResolved = true;
            try
            {
                // Ensure consistent CJK + Latin rendering even without an authored PanelSettings font asset,
                // skipping unavailable font names so Linux/SteamOS headless runs do not spam missing-font warnings.
                string[] candidates = { "Microsoft JhengHei", "Yu Gothic UI", "PingFang TC", "Noto Sans CJK TC", "Arial" };
                string[] installed = Font.GetOSInstalledFontNames();
                var installedSet = new HashSet<string>(installed ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
                var matched = new List<string>(candidates.Length);
                for (int i = 0; i < candidates.Length; i++)
                {
                    if (installedSet.Contains(candidates[i]))
                    {
                        matched.Add(candidates[i]);
                    }
                }

                _fallbackUiFont = matched.Count > 0
                    ? Font.CreateDynamicFontFromOSFont(matched.ToArray(), 16)
                    : null;
            }
            catch
            {
                _fallbackUiFont = null;
            }

            return _fallbackUiFont;
        }
    }
}
