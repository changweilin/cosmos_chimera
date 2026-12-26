using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.WorldGen
{
    /// <summary>Phase of a deterministic room hazard or mechanical cycle driven by authoritative simulation time (ms).</summary>
    public enum Wave2CyclePhase
    {
        /// <summary>Dormant safe phase between cycles.</summary>
        Idle = 0,

        /// <summary>Advance warning telegraph showing location, direction, and timing.</summary>
        Telegraph = 1,

        /// <summary>Active mechanical, beam, or wall-shift trigger phase.</summary>
        Trigger = 2,

        /// <summary>Cooldown or reset phase returning to a safe state.</summary>
        Recover = 3,
    }

    /// <summary>Node classification inside the Tower (P3-57) conductive network graph.</summary>
    public enum TowerNodeKind
    {
        /// <summary>Lightning rod or internal capacitor bank energizing connected conductors.</summary>
        PowerSource = 0,

        /// <summary>Metal bridge, grate, or conductive rail.</summary>
        Conductor = 1,

        /// <summary>Conductive standing water puddle expanding discharge area.</summary>
        WaterPool = 2,

        /// <summary>Insulated ceramic platform that never conducts and always remains safe.</summary>
        InsulatedPlatform = 3,

        /// <summary>Ground switch that diverts current from its connected component when closed.</summary>
        GroundSwitch = 4,

        /// <summary>BOSS shield relay that overloads when energized without ground diversion.</summary>
        BossShieldRelay = 5,
    }

    /// <summary>Illumination intensity emitted by the player or device inside the Labyrinth (P3-59).</summary>
    public enum LabyrinthLightLevel
    {
        /// <summary>No active light source; zero self-reveal radius.</summary>
        Off = 0,

        /// <summary>Short dim pulse revealing immediate hazards with minimal exposure.</summary>
        Dim = 1,

        /// <summary>Strong light revealing distant traps while exposing position to enemies.</summary>
        Strong = 2,
    }

    /// <summary>Source category of sound or ground vibration events inside the Labyrinth (P3-59).</summary>
    public enum LabyrinthNoiseKind
    {
        /// <summary>Silent or stationary state.</summary>
        Silent = 0,

        /// <summary>Running footsteps creating moderate vibration detection radius.</summary>
        Run = 1,

        /// <summary>Heavy attack or impact creating large vibration detection radius.</summary>
        HeavyAttack = 2,

        /// <summary>Mimic decoy sound that lures enemies without confirming player footprints.</summary>
        MimicDecoy = 3,
    }

    /// <summary>Cardinal direction on the Temple (P3-60) 2D optical grid.</summary>
    public enum CardinalDirection
    {
        /// <summary>Positive Y direction (0, +1).</summary>
        North = 0,

        /// <summary>Positive X direction (+1, 0).</summary>
        East = 1,

        /// <summary>Negative Y direction (0, -1).</summary>
        South = 2,

        /// <summary>Negative X direction (-1, 0).</summary>
        West = 3,
    }

    /// <summary>Mirror diagonal orientation on the Temple (P3-60) optical grid.</summary>
    public enum MirrorOrientation
    {
        /// <summary>Slash mirror (/): N&lt;-&gt;E, S&lt;-&gt;W.</summary>
        Slash = 0,

        /// <summary>Backslash mirror (\): N&lt;-&gt;W, S&lt;-&gt;E.</summary>
        Backslash = 1,
    }

    /// <summary>Optical cell classification for the Temple (P3-60) beam tracer.</summary>
    public enum TempleCellKind
    {
        /// <summary>Open floor tile allowing beams to pass straight through.</summary>
        Empty = 0,

        /// <summary>Immovable solid wall or column blocking beams and casting shadows.</summary>
        SolidPillar = 1,

        /// <summary>Movable stone pillar that can be repositioned to alter shadows.</summary>
        MovablePillar = 2,

        /// <summary>Rotatable mirror reflecting incoming beams along a 90-degree angle.</summary>
        Mirror = 3,

        /// <summary>Focusing lens amplifying beam intensity without altering direction.</summary>
        Lens = 4,

        /// <summary>BOSS charge receiver absorbing focused or raw beam energy.</summary>
        BossChargeReceiver = 5,
    }

    // -------------------------------------------------------------------------
    // P3-57: Tower — conductive network graph & ground/insulation recompute
    // -------------------------------------------------------------------------

    /// <summary>Single node in the Tower (P3-57) conductive circuit graph.</summary>
    /// <remarks>
    /// Pre: nodeId &gt;= 0 and kind defined.
    /// Post: immutable descriptor representing conductivity role and switch closure.
    /// Side effects: none.
    /// </remarks>
    public readonly struct TowerCircuitNode
    {
        /// <summary>Creates a Tower circuit node descriptor.</summary>
        /// <remarks>
        /// Pre: nodeId &gt;= 0; kind is defined.
        /// Post: all properties initialized verbatim.
        /// Side effects: none.
        /// </remarks>
        public TowerCircuitNode(int nodeId, TowerNodeKind kind, bool isClosed = true)
        {
            if (nodeId < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(nodeId), "nodeId must be non-negative.");
            }

            if (!Enum.IsDefined(typeof(TowerNodeKind), kind))
            {
                throw new ArgumentOutOfRangeException(nameof(kind), "kind must be defined.");
            }

            NodeId = nodeId;
            Kind = kind;
            IsClosed = isClosed;
        }

        /// <summary>Unique node index within the Tower circuit graph.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int NodeId { get; }

        /// <summary>Conductive, ground, insulation, power, or relay role of this node.</summary>
        /// <remarks>Pre: none. Post: defined value. Side effects: none.</remarks>
        public TowerNodeKind Kind { get; }

        /// <summary>Whether the node participates in conduction (used primarily for ground switches and bridges).</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsClosed { get; }
    }

    /// <summary>Undirected link connecting two nodes in the Tower (P3-57) circuit graph.</summary>
    /// <remarks>
    /// Pre: fromNode &gt;= 0 and toNode &gt;= 0.
    /// Post: immutable edge descriptor.
    /// Side effects: none.
    /// </remarks>
    public readonly struct TowerCircuitEdge
    {
        /// <summary>Creates a Tower circuit edge.</summary>
        /// <remarks>
        /// Pre: fromNode &gt;= 0 and toNode &gt;= 0.
        /// Post: edge endpoints and closed flag populated verbatim.
        /// Side effects: none.
        /// </remarks>
        public TowerCircuitEdge(int fromNode, int toNode, bool isClosed = true)
        {
            if (fromNode < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(fromNode), "fromNode must be non-negative.");
            }

            if (toNode < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(toNode), "toNode must be non-negative.");
            }

            FromNode = fromNode;
            ToNode = toNode;
            IsClosed = isClosed;
        }

        /// <summary>First endpoint node id.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int FromNode { get; }

        /// <summary>Second endpoint node id.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int ToNode { get; }

        /// <summary>True if current can flow across this link.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsClosed { get; }
    }

    /// <summary>Computed snapshot of the Tower (P3-57) conductive network after a recompute pass.</summary>
    /// <remarks>
    /// Pre: created by <see cref="TowerCircuitStateMachine.Recompute"/>.
    /// Post: immutable read-only sets; insulated platforms never appear in energized or hazard sets.
    /// Side effects: none.
    /// </remarks>
    public sealed class TowerCircuitSnapshot
    {
        private readonly HashSet<int> _energized;
        private readonly HashSet<int> _grounded;
        private readonly HashSet<int> _hazardous;

        /// <summary>Creates a circuit snapshot from computed node sets.</summary>
        /// <remarks>
        /// Pre: sets must not be null.
        /// Post: defensive copies stored for immutability.
        /// Side effects: none.
        /// </remarks>
        public TowerCircuitSnapshot(
            IEnumerable<int> energizedNodes,
            IEnumerable<int> groundedNodes,
            IEnumerable<int> hazardousNodes,
            bool isBossShieldOverloaded,
            bool allowsSkyLightning,
            int recomputeCount)
        {
            _energized = new HashSet<int>(energizedNodes ?? Array.Empty<int>());
            _grounded = new HashSet<int>(groundedNodes ?? Array.Empty<int>());
            _hazardous = new HashSet<int>(hazardousNodes ?? Array.Empty<int>());
            IsBossShieldOverloaded = isBossShieldOverloaded;
            AllowsSkyLightning = allowsSkyLightning;
            RecomputeCount = recomputeCount;
        }

        /// <summary>All nodes reachable from an active power source along closed conductive paths.</summary>
        /// <remarks>Pre: none. Post: read-only collection. Side effects: none.</remarks>
        public IReadOnlyCollection<int> EnergizedNodes => _energized;

        /// <summary>All energized nodes diverted to ground through a closed ground switch.</summary>
        /// <remarks>Pre: none. Post: read-only collection. Side effects: none.</remarks>
        public IReadOnlyCollection<int> GroundedNodes => _grounded;

        /// <summary>Energized nodes that are NOT diverted to ground (active electrical hazard zones).</summary>
        /// <remarks>Pre: none. Post: read-only collection; never contains insulated platforms. Side effects: none.</remarks>
        public IReadOnlyCollection<int> HazardousNodes => _hazardous;

        /// <summary>True when at least one BossShieldRelay node is energized and ungrounded.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsBossShieldOverloaded { get; }

        /// <summary>True only for non-enclosed outdoor lightning rod zones; false in enclosed indoor rooms.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool AllowsSkyLightning { get; }

        /// <summary>Total number of recompute passes performed on this state machine.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public int RecomputeCount { get; }

        /// <summary>Returns true if the specified node is currently an active ungrounded electrical hazard.</summary>
        /// <remarks>Pre: none. Post: deterministic lookup. Side effects: none.</remarks>
        public bool IsNodeHazardous(int nodeId) => _hazardous.Contains(nodeId);

        /// <summary>Returns true if the specified node is currently diverted to ground.</summary>
        /// <remarks>Pre: none. Post: deterministic lookup. Side effects: none.</remarks>
        public bool IsNodeGrounded(int nodeId) => _grounded.Contains(nodeId);
    }

    /// <summary>Deterministic state machine for Tower (P3-57) conductive network, grounding, and insulation recomputation.</summary>
    /// <remarks>
    /// Pre: initialized with a node list, edge list, and indoor enclosure flag.
    /// Post: recomputes energized, grounded, and hazardous components deterministically on any switch or bridge change.
    /// Side effects: updates internal switch state and recompute counter.
    /// </remarks>
    public sealed class TowerCircuitStateMachine
    {
        private readonly Dictionary<int, TowerCircuitNode> _nodes = new Dictionary<int, TowerCircuitNode>();
        private readonly List<TowerCircuitEdge> _edges = new List<TowerCircuitEdge>();
        private readonly bool _isEnclosedIndoor;
        private int _recomputeCount;

        /// <summary>Rejects stale discharge warnings after a change to wiring, water or grounding.</summary>
        /// <remarks>Pre: none. Post: only the latest warning from this circuit may discharge. Side effects: none.</remarks>
        public bool CanDischarge(TowerCircuitSnapshot warning, int nodeId) =>
            warning != null && ReferenceEquals(warning, _warning) && warning.IsNodeHazardous(nodeId);

        private TowerCircuitSnapshot _warning;

        /// <summary>Initializes the Tower conductive circuit state machine.</summary>
        /// <remarks>
        /// Pre: nodes and edges must not be null.
        /// Post: internal graph populated; call <see cref="Recompute"/> to obtain initial snapshot.
        /// Side effects: copies nodes and edges into internal storage.
        /// </remarks>
        public TowerCircuitStateMachine(
            IReadOnlyList<TowerCircuitNode> nodes,
            IReadOnlyList<TowerCircuitEdge> edges,
            bool isEnclosedIndoor = true)
        {
            if (nodes == null)
            {
                throw new ArgumentNullException(nameof(nodes));
            }

            if (edges == null)
            {
                throw new ArgumentNullException(nameof(edges));
            }

            for (int i = 0; i < nodes.Count; i++)
            {
                _nodes[nodes[i].NodeId] = nodes[i];
            }

            for (int i = 0; i < edges.Count; i++)
            {
                _edges.Add(edges[i]);
            }

            _isEnclosedIndoor = isEnclosedIndoor;
        }

        /// <summary>Updates the open/closed state of a node (e.g., ground switch or conductive bridge node) and recomputes.</summary>
        /// <remarks>
        /// Pre: nodeId must exist in the circuit graph.
        /// Post: node state updated and updated <see cref="TowerCircuitSnapshot"/> returned.
        /// Side effects: mutates node state and increments recompute counter.
        /// </remarks>
        public TowerCircuitSnapshot SetNodeClosed(int nodeId, bool isClosed)
        {
            if (!_nodes.TryGetValue(nodeId, out TowerCircuitNode existing))
            {
                throw new ArgumentOutOfRangeException(nameof(nodeId), $"Node {nodeId} does not exist.");
            }

            _nodes[nodeId] = new TowerCircuitNode(existing.NodeId, existing.Kind, isClosed);
            return Recompute();
        }

        /// <summary>Updates the open/closed state of an edge and recomputes the circuit graph.</summary>
        /// <remarks>
        /// Pre: edgeIndex must be in [0, edgeCount).
        /// Post: edge state updated and updated <see cref="TowerCircuitSnapshot"/> returned.
        /// Side effects: mutates edge state and increments recompute counter.
        /// </remarks>
        public TowerCircuitSnapshot SetEdgeClosed(int edgeIndex, bool isClosed)
        {
            if (edgeIndex < 0 || edgeIndex >= _edges.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(edgeIndex), "edgeIndex out of range.");
            }

            TowerCircuitEdge existing = _edges[edgeIndex];
            _edges[edgeIndex] = new TowerCircuitEdge(existing.FromNode, existing.ToNode, isClosed);
            return Recompute();
        }

        /// <summary>Recomputes energized, grounded, and hazardous components via deterministic BFS.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: insulated platforms are never energized or hazardous; closed ground switches divert entire connected component.
        /// Side effects: increments internal recompute counter.
        /// </remarks>
        public TowerCircuitSnapshot Recompute()
        {
            _recomputeCount++;
            var adj = new Dictionary<int, List<int>>(_nodes.Count);
            foreach (int id in _nodes.Keys)
            {
                adj[id] = new List<int>();
            }

            for (int i = 0; i < _edges.Count; i++)
            {
                TowerCircuitEdge edge = _edges[i];
                if (!edge.IsClosed)
                {
                    continue;
                }

                if (!_nodes.TryGetValue(edge.FromNode, out TowerCircuitNode a) ||
                    !_nodes.TryGetValue(edge.ToNode, out TowerCircuitNode b))
                {
                    continue;
                }

                if (!IsConductiveNode(a) || !IsConductiveNode(b))
                {
                    continue;
                }

                adj[edge.FromNode].Add(edge.ToNode);
                adj[edge.ToNode].Add(edge.FromNode);
            }

            var energized = new HashSet<int>();
            var grounded = new HashSet<int>();
            var hazardous = new HashSet<int>();
            var visited = new HashSet<int>();
            bool bossOverloaded = false;

            // Explore each connected component deterministically in ascending node id order.
            var sortedIds = new List<int>(_nodes.Keys);
            sortedIds.Sort();

            for (int s = 0; s < sortedIds.Count; s++)
            {
                int seedId = sortedIds[s];
                if (visited.Contains(seedId))
                {
                    continue;
                }

                TowerCircuitNode seedNode = _nodes[seedId];
                if (!IsConductiveNode(seedNode))
                {
                    visited.Add(seedId);
                    continue;
                }

                var component = new List<int>();
                var queue = new Queue<int>();
                queue.Enqueue(seedId);
                visited.Add(seedId);
                bool hasSource = false;
                bool hasGround = false;

                while (queue.Count > 0)
                {
                    int cur = queue.Dequeue();
                    component.Add(cur);
                    TowerCircuitNode curNode = _nodes[cur];
                    if (curNode.Kind == TowerNodeKind.PowerSource && curNode.IsClosed)
                    {
                        hasSource = true;
                    }
                    else if (curNode.Kind == TowerNodeKind.GroundSwitch && curNode.IsClosed)
                    {
                        hasGround = true;
                    }

                    List<int> neighbors = adj[cur];
                    for (int i = 0; i < neighbors.Count; i++)
                    {
                        int next = neighbors[i];
                        if (visited.Add(next))
                        {
                            queue.Enqueue(next);
                        }
                    }
                }

                if (!hasSource)
                {
                    continue;
                }

                for (int i = 0; i < component.Count; i++)
                {
                    int id = component[i];
                    energized.Add(id);
                    if (hasGround)
                    {
                        grounded.Add(id);
                    }
                    else
                    {
                        hazardous.Add(id);
                        if (_nodes[id].Kind == TowerNodeKind.BossShieldRelay)
                        {
                            bossOverloaded = true;
                        }
                    }
                }
            }

            return _warning = new TowerCircuitSnapshot(
                energized,
                grounded,
                hazardous,
                bossOverloaded,
                allowsSkyLightning: !_isEnclosedIndoor,
                _recomputeCount);
        }

        private static bool IsConductiveNode(TowerCircuitNode node)
        {
            if (node.Kind == TowerNodeKind.InsulatedPlatform)
            {
                return false;
            }

            return node.IsClosed;
        }
    }

    // -------------------------------------------------------------------------
    // P3-58: Laboratory — press / conveyor / magnet / conductive-liquid / manual exit
    // -------------------------------------------------------------------------

    /// <summary>Evaluation outcome for a single liquid tile in the Laboratory (P3-58).</summary>
    /// <remarks>Pre: returned by <see cref="LaboratoryStateMachine.EvaluateLiquidTile"/>. Post: immutable. Side effects: none.</remarks>
    public readonly struct LabLiquidTileResult
    {
        /// <summary>Creates a liquid tile evaluation result.</summary>
        /// <remarks>Pre: none. Post: boolean flags stored verbatim. Side effects: none.</remarks>
        public LabLiquidTileResult(bool isSlippery, bool isElectrified)
        {
            IsSlippery = isSlippery;
            IsElectrified = isElectrified;
        }

        /// <summary>True when coolant liquid creates low-friction slippery movement.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsSlippery { get; }

        /// <summary>True only when powered on, liquid is conductive, and adjacent to an energized grid.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsElectrified { get; }
    }

    /// <summary>Deterministic state machine for Laboratory (P3-58) machinery, magnetism, conductive liquids, and manual exit.</summary>
    /// <remarks>
    /// Pre: cycle durations must be positive (pressCycleMs &gt; 0).
    /// Post: power-off halts presses/conveyors/lights/electric doors while preserving manual exit access.
    /// Side effects: updates power state and simulation timestamp.
    /// </remarks>
    public sealed class LaboratoryStateMachine
    {
        private readonly int _idleMs;
        private readonly int _telegraphMs;
        private readonly int _triggerMs;
        private readonly int _recoverMs;
        private readonly long _totalCycleMs;
        private long _restartMs;
        private readonly int _nominalConveyorDmPerSec;
        private readonly int _nominalMagnetPullMmPerSec;

        /// <summary>Initializes the Laboratory state machine.</summary>
        /// <remarks>
        /// Pre: phase durations &gt;= 0 and total duration &gt;= 1 ms.
        /// Post: starts powered on with emergency manual exit open.
        /// Side effects: none.
        /// </remarks>
        public LaboratoryStateMachine(
            int idleMs = 2000,
            int telegraphMs = 1000,
            int triggerMs = 800,
            int recoverMs = 1200,
            int nominalConveyorDmPerSec = 35,
            int nominalMagnetPullMmPerSec = 4500)
        {
            if (idleMs < 0 || telegraphMs < 0 || triggerMs < 0 || recoverMs < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(idleMs), "Phase durations must be non-negative.");
            }

            long total = (long)idleMs + telegraphMs + triggerMs + recoverMs;
            if (total < 1L)
            {
                throw new ArgumentOutOfRangeException(nameof(idleMs), "Total press cycle duration must be >= 1 ms.");
            }

            _idleMs = idleMs;
            _telegraphMs = telegraphMs;
            _triggerMs = triggerMs;
            _recoverMs = recoverMs;
            _totalCycleMs = total;
            _nominalConveyorDmPerSec = nominalConveyorDmPerSec;
            _nominalMagnetPullMmPerSec = nominalMagnetPullMmPerSec;
            PowerOn = true;
            EmergencyManualExitOpen = true;
        }

        /// <summary>Whether main laboratory power is currently active.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool PowerOn { get; private set; }

        /// <summary>Whether overhead room lighting is active (tracks main power).</summary>
        /// <remarks>Pre: none. Post: equals <see cref="PowerOn"/>. Side effects: none.</remarks>
        public bool LightsOn => PowerOn;

        /// <summary>Whether powered electric doors are operational (tracks main power).</summary>
        /// <remarks>Pre: none. Post: equals <see cref="PowerOn"/>. Side effects: none.</remarks>
        public bool ElectricDoorsPowered => PowerOn;

        /// <summary>Whether conveyor belts are actively moving (tracks main power).</summary>
        /// <remarks>Pre: none. Post: equals <see cref="PowerOn"/>. Side effects: none.</remarks>
        public bool ConveyorActive => PowerOn;

        /// <summary>Whether the emergency manual exit remains passable (always true, even when powered off).</summary>
        /// <remarks>Pre: none. Post: always true. Side effects: none.</remarks>
        public bool EmergencyManualExitOpen { get; }

        /// <summary>Current conveyor belt push speed in decimeters per second (0 when powered off).</summary>
        /// <remarks>Pre: none. Post: 0 when powered off. Side effects: none.</remarks>
        public int ActiveConveyorSpeedDmPerSec => PowerOn ? _nominalConveyorDmPerSec : 0;

        /// <summary>Switches laboratory main power on or off.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: machinery/lights/electric doors update immediately; <see cref="EmergencyManualExitOpen"/> remains true.
        /// Side effects: mutates <see cref="PowerOn"/>.
        /// </remarks>
        public void SetPower(bool powerOn)
        {
            PowerOn = powerOn;
        }

        /// <summary>Restores a stopped production line from the start of its warning cycle.</summary>
        /// <remarks>Pre: nonnegative time. Post: already running lines keep their phase. Side effects: restores power.</remarks>
        public void Restart(long nowMs)
        {
            Contract.Requires(nowMs >= 0, "negative time");
            if (PowerOn) return;
            _restartMs = nowMs;
            SetPower(true);
        }

        /// <summary>Evaluates the deterministic press phase at <paramref name="simTimeMs"/>.</summary>
        /// <remarks>
        /// Pre: simTimeMs &gt;= 0.
        /// Post: returns Idle whenever powered off; otherwise maps modular cycle time to Idle/Telegraph/Trigger/Recover.
        /// Side effects: none.
        /// </remarks>
        public Wave2CyclePhase EvaluatePressPhase(long simTimeMs)
        {
            if (simTimeMs < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(simTimeMs), "simTimeMs must be non-negative.");
            }

            if (!PowerOn)
            {
                return Wave2CyclePhase.Idle;
            }

            int t = (int)(Math.Max(0L, simTimeMs - _restartMs) % _totalCycleMs);
            if (t < _idleMs)
            {
                return Wave2CyclePhase.Idle;
            }

            t -= _idleMs;
            if (t < _telegraphMs)
            {
                return Wave2CyclePhase.Telegraph;
            }

            t -= _telegraphMs;
            if (t < _triggerMs)
            {
                return Wave2CyclePhase.Trigger;
            }

            return Wave2CyclePhase.Recover;
        }

        /// <summary>Computes magnetic crane pull speed in mm/s; only ferromagnetic debris is attracted while powered on.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns 0 if powered off or target is non-ferromagnetic.
        /// Side effects: none.
        /// </remarks>
        public int EvaluateMagneticPullMmPerSec(bool isFerromagnetic)
        {
            if (!PowerOn || !isFerromagnetic)
            {
                return 0;
            }

            return _nominalMagnetPullMmPerSec;
        }

        /// <summary>Evaluates slippery and electrification properties of a laboratory floor liquid tile.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: coolant is slippery regardless of power; electrification requires PowerOn, conductive liquid, and energized adjacency.
        /// Side effects: none.
        /// </remarks>
        public LabLiquidTileResult EvaluateLiquidTile(bool isCoolant, bool isConductive, bool adjacentToEnergizedGrid)
        {
            return new LabLiquidTileResult(
                isSlippery: isCoolant,
                isElectrified: PowerOn && isConductive && adjacentToEnergizedGrid);
        }
    }

    // -------------------------------------------------------------------------
    // P3-59: Labyrinth — light / sound radius sensing & wall-shift schedule
    // -------------------------------------------------------------------------

    /// <summary>Light and trap visibility evaluation for Labyrinth (P3-59).</summary>
    /// <remarks>Pre: returned by <see cref="LabyrinthStateMachine.EvaluateLightExposure"/>. Post: immutable. Side effects: none.</remarks>
    public readonly struct LabyrinthLightResult
    {
        /// <summary>Creates a light exposure result.</summary>
        /// <remarks>Pre: radii &gt;= 0. Post: fields initialized verbatim. Side effects: none.</remarks>
        public LabyrinthLightResult(int trapRevealRadiusM, int enemyDetectionRadiusM, bool revealsPosition)
        {
            TrapRevealRadiusM = trapRevealRadiusM;
            EnemyDetectionRadiusM = enemyDetectionRadiusM;
            RevealsPosition = revealsPosition;
        }

        /// <summary>Radius in meters within which traps and floor markings become visible.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int TrapRevealRadiusM { get; }

        /// <summary>Radius in meters within which enemies spot the player's light.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int EnemyDetectionRadiusM { get; }

        /// <summary>True when active lighting exposes the player's position.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool RevealsPosition { get; }
    }

    /// <summary>Sound and vibration sensing evaluation for Labyrinth (P3-59).</summary>
    /// <remarks>Pre: returned by <see cref="LabyrinthStateMachine.EvaluateNoiseEvent"/>. Post: immutable. Side effects: none.</remarks>
    public readonly struct LabyrinthNoiseResult
    {
        /// <summary>Creates a sound/vibration sensing result.</summary>
        /// <remarks>Pre: radius &gt;= 0. Post: fields initialized verbatim. Side effects: none.</remarks>
        public LabyrinthNoiseResult(int sensingRadiusM, bool isMisleadingDecoy, bool hasDirectionalVisualCue)
        {
            SensingRadiusM = sensingRadiusM;
            IsMisleadingDecoy = isMisleadingDecoy;
            HasDirectionalVisualCue = hasDirectionalVisualCue;
        }

        /// <summary>Vibration/sound sensing radius in meters.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int SensingRadiusM { get; }

        /// <summary>True for mimic decoy sounds that can be cross-checked against footprints/vibration.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsMisleadingDecoy { get; }

        /// <summary>True so players can complete the labyrinth with audio muted.</summary>
        /// <remarks>Pre: none. Post: always true for nonzero noise events. Side effects: none.</remarks>
        public bool HasDirectionalVisualCue { get; }
    }

    /// <summary>Scheduled mechanical wall-shift snapshot for Labyrinth (P3-59).</summary>
    /// <remarks>Pre: returned by <see cref="LabyrinthStateMachine.EvaluateWallShift"/>. Post: immutable. Side effects: none.</remarks>
    public readonly struct LabyrinthWallShiftState
    {
        /// <summary>Creates a wall-shift state snapshot.</summary>
        /// <remarks>Pre: phase defined; activeConfigIndex in [0, 1]. Post: fields initialized verbatim. Side effects: none.</remarks>
        public LabyrinthWallShiftState(Wave2CyclePhase phase, int activeConfigIndex, int msUntilNextPhase, bool alwaysPreservesPassableRoute)
        {
            Phase = phase;
            ActiveConfigIndex = activeConfigIndex;
            MsUntilNextPhase = msUntilNextPhase;
            AlwaysPreservesPassableRoute = alwaysPreservesPassableRoute;
        }

        /// <summary>Current phase of the wall-shift cycle (Idle, Telegraph, Trigger, Recover).</summary>
        /// <remarks>Pre: none. Post: defined value. Side effects: none.</remarks>
        public Wave2CyclePhase Phase { get; }

        /// <summary>Active gate configuration index (alternates between 0 and 1 per cycle).</summary>
        /// <remarks>Pre: none. Post: 0 or 1. Side effects: none.</remarks>
        public int ActiveConfigIndex { get; }

        /// <summary>Milliseconds remaining until the next phase transition.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int MsUntilNextPhase { get; }

        /// <summary>True confirming the wall shift keeps a passable exit/retreat route open.</summary>
        /// <remarks>Pre: none. Post: always true by design. Side effects: none.</remarks>
        public bool AlwaysPreservesPassableRoute { get; }
    }

    /// <summary>Deterministic state machine for Labyrinth (P3-59) light/sound sensing and mechanical wall-shift schedule.</summary>
    /// <remarks>
    /// Pre: cycle durations non-negative with total &gt;= 1 ms.
    /// Post: stateless deterministic evaluation given authoritative simulation time (ms).
    /// Side effects: none.
    /// </remarks>
    public sealed class LabyrinthStateMachine
    {
        private readonly int _idleMs;
        private readonly int _telegraphMs;
        private readonly int _triggerMs;
        private readonly int _recoverMs;
        private readonly long _totalCycleMs;

        /// <summary>Initializes the Labyrinth sensing and wall-shift schedule state machine.</summary>
        /// <remarks>
        /// Pre: all phase durations &gt;= 0 and sum &gt;= 1 ms.
        /// Post: deterministic wall-shift timetable configured.
        /// Side effects: none.
        /// </remarks>
        public LabyrinthStateMachine(int idleMs = 8000, int telegraphMs = 2000, int triggerMs = 1500, int recoverMs = 500)
        {
            if (idleMs < 0 || telegraphMs < 0 || triggerMs < 0 || recoverMs < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(idleMs), "Phase durations must be non-negative.");
            }

            long total = (long)idleMs + telegraphMs + triggerMs + recoverMs;
            if (total < 1L)
            {
                throw new ArgumentOutOfRangeException(nameof(idleMs), "Total wall-shift cycle must be >= 1 ms.");
            }

            _idleMs = idleMs;
            _telegraphMs = telegraphMs;
            _triggerMs = triggerMs;
            _recoverMs = recoverMs;
            _totalCycleMs = total;
        }

        /// <summary>Evaluates trap visibility and enemy detection trade-off for the given light level.</summary>
        /// <remarks>
        /// Pre: lightLevel is defined.
        /// Post: strong light maximizes both trap visibility and enemy detection radius.
        /// Side effects: none.
        /// </remarks>
        public LabyrinthLightResult EvaluateLightExposure(LabyrinthLightLevel lightLevel)
        {
            switch (lightLevel)
            {
                case LabyrinthLightLevel.Off:
                    return new LabyrinthLightResult(0, 0, revealsPosition: false);
                case LabyrinthLightLevel.Dim:
                    return new LabyrinthLightResult(5, 6, revealsPosition: true);
                case LabyrinthLightLevel.Strong:
                    return new LabyrinthLightResult(12, 14, revealsPosition: true);
                default:
                    throw new ArgumentOutOfRangeException(nameof(lightLevel), "lightLevel must be defined.");
            }
        }

        /// <summary>Evaluates vibration/sound sensing radius and decoy flags for a noise event.</summary>
        /// <remarks>
        /// Pre: noiseKind is defined.
        /// Post: returns directional visual cue flag for all nonzero noise kinds.
        /// Side effects: none.
        /// </remarks>
        public LabyrinthNoiseResult EvaluateNoiseEvent(LabyrinthNoiseKind noiseKind)
        {
            switch (noiseKind)
            {
                case LabyrinthNoiseKind.Silent:
                    return new LabyrinthNoiseResult(0, isMisleadingDecoy: false, hasDirectionalVisualCue: false);
                case LabyrinthNoiseKind.Run:
                    return new LabyrinthNoiseResult(10, isMisleadingDecoy: false, hasDirectionalVisualCue: true);
                case LabyrinthNoiseKind.HeavyAttack:
                    return new LabyrinthNoiseResult(16, isMisleadingDecoy: false, hasDirectionalVisualCue: true);
                case LabyrinthNoiseKind.MimicDecoy:
                    return new LabyrinthNoiseResult(12, isMisleadingDecoy: true, hasDirectionalVisualCue: true);
                default:
                    throw new ArgumentOutOfRangeException(nameof(noiseKind), "noiseKind must be defined.");
            }
        }

        /// <summary>Evaluates the deterministic mechanical wall-shift schedule at <paramref name="simTimeMs"/>.</summary>
        /// <remarks>
        /// Pre: simTimeMs &gt;= 0.
        /// Post: alternates gate configuration cleanly per cycle while preserving a passable route.
        /// Side effects: none.
        /// </remarks>
        public LabyrinthWallShiftState EvaluateWallShift(long simTimeMs)
        {
            if (simTimeMs < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(simTimeMs), "simTimeMs must be non-negative.");
            }

            long cycleIndex = simTimeMs / _totalCycleMs;
            int offset = (int)(simTimeMs % _totalCycleMs);
            int configIndex = (int)(cycleIndex & 1L);

            if (offset < _idleMs)
            {
                return new LabyrinthWallShiftState(Wave2CyclePhase.Idle, configIndex, _idleMs - offset, true);
            }

            offset -= _idleMs;
            if (offset < _telegraphMs)
            {
                return new LabyrinthWallShiftState(Wave2CyclePhase.Telegraph, configIndex, _telegraphMs - offset, true);
            }

            offset -= _telegraphMs;
            int switchedConfig = configIndex ^ 1;
            if (offset < _triggerMs)
            {
                return new LabyrinthWallShiftState(Wave2CyclePhase.Trigger, switchedConfig, _triggerMs - offset, true);
            }

            offset -= _triggerMs;
            return new LabyrinthWallShiftState(Wave2CyclePhase.Recover, switchedConfig, _recoverMs - offset, true);
        }
    }

    // -------------------------------------------------------------------------
    // P3-60: Temple — beam trace / occlusion / mirror-turn / residual heat
    // -------------------------------------------------------------------------

    /// <summary>Single grid cell in the Temple (P3-60) optical puzzle/combat arena.</summary>
    /// <remarks>Pre: kind and mirror orientation defined. Post: immutable. Side effects: none.</remarks>
    public readonly struct TempleGridCell
    {
        /// <summary>Creates a Temple optical grid cell.</summary>
        /// <remarks>Pre: kind and mirrorOrientation defined. Post: fields populated verbatim. Side effects: none.</remarks>
        public TempleGridCell(TempleCellKind kind, MirrorOrientation mirrorOrientation = MirrorOrientation.Slash)
        {
            if (!Enum.IsDefined(typeof(TempleCellKind), kind))
            {
                throw new ArgumentOutOfRangeException(nameof(kind), "kind must be defined.");
            }

            if (!Enum.IsDefined(typeof(MirrorOrientation), mirrorOrientation))
            {
                throw new ArgumentOutOfRangeException(nameof(mirrorOrientation), "mirrorOrientation must be defined.");
            }

            Kind = kind;
            MirrorOrientation = mirrorOrientation;
        }

        /// <summary>Optical behavior of the cell.</summary>
        /// <remarks>Pre: none. Post: defined value. Side effects: none.</remarks>
        public TempleCellKind Kind { get; }

        /// <summary>Mirror diagonal orientation when <see cref="Kind"/> is Mirror.</summary>
        /// <remarks>Pre: none. Post: defined value. Side effects: none.</remarks>
        public MirrorOrientation MirrorOrientation { get; }
    }

    /// <summary>Integer 2D coordinate on the Temple optical grid.</summary>
    /// <remarks>Pre: none. Post: value-equatable immutable coordinate. Side effects: none.</remarks>
    public readonly struct GridCoord : IEquatable<GridCoord>
    {
        /// <summary>Creates a 2D integer grid coordinate.</summary>
        /// <remarks>Pre: none. Post: X and Y initialized verbatim. Side effects: none.</remarks>
        public GridCoord(int x, int y)
        {
            X = x;
            Y = y;
        }

        /// <summary>Horizontal column index.</summary>
        /// <remarks>Pre: none. Post: integer coordinate. Side effects: none.</remarks>
        public int X { get; }

        /// <summary>Vertical row index.</summary>
        /// <remarks>Pre: none. Post: integer coordinate. Side effects: none.</remarks>
        public int Y { get; }

        /// <summary>Checks structural equality against another <see cref="GridCoord"/>.</summary>
        /// <remarks>Pre: none. Post: true iff X and Y match. Side effects: none.</remarks>
        public bool Equals(GridCoord other) => X == other.X && Y == other.Y;

        /// <summary>Checks structural equality against an arbitrary object.</summary>
        /// <remarks>Pre: none. Post: true iff other is a matching <see cref="GridCoord"/>. Side effects: none.</remarks>
        public override bool Equals(object obj) => obj is GridCoord other && Equals(other);

        /// <summary>Computes a deterministic hash code for dictionary lookups.</summary>
        /// <remarks>Pre: none. Post: stable integer hash. Side effects: none.</remarks>
        public override int GetHashCode() => unchecked((X * 397) ^ Y);
    }

    /// <summary>Result of tracing a Temple (P3-60) beam across mirrors, lenses, pillars, and receivers.</summary>
    /// <remarks>Pre: returned by <see cref="TempleBeamStateMachine.TraceBeam"/>. Post: immutable. Side effects: none.</remarks>
    public sealed class TempleBeamTraceResult
    {
        private readonly GridCoord[] _litTiles;

        /// <summary>Creates a beam trace result snapshot.</summary>
        /// <remarks>Pre: litTiles may be null or empty. Post: defensive copy stored. Side effects: none.</remarks>
        public TempleBeamTraceResult(
            IReadOnlyList<GridCoord> litTiles,
            bool isFocused,
            bool reachedBossReceiver,
            bool blockedByPillar)
        {
            if (litTiles == null || litTiles.Count == 0)
            {
                _litTiles = Array.Empty<GridCoord>();
            }
            else
            {
                _litTiles = new GridCoord[litTiles.Count];
                for (int i = 0; i < litTiles.Count; i++)
                {
                    _litTiles[i] = litTiles[i];
                }
            }

            IsFocused = isFocused;
            ReachedBossReceiver = reachedBossReceiver;
            BlockedByPillar = blockedByPillar;
        }

        /// <summary>Ordered grid coordinates traversed by the active beam.</summary>
        /// <remarks>Pre: none. Post: non-null read-only list. Side effects: none.</remarks>
        public IReadOnlyList<GridCoord> LitTiles => _litTiles;

        /// <summary>True if the beam passed through at least one focusing lens.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsFocused { get; }

        /// <summary>True if the beam reached a BossChargeReceiver cell.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool ReachedBossReceiver { get; }

        /// <summary>True if the beam terminated by colliding with a solid or movable pillar.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool BlockedByPillar { get; }
    }

    /// <summary>Deterministic state machine for Temple (P3-60) beam tracing, occlusion, mirror-turn telegraph, and residual heat.</summary>
    /// <remarks>
    /// Pre: width &gt; 0 and height &gt; 0; residualHeatDurationMs &gt;= 0.
    /// Post: pure integer grid simulation with linear residual heat decay.
    /// Side effects: updates cell layouts, power state, and residual heat expiry timestamps.
    /// </remarks>
    public sealed class TempleBeamStateMachine
    {
        private readonly int _width;
        private readonly int _height;
        private readonly TempleGridCell[,] _cells;
        private readonly Dictionary<GridCoord, long> _residualHeatExpiryMs = new Dictionary<GridCoord, long>();
        private readonly int _residualHeatDurationMs;

        /// <summary>Initializes the Temple optical grid state machine.</summary>
        /// <remarks>
        /// Pre: width &gt;= 1, height &gt;= 1, residualHeatDurationMs &gt;= 0.
        /// Post: empty grid initialized with power enabled.
        /// Side effects: allocates internal grid array.
        /// </remarks>
        public TempleBeamStateMachine(int width, int height, int residualHeatDurationMs = 3000)
        {
            if (width < 1 || height < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(width), "Grid dimensions must be positive.");
            }

            if (residualHeatDurationMs < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(residualHeatDurationMs), "residualHeatDurationMs must be non-negative.");
            }

            _width = width;
            _height = height;
            _cells = new TempleGridCell[width, height];
            _residualHeatDurationMs = residualHeatDurationMs;
            HasPowerSource = true;
        }

        /// <summary>Whether stellar collection or internal energy is currently supplying the beam.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool HasPowerSource { get; private set; }

        /// <summary>Enables or disables the temple optical power source.</summary>
        /// <remarks>Pre: none. Post: when false, traced beams emit zero lit tiles. Side effects: mutates <see cref="HasPowerSource"/>.</remarks>
        public void SetPowerSource(bool enabled)
        {
            HasPowerSource = enabled;
        }

        /// <summary>Sets the cell type and optional mirror orientation at <paramref name="coord"/>.</summary>
        /// <remarks>
        /// Pre: coord must lie within [0, width) x [0, height).
        /// Post: cell updated deterministically.
        /// Side effects: mutates grid cell.
        /// </remarks>
        public void SetCell(GridCoord coord, TempleGridCell cell)
        {
            if (coord.X < 0 || coord.X >= _width || coord.Y < 0 || coord.Y >= _height)
            {
                throw new ArgumentOutOfRangeException(nameof(coord), "Coordinate out of grid bounds.");
            }

            _cells[coord.X, coord.Y] = cell;
        }

        /// <summary>Moves a movable pillar to an empty cell without overwriting mirrors or receivers.</summary>
        /// <remarks>Pre: none. Post: invalid moves return false and leave both cells intact. Side effects: updates the grid on success.</remarks>
        public bool TryMovePillar(GridCoord from, GridCoord to)
        {
            if ((uint)from.X >= _width || (uint)from.Y >= _height || (uint)to.X >= _width || (uint)to.Y >= _height ||
                _cells[from.X, from.Y].Kind != TempleCellKind.MovablePillar || _cells[to.X, to.Y].Kind != TempleCellKind.Empty)
                return false;
            _cells[to.X, to.Y] = _cells[from.X, from.Y];
            _cells[from.X, from.Y] = default;
            return true;
        }

        /// <summary>Toggles a mirror cell between Slash (/) and Backslash (\) orientation.</summary>
        /// <remarks>
        /// Pre: coord must be in bounds and refer to a Mirror cell.
        /// Post: mirror orientation flipped deterministically.
        /// Side effects: mutates grid cell.
        /// </remarks>
        public MirrorOrientation TurnMirror(GridCoord coord)
        {
            if (coord.X < 0 || coord.X >= _width || coord.Y < 0 || coord.Y >= _height)
            {
                throw new ArgumentOutOfRangeException(nameof(coord), "Coordinate out of grid bounds.");
            }

            TempleGridCell existing = _cells[coord.X, coord.Y];
            if (existing.Kind != TempleCellKind.Mirror)
            {
                throw new InvalidOperationException("Target cell is not a Mirror.");
            }

            MirrorOrientation next = existing.MirrorOrientation == MirrorOrientation.Slash
                ? MirrorOrientation.Backslash
                : MirrorOrientation.Slash;
            _cells[coord.X, coord.Y] = new TempleGridCell(TempleCellKind.Mirror, next);
            return next;
        }

        /// <summary>Traces a beam from <paramref name="origin"/> in <paramref name="direction"/>, updating residual heat timestamps.</summary>
        /// <remarks>
        /// Pre: direction defined; simTimeMs &gt;= 0; maxSteps &gt;= 1.
        /// Post: returns lit tiles, lens focus state, pillar occlusion, and receiver contact; stamps residual heat when focused.
        /// Side effects: updates <c>_residualHeatExpiryMs</c>.
        /// </remarks>
        public TempleBeamTraceResult TraceBeam(
            GridCoord origin,
            CardinalDirection direction,
            long simTimeMs,
            int maxSteps = 64) => Trace(origin, direction, simTimeMs, maxSteps, true);

        /// <summary>Projects a visible warning without charging the floor.</summary>
        /// <remarks>Pre: valid direction and positive step cap. Post: same path as firing. Side effects: none.</remarks>
        public TempleBeamTraceResult PreviewBeam(GridCoord origin, CardinalDirection direction, int maxSteps = 64)
        {
            Contract.Requires(Enum.IsDefined(typeof(CardinalDirection), direction) && maxSteps > 0, "invalid beam");
            return Trace(origin, direction, 0, maxSteps, false);
        }

        private TempleBeamTraceResult Trace(GridCoord origin, CardinalDirection direction, long simTimeMs, int maxSteps, bool fire)
        {
            if (!Enum.IsDefined(typeof(CardinalDirection), direction))
            {
                throw new ArgumentOutOfRangeException(nameof(direction), "direction must be defined.");
            }

            if (simTimeMs < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(simTimeMs), "simTimeMs must be non-negative.");
            }

            if (maxSteps < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(maxSteps), "maxSteps must be >= 1.");
            }

            if (!HasPowerSource)
            {
                return new TempleBeamTraceResult(Array.Empty<GridCoord>(), false, false, false);
            }

            var lit = new List<GridCoord>();
            var visitedStates = new HashSet<long>();
            int x = origin.X;
            int y = origin.Y;
            CardinalDirection curDir = direction;
            bool isFocused = false;
            bool hitReceiver = false;
            bool blocked = false;

            for (int step = 0; step < maxSteps; step++)
            {
                if (x < 0 || x >= _width || y < 0 || y >= _height)
                {
                    break;
                }

                long stateKey = (((long)x << 20) | ((long)y << 4) | (long)curDir);
                if (!visitedStates.Add(stateKey))
                {
                    break;
                }

                TempleGridCell cell = _cells[x, y];
                if (cell.Kind == TempleCellKind.SolidPillar || cell.Kind == TempleCellKind.MovablePillar)
                {
                    blocked = true;
                    break;
                }

                var coord = new GridCoord(x, y);
                lit.Add(coord);

                if (cell.Kind == TempleCellKind.Lens)
                {
                    isFocused = true;
                }
                else if (cell.Kind == TempleCellKind.Mirror)
                {
                    curDir = Reflect(curDir, cell.MirrorOrientation);
                }
                else if (cell.Kind == TempleCellKind.BossChargeReceiver)
                {
                    hitReceiver = true;
                }

                if (fire && isFocused && _residualHeatDurationMs > 0)
                {
                    _residualHeatExpiryMs[coord] = simTimeMs + _residualHeatDurationMs;
                }

                if (hitReceiver)
                {
                    break;
                }

                StepCoord(ref x, ref y, curDir);
            }

            return new TempleBeamTraceResult(lit, isFocused, hitReceiver, blocked);
        }

        /// <summary>Returns remaining residual heat intensity in permille (0..1000) at <paramref name="coord"/>.</summary>
        /// <remarks>
        /// Pre: simTimeMs &gt;= 0.
        /// Post: returns 0 once expired; linearly decays from 1000 to 0 over residualHeatDurationMs.
        /// Side effects: none.
        /// </remarks>
        public int GetResidualHeatPermille(GridCoord coord, long simTimeMs)
        {
            if (simTimeMs < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(simTimeMs), "simTimeMs must be non-negative.");
            }

            if (_residualHeatDurationMs <= 0 || !_residualHeatExpiryMs.TryGetValue(coord, out long expiryMs))
            {
                return 0;
            }

            long remaining = expiryMs - simTimeMs;
            if (remaining <= 0)
            {
                return 0;
            }

            if (remaining >= _residualHeatDurationMs)
            {
                return 1000;
            }

            return (int)(remaining * 1000L / _residualHeatDurationMs);
        }

        private static CardinalDirection Reflect(CardinalDirection incoming, MirrorOrientation orientation)
        {
            if (orientation == MirrorOrientation.Slash)
            {
                switch (incoming)
                {
                    case CardinalDirection.North: return CardinalDirection.East;
                    case CardinalDirection.East: return CardinalDirection.North;
                    case CardinalDirection.South: return CardinalDirection.West;
                    case CardinalDirection.West: return CardinalDirection.South;
                    default: return incoming;
                }
            }

            switch (incoming)
            {
                case CardinalDirection.North: return CardinalDirection.West;
                case CardinalDirection.West: return CardinalDirection.North;
                case CardinalDirection.South: return CardinalDirection.East;
                case CardinalDirection.East: return CardinalDirection.South;
                default: return incoming;
            }
        }

        private static void StepCoord(ref int x, ref int y, CardinalDirection dir)
        {
            switch (dir)
            {
                case CardinalDirection.North: y++; break;
                case CardinalDirection.East: x++; break;
                case CardinalDirection.South: y--; break;
                case CardinalDirection.West: x--; break;
            }
        }
    }

    // -------------------------------------------------------------------------
    // P3-61: Space — rotating apparent gravity, pressure-loss decay, vacuum rules
    // -------------------------------------------------------------------------

    /// <summary>Snapshot of Space (P3-61) atmosphere, pressure-loss thrust, and vacuum hazard gating.</summary>
    /// <remarks>Pre: returned by <see cref="SpaceEnvironmentStateMachine.GetSnapshot"/>. Post: immutable. Side effects: none.</remarks>
    public readonly struct SpaceEnvironmentSnapshot
    {
        /// <summary>Creates a Space environment state snapshot.</summary>
        /// <remarks>Pre: pressure values in [0, 1000]. Post: fields initialized verbatim. Side effects: none.</remarks>
        public SpaceEnvironmentSnapshot(
            int cabinPressurePermille,
            int externalPressurePermille,
            int outwardThrustPermille,
            bool isVacuum,
            bool allowsTornado,
            bool allowsRain,
            bool allowsAirSound,
            bool usesStructuralVibrationCue,
            bool hasRecoveryAnchorPoint)
        {
            CabinPressurePermille = cabinPressurePermille;
            ExternalPressurePermille = externalPressurePermille;
            OutwardThrustPermille = outwardThrustPermille;
            IsVacuum = isVacuum;
            AllowsTornado = allowsTornado;
            AllowsRain = allowsRain;
            AllowsAirSound = allowsAirSound;
            UsesStructuralVibrationCue = usesStructuralVibrationCue;
            HasRecoveryAnchorPoint = hasRecoveryAnchorPoint;
        }

        /// <summary>Current interior cabin pressure in permille (0 vacuum .. 1000 standard).</summary>
        /// <remarks>Pre: none. Post: in [0, 1000]. Side effects: none.</remarks>
        public int CabinPressurePermille { get; }

        /// <summary>Ambient exterior pressure in permille (0 for orbital vacuum).</summary>
        /// <remarks>Pre: none. Post: in [0, 1000]. Side effects: none.</remarks>
        public int ExternalPressurePermille { get; }

        /// <summary>Active depressurization thrust in permille (nonzero only while breached with positive pressure differential).</summary>
        /// <remarks>Pre: none. Post: in [0, 1000]. Side effects: none.</remarks>
        public int OutwardThrustPermille { get; }

        /// <summary>True when effective local pressure is zero (vacuum).</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsVacuum { get; }

        /// <summary>True only when non-vacuum atmosphere exists (false in vacuum).</summary>
        /// <remarks>Pre: none. Post: false when IsVacuum is true. Side effects: none.</remarks>
        public bool AllowsTornado { get; }

        /// <summary>True only when non-vacuum atmosphere exists (false in vacuum).</summary>
        /// <remarks>Pre: none. Post: false when IsVacuum is true. Side effects: none.</remarks>
        public bool AllowsRain { get; }

        /// <summary>True only when non-vacuum atmosphere exists (false in vacuum).</summary>
        /// <remarks>Pre: none. Post: false when IsVacuum is true. Side effects: none.</remarks>
        public bool AllowsAirSound { get; }

        /// <summary>True in vacuum where feedback switches to instruments and structural vibration.</summary>
        /// <remarks>Pre: none. Post: equals IsVacuum. Side effects: none.</remarks>
        public bool UsesStructuralVibrationCue { get; }

        /// <summary>True guaranteeing a fixed grab/recovery route remains available after control damage.</summary>
        /// <remarks>Pre: none. Post: always true. Side effects: none.</remarks>
        public bool HasRecoveryAnchorPoint { get; }
    }

    /// <summary>Deterministic state machine for Space (P3-61) rotating apparent gravity, pressure-loss decay, and vacuum constraints.</summary>
    /// <remarks>
    /// Pre: initial pressures in [0, 1000]; decayRatePermillePerSec &gt;= 0.
    /// Post: integer-only physics calculations with deterministic pressure equalization and vacuum weather gating.
    /// Side effects: updates cabin pressure and breach state on step calls.
    /// </remarks>
    public sealed class SpaceEnvironmentStateMachine
    {
        private readonly int _externalPressurePermille;
        private readonly int _decayRatePermillePerSec;
        private int _cabinPressurePermille;
        private bool _hasHullBreach;
        private long _decayRemainder;

        /// <summary>Initializes the Space environment state machine.</summary>
        /// <remarks>
        /// Pre: cabin/external pressures in [0, 1000]; decayRatePermillePerSec &gt;= 0.
        /// Post: starts sealed unless <paramref name="hasHullBreach"/> is true.
        /// Side effects: none.
        /// </remarks>
        public SpaceEnvironmentStateMachine(
            int initialCabinPressurePermille = 1000,
            int externalPressurePermille = 0,
            int decayRatePermillePerSec = 200,
            bool hasHullBreach = false)
        {
            if (initialCabinPressurePermille < 0 || initialCabinPressurePermille > 1000)
            {
                throw new ArgumentOutOfRangeException(nameof(initialCabinPressurePermille), "Must be in [0, 1000].");
            }

            if (externalPressurePermille < 0 || externalPressurePermille > 1000)
            {
                throw new ArgumentOutOfRangeException(nameof(externalPressurePermille), "Must be in [0, 1000].");
            }

            if (decayRatePermillePerSec < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(decayRatePermillePerSec), "Must be non-negative.");
            }

            _cabinPressurePermille = initialCabinPressurePermille;
            _externalPressurePermille = externalPressurePermille;
            _decayRatePermillePerSec = decayRatePermillePerSec;
            _hasHullBreach = hasHullBreach;
        }

        /// <summary>Computes rotating-module apparent centripetal gravity in mm/s² using exact integer math (<c>ω² * r</c>).</summary>
        /// <remarks>
        /// Pre: angularVelocityMilliRadPerSec &gt;= 0; radiusFromAxisCm &gt;= 0.
        /// Post: returns integer mm/s² (e.g. 1000 mrad/s at 1000 cm returns 10000 mm/s² = 10 m/s²).
        /// Side effects: none.
        /// </remarks>
        public static long ComputeApparentGravityMmPerSec2(int angularVelocityMilliRadPerSec, int radiusFromAxisCm)
        {
            if (angularVelocityMilliRadPerSec < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(angularVelocityMilliRadPerSec), "Must be non-negative.");
            }

            if (radiusFromAxisCm < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(radiusFromAxisCm), "Must be non-negative.");
            }

            long w = angularVelocityMilliRadPerSec;
            return (w * w * radiusFromAxisCm) / 100000L;
        }

        /// <summary>Combines free-flight velocity with a signed impulse in mm/s. A grapple stops drift relative to the anchor.</summary>
        /// <remarks>Pre: none. Post: components saturate instead of reversing direction on overflow. Side effects: none.</remarks>
        public static IntVec3 ApplyOrbitalImpulse(IntVec3 velocity, IntVec3 impulse, bool attached)
        {
            if (attached) return IntVec3.Zero;
            return new IntVec3(Add(velocity.X, impulse.X), Add(velocity.Y, impulse.Y), Add(velocity.Z, impulse.Z));

            static int Add(int a, int b) => (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, (long)a + b));
        }

        /// <summary>Opens or seals a hull breach causing pressure loss when a pressure differential exists.</summary>
        /// <remarks>Pre: none. Post: updates breach flag. Side effects: mutates <c>_hasHullBreach</c>.</remarks>
        public void SetHullBreach(bool isBreached)
        {
            _hasHullBreach = isBreached;
            if (!isBreached)
            {
                _decayRemainder = 0L;
            }
        }

        /// <summary>Advances cabin pressure decay deterministically by <paramref name="deltaMs"/> milliseconds.</summary>
        /// <remarks>
        /// Pre: deltaMs &gt;= 0.
        /// Post: cabin pressure decreases only while breached and strictly above external pressure; never drops below external pressure.
        /// Side effects: mutates <c>_cabinPressurePermille</c>.
        /// </remarks>
        public SpaceEnvironmentSnapshot StepPressureLoss(long deltaMs)
        {
            if (deltaMs < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(deltaMs), "deltaMs must be non-negative.");
            }

            if (_hasHullBreach && _cabinPressurePermille > _externalPressurePermille && _decayRatePermillePerSec > 0 && deltaMs > 0L)
            {
                long maxDrop = _cabinPressurePermille - _externalPressurePermille;
                long maxNumerator = maxDrop * 1000L;
                long added = deltaMs > (maxNumerator / _decayRatePermillePerSec) + 1L
                    ? maxNumerator
                    : deltaMs * _decayRatePermillePerSec;
                long totalNum = _decayRemainder + added;
                long drop = totalNum / 1000L;
                _decayRemainder = totalNum % 1000L;
                if (drop > 0L)
                {
                    long next = _cabinPressurePermille - drop;
                    if (next <= _externalPressurePermille)
                    {
                        _cabinPressurePermille = _externalPressurePermille;
                        _decayRemainder = 0L;
                    }
                    else
                    {
                        _cabinPressurePermille = (int)next;
                    }
                }
            }

            return GetSnapshot();
        }

        /// <summary>Returns the current Space environment snapshot including vacuum gating and depressurization thrust.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: vacuum disables tornado, rain, and airborne sound while enabling structural vibration cues.
        /// Side effects: none.
        /// </remarks>
        public SpaceEnvironmentSnapshot GetSnapshot()
        {
            int deltaP = _cabinPressurePermille - _externalPressurePermille;
            int thrust = (_hasHullBreach && deltaP > 0) ? deltaP : 0;
            bool isVacuum = _cabinPressurePermille == 0;
            bool hasAtmosphere = !isVacuum;

            return new SpaceEnvironmentSnapshot(
                cabinPressurePermille: _cabinPressurePermille,
                externalPressurePermille: _externalPressurePermille,
                outwardThrustPermille: thrust,
                isVacuum: isVacuum,
                allowsTornado: hasAtmosphere,
                allowsRain: hasAtmosphere,
                allowsAirSound: hasAtmosphere,
                usesStructuralVibrationCue: isVacuum,
                hasRecoveryAnchorPoint: true);
        }
    }
}
