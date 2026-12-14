using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Lobby
{
    /// <summary>
    /// Four-tier multiplayer access control role for a Homestead planet (P4-13).
    /// REQ: docs/design/lobby-meta.md#星球家園系統.
    /// </summary>
    /// <remarks>Pre: none. Post: defined enum values ordered from most restricted to full authority. Side effects: none.</remarks>
    public enum HomesteadAccessRole
    {
        /// <summary>Explicitly denied entry and all homestead operations.</summary>
        Blocked = 0,

        /// <summary>Admitted guest limited to safe non-destructive interactions.</summary>
        Visitor = 1,

        /// <summary>Trusted collaborator permitted to build/move and optional delegated tasks.</summary>
        CoBuilder = 2,

        /// <summary>Homestead owner with full operational and ACL management authority.</summary>
        Owner = 3,
    }

    /// <summary>
    /// Visitor admission policy controlling who may enter a multiplayer Homestead planet (P4-13).
    /// REQ: docs/design/lobby-meta.md#星球家園系統.
    /// </summary>
    /// <remarks>Pre: none. Post: defined enum values. Side effects: none.</remarks>
    public enum HomesteadVisitMode
    {
        /// <summary>Single-player / private default: only the Owner may enter.</summary>
        OwnerOnly = 0,

        /// <summary>Only the Owner and explicitly whitelisted CoBuilder/Visitor players may enter.</summary>
        WhitelistOnly = 1,

        /// <summary>Any non-blocked room peer may enter as a Visitor subject to the visitor cap.</summary>
        OpenToRoom = 2,
    }

    /// <summary>
    /// Authorizable player operations on a Homestead planet (P4-13).
    /// REQ: docs/design/lobby-meta.md#星球家園系統.
    /// </summary>
    /// <remarks>Pre: none. Post: defined enum values covering all six homestead actions. Side effects: none.</remarks>
    public enum HomesteadOperation
    {
        /// <summary>Place a new building blueprint or everyday sandbox object.</summary>
        Place = 0,

        /// <summary>Demolish/remove an existing placed building or everyday object.</summary>
        Demolish = 1,

        /// <summary>Move or re-orient an existing placed building or everyday object.</summary>
        Move = 2,

        /// <summary>Non-destructive interaction with a homestead facility or prop.</summary>
        Interact = 3,

        /// <summary>Assign, update, or recall stationed creatures on the homestead.</summary>
        AssignCreature = 4,

        /// <summary>Harvest/claim accumulated production materials or craft outputs.</summary>
        Harvest = 5,
    }

    /// <summary>
    /// Explicit refusal reason returned by Homestead ACL and anti-grief checks (P4-13).
    /// REQ: docs/design/lobby-meta.md#星球家園系統.
    /// </summary>
    /// <remarks>Pre: none. Post: None iff authorized. Side effects: none.</remarks>
    public enum HomesteadAccessDenyReason
    {
        /// <summary>Action or visit was authorized.</summary>
        None = 0,

        /// <summary>Actor is on the homestead blocklist.</summary>
        PlayerBlocked = 1,

        /// <summary>Homestead is in OwnerOnly mode and actor is not the owner.</summary>
        OwnerOnlyMode = 2,

        /// <summary>Homestead is in WhitelistOnly mode and actor is not listed.</summary>
        NotWhitelisted = 3,

        /// <summary>Concurrent visitor limit has been reached.</summary>
        VisitorCapReached = 4,

        /// <summary>Actor's resolved role does not permit the requested operation.</summary>
        InsufficientRole = 5,

        /// <summary>CoBuilder demolition is disabled by the owner's policy.</summary>
        CoBuilderDemolishDisabled = 6,

        /// <summary>CoBuilder cannot demolish a structure placed by the owner or another player.</summary>
        CannotDemolishOwnerStructure = 7,

        /// <summary>Completed buildings are protected from CoBuilder demolition.</summary>
        ProtectedCompletedBuilding = 8,

        /// <summary>Demolition requires an explicit valid two-step confirmation lock.</summary>
        DemolishConfirmationRequired = 9,

        /// <summary>Provided demolition confirmation lock has expired or is not yet active.</summary>
        DemolishConfirmationExpired = 10,

        /// <summary>CoBuilder harvesting is disabled by the owner's policy.</summary>
        CoBuilderHarvestDisabled = 11,

        /// <summary>CoBuilder creature stationing is disabled by the owner's policy.</summary>
        CoBuilderAssignCreatureDisabled = 12,

        /// <summary>Request parameters were malformed or targeted an invalid state.</summary>
        InvalidRequest = 13,
    }

    /// <summary>Immutable ACL member entry binding a player id to a non-owner role.</summary>
    /// <remarks>
    /// Pre: playerId non-whitespace; role defined and not Owner.
    /// Post: immutable record with trimmed playerId.
    /// Side effects: none.
    /// </remarks>
    public readonly struct HomesteadAccessMember
    {
        /// <summary>Unique stable player identifier.</summary>
        /// <remarks>Pre: none. Post: non-empty trimmed string. Side effects: none.</remarks>
        public string PlayerId { get; }

        /// <summary>Assigned ACL role (Blocked, Visitor, or CoBuilder).</summary>
        /// <remarks>Pre: none. Post: defined non-Owner HomesteadAccessRole. Side effects: none.</remarks>
        public HomesteadAccessRole Role { get; }

        /// <summary>Creates an ACL member entry.</summary>
        /// <remarks>
        /// Pre: playerId non-whitespace; role defined and != Owner.
        /// Post: properties initialized with trimmed playerId.
        /// Side effects: none.
        /// </remarks>
        public HomesteadAccessMember(string playerId, HomesteadAccessRole role)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(playerId), "playerId must be non-empty");
            Contract.Requires(Enum.IsDefined(typeof(HomesteadAccessRole), role), "role must be defined");
            Contract.Requires(role != HomesteadAccessRole.Owner, "member role cannot be Owner");
            PlayerId = playerId.Trim();
            Role = role;
        }
    }

    /// <summary>Immutable decision returned by Homestead visit or operation authorization checks.</summary>
    /// <remarks>
    /// Pre: effectiveRole and denyReason defined; if allowed then denyReason == None else denyReason != None.
    /// Post: immutable evaluation outcome.
    /// Side effects: none.
    /// </remarks>
    public readonly struct HomesteadAccessDecision
    {
        /// <summary>True iff the visit or operation is authorized.</summary>
        /// <remarks>Pre: none. Post: equals DenyReason == None. Side effects: none.</remarks>
        public bool Allowed { get; }

        /// <summary>Resolved effective role of the actor for this homestead.</summary>
        /// <remarks>Pre: none. Post: defined HomesteadAccessRole. Side effects: none.</remarks>
        public HomesteadAccessRole EffectiveRole { get; }

        /// <summary>None when allowed, otherwise the exact refusal reason.</summary>
        /// <remarks>Pre: none. Post: defined HomesteadAccessDenyReason. Side effects: none.</remarks>
        public HomesteadAccessDenyReason DenyReason { get; }

        /// <summary>Creates an access decision.</summary>
        /// <remarks>
        /// Pre: effectiveRole and denyReason defined; allowed iff denyReason == None.
        /// Post: properties initialized.
        /// Side effects: none.
        /// </remarks>
        public HomesteadAccessDecision(
            bool allowed,
            HomesteadAccessRole effectiveRole,
            HomesteadAccessDenyReason denyReason)
        {
            Contract.Requires(Enum.IsDefined(typeof(HomesteadAccessRole), effectiveRole), "effectiveRole must be defined");
            Contract.Requires(Enum.IsDefined(typeof(HomesteadAccessDenyReason), denyReason), "denyReason must be defined");
            Contract.Requires(allowed == (denyReason == HomesteadAccessDenyReason.None),
                "allowed must match DenyReason == None");
            Allowed = allowed;
            EffectiveRole = effectiveRole;
            DenyReason = denyReason;
        }

        /// <summary>Creates an authorized decision for <paramref name="effectiveRole"/>.</summary>
        /// <remarks>Pre: effectiveRole defined. Post: Allowed == true and DenyReason == None. Side effects: none.</remarks>
        public static HomesteadAccessDecision Allow(HomesteadAccessRole effectiveRole) =>
            new HomesteadAccessDecision(true, effectiveRole, HomesteadAccessDenyReason.None);

        /// <summary>Creates a denied decision with an explicit <paramref name="denyReason"/>.</summary>
        /// <remarks>Pre: effectiveRole defined; denyReason defined and != None. Post: Allowed == false. Side effects: none.</remarks>
        public static HomesteadAccessDecision Deny(
            HomesteadAccessRole effectiveRole,
            HomesteadAccessDenyReason denyReason)
        {
            Contract.Requires(denyReason != HomesteadAccessDenyReason.None, "denyReason must not be None");
            return new HomesteadAccessDecision(false, effectiveRole, denyReason);
        }
    }

    /// <summary>
    /// Deterministic tick-bounded two-step confirmation lock required before anti-grief protected demolition.
    /// </summary>
    /// <remarks>
    /// Pre: placementId >= 1; actorPlayerId and targetCatalogId non-whitespace; issuedAtTick >= 0; expiresAtTick >= issuedAtTick.
    /// Post: immutable confirmation token.
    /// Side effects: none.
    /// </remarks>
    public readonly struct HomesteadDemolishConfirmation
    {
        /// <summary>Target placed item id (>= 1).</summary>
        /// <remarks>Pre: none. Post: >= 1. Side effects: none.</remarks>
        public int PlacementId { get; }

        /// <summary>Player id who requested and confirmed demolition.</summary>
        /// <remarks>Pre: none. Post: non-empty trimmed string. Side effects: none.</remarks>
        public string ActorPlayerId { get; }

        /// <summary>Catalog id of the target building or object being demolished.</summary>
        /// <remarks>Pre: none. Post: non-empty trimmed string. Side effects: none.</remarks>
        public string TargetCatalogId { get; }

        /// <summary>Authoritative simulation tick when confirmation was issued.</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public long IssuedAtTick { get; }

        /// <summary>Inclusive simulation tick after which this confirmation expires.</summary>
        /// <remarks>Pre: none. Post: >= IssuedAtTick. Side effects: none.</remarks>
        public long ExpiresAtTick { get; }

        /// <summary>Creates a deterministic two-step demolition confirmation token.</summary>
        /// <remarks>
        /// Pre: placementId >= 1; actorPlayerId and targetCatalogId non-whitespace; issuedAtTick >= 0; expiresAtTick >= issuedAtTick.
        /// Post: properties initialized.
        /// Side effects: none.
        /// </remarks>
        public HomesteadDemolishConfirmation(
            int placementId,
            string actorPlayerId,
            string targetCatalogId,
            long issuedAtTick,
            long expiresAtTick)
        {
            Contract.Requires(placementId >= 1, "placementId must be >= 1");
            Contract.Requires(!string.IsNullOrWhiteSpace(actorPlayerId), "actorPlayerId must be non-empty");
            Contract.Requires(!string.IsNullOrWhiteSpace(targetCatalogId), "targetCatalogId must be non-empty");
            Contract.Requires(issuedAtTick >= 0L, "issuedAtTick must be >= 0");
            Contract.Requires(expiresAtTick >= issuedAtTick, "expiresAtTick must be >= issuedAtTick");

            PlacementId = placementId;
            ActorPlayerId = actorPlayerId.Trim();
            TargetCatalogId = targetCatalogId.Trim();
            IssuedAtTick = issuedAtTick;
            ExpiresAtTick = expiresAtTick;
        }
    }

    /// <summary>
    /// Contextual metadata describing a demolish target for anti-grief protection and audit logging.
    /// </summary>
    /// <remarks>
    /// Pre: placementId >= 1; catalogId non-whitespace; currentTick >= 0.
    /// Post: immutable demolish context record.
    /// Side effects: none.
    /// </remarks>
    public readonly struct HomesteadDemolishContext
    {
        /// <summary>Target placed item id (>= 1).</summary>
        /// <remarks>Pre: none. Post: >= 1. Side effects: none.</remarks>
        public int PlacementId { get; }

        /// <summary>Catalog identifier of the placed structure or object.</summary>
        /// <remarks>Pre: none. Post: non-empty trimmed string. Side effects: none.</remarks>
        public string CatalogId { get; }

        /// <summary>Player id of whoever originally placed this item (empty if legacy single-player item owned by host).</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string ItemOwnerPlayerId { get; }

        /// <summary>True when the target is a completed architectural building.</summary>
        /// <remarks>Pre: none. Post: boolean flag. Side effects: none.</remarks>
        public bool IsCompletedBuilding { get; }

        /// <summary>Current authoritative simulation tick (>= 0).</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public long CurrentTick { get; }

        /// <summary>True when a two-step confirmation token is supplied with this request.</summary>
        /// <remarks>Pre: none. Post: boolean flag. Side effects: none.</remarks>
        public bool HasConfirmation { get; }

        /// <summary>Optional two-step confirmation lock (meaningful when HasConfirmation is true).</summary>
        /// <remarks>Pre: none. Post: confirmation value or default. Side effects: none.</remarks>
        public HomesteadDemolishConfirmation Confirmation { get; }

        /// <summary>Creates a demolish evaluation context.</summary>
        /// <remarks>
        /// Pre: placementId >= 1; catalogId non-whitespace; currentTick >= 0.
        /// Post: properties initialized; null itemOwnerPlayerId normalized to empty string.
        /// Side effects: none.
        /// </remarks>
        public HomesteadDemolishContext(
            int placementId,
            string catalogId,
            string itemOwnerPlayerId,
            bool isCompletedBuilding,
            long currentTick,
            HomesteadDemolishConfirmation? confirmation = null)
        {
            Contract.Requires(placementId >= 1, "placementId must be >= 1");
            Contract.Requires(!string.IsNullOrWhiteSpace(catalogId), "catalogId must be non-empty");
            Contract.Requires(currentTick >= 0L, "currentTick must be >= 0");

            PlacementId = placementId;
            CatalogId = catalogId.Trim();
            ItemOwnerPlayerId = string.IsNullOrWhiteSpace(itemOwnerPlayerId) ? string.Empty : itemOwnerPlayerId.Trim();
            IsCompletedBuilding = isCompletedBuilding;
            CurrentTick = currentTick;
            HasConfirmation = confirmation.HasValue;
            Confirmation = confirmation ?? default(HomesteadDemolishConfirmation);
        }
    }

    /// <summary>Immutable anti-grief audit log entry recording one demolish attempt (allowed or denied).</summary>
    /// <remarks>
    /// Pre: sequenceId >= 1; tick >= 0; homesteadId >= 1; placementId >= 1; actorPlayerId and catalogId non-whitespace.
    /// Post: immutable audit record.
    /// Side effects: none.
    /// </remarks>
    public readonly struct HomesteadDemolishAuditEntry
    {
        /// <summary>Monotonically increasing audit sequence number (>= 1).</summary>
        /// <remarks>Pre: none. Post: >= 1. Side effects: none.</remarks>
        public long SequenceId { get; }

        /// <summary>Authoritative tick when the demolish attempt was evaluated.</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public long Tick { get; }

        /// <summary>Target homestead id (>= 1).</summary>
        /// <remarks>Pre: none. Post: >= 1. Side effects: none.</remarks>
        public int HomesteadId { get; }

        /// <summary>Player id who attempted demolition.</summary>
        /// <remarks>Pre: none. Post: non-empty trimmed string. Side effects: none.</remarks>
        public string ActorPlayerId { get; }

        /// <summary>Resolved ACL role of the actor at evaluation time.</summary>
        /// <remarks>Pre: none. Post: defined HomesteadAccessRole. Side effects: none.</remarks>
        public HomesteadAccessRole ActorRole { get; }

        /// <summary>Target placed item id (>= 1).</summary>
        /// <remarks>Pre: none. Post: >= 1. Side effects: none.</remarks>
        public int PlacementId { get; }

        /// <summary>Catalog id of the target placed item.</summary>
        /// <remarks>Pre: none. Post: non-empty trimmed string. Side effects: none.</remarks>
        public string CatalogId { get; }

        /// <summary>Recorded owner player id of the target placed item.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string ItemOwnerPlayerId { get; }

        /// <summary>True iff demolition was authorized.</summary>
        /// <remarks>Pre: none. Post: equals DenyReason == None. Side effects: none.</remarks>
        public bool Allowed { get; }

        /// <summary>Refusal reason when Allowed is false, or None when allowed.</summary>
        /// <remarks>Pre: none. Post: defined HomesteadAccessDenyReason. Side effects: none.</remarks>
        public HomesteadAccessDenyReason DenyReason { get; }

        /// <summary>True iff a valid two-step confirmation accompanied the attempt.</summary>
        /// <remarks>Pre: none. Post: boolean flag. Side effects: none.</remarks>
        public bool WasConfirmed { get; }

        /// <summary>Creates a demolish audit log entry.</summary>
        /// <remarks>
        /// Pre: sequenceId >= 1; tick >= 0; homesteadId >= 1; placementId >= 1; actorPlayerId and catalogId non-whitespace;
        ///      actorRole and denyReason defined; allowed == (denyReason == None).
        /// Post: properties initialized.
        /// Side effects: none.
        /// </remarks>
        public HomesteadDemolishAuditEntry(
            long sequenceId,
            long tick,
            int homesteadId,
            string actorPlayerId,
            HomesteadAccessRole actorRole,
            int placementId,
            string catalogId,
            string itemOwnerPlayerId,
            bool allowed,
            HomesteadAccessDenyReason denyReason,
            bool wasConfirmed)
        {
            Contract.Requires(sequenceId >= 1L, "sequenceId must be >= 1");
            Contract.Requires(tick >= 0L, "tick must be >= 0");
            Contract.Requires(homesteadId >= 1, "homesteadId must be >= 1");
            Contract.Requires(!string.IsNullOrWhiteSpace(actorPlayerId), "actorPlayerId must be non-empty");
            Contract.Requires(Enum.IsDefined(typeof(HomesteadAccessRole), actorRole), "actorRole must be defined");
            Contract.Requires(placementId >= 1, "placementId must be >= 1");
            Contract.Requires(!string.IsNullOrWhiteSpace(catalogId), "catalogId must be non-empty");
            Contract.Requires(Enum.IsDefined(typeof(HomesteadAccessDenyReason), denyReason), "denyReason must be defined");
            Contract.Requires(allowed == (denyReason == HomesteadAccessDenyReason.None),
                "allowed must match DenyReason == None");

            SequenceId = sequenceId;
            Tick = tick;
            HomesteadId = homesteadId;
            ActorPlayerId = actorPlayerId.Trim();
            ActorRole = actorRole;
            PlacementId = placementId;
            CatalogId = catalogId.Trim();
            ItemOwnerPlayerId = string.IsNullOrWhiteSpace(itemOwnerPlayerId) ? string.Empty : itemOwnerPlayerId.Trim();
            Allowed = allowed;
            DenyReason = denyReason;
            WasConfirmed = wasConfirmed;
        }
    }

    /// <summary>
    /// Bounded deterministic audit log recording Homestead demolition attempts for anti-grief review (P4-13).
    /// </summary>
    /// <remarks>
    /// Pre: maxEntries in 1..MaxAllowedEntries.
    /// Post: retains the most recent maxEntries records in strictly increasing SequenceId order.
    /// Side effects: Record and Clear mutate internal entries list.
    /// </remarks>
    public sealed class HomesteadDemolishAuditLog
    {
        /// <summary>Default bounded audit log retention capacity.</summary>
        /// <remarks>Pre: none. Post: constant 128. Side effects: none.</remarks>
        public const int DefaultMaxEntries = 128;

        /// <summary>Upper bound on configurable audit log retention capacity.</summary>
        /// <remarks>Pre: none. Post: constant 1024. Side effects: none.</remarks>
        public const int MaxAllowedEntries = 1024;

        private readonly List<HomesteadDemolishAuditEntry> _entries = new List<HomesteadDemolishAuditEntry>();
        private long _nextSequenceId = 1L;

        /// <summary>Maximum number of audit entries retained before oldest entries are evicted.</summary>
        /// <remarks>Pre: none. Post: in 1..MaxAllowedEntries. Side effects: none.</remarks>
        public int MaxEntries { get; }

        /// <summary>Current number of retained audit entries.</summary>
        /// <remarks>Pre: none. Post: in 0..MaxEntries. Side effects: none.</remarks>
        public int Count => _entries.Count;

        /// <summary>Total number of demolish events recorded across the lifetime of this log.</summary>
        /// <remarks>Pre: none. Post: >= Count. Side effects: none.</remarks>
        public long TotalRecordedCount => _nextSequenceId - 1L;

        /// <summary>Read-only view of retained audit entries ordered oldest to newest.</summary>
        /// <remarks>Pre: none. Post: non-null list. Side effects: none.</remarks>
        public IReadOnlyList<HomesteadDemolishAuditEntry> Entries => _entries;

        /// <summary>Creates a bounded demolish audit log.</summary>
        /// <remarks>
        /// Pre: maxEntries in 1..MaxAllowedEntries.
        /// Post: empty log with MaxEntries initialized.
        /// Side effects: none.
        /// </remarks>
        public HomesteadDemolishAuditLog(int maxEntries = DefaultMaxEntries)
        {
            Contract.Requires(maxEntries >= 1 && maxEntries <= MaxAllowedEntries,
                "maxEntries must be in 1..MaxAllowedEntries");
            MaxEntries = maxEntries;
        }

        /// <summary>Appends a newly evaluated demolish attempt to the audit log.</summary>
        /// <remarks>
        /// Pre: homesteadId >= 1; actorPlayerId non-whitespace; context valid; decision valid.
        /// Post: entry appended with monotonic SequenceId; oldest entry evicted if Count exceeded MaxEntries.
        /// Side effects: mutates Entries and sequence counter.
        /// </remarks>
        public HomesteadDemolishAuditEntry Record(
            int homesteadId,
            string actorPlayerId,
            HomesteadDemolishContext context,
            HomesteadAccessDecision decision,
            bool wasConfirmed)
        {
            Contract.Requires(homesteadId >= 1, "homesteadId must be >= 1");
            Contract.Requires(!string.IsNullOrWhiteSpace(actorPlayerId), "actorPlayerId must be non-empty");
            Contract.Requires(context.PlacementId >= 1, "context must be initialized");

            var entry = new HomesteadDemolishAuditEntry(
                _nextSequenceId,
                context.CurrentTick,
                homesteadId,
                actorPlayerId,
                decision.EffectiveRole,
                context.PlacementId,
                context.CatalogId,
                context.ItemOwnerPlayerId,
                decision.Allowed,
                decision.DenyReason,
                wasConfirmed);

            _nextSequenceId++;
            if (_entries.Count >= MaxEntries)
            {
                _entries.RemoveAt(0);
            }
            _entries.Add(entry);
            return entry;
        }

        /// <summary>Restores a persisted audit entry during deserialization.</summary>
        /// <remarks>
        /// Pre: entry.SequenceId >= 1.
        /// Post: entry appended (evicting oldest if full) and next sequence id advances past entry.SequenceId.
        /// Side effects: mutates Entries and sequence counter.
        /// </remarks>
        public void RestoreEntry(HomesteadDemolishAuditEntry entry)
        {
            Contract.Requires(entry.SequenceId >= 1L, "entry must be initialized");
            if (_entries.Count >= MaxEntries)
            {
                _entries.RemoveAt(0);
            }
            _entries.Add(entry);
            if (entry.SequenceId >= _nextSequenceId)
            {
                _nextSequenceId = entry.SequenceId + 1L;
            }
        }

        /// <summary>Counts retained denied demolish attempts made by <paramref name="actorPlayerId"/>.</summary>
        /// <remarks>Pre: actorPlayerId non-whitespace. Post: >= 0. Side effects: none (pure query).</remarks>
        public int CountDeniedByActor(string actorPlayerId)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(actorPlayerId), "actorPlayerId must be non-empty");
            string trimmed = actorPlayerId.Trim();
            int denied = 0;
            for (int i = 0; i < _entries.Count; i++)
            {
                if (!_entries[i].Allowed &&
                    string.Equals(_entries[i].ActorPlayerId, trimmed, StringComparison.Ordinal))
                {
                    denied++;
                }
            }
            return denied;
        }

        /// <summary>Returns up to <paramref name="maxCount"/> most recent entries ordered newest first.</summary>
        /// <remarks>Pre: maxCount >= 1. Post: non-null list with Count &lt;= min(maxCount, Entries.Count). Side effects: allocates result list.</remarks>
        public IReadOnlyList<HomesteadDemolishAuditEntry> GetRecentEntries(int maxCount)
        {
            Contract.Requires(maxCount >= 1, "maxCount must be >= 1");
            int take = Math.Min(maxCount, _entries.Count);
            var result = new List<HomesteadDemolishAuditEntry>(take);
            for (int i = _entries.Count - 1; i >= _entries.Count - take; i--)
            {
                result.Add(_entries[i]);
            }
            return result;
        }

        /// <summary>Clears all retained audit entries while preserving the monotonic sequence counter.</summary>
        /// <remarks>Pre: none. Post: Count == 0. Side effects: mutates Entries.</remarks>
        public void Clear()
        {
            _entries.Clear();
        }
    }

    /// <summary>
    /// Persistent multiplayer access control policy for one Homestead planet (P4-13).
    /// Covers four-tier ACL roles, visitor whitelist mode, concurrent visitor cap, and anti-grief settings.
    /// </summary>
    /// <remarks>
    /// REQ: docs/design/lobby-meta.md#星球家園系統.
    /// Pre: homesteadId >= 1; ownerPlayerId non-whitespace; visitMode defined; maxConcurrentVisitors in 0..MaxAllowedVisitors.
    /// Post: maintains unique member entries (never duplicating ownerPlayerId) and bounded visitor caps.
    /// Side effects: mutation methods alter policy flags and member table.
    /// </remarks>
    public sealed class HomesteadAccessPolicy
    {
        /// <summary>Default concurrent visitor limit matching 4-player multiplayer room cap (1 owner + 3 visitors).</summary>
        /// <remarks>Pre: none. Post: constant 3. Side effects: none.</remarks>
        public const int DefaultMaxConcurrentVisitors = 3;

        /// <summary>Maximum configurable concurrent visitor cap for future dedicated server scaling.</summary>
        /// <remarks>Pre: none. Post: constant 16. Side effects: none.</remarks>
        public const int MaxAllowedVisitors = 16;

        /// <summary>Maximum ACL entries (CoBuilder + Visitor + Blocked) stored per Homestead planet.</summary>
        /// <remarks>Pre: none. Post: constant 128. Side effects: none.</remarks>
        public const int MaxAclMembers = 128;

        /// <summary>Default simulation tick validity window for a two-step demolish confirmation lock.</summary>
        /// <remarks>Pre: none. Post: constant 600 ticks. Side effects: none.</remarks>
        public const long DefaultDemolishConfirmationWindowTicks = 600L;

        private readonly List<HomesteadAccessMember> _members = new List<HomesteadAccessMember>();

        /// <summary>Persistent Homestead id (>= 1).</summary>
        /// <remarks>Pre: none. Post: >= 1. Side effects: none.</remarks>
        public int HomesteadId { get; }

        /// <summary>Stable player id of the Homestead owner.</summary>
        /// <remarks>Pre: none. Post: non-empty trimmed string. Side effects: none.</remarks>
        public string OwnerPlayerId { get; }

        /// <summary>Current visitor admission mode (OwnerOnly, WhitelistOnly, or OpenToRoom).</summary>
        /// <remarks>Pre: none. Post: defined HomesteadVisitMode. Side effects: none.</remarks>
        public HomesteadVisitMode VisitMode { get; private set; }

        /// <summary>Maximum concurrent non-owner visitors permitted on this Homestead (0..MaxAllowedVisitors).</summary>
        /// <remarks>Pre: none. Post: in 0..MaxAllowedVisitors. Side effects: none.</remarks>
        public int MaxConcurrentVisitors { get; private set; }

        /// <summary>When true, CoBuilders may perform demolition subject to anti-grief checks.</summary>
        /// <remarks>Pre: none. Post: boolean flag (false by default). Side effects: none.</remarks>
        public bool AllowCoBuilderDemolish { get; private set; }

        /// <summary>When true, CoBuilders with demolish permission may also demolish owner-placed items.</summary>
        /// <remarks>Pre: none. Post: boolean flag (false by default). Side effects: none.</remarks>
        public bool AllowCoBuilderDemolishOwnerItems { get; private set; }

        /// <summary>When true, CoBuilders must supply a valid two-step confirmation lock to demolish.</summary>
        /// <remarks>Pre: none. Post: boolean flag (true by default). Side effects: none.</remarks>
        public bool RequireDemolishConfirmationForCoBuilder { get; private set; }

        /// <summary>When true, completed architectural buildings cannot be demolished by CoBuilders.</summary>
        /// <remarks>Pre: none. Post: boolean flag (true by default). Side effects: none.</remarks>
        public bool ProtectCompletedBuildingsFromCoBuilder { get; private set; }

        /// <summary>When true, CoBuilders may harvest/claim homestead production outputs.</summary>
        /// <remarks>Pre: none. Post: boolean flag (false by default). Side effects: none.</remarks>
        public bool AllowCoBuilderHarvest { get; private set; }

        /// <summary>When true, CoBuilders may assign or recall stationed creatures.</summary>
        /// <remarks>Pre: none. Post: boolean flag (false by default). Side effects: none.</remarks>
        public bool AllowCoBuilderAssignCreature { get; private set; }

        /// <summary>Read-only list of explicit non-owner ACL member entries.</summary>
        /// <remarks>Pre: none. Post: non-null list with unique player ids. Side effects: none.</remarks>
        public IReadOnlyList<HomesteadAccessMember> Members => _members;

        /// <summary>Creates a Homestead access control policy.</summary>
        /// <remarks>
        /// Pre: homesteadId >= 1; ownerPlayerId non-whitespace; visitMode defined; maxConcurrentVisitors in 0..MaxAllowedVisitors.
        /// Post: properties initialized with safe anti-grief defaults.
        /// Side effects: none.
        /// </remarks>
        public HomesteadAccessPolicy(
            int homesteadId,
            string ownerPlayerId,
            HomesteadVisitMode visitMode = HomesteadVisitMode.OwnerOnly,
            int maxConcurrentVisitors = DefaultMaxConcurrentVisitors,
            bool allowCoBuilderDemolish = false,
            bool allowCoBuilderDemolishOwnerItems = false,
            bool requireDemolishConfirmationForCoBuilder = true,
            bool protectCompletedBuildingsFromCoBuilder = true,
            bool allowCoBuilderHarvest = false,
            bool allowCoBuilderAssignCreature = false)
        {
            Contract.Requires(homesteadId >= 1, "homesteadId must be >= 1");
            Contract.Requires(!string.IsNullOrWhiteSpace(ownerPlayerId), "ownerPlayerId must be non-empty");
            Contract.Requires(Enum.IsDefined(typeof(HomesteadVisitMode), visitMode), "visitMode must be defined");
            Contract.Requires(maxConcurrentVisitors >= 0 && maxConcurrentVisitors <= MaxAllowedVisitors,
                "maxConcurrentVisitors must be in 0..MaxAllowedVisitors");

            HomesteadId = homesteadId;
            OwnerPlayerId = ownerPlayerId.Trim();
            VisitMode = visitMode;
            MaxConcurrentVisitors = maxConcurrentVisitors;
            AllowCoBuilderDemolish = allowCoBuilderDemolish;
            AllowCoBuilderDemolishOwnerItems = allowCoBuilderDemolishOwnerItems;
            RequireDemolishConfirmationForCoBuilder = requireDemolishConfirmationForCoBuilder;
            ProtectCompletedBuildingsFromCoBuilder = protectCompletedBuildingsFromCoBuilder;
            AllowCoBuilderHarvest = allowCoBuilderHarvest;
            AllowCoBuilderAssignCreature = allowCoBuilderAssignCreature;
        }

        /// <summary>
        /// Creates the single-player backward-compatible default policy (OwnerOnly, 0 visitors, all anti-grief locks active).
        /// </summary>
        /// <remarks>
        /// Pre: homesteadId >= 1; ownerPlayerId non-whitespace.
        /// Post: returns policy in OwnerOnly mode with MaxConcurrentVisitors == 0 and empty member list.
        /// Side effects: allocates HomesteadAccessPolicy.
        /// </remarks>
        public static HomesteadAccessPolicy CreateSinglePlayerDefault(int homesteadId, string ownerPlayerId) =>
            new HomesteadAccessPolicy(
                homesteadId,
                ownerPlayerId,
                HomesteadVisitMode.OwnerOnly,
                maxConcurrentVisitors: 0,
                allowCoBuilderDemolish: false,
                allowCoBuilderDemolishOwnerItems: false,
                requireDemolishConfirmationForCoBuilder: true,
                protectCompletedBuildingsFromCoBuilder: true,
                allowCoBuilderHarvest: false,
                allowCoBuilderAssignCreature: false);

        /// <summary>Updates visitor admission mode and concurrent visitor cap (owner-only administration).</summary>
        /// <remarks>
        /// Pre: actorPlayerId equals OwnerPlayerId; visitMode defined; maxConcurrentVisitors in 0..MaxAllowedVisitors.
        /// Post: VisitMode and MaxConcurrentVisitors updated.
        /// Side effects: mutates policy state.
        /// </remarks>
        public void ConfigureVisitPolicy(
            string actorPlayerId,
            HomesteadVisitMode visitMode,
            int maxConcurrentVisitors)
        {
            RequireOwner(actorPlayerId);
            Contract.Requires(Enum.IsDefined(typeof(HomesteadVisitMode), visitMode), "visitMode must be defined");
            Contract.Requires(maxConcurrentVisitors >= 0 && maxConcurrentVisitors <= MaxAllowedVisitors,
                "maxConcurrentVisitors must be in 0..MaxAllowedVisitors");

            VisitMode = visitMode;
            MaxConcurrentVisitors = maxConcurrentVisitors;
        }

        /// <summary>Updates CoBuilder anti-grief and delegation permissions (owner-only administration).</summary>
        /// <remarks>
        /// Pre: actorPlayerId equals OwnerPlayerId.
        /// Post: all six CoBuilder permission flags match arguments.
        /// Side effects: mutates policy state.
        /// </remarks>
        public void ConfigureCoBuilderPermissions(
            string actorPlayerId,
            bool allowCoBuilderDemolish,
            bool allowCoBuilderDemolishOwnerItems,
            bool requireDemolishConfirmationForCoBuilder,
            bool protectCompletedBuildingsFromCoBuilder,
            bool allowCoBuilderHarvest,
            bool allowCoBuilderAssignCreature)
        {
            RequireOwner(actorPlayerId);

            AllowCoBuilderDemolish = allowCoBuilderDemolish;
            AllowCoBuilderDemolishOwnerItems = allowCoBuilderDemolishOwnerItems;
            RequireDemolishConfirmationForCoBuilder = requireDemolishConfirmationForCoBuilder;
            ProtectCompletedBuildingsFromCoBuilder = protectCompletedBuildingsFromCoBuilder;
            AllowCoBuilderHarvest = allowCoBuilderHarvest;
            AllowCoBuilderAssignCreature = allowCoBuilderAssignCreature;
        }

        /// <summary>Assigns or updates a non-owner player's ACL role (owner-only administration).</summary>
        /// <remarks>
        /// Pre: actorPlayerId equals OwnerPlayerId; targetPlayerId non-whitespace and != OwnerPlayerId;
        ///      role defined and != Owner; if adding new member, Members.Count &lt; MaxAclMembers.
        /// Post: targetPlayerId is mapped to role in Members.
        /// Side effects: mutates Members.
        /// </remarks>
        public void SetMemberRole(string actorPlayerId, string targetPlayerId, HomesteadAccessRole role)
        {
            RequireOwner(actorPlayerId);
            Contract.Requires(!string.IsNullOrWhiteSpace(targetPlayerId), "targetPlayerId must be non-empty");
            Contract.Requires(Enum.IsDefined(typeof(HomesteadAccessRole), role), "role must be defined");
            Contract.Requires(role != HomesteadAccessRole.Owner, "cannot assign Owner role via ACL member table");

            string trimmedTarget = targetPlayerId.Trim();
            Contract.Requires(!string.Equals(trimmedTarget, OwnerPlayerId, StringComparison.Ordinal),
                "cannot override OwnerPlayerId in ACL member table");

            for (int i = 0; i < _members.Count; i++)
            {
                if (string.Equals(_members[i].PlayerId, trimmedTarget, StringComparison.Ordinal))
                {
                    _members[i] = new HomesteadAccessMember(trimmedTarget, role);
                    return;
                }
            }

            Contract.Requires(_members.Count < MaxAclMembers, "ACL member capacity reached");
            _members.Add(new HomesteadAccessMember(trimmedTarget, role));
        }

        /// <summary>Removes <paramref name="targetPlayerId"/> from the explicit ACL member table (owner-only).</summary>
        /// <remarks>
        /// Pre: actorPlayerId equals OwnerPlayerId; targetPlayerId non-whitespace.
        /// Post: returns true iff targetPlayerId existed and was removed.
        /// Side effects: mutates Members.
        /// </remarks>
        public bool RemoveMember(string actorPlayerId, string targetPlayerId)
        {
            RequireOwner(actorPlayerId);
            Contract.Requires(!string.IsNullOrWhiteSpace(targetPlayerId), "targetPlayerId must be non-empty");

            string trimmedTarget = targetPlayerId.Trim();
            for (int i = 0; i < _members.Count; i++)
            {
                if (string.Equals(_members[i].PlayerId, trimmedTarget, StringComparison.Ordinal))
                {
                    _members.RemoveAt(i);
                    return true;
                }
            }

            return false;
        }

        /// <summary>Looks up an explicit ACL member role for <paramref name="playerId"/>.</summary>
        /// <remarks>
        /// Pre: playerId non-null.
        /// Post: returns true and sets role iff playerId is explicitly listed in Members.
        /// Side effects: none (pure query).
        /// </remarks>
        public bool TryGetExplicitMemberRole(string playerId, out HomesteadAccessRole role)
        {
            Contract.Requires(playerId != null, "playerId must not be null");
            string trimmed = playerId.Trim();
            for (int i = 0; i < _members.Count; i++)
            {
                if (string.Equals(_members[i].PlayerId, trimmed, StringComparison.Ordinal))
                {
                    role = _members[i].Role;
                    return true;
                }
            }

            role = HomesteadAccessRole.Blocked;
            return false;
        }

        /// <summary>Creates an independent deep copy of this access control policy.</summary>
        /// <remarks>Pre: none. Post: independent copy with identical flags and member entries. Side effects: allocates.</remarks>
        public HomesteadAccessPolicy Clone()
        {
            var copy = new HomesteadAccessPolicy(
                HomesteadId,
                OwnerPlayerId,
                VisitMode,
                MaxConcurrentVisitors,
                AllowCoBuilderDemolish,
                AllowCoBuilderDemolishOwnerItems,
                RequireDemolishConfirmationForCoBuilder,
                ProtectCompletedBuildingsFromCoBuilder,
                AllowCoBuilderHarvest,
                AllowCoBuilderAssignCreature);
            copy._members.AddRange(_members);
            return copy;
        }

        private void RequireOwner(string actorPlayerId)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(actorPlayerId), "actorPlayerId must be non-empty");
            Contract.Requires(string.Equals(actorPlayerId.Trim(), OwnerPlayerId, StringComparison.Ordinal),
                "only the Homestead owner may modify ACL policy");
        }
    }

    /// <summary>
    /// Pure deterministic rule engine evaluating multiplayer Homestead visit admission, four-tier ACL
    /// operation authorization, and anti-grief demolish protection with audit logging (P4-13).
    /// REQ: docs/design/lobby-meta.md#星球家園系統.
    /// </summary>
    /// <remarks>
    /// Pre: non-null policy and valid actor/operation inputs.
    /// Post: deterministic decisions without external state or engine dependencies.
    /// Side effects: EvaluateDemolish appends to auditLog only when a non-null auditLog is supplied.
    /// </remarks>
    public static class HomesteadAccessControlRules
    {
        /// <summary>Resolves the effective ACL role of <paramref name="actorPlayerId"/> under <paramref name="policy"/>.</summary>
        /// <remarks>
        /// Pre: policy != null; actorPlayerId non-whitespace.
        /// Post: returns Owner for policy.OwnerPlayerId; explicit member role if listed; Visitor in OpenToRoom mode;
        ///       Blocked otherwise (OwnerOnly or unlisted in WhitelistOnly).
        /// Side effects: none (pure).
        /// </remarks>
        public static HomesteadAccessRole ResolveEffectiveRole(
            HomesteadAccessPolicy policy,
            string actorPlayerId)
        {
            Contract.Requires(policy != null, "policy must not be null");
            Contract.Requires(!string.IsNullOrWhiteSpace(actorPlayerId), "actorPlayerId must be non-empty");

            string trimmed = actorPlayerId.Trim();
            if (string.Equals(trimmed, policy.OwnerPlayerId, StringComparison.Ordinal))
            {
                return HomesteadAccessRole.Owner;
            }

            if (policy.TryGetExplicitMemberRole(trimmed, out HomesteadAccessRole explicitRole))
            {
                return explicitRole;
            }

            if (policy.VisitMode == HomesteadVisitMode.OpenToRoom)
            {
                return HomesteadAccessRole.Visitor;
            }

            return HomesteadAccessRole.Blocked;
        }

        /// <summary>
        /// Evaluates whether <paramref name="actorPlayerId"/> may enter the Homestead planet given current active visitors.
        /// </summary>
        /// <remarks>
        /// Pre: policy != null; actorPlayerId non-whitespace; activeVisitorPlayerIds may be null (treated as empty).
        /// Post: Owner is always admitted; Blocked is always denied; OwnerOnly/WhitelistOnly/VisitorCapReached enforced;
        ///       an already-active whitelisted/open visitor re-entering does not double-count against the cap.
        /// Side effects: none (pure).
        /// </remarks>
        public static HomesteadAccessDecision EvaluateVisitAdmission(
            HomesteadAccessPolicy policy,
            string actorPlayerId,
            IReadOnlyList<string> activeVisitorPlayerIds)
        {
            Contract.Requires(policy != null, "policy must not be null");
            Contract.Requires(!string.IsNullOrWhiteSpace(actorPlayerId), "actorPlayerId must be non-empty");

            string trimmedActor = actorPlayerId.Trim();
            if (string.Equals(trimmedActor, policy.OwnerPlayerId, StringComparison.Ordinal))
            {
                return HomesteadAccessDecision.Allow(HomesteadAccessRole.Owner);
            }

            bool hasExplicit = policy.TryGetExplicitMemberRole(trimmedActor, out HomesteadAccessRole explicitRole);
            if (hasExplicit && explicitRole == HomesteadAccessRole.Blocked)
            {
                return HomesteadAccessDecision.Deny(HomesteadAccessRole.Blocked, HomesteadAccessDenyReason.PlayerBlocked);
            }

            if (policy.VisitMode == HomesteadVisitMode.OwnerOnly)
            {
                HomesteadAccessRole role = hasExplicit ? explicitRole : HomesteadAccessRole.Blocked;
                return HomesteadAccessDecision.Deny(role, HomesteadAccessDenyReason.OwnerOnlyMode);
            }

            if (policy.VisitMode == HomesteadVisitMode.WhitelistOnly && !hasExplicit)
            {
                return HomesteadAccessDecision.Deny(HomesteadAccessRole.Blocked, HomesteadAccessDenyReason.NotWhitelisted);
            }

            HomesteadAccessRole effectiveRole = hasExplicit ? explicitRole : HomesteadAccessRole.Visitor;

            int activeNonOwnerCount = 0;
            bool alreadyPresent = false;
            if (activeVisitorPlayerIds != null)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < activeVisitorPlayerIds.Count; i++)
                {
                    string raw = activeVisitorPlayerIds[i];
                    if (string.IsNullOrWhiteSpace(raw))
                    {
                        continue;
                    }

                    string id = raw.Trim();
                    if (string.Equals(id, policy.OwnerPlayerId, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (seen.Add(id))
                    {
                        activeNonOwnerCount++;
                        if (string.Equals(id, trimmedActor, StringComparison.Ordinal))
                        {
                            alreadyPresent = true;
                        }
                    }
                }
            }

            if (!alreadyPresent && activeNonOwnerCount >= policy.MaxConcurrentVisitors)
            {
                return HomesteadAccessDecision.Deny(effectiveRole, HomesteadAccessDenyReason.VisitorCapReached);
            }

            return HomesteadAccessDecision.Allow(effectiveRole);
        }

        /// <summary>
        /// Issues a deterministic tick-bounded two-step confirmation lock for demolishing a placed item.
        /// </summary>
        /// <remarks>
        /// Pre: placementId >= 1; actorPlayerId and targetCatalogId non-whitespace; currentTick >= 0; windowTicks >= 0.
        /// Post: returns confirmation valid on [currentTick, currentTick + windowTicks].
        /// Side effects: none (pure).
        /// </remarks>
        public static HomesteadDemolishConfirmation IssueDemolishConfirmation(
            int placementId,
            string actorPlayerId,
            string targetCatalogId,
            long currentTick,
            long windowTicks = HomesteadAccessPolicy.DefaultDemolishConfirmationWindowTicks)
        {
            Contract.Requires(placementId >= 1, "placementId must be >= 1");
            Contract.Requires(!string.IsNullOrWhiteSpace(actorPlayerId), "actorPlayerId must be non-empty");
            Contract.Requires(!string.IsNullOrWhiteSpace(targetCatalogId), "targetCatalogId must be non-empty");
            Contract.Requires(currentTick >= 0L, "currentTick must be >= 0");
            Contract.Requires(windowTicks >= 0L, "windowTicks must be >= 0");

            long expiresAt = currentTick > long.MaxValue - windowTicks
                ? long.MaxValue
                : currentTick + windowTicks;

            return new HomesteadDemolishConfirmation(
                placementId,
                actorPlayerId,
                targetCatalogId,
                currentTick,
                expiresAt);
        }

        /// <summary>
        /// Validates whether a supplied <see cref="HomesteadDemolishConfirmation"/> matches the actor, target, and tick window.
        /// </summary>
        /// <remarks>
        /// Pre: actorPlayerId non-whitespace; context valid.
        /// Post: returns None iff confirmation exists, matches actor/placement/catalog, and is active at context.CurrentTick.
        /// Side effects: none (pure).
        /// </remarks>
        public static HomesteadAccessDenyReason VerifyDemolishConfirmation(
            string actorPlayerId,
            HomesteadDemolishContext context)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(actorPlayerId), "actorPlayerId must be non-empty");
            Contract.Requires(context.PlacementId >= 1, "context must be initialized");

            if (!context.HasConfirmation)
            {
                return HomesteadAccessDenyReason.DemolishConfirmationRequired;
            }

            HomesteadDemolishConfirmation conf = context.Confirmation;
            if (conf.PlacementId != context.PlacementId ||
                !string.Equals(conf.ActorPlayerId, actorPlayerId.Trim(), StringComparison.Ordinal) ||
                !string.Equals(conf.TargetCatalogId, context.CatalogId, StringComparison.Ordinal))
            {
                return HomesteadAccessDenyReason.DemolishConfirmationRequired;
            }

            if (context.CurrentTick < conf.IssuedAtTick || context.CurrentTick > conf.ExpiresAtTick)
            {
                return HomesteadAccessDenyReason.DemolishConfirmationExpired;
            }

            return HomesteadAccessDenyReason.None;
        }

        /// <summary>
        /// Evaluates whether <paramref name="actorPlayerId"/> is authorized to perform <paramref name="operation"/>
        /// on the Homestead governed by <paramref name="policy"/>.
        /// </summary>
        /// <remarks>
        /// Pre: policy != null; actorPlayerId non-whitespace; operation defined.
        /// Post: enforces visit-mode gating, 4-tier role matrix, CoBuilder delegation toggles, and anti-grief demolish rules;
        ///       for Demolish, callers should provide demolishContext (if omitted, non-owner demolish is denied as InvalidRequest).
        /// Side effects: appends to auditLog iff operation == Demolish, demolishContext.HasValue, and auditLog != null.
        /// </remarks>
        public static HomesteadAccessDecision EvaluateOperation(
            HomesteadAccessPolicy policy,
            string actorPlayerId,
            HomesteadOperation operation,
            HomesteadDemolishContext? demolishContext = null,
            HomesteadDemolishAuditLog auditLog = null)
        {
            Contract.Requires(policy != null, "policy must not be null");
            Contract.Requires(!string.IsNullOrWhiteSpace(actorPlayerId), "actorPlayerId must be non-empty");
            Contract.Requires(Enum.IsDefined(typeof(HomesteadOperation), operation), "operation must be defined");

            if (operation == HomesteadOperation.Demolish)
            {
                if (!demolishContext.HasValue)
                {
                    HomesteadAccessRole roleNoCtx = ResolveEffectiveRole(policy, actorPlayerId);
                    if (roleNoCtx == HomesteadAccessRole.Owner)
                    {
                        return HomesteadAccessDecision.Allow(HomesteadAccessRole.Owner);
                    }
                    return HomesteadAccessDecision.Deny(roleNoCtx, HomesteadAccessDenyReason.InvalidRequest);
                }

                return EvaluateDemolish(policy, actorPlayerId, demolishContext.Value, auditLog);
            }

            HomesteadAccessDecision gate = EvaluateMemberAccessGate(policy, actorPlayerId);
            if (!gate.Allowed)
            {
                return gate;
            }

            HomesteadAccessRole role = gate.EffectiveRole;
            if (role == HomesteadAccessRole.Owner)
            {
                return HomesteadAccessDecision.Allow(HomesteadAccessRole.Owner);
            }

            switch (operation)
            {
                case HomesteadOperation.Interact:
                    return role == HomesteadAccessRole.Visitor || role == HomesteadAccessRole.CoBuilder
                        ? HomesteadAccessDecision.Allow(role)
                        : HomesteadAccessDecision.Deny(role, HomesteadAccessDenyReason.InsufficientRole);

                case HomesteadOperation.Place:
                case HomesteadOperation.Move:
                    return role == HomesteadAccessRole.CoBuilder
                        ? HomesteadAccessDecision.Allow(role)
                        : HomesteadAccessDecision.Deny(role, HomesteadAccessDenyReason.InsufficientRole);

                case HomesteadOperation.Harvest:
                    if (role != HomesteadAccessRole.CoBuilder)
                    {
                        return HomesteadAccessDecision.Deny(role, HomesteadAccessDenyReason.InsufficientRole);
                    }
                    return policy.AllowCoBuilderHarvest
                        ? HomesteadAccessDecision.Allow(role)
                        : HomesteadAccessDecision.Deny(role, HomesteadAccessDenyReason.CoBuilderHarvestDisabled);

                case HomesteadOperation.AssignCreature:
                    if (role != HomesteadAccessRole.CoBuilder)
                    {
                        return HomesteadAccessDecision.Deny(role, HomesteadAccessDenyReason.InsufficientRole);
                    }
                    return policy.AllowCoBuilderAssignCreature
                        ? HomesteadAccessDecision.Allow(role)
                        : HomesteadAccessDecision.Deny(role, HomesteadAccessDenyReason.CoBuilderAssignCreatureDisabled);

                default:
                    return HomesteadAccessDecision.Deny(role, HomesteadAccessDenyReason.InvalidRequest);
            }
        }

        /// <summary>
        /// Evaluates a Demolition attempt with full anti-grief protection (explicit CoBuilder grant, owner-structure
        /// protection, completed-building protection, two-step confirmation lock) and optional audit logging.
        /// </summary>
        /// <remarks>
        /// Pre: policy != null; actorPlayerId non-whitespace; context initialized (PlacementId >= 1).
        /// Post: returns deterministic decision; when auditLog != null, records every evaluated demolish attempt.
        /// Side effects: appends one entry to auditLog if auditLog != null.
        /// </remarks>
        public static HomesteadAccessDecision EvaluateDemolish(
            HomesteadAccessPolicy policy,
            string actorPlayerId,
            HomesteadDemolishContext context,
            HomesteadDemolishAuditLog auditLog = null)
        {
            Contract.Requires(policy != null, "policy must not be null");
            Contract.Requires(!string.IsNullOrWhiteSpace(actorPlayerId), "actorPlayerId must be non-empty");
            Contract.Requires(context.PlacementId >= 1, "context must be initialized");

            string trimmedActor = actorPlayerId.Trim();
            HomesteadAccessDenyReason confirmCheck = VerifyDemolishConfirmation(trimmedActor, context);
            bool confirmationValid = confirmCheck == HomesteadAccessDenyReason.None;

            HomesteadAccessDecision decision = EvaluateDemolishCore(policy, trimmedActor, context, confirmCheck);
            if (auditLog != null)
            {
                auditLog.Record(policy.HomesteadId, trimmedActor, context, decision, confirmationValid);
            }

            return decision;
        }

        private static HomesteadAccessDecision EvaluateDemolishCore(
            HomesteadAccessPolicy policy,
            string trimmedActor,
            HomesteadDemolishContext context,
            HomesteadAccessDenyReason confirmCheck)
        {
            HomesteadAccessDecision gate = EvaluateMemberAccessGate(policy, trimmedActor);
            if (!gate.Allowed)
            {
                return gate;
            }

            HomesteadAccessRole role = gate.EffectiveRole;
            if (role == HomesteadAccessRole.Owner)
            {
                return HomesteadAccessDecision.Allow(HomesteadAccessRole.Owner);
            }

            if (role != HomesteadAccessRole.CoBuilder)
            {
                return HomesteadAccessDecision.Deny(role, HomesteadAccessDenyReason.InsufficientRole);
            }

            if (!policy.AllowCoBuilderDemolish)
            {
                return HomesteadAccessDecision.Deny(role, HomesteadAccessDenyReason.CoBuilderDemolishDisabled);
            }

            if (policy.ProtectCompletedBuildingsFromCoBuilder && context.IsCompletedBuilding)
            {
                return HomesteadAccessDecision.Deny(role, HomesteadAccessDenyReason.ProtectedCompletedBuilding);
            }

            string effectiveItemOwner = string.IsNullOrEmpty(context.ItemOwnerPlayerId)
                ? policy.OwnerPlayerId
                : context.ItemOwnerPlayerId;
            bool actorOwnsItem = string.Equals(effectiveItemOwner, trimmedActor, StringComparison.Ordinal);
            if (!actorOwnsItem && !policy.AllowCoBuilderDemolishOwnerItems)
            {
                return HomesteadAccessDecision.Deny(role, HomesteadAccessDenyReason.CannotDemolishOwnerStructure);
            }

            if (policy.RequireDemolishConfirmationForCoBuilder && confirmCheck != HomesteadAccessDenyReason.None)
            {
                return HomesteadAccessDecision.Deny(role, confirmCheck);
            }

            return HomesteadAccessDecision.Allow(role);
        }

        private static HomesteadAccessDecision EvaluateMemberAccessGate(
            HomesteadAccessPolicy policy,
            string actorPlayerId)
        {
            string trimmedActor = actorPlayerId.Trim();
            if (string.Equals(trimmedActor, policy.OwnerPlayerId, StringComparison.Ordinal))
            {
                return HomesteadAccessDecision.Allow(HomesteadAccessRole.Owner);
            }

            bool hasExplicit = policy.TryGetExplicitMemberRole(trimmedActor, out HomesteadAccessRole explicitRole);
            if (hasExplicit && explicitRole == HomesteadAccessRole.Blocked)
            {
                return HomesteadAccessDecision.Deny(HomesteadAccessRole.Blocked, HomesteadAccessDenyReason.PlayerBlocked);
            }

            if (policy.VisitMode == HomesteadVisitMode.OwnerOnly)
            {
                HomesteadAccessRole role = hasExplicit ? explicitRole : HomesteadAccessRole.Blocked;
                return HomesteadAccessDecision.Deny(role, HomesteadAccessDenyReason.OwnerOnlyMode);
            }

            if (policy.VisitMode == HomesteadVisitMode.WhitelistOnly && !hasExplicit)
            {
                return HomesteadAccessDecision.Deny(HomesteadAccessRole.Blocked, HomesteadAccessDenyReason.NotWhitelisted);
            }

            HomesteadAccessRole resolved = hasExplicit ? explicitRole : HomesteadAccessRole.Visitor;
            return HomesteadAccessDecision.Allow(resolved);
        }
    }
}
