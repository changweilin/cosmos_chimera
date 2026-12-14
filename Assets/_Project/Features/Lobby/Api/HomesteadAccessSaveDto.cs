using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Lobby
{
    /// <summary>
    /// Serializable DTO for one Homestead ACL member entry, compatible with <c>LobbySave</c> / Unity <c>JsonUtility</c>.
    /// </summary>
    /// <remarks>Pre: none. Post: plain field-based DTO matching snake_case LobbySave conventions. Side effects: none.</remarks>
    [Serializable]
    public sealed class HomesteadAccessMemberDto
    {
        /// <summary>Stable player id string.</summary>
        /// <remarks>Pre: none. Post: nullable string before validation. Side effects: none.</remarks>
        public string player_id;

        /// <summary>Integer backing value of <see cref="HomesteadAccessRole"/> (0=Blocked, 1=Visitor, 2=CoBuilder).</summary>
        /// <remarks>Pre: none. Post: enum integer value. Side effects: none.</remarks>
        public int role;
    }

    /// <summary>
    /// Serializable DTO for one Homestead demolish anti-grief audit log entry, compatible with <c>LobbySave</c>.
    /// </summary>
    /// <remarks>Pre: none. Post: plain field-based DTO matching snake_case LobbySave conventions. Side effects: none.</remarks>
    [Serializable]
    public sealed class HomesteadDemolishAuditEntryDto
    {
        /// <summary>Monotonic audit sequence number (>= 1).</summary>
        /// <remarks>Pre: none. Post: integer sequence id. Side effects: none.</remarks>
        public long sequence_id;

        /// <summary>Authoritative simulation tick when evaluated.</summary>
        /// <remarks>Pre: none. Post: non-negative tick. Side effects: none.</remarks>
        public long tick;

        /// <summary>Target homestead id (>= 1).</summary>
        /// <remarks>Pre: none. Post: homestead id. Side effects: none.</remarks>
        public int homestead_id;

        /// <summary>Actor player id.</summary>
        /// <remarks>Pre: none. Post: player id string. Side effects: none.</remarks>
        public string actor_player_id;

        /// <summary>Integer backing value of actor's <see cref="HomesteadAccessRole"/>.</summary>
        /// <remarks>Pre: none. Post: enum integer value. Side effects: none.</remarks>
        public int actor_role;

        /// <summary>Target placed item id (>= 1).</summary>
        /// <remarks>Pre: none. Post: placement id. Side effects: none.</remarks>
        public int placement_id;

        /// <summary>Catalog id of the target placed item.</summary>
        /// <remarks>Pre: none. Post: catalog id string. Side effects: none.</remarks>
        public string catalog_id;

        /// <summary>Recorded owner player id of the target item.</summary>
        /// <remarks>Pre: none. Post: owner player id or empty string. Side effects: none.</remarks>
        public string item_owner_player_id;

        /// <summary>True iff demolition was allowed.</summary>
        /// <remarks>Pre: none. Post: boolean flag. Side effects: none.</remarks>
        public bool allowed;

        /// <summary>Integer backing value of <see cref="HomesteadAccessDenyReason"/>.</summary>
        /// <remarks>Pre: none. Post: enum integer value. Side effects: none.</remarks>
        public int deny_reason;

        /// <summary>True iff valid two-step confirmation accompanied the attempt.</summary>
        /// <remarks>Pre: none. Post: boolean flag. Side effects: none.</remarks>
        public bool was_confirmed;
    }

    /// <summary>
    /// Serializable DTO for a Homestead's multiplayer ACL policy and audit log, designed for direct embedding
    /// into <c>LobbySave</c> (<c>HomesteadDto.access_control</c>) with backward compatibility for legacy saves.
    /// </summary>
    /// <remarks>
    /// Pre: none.
    /// Post: plain field-based DTO; legacy saves deserialize this object as null or schema_version == 0, which safely
    ///       falls back to single-player OwnerOnly defaults via <see cref="HomesteadAccessSaveAdapter"/>.
    /// Side effects: none.
    /// </remarks>
    [Serializable]
    public sealed class HomesteadAccessPolicyDto
    {
        /// <summary>ACL schema version (0 indicates absent/legacy save; current version is 1).</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int schema_version;

        /// <summary>Persistent homestead id (>= 1).</summary>
        /// <remarks>Pre: none. Post: homestead id. Side effects: none.</remarks>
        public int homestead_id;

        /// <summary>Owner player id.</summary>
        /// <remarks>Pre: none. Post: owner player id string. Side effects: none.</remarks>
        public string owner_player_id;

        /// <summary>Integer backing value of <see cref="HomesteadVisitMode"/>.</summary>
        /// <remarks>Pre: none. Post: enum integer value. Side effects: none.</remarks>
        public int visit_mode;

        /// <summary>Maximum concurrent non-owner visitors.</summary>
        /// <remarks>Pre: none. Post: integer visitor cap. Side effects: none.</remarks>
        public int max_concurrent_visitors;

        /// <summary>Whether CoBuilders may demolish items (subject to anti-grief checks).</summary>
        /// <remarks>Pre: none. Post: boolean flag. Side effects: none.</remarks>
        public bool allow_co_builder_demolish;

        /// <summary>Whether CoBuilders may demolish owner-placed items.</summary>
        /// <remarks>Pre: none. Post: boolean flag. Side effects: none.</remarks>
        public bool allow_co_builder_demolish_owner_items;

        /// <summary>Whether CoBuilders must supply a two-step confirmation lock to demolish.</summary>
        /// <remarks>Pre: none. Post: boolean flag. Side effects: none.</remarks>
        public bool require_demolish_confirmation_for_co_builder;

        /// <summary>Whether completed architectural buildings are protected from CoBuilder demolition.</summary>
        /// <remarks>Pre: none. Post: boolean flag. Side effects: none.</remarks>
        public bool protect_completed_buildings_from_co_builder;

        /// <summary>Whether CoBuilders may harvest homestead production outputs.</summary>
        /// <remarks>Pre: none. Post: boolean flag. Side effects: none.</remarks>
        public bool allow_co_builder_harvest;

        /// <summary>Whether CoBuilders may assign or recall stationed creatures.</summary>
        /// <remarks>Pre: none. Post: boolean flag. Side effects: none.</remarks>
        public bool allow_co_builder_assign_creature;

        /// <summary>Explicit non-owner ACL member entries.</summary>
        /// <remarks>Pre: none. Post: array or null. Side effects: none.</remarks>
        public HomesteadAccessMemberDto[] members;

        /// <summary>Retained anti-grief demolish audit entries.</summary>
        /// <remarks>Pre: none. Post: array or null. Side effects: none.</remarks>
        public HomesteadDemolishAuditEntryDto[] audit_log;
    }

    /// <summary>
    /// Backward-compatible serialization adapter bridging <see cref="HomesteadAccessPolicy"/> and
    /// <see cref="HomesteadDemolishAuditLog"/> with <c>LobbySave</c> DTOs and legacy JSON saves (P4-13).
    /// </summary>
    /// <remarks>
    /// REQ: docs/design/lobby-meta.md#星球家園系統.
    /// Pre: valid fallback homesteadId and ownerPlayerId when restoring legacy saves.
    /// Post: legacy saves lacking ACL fields safely fall back to single-player OwnerOnly defaults;
    ///       future unsupported schema versions throw <see cref="InvalidOperationException"/>.
    /// Side effects: allocates DTOs, policies, audit logs, and JSON strings.
    /// </remarks>
    public static class HomesteadAccessSaveAdapter
    {
        /// <summary>Current supported ACL persistence schema version.</summary>
        /// <remarks>Pre: none. Post: constant 1. Side effects: none.</remarks>
        public const int CurrentSchemaVersion = 1;

        /// <summary>Converts a live policy and optional audit log into a <c>LobbySave</c>-compatible DTO.</summary>
        /// <remarks>
        /// Pre: policy != null.
        /// Post: returned DTO has schema_version == CurrentSchemaVersion and preserves all flags, members, and audit entries.
        /// Side effects: allocates DTO and arrays.
        /// </remarks>
        public static HomesteadAccessPolicyDto ToDto(
            HomesteadAccessPolicy policy,
            HomesteadDemolishAuditLog auditLog = null)
        {
            Contract.Requires(policy != null, "policy must not be null");

            var members = new HomesteadAccessMemberDto[policy.Members.Count];
            for (int i = 0; i < policy.Members.Count; i++)
            {
                members[i] = new HomesteadAccessMemberDto
                {
                    player_id = policy.Members[i].PlayerId,
                    role = (int)policy.Members[i].Role,
                };
            }

            HomesteadDemolishAuditEntryDto[] auditDtos;
            if (auditLog != null && auditLog.Count > 0)
            {
                auditDtos = new HomesteadDemolishAuditEntryDto[auditLog.Count];
                for (int i = 0; i < auditLog.Count; i++)
                {
                    HomesteadDemolishAuditEntry e = auditLog.Entries[i];
                    auditDtos[i] = new HomesteadDemolishAuditEntryDto
                    {
                        sequence_id = e.SequenceId,
                        tick = e.Tick,
                        homestead_id = e.HomesteadId,
                        actor_player_id = e.ActorPlayerId,
                        actor_role = (int)e.ActorRole,
                        placement_id = e.PlacementId,
                        catalog_id = e.CatalogId,
                        item_owner_player_id = e.ItemOwnerPlayerId,
                        allowed = e.Allowed,
                        deny_reason = (int)e.DenyReason,
                        was_confirmed = e.WasConfirmed,
                    };
                }
            }
            else
            {
                auditDtos = Array.Empty<HomesteadDemolishAuditEntryDto>();
            }

            return new HomesteadAccessPolicyDto
            {
                schema_version = CurrentSchemaVersion,
                homestead_id = policy.HomesteadId,
                owner_player_id = policy.OwnerPlayerId,
                visit_mode = (int)policy.VisitMode,
                max_concurrent_visitors = policy.MaxConcurrentVisitors,
                allow_co_builder_demolish = policy.AllowCoBuilderDemolish,
                allow_co_builder_demolish_owner_items = policy.AllowCoBuilderDemolishOwnerItems,
                require_demolish_confirmation_for_co_builder = policy.RequireDemolishConfirmationForCoBuilder,
                protect_completed_buildings_from_co_builder = policy.ProtectCompletedBuildingsFromCoBuilder,
                allow_co_builder_harvest = policy.AllowCoBuilderHarvest,
                allow_co_builder_assign_creature = policy.AllowCoBuilderAssignCreature,
                members = members,
                audit_log = auditDtos,
            };
        }

        /// <summary>
        /// Restores a <see cref="HomesteadAccessPolicy"/> and <see cref="HomesteadDemolishAuditLog"/> from a
        /// <c>LobbySave</c> DTO, falling back to single-player OwnerOnly defaults when legacy data lacks ACL fields.
        /// </summary>
        /// <remarks>
        /// Pre: fallbackHomesteadId >= 1; fallbackOwnerPlayerId non-whitespace.
        /// Post: if dto is null or dto.schema_version &lt;= 0 or dto.owner_player_id is blank, returns single-player default
        ///       and empty audit log; if dto.schema_version &gt; CurrentSchemaVersion, throws InvalidOperationException.
        /// Side effects: allocates restored policy and audit log.
        /// </remarks>
        public static HomesteadAccessPolicy FromDtoOrDefault(
            HomesteadAccessPolicyDto dto,
            int fallbackHomesteadId,
            string fallbackOwnerPlayerId,
            out HomesteadDemolishAuditLog restoredAuditLog)
        {
            Contract.Requires(fallbackHomesteadId >= 1, "fallbackHomesteadId must be >= 1");
            Contract.Requires(!string.IsNullOrWhiteSpace(fallbackOwnerPlayerId), "fallbackOwnerPlayerId must be non-empty");

            restoredAuditLog = new HomesteadDemolishAuditLog();

            if (dto == null || dto.schema_version <= 0 || string.IsNullOrWhiteSpace(dto.owner_player_id))
            {
                return HomesteadAccessPolicy.CreateSinglePlayerDefault(fallbackHomesteadId, fallbackOwnerPlayerId);
            }

            if (dto.schema_version > CurrentSchemaVersion)
            {
                throw new InvalidOperationException(
                    "Unsupported Homestead ACL schema_version " + dto.schema_version.ToString(CultureInfo.InvariantCulture) +
                    " (max supported: " + CurrentSchemaVersion.ToString(CultureInfo.InvariantCulture) + ").");
            }

            int homesteadId = dto.homestead_id >= 1 ? dto.homestead_id : fallbackHomesteadId;
            string ownerId = dto.owner_player_id.Trim();
            HomesteadVisitMode visitMode = Enum.IsDefined(typeof(HomesteadVisitMode), dto.visit_mode)
                ? (HomesteadVisitMode)dto.visit_mode
                : HomesteadVisitMode.OwnerOnly;
            int maxVisitors = ClampInt(dto.max_concurrent_visitors, 0, HomesteadAccessPolicy.MaxAllowedVisitors);

            var policy = new HomesteadAccessPolicy(
                homesteadId,
                ownerId,
                visitMode,
                maxVisitors,
                dto.allow_co_builder_demolish,
                dto.allow_co_builder_demolish_owner_items,
                dto.require_demolish_confirmation_for_co_builder,
                dto.protect_completed_buildings_from_co_builder,
                dto.allow_co_builder_harvest,
                dto.allow_co_builder_assign_creature);

            if (dto.members != null)
            {
                for (int i = 0; i < dto.members.Length; i++)
                {
                    HomesteadAccessMemberDto md = dto.members[i];
                    if (md == null || string.IsNullOrWhiteSpace(md.player_id))
                    {
                        continue;
                    }

                    string memberId = md.player_id.Trim();
                    if (string.Equals(memberId, ownerId, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (!Enum.IsDefined(typeof(HomesteadAccessRole), md.role))
                    {
                        continue;
                    }

                    HomesteadAccessRole role = (HomesteadAccessRole)md.role;
                    if (role == HomesteadAccessRole.Owner)
                    {
                        continue;
                    }

                    if (policy.Members.Count < HomesteadAccessPolicy.MaxAclMembers ||
                        policy.TryGetExplicitMemberRole(memberId, out _))
                    {
                        policy.SetMemberRole(ownerId, memberId, role);
                    }
                }
            }

            if (dto.audit_log != null)
            {
                for (int i = 0; i < dto.audit_log.Length; i++)
                {
                    HomesteadDemolishAuditEntryDto ad = dto.audit_log[i];
                    if (ad == null ||
                        ad.sequence_id < 1L ||
                        ad.tick < 0L ||
                        ad.homestead_id < 1 ||
                        ad.placement_id < 1 ||
                        string.IsNullOrWhiteSpace(ad.actor_player_id) ||
                        string.IsNullOrWhiteSpace(ad.catalog_id) ||
                        !Enum.IsDefined(typeof(HomesteadAccessRole), ad.actor_role) ||
                        !Enum.IsDefined(typeof(HomesteadAccessDenyReason), ad.deny_reason))
                    {
                        continue;
                    }

                    HomesteadAccessDenyReason denyReason = (HomesteadAccessDenyReason)ad.deny_reason;
                    bool allowed = denyReason == HomesteadAccessDenyReason.None;
                    if (ad.allowed != allowed)
                    {
                        continue;
                    }

                    restoredAuditLog.RestoreEntry(new HomesteadDemolishAuditEntry(
                        ad.sequence_id,
                        ad.tick,
                        ad.homestead_id,
                        ad.actor_player_id,
                        (HomesteadAccessRole)ad.actor_role,
                        ad.placement_id,
                        ad.catalog_id,
                        ad.item_owner_player_id,
                        allowed,
                        denyReason,
                        ad.was_confirmed));
                }
            }

            return policy;
        }

        /// <summary>
        /// Serializes a <see cref="HomesteadAccessPolicy"/> and optional <see cref="HomesteadDemolishAuditLog"/>
        /// into deterministic UTF-8-safe JSON without depending on <c>JsonUtility</c>.
        /// </summary>
        /// <remarks>
        /// Pre: policy != null.
        /// Post: returns valid JSON object matching <see cref="HomesteadAccessPolicyDto"/> field names.
        /// Side effects: allocates DTO and string buffer.
        /// </remarks>
        public static string SerializePolicyToJson(
            HomesteadAccessPolicy policy,
            HomesteadDemolishAuditLog auditLog = null)
        {
            Contract.Requires(policy != null, "policy must not be null");
            HomesteadAccessPolicyDto dto = ToDto(policy, auditLog);
            var sb = new StringBuilder(512);
            sb.Append('{');
            AppendIntField(sb, "schema_version", dto.schema_version, first: true);
            AppendIntField(sb, "homestead_id", dto.homestead_id, first: false);
            AppendStringField(sb, "owner_player_id", dto.owner_player_id, first: false);
            AppendIntField(sb, "visit_mode", dto.visit_mode, first: false);
            AppendIntField(sb, "max_concurrent_visitors", dto.max_concurrent_visitors, first: false);
            AppendBoolField(sb, "allow_co_builder_demolish", dto.allow_co_builder_demolish, first: false);
            AppendBoolField(sb, "allow_co_builder_demolish_owner_items", dto.allow_co_builder_demolish_owner_items, first: false);
            AppendBoolField(sb, "require_demolish_confirmation_for_co_builder", dto.require_demolish_confirmation_for_co_builder, first: false);
            AppendBoolField(sb, "protect_completed_buildings_from_co_builder", dto.protect_completed_buildings_from_co_builder, first: false);
            AppendBoolField(sb, "allow_co_builder_harvest", dto.allow_co_builder_harvest, first: false);
            AppendBoolField(sb, "allow_co_builder_assign_creature", dto.allow_co_builder_assign_creature, first: false);

            sb.Append(",\"members\":[");
            if (dto.members != null)
            {
                for (int i = 0; i < dto.members.Length; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append('{');
                    AppendStringField(sb, "player_id", dto.members[i].player_id, first: true);
                    AppendIntField(sb, "role", dto.members[i].role, first: false);
                    sb.Append('}');
                }
            }
            sb.Append(']');

            sb.Append(",\"audit_log\":[");
            if (dto.audit_log != null)
            {
                for (int i = 0; i < dto.audit_log.Length; i++)
                {
                    if (i > 0) sb.Append(',');
                    HomesteadDemolishAuditEntryDto e = dto.audit_log[i];
                    sb.Append('{');
                    AppendLongField(sb, "sequence_id", e.sequence_id, first: true);
                    AppendLongField(sb, "tick", e.tick, first: false);
                    AppendIntField(sb, "homestead_id", e.homestead_id, first: false);
                    AppendStringField(sb, "actor_player_id", e.actor_player_id, first: false);
                    AppendIntField(sb, "actor_role", e.actor_role, first: false);
                    AppendIntField(sb, "placement_id", e.placement_id, first: false);
                    AppendStringField(sb, "catalog_id", e.catalog_id, first: false);
                    AppendStringField(sb, "item_owner_player_id", e.item_owner_player_id, first: false);
                    AppendBoolField(sb, "allowed", e.allowed, first: false);
                    AppendIntField(sb, "deny_reason", e.deny_reason, first: false);
                    AppendBoolField(sb, "was_confirmed", e.was_confirmed, first: false);
                    sb.Append('}');
                }
            }
            sb.Append("]}");
            return sb.ToString();
        }

        /// <summary>
        /// Deserializes a JSON payload (either a standalone <see cref="HomesteadAccessPolicyDto"/> JSON or a legacy
        /// <c>LobbySave</c> homestead JSON object lacking ACL fields) into a live policy and audit log.
        /// </summary>
        /// <remarks>
        /// Pre: fallbackHomesteadId >= 1; fallbackOwnerPlayerId non-whitespace.
        /// Post: legacy or empty JSON safely returns single-player OwnerOnly default; valid ACL JSON round-trips cleanly;
        ///       future unsupported schema_version throws <see cref="InvalidOperationException"/>.
        /// Side effects: allocates restored policy and audit log.
        /// </remarks>
        public static HomesteadAccessPolicy DeserializePolicyOrLegacyDefault(
            string json,
            int fallbackHomesteadId,
            string fallbackOwnerPlayerId,
            out HomesteadDemolishAuditLog restoredAuditLog)
        {
            Contract.Requires(fallbackHomesteadId >= 1, "fallbackHomesteadId must be >= 1");
            Contract.Requires(!string.IsNullOrWhiteSpace(fallbackOwnerPlayerId), "fallbackOwnerPlayerId must be non-empty");

            if (string.IsNullOrWhiteSpace(json))
            {
                return FromDtoOrDefault(null, fallbackHomesteadId, fallbackOwnerPlayerId, out restoredAuditLog);
            }

            var parser = new MinimalJsonParser(json);
            if (!parser.TryParseRootObject(out Dictionary<string, object> root) || root == null)
            {
                return FromDtoOrDefault(null, fallbackHomesteadId, fallbackOwnerPlayerId, out restoredAuditLog);
            }

            // Support either direct HomesteadAccessPolicyDto root OR embedded "access_control" sub-object inside a LobbySave HomesteadDto.
            Dictionary<string, object> aclObj = root;
            if (root.TryGetValue("access_control", out object nested) && nested is Dictionary<string, object> nestedDict)
            {
                aclObj = nestedDict;
            }
            else if (!root.ContainsKey("schema_version") && !root.ContainsKey("owner_player_id"))
            {
                return FromDtoOrDefault(null, fallbackHomesteadId, fallbackOwnerPlayerId, out restoredAuditLog);
            }

            var dto = new HomesteadAccessPolicyDto
            {
                schema_version = ReadInt(aclObj, "schema_version", 0),
                homestead_id = ReadInt(aclObj, "homestead_id", fallbackHomesteadId),
                owner_player_id = ReadString(aclObj, "owner_player_id", string.Empty),
                visit_mode = ReadInt(aclObj, "visit_mode", (int)HomesteadVisitMode.OwnerOnly),
                max_concurrent_visitors = ReadInt(aclObj, "max_concurrent_visitors", 0),
                allow_co_builder_demolish = ReadBool(aclObj, "allow_co_builder_demolish", false),
                allow_co_builder_demolish_owner_items = ReadBool(aclObj, "allow_co_builder_demolish_owner_items", false),
                require_demolish_confirmation_for_co_builder = ReadBool(aclObj, "require_demolish_confirmation_for_co_builder", true),
                protect_completed_buildings_from_co_builder = ReadBool(aclObj, "protect_completed_buildings_from_co_builder", true),
                allow_co_builder_harvest = ReadBool(aclObj, "allow_co_builder_harvest", false),
                allow_co_builder_assign_creature = ReadBool(aclObj, "allow_co_builder_assign_creature", false),
                members = ReadMembers(aclObj),
                audit_log = ReadAuditEntries(aclObj),
            };

            return FromDtoOrDefault(dto, fallbackHomesteadId, fallbackOwnerPlayerId, out restoredAuditLog);
        }

        private static HomesteadAccessMemberDto[] ReadMembers(Dictionary<string, object> obj)
        {
            if (!obj.TryGetValue("members", out object raw) || !(raw is List<object> list) || list.Count == 0)
            {
                return Array.Empty<HomesteadAccessMemberDto>();
            }

            var result = new List<HomesteadAccessMemberDto>(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is Dictionary<string, object> item)
                {
                    result.Add(new HomesteadAccessMemberDto
                    {
                        player_id = ReadString(item, "player_id", string.Empty),
                        role = ReadInt(item, "role", (int)HomesteadAccessRole.Blocked),
                    });
                }
            }
            return result.ToArray();
        }

        private static HomesteadDemolishAuditEntryDto[] ReadAuditEntries(Dictionary<string, object> obj)
        {
            if (!obj.TryGetValue("audit_log", out object raw) || !(raw is List<object> list) || list.Count == 0)
            {
                return Array.Empty<HomesteadDemolishAuditEntryDto>();
            }

            var result = new List<HomesteadDemolishAuditEntryDto>(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is Dictionary<string, object> item)
                {
                    result.Add(new HomesteadDemolishAuditEntryDto
                    {
                        sequence_id = ReadLong(item, "sequence_id", 0L),
                        tick = ReadLong(item, "tick", 0L),
                        homestead_id = ReadInt(item, "homestead_id", 0),
                        actor_player_id = ReadString(item, "actor_player_id", string.Empty),
                        actor_role = ReadInt(item, "actor_role", (int)HomesteadAccessRole.Blocked),
                        placement_id = ReadInt(item, "placement_id", 0),
                        catalog_id = ReadString(item, "catalog_id", string.Empty),
                        item_owner_player_id = ReadString(item, "item_owner_player_id", string.Empty),
                        allowed = ReadBool(item, "allowed", false),
                        deny_reason = ReadInt(item, "deny_reason", (int)HomesteadAccessDenyReason.InvalidRequest),
                        was_confirmed = ReadBool(item, "was_confirmed", false),
                    });
                }
            }
            return result.ToArray();
        }

        private static int ReadInt(Dictionary<string, object> obj, string key, int fallback)
        {
            if (!obj.TryGetValue(key, out object val) || val == null) return fallback;
            if (val is long l) return l > int.MaxValue ? int.MaxValue : (l < int.MinValue ? int.MinValue : (int)l);
            if (val is int i) return i;
            return fallback;
        }

        private static long ReadLong(Dictionary<string, object> obj, string key, long fallback)
        {
            if (!obj.TryGetValue(key, out object val) || val == null) return fallback;
            if (val is long l) return l;
            if (val is int i) return i;
            return fallback;
        }

        private static bool ReadBool(Dictionary<string, object> obj, string key, bool fallback)
        {
            if (!obj.TryGetValue(key, out object val) || val == null) return fallback;
            if (val is bool b) return b;
            return fallback;
        }

        private static string ReadString(Dictionary<string, object> obj, string key, string fallback)
        {
            if (!obj.TryGetValue(key, out object val) || val == null) return fallback;
            if (val is string s) return s;
            return fallback;
        }

        private static int ClampInt(int value, int min, int max) =>
            value < min ? min : (value > max ? max : value);

        private static void AppendIntField(StringBuilder sb, string name, int value, bool first)
        {
            if (!first) sb.Append(',');
            AppendEscapedString(sb, name);
            sb.Append(':');
            sb.Append(value.ToString(CultureInfo.InvariantCulture));
        }

        private static void AppendLongField(StringBuilder sb, string name, long value, bool first)
        {
            if (!first) sb.Append(',');
            AppendEscapedString(sb, name);
            sb.Append(':');
            sb.Append(value.ToString(CultureInfo.InvariantCulture));
        }

        private static void AppendBoolField(StringBuilder sb, string name, bool value, bool first)
        {
            if (!first) sb.Append(',');
            AppendEscapedString(sb, name);
            sb.Append(value ? ":true" : ":false");
        }

        private static void AppendStringField(StringBuilder sb, string name, string value, bool first)
        {
            if (!first) sb.Append(',');
            AppendEscapedString(sb, name);
            sb.Append(':');
            AppendEscapedString(sb, value ?? string.Empty);
        }

        private static void AppendEscapedString(StringBuilder sb, string text)
        {
            sb.Append('"');
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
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
        }

        private sealed class MinimalJsonParser
        {
            private readonly string _src;
            private int _pos;

            internal MinimalJsonParser(string src)
            {
                _src = src;
                _pos = 0;
            }

            internal bool TryParseRootObject(out Dictionary<string, object> result)
            {
                result = null;
                SkipWhitespace();
                if (_pos >= _src.Length || _src[_pos] != '{')
                {
                    return false;
                }

                if (!TryParseObject(out Dictionary<string, object> parsed))
                {
                    return false;
                }

                SkipWhitespace();
                if (_pos != _src.Length)
                {
                    return false;
                }

                result = parsed;
                return true;
            }

            private bool TryParseValue(out object value)
            {
                value = null;
                SkipWhitespace();
                if (_pos >= _src.Length) return false;

                char c = _src[_pos];
                if (c == '{')
                {
                    bool ok = TryParseObject(out Dictionary<string, object> obj);
                    value = obj;
                    return ok;
                }
                if (c == '[')
                {
                    bool ok = TryParseArray(out List<object> arr);
                    value = arr;
                    return ok;
                }
                if (c == '"')
                {
                    bool ok = TryParseString(out string s);
                    value = s;
                    return ok;
                }
                if (c == 't' && MatchLiteral("true"))
                {
                    value = true;
                    return true;
                }
                if (c == 'f' && MatchLiteral("false"))
                {
                    value = false;
                    return true;
                }
                if (c == 'n' && MatchLiteral("null"))
                {
                    value = null;
                    return true;
                }
                if (c == '-' || (c >= '0' && c <= '9'))
                {
                    return TryParseNumber(out value);
                }
                return false;
            }

            private bool TryParseObject(out Dictionary<string, object> obj)
            {
                obj = new Dictionary<string, object>(StringComparer.Ordinal);
                _pos++; // consume '{'
                SkipWhitespace();
                if (_pos < _src.Length && _src[_pos] == '}')
                {
                    _pos++;
                    return true;
                }

                while (_pos < _src.Length)
                {
                    SkipWhitespace();
                    if (!TryParseString(out string key)) return false;
                    SkipWhitespace();
                    if (_pos >= _src.Length || _src[_pos] != ':') return false;
                    _pos++;
                    if (!TryParseValue(out object val)) return false;
                    obj[key] = val;
                    SkipWhitespace();
                    if (_pos >= _src.Length) return false;
                    if (_src[_pos] == ',')
                    {
                        _pos++;
                        continue;
                    }
                    if (_src[_pos] == '}')
                    {
                        _pos++;
                        return true;
                    }
                    return false;
                }
                return false;
            }

            private bool TryParseArray(out List<object> arr)
            {
                arr = new List<object>();
                _pos++; // consume '['
                SkipWhitespace();
                if (_pos < _src.Length && _src[_pos] == ']')
                {
                    _pos++;
                    return true;
                }

                while (_pos < _src.Length)
                {
                    if (!TryParseValue(out object val)) return false;
                    arr.Add(val);
                    SkipWhitespace();
                    if (_pos >= _src.Length) return false;
                    if (_src[_pos] == ',')
                    {
                        _pos++;
                        continue;
                    }
                    if (_src[_pos] == ']')
                    {
                        _pos++;
                        return true;
                    }
                    return false;
                }
                return false;
            }

            private bool TryParseString(out string result)
            {
                result = null;
                if (_pos >= _src.Length || _src[_pos] != '"') return false;
                _pos++;
                var sb = new StringBuilder();
                while (_pos < _src.Length)
                {
                    char c = _src[_pos++];
                    if (c == '"')
                    {
                        result = sb.ToString();
                        return true;
                    }
                    if (c == '\\')
                    {
                        if (_pos >= _src.Length) return false;
                        char esc = _src[_pos++];
                        switch (esc)
                        {
                            case '"': sb.Append('"'); break;
                            case '\\': sb.Append('\\'); break;
                            case '/': sb.Append('/'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'u':
                                if (_pos + 4 > _src.Length) return false;
                                string hex = _src.Substring(_pos, 4);
                                if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                                {
                                    return false;
                                }
                                sb.Append((char)code);
                                _pos += 4;
                                break;
                            default:
                                return false;
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
                return false;
            }

            private bool TryParseNumber(out object value)
            {
                value = null;
                int start = _pos;
                if (_src[_pos] == '-') _pos++;
                int digitsStart = _pos;
                while (_pos < _src.Length && _src[_pos] >= '0' && _src[_pos] <= '9') _pos++;
                if (_pos == digitsStart) return false;

                bool isFloat = false;
                if (_pos < _src.Length && _src[_pos] == '.')
                {
                    isFloat = true;
                    _pos++;
                    while (_pos < _src.Length && _src[_pos] >= '0' && _src[_pos] <= '9') _pos++;
                }
                if (_pos < _src.Length && (_src[_pos] == 'e' || _src[_pos] == 'E'))
                {
                    isFloat = true;
                    _pos++;
                    if (_pos < _src.Length && (_src[_pos] == '+' || _src[_pos] == '-')) _pos++;
                    while (_pos < _src.Length && _src[_pos] >= '0' && _src[_pos] <= '9') _pos++;
                }

                string token = _src.Substring(start, _pos - start);
                if (!isFloat && long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out long lVal))
                {
                    value = lVal;
                    return true;
                }
                if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double dVal))
                {
                    value = dVal;
                    return true;
                }
                return false;
            }

            private bool MatchLiteral(string literal)
            {
                if (_pos + literal.Length > _src.Length) return false;
                for (int i = 0; i < literal.Length; i++)
                {
                    if (_src[_pos + i] != literal[i]) return false;
                }
                _pos += literal.Length;
                return true;
            }

            private void SkipWhitespace()
            {
                while (_pos < _src.Length)
                {
                    char c = _src[_pos];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n')
                    {
                        _pos++;
                    }
                    else
                    {
                        break;
                    }
                }
            }
        }
    }
}
