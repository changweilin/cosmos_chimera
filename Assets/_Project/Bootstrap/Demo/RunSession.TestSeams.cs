#if UNITY_EDITOR || UNITY_INCLUDE_TESTS || COSMI_PERF
using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.GameData;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.Player;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class RunSession
    {
        // Values only: even casting a snapshot collection back to its array cannot reach run-owned objects.
        internal readonly struct UnitSnapshot
        {
            internal readonly int Id;
            internal readonly string CreatureId;
            internal readonly EncounterSide Side;
            internal readonly int Level;
            internal readonly float BodyRadiusM;
            internal readonly float3 Position;
            internal readonly bool Fielded;
            internal readonly bool IsFainted;
            internal readonly bool IsTrialBoss;
            internal readonly int Hp;
            internal readonly int MaxHp;
            // Wild only (Avoidant for player units, which have no individual).
            internal readonly Habit Habit;

            internal UnitSnapshot(EncounterUnit unit)
            {
                Id = unit.Id;
                CreatureId = unit.Def.Id;
                Side = unit.Side;
                Level = unit.Level;
                BodyRadiusM = unit.BodyRadiusM;
                Position = unit.Position;
                Fielded = unit.Fielded;
                IsFainted = unit.Combatant.IsFainted;
                IsTrialBoss = unit.IsTrialBoss;
                Hp = unit.Combatant.Hp;
                MaxHp = unit.Combatant.MaxHp;
                Habit = unit.Individual != null ? unit.Individual.Habit : Habit.Avoidant;
            }
        }

        /// <summary>Copies one unit's observable values without its combatant or definition.</summary>
        /// <remarks>Pre: Configure ran; id indexes the encounter. Post: detached value. Side effects: none.</remarks>
        internal UnitSnapshot UnitForTests(int id)
        {
            Contract.Requires(_encounter != null && id >= 0 && id < _encounter.Units.Count, "unknown unit");
            return new UnitSnapshot(_encounter.Units[id]);
        }

        /// <summary>Copies every unit's observable values in encounter order.</summary>
        /// <remarks>Pre: Configure ran. Post: no live references. Side effects: allocates a snapshot.</remarks>
        internal IReadOnlyList<UnitSnapshot> UnitsForTests
        {
            get
            {
                var units = new UnitSnapshot[_encounter.Units.Count];
                for (int i = 0; i < units.Length; i++)
                {
                    units[i] = UnitForTests(i);
                }

                return units;
            }
        }

        /// <summary>Copies the last tick's immutable events.</summary>
        /// <remarks>Pre: Configure ran. Post: detached list. Side effects: allocates a snapshot.</remarks>
        internal IReadOnlyList<EncounterEvent> EventsForTests => new List<EncounterEvent>(_encounter.Events).ToArray();

        /// <summary>Copies the plan's immutable spawn values.</summary>
        /// <remarks>Pre: Configure ran. Post: detached list. Side effects: allocates a snapshot.</remarks>
        internal IReadOnlyList<RunSpawn> SpawnsForTests => new List<RunSpawn>(_plan.Spawns).ToArray();

        /// <summary>Turns diel hiding on or off (fixtures that fight fixed spawns at any time of day turn it off).</summary>
        /// <remarks>Pre: none. Post: StepWildPresence runs iff true. Side effects: none until the next tick.</remarks>
        internal bool WildPresenceEnabledForTests
        {
            get => _wildPresenceEnabled;
            set => _wildPresenceEnabled = value;
        }

        /// <summary>Whether plan spawn <paramref name="spawnIndex"/> is on the map now (not gone, not hidden by its diel activity).</summary>
        /// <remarks>Pre: Configure ran; spawnIndex indexes the plan. Post: none. Side effects: none.</remarks>
        internal bool IsSpawnPresentForTests(int spawnIndex)
        {
            foreach (KeyValuePair<int, WildInfo> kv in _wild)
            {
                if (kv.Value.Spawn == spawnIndex && !kv.Value.Gone && !_encounter.Units[kv.Key].IsHidden)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Observes the landing direction.</summary>
        /// <remarks>Pre: Configure ran. Post: unit direction. Side effects: none.</remarks>
        internal float3 LandingDirectionForTests => _plan.LandingDirection;

        /// <summary>Observes the run's wonders (immutable).</summary>
        /// <remarks>Pre: Configure ran. Post: non-null. Side effects: none.</remarks>
        internal LandmarkLayout LandmarksForTests => _landmarks;

        /// <summary>Observes the wonders' view.</summary>
        /// <remarks>Pre: Configure ran. Post: null when the run was configured without visuals. Side effects: none.</remarks>
        internal LandmarkView LandmarkViewForTests => _landmarkView;

        /// <summary>Observes the run's residents (immutable).</summary>
        /// <remarks>Pre: Configure ran. Post: non-null. Side effects: none.</remarks>
        internal RunPopulace PopulaceForTests => _populace;

        /// <summary>Observes the residents' view.</summary>
        /// <remarks>Pre: Configure ran. Post: null when the run was configured without visuals. Side effects: none.</remarks>
        internal PopulaceView PopulaceViewForTests => _populaceView;

        /// <summary>Copies a quest step's immutable value.</summary>
        /// <remarks>Pre: Configure ran; index indexes Quest. Post: detached value. Side effects: none.</remarks>
        internal RunQuestStep QuestStepForTests(int index) => _plan.Quest[index];

        /// <summary>Observes a region's center without exposing its neighbors array.</summary>
        /// <remarks>Pre: Configure ran; index indexes Regions. Post: unit direction. Side effects: none.</remarks>
        internal float3 RegionCenterForTests(int index) => _plan.Regions[index].Center;

        /// <summary>Locates a direction in the generated plan.</summary>
        /// <remarks>Pre: Configure ran; direction unit. Post: region index. Side effects: none.</remarks>
        internal int RegionAtForTests(float3 direction) => RunPlanner.RegionAt(_plan, direction);

        /// <summary>Observes whether the team is in combat.</summary>
        /// <remarks>Pre: Configure ran. Post: current flag. Side effects: none.</remarks>
        internal bool InCombatForTests => _team.InCombat;

        /// <summary>Starts a fight with one wild unit, as Focus does for the nearest one (D0-E2 territory).</summary>
        /// <remarks>Pre: Configure ran; id is an active wild unit. Post: queued as Provoked; Engaged from the next Tick (Encounter.Provoke). Side effects: encounter state.</remarks>
        internal void ProvokeForTests(int id) => _encounter.Provoke(id);

        /// <summary>Runs the Focus input's action (nearest wild, provoking it if needed).</summary>
        /// <remarks>Pre: the run landed. Post: as a Focus press. Side effects: command and encounter state.</remarks>
        internal void FocusNearestForTests() => FocusNearest();

        /// <summary>Runs the CycleTarget input's action (combat.md#指定目標, D0-W4).</summary>
        /// <remarks>Pre: the run landed. Post: as a CycleTarget press. Side effects: lock, command and encounter state.</remarks>
        internal void CycleTargetForTests() => CycleTarget();

        /// <summary>Observes the locked wild unit id.</summary>
        /// <remarks>Pre: Configure ran. Post: a wild unit id, or -1 when nothing is locked. Side effects: none.</remarks>
        internal int LockedTargetForTests => _lockedTarget;

        /// <summary>Observes the locked scene object id (destructibles.md#誰能打).</summary>
        /// <remarks>Pre: Configure ran. Post: an object id, or -1; never >= 0 together with LockedTargetForTests. Side effects: none.</remarks>
        internal long LockedObjectForTests => _lockedObjectId;

        /// <summary>Formats revealed weakness/resistance intel for <paramref name="unitId"/> using WeaknessMemory and scout_potential (GD-04).</summary>
        /// <remarks>Pre: Configure ran; unitId indexes the encounter. Post: formatted intel string or empty. Side effects: none.</remarks>
        internal string FormatUnitIntelForTests(int unitId)
        {
            Contract.Requires(_encounter != null && unitId >= 0 && unitId < _encounter.Units.Count, "unknown unit");
            bool hasScout = _utilities != null && _utilities.Contains(FieldUtility.ScoutPotential);
            return FormatUnitWeaknessIntel(_encounter.Units[unitId], hasScout);
        }

        /// <summary>Records an elemental hit into the session WeaknessMemory for testing (GD-04).</summary>
        /// <remarks>Pre: speciesId non-empty; element defined. Post: bit recorded in WeaknessMemory. Side effects: updates _weaknessMemory.</remarks>
        internal void RecordWeaknessHitForTests(string speciesId, Element element)
        {
            _weaknessMemory.RecordElementHit(speciesId, (int)element);
        }

        /// <summary>Observes the object the encounter's object focus points at.</summary>
        /// <remarks>Pre: Configure ran. Post: Encounter.FocusedObjectId. Side effects: none.</remarks>
        internal long FocusedObjectForTests => _encounter.FocusedObjectId;

        /// <summary>Observes the main creature's current AI target.</summary>
        /// <remarks>Pre: Configure ran. Post: a unit id, PlayerCharacterId, ObjectTargetId or NoTarget. Side effects: none.</remarks>
        internal int MainTargetForTests => _mainId >= 0 ? _encounter.Units[_mainId].TargetId : CombatAi.NoTarget;

        /// <summary>Whether a move has touched (or destroyed) object <paramref name="id"/>.</summary>
        /// <remarks>Pre: destructibles attached (RunSetup.EnvMaterials set). Post: true once registered or destroyed. Side effects: none.</remarks>
        internal bool ObjectTouchedForTests(long id) => _objectTable.IndexOf(id) >= 0 || _objectTable.IsDestroyed(id);

        /// <summary>Observes the current command's target.</summary>
        /// <remarks>Pre: Configure ran. Post: >= 0 iff CommandForTests == Focus. Side effects: none.</remarks>
        internal int CommandTargetForTests => _command.TargetId;

        /// <summary>Observes the player character's feet position.</summary>
        /// <remarks>Pre: the run landed. Post: world position. Side effects: none.</remarks>
        internal float3 PlayerPositionForTests => PlayerPosition();
        internal Rigidbody OrbitalBodyForTests => _rig.Character.GetComponent<Rigidbody>();
        internal float3? RecoveryAnchorForTests => _recoveryAnchor;
        internal bool CabinVacuumForTests => _cabinVacuum;

        /// <summary>Observes the idle wild offered by the interaction prompt (combat.md#近身互動, D0-W3).</summary>
        /// <remarks>Pre: Configure ran. Post: a wild unit id, or -1 (none, or a menu is open). Side effects: none.</remarks>
        internal int InteractableForTests => _interactable;

        /// <summary>Observes the wild unit whose interaction menu is open.</summary>
        /// <remarks>Pre: Configure ran. Post: a wild unit id, or -1 when closed. Side effects: none.</remarks>
        internal int InteractTargetForTests => _interactTarget;

        /// <summary>Observes the text the Observe choice put in the menu.</summary>
        /// <remarks>Pre: Configure ran. Post: null until Observe was chosen in the open menu. Side effects: none.</remarks>
        internal string ObserveTextForTests => _observeText;

        /// <summary>Whether the character's movement input driver is enabled.</summary>
        /// <remarks>Pre: the run landed. Post: false exactly while a menu is open. Side effects: none.</remarks>
        internal bool CharacterInputEnabledForTests => _rig.Input.enabled;

        /// <summary>Runs the Interact input's action with no menu open.</summary>
        /// <remarks>Pre: the run landed; no menu open. Post: as an Interact press. Side effects: menu and input state.</remarks>
        internal void OpenInteractForTests()
        {
            Contract.Requires(_started && _interactTarget < 0, "landed run with no open menu required");
            OpenInteract();
        }

        /// <summary>Submits menu entry <paramref name="choice"/> (0 observe, 1 provoke, 2 pet, 3 close).</summary>
        /// <remarks>Pre: a menu is open; 0 &lt;= choice &lt;= 3. Post: as Submit on that entry. Side effects: as the choice.</remarks>
        internal void ChooseInteractForTests(int choice)
        {
            Contract.Requires(_interactTarget >= 0 && choice >= 0 && choice <= 3, "open menu and choice 0..3 required");
            ChooseInteract((InteractChoice)choice);
        }

        /// <summary>Observes the player character's HP.</summary>
        /// <remarks>Pre: Configure ran. Post: 0..max HP. Side effects: none.</remarks>
        internal int PlayerHpForTests => _vitals.Hp;

        /// <summary>Observes the player character's max HP.</summary>
        /// <remarks>Pre: Configure ran. Post: >= 1. Side effects: none.</remarks>
        internal int PlayerMaxHpForTests => _vitals.MaxHp;

        /// <summary>Selected pool unit id that currently absorbs player damage, or <see cref="CombatAi.NoTarget"/>.</summary>
        /// <remarks>Pre: Configure ran. Post: CombatAi.NoTarget or active selected Player unit id. Side effects: none.</remarks>
        internal int PlayerSelectedUnitForTests => _encounter.PlayerSelectedUnitId;

        /// <summary>Lowers the selected pool unit to <paramref name="hp"/> outside any Tick, so the next real hit downs it.</summary>
        /// <remarks>
        /// Pre: Configure ran; PlayerSelectedUnitForTests >= 0; 1 &lt;= hp &lt;= selected unit HP.
        /// Post: selected unit HP == hp; no PlayerDowned or Faint event is raised.
        /// Side effects: mutates selected unit HP via ApplyDamage; advances the vitals time watermark to NowMsForTests.
        /// </remarks>
        internal void WoundPlayerForTests(int hp)
        {
            Contract.Requires(_vitals != null && _encounter != null, "Configure must run first");
            int selId = _encounter.PlayerSelectedUnitId;
            Contract.Requires(selId >= 0, "an alive selected pool unit is required");
            int current = _encounter.Units[selId].Combatant.Hp;
            Contract.Requires(hp >= 1 && hp <= current, "1 <= hp <= selected unit HP");
            _vitals.ApplyDamage(current - hp, _nowMs);
        }

        /// <summary>Copies the active team ids.</summary>
        /// <remarks>Pre: Configure ran. Post: detached list. Side effects: allocates a snapshot.</remarks>
        internal IReadOnlyList<int> ActiveUnitsForTests => new List<int>(_team.Active).ToArray();

        /// <summary>Observes the current quest step index.</summary>
        /// <remarks>Pre: Configure ran. Post: current index. Side effects: none.</remarks>
        internal int QuestIndexForTests => _quest.StepIndex;

        /// <summary>Observes progress in the current quest step.</summary>
        /// <remarks>Pre: Configure ran. Post: current count. Side effects: none.</remarks>
        internal int QuestProgressForTests => _quest.Progress;

        /// <summary>Observes whether a quest step was earned.</summary>
        /// <remarks>Pre: Configure ran; index indexes Quest. Post: current earned flag. Side effects: none.</remarks>
        internal bool QuestEarnedForTests(int index) => _quest.IsEarned(index);

        /// <summary>Observes the camera mode.</summary>
        /// <remarks>Pre: the run landed. Post: current mode. Side effects: none.</remarks>
        internal bool FirstPersonForTests => _rig.CameraRig.IsFirstPerson;

        /// <summary>Observes the render camera's position.</summary>
        /// <remarks>Pre: Configure ran. Post: copied world position. Side effects: none.</remarks>
        internal Vector3 CameraPositionForTests => _rig.Camera.transform.position;

        /// <summary>Observes whether terrain streaming has settled.</summary>
        /// <remarks>Pre: Configure ran. Post: current flag. Side effects: none.</remarks>
        internal bool TerrainSettledForTests => _rig.Terrain.IsSettled;
        internal IReadOnlyList<RunRoad> RoadsForTests => _layout.Roads;

        /// <summary>Converts a world position to a planet direction.</summary>
        /// <remarks>Pre: Configure ran; position differs from center. Post: unit direction. Side effects: none.</remarks>
        internal float3 DirectionForTests(float3 position) => _rig.Config.ToDirection(position);

        /// <summary>Measures altitude above the planet radius.</summary>
        /// <remarks>Pre: Configure ran; position finite. Post: finite altitude. Side effects: none.</remarks>
        internal float AltitudeForTests(float3 position) => _rig.Config.Altitude(position);

        /// <summary>Samples the rendered ground including templates.</summary>
        /// <remarks>Pre: Configure ran; direction unit. Post: finite altitude. Side effects: none.</remarks>
        internal float SurfaceHeightForTests(float3 direction) => _rig.SurfaceHeight(direction);

        /// <summary>Samples the active rule-layer ground altitude including indoor dungeon interiors.</summary>
        /// <remarks>Pre: Configure ran; direction unit. Post: finite altitude. Side effects: none.</remarks>
        internal float GroundAltitudeForTests(float3 direction) => _surface.GroundAltitude(direction);

        /// <summary>Toggles the camera using its normal view-switch operation.</summary>
        /// <remarks>Pre: the run landed. Post: camera mode toggled. Side effects: camera rig state.</remarks>
        internal void ToggleViewForTests() => _rig.CameraRig.ToggleView();

        /// <summary>Observes the render camera's right axis.</summary>
        /// <remarks>Pre: Configure ran. Post: copied unit vector. Side effects: none.</remarks>
        internal Vector3 CameraRightForTests => _rig.Camera.transform.right;

        /// <summary>Observes whether the character motor stands on ground.</summary>
        /// <remarks>Pre: the run landed. Post: current flag. Side effects: none.</remarks>
        internal bool GroundedForTests => _rig.Character.IsGrounded;

        /// <summary>The planet radius this run was built with.</summary>
        /// <remarks>Pre: Configure ran. Post: > 0. Side effects: none.</remarks>
        internal float RadiusForTests => _rig.Config.Radius;

        /// <summary>World point <paramref name="above"/> metres over the rendered ground (templates included).</summary>
        /// <remarks>Pre: Configure ran; direction unit; above finite. Post: on the ray from the center through direction. Side effects: none.</remarks>
        internal float3 SurfacePointForTests(float3 direction, float above) =>
            _rig.Config.ToWorld(direction, _rig.SurfaceHeight(direction) + above);

        /// <summary>Places the character at rest above the rendered ground.</summary>
        /// <remarks>
        /// Unlike MovePlayerForTests (bare height field), this follows template terrain, so a staged walk over landform
        /// stamps never starts inside the ground; velocity is cleared so a frame-by-frame walk does not build up fall speed.
        /// Pre: the run landed; direction unit; above non-negative and finite. Post: body and transform agree; body velocity zero. Side effects: player position.
        /// </remarks>
        internal void PlaceCharacterForTests(float3 direction, float above = 1f)
        {
            Contract.Requires(_started && math.abs(math.lengthsq(direction) - 1f) < 1e-4f, "landed run and unit direction required");
            Contract.Requires(math.isfinite(above) && above >= 0f, "non-negative finite height required");
            if (!enabled)
            {
                _rig.Character.SetTraversalEnvelope(TraversalEnvelope.Default);
            }

            var body = _rig.Character.GetComponent<Rigidbody>();
            Vector3 at = SurfacePointForTests(direction, above);
            body.linearVelocity = Vector3.zero;
            body.position = at;
            _rig.Character.transform.position = at;
        }

        /// <summary>Teleports the character and resets motor orientation state so large cross-face/pole/antipodal jumps are valid (V35).</summary>
        /// <remarks>Pre: landed run, unit direction, non-negative finite height. Post: motor up reset cleanly. Side effects: moves character body/transform.</remarks>
        internal void TeleportCharacterForTests(float3 direction, float above = 1f)
        {
            Contract.Requires(_started && math.abs(math.lengthsq(direction) - 1f) < 1e-4f, "landed run and unit direction required");
            Contract.Requires(math.isfinite(above) && above >= 0f, "non-negative finite height required");
            if (!enabled)
            {
                _rig.Character.SetTraversalEnvelope(TraversalEnvelope.Default);
            }

            _rig.Character.Teleport(SurfacePointForTests(direction, above));
        }

        /// <summary>Disables camera continuity checks before a staged cross-planet teleport.</summary>
        /// <remarks>Pre: the run landed. Post: camera rig disabled. Side effects: disables camera updates.</remarks>
        internal void SuspendCameraForTests() => _rig.CameraRig.enabled = false;

        /// <summary>Teleports the player to one meter above the height field, matching the regression fixtures.</summary>
        /// <remarks>Pre: the run landed; direction unit. Post: body and transform agree. Side effects: player position.</remarks>
        internal void MovePlayerForTests(float3 direction)
        {
            Contract.Requires(_started && math.abs(math.lengthsq(direction) - 1f) < 1e-4f, "landed run and unit direction required");
            var body = _rig.Character.GetComponent<Rigidbody>();
            Vector3 at = _rig.Config.ToWorld(direction, _rig.Height.Sample(direction) + 1f);
            body.position = at;
            _rig.Character.transform.position = at;
        }

        /// <summary>Re-fields only the currently fielded party at a staged direction.</summary>
        /// <remarks>
        /// Pre: the run landed; component disabled; direction unit; fielded party alive.
        /// Post: fielded party relocated through Encounter.Unfield/Field. Side effects: encounter positions and cast state.
        /// </remarks>
        internal void RepositionPartyForTests(float3 direction)
        {
            Contract.Requires(_started && !enabled && math.abs(math.lengthsq(direction) - 1f) < 1e-4f,
                "disabled landed run and unit direction required");
            foreach (int id in _partyUnits)
            {
                Contract.Requires(!_encounter.Units[id].Fielded || !_encounter.Units[id].Combatant.IsFainted,
                    "fielded party must be conscious before repositioning");
            }

            foreach (int id in _partyUnits)
            {
                if (_encounter.Units[id].Fielded)
                {
                    _encounter.Unfield(id);
                    _encounter.Field(id, direction, false, _nowMs);
                }
            }
        }

        /// <summary>Applies a staged hostile hit through Combatant, without generating a Tick event.</summary>
        /// <remarks>
        /// Pre: the run landed; id indexes the encounter; cast meets ReceiveHostile's contract at NowMsForTests.
        /// Post: target receives the hit; no faint settlement queued. Side effects: target combat state and supplied RNG.
        /// </remarks>
        internal void ReceiveHostileForTests(int id, in CastContext cast, ref Pcg32 rng)
        {
            Contract.Requires(_started && id >= 0 && id < _encounter.Units.Count, "landed run and known unit required");
            _encounter.Units[id].Combatant.ReceiveHostile(cast, true, ref rng, _nowMs);
        }

        /// <summary>Renders the optional smoke-test fight screenshot without exposing the live camera.</summary>
        /// <remarks>Pre: the run landed; path writable. Post: PNG written. Side effects: camera pose, GPU allocation, log and file I/O.</remarks>
        internal void CaptureFightForTests(string path)
        {
            float3 player = PlayerPosition();
            float3 look = player;
            float best = float.MaxValue;
            foreach (EncounterUnit unit in _encounter.Units)
            {
                float distance = math.distance(unit.Position, player);
                if (unit.Side == EncounterSide.Wild && unit.Fielded && distance < best)
                {
                    best = distance;
                    look = unit.Position;
                }
            }

            float3 up = _rig.Config.ToDirection(player);
            Renderer terrain = _rig.Terrain.GetComponentInChildren<Renderer>();
            Shader shader = terrain != null && terrain.sharedMaterial != null ? terrain.sharedMaterial.shader : null;
            string shaderName = shader != null ? shader.name : null;
            Debug.Log($"CAPTURE type={_setup.PlanetType.Id} lat={math.abs(up.y):0.000} h={_rig.SurfaceHeight(up):0.00} " +
                      $"relief={_rig.Height.MaxAbsHeight:0.0} sea={_rig.IsSea(up)} mat={shaderName}");
            float3 toward = math.normalize(look - player - math.dot(look - player, up) * up + up * 1e-4f);
            _rig.Camera.transform.position = player - toward * 7f + up * 4f;
            _rig.Camera.transform.rotation = Quaternion.LookRotation(look - (float3)_rig.Camera.transform.position, up);
            RenderCameraTo(path);
        }

        internal void CaptureEntranceForTests(string path, float3 forward, float distance, float height)
        {
            var geometry = TrialGeometryForTests;
            float3 up = geometry.RoomCenter(geometry.Dungeon.EntranceRoom);
            float3 center = _rig.Config.ToWorld(up, 0f);
            float3 eye = center - math.normalizesafe(forward - up * math.dot(up, forward)) * distance + up * height;
            _rig.Camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(center + up * 1.1f - eye, up));
            RenderCameraTo(path);
        }

        /// <summary>Renders a screenshot of the ground ahead of the player from a raised viewpoint behind them.</summary>
        /// <remarks>
        /// Pre: the run landed; toward finite and not parallel to the local up; backM and upM &gt; 0; path writable.
        /// Post: PNG written; the camera looks over the player along toward's tangent part.
        /// Side effects: camera pose, GPU allocation and file I/O.
        /// </remarks>
        internal void CaptureGroundForTests(string path, float3 toward, float backM, float upM)
        {
            AimGroundForTests(toward, backM, upM);
            RenderCameraTo(path);
        }

        internal void AimGroundForTests(float3 toward, float backM, float upM)
        {
            float3 player = PlayerPosition();
            float3 up = _rig.Config.ToDirection(player);
            float3 ahead = math.normalize(toward - math.dot(toward, up) * up);
            _rig.Camera.transform.position = player - ahead * backM + up * upM;
            _rig.Camera.transform.rotation =
                Quaternion.LookRotation(player + ahead * backM - (float3)_rig.Camera.transform.position, up);
        }

        internal void CaptureSwardForTests(string path, float3 toward, float pitch = 0.19f)
        {
            float3 player = PlayerPosition();
            float3 up = _rig.Config.ToDirection(player);
            float3 ahead = math.normalize(toward - math.dot(toward, up) * up);
            _rig.Camera.transform.position = player + ahead * 1.5f + up * 0.75f;
            _rig.Camera.transform.rotation = Quaternion.LookRotation(ahead - up * pitch, up);
            RenderCameraTo(path);
        }

        internal void CaptureLitterForTests(string path, Matrix4x4 twig)
        {
            float3 target = (Vector3)twig.GetColumn(3);
            float3 up = _rig.Config.ToDirection(target);
            float3 ahead = math.normalize(math.cross((float3)(Vector3)twig.GetColumn(0), up));
            float3 eye = target + up * 0.57f - ahead * 0.34f;
            _rig.Camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye, up));
            RenderCameraTo(path);
        }

        internal void CaptureTreeForTests(string path, Transform model)
        {
            Transform tree = model.parent;
            float size = model.localScale.y;
            Vector3 centre = tree.position + tree.up * (size * 0.48f);
            Vector3 eye = centre - tree.forward * (size * 1.14f) - tree.up * (size * 0.16f);
            _rig.Camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(centre - eye, tree.up));
            RenderCameraTo(path + "-tree.png");
        }

        internal void CaptureRootsForTests(string path, Transform model)
        {
            Transform tree = model.parent;
            float size = model.localScale.y;
            // Look at the exposed ground immediately outside the trunk, independent of player heading.
            Vector3 target = tree.position - tree.forward * (0.35f + size * 0.085f) + tree.up * 0.1f;
            Vector3 eye = target + tree.up * 1.24f - tree.forward * 0.74f;
            _rig.Camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye, tree.up));
            RenderCameraTo(path + "-roots.png");
        }

        internal void CaptureShoreForTests(string path, float3 toward)
        {
            float3 up = _rig.Config.ToDirection(PlayerPosition());
            float3 ahead = math.normalize(toward - math.dot(toward, up) * up);
            float3 target = _rig.Config.ToWorld(up, PlanetLook.SeaLevelM + 2.5f);
            _rig.Camera.transform.position = target - ahead * 13f + up * 1.5f;
            _rig.Camera.transform.rotation = Quaternion.LookRotation(ahead - up * 0.12f, up);
            RenderCameraTo(path);
        }

        // Full salt fog hides the rock. Isolate the same material inputs under clear light.
        internal void CaptureSaltDetailForTests(string path, float3 toward)
        {
            float salt = SaltSprayForTests;
            Vector4 dune = DuneWeatherForTests;
            try
            {
                _terrainMaterial.SetFloat(SaltSprayId, 1f);
                CaptureShoreForTests(path + "-salt.png", toward);
                _terrainMaterial.SetVector(DuneWeatherId, new Vector4(1f, dune.y, dune.z, dune.w));
                CaptureShoreForTests(path + "-salt-wind.png", toward);
            }
            finally
            {
                _terrainMaterial.SetFloat(SaltSprayId, salt);
                _terrainMaterial.SetVector(DuneWeatherId, dune);
            }
        }

        internal Camera StormCameraForTests => _rig.Camera;
        internal void SetFlashForTests(float flash) => _atmosphere.SetStorm(_stormDarkness, flash);

        internal void SyncSkyForTests()
        {
            // Otherwise the brain restores the landing camera before the sky samples the local up.
            _rig.Camera.GetComponent<Unity.Cinemachine.CinemachineBrain>().enabled = false;
            _atmosphere.SetSimulationTime(_nowMs);
        }

        // From head height behind the player, tilted up: the sky shots need the moon above the treeline in frame.
        internal void CaptureSkyForTests(string path, float3 toward, float pitchDeg)
        {
            float3 player = PlayerPosition();
            float3 up = _rig.Config.ToDirection(player);
            float3 ahead = math.normalize(toward - math.dot(toward, up) * up);
            _rig.Camera.transform.position = player - ahead * 4f + up * 1.7f;
            float p = math.radians(pitchDeg);
            _rig.Camera.transform.rotation = Quaternion.LookRotation(ahead * math.cos(p) + up * math.sin(p), up);
            RenderCameraTo(path);
        }

        internal void CaptureSpecimenForTests(string path, Transform specimen)
        {
            Vector3 focus = specimen.position + specimen.up * 0.95f;
            Vector3 eye = focus + specimen.right * 4.2f + specimen.forward * 4.4f + specimen.up * 2.2f;
            float3 dir = _rig.Config.ToDirection(eye);
            float3 clearance = _rig.Config.ToWorld(dir, _surface.GroundAltitude(dir) + 1.6f);
            if (math.dot((float3)eye - clearance, dir) < 0f) eye = clearance;
            _rig.Camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(focus - eye, specimen.up));
            RenderCameraTo(path);
        }

        internal RunTrainers TrainersForTests => _trainers;
        internal TrainerView TrainerViewForTests => _trainerView;
        internal int ActiveWanderingTrainerIndexForTests => _activeWanderingTrainerIndex;
        /// <summary>Whether this run planned a terrain trial at its dungeon entrance.</summary>
        /// <remarks>Pre: configured. Post: none. Side effects: none.</remarks>
        internal bool HasTrialForTests => _trial != null;
        internal bool DryMazeFixtureForTests { get; set; }

        internal void FreezeMazeForCapture()
        {
            enabled = false;
            _rig.Character.enabled = false;
        }

        internal string TrialTerrainForTests => _trial?.Spec.Id;
        internal DungeonBossMode TrialModeForTests => _trial.Progress.Mode;
        internal int TrialRegularBossUnitForTests => _trial?.RegularBossUnitId ?? -1;
        internal TrialStep TrialStepForTests => _trial.Progress.Step;
        internal void DropBelowInteriorForTests()
        {
            _rig.Character.Teleport(_rig.Config.ToWorld(_trial.Geometry.Arrival, -2f * Encounter.PlayerBodyRadiusM));
        }

        internal bool TrialInsideForTests => TrialInside;
        internal string ActiveTerrainHazardForTests => _activeTerrainHazard?.TerrainId;
        internal bool TrialTransitPendingForTests => _trial.TransitPending;
        // The polar story encounter precedes the normal entrance interaction.
        internal void EnterPolarTrialForCapture()
        {
            _trial.Progress.Talk();
            EnterInterior();
        }

        internal float3 PolarMasterForTests(string terrain) => _lobbyTrials.Find(t => t.Spec.Id == terrain).MasterDir;
        internal float3 TrialMasterDirectionForTests => _trial.MasterDir;
        internal GameObject TrialDressingForTests => _trial.Maze ? _trial.SealRoot : _trial.InteriorRoot;
        internal RoomDungeonGeometry TrialGeometryForTests => _trial.Geometry;
        internal IReadOnlyList<int> TrialInteriorUnitsForTests => new List<int>(_trial.InteriorUnits).ToArray();

        /// <summary>Number of dungeon trainers spawned inside the current trial dungeon.</summary>
        internal int TrialDungeonTrainerCountForTests => _trial?.DungeonTrainers.Count ?? 0;
        internal IReadOnlyList<int> TrialFinalUnitsForTests => new List<int>(_trial.FinalUnits).ToArray();
        internal int TrialGuardUnitForTests => _trial.GuardUnit;
        internal bool SurfaceTerrainActiveForTests => _rig.Terrain.gameObject.activeSelf;
        internal RunOutcome OutcomeForTests => _outcome;
        internal bool TrialIsMazeForTests => _trial.Maze;
        /// <summary>Unit shown on the top boss bar during a trial final (−1 otherwise), with the master's bench counts.</summary>
        /// <remarks>Pre: configured. Post: none. Side effects: none.</remarks>
        internal int TrialBarBossForTests(out int bench, out int benchAlive) =>
            TrialFinalBoss(out bench, out benchAlive)?.Id ?? -1;

        /// <summary>Interior dungeon mood blend (−1 before the first entry).</summary>
        internal float DungeonMoodWeightForTests => _dungeonMood != null ? _dungeonMood.Weight : -1f;

        /// <summary>Room lamps built for the interior dungeon, and how many of their lights are on now.</summary>
        internal (int lamps, int lit) DungeonLampsForTests => _dungeonMood != null ? _dungeonMood.LampCounts : (0, 0);

        /// <summary>Wall / ceiling meshes built for the trial's dungeon (0 before an indoor dungeon is first entered).</summary>
        internal int DungeonDressingMeshesForTests => _trial != null ? _trial.DressingMeshes : 0;
        internal bool SurfaceBlockedForTests(float3 direction, float clearanceM) => _surface.IsBlocked(direction, clearanceM);

        /// <summary>Settlement props placed, how many are drawn, and the index of the first Floor prop (−1 if none).</summary>
        /// <remarks>Pre: Configure ran. Post: drawn ≤ placed. Side effects: none.</remarks>
        internal (int placed, int drawn, int firstFloor) SettlementPropsForTests
        {
            get
            {
                int drawn = 0, firstFloor = -1;
                for (int i = 0; i < _placedProps.Count; i++)
                {
                    if (_propView != null && _propView.Root(i) != null) drawn++;
                    if (firstFloor < 0 && _placedProps[i].Prop.Stance == PropStance.Floor) firstFloor = i;
                }

                return (_placedProps.Count, drawn, firstFloor);
            }
        }

        /// <summary>Foot direction of settlement prop <paramref name="index"/>.</summary>
        /// <remarks>Pre: 0 ≤ index &lt; placed. Post: unit. Side effects: none.</remarks>
        internal float3 SettlementPropDirectionForTests(int index) => _placedProps[index].Prop.Direction;

        /// <summary>Wall-foot props planned for the trial dungeon, and how many are drawn with a collider now.</summary>
        internal (int planned, int drawn) DungeonPropsForTests
        {
            get
            {
                if (_trial?.Props == null)
                {
                    return (0, 0);
                }

                int drawn = 0;
                foreach (GameObject root in _trial.PropRoots)
                {
                    drawn += root != null && root.GetComponent<BoxCollider>() != null ? 1 : 0;
                }

                return (_trial.Props.Count, drawn);
            }
        }

        internal float3 DungeonPropDirectionForTests(int index) => _trial.Geometry.LocalToDirection(_trial.Props[index].Local);

        /// <summary>Destroys object <paramref name="id"/> in the rule-layer table, as a knock-out hit would.</summary>
        /// <remarks>Pre: destructibles attached; id names an object of this run. Post: the table reports it destroyed. Side effects: registers it.</remarks>
        internal void DestroyObjectForTests(long id)
        {
            _worldObjects.TryGet(id, out DestructibleCandidate c);
            int slot = _objectTable.Register(id, c.Composition, c.VolumeL, c.Center);
            while (!_objectTable.IsDestroyed(id))
            {
                _objectTable.ApplyHit(slot, Element.Earth, DamageModel.MaxPower, 0, _nowMs);
            }
        }
        internal bool SurfaceOffWallsForTests(float3 direction) => _surface.IsOffWalls(direction);

        /// <summary>Presses interact as OpenInteract does, trial points only.</summary>
        /// <remarks>Pre: the run landed. Post: true iff the master or exit pad handled it. Side effects: as TryTrialInteract.</remarks>
        internal bool InteractTrialForTests() => TryTrialInteract();

        /// <summary>Teleports the player onto whichever sphere is current (surface or indoor floor), 1 m up.</summary>
        /// <remarks>Pre: the run landed; direction unit. Post: body at rest there. Side effects: player position.</remarks>
        internal void PlaceOnCurrentGroundForTests(float3 direction)
        {
            Contract.Requires(_started && math.abs(math.lengthsq(direction) - 1f) < 1e-4f, "landed run and unit direction required");
            _rig.Character.Teleport(_rig.Config.ToWorld(direction, _surface.GroundAltitude(direction) + 1f));
        }

        /// <summary>Whether direct creature control is currently active (P2-17).</summary>
        /// <remarks>Pre: Configure ran. Post: matches IsDirectControlling. Side effects: none.</remarks>
        internal bool IsDirectControllingForTests => IsDirectControlling;

        /// <summary>Whether the player returned to character control during the current combat (P2-17).</summary>
        /// <remarks>Pre: Configure ran. Post: current flag. Side effects: none.</remarks>
        internal bool ReturnedToPlayerForTests => _returnedToPlayer;

        /// <summary>Current main creature unit id (P2-17).</summary>
        /// <remarks>Pre: Configure ran. Post: unit id or NoTarget. Side effects: none.</remarks>
        internal int MainIdForTests => _mainId;

        /// <summary>Whether wild unit <paramref name="unitId"/> has been marked gone (captured, fled, or unloaded).</summary>
        /// <remarks>Pre: Configure ran. Post: true iff wild is tracked and Gone. Side effects: none.</remarks>
        internal bool IsWildGoneForTests(int unitId) => _wild.TryGetValue(unitId, out WildInfo w) && w.Gone;

        /// <summary>Finds the nearest capturable wild within <paramref name="reach"/> metres.</summary>
        /// <remarks>Pre: the run landed; reach > 0. Post: wild unit id or -1. Side effects: none.</remarks>
        internal int FindCaptureTargetForTests(float reach = CaptureReachM) => FindCaptureTarget(reach);

        /// <summary>Runs the ReturnToPlayerInCombat action directly (P2-17).</summary>
        /// <remarks>Pre: the run landed. Post: active creatures recalled and direct control disabled. Side effects: team and encounter state.</remarks>
        internal void ReturnToPlayerForTests() => ReturnToPlayerInCombat();

        /// <summary>Runs TryCapture directly (P2-17).</summary>
        /// <remarks>Pre: the run landed. Post: captures if allowed and target exists. Side effects: inventory, outcome, encounter.</remarks>
        internal void TryCaptureForTests() => TryCapture();

        /// <summary>Advances the session simulation clock by <paramref name="deltaMs"/> (for capture window tests).</summary>
        /// <remarks>Pre: deltaMs >= 0. Post: NowMsForTests increased by deltaMs. Side effects: advances _nowMs.</remarks>
        internal void AdvanceNowMsForTests(long deltaMs)
        {
            Contract.Requires(deltaMs >= 0, "deltaMs >= 0");
            _nowMs += deltaMs;
        }

        /// <summary>Starts a capture at a fixed solar angle while gameplay ticks continue forward.</summary>
        /// <remarks>Pre: landed, nowMs at or after current time. Post: next LateUpdate uses the pinned sun. Side effects: clock, camera brain, sky.</remarks>
        internal void SetSimulationTimeForTests(long nowMs)
        {
            Contract.Requires(_started && nowMs >= _nowMs, "landed run and non-decreasing time required");
            _nowMs = nowMs;
            _atmosphere.SolarTimeForTests = nowMs;
            SyncSkyForTests();
        }

        internal Vector3 SunDirectionForTests => RenderSettings.sun != null ? RenderSettings.sun.transform.forward : Vector3.down;
        internal Vector3 CameraForwardForTests => _rig.Camera.transform.forward;
        internal Quaternion CameraRotationForTests => _rig.Camera.transform.rotation;
        internal float CameraFovForTests => _rig.Camera.fieldOfView;

        internal void CaptureBacklitTreeForTests(string path, Transform model, Vector3? fixedForward = null)
        {
            PoseBacklitTreeForTests(model, fixedForward ?? SunDirectionForTests);
            RenderCameraTo(path);
        }

        internal void PoseBacklitTreeForTests(Transform model, Vector3 sunForward)
        {
            Transform tree = model.parent;
            float size = model.localScale.y;
            Vector3 up = tree.up;
            Vector3 centre = tree.position + up * (size * 0.48f);
            // Place camera on the shadow side looking through the crown toward the sun.
            Vector3 tangent = Vector3.ProjectOnPlane(sunForward, up);
            if (tangent.sqrMagnitude < 1e-4f) tangent = tree.forward;
            tangent.Normalize();
            float dist = size * 1.35f;
            Vector3 eye = centre + tangent * dist - up * (size * 0.22f);
            float3 eyeDir = _rig.Config.ToDirection(eye);
            float3 minEye = _rig.Config.ToWorld(eyeDir, _rig.SurfaceHeight(eyeDir) + 1.2f);
            if (math.dot((float3)eye - minEye, eyeDir) < 0f) eye = minEye;
            _rig.Camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(centre - eye, up));
        }

        internal void CapturePoseForTests(string path, Vector3 eye, Vector3 lookAt, Vector3 up)
        {
            _rig.Camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(lookAt - eye, up));
            RenderCameraTo(path);
        }

        internal WeatherControlResult SummonForCapture(WeatherKind kind) => ApplyLocalWeather(kind, true);
        internal WeatherControlResult DispelForCapture() => _weatherControl.TryDispelExotics(
            _weather.RegionAt(_rig.Config.ToDirection(PlayerPosition())), _nowMs, true);

        internal WeatherControlResult PinRoomWeatherForTests(WeatherKind kind)
        {
            float3 direction = _rig.Config.ToDirection(PlayerPosition());
            return _weatherControl.TryApply(_roomWeather.RegionAt(direction), kind, _nowMs, true,
                _roomWeather.IsNativeExotic(direction, kind), _roomWeather.IsIndoor(direction));
        }

        internal WeatherState CaptureWeatherForTests => _playerWeatherState;
        internal Vector4 IceWeatherForTests => _terrainMaterial.GetVector(IceWeatherId);
        internal float MetalPlanetForTests
        {
            get => _terrainMaterial.GetFloat("_MetalPlanet");
            set => _terrainMaterial.SetFloat("_MetalPlanet", value);
        }
        internal float MazeExoticForTests => _terrainMaterial.GetFloat(MazeExoticId);
        internal Vector4 MazeExtentForTests
        {
            get => _terrainMaterial.GetVector(MazeExtentId);
            set => _terrainMaterial.SetVector(MazeExtentId, value);
        }
        internal Vector4 DuneWeatherForTests => _terrainMaterial.GetVector(DuneWeatherId);
        internal Vector4 SurfaceWeatherForTests => _terrainMaterial.GetVector(SurfaceWeatherId);
        internal Vector4 CaveGlowForTests => _terrainMaterial.GetVector(CaveGlowId);
        internal Vector4 ReefGlowForTests => _terrainMaterial.GetVector(ReefGlowId);
        internal Vector4 LabyrinthLightForTests
        {
            get => _terrainMaterial.GetVector(LabyrinthLightId);
            set => _terrainMaterial.SetVector(LabyrinthLightId, value);
        }
        internal void SetTempleForCapture(Vector4 light) => _terrainMaterial.SetVector(TempleLightId, light);
        internal Vector4 TempleLightForTests => _terrainMaterial.GetVector(TempleLightId);
        internal Vector4 SpaceLightForTests => _terrainMaterial.GetVector(SpaceLightId);
        internal Vector4 TowerLightForTests => _terrainMaterial.GetVector(TowerLightId);
        internal float IonStormForTests => _terrainMaterial.GetFloat(IonStormId);
        internal Vector4 LabLightForTests => _terrainMaterial.GetVector(LabLightId);
        internal float SaltSprayForTests => _terrainMaterial.GetFloat(SaltSprayId);
        internal float AirborneAshForTests => _terrainMaterial.GetFloat(AirborneAshId);
        internal float AshCoverForTests => _terrainMaterial.GetFloat(AshCoverId);
        internal float SolarFlareForTests => _terrainMaterial.GetFloat(SolarFlareId);

        internal float RadDustForTests => _terrainMaterial.GetFloat(RadDustId);

        private (WeatherState state, WeatherProfile profile)? _previewClimate;

        private bool _blendPreview;

        internal void PreviewClimateForTests(WeatherState? state, int[] cover = null, bool blend = false)
        {
            _blendPreview = blend;
            _previewClimate = state.HasValue
                ? (state.Value, WeatherDynamics.Compose(state.Value, DayPhase.Day, false, cover))
                : null;
            UpdateEnvironment(PlayerPosition());
        }

        internal void CaptureSurfaceForTests(string path, float3 toward, Season season,
            RenderTexture tile = null, Texture2D sheet = null, int index = 0)
        {
            var material = _terrainMaterial;
            var low = material.GetColor("_Low");
            var mid = material.GetColor("_Mid");
            PlanetLook.SeasonGround(IsOverworldCradle ? "verdant_planet" : _setup.PlanetType.Id,
                season, out Color seasonalLow, out Color seasonalMid);
            var previous = RenderTexture.active;
            var target = _rig.Camera.targetTexture;
            try
            {
                material.SetColor("_Low", seasonalLow);
                material.SetColor("_Mid", seasonalMid);
                if (tile == null)
                {
                    CaptureGroundForTests(path, toward, 8f, 6f);
                    return;
                }
                AimGroundForTests(toward, 8f, 6f);
                _rig.Camera.targetTexture = tile;
                _rig.Camera.Render();
                RenderTexture.active = tile;
                int columns = sheet.width / tile.width;
                sheet.ReadPixels(new Rect(0, 0, tile.width, tile.height), index % columns * tile.width,
                    sheet.height - (index / columns + 1) * tile.height, false);
            }
            finally
            {
                _rig.Camera.targetTexture = target;
                RenderTexture.active = previous;
                material.SetColor("_Low", low);
                material.SetColor("_Mid", mid);
            }
        }

        internal void CaptureBareIceForTests(string path, float3 toward)
        {
            Vector4 weather = IceWeatherForTests;
            try
            {
                _terrainMaterial.SetVector(IceWeatherId, Vector4.zero);
                CaptureGroundForTests(path, toward, 14f, 7f);
            }
            finally
            {
                _terrainMaterial.SetVector(IceWeatherId, weather);
            }
        }

        /// <summary>Forces the fog medium the atmosphere draws, or null to follow the local weather again (P1-14 captures).</summary>
        /// <remarks>Pre: none. Post: applied from the next environment tick. Side effects: overrides the weather's medium.</remarks>
        internal FogMedium? FogMediumForTests
        {
            get => _fogMediumForTests;
            set => _fogMediumForTests = value;
        }

        /// <summary>The atmosphere driver of this run.</summary>
        /// <remarks>Pre: Configure ran. Post: non-null. Side effects: none.</remarks>
        internal AtmosphereDriver AtmosphereForTests => _atmosphere;

        /// <summary>Queues a unit faint to be settled on the next Update tick.</summary>
        /// <remarks>Pre: Configure ran; id indexes _encounter.Units and unit is fainted. Post: queued for OnFaint. Side effects: _injectedFaints.</remarks>
        internal void QueueFaintForTests(int id)
        {
            Contract.Requires(_encounter != null && id >= 0 && id < _encounter.Units.Count, "known unit required");
            _injectedFaints.Add(id);
        }

        /// <summary>Boss unit id for the run, or -1.</summary>
        /// <remarks>Pre: Configure ran. Post: unit id or -1. Side effects: none.</remarks>
        internal int BossUnitForTests() => BossUnit();

        /// <summary>True when Encounter has received crouch stealth state from SphericalCharacter (P2-22).</summary>
        /// <remarks>Pre: Configure ran. Post: matches Encounter.IsPlayerCrouching. Side effects: none.</remarks>
        internal bool IsPlayerCrouchingInEncounterForTests => _encounter != null && _encounter.IsPlayerCrouching;

        /// <summary>Current player overload gauge value (0..1000) in direct combat (P2-22).</summary>
        /// <remarks>Pre: Configure ran. Post: &gt;= 0. Side effects: none.</remarks>
        internal int PlayerOverloadGaugeValueForTests => _encounter?.PlayerOverloadGauge != null ? _encounter.PlayerOverloadGauge.Current : 0;

        /// <summary>Sets character crouch posture directly in PlayMode tests.</summary>
        /// <remarks>Pre: the run landed and character configured. Post: IsCrouching synced next StepCombat. Side effects: mutates character posture.</remarks>
        internal void SetCrouchingForTests(bool crouching)
        {
            Contract.Requires(_started && _rig != null && _rig.Character != null, "landed character required");
            _rig.Character.SetCrouching(crouching);
        }

        /// <summary>Adds <paramref name="amount"/> to the player's Z-A Overload Gauge for Plus Move testing (P2-22).</summary>
        /// <remarks>Pre: Configure ran; amount &gt;= 0. Post: gauge increased. Side effects: mutates PlayerOverloadGauge.</remarks>
        internal void AddPlayerOverloadGaugeForTests(int amount)
        {
            Contract.Requires(_encounter?.PlayerOverloadGauge != null && amount >= 0, "valid encounter gauge and amount >= 0 required");
            _encounter.PlayerOverloadGauge.Add(amount);
        }

        /// <summary>True when the next direct-combat cast is armed as a Plus Move (GD-03).</summary>
        /// <remarks>Pre: none. Post: current toggle state. Side effects: none.</remarks>
        internal bool PlusMoveArmedForTests => _plusMoveArmed;

        /// <summary>Invokes the Plus Move arm toggle directly in tests (GD-03).</summary>
        /// <remarks>Pre: Configure ran. Post: toggles _plusMoveArmed when direct combat and gauge permit. Side effects: may emit insufficiency toast.</remarks>
        internal void TogglePlusMoveForTests() => TogglePlusMoveArmed();

        /// <summary>Attempts a direct cast through Encounter using the current main slot with Plus Move flag (P2-22).</summary>
        /// <remarks>Pre: Configure ran and IsDirectControllingForTests. Post: cast result. Side effects: encounter cast state &amp; gauge.</remarks>
        internal bool TryPlayerCastPlusForTests(int slot, int targetId)
        {
            Contract.Requires(_encounter != null && IsDirectControlling, "direct combat active required");
            float3 fwd = _rig != null && _rig.Character != null
                ? (float3)_rig.Character.transform.forward
                : new float3(0f, 0f, 1f);
            return _encounter.TryPlayerCast(slot, targetId, PlayerPosition(), fwd, _nowMs, requestPlusMove: true);
        }

        /// <summary>Whether encounter unit <paramref name="unitId"/> carries the Elite flag (P2-22).</summary>
        /// <remarks>Pre: Configure ran; unitId valid. Post: unit.IsElite. Side effects: none.</remarks>
        internal bool IsUnitEliteForTests(int unitId)
        {
            Contract.Requires(_encounter != null && unitId >= 0 && unitId < _encounter.Units.Count, "valid unitId required");
            return _encounter.Units[unitId].IsElite;
        }

        /// <summary>Active BotW ice bridge count in Encounter (P2-22).</summary>
        /// <remarks>Pre: Configure ran. Post: &gt;= 0. Side effects: none.</remarks>
        internal int ActiveIceBridgeCountForTests => _encounter != null ? _encounter.ActiveIceBridges.Count : 0;

        /// <summary>Layout of roads, settlements, buildings and walls for this run (V33).</summary>
        internal RunLayout LayoutForTests => _layout;

        /// <summary>Layout clearance helper for this run (V33).</summary>
        internal LayoutClearance ClearanceForTests => _clearance;

        /// <summary>Live weather particle view for this run (V34/V35).</summary>
        internal LocalWeatherView WeatherViewForTests => _weatherView;

        /// <summary>Live fire and scorch view for this run (V35).</summary>
        internal FireView FireViewForTests => _fireView;

        /// <summary>Live destructible world objects index for this run (V35).</summary>
        internal WorldObjects WorldObjectsForTests => _worldObjects;

        /// <summary>Live object destruction state table for this run (V35).</summary>
        internal DestructibleTable ObjectTableForTests => _objectTable;

        /// <summary>Live settlement view for this run (V33).</summary>
        internal SettlementView SettlementViewForTests => _settlementView;

        /// <summary>Live field specimen view for this run (V33).</summary>
        internal FieldSpecimenView FieldViewForTests => _fieldView;

        /// <summary>Toggles indoor state in PlayMode tests without building a full trial dungeon (V35).</summary>
        internal void SetInteriorStateForTests(bool indoor)
        {
            _forcedIndoorForTests = indoor;
            if (_grassField != null) _grassField.enabled = !indoor;
            if (_scatterField != null) _scatterField.enabled = !indoor;
            var far = GetComponent<FarScenery>();
            if (far != null) far.enabled = !indoor;
            if (_worldObjects != null) _worldObjects.InsideDungeon = indoor;
            if (_rig != null && _rig.Character != null)
            {
                UpdateEnvironment(PlayerPosition());
            }
        }

        /// <summary>Forces one immediate UpdateEnvironment tick at the current player position (V35).</summary>
        internal void UpdateEnvironmentForTests()
        {
            if (_rig != null && _rig.Character != null)
            {
                UpdateEnvironment(PlayerPosition());
            }
        }

        /// <summary>Toggles visibility of the player capsule and encounter creature views for unobstructed ground close-ups.</summary>
        /// <remarks>Pre: Configure ran. Post: matching Renderer.enabled states set to <paramref name="visible"/>. Side effects: renderer visibility only.</remarks>
        internal void SetCaptureActorsVisibleForTests(bool visible)
        {
            if (_rig?.Character != null)
            {
                foreach (Renderer r in _rig.Character.GetComponentsInChildren<Renderer>(true))
                {
                    if (r != null) r.enabled = visible;
                }
            }

            foreach (ICreatureView view in _views.Values)
            {
                if (view?.Root == null) continue;
                foreach (Renderer r in view.Root.GetComponentsInChildren<Renderer>(true))
                {
                    if (r != null) r.enabled = visible;
                }
            }
        }

        internal int CaptureSamplesForTests { get; set; } = 1;

        internal bool InteractLandmarkForTests() => TryLandmarkInteract();
        internal int NearestLandmarkForTests => _nearestLandmarkIndex;
        internal LandmarkInteractionKind NearestLandmarkKindForTests => _nearestLandmarkKind;
        internal bool IsLandmarkDiscoveredForTests(int index) => _landmarkDiscovery.IsDiscovered(index);
        internal bool IsLandmarkSurveyedForTests(int index) => _landmarkDiscovery.IsSurveyed(index);
        internal float MinimapRangeForTests => _landmarks != null && _rig != null
            ? _landmarkDiscovery.MinimapRangeM(110f, _rig.Config.ToDirection(PlayerPosition()), _landmarks, _rig.Config.Radius)
            : 110f;
        internal string LandmarkPromptForTests => LandmarkInteractPromptText();
        internal void SetLandmarkLodQualityForTests(float scale) => _landmarkLodQualityScale = scale;
        internal void StepLandmarksForTests() => StepLandmarks(PlayerPosition());
        internal Cosmimera.Net.Runtime.Model.AuthoritativeDungeonSyncHost DungeonSyncHostForTests => _dungeonSyncHost;
        internal Cosmimera.Net.Runtime.Model.AuthoritativeDungeonSyncClient DungeonSyncClientForTests => _dungeonSyncClient;
        internal Cosmimera.Net.NetRoomHost NetHostForTests => _netHost;
        internal Cosmimera.Net.NetRoomClient NetClientForTests => _netClient;
        internal Cosmimera.Net.Runtime.Model.CoopBattleAuthority NetCoopBattleForTests => _netCoopBattle;
        internal IReadOnlyList<CombatFeedback.WindupTelegraphSnapshot> WindupTelegraphsForTests =>
            _windupTelegraphBuffer.ToArray();

        internal int StartListenServerForTests(Cosmimera.Net.RoomGameMode mode = Cosmimera.Net.RoomGameMode.CoOp)
        {
            string planetId = _setup.PlanetType != null ? _setup.PlanetType.Id : "mineral_planet";
            _netHost = new Cosmimera.Net.NetRoomHost(
                Cosmimera.Net.NetSessionRole.ListenServer,
                "TestCoop",
                "Host",
                0,
                mode,
                planetId,
                _setup.Seed,
                Cosmimera.Net.NetRoomInfo.MaxSupportedPlayers,
                RunPlanner.GeneratorVersion,
                RoomDataHash);
            AttachHostAuthoritativeSubsystems(planetId, _setup.Seed, mode);
            RegisterActiveTrialDungeonSync();
            return _netHost.BoundPort;
        }

        internal bool ConnectClientForTests(string host, int port, string playerName, out string error)
        {
            var req = new Cosmimera.Net.HandshakeRequest(
                playerName,
                Cosmimera.Net.NetRoomInfo.CurrentProtocolVersion,
                RunPlanner.GeneratorVersion,
                RoomDataHash);
            if (Cosmimera.Net.NetRoomClient.TryConnect(host, port, req, out Cosmimera.Net.NetRoomClient client, out error))
            {
                _netClient = client;
                _dungeonSyncClient = null;
                _dungeonSyncClientHooked = false;
                _dungeonSyncRequestedForCurrentTrial = false;
                _dungeonSyncClientAnchorLocalMs = 0L;
                return true;
            }

            return false;
        }

        internal void WarnDungeonRoomForTests(int room, float3 targetDir, int leadMs = 1500, int durationMs = 2000)
        {
            PlanetSize size = _setup.IsLobbyPlanet && _trial != null ? _trial.Spec.MinSize : CurrentPlanetSize();
            _encounter.SetHazardNavigation(_trial.Geometry,
                _trial.Maze ? _surface.MazeSealed : _trial.Progress.ArenaSealed,
                _rig.Character.WalkSpeedMps, size);
            _encounter.WarnDungeonRoom(room, targetDir, _nowMs, leadMs, durationMs, size);
            SyncActiveDungeonWarningToHost();
        }

        internal void DisposeMultiplayerForTests() => DisposeMultiplayerRoom();
        internal TrialProgress TrialProgressForTests => _trial?.Progress;
        internal bool IsTrialArenaSealedForTests => _trial != null && (_trial.Maze ? _surface.MazeSealed : _surface.InteriorSealed);
        internal SurfaceFeatureLayout SurfaceFeaturesForTests => _surfaceFeatureLayout;
        internal LandformFeatureView LandformFeatureViewForTests => _landformFeatureView;
        internal float LandformFootingScaleForTests => _landformFootingMoveScale;
        internal CanyonFloodStage CanyonFloodStageForTests => _canyonFloodStage;
        internal float RiverFordDepthForTests => _riverFordDepthM;
        internal string TerrainIdAtForTests(float3 dir) => _terrainAt != null ? _terrainAt(dir).Id : null;
        internal string HabitatAtForTests(float3 dir) => _habitatAt != null ? _habitatAt(dir) : null;
        internal Cosmimera.Planet.PlanetTemplates TemplatesForTests => _rig != null ? _rig.Templates : null;
        internal ScatterField ScatterFieldForTests => _scatterField;
        internal GrassField GrassFieldForTests => _grassField;

        private readonly Dictionary<MeshRenderer, Material> _savedTerrainMaterials = new Dictionary<MeshRenderer, Material>();
        private readonly List<Renderer> _hiddenVegetationRenderers = new List<Renderer>();

        /// <summary>Toggles vegetation layers and optionally overrides terrain materials for bare-silhouette inspection (P3-46, P3-49).</summary>
        /// <remarks>
        /// Pre: Configure ran.
        /// Post: when overrideTerrainMaterial is null, restores any previously saved chunk materials and hidden scatter renderers.
        /// Side effects: toggles grass/scatter/far-scenery enabled flags, scatter child renderer visibility, and terrain MeshRenderer materials.
        /// </remarks>
        internal void SetVegetationAndMaterialForSilhouetteTests(bool showVegetation, Material overrideTerrainMaterial = null)
        {
            if (_grassField != null) _grassField.enabled = showVegetation;
            if (_scatterField != null) _scatterField.enabled = showVegetation;
            var far = GetComponent<FarScenery>();
            if (far != null) far.enabled = showVegetation;

            if (!showVegetation)
            {
                _hiddenVegetationRenderers.Clear();
                for (int i = 0; i < transform.childCount; i++)
                {
                    Transform child = transform.GetChild(i);
                    if (child == null || !child.name.StartsWith("Scatter_")) continue;
                    foreach (Renderer r in child.GetComponentsInChildren<Renderer>(true))
                    {
                        if (r != null && r.enabled)
                        {
                            r.enabled = false;
                            _hiddenVegetationRenderers.Add(r);
                        }
                    }
                }
            }
            else if (_hiddenVegetationRenderers.Count > 0)
            {
                for (int i = 0; i < _hiddenVegetationRenderers.Count; i++)
                {
                    if (_hiddenVegetationRenderers[i] != null) _hiddenVegetationRenderers[i].enabled = true;
                }
                _hiddenVegetationRenderers.Clear();
            }

            if (_rig?.Terrain == null) return;
            if (overrideTerrainMaterial != null)
            {
                foreach (MeshRenderer r in _rig.Terrain.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (r == null) continue;
                    if (!_savedTerrainMaterials.ContainsKey(r)) _savedTerrainMaterials[r] = r.sharedMaterial;
                    r.sharedMaterial = overrideTerrainMaterial;
                }
            }
            else if (_savedTerrainMaterials.Count > 0)
            {
                foreach (KeyValuePair<MeshRenderer, Material> kv in _savedTerrainMaterials)
                {
                    if (kv.Key != null) kv.Key.sharedMaterial = kv.Value;
                }
                _savedTerrainMaterials.Clear();
            }
        }

        private void RenderCameraTo(string path)
        {
            var rt = new RenderTexture(1280, 720, 24) { antiAliasing = CaptureSamplesForTests };
            var texture = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            RenderTexture previous = RenderTexture.active;
            try
            {
                _rig.Camera.targetTexture = rt;
                _rig.Camera.Render();
                RenderTexture.active = rt;
                texture.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                texture.Apply();
                System.IO.File.WriteAllBytes(path, texture.EncodeToPNG());
            }
            finally
            {
                _rig.Camera.targetTexture = null;
                RenderTexture.active = previous;
                Destroy(texture);
                Destroy(rt);
            }
        }
    }
}
#endif
