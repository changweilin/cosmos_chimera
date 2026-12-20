using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Lobby
{
    /// <summary>Role slot that anchors a variant block.</summary>
    public enum VariantSlot
    {
        Protagonist,
        Friend,
        Rival,
    }

    /// <summary>One parsed slot block: optional shared line plus per-character variants.</summary>
    /// <remarks>Pre: built only by <see cref="ProtagonistVariantScript"/>. Post: immutable. Side effects: none.</remarks>
    public sealed class VariantBlock
    {
        private readonly Dictionary<string, VariantLine> _variants;

        internal VariantBlock(VariantSlot slot, string stage, string shared, Dictionary<string, VariantLine> variants)
        {
            Slot = slot;
            Stage = stage;
            Shared = shared;
            _variants = variants;
        }

        /// <summary>Slot whose occupant selects the variant.</summary>
        public VariantSlot Slot { get; }

        /// <summary>Scene/tone note on the anchor line; empty when absent.</summary>
        public string Stage { get; }

        /// <summary>Shared line spoken regardless of character; null when the block has none.</summary>
        public string Shared { get; }

        /// <summary>Variant for <paramref name="characterId"/> (ring id), or null when the block lacks one.</summary>
        /// <remarks>Pre: characterId non-null. Post: null or the line. Side effects: none.</remarks>
        public VariantLine ForCharacter(string characterId)
        {
            Contract.Requires(characterId != null, "characterId required");
            return _variants.TryGetValue(characterId, out VariantLine line) ? line : null;
        }
    }

    /// <summary>A single character variant: stage direction and spoken text.</summary>
    /// <remarks>Pre: built only by <see cref="ProtagonistVariantScript"/>. Post: immutable. Side effects: none.</remarks>
    public sealed class VariantLine
    {
        internal VariantLine(string stage, string text)
        {
            Stage = stage;
            Text = text;
        }

        /// <summary>Action/tone note in the full-width parentheses; empty when absent.</summary>
        public string Stage { get; }

        /// <summary>Spoken text without the outer 「」.</summary>
        public string Text { get; }
    }

    /// <summary>Parser/validator for the single three-protagonist variant syntax in STORY_FLAG_REGISTRY.md §一.</summary>
    /// <remarks>
    /// Pre: none. Post: stateless. Side effects: none. Rejects the retired syntaxes so a mixed-format script fails loudly.
    /// </remarks>
    public static class ProtagonistVariantScript
    {
        // REQ: docs/story/STORY_FLAG_REGISTRY.md §一 — label order is fixed 葉澄汐 → 洛恩 → 雨森澄羽.
        private static readonly string[] LabelNames = { "葉澄汐", "洛恩", "雨森澄羽" };
        private static readonly string[] RingIds = { "ye_chengxi", "luo_en", "yumori_sumiha" };

        private static readonly Regex Anchor = new Regex(
            @"^\s*[*\-]\s*\{(PROTAGONIST|FRIEND|RIVAL)\}(?:（([^）]*)）)?(?:[：:]\s*「(.*)」)?\s*$");

        private static readonly Regex Variant = new Regex(
            @"^\s*[*\-]\s*\[(葉澄汐|洛恩|雨森澄羽)差分\](?:（([^）]*)）)?[：:]\s*「(.*)」\s*$");

        private static readonly Regex RetiredConditional = new Regex(@"\[若\s*\{");
        private static readonly Regex RetiredGroup = new Regex(@"差分\]（主角：");
        private static readonly Regex RetiredBareName = new Regex(@"^\s*[*\-]\s*(葉澄汐|洛恩|雨森澄羽)[：:]");

        /// <summary>Parses all variant blocks in <paramref name="script"/>.</summary>
        /// <remarks>
        /// Pre: script non-null. Post: blocks in source order; throws FormatException with 1-based line on any violation
        /// (retired syntax, orphan variant, duplicate/out-of-order label). Side effects: none.
        /// </remarks>
        public static List<VariantBlock> Parse(string script)
        {
            Contract.Requires(script != null, "script required");
            var blocks = new List<VariantBlock>();
            string[] lines = script.Replace("\r\n", "\n").Split('\n');

            VariantSlot slot = VariantSlot.Protagonist;
            string stage = null;
            string shared = null;
            Dictionary<string, VariantLine> variants = null;
            int lastLabel = -1;

            void Flush()
            {
                if (variants != null)
                {
                    blocks.Add(new VariantBlock(slot, stage, shared, variants));
                    variants = null;
                }
            }

            for (int n = 0; n < lines.Length; n++)
            {
                string line = lines[n];
                if (RetiredConditional.IsMatch(line) || RetiredGroup.IsMatch(line) || RetiredBareName.IsMatch(line))
                {
                    throw new FormatException($"line {n + 1}: retired variant syntax");
                }

                Match a = Anchor.Match(line);
                if (a.Success)
                {
                    Flush();
                    slot = a.Groups[1].Value == "PROTAGONIST" ? VariantSlot.Protagonist
                        : a.Groups[1].Value == "FRIEND" ? VariantSlot.Friend
                        : VariantSlot.Rival;
                    stage = a.Groups[2].Success ? a.Groups[2].Value : string.Empty;
                    shared = a.Groups[3].Success ? a.Groups[3].Value : null;
                    variants = new Dictionary<string, VariantLine>(StringComparer.Ordinal);
                    lastLabel = -1;
                    continue;
                }

                Match v = Variant.Match(line);
                if (!v.Success)
                {
                    continue;
                }

                if (variants == null)
                {
                    throw new FormatException($"line {n + 1}: variant without a {{PROTAGONIST}}/{{FRIEND}}/{{RIVAL}} anchor");
                }

                int label = Array.IndexOf(LabelNames, v.Groups[1].Value);
                if (label <= lastLabel)
                {
                    throw new FormatException($"line {n + 1}: duplicate or out-of-order label {v.Groups[1].Value}");
                }

                lastLabel = label;
                variants[RingIds[label]] = new VariantLine(
                    v.Groups[2].Success ? v.Groups[2].Value : string.Empty, v.Groups[3].Value);
            }

            Flush();
            return blocks;
        }

        /// <summary>Picks the variant for the character occupying the block's slot.</summary>
        /// <remarks>
        /// Pre: block non-null; ids are ring ids. Post: variant text for the slot's occupant (the shared line stays in
        /// <see cref="VariantBlock.Shared"/> for the caller to play first); falls back to the shared line
        /// only when the block defines no variants at all; throws FormatException when variants exist but none matches.
        /// Side effects: none.
        /// </remarks>
        public static string Resolve(VariantBlock block, string protagonistId, string friendId, string rivalId)
        {
            Contract.Requires(block != null, "block required");
            string occupant = block.Slot == VariantSlot.Protagonist ? protagonistId
                : block.Slot == VariantSlot.Friend ? friendId
                : rivalId;
            Contract.Requires(occupant != null, "slot occupant id required");

            VariantLine line = block.ForCharacter(occupant);
            if (line != null)
            {
                return line.Text;
            }

            foreach (string id in RingIds)
            {
                if (block.ForCharacter(id) != null)
                {
                    throw new FormatException($"no variant for {occupant} in {block.Slot} block");
                }
            }

            if (block.Shared == null)
            {
                throw new FormatException($"empty {block.Slot} block");
            }

            return block.Shared;
        }
    }
}
