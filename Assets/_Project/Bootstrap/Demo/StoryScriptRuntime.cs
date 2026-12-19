using System;
using Cosmimera.Lobby;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>Lazy runtime loader and cache for the compiled 78-script story catalog.</summary>
    /// <remarks>
    /// Pre: Assets/_Project/Bootstrap/Resources/Story/story_scripts.json is present.
    /// Post: returns cached immutable catalog or null when the resource asset is absent.
    /// Side effects: loads TextAsset from Resources once per process.
    /// </remarks>
    public static class StoryScriptRuntime
    {
        public const string ResourcePath = "Story/story_scripts";

        private static bool _loaded;
        private static StoryScriptCatalog _catalog;

        /// <summary>Cached compiled story script catalog, or null if the resource asset could not be loaded.</summary>
        public static StoryScriptCatalog Catalog
        {
            get
            {
                if (!_loaded)
                {
                    _loaded = true;
                    TextAsset asset = Resources.Load<TextAsset>(ResourcePath);
                    if (asset != null && !string.IsNullOrEmpty(asset.text))
                    {
                        try
                        {
                            _catalog = StoryScriptCatalog.FromJson(asset.text);
                        }
                        catch (Exception ex)
                        {
                            Debug.LogError($"StoryScriptRuntime: failed to parse {ResourcePath}: {ex.Message}");
                            _catalog = null;
                        }
                    }
                }

                return _catalog;
            }
        }

        /// <summary>Clears the cached catalog (primarily for isolated EditMode tests).</summary>
        /// <remarks>Pre: none. Post: next access reloads from Resources. Side effects: resets static cache.</remarks>
        public static void ResetCacheForTests()
        {
            _loaded = false;
            _catalog = null;
        }
    }
}
