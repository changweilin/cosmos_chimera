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
        private void SyncWorldOverlaysHud()
        {
            if (_hud == null || _rig == null || _rig.Camera == null || Screen.width <= 0 || Screen.height <= 0)
            {
                return;
            }

            Vector2 panelSize = _hud.PanelLayoutSize();
            float scaleX = panelSize.x / Screen.width;
            float scaleY = panelSize.y / Screen.height;
            Camera cam = _rig.Camera;

            SyncWorldBarsHud(cam, scaleX, scaleY);
            SyncOxygenHud(cam, scaleX, scaleY);
            SyncFloatingTextsHud(cam, scaleX, scaleY);
            SyncLockMarkerHud(cam, scaleX, scaleY);

            float vignetteAlpha = _hitFeel != null ? _hitFeel.VignetteAlpha : 0f;
            Texture2D vignetteTex = vignetteAlpha > 0.005f ? _hitFeel.GetOrBuildVignetteTexture() : null;
            float flareAlpha = 0f;
            if (_encounter != null && _encounter.IsSolarFlareFlashing && !IsInsideAnyInterior)
            {
                // REQ: weather.md#屬性 (P3-34) — 0.5 s full-screen glare pulse every 20 s during SolarFlare.
                float elapsed01 = math.clamp((_nowMs % 20000L) / 500f, 0f, 1f);
                flareAlpha = (1f - elapsed01 * elapsed01) * 0.78f;
            }
            _hud.SetScreenOverlays(vignetteAlpha, vignetteTex, flareAlpha);
        }

        private void SyncFloatingTextsHud(Camera cam, float scaleX, float scaleY)
        {
            _hudFloatingTextBuffer.Clear();
            if (_feedback != null && _feedback.CopyFloatingTexts(_hudFloatingSnapshotBuffer) > 0)
            {
                for (int i = 0; i < _hudFloatingSnapshotBuffer.Count; i++)
                {
                    CombatFeedback.FloatingTextSnapshot s = _hudFloatingSnapshotBuffer[i];
                    Vector3 sp = cam.WorldToScreenPoint((Vector3)s.WorldPos);
                    if (sp.z <= 0f)
                    {
                        continue;
                    }

                    _hudFloatingTextBuffer.Add(new GameHudView.FloatingTextDisplay(
                        sp.x * scaleX,
                        (Screen.height - sp.y) * scaleY,
                        s.Text,
                        s.Color,
                        s.Alpha,
                        s.Large));
                }
            }

            _hud.SetFloatingTexts(_hudFloatingTextBuffer);
        }

        // REQ: combat.md#指定目標 (D0-W4). Drawn for idle targets too (SyncWorldBarsHud skips those), above where the HP bar
        // and name sit, so the lock is visible before the fight starts.
        private void SyncLockMarkerHud(Camera cam, float scaleX, float scaleY)
        {
            Vector3 head;
            if (_lockedObjectId >= 0)
            {
                // Over the top of the hit sphere: the drawn object roughly fills it.
                head = (Vector3)_lockedObject.Center +
                    (Vector3)_rig.Config.ToDirection(_lockedObject.Center) * (_lockedObject.HitRadiusM + 0.3f);
            }
            else if (_lockedTarget >= 0 && _views.TryGetValue(_lockedTarget, out ICreatureView lockedView) &&
                lockedView.Root.gameObject.activeSelf)
            {
                EncounterUnit u = _encounter.Units[_lockedTarget];
                head = (Vector3)u.Position + (Vector3)_rig.Config.ToDirection(u.Position) * (u.BodyRadiusM * 2.6f + 0.3f);
            }
            else
            {
                _hud.SetLockMarker(false, 0f, 0f, null);
                return;
            }

            Vector3 sp = cam.WorldToScreenPoint(head);
            if (sp.z <= 0f)
            {
                _hud.SetLockMarker(false, 0f, 0f, null);
                return;
            }

            string scoutLine = string.Empty;
            if (_lockedTarget >= 0 && _views.TryGetValue(_lockedTarget, out ICreatureView lv) && lv.Root.gameObject.activeSelf)
            {
                EncounterUnit lu = _encounter.Units[_lockedTarget];
                string habitGlyph = lu.Engaged ? "!" : (lu.Individual == null ? "·" : lu.Individual.Habit switch
                {
                    Habit.Aggressive or Habit.Territorial or Habit.Dominant => "!",
                    Habit.Vigilant or Habit.Avoidant => "?",
                    _ => "·",
                });
                scoutLine = $"LV{lu.Level} {habitGlyph}";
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
            }

            _hud.SetLockMarker(true, sp.x * scaleX, (Screen.height - sp.y - 78f) * scaleY, scoutLine);
        }

        private void SyncWorldBarsHud(Camera cam, float scaleX, float scaleY)
        {
            _hudWorldBarBuffer.Clear();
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

                float panelLeft = sp.x * scaleX;
                float panelTop = (Screen.height - sp.y - 44f) * scaleY;

                string alertGlyph = string.Empty;
                bool alertEngaged = false;
                float alertFrac = -1f;
                if (hasAlertCue)
                {
                    alertEngaged = u.AlertState == AlertState.Alerted;
                    alertGlyph = alertEngaged ? "!" : "?";
                    if (_balance != null && _balance.StealthEncounter.AlertThreshold > 0)
                    {
                        alertFrac = Mathf.Clamp01(u.AlertGauge / (float)_balance.StealthEncounter.AlertThreshold);
                    }

                    if (!plated)
                    {
                        _hudWorldBarBuffer.Add(new GameHudView.WorldBarDisplay(
                            panelLeft, panelTop, alertGlyph, alertEngaged, alertFrac,
                            string.Empty, string.Empty, false, 0f, wild, false, 0f, false, string.Empty, Color.white));
                        continue;
                    }
                }

                if (plated && !u.Engaged)
                {
                    _hudWorldBarBuffer.Add(new GameHudView.WorldBarDisplay(
                        panelLeft, panelTop, alertGlyph, alertEngaged, alertFrac,
                        affixPlate, _copy.Name(u.Def.Id), false, 0f, wild, false, 0f, false, string.Empty, Color.white));
                    continue;
                }

                float hpFrac = u.Combatant.MaxHp > 0 ? Mathf.Clamp01(u.Combatant.Hp / (float)u.Combatant.MaxHp) : 0f;
                bool showStagger = false;
                float staggerFrac = 0f;
                bool isStaggered = false;
                if (wild && u.Engaged && !u.Combatant.IsFainted)
                {
                    staggerFrac = _encounter.UnitStaggerFraction(u.Id, _nowMs);
                    isStaggered = u.IsStaggered(_nowMs);
                    showStagger = staggerFrac > 0.005f || isStaggered;
                }

                string captureText = string.Empty;
                Color captureColor = Color.white;
                if (wild && !u.IsTrainerOwned && math.distance(u.Position, PlayerPosition()) <= CaptureReachM &&
                    (u.Combatant.IsFainted || u.Id == _lockedTarget || u.Engaged || (_rig.Character != null && _rig.Character.IsCrouching)))
                {
                    bool bossOrMythic = (_wild.TryGetValue(u.Id, out WildInfo wildEntry) && RoleOf(wildEntry) == SpawnRole.Boss) || u.Def.IsMythic;
                    if (bossOrMythic && !u.Combatant.IsFainted)
                    {
                        captureText = "需擊倒後收服";
                        captureColor = new Color(0.94f, 0.36f, 0.32f);
                    }
                    else
                    {
                        int chance = EstimateCaptureChancePercent(u.Id);
                        captureText = $"{chance}% · {_copy.Ui("ui.vessel." + VesselKey(_vessel))}";
                        captureColor = chance >= 70 ? new Color(0.36f, 0.86f, 0.56f)
                            : (chance >= 40 ? new Color(0.96f, 0.78f, 0.28f) : new Color(0.94f, 0.36f, 0.32f));
                    }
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

                _hudWorldBarBuffer.Add(new GameHudView.WorldBarDisplay(
                    panelLeft, (Screen.height - sp.y - 24f) * scaleY,
                    alertGlyph, alertEngaged, alertFrac,
                    plated ? affixPlate : string.Empty,
                    name, true, hpFrac, wild,
                    showStagger, staggerFrac, isStaggered,
                    captureText, captureColor));
            }

            _hud.SetWorldBars(_hudWorldBarBuffer);
        }
    }
}
