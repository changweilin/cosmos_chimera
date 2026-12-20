using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// PA-16-04 (stacked on PA-01 v2 single-mesh architecture) sculpted Clash-style procedural 3D creature builder.
    /// Strictly unarmed creature body: consolidates the entire creature into 1 vertex-coloured Mesh + 1 cached shared
    /// Material (1 Draw Call, zero per-instance Material allocation; ShowFainted uses MaterialPropertyBlock).
    /// Upgrades primitives to a 4-ring sculpted Loft torso (broad chest, tapered waist), quadratic Bezier tapered
    /// horns & tail, 3-segment folded airfoil wing membranes, and recessed eye sockets with dual-layer iris + diamond catchlight.
    /// </summary>
    internal sealed class ProceduralCreatureViewFactory : ICreatureViewFactory
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        internal static readonly Color FaintedCelTint = new Color(0.56f, 0.58f, 0.64f, 1f);

        private readonly Shader _toonShader;
        private Material _sharedStandardMat;
        private Material _sharedBossMat;

        public ProceduralCreatureViewFactory(Shader toonShader)
        {
            _toonShader = toonShader;
        }

        /// <inheritdoc/>
        public ICreatureView Create(in CreatureViewRequest request)
        {
            Contract.Requires(request.Def != null, "def required");
            float diameter = PlaceholderCreatureViewFactory.Scale(request);
            float r = diameter * 0.5f;
            Element element = RunPlanner.MainElement(request.Def);
            Color primary = PlaceholderCreatureViewFactory.CoatColor(request);
            Color belly = HueShiftShade(Color.Lerp(primary, Color.white, 0.44f), 1.05f, +0.02f);
            Color accent = Color.Lerp(primary, Color.white, 0.36f);
            Color dark = HueShiftShade(primary, 0.50f, -0.05f);
            Color irisColor = request.Role == SpawnRole.Elite
                ? new Color(1f, 0.16f, 0.14f)
                : HueShiftShade(Color.Lerp(accent, new Color(0.95f, 0.78f, 0.25f), 0.35f), 0.88f, +0.08f);

            var root = new GameObject((request.Ally ? "Ally " : "Wild ") + request.Def.Id);
            Mesh mesh = BuildSculptedMesh(request, r, element, primary, belly, accent, dark, irisColor);
            Material mat = GetOrCreateSharedMaterial(request.Role == SpawnRole.Boss);

            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = root.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;

            return new ProceduralView(root, mesh, renderer);
        }

        private Material GetOrCreateSharedMaterial(bool isBoss)
        {
            ref Material slot = ref (isBoss ? ref _sharedBossMat : ref _sharedStandardMat);
            if (slot != null) return slot;

            float outlineWidth = isBoss ? 0.026f : 0.020f;
            if (_toonShader != null)
            {
                Material mat = PlanetLook.CreatureMaterial(_toonShader, Color.white, outlineWidth);
                mat.SetFloat("_VertexColor", 1f);
                mat.enableInstancing = true;
                slot = mat;
                return slot;
            }

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            slot = new Material(lit) { color = Color.white, enableInstancing = true };
            return slot;
        }

        private static Mesh BuildSculptedMesh(in CreatureViewRequest request, float r, Element element,
            Color primary, Color belly, Color accent, Color dark, Color irisColor)
        {
            var part = new SceneryMeshes.Part();
            float legH = r * 0.45f;
            float torsoY = legH + r * 0.56f;
            bool winged = element == Element.Wind || element == Element.Light || element == Element.Fire;
            bool horned = request.Def.Stage >= CreatureStage.Adolescent || element == Element.Metal ||
                          element == Element.Earth || element == Element.Thunder;
            float chipL = (request.Look.Marks & InjuryMarks.ChippedHorn) != 0 ? 0.55f : 1f;

            // 1. Sculpted 4-ring Loft torso: muscular broad chest -> cinched waist -> rounded haunches
            AddSculptedLoftTorso(part, torsoY, r, primary, belly, accent, dark);

            // 2. Heroic sculpted head + brow ridge + contoured snout
            float headScale = request.Def.Stage == CreatureStage.Juvenile ? r * 0.55f : r * 0.45f;
            float headY = torsoY + r * 0.56f;
            float headZ = r * 0.80f;
            AddEllipsoid(part, new float3(0f, headY, headZ),
                new float3(headScale * 1.04f, headScale * 0.92f, headScale * 1.00f), primary, belly, 10, 7);
            AddEllipsoid(part, new float3(0f, headY - headScale * 0.16f, headZ + headScale * 0.66f),
                new float3(headScale * 0.56f, headScale * 0.36f, headScale * 0.50f), belly, dark, 8, 5);
            // Expressive brow crest for Clash Royale silhouette readability
            AddEllipsoid(part, new float3(0f, headY + headScale * 0.40f, headZ + headScale * 0.52f),
                new float3(headScale * 0.68f, headScale * 0.16f, headScale * 0.28f), accent, primary, 8, 4);

            // 3. Recessed eye sockets + dual-layer iris + faceted diamond catchlight
            float eyeSize = headScale * (request.Role == SpawnRole.Elite ? 0.25f : 0.20f);
            float eyeZ = headZ + headScale * 0.72f;
            float eyeY = headY + headScale * 0.13f;
            float eyeX = headScale * 0.43f;
            bool elite = request.Role == SpawnRole.Elite;
            AddSculptedEye(part, new float3(-eyeX, eyeY, eyeZ), eyeSize, dark, irisColor, elite);
            AddSculptedEye(part, new float3(+eyeX, eyeY, eyeZ), eyeSize, dark, irisColor, elite);

            // 4. Quadratic Bezier conical swept horns or sculpted ears (preserves InjuryMarks.ChippedHorn)
            if (horned)
            {
                float hornH = headScale * (request.Def.Stage == CreatureStage.Adult ? 1.22f : 0.84f);
                AddBezierTaperedSweep(part,
                    new float3(-headScale * 0.38f, headY + headScale * 0.62f, headZ + headScale * 0.06f),
                    new float3(-headScale * 0.72f, headY + headScale * 0.62f + hornH * 0.58f * chipL, headZ - headScale * 0.18f),
                    new float3(-headScale * 0.44f, headY + headScale * 0.62f + hornH * chipL, headZ - headScale * 0.48f * chipL),
                    headScale * 0.20f, headScale * 0.025f, dark, accent, 5, 6);
                AddBezierTaperedSweep(part,
                    new float3(+headScale * 0.38f, headY + headScale * 0.62f, headZ + headScale * 0.06f),
                    new float3(+headScale * 0.72f, headY + headScale * 0.62f + hornH * 0.58f, headZ - headScale * 0.18f),
                    new float3(+headScale * 0.44f, headY + headScale * 0.62f + hornH, headZ - headScale * 0.48f),
                    headScale * 0.20f, headScale * 0.025f, dark, accent, 5, 6);
            }
            else
            {
                AddBezierTaperedSweep(part,
                    new float3(-headScale * 0.46f, headY + headScale * 0.54f, headZ - headScale * 0.05f),
                    new float3(-headScale * 0.76f, headY + headScale * (0.85f * chipL), headZ - headScale * 0.14f),
                    new float3(-headScale * 0.90f, headY + headScale * (1.16f * chipL), headZ - headScale * 0.28f),
                    headScale * 0.24f, headScale * 0.045f, primary, accent, 4, 5);
                AddBezierTaperedSweep(part,
                    new float3(+headScale * 0.46f, headY + headScale * 0.54f, headZ - headScale * 0.05f),
                    new float3(+headScale * 0.76f, headY + headScale * 0.85f, headZ - headScale * 0.14f),
                    new float3(+headScale * 0.90f, headY + headScale * 1.16f, headZ - headScale * 0.28f),
                    headScale * 0.24f, headScale * 0.045f, primary, accent, 4, 5);
            }

            // 5. Four chunky sculpted limbs with broad paws
            float legW = r * 0.22f;
            float legX = r * 0.44f;
            float legZ = r * 0.48f;
            float3[] legBases =
            {
                new float3(-legX, torsoY - r * 0.12f, legZ),
                new float3(+legX, torsoY - r * 0.12f, legZ),
                new float3(-legX, torsoY - r * 0.12f, -legZ),
                new float3(+legX, torsoY - r * 0.12f, -legZ),
            };
            for (int i = 0; i < legBases.Length; i++)
            {
                float3 top = legBases[i];
                float kneeZ = i < 2 ? top.z + r * 0.08f : top.z - r * 0.10f;
                float3 foot = new float3(top.x, 0.05f * r, top.z + r * 0.07f);
                AddBezierTaperedSweep(part, top, new float3(top.x, legH * 0.52f, kneeZ), foot,
                    legW, legW * 0.72f, primary, dark, 4, 6);
                // Chunky sculpted paw pad
                AddEllipsoid(part, foot + new float3(0f, 0.03f * r, r * 0.05f),
                    new float3(legW * 0.92f, legW * 0.48f, legW * 1.08f), dark, dark, 6, 4);
            }

            // 6. Quadratic Bezier swept tail with sculpted tip tuft
            float tailLen = request.Def.Stage == CreatureStage.Adult ? r * 1.20f : r * 0.82f;
            float3 tailTip = new float3(0f, torsoY + r * 0.56f, -r * 0.74f - tailLen);
            AddBezierTaperedSweep(part,
                new float3(0f, torsoY + r * 0.04f, -r * 0.70f),
                new float3(0f, torsoY + r * 0.16f, -r * 0.70f - tailLen * 0.55f),
                tailTip,
                r * 0.25f, r * 0.045f, primary, accent, 6, 6);
            AddEllipsoid(part, tailTip, new float3(r * 0.11f, r * 0.13f, r * 0.18f), accent, primary, 6, 4);

            // 7. Sculpted 3-segment folded wing membranes + leading spar (zero flat boxes)
            if (winged || request.Def.Stage == CreatureStage.Adult)
            {
                AddSculptedWing(part, -1f, new float3(-r * 0.44f, torsoY + r * 0.26f, r * 0.06f), r, accent, primary, dark);
                AddSculptedWing(part, +1f, new float3(+r * 0.44f, torsoY + r * 0.26f, r * 0.06f), r, accent, primary, dark);
            }

            // 8. Role / Ally / Injury markers baked into the same single mesh
            if (request.Role == SpawnRole.Boss)
            {
                Color crown = new Color(1f, 0.72f, 0.22f);
                Color gem = new Color(1f, 0.28f, 0.18f);
                for (int s = -1; s <= 1; s++)
                {
                    float hMul = s == 0 ? 1.42f : 1.18f;
                    AddBezierTaperedSweep(part,
                        new float3(s * headScale * 0.26f, headY + headScale * 0.82f, headZ + headScale * 0.04f),
                        new float3(s * headScale * 0.34f, headY + headScale * (0.82f + 0.32f * hMul), headZ + headScale * 0.06f),
                        new float3(s * headScale * 0.40f, headY + headScale * hMul, headZ),
                        headScale * 0.13f, headScale * 0.025f, crown, s == 0 ? gem : crown, 3, 5);
                }
            }
            else if (request.Role == SpawnRole.Elite)
            {
                Color aura = new Color(0.78f, 0.12f, 0.18f);
                AddEllipsoid(part, new float3(0f, 0.03f, 0f), new float3(r * 1.15f, 0.025f, r * 1.15f), aura, dark, 12, 3);
            }

            if (request.Ally)
            {
                Color collar = new Color(0.25f, 0.95f, 0.85f);
                AddEllipsoid(part, new float3(0f, torsoY + r * 0.32f, r * 0.50f),
                    new float3(r * 0.48f, r * 0.11f, r * 0.48f), collar, collar, 10, 4);
            }

            var data = new SceneryMeshes.MeshData();
            // Retained from PA-01 v2: ground-contact / underbody cool cel AO & sunlit dorsal lift (+0% verts).
            float bodyH = math.max(0.25f, r * 2.1f);
            data.EmitSmooth(part, 0, (p, n, c) =>
            {
                float groundAO = 1f - (1f - math.smoothstep(0.0f, r * 0.45f, p.y)) * 0.18f;
                float under = math.saturate(-n.y);
                float dorsal = math.smoothstep(0.35f, 0.92f, n.y) * math.saturate(p.y / bodyH);
                float k = groundAO * (1f - under * 0.10f + dorsal * 0.08f);
                c.r = math.min(c.r * k * (1f - under * 0.05f + dorsal * 0.03f), 1.25f);
                c.g = math.min(c.g * k * (1f - under * 0.01f + dorsal * 0.015f), 1.25f);
                c.b = math.min(c.b * k * (1f + under * 0.07f - dorsal * 0.03f), 1.25f);
                return (n, c);
            });
            return data.ToMesh("ProcCreature_" + request.Def.Id);
        }

        // 4-ring Clash Royale sculpted torso: broad chest -> tapered waist -> rounded rump + chest crest.
        private static void AddSculptedLoftTorso(SceneryMeshes.Part part, float torsoY, float r,
            Color primary, Color belly, Color accent, Color dark)
        {
            const int Sides = 10;
            // 4 sculpted cross-sections from rump (-Z) to broad chest (+Z)
            float[] zOff = { -0.82f * r, -0.22f * r, +0.36f * r, +0.76f * r };
            float[] yOff = { +0.02f * r, -0.04f * r, +0.08f * r, +0.20f * r };
            float[] rx = { 0.44f * r, 0.50f * r, 0.68f * r, 0.46f * r };
            float[] ry = { 0.42f * r, 0.44f * r, 0.58f * r, 0.40f * r };
            Color[] dorsalCols = { dark, primary, accent, accent };
            Color[] ventralCols = { dark, belly, belly, belly };

            int first = part.P.Count;
            for (int ring = 0; ring < 4; ring++)
            {
                float3 centre = new float3(0f, torsoY + yOff[ring], zOff[ring]);
                for (int k = 0; k < Sides; k++)
                {
                    float a = k * math.PI * 2f / Sides;
                    float cs = math.cos(a), sn = math.sin(a);
                    // Slight dorsal spine ridge at top (sn > 0.7) for sculptural silhouette
                    float ridge = sn > 0.7f ? 1f + 0.08f * (sn - 0.7f) : 1f;
                    float3 p = centre + new float3(cs * rx[ring], sn * ry[ring] * ridge, 0f);
                    Color col = Color.Lerp(ventralCols[ring], dorsalCols[ring], sn * 0.5f + 0.5f);
                    part.Add(p, col, float2.zero);
                }
            }

            for (int ring = 0; ring < 3; ring++)
            {
                float3 mid = new float3(0f, torsoY + (yOff[ring] + yOff[ring + 1]) * 0.5f, (zOff[ring] + zOff[ring + 1]) * 0.5f);
                for (int k = 0; k < Sides; k++)
                {
                    int n = (k + 1) % Sides;
                    int a = first + ring * Sides + k;
                    int b = first + ring * Sides + n;
                    int c = first + (ring + 1) * Sides + n;
                    int d = first + (ring + 1) * Sides + k;
                    part.Tri(a, b, c, mid);
                    part.Tri(a, c, d, mid);
                }
            }

            // Rounded front and rear caps
            int rearCap = part.Add(new float3(0f, torsoY + yOff[0], zOff[0] - 0.24f * r), dark, float2.zero);
            int frontCap = part.Add(new float3(0f, torsoY + yOff[3], zOff[3] + 0.22f * r), accent, float2.zero);
            float3 core = new float3(0f, torsoY, 0f);
            for (int k = 0; k < Sides; k++)
            {
                int n = (k + 1) % Sides;
                part.Tri(rearCap, first + n, first + k, core);
                part.Tri(frontCap, first + 3 * Sides + k, first + 3 * Sides + n, core);
            }
        }

        // Recessed eye socket + sclera + dual-layer iris + faceted diamond catchlight.
        private static void AddSculptedEye(SceneryMeshes.Part part, float3 centre, float eyeR, Color socketCol, Color irisCol, bool elite)
        {
            // Recessed dark eye socket rim
            AddEllipsoid(part, centre - new float3(0f, 0f, eyeR * 0.20f),
                new float3(eyeR * 1.18f, eyeR * 1.12f, eyeR * 0.55f), socketCol, socketCol, 8, 4);
            // Outer sclera / bright base
            Color sclera = elite ? new Color(1f, 0.84f, 0.28f) : new Color(0.97f, 0.96f, 0.93f);
            AddEllipsoid(part, centre + new float3(0f, 0f, eyeR * 0.08f),
                new float3(eyeR * 0.96f, eyeR * 0.92f, eyeR * 0.62f), sclera, sclera, 8, 5);
            // Outer iris disc
            AddEllipsoid(part, centre + new float3(0f, 0f, eyeR * 0.34f),
                new float3(eyeR * 0.72f, eyeR * 0.74f, eyeR * 0.44f), irisCol, HueShiftShade(irisCol, 0.78f, -0.04f), 8, 4);
            // Deep pupil core
            Color pupil = elite ? new Color(0.32f, 0.02f, 0.04f) : new Color(0.06f, 0.06f, 0.11f);
            AddEllipsoid(part, centre + new float3(0f, 0f, eyeR * 0.52f),
                new float3(eyeR * 0.40f, eyeR * 0.46f, eyeR * 0.32f), pupil, pupil, 6, 4);
            // Faceted diamond catchlight specular gem (4-sided octahedron)
            Color glint = elite ? new Color(1f, 0.92f, 0.72f) : new Color(0.99f, 1f, 1f);
            float3 gPos = centre + new float3(eyeR * 0.24f, eyeR * 0.28f, eyeR * 0.74f);
            float gr = eyeR * 0.26f;
            int t = part.Add(gPos + new float3(0f, gr * 1.2f, 0f), glint, float2.zero);
            int b = part.Add(gPos - new float3(0f, gr * 1.2f, 0f), glint, float2.zero);
            int l = part.Add(gPos - new float3(gr, 0f, 0f), glint, float2.zero);
            int ri = part.Add(gPos + new float3(gr, 0f, 0f), glint, float2.zero);
            int f = part.Add(gPos + new float3(0f, 0f, gr * 0.9f), glint, float2.zero);
            part.Tri(t, l, f, gPos);
            part.Tri(t, f, ri, gPos);
            part.Tri(b, f, l, gPos);
            part.Tri(b, ri, f, gPos);
        }

        // 3-segment folded airfoil wing: curved leading bone spar + 3 volumetric folded membrane panels.
        private static void AddSculptedWing(SceneryMeshes.Part part, float side, float3 root, float r, Color tipCol, Color rootCol, Color darkCol)
        {
            float3 elbow = root + new float3(side * r * 0.48f, r * 0.42f, -r * 0.06f);
            float3 wrist = root + new float3(side * r * 0.92f, r * 0.58f, -r * 0.26f);
            float3 tip = root + new float3(side * r * 1.32f, r * 0.42f, -r * 0.54f);
            // Curved leading spar
            AddBezierTaperedSweep(part, root, elbow, tip, r * 0.13f, r * 0.03f, rootCol, tipCol, 5, 5);
            // 3 folded trailing feather/membrane ribs with volumetric wedge thickness
            float3[] lead = { root, elbow, wrist, tip };
            float3[] trail =
            {
                root + new float3(side * r * 0.10f, -r * 0.16f, -r * 0.34f),
                elbow + new float3(side * r * 0.06f, -r * 0.28f, -r * 0.42f),
                wrist + new float3(side * r * 0.04f, -r * 0.24f, -r * 0.46f),
                tip + new float3(-side * r * 0.10f, -r * 0.14f, -r * 0.26f),
            };
            float halfThick = r * 0.032f;
            for (int seg = 0; seg < 3; seg++)
            {
                float3 a0 = lead[seg], a1 = lead[seg + 1];
                float3 b0 = trail[seg], b1 = trail[seg + 1];
                float3 n = math.normalizesafe(math.cross(a1 - a0, b0 - a0), new float3(0f, 1f, 0f)) * halfThick;
                Color topC = Color.Lerp(rootCol, tipCol, (seg + 0.5f) / 3f);
                Color botC = Color.Lerp(darkCol, rootCol, 0.55f);
                float3 mid = (a0 + a1 + b0 + b1) * 0.25f;
                int ta0 = part.Add(a0 + n, topC, float2.zero);
                int ta1 = part.Add(a1 + n, topC, float2.zero);
                int tb0 = part.Add(b0 + n * 0.4f, tipCol, float2.zero);
                int tb1 = part.Add(b1 + n * 0.4f, tipCol, float2.zero);
                int ba0 = part.Add(a0 - n, botC, float2.zero);
                int ba1 = part.Add(a1 - n, botC, float2.zero);
                int bb0 = part.Add(b0 - n * 0.4f, botC, float2.zero);
                int bb1 = part.Add(b1 - n * 0.4f, botC, float2.zero);
                part.Tri(ta0, ta1, tb1, mid);
                part.Tri(ta0, tb1, tb0, mid);
                part.Tri(ba0, bb1, ba1, mid);
                part.Tri(ba0, bb0, bb1, mid);
                part.Tri(tb0, tb1, bb1, mid);
                part.Tri(tb0, bb1, bb0, mid);
            }
        }

        // Quadratic Bezier tapered conical sweep for curved horns, tails, limbs and boss crown tines.
        private static void AddBezierTaperedSweep(SceneryMeshes.Part part, float3 p0, float3 p1, float3 p2,
            float rStart, float rEnd, Color startCol, Color endCol, int segments, int sides)
        {
            int first = part.P.Count;
            float3[] pts = new float3[segments + 1];
            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                float u = 1f - t;
                pts[i] = u * u * p0 + 2f * u * t * p1 + t * t * p2;
                float rad = math.lerp(rStart, rEnd, math.pow(t, 0.85f));
                Color col = Color.Lerp(startCol, endCol, t);
                float3 fwd = math.normalizesafe(2f * u * (p1 - p0) + 2f * t * (p2 - p1), new float3(0f, 1f, 0f));
                float3 refAxis = math.abs(fwd.y) < 0.9f ? new float3(0f, 1f, 0f) : new float3(1f, 0f, 0f);
                float3 right = math.normalizesafe(math.cross(refAxis, fwd));
                float3 up = math.cross(fwd, right);
                for (int k = 0; k < sides; k++)
                {
                    float a = k * math.PI * 2f / sides;
                    part.Add(pts[i] + (right * math.cos(a) + up * math.sin(a)) * rad, col, float2.zero);
                }
            }

            for (int i = 0; i < segments; i++)
            {
                float3 mid = (pts[i] + pts[i + 1]) * 0.5f;
                for (int k = 0; k < sides; k++)
                {
                    int n = (k + 1) % sides;
                    int a = first + i * sides + k;
                    int b = first + i * sides + n;
                    int c = first + (i + 1) * sides + n;
                    int d = first + (i + 1) * sides + k;
                    part.Tri(a, b, c, mid);
                    part.Tri(a, c, d, mid);
                }
            }

            int tipVert = part.Add(p2, endCol, float2.zero);
            int lastRing = first + segments * sides;
            float3 tipIn = math.lerp(pts[segments - 1], p2, 0.5f);
            for (int k = 0; k < sides; k++)
            {
                part.Tri(tipVert, lastRing + k, lastRing + (k + 1) % sides, tipIn);
            }
        }

        private static void AddEllipsoid(SceneryMeshes.Part part, float3 centre, float3 radii, Color topCol, Color botCol, int slices, int stacks)
        {
            int first = part.P.Count;
            for (int i = 0; i <= stacks; i++)
            {
                float lat = math.PI * (i / (float)stacks - 0.5f);
                float y = math.sin(lat);
                float ring = math.cos(lat);
                Color c = Color.Lerp(botCol, topCol, y * 0.5f + 0.5f);
                for (int k = 0; k < slices; k++)
                {
                    float a = k * math.PI * 2f / slices;
                    part.Add(centre + new float3(math.cos(a) * ring, y, math.sin(a) * ring) * radii, c, float2.zero);
                }
            }

            for (int i = 0; i < stacks; i++)
            {
                for (int k = 0; k < slices; k++)
                {
                    int n = (k + 1) % slices;
                    int a = first + i * slices + k;
                    int b = first + i * slices + n;
                    int c = first + (i + 1) * slices + n;
                    int d = first + (i + 1) * slices + k;
                    part.Tri(a, b, c, centre);
                    part.Tri(a, c, d, centre);
                }
            }
        }

        private static Color HueShiftShade(Color c, float valueScale, float hueShift)
        {
            Color.RGBToHSV(c, out float h, out float s, out float v);
            float satBoost = valueScale < 1f ? math.lerp(1f, 1.15f, 1f - valueScale) : 1f;
            Color o = Color.HSVToRGB(math.frac(h + hueShift + 1f), math.saturate(s * satBoost), math.saturate(v * valueScale));
            o.a = 1f;
            return o;
        }

        private sealed class ProceduralView : ICreatureView
        {
            private GameObject _root;
            private Mesh _mesh;
            private MeshRenderer _renderer;
            private MaterialPropertyBlock _mpb;
            private bool _fainted;

            public ProceduralView(GameObject root, Mesh mesh, MeshRenderer renderer)
            {
                _root = root;
                _mesh = mesh;
                _renderer = renderer;
            }

            public Transform Root
            {
                get
                {
                    Contract.Requires(_root != null, "creature view has been disposed");
                    return _root.transform;
                }
            }

            // PA-16-04: Uses MaterialPropertyBlock instead of mutating shared Material (zero per-instance Material allocation).
            public void ShowFainted()
            {
                Contract.Requires(_root != null, "creature view has been disposed");
                if (_fainted || _renderer == null) return;
                _fainted = true;
                _mpb ??= new MaterialPropertyBlock();
                _renderer.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, FaintedCelTint);
                _renderer.SetPropertyBlock(_mpb);
            }

            public void Dispose()
            {
                if (_root == null) return;
                CreatureGearAttachments.DestroyObject(_root);
                _root = null;
                _renderer = null;
                _mpb = null;
                if (_mesh != null) { CreatureGearAttachments.DestroyObject(_mesh); _mesh = null; }
            }
        }
    }
}
