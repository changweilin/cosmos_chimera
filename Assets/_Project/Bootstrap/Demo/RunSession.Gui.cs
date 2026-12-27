using Cosmimera.Bootstrap.Demo.UI;
using Cosmimera.Combat;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class RunSession
    {
        private bool _worldLabelsReady;

        // IMGUI and the Toolkit HUD maintain separate font caches. Prime the world labels
        // during loading, including the bold capture percentage and alert popups.
        private void PrepareWorldLabels()
        {
            var names = new System.Text.StringBuilder("!?0123456789% · 需擊倒後收服失衡 +");
            names.Append(_copy.Ui("ui.vessel." + VesselKey(_vessel)));
            var species = new System.Collections.Generic.HashSet<string>();
            foreach (var spawn in _plan.Spawns)
                if (species.Add(spawn.CreatureId)) names.Append(_copy.Name(spawn.CreatureId));

            string text = names.ToString();
            var style = new GUIStyle(_worldBarLabelStyle) { fontSize = 13, fontStyle = FontStyle.Bold };
            var rect = new Rect(0, 0, Screen.width, 22);
            Color previous = GUI.color;
            try
            {
                GUI.color = Color.clear;
                GUI.Label(rect, text, style);
                GUI.Label(rect, text, _worldBarLabelStyle);
                style.fontSize = 21;
                GUI.Label(rect, "!?-0123456789 CRITMISSSTAGGER", style);
                style.fontSize = 16;
                GUI.Label(rect, "!?-0123456789 CRITMISSSTAGGER", style);
                _worldLabelsReady = true;
            }
            finally
            {
                GUI.color = previous;
            }
        }

        private void OnGUI()
        {
            if (_rig == null || _ended)
            {
                return;
            }

            _label ??= new GUIStyle(GUI.skin.label) { fontSize = 18, richText = true };
            _weatherLabel ??= new GUIStyle(_label) { fontSize = 14, wordWrap = true };
            _worldBarLabelStyle ??= new GUIStyle(_label) { fontSize = 14, alignment = TextAnchor.MiddleCenter };
            if (!_worldLabelsReady && _plan != null && Event.current.type == EventType.Repaint)
                PrepareWorldLabels();
            if (!_started)
            {
                return;
            }

            if (Event.current.type == EventType.Repaint)
            {
                DrawWorldBars();
                DrawOxygenHud();
                _feedback?.DrawFloatingTexts(_rig.Camera);
                _hitFeel?.DrawOverlay();
                DrawSolarFlareGlare();
                DrawLockMarker();
            }

            if (_journal != null)
            {
                _journal.Draw(DrawJournal, CloseJournal);
            }
        }

        private void DrawSolarFlareGlare()
        {
            if (_encounter == null || !_encounter.IsSolarFlareFlashing || IsInsideAnyInterior)
            {
                return;
            }

            // REQ: weather.md#屬性 (P3-34) — 0.5 s full-screen glare pulse every 20 s during SolarFlare.
            float elapsed01 = math.clamp((_nowMs % 20000L) / 500f, 0f, 1f);
            float alpha = (1f - elapsed01 * elapsed01) * 0.78f;
            if (alpha <= 0.01f)
            {
                return;
            }

            Color prev = GUI.color;
            GUI.color = new Color(1f, 0.96f, 0.82f, alpha);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = prev;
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
            if (_lockedTarget >= 0 && _views.TryGetValue(_lockedTarget, out ICreatureView lv) && lv.Root.gameObject.activeSelf)
            {
                EncounterUnit lu = _encounter.Units[_lockedTarget];
                string habitGlyph = lu.Engaged ? "!" : (lu.Individual == null ? "·" : lu.Individual.Habit switch
                {
                    Habit.Aggressive or Habit.Territorial or Habit.Dominant => "!",
                    Habit.Vigilant or Habit.Avoidant => "?",
                    _ => "·",
                });
                string scoutLine = $"LV{lu.Level} {habitGlyph}";
                if (_utilities != null && _utilities.Contains(FieldUtility.ScoutPotential))
                {
                    int minResist = 0;
                    Element weakElem = Element.Metal;
                    bool hasWeak = false;
                    for (int e = 0; e <= (int)Element.Shadow; e++)
                    {
                        int res = lu.Combatant.EffectiveResistPercent((Element)e, _nowMs);
                        if (res < minResist)
                        {
                            minResist = res;
                            weakElem = (Element)e;
                            hasWeak = true;
                        }
                    }
                    if (hasWeak)
                    {
                        scoutLine += " 弱:" + _copy.Element(weakElem.ToString());
                    }
                }

                _worldBarShadowStyle ??= new GUIStyle(_worldBarLabelStyle)
                {
                    normal = { textColor = new Color(0.05f, 0.07f, 0.10f, 0.88f) },
                };
                var scoutRect = new Rect(sp.x - 110, Screen.height - sp.y - 78, 220, 20);
                GUI.Label(new Rect(scoutRect.x + 1f, scoutRect.y + 1f, scoutRect.width, scoutRect.height), scoutLine, _worldBarShadowStyle);
                GUI.Label(scoutRect, scoutLine, _worldBarLabelStyle);
            }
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
                bool hasAlertCue = wild && !u.Combatant.IsFainted && !u.Engaged &&
                    (u.AlertState != AlertState.Unaware || u.AlertGauge > 0);
                // An affixed elite shows its plate before the fight too, and alerted/suspicious wilds show ? / ! cues.
                if (wild && !u.Engaged && !u.Combatant.IsFainted && !plated && !hasAlertCue)
                {
                    continue;
                }

                Vector3 head = (Vector3)u.Position + (Vector3)_rig.Config.ToDirection(u.Position) * (u.BodyRadiusM * 2.6f + 0.3f);
                Vector3 sp = cam.WorldToScreenPoint(head);
                if (sp.z <= 0f || sp.z > 60f)
                {
                    continue;
                }

                if (hasAlertCue)
                {
                    _worldBarShadowStyle ??= new GUIStyle(_worldBarLabelStyle)
                    {
                        normal = { textColor = new Color(0.05f, 0.07f, 0.10f, 0.88f) },
                    };
                    string glyph = u.AlertState == AlertState.Alerted ? "!" : "?";
                    Color oldCue = GUI.color;
                    GUI.color = u.AlertState == AlertState.Alerted ? new Color(1f, 0.32f, 0.28f) : new Color(1f, 0.84f, 0.24f);
                    var cueRect = new Rect(sp.x - 20, Screen.height - sp.y - 44, 40, 22);
                    GUI.Label(new Rect(cueRect.x + 1f, cueRect.y + 1f, cueRect.width, cueRect.height), glyph, _worldBarShadowStyle);
                    GUI.Label(cueRect, glyph, _worldBarLabelStyle);
                    GUI.color = oldCue;
                    if (_balance != null && _balance.StealthEncounter.AlertThreshold > 0)
                    {
                        float alertFrac = Mathf.Clamp01(u.AlertGauge / (float)_balance.StealthEncounter.AlertThreshold);
                        var alertTrack = new Rect(sp.x - 24, Screen.height - sp.y - 22, 48, 4);
                        GUI.DrawTexture(alertTrack, UiProceduralArt.WorldBarTrackTexture());
                        if (alertFrac > 0.02f)
                        {
                            Color prevBar = GUI.color;
                            GUI.color = u.AlertState == AlertState.Alerted ? new Color(1f, 0.32f, 0.28f) : new Color(1f, 0.84f, 0.24f);
                            GUI.DrawTexture(new Rect(alertTrack.x + 1, alertTrack.y + 1, (alertTrack.width - 2) * alertFrac, 2), Texture2D.whiteTexture);
                            GUI.color = prevBar;
                        }
                    }

                    if (!plated)
                    {
                        continue;
                    }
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
                _worldBarShadowStyle ??= new GUIStyle(_worldBarLabelStyle)
                {
                    normal = { textColor = new Color(0.05f, 0.07f, 0.10f, 0.88f) },
                };
                float captureRateY = rect.y + rect.height + 3f;
                if (wild && u.Engaged && !u.Combatant.IsFainted)
                {
                    float staggerFrac = _encounter.UnitStaggerFraction(u.Id, _nowMs);
                    bool isStaggered = u.IsStaggered(_nowMs);
                    if (staggerFrac > 0.005f || isStaggered)
                    {
                        var staggerRect = new Rect(rect.x, rect.y + rect.height + 2f, rect.width, 4f);
                        GUI.DrawTexture(staggerRect, UiProceduralArt.WorldBarTrackTexture());
                        float fillW = (staggerRect.width - 2f) * Mathf.Clamp01(isStaggered ? 1f : staggerFrac);
                        if (fillW > 0.5f)
                        {
                            GUI.color = isStaggered ? new Color(1f, 0.88f, 0.40f) : new Color(0.95f, 0.79f, 0.30f);
                            GUI.DrawTexture(new Rect(staggerRect.x + 1f, staggerRect.y + 1f, fillW, staggerRect.height - 2f), Texture2D.whiteTexture);
                            GUI.color = old;
                        }
                        captureRateY = staggerRect.y + 6f;
                        if (isStaggered)
                        {
                            var stagRect = new Rect(sp.x - 80, staggerRect.y + 5f, 160, 18);
                            GUI.Label(new Rect(stagRect.x + 1f, stagRect.y + 1f, stagRect.width, stagRect.height), "失衡 +25%", _worldBarShadowStyle);
                            GUI.Label(stagRect, "失衡 +25%", _worldBarLabelStyle);
                            captureRateY = stagRect.y + 18f;
                        }
                    }
                }

                if (wild && !u.IsTrainerOwned && math.distance(u.Position, PlayerPosition()) <= CaptureReachM &&
                    (u.Combatant.IsFainted || u.Id == _lockedTarget || u.Engaged || (_rig.Character != null && _rig.Character.IsCrouching)))
                {
                    bool bossOrMythic = (_wild.TryGetValue(u.Id, out WildInfo wildEntry) && RoleOf(wildEntry) == SpawnRole.Boss) || u.Def.IsMythic;
                    string rateText;
                    Color rateColor;
                    if (bossOrMythic && !u.Combatant.IsFainted)
                    {
                        rateText = "需擊倒後收服";
                        rateColor = new Color(0.94f, 0.36f, 0.32f);
                    }
                    else
                    {
                        int chance = EstimateCaptureChancePercent(u.Id);
                        rateText = $"{chance}% · {_copy.Ui("ui.vessel." + VesselKey(_vessel))}";
                        rateColor = chance >= 70 ? new Color(0.36f, 0.86f, 0.56f)
                            : (chance >= 40 ? new Color(0.96f, 0.78f, 0.28f) : new Color(0.94f, 0.36f, 0.32f));
                    }

                    var rateRect = new Rect(sp.x - 90, captureRateY, 180, 20);
                    GUI.Label(new Rect(rateRect.x + 1f, rateRect.y + 1f, rateRect.width, rateRect.height), rateText, _worldBarShadowStyle);
                    _affixPlateStyle ??= new GUIStyle(_worldBarLabelStyle)
                    {
                        fontSize = 13,
                        fontStyle = FontStyle.Bold,
                    };
                    Color prevPlateCol = _affixPlateStyle.normal.textColor;
                    _affixPlateStyle.normal.textColor = rateColor;
                    GUI.Label(rateRect, rateText, _affixPlateStyle);
                    _affixPlateStyle.normal.textColor = prevPlateCol;
                }
                string name = _copy.Name(u.Def.Id);
                if (wild && !u.IsTrainerOwned && _wild.TryGetValue(u.Id, out WildInfo nameWild) && RoleOf(nameWild) == SpawnRole.Boss)
                {
                    name = _copy.Epithet(_plan.PlanetTypeId, (int)(_plan.Seed % 3)) + name;
                }
                else if (wild && u.IsElite && !u.IsBoss)
                {
                    name = "◈ 菁英 " + name;
                }

                if (u.Combatant.IsFainted)
                {
                    name += " · " + _copy.Ui("ui.hud.knocked_out");
                }

                var nameRect = new Rect(sp.x - 120, Screen.height - sp.y - 24, 240, 22);
                GUI.Label(new Rect(nameRect.x + 1f, nameRect.y + 1f, nameRect.width, nameRect.height), name, _worldBarShadowStyle);
                GUI.Label(nameRect, name, _worldBarLabelStyle);
            }
        }
    }
}
