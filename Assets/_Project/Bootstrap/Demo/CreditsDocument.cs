using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Newtonsoft.Json.Linq;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>One attribution or license entry in <c>credits.json</c> (P7-04 / SM-15).</summary>
    /// <remarks>Pre: none. Post: immutable record. Side effects: none.</remarks>
    public sealed class CreditsEntry
    {
        private readonly Dictionary<string, string> _roleByLocale;

        internal CreditsEntry(
            string id,
            string name,
            string version,
            string license,
            string copyright,
            string scope,
            Dictionary<string, string> roleByLocale)
        {
            Id = id ?? string.Empty;
            Name = name ?? string.Empty;
            Version = version ?? string.Empty;
            License = license ?? string.Empty;
            Copyright = copyright ?? string.Empty;
            Scope = scope ?? string.Empty;
            _roleByLocale = roleByLocale ?? new Dictionary<string, string>(StringComparer.Ordinal);
        }

        /// <summary>Stable entry identifier.</summary>
        /// <remarks>Pre: initialized. Post: non-null string. Side effects: none.</remarks>
        public string Id { get; }

        /// <summary>Display name of the studio, package, font, or dependency.</summary>
        /// <remarks>Pre: initialized. Post: non-null string. Side effects: none.</remarks>
        public string Name { get; }

        /// <summary>Optional version string.</summary>
        /// <remarks>Pre: initialized. Post: non-null string. Side effects: none.</remarks>
        public string Version { get; }

        /// <summary>SPDX or descriptive license string.</summary>
        /// <remarks>Pre: initialized. Post: non-null string. Side effects: none.</remarks>
        public string License { get; }

        /// <summary>Copyright attribution string.</summary>
        /// <remarks>Pre: initialized. Post: non-null string. Side effects: none.</remarks>
        public string Copyright { get; }

        /// <summary>Usage scope note.</summary>
        /// <remarks>Pre: initialized. Post: non-null string. Side effects: none.</remarks>
        public string Scope { get; }

        /// <summary>Resolves the localized role text if present, falling back to en then zh-TW.</summary>
        /// <remarks>Pre: none. Post: non-null string (empty if no role specified). Side effects: none.</remarks>
        public string GetRole(string locale) => CreditsDocument.ResolveLocalized(_roleByLocale, locale, string.Empty);
    }

    /// <summary>One localized section inside <c>credits.json</c> (P7-04 / SM-15).</summary>
    /// <remarks>Pre: none. Post: immutable section. Side effects: none.</remarks>
    public sealed class CreditsSection
    {
        private readonly Dictionary<string, string> _titleByLocale;

        internal CreditsSection(string key, Dictionary<string, string> titleByLocale, List<CreditsEntry> entries)
        {
            Key = key ?? string.Empty;
            _titleByLocale = titleByLocale ?? new Dictionary<string, string>(StringComparer.Ordinal);
            Entries = entries.AsReadOnly();
        }

        /// <summary>Section localization key.</summary>
        /// <remarks>Pre: initialized. Post: non-null string. Side effects: none.</remarks>
        public string Key { get; }

        /// <summary>Entries belonging to this section.</summary>
        /// <remarks>Pre: initialized. Post: non-null read-only list. Side effects: none.</remarks>
        public IReadOnlyList<CreditsEntry> Entries { get; }

        /// <summary>Resolves the localized section heading.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string GetTitle(string locale) => CreditsDocument.ResolveLocalized(_titleByLocale, locale, Key);
    }

    /// <summary>Parsed trilingual Credits and Third-Party Licenses document loaded from <c>credits.json</c> (P7-04 / SM-15).</summary>
    /// <remarks>Pre: constructed via <see cref="FromJson"/>. Post: immutable document. Side effects: none.</remarks>
    public sealed class CreditsDocument
    {
        private readonly Dictionary<string, string> _pageTitle;
        private readonly Dictionary<string, string> _pageSubtitle;

        private CreditsDocument(
            string schemaVersion,
            Dictionary<string, string> pageTitle,
            Dictionary<string, string> pageSubtitle,
            List<CreditsSection> sections)
        {
            SchemaVersion = schemaVersion;
            _pageTitle = pageTitle;
            _pageSubtitle = pageSubtitle;
            Sections = sections.AsReadOnly();
        }

        /// <summary>Schema version reported by <c>credits.json</c>.</summary>
        /// <remarks>Pre: initialized. Post: non-empty string. Side effects: none.</remarks>
        public string SchemaVersion { get; }

        /// <summary>All parsed credit and license sections.</summary>
        /// <remarks>Pre: initialized. Post: non-null read-only list. Side effects: none.</remarks>
        public IReadOnlyList<CreditsSection> Sections { get; }

        /// <summary>Resolves the localized page title.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string GetPageTitle(string locale) => ResolveLocalized(_pageTitle, locale, "Credits & Licenses");

        /// <summary>Resolves the localized page subtitle.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string GetPageSubtitle(string locale) => ResolveLocalized(_pageSubtitle, locale, string.Empty);

        /// <summary>Parses a <c>credits.json</c> payload.</summary>
        /// <remarks>
        /// Pre: <paramref name="json"/> is non-whitespace valid JSON.
        /// Post: returns immutable <see cref="CreditsDocument"/> with all sections and entries populated.
        /// Side effects: none.
        /// </remarks>
        public static CreditsDocument FromJson(string json)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(json), "credits json is required");
            JObject root = JObject.Parse(json);

            string schemaVersion = (string)root["schema_version"] ?? "1.0.0";
            Dictionary<string, string> title = ParseLocaleMap(root["page_title"] as JObject);
            Dictionary<string, string> subtitle = ParseLocaleMap(root["page_subtitle"] as JObject);

            var sections = new List<CreditsSection>();
            if (root["sections"] is JArray secArr)
            {
                for (int i = 0; i < secArr.Count; i++)
                {
                    if (!(secArr[i] is JObject secObj)) continue;
                    string key = (string)secObj["key"] ?? $"section_{i}";
                    Dictionary<string, string> secTitle = ParseLocaleMap(secObj["title"] as JObject);
                    var entries = new List<CreditsEntry>();

                    if (secObj["entries"] is JArray entryArr)
                    {
                        for (int e = 0; e < entryArr.Count; e++)
                        {
                            if (!(entryArr[e] is JObject eo)) continue;
                            entries.Add(new CreditsEntry(
                                (string)eo["id"],
                                (string)eo["name"],
                                (string)eo["version"],
                                (string)eo["license"],
                                (string)eo["copyright"],
                                (string)eo["scope"],
                                ParseLocaleMap(eo["role"] as JObject)));
                        }
                    }

                    sections.Add(new CreditsSection(key, secTitle, entries));
                }
            }

            return new CreditsDocument(schemaVersion, title, subtitle, sections);
        }

        internal static string ResolveLocalized(Dictionary<string, string> map, string locale, string fallback)
        {
            if (map == null || map.Count == 0)
            {
                return fallback;
            }

            string key = string.IsNullOrWhiteSpace(locale) ? "zh-TW" : locale;
            if (map.TryGetValue(key, out string val) && !string.IsNullOrEmpty(val))
            {
                return val;
            }

            if (map.TryGetValue("en", out string enVal) && !string.IsNullOrEmpty(enVal))
            {
                return enVal;
            }

            if (map.TryGetValue("zh-TW", out string zhVal) && !string.IsNullOrEmpty(zhVal))
            {
                return zhVal;
            }

            return fallback;
        }

        private static Dictionary<string, string> ParseLocaleMap(JObject obj)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            if (obj == null)
            {
                return map;
            }

            foreach (JProperty prop in obj.Properties())
            {
                if (prop.Value.Type == JTokenType.String)
                {
                    map[prop.Name] = (string)prop.Value;
                }
            }

            return map;
        }
    }
}
