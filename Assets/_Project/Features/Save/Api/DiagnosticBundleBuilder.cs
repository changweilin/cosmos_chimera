using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Save
{
    /// <summary>Severity levels recorded in the local diagnostic error ring buffer (P7-13 / SM-16).</summary>
    /// <remarks>Pre: none. Post: ordered from Info to Fatal. Side effects: none.</remarks>
    public enum DiagnosticSeverity
    {
        Info = 0,
        Warning = 1,
        Error = 2,
        Fatal = 3,
    }

    /// <summary>Immutable error or warning entry stored in <see cref="DiagnosticErrorRingBuffer"/>.</summary>
    /// <remarks>Pre: validated constructor arguments. Post: immutable record. Side effects: none.</remarks>
    public readonly struct DiagnosticErrorEntry
    {
        /// <summary>Creates a diagnostic error entry.</summary>
        /// <remarks>Pre: timestampUtc, category, and message are non-whitespace; severity is defined. Post: immutable entry initialized. Side effects: none.</remarks>
        public DiagnosticErrorEntry(
            string timestampUtc,
            DiagnosticSeverity severity,
            string category,
            string message,
            string stackTrace = "")
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(timestampUtc), "timestampUtc is required");
            Contract.Requires(Enum.IsDefined(typeof(DiagnosticSeverity), severity), "severity must be defined");
            Contract.Requires(!string.IsNullOrWhiteSpace(category), "category is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(message), "message is required");

            TimestampUtc = timestampUtc.Trim();
            Severity = severity;
            Category = category.Trim();
            Message = message;
            StackTrace = stackTrace ?? string.Empty;
        }

        /// <summary>ISO-8601 UTC timestamp string when the event was recorded.</summary>
        /// <remarks>Pre: initialized. Post: non-empty string. Side effects: none.</remarks>
        public string TimestampUtc { get; }

        /// <summary>Severity classification.</summary>
        /// <remarks>Pre: initialized. Post: defined DiagnosticSeverity. Side effects: none.</remarks>
        public DiagnosticSeverity Severity { get; }

        /// <summary>Subsystem or feature category (e.g., Save, WorldGen, Net).</summary>
        /// <remarks>Pre: initialized. Post: non-empty string. Side effects: none.</remarks>
        public string Category { get; }

        /// <summary>Raw error message (PII-redacted during bundle assembly).</summary>
        /// <remarks>Pre: initialized. Post: non-empty string. Side effects: none.</remarks>
        public string Message { get; }

        /// <summary>Optional stack trace (PII-redacted during bundle assembly).</summary>
        /// <remarks>Pre: initialized. Post: non-null string. Side effects: none.</remarks>
        public string StackTrace { get; }
    }

    /// <summary>Fixed-capacity deterministic ring buffer capturing recent runtime errors in chronological order.</summary>
    /// <remarks>Pre: capacity in 1..512. Post: bounded memory; overwrites oldest entries when full. Side effects: mutates internal ring storage on Record/Clear.</remarks>
    public sealed class DiagnosticErrorRingBuffer
    {
        /// <summary>Default capacity for recent diagnostic entries.</summary>
        /// <remarks>Pre: none. Post: constant 64. Side effects: none.</remarks>
        public const int DefaultCapacity = 64;

        /// <summary>Maximum permitted capacity to prevent unbounded memory growth.</summary>
        /// <remarks>Pre: none. Post: constant 512. Side effects: none.</remarks>
        public const int MaxCapacity = 512;

        private readonly DiagnosticErrorEntry[] _buffer;
        private int _head;
        private int _count;

        /// <summary>Initializes an empty diagnostic error ring buffer.</summary>
        /// <remarks>Pre: capacity in 1..MaxCapacity. Post: empty buffer with specified capacity. Side effects: allocates fixed array.</remarks>
        public DiagnosticErrorRingBuffer(int capacity = DefaultCapacity)
        {
            Contract.Requires(capacity >= 1 && capacity <= MaxCapacity, "capacity must be in 1..512");
            _buffer = new DiagnosticErrorEntry[capacity];
        }

        /// <summary>Maximum number of entries retained before oldest entries are evicted.</summary>
        /// <remarks>Pre: initialized. Post: in 1..MaxCapacity. Side effects: none.</remarks>
        public int Capacity => _buffer.Length;

        /// <summary>Current number of retained entries.</summary>
        /// <remarks>Pre: initialized. Post: 0 &lt;= Count &lt;= Capacity. Side effects: none.</remarks>
        public int Count => _count;

        /// <summary>Total number of entries ever recorded since construction or last Clear.</summary>
        /// <remarks>Pre: initialized. Post: &gt;= Count. Side effects: none.</remarks>
        public long TotalRecordedCount { get; private set; }

        /// <summary>Number of oldest entries evicted due to capacity overflow.</summary>
        /// <remarks>Pre: initialized. Post: equals TotalRecordedCount - Count. Side effects: none.</remarks>
        public long DroppedCount => TotalRecordedCount - _count;

        /// <summary>Appends an error entry to the ring buffer, overwriting the oldest entry if full.</summary>
        /// <remarks>Pre: entry has non-empty timestampUtc, category, and message. Post: TotalRecordedCount incremented by 1; Count &lt;= Capacity. Side effects: updates ring buffer state.</remarks>
        public void Record(DiagnosticErrorEntry entry)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(entry.TimestampUtc), "entry.TimestampUtc is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(entry.Category), "entry.Category is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(entry.Message), "entry.Message is required");

            int writeIndex = (_head + _count) % _buffer.Length;
            _buffer[writeIndex] = entry;
            if (_count == _buffer.Length)
            {
                _head = (_head + 1) % _buffer.Length;
            }
            else
            {
                _count++;
            }
            TotalRecordedCount++;
        }

        /// <summary>Returns a chronological (oldest-to-newest) snapshot copy of retained entries.</summary>
        /// <remarks>Pre: initialized. Post: returns new array of length Count. Side effects: none.</remarks>
        public IReadOnlyList<DiagnosticErrorEntry> SnapshotChronological()
        {
            if (_count == 0)
            {
                return Array.Empty<DiagnosticErrorEntry>();
            }
            var result = new DiagnosticErrorEntry[_count];
            for (int i = 0; i < _count; i++)
            {
                result[i] = _buffer[(_head + i) % _buffer.Length];
            }
            return result;
        }

        /// <summary>Clears all retained entries and resets counters.</summary>
        /// <remarks>Pre: initialized. Post: Count == 0 and TotalRecordedCount == 0. Side effects: clears internal array.</remarks>
        public void Clear()
        {
            Array.Clear(_buffer, 0, _buffer.Length);
            _head = 0;
            _count = 0;
            TotalRecordedCount = 0;
        }
    }

    /// <summary>Non-identifying hardware summary attached to a diagnostic bundle.</summary>
    /// <remarks>Pre: logicalCoreCount &gt;= 1; systemMemoryMb &gt;= 0. Post: immutable hardware snapshot. Side effects: none.</remarks>
    public readonly struct DiagnosticHardwareSummary
    {
        /// <summary>Creates a hardware summary record.</summary>
        /// <remarks>Pre: logicalCoreCount &gt;= 1; systemMemoryMb &gt;= 0. Post: normalized immutable fields. Side effects: none.</remarks>
        public DiagnosticHardwareSummary(
            string osFamily,
            string osVersion,
            string cpuArchitecture,
            int logicalCoreCount,
            int systemMemoryMb,
            string gpuVendor,
            string gpuRenderer,
            string displayResolution,
            bool isSteamDeck)
        {
            Contract.Requires(logicalCoreCount >= 1, "logicalCoreCount must be >= 1");
            Contract.Requires(systemMemoryMb >= 0, "systemMemoryMb must be >= 0");

            OsFamily = NormalizeOrUnknown(osFamily);
            OsVersion = NormalizeOrUnknown(osVersion);
            CpuArchitecture = NormalizeOrUnknown(cpuArchitecture);
            LogicalCoreCount = logicalCoreCount;
            SystemMemoryMb = systemMemoryMb;
            GpuVendor = NormalizeOrUnknown(gpuVendor);
            GpuRenderer = NormalizeOrUnknown(gpuRenderer);
            DisplayResolution = NormalizeOrUnknown(displayResolution);
            IsSteamDeck = isSteamDeck;
        }

        /// <summary>Operating system family (e.g., Windows, Linux, macOS).</summary>
        /// <remarks>Pre: initialized. Post: non-empty string. Side effects: none.</remarks>
        public string OsFamily { get; }

        /// <summary>Operating system version string.</summary>
        /// <remarks>Pre: initialized. Post: non-empty string. Side effects: none.</remarks>
        public string OsVersion { get; }

        /// <summary>CPU architecture (e.g., x64, arm64).</summary>
        /// <remarks>Pre: initialized. Post: non-empty string. Side effects: none.</remarks>
        public string CpuArchitecture { get; }

        /// <summary>Logical CPU core count.</summary>
        /// <remarks>Pre: initialized. Post: &gt;= 1. Side effects: none.</remarks>
        public int LogicalCoreCount { get; }

        /// <summary>Total system memory in megabytes.</summary>
        /// <remarks>Pre: initialized. Post: &gt;= 0. Side effects: none.</remarks>
        public int SystemMemoryMb { get; }

        /// <summary>Graphics adapter vendor.</summary>
        /// <remarks>Pre: initialized. Post: non-empty string. Side effects: none.</remarks>
        public string GpuVendor { get; }

        /// <summary>Graphics renderer model.</summary>
        /// <remarks>Pre: initialized. Post: non-empty string. Side effects: none.</remarks>
        public string GpuRenderer { get; }

        /// <summary>Active display resolution (e.g., 1280x800).</summary>
        /// <remarks>Pre: initialized. Post: non-empty string. Side effects: none.</remarks>
        public string DisplayResolution { get; }

        /// <summary>Whether the runtime environment is Steam Deck / SteamOS handheld.</summary>
        /// <remarks>Pre: initialized. Post: boolean value. Side effects: none.</remarks>
        public bool IsSteamDeck { get; }

        private static string NormalizeOrUnknown(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? "unknown" : value.Trim();
        }
    }

    /// <summary>Session and save metadata packaged into a local diagnostic report.</summary>
    /// <remarks>Pre: generatorVersion, appVersion, capturedAtUtc non-whitespace; save versions &gt;= 1. Post: immutable metadata record. Side effects: none.</remarks>
    public sealed class DiagnosticSessionMetadata
    {
        private readonly Dictionary<string, string> _extraTags;

        /// <summary>Creates session metadata for a diagnostic bundle.</summary>
        /// <remarks>Pre: generatorVersion, appVersion, and capturedAtUtc are non-whitespace; saveFormatVersion &gt;= 1; loadedSaveFormatVersion &gt;= 1; activeSlotIndex &gt;= -1. Post: immutable metadata initialized. Side effects: none.</remarks>
        public DiagnosticSessionMetadata(
            ulong worldSeed,
            string generatorVersion,
            int saveFormatVersion,
            int loadedSaveFormatVersion,
            string appVersion,
            int activeSlotIndex,
            string currentZone,
            string capturedAtUtc,
            IReadOnlyDictionary<string, string> extraTags = null)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(generatorVersion), "generatorVersion is required");
            Contract.Requires(saveFormatVersion >= 1, "saveFormatVersion must be >= 1");
            Contract.Requires(loadedSaveFormatVersion >= 1, "loadedSaveFormatVersion must be >= 1");
            Contract.Requires(!string.IsNullOrWhiteSpace(appVersion), "appVersion is required");
            Contract.Requires(activeSlotIndex >= -1, "activeSlotIndex must be >= -1");
            Contract.Requires(!string.IsNullOrWhiteSpace(capturedAtUtc), "capturedAtUtc is required");

            WorldSeed = worldSeed;
            GeneratorVersion = generatorVersion.Trim();
            SaveFormatVersion = saveFormatVersion;
            LoadedSaveFormatVersion = loadedSaveFormatVersion;
            AppVersion = appVersion.Trim();
            ActiveSlotIndex = activeSlotIndex;
            CurrentZone = string.IsNullOrWhiteSpace(currentZone) ? "lobby" : currentZone.Trim();
            CapturedAtUtc = capturedAtUtc.Trim();

            _extraTags = new Dictionary<string, string>(StringComparer.Ordinal);
            if (extraTags != null)
            {
                foreach (var kv in extraTags)
                {
                    if (!string.IsNullOrWhiteSpace(kv.Key))
                    {
                        _extraTags[kv.Key.Trim()] = kv.Value ?? string.Empty;
                    }
                }
            }
        }

        /// <summary>Deterministic world generation seed.</summary>
        /// <remarks>Pre: initialized. Post: 64-bit unsigned seed. Side effects: none.</remarks>
        public ulong WorldSeed { get; }

        /// <summary>World generator semantic version string.</summary>
        /// <remarks>Pre: initialized. Post: non-empty string. Side effects: none.</remarks>
        public string GeneratorVersion { get; }

        /// <summary>Current runtime save format version (e.g., LobbySave.FormatVersion).</summary>
        /// <remarks>Pre: initialized. Post: &gt;= 1. Side effects: none.</remarks>
        public int SaveFormatVersion { get; }

        /// <summary>Original save format version loaded from disk prior to migration.</summary>
        /// <remarks>Pre: initialized. Post: &gt;= 1. Side effects: none.</remarks>
        public int LoadedSaveFormatVersion { get; }

        /// <summary>Application build version string.</summary>
        /// <remarks>Pre: initialized. Post: non-empty string. Side effects: none.</remarks>
        public string AppVersion { get; }

        /// <summary>Active save slot index (0..2), or -1 when no slot is loaded.</summary>
        /// <remarks>Pre: initialized. Post: &gt;= -1. Side effects: none.</remarks>
        public int ActiveSlotIndex { get; }

        /// <summary>Current zone or planet identifier.</summary>
        /// <remarks>Pre: initialized. Post: non-empty string. Side effects: none.</remarks>
        public string CurrentZone { get; }

        /// <summary>ISO-8601 UTC timestamp when the diagnostic bundle was captured.</summary>
        /// <remarks>Pre: initialized. Post: non-empty string. Side effects: none.</remarks>
        public string CapturedAtUtc { get; }

        /// <summary>Additional key-value diagnostic tags (values are PII-redacted on serialization).</summary>
        /// <remarks>Pre: initialized. Post: non-null dictionary. Side effects: none.</remarks>
        public IReadOnlyDictionary<string, string> ExtraTags => _extraTags;
    }

    /// <summary>Optional caller-supplied PII literals (e.g., OS username, machine name) to scrub explicitly.</summary>
    /// <remarks>Pre: none. Post: immutable redaction context. Side effects: none.</remarks>
    public sealed class DiagnosticRedactionContext
    {
        private readonly string[] _knownUsernames;
        private readonly string[] _knownHostnames;

        /// <summary>Creates a redaction context with optional known usernames and hostnames.</summary>
        /// <remarks>Pre: none. Post: non-empty strings defensively copied and sorted longest-first. Side effects: none.</remarks>
        public DiagnosticRedactionContext(
            IEnumerable<string> knownUsernames = null,
            IEnumerable<string> knownHostnames = null)
        {
            _knownUsernames = NormalizeTokens(knownUsernames);
            _knownHostnames = NormalizeTokens(knownHostnames);
        }

        /// <summary>Explicit usernames to mask with &lt;REDACTED_USER&gt;.</summary>
        /// <remarks>Pre: initialized. Post: non-null list sorted longest-first. Side effects: none.</remarks>
        public IReadOnlyList<string> KnownUsernames => _knownUsernames;

        /// <summary>Explicit machine/host names to mask with &lt;REDACTED_HOST&gt;.</summary>
        /// <remarks>Pre: initialized. Post: non-null list sorted longest-first. Side effects: none.</remarks>
        public IReadOnlyList<string> KnownHostnames => _knownHostnames;

        /// <summary>Shared empty redaction context.</summary>
        /// <remarks>Pre: none. Post: singleton empty context. Side effects: none.</remarks>
        public static DiagnosticRedactionContext Empty { get; } = new DiagnosticRedactionContext();

        private static string[] NormalizeTokens(IEnumerable<string> tokens)
        {
            if (tokens == null)
            {
                return Array.Empty<string>();
            }
            var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var list = new List<string>();
            foreach (string token in tokens)
            {
                if (!string.IsNullOrWhiteSpace(token))
                {
                    string trimmed = token.Trim();
                    if (trimmed.Length >= 2 && unique.Add(trimmed))
                    {
                        list.Add(trimmed);
                    }
                }
            }
            list.Sort((a, b) =>
            {
                int lenCmp = b.Length.CompareTo(a.Length);
                return lenCmp != 0 ? lenCmp : string.CompareOrdinal(a, b);
            });
            return list.ToArray();
        }
    }

    /// <summary>Counts of PII items masked while assembling a diagnostic bundle.</summary>
    /// <remarks>Pre: non-negative counts. Post: immutable summary struct. Side effects: none.</remarks>
    public readonly struct DiagnosticRedactionStats
    {
        /// <summary>Creates redaction statistics.</summary>
        /// <remarks>Pre: all counts &gt;= 0. Post: fields preserved. Side effects: none.</remarks>
        public DiagnosticRedactionStats(
            int pathsRedacted,
            int emailsRedacted,
            int ipsRedacted,
            int steamIdsRedacted,
            int tokensRedacted,
            int usernamesRedacted,
            int hostnamesRedacted)
        {
            Contract.Requires(pathsRedacted >= 0, "pathsRedacted must be >= 0");
            Contract.Requires(emailsRedacted >= 0, "emailsRedacted must be >= 0");
            Contract.Requires(ipsRedacted >= 0, "ipsRedacted must be >= 0");
            Contract.Requires(steamIdsRedacted >= 0, "steamIdsRedacted must be >= 0");
            Contract.Requires(tokensRedacted >= 0, "tokensRedacted must be >= 0");
            Contract.Requires(usernamesRedacted >= 0, "usernamesRedacted must be >= 0");
            Contract.Requires(hostnamesRedacted >= 0, "hostnamesRedacted must be >= 0");

            PathsRedacted = pathsRedacted;
            EmailsRedacted = emailsRedacted;
            IpsRedacted = ipsRedacted;
            SteamIdsRedacted = steamIdsRedacted;
            TokensRedacted = tokensRedacted;
            UsernamesRedacted = usernamesRedacted;
            HostnamesRedacted = hostnamesRedacted;
        }

        /// <summary>Count of Windows/macOS/Linux user paths or UNC paths masked.</summary>
        /// <remarks>Pre: initialized. Post: &gt;= 0. Side effects: none.</remarks>
        public int PathsRedacted { get; }

        /// <summary>Count of email addresses masked.</summary>
        /// <remarks>Pre: initialized. Post: &gt;= 0. Side effects: none.</remarks>
        public int EmailsRedacted { get; }

        /// <summary>Count of IPv4/IPv6 addresses masked.</summary>
        /// <remarks>Pre: initialized. Post: &gt;= 0. Side effects: none.</remarks>
        public int IpsRedacted { get; }

        /// <summary>Count of SteamID64 identifiers masked.</summary>
        /// <remarks>Pre: initialized. Post: &gt;= 0. Side effects: none.</remarks>
        public int SteamIdsRedacted { get; }

        /// <summary>Count of auth/bearer tokens masked.</summary>
        /// <remarks>Pre: initialized. Post: &gt;= 0. Side effects: none.</remarks>
        public int TokensRedacted { get; }

        /// <summary>Count of explicit username occurrences masked.</summary>
        /// <remarks>Pre: initialized. Post: &gt;= 0. Side effects: none.</remarks>
        public int UsernamesRedacted { get; }

        /// <summary>Count of explicit hostname occurrences masked.</summary>
        /// <remarks>Pre: initialized. Post: &gt;= 0. Side effects: none.</remarks>
        public int HostnamesRedacted { get; }

        /// <summary>Total number of PII replacements performed.</summary>
        /// <remarks>Pre: initialized. Post: sum of all category counts. Side effects: none.</remarks>
        public int TotalRedactions =>
            PathsRedacted + EmailsRedacted + IpsRedacted + SteamIdsRedacted +
            TokensRedacted + UsernamesRedacted + HostnamesRedacted;
    }

    /// <summary>Pure deterministic PII redactor scrubbing local filesystem paths, emails, IPs, SteamIDs, tokens, and usernames.</summary>
    /// <remarks>Pre: none. Post: deterministic redaction with zero external dependencies. Side effects: none.</remarks>
    public static class DiagnosticPiiRedactor
    {
        private static readonly Regex WindowsUserPathRegex = new Regex(
            @"(?<![A-Za-z0-9_])[A-Za-z]:(?:\\|/)Users(?:\\|/)[^\\/\s""'<>|]+",
            RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex UncPathRegex = new Regex(
            @"\\\\[A-Za-z0-9._-]+\\[^\\/\s""'<>|]+",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex MacUserPathRegex = new Regex(
            @"(?<![A-Za-z0-9_])/Users/[^/\s""'<>|]+",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex LinuxHomePathRegex = new Regex(
            @"(?<![A-Za-z0-9_])/home/[^/\s""'<>|]+",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex EmailRegex = new Regex(
            @"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex Ipv4Regex = new Regex(
            @"(?<![0-9.])(?:(?:25[0-5]|2[0-4][0-9]|1[0-9]{2}|[1-9]?[0-9])\.){3}(?:25[0-5]|2[0-4][0-9]|1[0-9]{2}|[1-9]?[0-9])(?![0-9.])",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex Ipv6Regex = new Regex(
            @"(?<![A-Fa-f0-9:])(?:(?:[A-Fa-f0-9]{1,4}:){2,7}[A-Fa-f0-9]{1,4}|(?:[A-Fa-f0-9]{1,4}:){1,6}:[A-Fa-f0-9]{1,4})(?![A-Fa-f0-9:])",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex SteamId64Regex = new Regex(
            @"(?<![0-9])7656119[0-9]{10}(?![0-9])",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex AuthTokenRegex = new Regex(
            @"(?:Bearer\s+[A-Za-z0-9\-._~+/]+=*|(?:api[_-]?key|token|secret)\s*[=:]\s*[A-Za-z0-9\-._~+/]{8,})",
            RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>Redacts sensitive PII patterns and explicit usernames/hostnames from a string.</summary>
        /// <remarks>Pre: none (null treated as empty string). Post: returns scrubbed string and redaction counts. Side effects: none.</remarks>
        public static string Redact(
            string input,
            DiagnosticRedactionContext context,
            out DiagnosticRedactionStats stats)
        {
            if (string.IsNullOrEmpty(input))
            {
                stats = new DiagnosticRedactionStats(0, 0, 0, 0, 0, 0, 0);
                return string.Empty;
            }

            DiagnosticRedactionContext ctx = context ?? DiagnosticRedactionContext.Empty;
            int paths = 0;
            int emails = 0;
            int ips = 0;
            int steamIds = 0;
            int tokens = 0;
            int usernames = 0;
            int hostnames = 0;

            string text = input;
            text = ReplaceWithCount(WindowsUserPathRegex, text, "<USER_DIR>", ref paths);
            text = ReplaceWithCount(UncPathRegex, text, "<REDACTED_UNC_PATH>", ref paths);
            text = ReplaceWithCount(MacUserPathRegex, text, "<USER_DIR>", ref paths);
            text = ReplaceWithCount(LinuxHomePathRegex, text, "<USER_DIR>", ref paths);
            text = ReplaceWithCount(EmailRegex, text, "<REDACTED_EMAIL>", ref emails);
            text = ReplaceWithCount(AuthTokenRegex, text, "<REDACTED_TOKEN>", ref tokens);
            text = ReplaceWithCount(SteamId64Regex, text, "<REDACTED_STEAM_ID>", ref steamIds);
            text = ReplaceWithCount(Ipv4Regex, text, "<REDACTED_IP>", ref ips);
            text = ReplaceWithCount(Ipv6Regex, text, "<REDACTED_IP>", ref ips);

            for (int i = 0; i < ctx.KnownUsernames.Count; i++)
            {
                string user = ctx.KnownUsernames[i];
                var rx = new Regex(@"(?<![A-Za-z0-9_])" + Regex.Escape(user) + @"(?![A-Za-z0-9_])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                text = ReplaceWithCount(rx, text, "<REDACTED_USER>", ref usernames);
            }

            for (int i = 0; i < ctx.KnownHostnames.Count; i++)
            {
                string host = ctx.KnownHostnames[i];
                var rx = new Regex(@"(?<![A-Za-z0-9_])" + Regex.Escape(host) + @"(?![A-Za-z0-9_])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                text = ReplaceWithCount(rx, text, "<REDACTED_HOST>", ref hostnames);
            }

            stats = new DiagnosticRedactionStats(paths, emails, ips, steamIds, tokens, usernames, hostnames);
            return text;
        }

        private static string ReplaceWithCount(Regex regex, string input, string replacement, ref int counter)
        {
            int localCount = 0;
            string updated = regex.Replace(input, _ =>
            {
                localCount++;
                return replacement;
            });
            counter += localCount;
            return updated;
        }
    }

    /// <summary>Assembled diagnostic report containing RFC 8259 JSON payload and PII redaction telemetry.</summary>
    /// <remarks>Pre: constructed by DiagnosticBundleBuilder.Build. Post: immutable bundle payload. Side effects: none.</remarks>
    public sealed class DiagnosticBundleResult
    {
        /// <summary>Creates a diagnostic bundle result.</summary>
        /// <remarks>Pre: jsonPayload is non-whitespace; includedErrorCount &gt;= 0; droppedErrorCount &gt;= 0. Post: immutable result initialized. Side effects: none.</remarks>
        public DiagnosticBundleResult(
            string jsonPayload,
            DiagnosticRedactionStats redactionStats,
            int includedErrorCount,
            long droppedErrorCount)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(jsonPayload), "jsonPayload is required");
            Contract.Requires(includedErrorCount >= 0, "includedErrorCount must be >= 0");
            Contract.Requires(droppedErrorCount >= 0, "droppedErrorCount must be >= 0");

            JsonPayload = jsonPayload;
            RedactionStats = redactionStats;
            IncludedErrorCount = includedErrorCount;
            DroppedErrorCount = droppedErrorCount;
        }

        /// <summary>UTF-8 JSON report with all PII scrubbed.</summary>
        /// <remarks>Pre: initialized. Post: valid JSON object string. Side effects: none.</remarks>
        public string JsonPayload { get; }

        /// <summary>Aggregate PII redaction counts across all fields in the report.</summary>
        /// <remarks>Pre: initialized. Post: non-negative counts. Side effects: none.</remarks>
        public DiagnosticRedactionStats RedactionStats { get; }

        /// <summary>Number of recent errors serialized into the report.</summary>
        /// <remarks>Pre: initialized. Post: &gt;= 0. Side effects: none.</remarks>
        public int IncludedErrorCount { get; }

        /// <summary>Number of older errors evicted by the ring buffer prior to snapshot.</summary>
        /// <remarks>Pre: initialized. Post: &gt;= 0. Side effects: none.</remarks>
        public long DroppedErrorCount { get; }
    }

    /// <summary>Pure .NET local diagnostic bundle assembler with built-in PII redaction and zero UnityEngine dependency.</summary>
    /// <remarks>Pre: session, hardware, and errorBuffer are non-null. Post: produces deterministic, PII-scrubbed JSON report. Side effects: none.</remarks>
    public static class DiagnosticBundleBuilder
    {
        /// <summary>Schema version emitted in every diagnostic report JSON.</summary>
        /// <remarks>Pre: none. Post: constant 1. Side effects: none.</remarks>
        public const int BundleSchemaVersion = 1;

        /// <summary>Builds a PII-redacted JSON diagnostic report from session metadata, hardware summary, and error ring buffer.</summary>
        /// <remarks>Pre: session, hardware, and errorBuffer are non-null. Post: returns valid RFC 8259 JSON with deterministic key ordering and zero unmasked PII. Side effects: none.</remarks>
        public static DiagnosticBundleResult Build(
            DiagnosticSessionMetadata session,
            DiagnosticHardwareSummary hardware,
            DiagnosticErrorRingBuffer errorBuffer,
            DiagnosticRedactionContext redactionContext = null)
        {
            Contract.Requires(session != null, "session is required");
            Contract.Requires(errorBuffer != null, "errorBuffer is required");

            DiagnosticRedactionContext ctx = redactionContext ?? DiagnosticRedactionContext.Empty;
            int paths = 0;
            int emails = 0;
            int ips = 0;
            int steamIds = 0;
            int tokens = 0;
            int usernames = 0;
            int hostnames = 0;

            string Scrub(string raw)
            {
                string cleaned = DiagnosticPiiRedactor.Redact(raw, ctx, out DiagnosticRedactionStats s);
                paths += s.PathsRedacted;
                emails += s.EmailsRedacted;
                ips += s.IpsRedacted;
                steamIds += s.SteamIdsRedacted;
                tokens += s.TokensRedacted;
                usernames += s.UsernamesRedacted;
                hostnames += s.HostnamesRedacted;
                return cleaned;
            }

            IReadOnlyList<DiagnosticErrorEntry> errors = errorBuffer.SnapshotChronological();

            string safeZone = Scrub(session.CurrentZone);
            string safeOsVersion = Scrub(hardware.OsVersion);
            string safeGpuRenderer = Scrub(hardware.GpuRenderer);

            var sortedTagKeys = new List<string>(session.ExtraTags.Keys);
            sortedTagKeys.Sort(StringComparer.Ordinal);
            var safeTags = new List<KeyValuePair<string, string>>(sortedTagKeys.Count);
            for (int i = 0; i < sortedTagKeys.Count; i++)
            {
                string key = sortedTagKeys[i];
                safeTags.Add(new KeyValuePair<string, string>(key, Scrub(session.ExtraTags[key])));
            }

            var safeErrors = new List<DiagnosticErrorEntry>(errors.Count);
            for (int i = 0; i < errors.Count; i++)
            {
                DiagnosticErrorEntry e = errors[i];
                safeErrors.Add(new DiagnosticErrorEntry(
                    e.TimestampUtc,
                    e.Severity,
                    Scrub(e.Category),
                    Scrub(e.Message),
                    Scrub(e.StackTrace)));
            }

            var aggregateStats = new DiagnosticRedactionStats(
                paths, emails, ips, steamIds, tokens, usernames, hostnames);

            var sb = new StringBuilder(1024);
            sb.Append("{\n");
            sb.Append("  \"schema_version\": ").Append(BundleSchemaVersion).Append(",\n");
            sb.Append("  \"captured_at_utc\": ").Append(JsonString(session.CapturedAtUtc)).Append(",\n");

            sb.Append("  \"session\": {\n");
            sb.Append("    \"seed\": ").Append(session.WorldSeed.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("    \"generator_version\": ").Append(JsonString(session.GeneratorVersion)).Append(",\n");
            sb.Append("    \"save_format_version\": ").Append(session.SaveFormatVersion.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("    \"loaded_save_format_version\": ").Append(session.LoadedSaveFormatVersion.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("    \"app_version\": ").Append(JsonString(session.AppVersion)).Append(",\n");
            sb.Append("    \"active_slot_index\": ").Append(session.ActiveSlotIndex.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("    \"zone\": ").Append(JsonString(safeZone)).Append(",\n");
            sb.Append("    \"tags\": {");
            for (int i = 0; i < safeTags.Count; i++)
            {
                if (i == 0)
                {
                    sb.Append("\n");
                }
                sb.Append("      ").Append(JsonString(safeTags[i].Key)).Append(": ").Append(JsonString(safeTags[i].Value));
                sb.Append(i + 1 < safeTags.Count ? ",\n" : "\n    ");
            }
            sb.Append("}\n");
            sb.Append("  },\n");

            sb.Append("  \"hardware\": {\n");
            sb.Append("    \"os_family\": ").Append(JsonString(hardware.OsFamily)).Append(",\n");
            sb.Append("    \"os_version\": ").Append(JsonString(safeOsVersion)).Append(",\n");
            sb.Append("    \"cpu_architecture\": ").Append(JsonString(hardware.CpuArchitecture)).Append(",\n");
            sb.Append("    \"logical_cores\": ").Append(hardware.LogicalCoreCount.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("    \"system_memory_mb\": ").Append(hardware.SystemMemoryMb.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("    \"gpu_vendor\": ").Append(JsonString(hardware.GpuVendor)).Append(",\n");
            sb.Append("    \"gpu_renderer\": ").Append(JsonString(safeGpuRenderer)).Append(",\n");
            sb.Append("    \"display_resolution\": ").Append(JsonString(hardware.DisplayResolution)).Append(",\n");
            sb.Append("    \"is_steam_deck\": ").Append(hardware.IsSteamDeck ? "true" : "false").Append("\n");
            sb.Append("  },\n");

            sb.Append("  \"redaction_stats\": {\n");
            sb.Append("    \"paths\": ").Append(aggregateStats.PathsRedacted.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("    \"emails\": ").Append(aggregateStats.EmailsRedacted.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("    \"ips\": ").Append(aggregateStats.IpsRedacted.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("    \"steam_ids\": ").Append(aggregateStats.SteamIdsRedacted.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("    \"tokens\": ").Append(aggregateStats.TokensRedacted.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("    \"usernames\": ").Append(aggregateStats.UsernamesRedacted.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("    \"hostnames\": ").Append(aggregateStats.HostnamesRedacted.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("    \"total\": ").Append(aggregateStats.TotalRedactions.ToString(CultureInfo.InvariantCulture)).Append("\n");
            sb.Append("  },\n");

            sb.Append("  \"error_buffer\": {\n");
            sb.Append("    \"capacity\": ").Append(errorBuffer.Capacity.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("    \"included_count\": ").Append(safeErrors.Count.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("    \"total_recorded\": ").Append(errorBuffer.TotalRecordedCount.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("    \"dropped_count\": ").Append(errorBuffer.DroppedCount.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            sb.Append("    \"recent_errors\": [");
            for (int i = 0; i < safeErrors.Count; i++)
            {
                if (i == 0)
                {
                    sb.Append("\n");
                }
                DiagnosticErrorEntry err = safeErrors[i];
                sb.Append("      {\n");
                sb.Append("        \"timestamp_utc\": ").Append(JsonString(err.TimestampUtc)).Append(",\n");
                sb.Append("        \"severity\": ").Append(JsonString(err.Severity.ToString().ToLowerInvariant())).Append(",\n");
                sb.Append("        \"category\": ").Append(JsonString(err.Category)).Append(",\n");
                sb.Append("        \"message\": ").Append(JsonString(err.Message)).Append(",\n");
                sb.Append("        \"stack_trace\": ").Append(JsonString(err.StackTrace)).Append("\n");
                sb.Append(i + 1 < safeErrors.Count ? "      },\n" : "      }\n    ");
            }
            sb.Append("]\n");
            sb.Append("  }\n");
            sb.Append("}\n");

            return new DiagnosticBundleResult(
                sb.ToString(),
                aggregateStats,
                safeErrors.Count,
                errorBuffer.DroppedCount);
        }

        private static string JsonString(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return "\"\"";
            }
            var sb = new StringBuilder(value.Length + 2);
            sb.Append('"');
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                        {
                            sb.Append("\\u");
                            sb.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }
    }
}
