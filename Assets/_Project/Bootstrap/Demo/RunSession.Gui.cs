using Cosmimera.Bootstrap.Demo.UI;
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
            _markerShadowStyle ??= new GUIStyle(_markerStyle)
            {
                normal = { textColor = new Color(0.06f, 0.08f, 0.11f, 0.85f) },
            };
            var markerRect = new Rect(sp.x - 20, Screen.height - sp.y - 58, 40, 32);
            GUI.Label(new Rect(markerRect.x + 1f, markerRect.y + 1.5f, markerRect.width, markerRect.height), "▼", _markerShadowStyle);
            GUI.Label(markerRect, "▼", _markerStyle);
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

                var rect = new Rect(sp.x - 43, Screen.height - sp.y, 86, 10);
                GUI.DrawTexture(rect, UiProceduralArt.WorldBarTrackTexture());
                float frac = Mathf.Clamp01(u.Combatant.Hp / (float)u.Combatant.MaxHp);
                Color old = GUI.color;
                Color fillCol = wild
                    ? new Color(0.86f, 0.26f, 0.22f)
                    : (frac <= 0.20f ? new Color(0.84f, 0.26f, 0.22f) : (frac <= 0.50f ? new Color(0.90f, 0.68f, 0.22f) : new Color(0.36f, 0.78f, 0.52f)));
                var fillRect = new Rect(rect.x + 2, rect.y + 2, (rect.width - 4) * frac, rect.height - 4);
                if (fillRect.width > 0.5f)
                {
                    GUI.color = fillCol;
                    GUI.DrawTexture(fillRect, Texture2D.whiteTexture);
                    GUI.color = Color.white;
                    GUI.DrawTexture(fillRect, UiProceduralArt.BarSheenTexture());
                }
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

                _worldBarShadowStyle ??= new GUIStyle(_worldBarLabelStyle)
                {
                    normal = { textColor = new Color(0.05f, 0.07f, 0.10f, 0.88f) },
                };
                var nameRect = new Rect(sp.x - 120, Screen.height - sp.y - 24, 240, 22);
                GUI.Label(new Rect(nameRect.x + 1f, nameRect.y + 1f, nameRect.width, nameRect.height), name, _worldBarShadowStyle);
                GUI.Label(nameRect, name, _worldBarLabelStyle);
            }
        }
    }
}
