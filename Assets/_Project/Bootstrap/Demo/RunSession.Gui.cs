using Cosmimera.Combat;
using Cosmimera.WorldGen;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class RunSession
    {
        private void OnGUI()
        {
            if (_rig == null || _ended)
            {
                return;
            }

            _label ??= new GUIStyle(GUI.skin.label) { fontSize = 18, richText = true };
            _weatherLabel ??= new GUIStyle(_label) { fontSize = 14, wordWrap = true };
            _worldBarLabelStyle ??= new GUIStyle(_label) { fontSize = 14, alignment = TextAnchor.MiddleCenter };
            if (!_started)
            {
                return;
            }

            if (Event.current.type == EventType.Repaint)
            {
                DrawWorldBars();
                _feedback?.DrawFloatingTexts(_rig.Camera);
                _hitFeel?.DrawOverlay();
                DrawLockMarker();
            }

            if (_journal != null)
            {
                _journal.Draw(DrawJournal, CloseJournal);
            }
        }

        // REQ: combat.md#指定目標 (D0-W4). Drawn for idle targets too (DrawWorldBars skips those), above where the HP bar
        // and name sit, so the lock is visible before the fight starts.
        private void DrawLockMarker()
        {
            Vector3 head;
            if (_lockedObjectId >= 0)
            {
                // Over the top of the hit sphere: the drawn object roughly fills it.
                head = (Vector3)_lockedObject.Center +
                    (Vector3)_rig.Config.ToDirection(_lockedObject.Center) * (_lockedObject.HitRadiusM + 0.3f);
            }
            else if (_lockedTarget >= 0 && _views[_lockedTarget].Root.gameObject.activeSelf)
            {
                EncounterUnit u = _encounter.Units[_lockedTarget];
                head = (Vector3)u.Position + (Vector3)_rig.Config.ToDirection(u.Position) * (u.BodyRadiusM * 2.6f + 0.3f);
            }
            else
            {
                return;
            }

            Vector3 sp = _rig.Camera.WorldToScreenPoint(head);
            if (sp.z <= 0f)
            {
                return;
            }

            _markerStyle ??= new GUIStyle(_label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 28,
                normal = { textColor = new Color(1f, 0.85f, 0.2f) },
            };
            GUI.Label(new Rect(sp.x - 20, Screen.height - sp.y - 58, 40, 32), "▼", _markerStyle);
        }

        private void DrawWorldBars()
        {
            Camera cam = _rig.Camera;
            foreach (EncounterUnit u in _encounter.Units)
            {
                // Units whose view was disposed (finished trainer and trial battles) stay in the encounter.
                if (!_views.TryGetValue(u.Id, out ICreatureView barView) || !barView.Root.gameObject.activeSelf)
                {
                    continue;
                }

                bool wild = u.Side == EncounterSide.Wild;
                string affixPlate = null;
                bool plated = wild && !u.Combatant.IsFainted && _trial != null &&
                    _trial.EliteAffixPlates.TryGetValue(u.Id, out affixPlate);
                // An affixed elite shows its plate before the fight too, so "推門 → 遇敵" reads what is waiting.
                if (wild && !u.Engaged && !u.Combatant.IsFainted && !plated)
                {
                    continue;
                }

                Vector3 head = (Vector3)u.Position + (Vector3)_rig.Config.ToDirection(u.Position) * (u.BodyRadiusM * 2.6f + 0.3f);
                Vector3 sp = cam.WorldToScreenPoint(head);
                if (sp.z <= 0f || sp.z > 60f)
                {
                    continue;
                }

                if (plated)
                {
                    _affixPlateStyle ??= new GUIStyle(_worldBarLabelStyle)
                    {
                        fontSize = 13,
                        fontStyle = FontStyle.Bold,
                        normal = { textColor = new Color(1f, 0.74f, 0.28f) },
                    };
                    GUI.Label(new Rect(sp.x - 160, Screen.height - sp.y - 44, 320, 20), affixPlate, _affixPlateStyle);
                    if (!u.Engaged)
                    {
                        GUI.Label(new Rect(sp.x - 120, Screen.height - sp.y - 24, 240, 22), _copy.Name(u.Def.Id),
                            _worldBarLabelStyle);
                        continue;
                    }
                }

                var rect = new Rect(sp.x - 40, Screen.height - sp.y, 80, 8);
                GUI.DrawTexture(rect, Texture2D.blackTexture);
                float frac = u.Combatant.Hp / (float)u.Combatant.MaxHp;
                Color old = GUI.color;
                GUI.color = wild ? new Color(0.9f, 0.25f, 0.2f) : new Color(0.3f, 0.85f, 0.35f);
                GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width * frac, rect.height), Texture2D.whiteTexture);
                GUI.color = old;
                string name = _copy.Name(u.Def.Id);
                if (wild && RoleOf(_wild[u.Id]) == SpawnRole.Boss)
                {
                    name = _copy.Epithet(_plan.PlanetTypeId, (int)(_plan.Seed % 3)) + name;
                }

                if (u.Combatant.IsFainted)
                {
                    name += " · " + _copy.Ui("ui.hud.knocked_out");
                }

                GUI.Label(new Rect(sp.x - 120, Screen.height - sp.y - 24, 240, 22), name, _worldBarLabelStyle);
            }
        }
    }
}
