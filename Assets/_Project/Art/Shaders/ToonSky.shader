// P1-08: sky dome — zenith→horizon gradient, sun disc and halo, layered drifting cumulus.
// Why not a skybox: Unity skyboxes assume world +Y is up; here "up" is the camera's radial direction on the planet
// (see AtmosphereDriver). The box is re-centred on the camera in the vertex shader, so it cannot lag a frame behind
// Cinemachine the way a transform-following shell does (StarField's FENCE).
Shader "Cosmimera/ToonSky"
{
    SubShader
    {
        // Let opaque hills and alpha-tested foliage reject hidden cloud pixels before the march.
        Tags { "RenderType" = "Background" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+500" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Sky"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "CosmiAtmosphere.hlsl"

            float4 _CosmiMoon;     // xyz = toward the moon (unit), w = angular radius (rad; 0 = no moon)
            float _CosmiMoonLook;  // SkyBody: 1 = cradle star, 2 = mother planet, 3 + tint = rocky moon (Q-A39)
            float4 _CosmiMoonB;    // a second rocky moon, same layout (w = 0: none)
            float _CosmiMoonLookB;
            float4 _CosmiSilentCanopy; // x = opacity [0,1], y = phase time, z = elevation bias, w = mode (1 mother, 2 cradle)

            // Q-V17: the cradle star (forest, river valleys, plateaus) or the mother planet (seas, continents, clouds,
            // ice caps, an air rim), phase-lit by the real sun with a toon terminator. The surface frame is fixed to the
            // line of sight: the cradle star is tidally locked, so the same face always looks back.
            half3 MoonDisc(float3 dir, half3 col, float3 sun, float4 moon, float look)
            {
                float r = moon.w;
                if (r <= 0.0) return col;
                float3 m = moon.xyz;
                float c = dot(dir, m);
                if (c < cos(r * 1.02)) return col;
                float3 t = (dir - m * c) / sin(r);
                float rho2 = dot(t, t);
                if (rho2 >= 1.0) return col;
                float3 n = normalize(t - m * sqrt(1.0 - rho2));
                float3 east = cross(float3(0, 1, 0), m);
                east = dot(east, east) < 1e-4 ? float3(1, 0, 0) : normalize(east);
                float3 north = cross(m, east);
                float3 q = float3(dot(n, east), dot(n, north), dot(n, m));
                float lit = dot(n, sun);
                half3 albedo;
                bool mother = look > 1.5 && look < 2.5;
                if (look > 2.5)
                {
                    // Q-A39: grey-brown regolith, dark maria and craters (a dark floor inside a lighter rim). The tint
                    // also offsets the pattern so two moons in one sky never look alike.
                    float tint = frac(look);
                    float3 o = float3(tint * 37.0, tint * 11.0, tint * 23.0);
                    albedo = lerp(half3(0.55, 0.54, 0.52), half3(0.58, 0.47, 0.36), tint);
                    float mare = CosmiNoise(q * 3.2 + o) + 0.5 * CosmiNoise(q * 6.5 + o);
                    albedo *= mare < 0.62 ? 0.72 : 1.0;
                    float pit = CosmiNoise(q * 13.0 + o.zxy);
                    albedo *= pit > 0.8 ? 0.68 : pit > 0.72 ? 1.18 : 1.0;
                }
                else if (look < 1.5)
                {
                    float h = CosmiNoise(q * 4.5 + 7.0) + 0.5 * CosmiNoise(q * 10.0 + 3.0);
                    albedo = h < 0.62 ? half3(0.32, 0.50, 0.74) : h > 1.02 ? half3(0.72, 0.64, 0.46) : half3(0.30, 0.52, 0.30);
                }
                else
                {
                    float h = CosmiNoise(q * 3.0 + 11.0) + 0.5 * CosmiNoise(q * 7.0 + 5.0);
                    albedo = h < 0.80 ? half3(0.16, 0.34, 0.70) : h > 1.05 ? half3(0.58, 0.50, 0.34) : half3(0.32, 0.55, 0.30);
                    if (abs(q.y) > 0.86) albedo = half3(0.92, 0.95, 1.0);
                    float cloud = CosmiNoise(float3(q.x * 5.0, q.y * 11.0, q.z * 5.0) + 21.0);
                    albedo = cloud > 0.74 ? half3(0.95, 0.96, 1.0) : albedo;
                }

                // Three toon steps: sunlit, a narrow terminator band, and the night side faintly lit by planetshine.
                half shade = lit > 0.1 ? 1.0 : lit > -0.02 ? 0.55 : 0.1;
                half3 surf = albedo * shade * 1.15;
                if (mother)
                {
                    surf += half3(0.45, 0.65, 1.0) * (pow(rho2, 3.0) * 0.55 * saturate(lit + 0.35));
                }

                // By day the sky's own light washes the disc out, as the daytime Moon looks.
                half a = lerp(1.0, 0.6, _CosmiSunDisc.a) * (1.0 - smoothstep(0.94, 1.0, rho2) * 0.6);
                return lerp(col, surf, a);
            }

            // P3-41: Loop 1 high-altitude Silent Canopy silver gravity-net arcs (dissipates after Ch.07).
            half3 SilentCanopyArcs(float3 dir, float3 up, float e, float cloudDensity, half3 col)
            {
                if (_CosmiSilentCanopy.x <= 0.001 || e <= 0.015) return col;

                float horizonFade = smoothstep(0.03, 0.22, e);
                float3 pole = dot(_CosmiPoleAxis.xyz, _CosmiPoleAxis.xyz) > 0.5 ? normalize(_CosmiPoleAxis.xyz) : float3(0, 1, 0);
                float3 eqA = normalize(cross(pole, abs(pole.x) < 0.9 ? float3(1, 0, 0) : float3(0, 0, 1)));
                float3 eqB = cross(pole, eqA);

                // Two tilted orbital great-circle arcs + elevated latitude & meridian lattice sweeping overhead.
                float3 nA = normalize(pole * 0.86 + eqA * 0.36 + eqB * 0.36);
                float3 nB = normalize(pole * 0.84 - eqA * 0.40 + eqB * 0.37);
                float dA = abs(dot(dir, nA));
                float dB = abs(dot(dir, nB));
                float arcA = 1.0 - smoothstep(0.0025, 0.011, dA);
                float arcB = 1.0 - smoothstep(0.0025, 0.011, dB);
                float glowA = exp(-dA * 72.0) * 0.35;
                float glowB = exp(-dB * 72.0) * 0.35;

                float latDelta = abs(e - _CosmiSilentCanopy.z);
                float latBand = 1.0 - smoothstep(0.003, 0.014, latDelta);
                float latGlow = exp(-latDelta * 55.0) * 0.25;

                float mDist = min(abs(dot(dir, eqA)), abs(dot(dir, eqB)));
                float meridian = (1.0 - smoothstep(0.0018, 0.007, mDist)) * 0.42 * smoothstep(0.18, 0.55, e);

                float ringHalo = 0.0;
                float ringCore = 0.0;
                if (_CosmiSilentCanopy.w > 1.5 && _CosmiMoon.w > 0.0)
                {
                    float ang = acos(clamp(dot(dir, _CosmiMoon.xyz), -1.0, 1.0));
                    float inner = _CosmiMoon.w * 1.10;
                    float outer = _CosmiMoon.w * 1.24;
                    float mid = 0.5 * (inner + outer);
                    float halfW = 0.5 * (outer - inner);
                    float dist = abs(ang - mid);
                    ringCore = 1.0 - smoothstep(halfW * 0.15, halfW * 0.55, dist);
                    ringHalo = (1.0 - smoothstep(halfW * 0.35, halfW * 1.25, dist)) * 0.55;
                }

                float shimmer = 0.85 + 0.15 * sin(_CosmiSilentCanopy.y * 1.4 + dot(dir, float3(1.7, 2.3, -1.1)) * 5.0);
                float core = saturate(max(max(arcA, arcB), max(latBand, max(meridian, ringCore))));
                float halo = saturate(glowA + glowB + latGlow + ringHalo);
                float visibility = _CosmiSilentCanopy.x * horizonFade * (1.0 - cloudDensity * 0.6) * shimmer;

                half3 silver = half3(0.84, 0.91, 1.0);
                half3 brightCore = half3(0.96, 0.99, 1.0);
                col += silver * (halo * 0.55 * visibility);
                col = lerp(col, brightCore, saturate(core * 0.78 * visibility));
                return col;
            }

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.dir = i.positionOS.xyz;
                // Half the far plane: inside the frustum from any view angle (box corners reach 0.87 × far).
                float3 ws = _WorldSpaceCameraPos + i.positionOS.xyz * (_ProjectionParams.z * 0.5);
                o.positionCS = TransformWorldToHClip(ws);
                o.positionCS.z = UNITY_RAW_FAR_CLIP_VALUE * o.positionCS.w;
                return o;
            }

            // Front-to-back extinction through a rising bank of cloud. Sample along the view ray
            // in cell units so the lobes separate with parallax at grazing angles.
            float2 Cumulus(float3 baseCell, float3 ray, float3 up, float3 key, float density, float tower)
            {
                int steps = (int)_CosmiSkyMotion.z;
                float3 stride = ray * (0.48 / (max(0.24, dot(ray, up)) * steps));
                float3 p = baseCell + stride * 0.5;
                float transmittance = 1.0;
                float lighting = 0.0;
                float3 drift = CosmiCloudDrift();
                [loop] for (int j = 0; j < steps; ++j)
                {
                    float h = (j + 0.5) / steps;
                    float3 q = (p + drift) * 3.1;
                    float field = CosmiNoise(q);
                    float cover = lerp(density, tower, smoothstep(0.0, 0.65, h));
                    // A broad, level base tapers into rounded lobes. Reuse the same field for self-shadow.
                    float cap = smoothstep(0.38, 1.0, h);
                    float contour = field + cover * 0.26 - cap * 0.32;
                    float mass = cover * smoothstep(0.29, 0.62, contour);
                    float shade = CosmiNoise(q + key * 0.36);
                    float lit = saturate(0.15 + h * 0.83 + (field - shade) * 2.25);
                    float absorb = 1.0 - exp2(-mass * (4.2 / steps));
                    lighting += transmittance * absorb * lit;
                    transmittance *= 1.0 - absorb;
                    p += stride;
                }
                return float2(1.0 - transmittance, lighting / max(0.001, 1.0 - transmittance));
            }

            half3 RidgeLight(float3 p, float3 side, float3 up, float3 bearing, float below, float elevation, float detail)
            {
                // A broad slope faces the sun; narrower gullies run down that slope.
                float right = CosmiNoise(p + side * 0.42);
                float left = CosmiNoise(p - side * 0.42);
                float grade = (right - left) * 0.56;
                // Recessed faces lose sky fill. The shoulder on the sunward side also screens low light.
                float centre = CosmiNoise(p);
                float hollow = smoothstep(0.01, 0.10, (right + left) * 0.5 - centre);
                float lateral = dot(side, _CosmiSunDir.xyz);
                float rise = lerp(left, right, 0.5 + lateral * 0.5) - centre;
                float shelter = smoothstep(0.02, 0.19, rise - 0.09 * saturate(dot(up, _CosmiSunDir.xyz)));
                float fold = CosmiNoise(p * 6.5 + (side * (grade * 2.8 + 0.48) - up * 0.8) * (below * 34.0));
                // Fractures follow the slope, while tilted beds cut across adjoining gullies.
                // Fan the buttresses out from the crest instead of extruding vertical stripes.
                float3 fallLine = side * (grade * 5.0 + (centre - 0.5) * 1.6) - up * 0.62;
                float joint = CosmiNoise(p * 19.0 + fallLine * (below * 92.0));
                float spurFace = smoothstep(0.32, 0.64, fold + grade * lateral);
                // Keep the beds continuous across gullies. Faults displace the thinner ledges locally.
                float strata = elevation * 93.0 + grade * 6.4 + centre * 2.8 + joint * 0.46 + fold * 0.74;
                float bed = CosmiNoise(p * 3.4 + up * strata);
                float ledge = CosmiNoise(p * 13.0 + up * (strata * 2.8 + fold));
                float shelf = smoothstep(0.42, 0.68, bed + (ledge - 0.5) * 0.38) * smoothstep(0.18, 0.54, fold);
                float slab = smoothstep(0.38, 0.62, joint + 0.32 * (fold - 0.5));
                float3 normal = normalize(up * (0.38 + fold * 0.57 + shelf * slab * 0.28)
                    - bearing - side * (grade * 4.0 + (fold - 0.5) * 2.1 + (slab - 0.5) * 0.82));
                float light = dot(normal, _CosmiSunDir.xyz);
                float face = smoothstep(0.32, 0.48, light);
                float rib = smoothstep(0.46, 0.61, fold + detail * 0.12);
                float wash = 1.0 - smoothstep(0.024, 0.145, below);
                float seam = (1.0 - slab) * (0.32 + 0.68 * shelf);
                // Keep a broad shadow under each tilted bed, even where the smaller ribs face the sun.
                float undercut = (1.0 - smoothstep(0.32, 0.57, bed)) * smoothstep(0.26, 0.64, below * 18.0);
                float sun = face * (0.012 + 0.052 * rib + 0.04 * slab + 0.092 * shelf * slab);
                sun *= 0.39 + 0.78 * spurFace;
                sun += 0.065 * shelf * smoothstep(0.49, 0.72, ledge) * saturate(light + 0.35);
                sun *= (1.0 - 0.76 * shelter) * (0.82 + 0.44 * saturate(light));
                float recess = (1.15 * hollow + 0.85 * shelter) * smoothstep(0.0, 0.026, below);
                recess += (1.0 - shelf) * (0.32 + 0.86 * smoothstep(0.46, 0.72, 1.0 - ledge))
                    * smoothstep(0.003, 0.024, below);
                recess += (1.0 - face) * (0.34 + 0.52 * saturate(abs(grade) * 5.0));
                recess += (1.0 - spurFace) * (0.48 + 0.84 * (1.0 - slab));
                // Splinter the sunward edges of the same joint field that cuts the gullies.
                // Use broad cool planes at the foot and reserve bright chips for exposed crests.
                float split = joint + 0.22 * (ledge - 0.5) + 0.16 * (fold - 0.5);
                float fault = smoothstep(0.36, 0.44, split) * (1.0 - smoothstep(0.44, 0.52, split));
                float exposed = smoothstep(0.023, 0.13, elevation) * (1.0 - shelter);
                float cap = smoothstep(0.56, 0.68, split) * smoothstep(0.42, 0.58, bed);
                sun = sun * 0.76 + 0.13 * cap * exposed * saturate(light + 0.22);
                recess += 0.84 * fault * (0.35 + 0.65 * rib) + 0.54 * (1.0 - slab) * (1.0 - shelf);
                // Secondary clefts taper into the existing faults. Tilt their lit lips with the beds.
                float cleft = CosmiNoise(p * 47.0 + fallLine * (below * 188.0) + up * (bed * 1.7 + joint));
                float breakLine = cleft + 0.23 * (ledge - 0.5) - 0.45;
                float rock = exposed * smoothstep(0.002, 0.018, below) * (0.36 + 0.64 * slab);
                recess += rock * (1.0 - smoothstep(0.025, 0.105, abs(breakLine))) * (0.78 + fault);
                sun += rock * smoothstep(0.02, 0.11, breakLine) * (1.0 - smoothstep(0.11, 0.22, breakLine))
                    * saturate(light + 0.25) * (0.07 + 0.10 * shelf);
                // Offset broken beds on either side of a cleft. Keep the lip and its shadow paired.
                float stepFace = ledge + 0.21 * (bed - 0.5) + 0.12 * smoothstep(-0.05, 0.05, breakLine);
                float bench = rock * smoothstep(0.18, 0.58, fold) * (1.0 - fault);
                float lip = smoothstep(0.48, 0.54, stepFace);
                recess += bench * (1.0 - lip) * smoothstep(0.32, 0.46, stepFace) * 1.4;
                sun += bench * lip * (1.0 - smoothstep(0.54, 0.66, stepFace)) * saturate(light + 0.32) * 0.21;
                return (sun * _CosmiSunDisc.rgb * half3(1.0, 0.91, 0.76)
                        - (1.0 - rib + seam + recess + undercut * 1.45)
                        * half3(0.094, 0.078, 0.049) * _CosmiSunDisc.a) * wash;
            }

            // The same tangent distance sets both the bearing shift and the drop when the eye rises.
            half3 DistantRanges(half3 sky, half3 horizon, float3 dir, float3 up, float e)
            {
                float radius = _CosmiPlanet.w;
                if (radius <= 0.0 || e > 0.24 || _CosmiUnderwater.x > 0.0) return sky;
                float3 radial = _WorldSpaceCameraPos - _CosmiPlanet.xyz;
                float ratio = saturate(radius * radius / max(dot(radial, radial), 1.0));
                float height = length(radial) / radius - 1.0;
                const float farDepth = 1.0, nearDepth = 0.46;
                float farY = e + 0.251 + height / farDepth;
                float nearY = e + 0.198 + height / nearDepth;
                if (min(farY, nearY) > 0.24 || max(farY, nearY) < -0.08) return sky;

                float3 tangent = dir - up * e;
                float3 bearing = tangent * rsqrt(max(dot(tangent, tangent), 1e-6));
                float3 farP = (up + bearing * farDepth) * 5.0;
                float3 nearP = (up + bearing * nearDepth) * 15.0;
                float crest = CosmiFbm2(farP);
                float spur = CosmiFbm2(nearP);
                // Broad saddles carry the skyline. Reserve small fractures for exposed summits.
                float shoulder = CosmiNoise(farP * 3.2);
                float rock = abs(CosmiNoise(farP * 10.4) - 0.5);
                // Lower the saddles and reserve a broken summit ridge for the tallest massifs.
                float summit = smoothstep(0.63, 0.86, crest);
                // Cut passes through broad shoulders and leave a stepped horn on exposed spurs.
                float spurCap = smoothstep(0.43, 0.72, shoulder - rock * 0.24);
                float high = 0.009 + 0.172 * crest * crest + 0.035 * shoulder
                    + summit * (0.013 + 0.067 * spurCap)
                    - (0.016 + 0.047 * summit) * rock;
                // Compress rare peaks before the upper bound of the parallax band.
                float excess = max(0.0, high - 0.20);
                high = min(high, 0.20) + excess / (1.0 + 28.0 * excess);
                float low = -0.025 + 0.142 * spur + 0.025 * smoothstep(0.48, 0.62, spur)
                    - 0.032 * abs(CosmiNoise(nearP * 5.2) - 0.5);
                float air = smoothstep(0.55, 0.94, ratio)
                          * (1.0 - saturate(_CosmiVolTint.a)) * _CosmiSkyHorizon.a;
                float3 side = cross(up, bearing);
                // Sample across elevation as well as bearing so low clouds break up above the ridges.
                UNITY_BRANCH if (farY > high - 0.002 && farY < 0.24 && _CosmiSunDisc.a * _CosmiCloud.x > 0.0)
                {
                    // Raise irregular turrets above a shared cloud base. Warp the edges with
                    // drifting detail so a bank does not inherit the mountain silhouette.
                    float3 cell = farP * 3.1 + up * (farY * 32.0) + CosmiCloudDrift();
                    float tuft = CosmiNoise(cell * 3.1);
                    cell += (tuft - 0.5) * (up * 0.51 + side * 0.28);
                    float vapor = CosmiNoise(cell);
                    float bank = smoothstep(0.895, 0.968, vapor + 0.22 * (tuft - 0.5) + _CosmiCloud.x)
                               * smoothstep(0.085, 0.14, farY) * (1.0 - smoothstep(0.21, 0.24, farY));
                    float glow = saturate(0.5 + 0.5 * dot(bearing, _CosmiSunDir.xyz));
                    // Density falls toward the lit edge, while overlapping lobes shade the base.
                    float cover = CosmiNoise(cell + up * 0.32 + side * dot(side, _CosmiSunDir.xyz) * 0.38);
                    // Separate the cool belly, diffuse fill and narrow sunlit crown.
                    float relief = vapor - cover + (tuft - 0.5) * 0.19;
                    float light = 0.36 * smoothstep(-0.14, -0.055, relief) + 0.64 * smoothstep(0.06, 0.13, relief);
                    half3 pearl = horizon + _CosmiSunDisc.rgb * half3(1.0, 0.85, 0.62) * (0.16 + 0.22 * glow);
                    half3 bankColor = lerp(horizon * half3(0.46, 0.59, 0.79), pearl, light);
                    sky = lerp(sky, bankColor, bank * air * _CosmiSunDisc.a * min(0.88, 2.8 * _CosmiCloud.x));
                }
                half3 blue = horizon * half3(0.31, 0.48, 0.72);
                float farMask = smoothstep(-0.08, 0.015, farY) * smoothstep(-0.0014, 0.0014, high - farY);
                float nearMask = smoothstep(-0.08, 0.015, nearY) * smoothstep(-0.001, 0.001, low - nearY);
                UNITY_BRANCH if (farMask > 0.0 && air * nearMask < 1.0)
                {
                    half3 distant = lerp(horizon, blue, 0.41 + 0.29 * smoothstep(0.01, 0.12, farY));
                    distant += RidgeLight(farP, side, up, bearing, high - farY, farY, rock);
                    // Anchor the mist to each range so it follows the rock through camera parallax.
                    float shelf = 0.035 + 0.028 * shoulder + 0.014 * crest;
                    float veil = (1.0 - smoothstep(shelf - 0.038, shelf + 0.045, farY))
                               * smoothstep(0.0, 0.038, high - farY);
                    // A broken ribbon hugs the saddles, leaving exposed rock above the denser valley air.
                    float billow = CosmiNoise(farP * 5.6 + up * (farY * 64.0));
                    float band = 1.0 - smoothstep(0.002, 0.014, abs(farY - shelf + 0.018 * (billow - 0.5)));
                    float wisp = band * smoothstep(0.003, 0.029, high - farY) * smoothstep(0.24, 0.69, billow);
                    distant = lerp(distant, horizon, 0.23 * veil + 0.46 * wisp);
                    sky = lerp(sky, distant, air * farMask);
                }
                UNITY_BRANCH if (nearMask > 0.0)
                {
                    half3 foothill = lerp(horizon, blue, 0.66 + 0.34 * smoothstep(0.0, 0.1, nearY));
                    foothill += 0.68 * RidgeLight(nearP, side, up, bearing, low - nearY, nearY, spur);
                    float footMist = 1.0 - smoothstep(-0.028, 0.032 + 0.033 * spur, nearY);
                    float pocket = smoothstep(0.0, 0.038, low - nearY) * (1.0 - smoothstep(0.32, 0.72, spur));
                    foothill = lerp(foothill, horizon, footMist * (0.22 + 0.41 * pocket));
                    sky = lerp(sky, foothill, air * nearMask);
                }
                return sky;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 dir = normalize(i.dir);
                float3 up = CosmiUp(_WorldSpaceCameraPos);
                // The main light is the moon at night (AtmosphereDriver.SetSkyBody); the disc and the phase follow the sun.
                float3 key = GetMainLight().direction;
                float3 sun = dot(_CosmiSunDir.xyz, _CosmiSunDir.xyz) > 0.5 ? _CosmiSunDir.xyz : key;
                float e = dot(dir, up); // sin(elevation of this pixel)

                half3 horizon = CosmiFogColor(dir, _CosmiSkyHorizon.rgb, key);
                // Most of the gradient sits in the first ~25° above the horizon, as in a real (and a painted) sky.
                float altitude = length(_WorldSpaceCameraPos - _CosmiPlanet.xyz) / max(_CosmiPlanet.w, 1.0) - 1.0;
                float skyHeight = smoothstep(-0.20, 0.04, e + clamp(altitude, 0.0, 0.12));
                float haze = saturate(_CosmiSunDisc.a * _CosmiSkyHorizon.a) * (1.0 - saturate(_CosmiVolTint.a));
                float gradient = sqrt(saturate(e));
                gradient += (1.0 - gradient) * skyHeight * haze * (0.51 - 0.21 * saturate(dot(dir, sun)));
                half3 col = lerp(horizon, _CosmiSkyZenith.rgb, gradient);

                float toSun = saturate(dot(dir, sun));
                col += _CosmiSunDisc.rgb * (pow(toSun, 28.0) * 0.22 + pow(toSun, 220.0) * 0.5);
                col = lerp(col, _CosmiSunDisc.rgb * 1.6 + 0.25, smoothstep(0.99955, 0.9997, toSun));
                // B first: the key moon (A) is drawn over it where two discs overlap.
                col = MoonDisc(dir, col, sun, _CosmiMoonB, _CosmiMoonLookB);
                col = MoonDisc(dir, col, sun, _CosmiMoon, _CosmiMoonLook);

                float cloudD = 0.0;
                UNITY_BRANCH if (e > 0.015 && _CosmiPlanet.w > 0.0)
                {
                    float3 hit = CosmiCloudHit(_WorldSpaceCameraPos, dir);
                    float3 hitUp = CosmiUp(hit);
                    // Crossfade into a continuous rain ceiling before skipping the hidden upper lobes.
                    float rain = saturate(_CosmiWeatherActive.x + 0.45 * _CosmiWeatherActive.y);
                    float deck = smoothstep(0.78, 0.94, _CosmiCloud.x) * smoothstep(0.20, 0.55, rain);
                    float d = 1.0;
                    UNITY_BRANCH if (deck < 1.0) d = CosmiCloudDensity(hitUp);
                    // High crowns project above the base silhouette, but only grow over dense cells.
                    float tower = 0.0;
                    UNITY_BRANCH if (deck < 1.0 && _CosmiSkyMotion.z > 0.0 && _CosmiCloud.x > 0.0)
                    {
                        // Split the two broad noise taps across heights so the side wall joins the crown.
                        float scale = _CosmiPlanet.w / max(_CosmiCloud.w, 1.0);
                        float3 mid = CosmiUp(lerp(_WorldSpaceCameraPos, hit, 1.45)) * scale + CosmiCloudDrift();
                        float3 high = CosmiUp(lerp(_WorldSpaceCameraPos, hit, 2.15)) * scale + CosmiCloudDrift();
                        float swell = CosmiNoise(high * 4.6 + float3(9.2, 13.7, 3.8)) - 0.5;
                        float threshold = 1.0 - _CosmiCloud.x;
                        float wall = CosmiNoise(mid) + swell * 0.22;
                        float cap = CosmiNoise(high) + swell * 0.37 - 0.16;
                        tower = smoothstep(threshold + 0.045, threshold + 0.155, max(wall, cap));
                    }
                    if (max(d, tower) > 0.001 || deck > 0.0)
                    {
                        // Keep the silhouette tied to ground shadows. Smaller drifting lobes break up
                        // the interiors even when the large-scale coverage field saturates in storms.
                        float3 cell = hitUp * (_CosmiPlanet.w / max(_CosmiCloud.w, 1.0));
                        float3 drift = CosmiCloudDrift();
                        float billow = CosmiNoise(cell * 4.5 + drift * 4.9);
                        float shoulder = 0.0;
                        UNITY_BRANCH if (deck < 1.0)
                            shoulder = d - CosmiCloudDensity(normalize(hitUp + key * 0.025));
                        float light = shoulder + (billow - 0.5) * 0.65 + (1.0 - d) * 0.32;
                        // Shallow rays compress the painted bands. Widen their transitions at the horizon.
                        float grazing = 1.0 - smoothstep(0.06, 0.34, e);
                        float feather = 0.045 * grazing;
                        float body = smoothstep(-0.16 - feather, -0.04 + feather, light);
                        float crest = smoothstep(0.13 - feather, 0.23 + feather, light);
                        half3 shade = _CosmiSkyHorizon.rgb * 0.56 + _CosmiSkyZenith.rgb * 0.31;
                        half3 pearl = _CosmiSunColor.rgb * 0.84 + _CosmiSkyHorizon.rgb * 0.4;
                        half3 cloud = lerp(shade, pearl, 0.32 * body + 0.68 * crest);
                        UNITY_BRANCH if (deck < 1.0 && _CosmiSkyMotion.z > 0.0)
                        {
                            float2 volume = Cumulus(cell, dir, up, key, d, tower);
                            float rounded = smoothstep(0.16, 0.74, volume.y);
                            half3 scatter = lerp(shade * half3(0.53, 0.62, 0.76), pearl, rounded);
                            float crown = smoothstep(0.04, 0.65, tower) * (1.0 - d);
                            float contour = smoothstep(0.035, 0.75, volume.x);
                            cloud = lerp(cloud, scatter, saturate(0.88 * contour + crown));
                            // Keep thin crowns above the base, but let gaps between lobes cut through.
                            d = max(d * (0.32 + 0.74 * contour), tower * sqrt(contour));
                            // A raised crown can cover empty sky at the base. Use its final opacity for the rim.
                            shoulder = lerp(shoulder, 0.25 * rounded * (1.0 - d), crown);
                            cloud *= 0.76 + 0.14 * rounded + 0.15 * billow;
                        }
                        // In a closed deck the silhouette no longer describes the light.
                        // Break the underside into overlapping blue shelves and sunlit lips.
                        UNITY_BRANCH if (rain > 0.0)
                        {
                            float relief = billow;
                            if (_CosmiSkyMotion.z > 0.0)
                                relief += 0.37 * (CosmiNoise((cell + drift * 1.18) * 13.0 + billow + up * (e * 7.0)) - 0.5);
                            // Low, wind-sheared rolls drift faster than the upper deck.
                            float roll = smoothstep(0.32, 0.68, relief);
                            // Keep the underside cool and carry lightning through the thinner upper folds.
                            half3 shelfLight = lerp(pearl * 0.74, pearl * 0.52 + _CosmiSkyZenith.rgb * 0.48, _CosmiWeatherActive.x);
                            cloud = lerp(cloud, lerp(shade * 0.72, shelfLight, roll), deck);
                            d = lerp(d, 1.0, deck);
                            shoulder *= 1.0 - deck;
                            relief += 0.16 * (0.5 - d) + 0.13 * shoulder;
                            float shelf = smoothstep(0.31 - feather, 0.43 + feather, relief);
                            float gap = smoothstep(0.53 - feather, 0.66 + feather, relief);
                            float lip = (1.0 - smoothstep(0.0, 0.046 + feather, abs(relief - 0.58)))
                                      * (1.0 - 0.5 * grazing);
                            half3 shadow = half3(0.18, 0.29, 0.49) + shelf * half3(0.21, 0.23, 0.22);
                            // Snow scatters horizon light into the underside of the lower banks.
                            float snowLight = _CosmiWeatherActive.y * (1.0 - gap) * (0.24 + 0.36 * roll);
                            cloud = lerp(cloud, _CosmiSkyHorizon.rgb * half3(0.74, 0.87, 1.0), snowLight);
                            cloud *= lerp(1.0, lerp(shadow, half3(0.84, 0.87, 0.96), gap), rain);
                            // Reflected skylight separates the lower roll from dark ridgelines.
                            cloud += _CosmiSkyHorizon.rgb * half3(0.08, 0.12, 0.18) * (deck * roll * (1.0 - gap));
                            cloud += rain * lip * _CosmiSunDisc.rgb * (0.035 + 0.16 * toSun);
                        }
                        float rim = smoothstep(0.22, 0.58, shoulder + (1.0 - d) * 0.55);
                        if (_CosmiVerdant > 0.5)
                        {
                            // Closed decks lose the sun-facing silhouette. Trace the drifting folds instead.
                            float fold = smoothstep(0.32, 0.66, billow + shoulder * 0.36);
                            float seam = saturate(1.0 - abs(billow - 0.61) * 12.0);
                            half3 bounce = half3(0.69, 0.84, 1.02) + _CosmiSeason.w * half3(0.16, 0.09, 0.04);
                            cloud *= lerp(bounce, 1.0, fold);
                            cloud += _CosmiSkyHorizon.rgb * (deck * seam * 0.13);
                            cloud += _CosmiSunColor.rgb * (crest * fold * (1.0 - rain) * 0.12);
                        }
                        cloud += _CosmiSunDisc.rgb * rim * (0.12 + 0.95 * pow(toSun, 9.0));
                        if (_CosmiSkyMotion.z > 0.0)
                        {
                            half3 excess = max(cloud - 0.76, 0.0);
                            cloud = min(cloud, 0.76) + excess / (1.0 + 3.6 * excess);
                        }
                        cloud = lerp(cloud, horizon, 0.48 * (1.0 - smoothstep(0.04, 0.32, e)));
                        cloudD = saturate(d) * smoothstep(0.015, 0.12, e) * 0.95;
                        col = lerp(col, cloud, cloudD);
                    }
                }

                // The primary bow is centred opposite the actual sun, even when the moon is the key.
                UNITY_BRANCH if (_CosmiAfterRain > 0.01 && _CosmiSunDisc.a > 0.01 && e > 0.0)
                {
                    float arc = dot(dir, -sun);
                    // Outer red at 42 degrees, inner violet at 40. Broaden the bands for distant spray.
                    float3 bands = (arc - float3(0.7431, 0.7547, 0.7660)) * 94.0;
                    float3 spectrum = exp2(-bands * bands);
                    float visibility = smoothstep(0.01, 0.12, e) * (1.0 - smoothstep(0.54, 0.92, _CosmiCloud.x));
                    visibility *= smoothstep(0.0, 0.13, dot(up, sun)) * _CosmiAfterRain;
                    col += spectrum * visibility * (0.33 - 0.12 * cloudD);
                }
                col = DistantRanges(col, horizon, dir, up, e);
                col = SilentCanopyArcs(dir, up, e, cloudD, col);
                return half4(CosmiPrecipitation(col, dir, 1e5), 1);
            }
            ENDHLSL
        }
    }
}
