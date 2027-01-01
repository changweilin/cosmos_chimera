// P1-07 / P3-04 (D0): cel-shaded planet terrain coloured by altitude, slope and latitude.
// Biome inputs are derived per pixel from the sphere itself (height = |p − centre| − R, up = normalize(p − centre)),
// never from world +Y: on a planet "up" changes everywhere (CLAUDE.md#硬性規則).
// Colour field: CosmiBiome.hlsl (shared with the grass). Light, cloud shadow, aerial perspective: CosmiAtmosphere.hlsl.
Shader "Cosmimera/ToonTerrain"
{
    Properties
    {
        _PlanetCenter ("Planet Center", Vector) = (0, 0, 0, 0)
        _Radius ("Radius", Float) = 640
        _Relief ("Relief (m)", Float) = 30
        _PoleAxis ("Pole Axis", Vector) = (0, 1, 0, 0)
        _DeepWater ("Deep Water", Color) = (0.08, 0.22, 0.45, 1)
        _ShallowWater ("Shallow Water", Color) = (0.2, 0.55, 0.75, 1)
        _Shore ("Shore", Color) = (0.86, 0.8, 0.6, 1)
        _Low ("Low", Color) = (0.35, 0.62, 0.28, 1)
        _Mid ("Mid", Color) = (0.27, 0.48, 0.22, 1)
        _High ("High", Color) = (0.55, 0.5, 0.42, 1)
        _Rock ("Rock", Color) = (0.45, 0.42, 0.4, 1)
        _Snow ("Snow", Color) = (0.94, 0.96, 1, 1)
        _Patch ("Sunlit Patch Tint", Color) = (1.1, 1.06, 0.84, 1)
        _FrozenGround ("Perennial Ice", Float) = 0
        [HideInInspector] _MetalPlanet ("Metal Planet", Float) = 0
        [HideInInspector] _OceanPlanet ("Ocean Planet", Float) = 0
        [HideInInspector] _RadiantPlanet ("Radiant Planet", Float) = 0
        [HideInInspector] _IceWeather ("Snow, water, sand, diamond dust", Vector) = (0,0,0,0)
        [HideInInspector] _SurfaceWeather ("Rain, heat, spores, miasma", Vector) = (0,0,0,0)
        [HideInInspector] _DuneWeather ("Wind, blowing sand, tornado, crystal dust", Vector) = (0,0,0,0)
        [HideInInspector] _CaveGlow ("Cave glow", Vector) = (0,0,0,0)
        [HideInInspector] _ReefGlow ("Deep sea bioluminescence", Vector) = (0,0,0,0)
        [HideInInspector] _LabyrinthLight ("Eclipse tint and cell size", Vector) = (0,0,0,0)
        [HideInInspector] _TempleLight ("Sun mosaic tint and cell size", Vector) = (0,0,0,0)
        [HideInInspector] _SpaceLight ("Orbital chart tint and cell size", Vector) = (0,0,0,0)
        [HideInInspector] _TowerLight ("Tower light and cell size", Vector) = (0,0,0,0)
        [HideInInspector] _IonStorm ("Ion storm", Float) = 0
        [HideInInspector] _LabLight ("Laboratory light and cell size", Vector) = (0,0,0,0)
        [HideInInspector] _RoomEast ("Room grid east", Vector) = (0,0,0,0)
        [HideInInspector] _RoomNorth ("Room grid north", Vector) = (0,0,0,0)
        [HideInInspector] _MazeExotic ("Local maze anomaly", Float) = 0
        [HideInInspector] _MazeExtent ("Maze size, frost, signed season", Vector) = (0,0,0,0)
        [HideInInspector] _SaltSpray ("Salt spray", Float) = 0
        [HideInInspector] _SolarFlare ("Solar flare", Float) = 0
        [HideInInspector] _RadDust ("Radiation dust", Float) = 0
        [HideInInspector] _AirborneAsh ("Airborne volcanic ash", Float) = 0
        [HideInInspector] _AshCover ("Settled volcanic ash", Float) = 0
        _SnowLine ("Snow Line (0..1 of relief)", Float) = 0.8
        _PolarLat ("Polar Latitude (sin)", Float) = 0.85
        _Bands ("Light Bands", Float) = 3
        _Shadow ("Shadow Tint", Color) = (0.55, 0.6, 0.78, 1)
        _Foam ("Surf Foam", Range(0, 1)) = 0
        _SeaLevel ("Sea Level (m)", Float) = -0.12
        [NoScaleOffset] _StrokeTex ("Stroke Texture (r dabs, g streaks, b grain)", 2D) = "gray" {}
        _StrokeStrength ("Stroke Strength", Range(0, 2)) = 0
        _StrokeScale ("Stroke Tiles per Metre", Float) = 0.16
        [HideInInspector] _MoistureBias ("Biome Moisture Bias", Range(-1, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "ToonForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            // Point lights: interior dungeon lamps (CosmiPointLights).
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "CosmiBiome.hlsl"

            // Stamp curled leaves and forked sticks directly on the slope. Only the density mask
            // follows the player. The pattern itself is fixed to the planet and never floats on hills.
            // V14: Fade smoothly with camera distance to match the 3D micro-litter ring.
            half3 ForestLitter(half3 soil, float3 ws, float3 up, float amount, float footprint, float contact)
            {
                float distFade = CosmiLitterFade(distance(ws, _WorldSpaceCameraPos));
                amount *= distFade;
                UNITY_BRANCH if (amount < 0.015 || footprint > 0.055) return soil;
                float3 p = ws - _PlanetCenter.xyz;
                float3 a = abs(up);
                float2 uv = a.x > max(a.y, a.z) ? p.zy : (a.y > a.z ? p.xz : p.xy);
                float2 cell = floor(uv * 3.2);
                float seed = CosmiHash(float3(cell, 11.7));
                float value = CosmiHash(float3(cell, 71.9));
                float2 q = (frac(uv * 3.2) - 0.5 + 0.28 * (frac(float2(seed, value) * 37.5) - 0.5)) / 3.2;
                float sn, cs;
                sincos(seed * 6.283185, sn, cs);
                q = float2(dot(q, float2(cs, sn)), dot(q, float2(-sn, cs)));
                float aa = clamp(footprint * 0.55, 0.001, 0.024);
                float autumn = 1.0 - step(0.5, abs(_CosmiFloorOrigin.w - 3.0));
                float winter = step(3.5, _CosmiFloorOrigin.w);
                float density = 0.36 + autumn * 0.54 + winter * 0.17;
                float x = q.x / (0.052 + seed * 0.036);
                float fold = q.y + 0.011 * x * x;
                float leaf = abs(fold) - 0.033 * (1.0 - x * x) * (1.0 + 0.22 * x);
                half3 pigment = lerp(half3(0.22, 0.075, 0.018), half3(0.83, 0.43, 0.075), seed);
                pigment *= 0.75 + step(0.0, fold) * 0.34;
                pigment = lerp(pigment, half3(0.51, 0.13, 0.025), autumn * value);
                float twig = max(abs(q.y + 0.18 * abs(q.x)) - 0.007, abs(q.x) - 0.102);
                float spur = max(abs(q.y - q.x * 0.82) - 0.005, abs(q.x - 0.029) - 0.029);
                float stick = step(value, 0.105 + winter * 0.1);
                float edge = lerp(leaf, min(twig, spur), stick);
                float alpha = (1.0 - smoothstep(-aa, aa, edge)) * step(value, density);
                soil = lerp(soil, lerp(pigment, half3(0.115, 0.061, 0.031), stick),
                    alpha * amount * (1.0 - smoothstep(0.015, 0.055, footprint)));
                // Subtle moss mottling hugging tree roots and rock feet.
                if (contact > 0.08)
                {
                    float mossPatch = smoothstep(0.45, 0.72, CosmiNoise(ws * 4.5 + 3.7)) * smoothstep(0.08, 0.45, contact);
                    soil = lerp(soil, soil * half3(0.68, 1.05, 0.62), mossPatch * 0.42 * distFade);
                }
                return soil;
            }

            // uv.x = river mask (Planet ChunkVertex.River); meshes without UV0 read 0.
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float fog : TEXCOORD2;
                float river : TEXCOORD3;
            };

            Varyings Vert(Attributes i)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.fog = ComputeFogFactor(p.positionCS.z);
                o.river = i.uv.x;
                return o;
            }

            float2 RoomUV(CosmiGround g)
            {
                // Undo the dungeon's gnomonic projection before taking derivatives or wrapping panels.
                float3 anchor = cross(_RoomNorth.xyz, _RoomEast.xyz);
                float3 plane = g.up * (_Radius / max(0.001, dot(anchor, g.up)));
                return float2(dot(plane, _RoomEast.xyz) + _RoomEast.w, dot(plane, _RoomNorth.xyz) + _RoomNorth.w);
            }

            half3 LabyrinthFloor(float3 pos, CosmiGround g, out half3 glow)
            {
                float2 uv = RoomUV(g);
                float2 pixel = fwidth(uv);
                float aa = max(0.004, 0.5*max(pixel.x,pixel.y));
                float detail = 1.0-smoothstep(0.035,0.15,aa);
                float cell = _LabyrinthLight.w;
                float2 q = (frac(uv/cell+0.5)-0.5)*cell;
                float r = length(q);
                float2 a = abs(q);
                float2 v = float2(max(a.x,a.y),min(a.x,a.y));
                float grain = CosmiNoise(pos*1.7);
                float2 tile = uv*(12.0/cell);
                float2 edge = (frac(tile+0.5)-0.5)*cell/12.0;
                float joint = cell/24.0-max(abs(edge.x),abs(edge.y));
                float grade = CosmiHash(float3(floor(tile+0.5),43));
                half3 stone = lerp(half3(0.085,0.065,0.16),half3(0.36,0.31,0.46),grade*0.45+grain*0.55);
                stone *= 1.0-detail*(1.0-smoothstep(0.01-aa,0.045+aa,joint))*0.65;
                stone += detail*0.11*smoothstep(0.0,0.06,joint)*(1.0-smoothstep(0.06,0.10,joint))*step(0.0,edge.x+edge.y);

                // Fold into octants so the broken key pattern meets across corridor axes.
                float oct = max(v.x,0.707107*(v.x+v.y));
                float key = abs(v.y-1.24-0.43*smoothstep(3.1,3.55,v.x));
                float groove = min(abs(oct-2.82),max(key,2.85-v.x));
                float ring = abs(r-2.18);
                float inlay = (1.0-smoothstep(0.035-aa,0.065+aa,min(groove,ring)))*detail;
                float gem = 1.0-smoothstep(0.29-aa,0.31+aa,abs(v.x-2.48)+v.y*1.55);
                float moon = (1.0-smoothstep(1.54-aa,1.56+aa,r))
                    *smoothstep(1.32-aa,1.35+aa,length(q-float2(0.47,0.27)));
                stone = lerp(stone,half3(0.055,0.04,0.115)+grain*0.06,1.0-smoothstep(2.70-aa,2.77+aa,oct));
                stone = lerp(stone,half3(0.92,0.59,0.25),inlay);
                half3 jewel = _LabyrinthLight.rgb;
                stone = lerp(stone,jewel,gem+moon);
                float pulse = 0.65+0.35*cos(3.0*r-_Time.y*1.8+grain);
                float mist = _MazeExotic*pulse;
                glow = jewel*(0.28*moon+0.57*gem+0.045*saturate(2.3-r))
                    + half3(0.64,0.17,1.0)*mist*(inlay+0.32*saturate(1.0-2.0*groove)+moon*0.52);
                float wet = saturate(_IceWeather.y+_SurfaceWeather.x);
                stone *= 1.0-0.32*wet;
                glow += detail*inlay*(wet*half3(0.27,0.38,0.52)+_RadDust*half3(0.62,0.81,0.11));
                float cover = 0.58+grain+0.24*(1.0-smoothstep(0.0,0.18,joint));
                float snow = smoothstep(0.0,0.87,_IceWeather.x*cover);
                stone = lerp(stone,_Shore.rgb,saturate(_IceWeather.z*cover));
                stone = lerp(stone,half3(0.13,0.12,0.16),saturate(_AshCover*cover));
                glow *= (1.0-snow)*saturate(1.0-(_IceWeather.z+_AshCover)*cover);
                return lerp(stone,_Snow.rgb,snow);
            }

            half3 TempleFloor(float3 p, CosmiGround g, out half3 glow)
            {
                float2 uv = RoomUV(g);
                float2 pixel = fwidth(uv);
                float aa = max(0.003, 0.5 * max(pixel.x, pixel.y));
                float detail = 1.0 - smoothstep(0.025, 0.11, aa);
                float cell = _TempleLight.w;
                float2 q = (frac(uv / cell + 0.5) - 0.5) * cell;
                float r = length(q);
                float lane = min(abs(q.x), abs(q.y));
                float2 tile = uv * (12.0 / cell);
                float2 edge = abs(frac(tile) - 0.5);
                float seam = (0.5 - max(edge.x, edge.y)) * (cell / 12.0);
                float mortar = (1.0 - smoothstep(0.012-aa, 0.023+aa, seam)) * detail;
                float grain = CosmiNoise(p * 0.64);
                float stone = CosmiNoise(float3(floor(tile), 2.3));
                float vein = CosmiNoise(float3(uv.x*0.85 + uv.y*2.7, uv.y*0.92, stone) + grain*2.0);
                float calcite = 1.0 - smoothstep(0.012,0.065,abs(vein-0.43));
                half3 ivory = half3(0.86,0.69,0.45) * (0.75 + stone*0.34 + grain*0.18);
                ivory *= 0.91 + vein*0.17 + calcite*detail*0.15;
                half3 lapis = half3(0.065,0.115,0.19) * (0.75 + grain*0.55);
                half3 gold = half3(1.0,0.58,0.14);
                float border = min(abs(r - 3.18), abs(lane - 1.25) + max(0.0, 3.18-r));
                float band = 1.0 - smoothstep(0.14-aa, 0.15+aa, border);
                half3 base = lerp(ivory, lapis, max(band, 1.0-smoothstep(2.98-aa,3.0+aa,r)));
                base *= 1.0 - mortar*0.58;
                float relief = saturate(1.0 - abs(seam-0.035)/0.016) * detail;
                base += ivory * relief * 0.13;

                // Fold the stone into eight sectors. Each pointed petal has a light and a dark facet.
                float2 v = float2(max(abs(q.x),abs(q.y)), lane);
                if (v.y > v.x * 0.41421356) v = float2(v.x+v.y,v.x-v.y)*0.70710678;
                float petal = abs(v.x-1.66)*0.48 + v.y - 0.54;
                float inset = 1.0 - smoothstep(-0.055-aa,-0.055+aa,petal);
                half3 jewel = _TempleLight.rgb * (0.36 + 0.46*smoothstep(1.65-aa,1.67+aa,v.x));
                float bevel = smoothstep(-0.16,-0.055,petal);
                jewel *= 1.0 - bevel*0.42;
                jewel += half3(0.38,0.56,0.66) * saturate(1.0-v.y*3.0) * (0.18+vein*0.34);
                base = lerp(base, jewel, inset);
                float ring = min(abs(r-0.68),abs(r-2.86));
                float stud = length(v - float2(2.19,0.62));
                float fillet = min(min(abs(petal),ring),abs(border-0.093));
                fillet = min(fillet, abs(stud-0.093));
                float inlay = (1.0 - smoothstep(0.022-aa,0.035+aa,fillet)) * detail;
                float sun = 1.0 - smoothstep(0.54-aa,0.54+aa,r);
                base = lerp(base, gold, max(inlay,sun));
                base *= 1.0 - sun * 0.55 * (1.0-smoothstep(0.018-aa,0.03+aa,abs(r-0.41))) * detail;

                float wave = 0.5 + 0.5*cos(r*4.0 - _Time.y*2.3);
                float flare = _SolarFlare * (0.48 + wave*0.52);
                glow = gold * (sun*0.52 + inlay*0.26 + 0.16*exp2(-r*1.8));
                glow += _TempleLight.rgb * inset * (0.16 + grain*0.19);
                glow += half3(1.0,0.46,0.09) * flare * (inlay + inset*0.52 + band*0.7 + exp2(-r));
                // Keep the inlays on the paving where the entrance rises into rock.
                float rock = smoothstep(0.12,0.5,g.slope);
                glow *= 1.0-rock;
                return lerp(base, lerp(lapis,ivory,0.24+grain*0.35), rock);
            }

            half3 SpaceFloor(float3 p, CosmiGround g, out half3 glow)
            {
                float2 uv = RoomUV(g);
                float2 pixel = fwidth(uv);
                float aa = max(0.003, 0.5 * max(pixel.x, pixel.y));
                float detail = 1.0 - smoothstep(0.018, 0.075, aa);
                float cell = _SpaceLight.w;
                float2 q = (frac(uv / cell + 0.5) - 0.5) * cell;
                float r = length(q);
                float2 axis = abs(q);
                float lane = min(axis.x, axis.y);
                float2 panel = abs(frac(uv * (12.0 / cell)) - 0.5);
                float seam = (0.5 - max(panel.x, panel.y)) * (cell / 12.0);
                float joint = 1.0 - smoothstep(0.009-aa, 0.016+aa, seam);
                float rim = abs(r - 3.38);
                float track = min(rim, abs(lane - 1.22) + max(0.0, 3.4 - r));
                half3 deck = lerp(half3(0.13,0.20,0.29), half3(0.54,0.64,0.69), smoothstep(1.36,1.42,lane));
                deck *= (0.9 + 0.17 * CosmiNoise(p * 0.8)) * (1.0 - joint * detail * 0.64);
                deck = lerp(deck, half3(0.033,0.062,0.105), 1.0 - smoothstep(0.17-aa,0.18+aa,track));
                float trim = min(abs(rim - 0.23), abs(track - 0.14));
                deck += half3(0.57,0.44,0.24) * (1.0 - smoothstep(0.02-aa,0.025+aa,trim)) * detail;

                // Tilt the orbit and occlude its far arc behind the projected planet.
                float2 v = float2(q.x + q.y, q.y - q.x) * 0.707107;
                float2 orbit = float2(v.x + 0.32*v.y, v.y - 0.32*v.x);
                float band = abs(length(orbit * float2(1.0,2.75)) - 2.45);
                float disc = 1.0 - smoothstep(1.32-aa,1.32+aa,r);
                float arc = 1.0 - disc * step(0.0,orbit.y);
                float rings = arc * (1.0 - smoothstep(0.09-aa,0.1+aa,band)
                    + 0.54 * detail * (1.0 - smoothstep(0.015-aa,0.025+aa,abs(band-0.21))));
                float3 sphere = float3(v, sqrt(saturate(1.0 - dot(v,v)/1.7424)) * 1.32);
                float sun = smoothstep(-0.18,0.16,dot(sphere,float3(0.54,-0.69,0.22)));
                float clouds = CosmiNoise(sphere * float3(1.9,5.0,1.5));
                float belts = smoothstep(0.28,0.63,clouds + 0.13*sin(orbit.y*15.0));
                float2 tile = floor(q * 2.6);
                float hash = CosmiHash(float3(tile, 37.0));
                float star = length(frac(q*2.6) - 0.25 - 0.5*float2(hash,frac(hash*13.0)));
                float stars = step(0.54,hash) * (1.0 - smoothstep(0.01,0.085,star)) * detail;

                float wind = _DuneWeather.z;
                float2 dir = v / max(r,0.001);
                float phase = r*6.0 - _Time.y*2.3;
                float swirl = pow(saturate(dot(dir,float2(cos(phase),sin(phase)))), 5.0);
                float pulse = _IonStorm * (0.55 + 0.45*sin(r*8.0 - _Time.y*3.6));
                half3 tint = lerp(_SpaceLight.rgb,half3(0.35,1.0,0.88),wind);
                tint = lerp(tint,half3(0.48,0.36,1.0),_IonStorm);
                tint = lerp(tint,half3(1.0,0.39,0.075),_SolarFlare);
                float glass = 1.0 - smoothstep(3.07-aa,3.08+aa,r);
                float halo = exp2(-abs(r-1.32)*5.0);
                half3 sky = half3(0.012,0.025,0.064) + stars * 0.76;
                half3 globe = half3(0.038,0.053,0.14) + tint * (0.08 + sun*0.46) * (0.48 + belts*0.52);
                glow = lerp(sky,globe,disc) + rings * lerp(tint,half3(1,0.85,0.58),0.46) * 0.75;
                glow += tint * (halo*(0.16+_SolarFlare*0.85) + wind*swirl*0.42 + pulse*(0.12+0.52*rings));
                // Suspended dust crosses the chart without leaving a deposit on the deck.
                float haze = smoothstep(0.33,0.71,CosmiNoise(float3(q*1.4, _Time.y*0.24)));
                float ash = _AirborneAsh * (0.32 + 0.68*haze);
                glow = lerp(glow,half3(0.15,0.104,0.11),ash*0.84);
                glow += half3(1.0,0.24,0.04) * ash * (stars + 0.5*halo);
                glow += half3(0.62,0.95,0.075) * _RadDust * (haze*0.32 + stars + 0.38*rings);
                glow *= glass;
                float rail = 1.0 - smoothstep(0.032-aa,0.041+aa,track);
                glow += tint * (rail + 0.16*exp2(-track*8.0)) * (0.48 + pulse + wind*swirl + _SolarFlare*0.55);
                return lerp(deck,half3(0.015,0.028,0.064),glass);
            }

            half3 TowerFloor(float3 p, CosmiGround g, out half3 glow)
            {
                float2 uv = RoomUV(g);
                float2 pixel = fwidth(uv);
                float aa = max(0.003, 0.5 * max(pixel.x, pixel.y));
                float detail = 1.0 - smoothstep(0.02, 0.085, aa);
                float cell = _TowerLight.w;
                float2 q = abs(frac(uv / cell + 0.5) - 0.5) * cell;
                float r = length(q);
                // Fold each octant onto one spoke so the diagonal points meet without angular seams.
                float2 a = float2(max(q.x, q.y), min(q.x, q.y));
                float2 b = float2(a.x + a.y, a.x - a.y) * 0.707107;
                float2 spoke = float2(max(a.x, b.x), min(a.y, b.y));
                float star = dot(spoke, float2(0.243, 0.970)) - 0.84;
                float ring = abs(r - 3.62);
                float track = min(abs(r - 2.53), abs(a.y - 1.35) + max(0.0, 3.8 - r));
                float jewel = abs(spoke.x - 3.62) * 0.6 + spoke.y;
                float2 tile = abs(frac((uv - float2(uv.y, -uv.x)) * (10.0 / cell)) - 0.5);
                float joint = (0.5 - max(tile.x, tile.y)) * (cell * 0.07071);
                float seam = 1.0 - smoothstep(0.004 - aa, 0.014 + aa, joint);
                float grain = CosmiNoise(p * 0.48);
                float vein = abs(grain - 0.48 + 0.09 * CosmiNoise(p * 3.7));
                half3 marble = lerp(half3(0.18,0.24,0.32), half3(0.62,0.56,0.43), grain);
                marble += 0.095 * (1.0 - smoothstep(0.0,0.036,vein)) * detail;
                marble *= 1.0 - 0.46 * seam * detail;
                half3 stone = lerp(half3(0.025,0.05,0.12), marble, smoothstep(3.85-aa,3.86+aa,r));
                float facet = smoothstep(-aa,aa,a.x-b.x);
                stone = lerp(stone, lerp(half3(0.27,0.14,0.04),half3(0.95,0.69,0.29),facet),
                    1.0 - smoothstep(-aa,aa,star));
                float trim = min(abs(ring - 0.19), min(abs(star), abs(track - 0.115)));
                float gold = (1.0 - smoothstep(0.022-aa,0.027+aa,trim)) * detail;
                stone = lerp(stone, half3(0.95,0.61,0.19), gold);
                float wire = min(track, min(ring, abs(r - 0.68)));
                float lamps = 1.0 - smoothstep(0.039-aa,0.049+aa,wire);
                float gem = 1.0 - smoothstep(0.16-aa,0.17+aa,jewel);
                float surge = _IonStorm * (0.68 + 0.32 * sin(5.0 * r - _Time.y * 3.0));
                half3 light = lerp(_TowerLight.rgb, half3(0.28,0.85,1.0), surge * 0.72);
                glow = light * (0.78 * gem + lamps * (0.26 + surge) + exp2(-wire * 6.0) * (0.05 + 0.24 * surge));
                return stone;
            }

            half3 LabFloor(float3 p, CosmiGround g, out half3 glow)
            {
                float2 uv = RoomUV(g);
                float2 footprint = fwidth(uv);
                float aa = max(0.003, 0.5 * max(footprint.x, footprint.y));
                float detail = 1.0 - smoothstep(0.025, 0.095, aa);
                float cell = _LabLight.w;
                float2 room = abs(frac(uv / cell + 0.5) - 0.5) * cell;
                float2 axis = float2(max(room.x, room.y), min(room.x, room.y));
                float pitch = cell / 14.0;
                float2 tile = abs(frac(uv / pitch) - 0.5) * pitch;
                float edge = 0.5 * pitch - max(max(tile.x, tile.y), (tile.x + tile.y + 0.16) * 0.5);
                float seam = 1.0 - smoothstep(0.01 - aa, 0.018 + aa, edge);
                float lip = 1.0 - smoothstep(0.006, 0.012 + aa, abs(edge - 0.034));
                float grade = CosmiHash(float3(floor(uv / pitch), 7.0));
                float3 brush = CosmiStroke(p, g, _StrokeScale);
                half3 steel = lerp(half3(0.19, 0.27, 0.37), half3(0.43, 0.52, 0.58), grade * 0.56);
                steel *= 1.0 + brush.g * 0.32 + detail * (0.32 * lip - 0.78 * seam);

                // An octagonal service collar opens onto four paired guide rails.
                float octagon = max(axis.x, (axis.x + axis.y) * 0.7071);
                float ring = abs(octagon - 3.5);
                float rail = abs(axis.y - 1.7);
                float run = smoothstep(3.72, 3.82, octagon);
                float track = min(ring, lerp(8.0, rail, run));
                float trough = 1.0 - smoothstep(0.19 - aa, 0.21 + aa, track);
                float inset = 1.0 - smoothstep(3.22 - aa, 3.24 + aa, octagon);
                steel *= 1.0 - 0.72 * trough - 0.26 * inset;
                float stripe = 1.0 - smoothstep(0.025 - aa, 0.032 + aa, abs(rail - 0.32));
                float bars = smoothstep(0.48, 0.55, frac((axis.x + axis.y) * 2.0));
                float paint = run * stripe + bars * (1.0 - smoothstep(0.09, 0.1 + aa, abs(ring - 0.38)));
                steel = lerp(steel, half3(0.98, 0.57, 0.16), saturate(paint) * detail * saturate(0.85 + brush.b));
                float strip = 1.0 - smoothstep(0.04 - aa, 0.055 + aa, track);
                float breaks = smoothstep(0.07, 0.11, abs(frac(axis.x / pitch + 0.5) - 0.5));
                float lamps = strip * lerp(step(0.24, axis.y), breaks, run);
                float deposits = CosmiNoise(p * 0.56) * 0.75 + CosmiNoise(p * 3.8) * 0.25 + brush.g * 0.14;
                float dust = _RadDust * smoothstep(0.48, 0.86, deposits + 0.31 * seam * detail + 0.11 * trough);
                glow = _LabLight.rgb * (0.64 * lamps + 0.076 * exp2(-track * 5.0)) * (1.0 - 0.6 * dust);
                glow += half3(0.42, 0.51, 0.055) * dust * (0.22 + 0.46 * seam * detail + 0.28 * trough);
                return lerp(steel, half3(0.47, 0.52, 0.12), dust * 0.75);
            }

            half3 CaveFloor(float3 p, CosmiGround g, out half3 glow)
            {
                float3 brush = CosmiStroke(p, g, _StrokeScale);
                float bed = CosmiNoise(p * 0.25);
                float grit = CosmiNoise(p * 1.7);
                float id;
                float gap = CosmiPebbles(p * 0.69 + float3(bed, grit * 0.10, -bed) * 0.58, id);
                float aa = max(0.004, fwidth(gap) * 0.5);
                float detail = 1.0 - smoothstep(0.025, 0.13, aa);
                float joint = (1.0 - smoothstep(0.009 - aa, 0.028 + aa, gap)) * detail;
                float bevel = (1.0 - smoothstep(0.007, 0.034 + aa, abs(gap - 0.055))) * detail;
                float ore = smoothstep(0.44, 0.71, bed + 0.36 * (grit - 0.5));
                float facet = smoothstep(0.44, 0.75, grit + brush.b * 0.38);
                float sand = 1.0 - smoothstep(0.27, 0.47, bed + brush.r * 0.22);
                half3 rock = lerp(half3(0.065,0.074,0.12), half3(0.24,0.21,0.22), id);
                rock *= 0.86 + brush.g * 0.37 + grit * 0.25 - joint * 0.68;
                rock += half3(0.31,0.21,0.14) * bevel * facet;
                rock = lerp(rock, half3(0.39,0.23,0.125) * (0.74 + grit * 0.45), sand);
                // Dust settles in the fines, while crystal refraction picks out exposed facets.
                float powder = _RadDust * saturate(sand + 0.38 * joint + 0.27 * facet);
                float glint = _DuneWeather.w * facet * (0.33 + bevel + 0.5 * ore);
                glow = _CaveGlow.rgb * ore * (0.055 + 0.46 * joint + 0.16 * bevel * facet);
                glow += half3(0.32,0.49,0.045) * powder + half3(0.34,0.64,0.95) * glint;
                return rock;
            }

            // Mineral plates stay fixed to the sphere. Only the light travelling through the seams moves.
            half3 ReefFloor(float3 p, CosmiGround g, out half3 glow)
            {
                float3 brush = CosmiStroke(p, g, _StrokeScale);
                float bank = CosmiNoise(p * 0.19);
                float id;
                float ripple = CosmiNoise(p * 1.35);
                float3 warp = float3(bank, ripple, bank - ripple) * float3(0.63, 0.18, 0.15);
                float gap = CosmiPebbles(p * 0.58 + warp, id);
                float aa = max(fwidth(gap), 0.006);
                float seam = 1.0 - smoothstep(0.006, 0.027 + aa, gap);
                float lip = (1.0 - smoothstep(0.006, 0.024 + aa, abs(gap - 0.039)))
                    * smoothstep(0.35, 0.76, ripple + brush.r * 0.32);
                float silt = smoothstep(0.54, 0.74, bank + brush.r * 0.19 + (ripple - 0.5) * 0.21 - g.slope);
                float tide = CosmiNoise(p * 0.48 + _Time.y * float3(0.09, -0.05, 0.04));
                float bloom = smoothstep(0.38, 0.78, tide + brush.b * 0.23);
                half3 stone = lerp(half3(0.042, 0.083, 0.16), half3(0.12, 0.31, 0.34), id);
                stone *= 1.0 + brush.g * 0.38 - seam * 0.68;
                stone += half3(0.16, 0.28, 0.28) * lip * (0.3 + bloom);
                half3 shell = half3(0.47, 0.49, 0.43) * (0.85 + brush.b * 0.37);
                float salt = _SaltSpray * smoothstep(0.38, 0.68, bank + brush.g * 0.38);
                glow = _ReefGlow.rgb * (0.035 + 0.21 * seam + 0.075 * lip) * bloom * (1.0 - silt);
                float crystals = smoothstep(0.61, 0.79, ripple + brush.b * 0.43);
                glow += half3(0.14, 0.23, 0.26) * salt * (0.12 + crystals * 0.61 + lip * (1.0 - silt));
                return lerp(stone, shell, silt * 0.94) * (1.0 - salt * 0.28);
            }

            half3 CraterFloor(float2 uv, float3 grain, float detail, float wet, out half3 glow)
            {
                // The two nearest cooling centres define a joint. Highlight only the raised side.
                float fracture = CosmiNoise(float3(uv*1.83,7.0));
                float2 p = uv * float2(0.53,0.76) + (grain.xy - 0.5) * 0.92
                    + (fracture-0.5)*float2(0.19,-0.14);
                float2 cell = floor(p);
                float2 nearest = 8.0;
                float plate = 0.0;
                [unroll] for (int y = -1; y <= 1; y++)
                [unroll] for (int x = -1; x <= 1; x++)
                {
                    float2 id = cell + float2(x,y);
                    float2 seed = float2(CosmiHash(float3(id,3)), CosmiHash(float3(id,17)));
                    float2 delta = id + 0.20 + seed * 0.60 - p;
                    float d = dot(delta,delta);
                    if (d < nearest.x) plate = seed.x;
                    nearest = float2(min(d,nearest.x), min(nearest.y,max(d,nearest.x)));
                }
                float gap = sqrt(nearest.y) - sqrt(nearest.x);
                float broken = smoothstep(0.23,0.62,fracture);
                float joint = (1.0-smoothstep(0.008,0.04+0.074*broken,gap))*detail;
                float lip = (1.0-smoothstep(0.0,0.048,abs(gap-0.11)))*detail*plate*broken;
                float season = -_MazeExtent.w;
                half3 oxide = season < 1.5 ? half3(0.66,0.44,0.12) : season < 2.5 ? half3(0.58,0.20,0.065)
                    : season < 3.5 ? half3(0.72,0.125,0.038) : half3(0.36,0.41,0.53);
                float flow = grain.x*0.58 + grain.y*0.27 + grain.z*0.15;
                float heat = smoothstep(0.43,0.64,flow + 0.08*_SurfaceWeather.y - 0.055*wet)*broken;
                float halo = (1.0-smoothstep(0.025,0.26,gap))*heat*detail;
                half3 rock = lerp(half3(0.049,0.039,0.083),half3(0.23,0.235,0.32),grain.y);
                rock *= 1.0 + (plate-0.5)*0.48*detail;
                rock = lerp(rock,oxide,0.72*smoothstep(0.36,0.59,flow));
                rock *= 1.0-0.40*wet;
                rock += lip*half3(0.38,0.275,0.20) + wet*smoothstep(0.59,0.76,grain.z)*half3(0.14,0.22,0.29);
                rock = lerp(rock,half3(0.026,0.012,0.028),joint);
                float cover = (0.46 + grain.y + 0.28*joint)*(1.0-0.81*halo);
                float ash = saturate(_AshCover*cover + _MazeExotic*(0.12+0.34*grain.z));
                float snow = smoothstep(0.04,0.84,_IceWeather.x*cover);
                rock = lerp(rock,_Shore.rgb,saturate(_IceWeather.z*cover));
                rock = lerp(rock,half3(0.245,0.215,0.25),ash);
                rock = lerp(rock,_Snow.rgb,snow);
                float pulse = 0.88 + 0.12*sin(_Time.y*1.7 + grain.x*16.0);
                glow = (half3(1.85,0.39,0.036)*joint*heat + half3(0.45,0.048,0.005)*halo)
                    * pulse*(1.0-snow)*(1.0-ash*0.65);
                glow += _RadDust*lip*half3(0.33,0.46,0.045)*(1.0-snow);
                return rock;
            }

            half3 MazeFloor(float3 pos, CosmiGround g, float3 grain, half3 ground, out half3 glow)
            {
                glow = 0;
                if (dot(g.up, cross(_RoomNorth.xyz, _RoomEast.xyz)) <= 0.1) return ground;
                float2 uv = RoomUV(g);
                float2 edge = abs(uv) - _MazeExtent.xy;
                float mask = 1.0 - smoothstep(-2.0, 3.5, max(edge.x, edge.y));
                if (_MazeExtent.w < 0.0)
                    mask = 1.0 - smoothstep(-2.0,3.5,_Radius*atan(length(uv)/_Radius)-_MazeExtent.x);
                if (mask <= 0) return ground;

                float detail = 1.0 - smoothstep(18.0, 64.0, distance(pos, _WorldSpaceCameraPos));
                float wet = saturate(_IceWeather.y + _SurfaceWeather.x);
                UNITY_BRANCH if (_LabyrinthLight.w > 0.0)
                {
                    half3 stone = LabyrinthFloor(pos,g,glow);
                    glow *= mask;
                    return lerp(ground,stone,mask);
                }
                UNITY_BRANCH if (_MazeExtent.w < 0.0)
                {
                    half3 rock = CraterFloor(uv,grain,detail,wet,glow);
                    glow *= mask;
                    return lerp(ground,rock,mask);
                }
                UNITY_BRANCH if (_MazeExtent.w > 0.0)
                {
                    // Broad moss banks remain readable after individual roots and fallen leaves fade.
                    float season = _MazeExtent.w;
                    half3 moss = season < 1.5 ? half3(0.38,0.66,0.12) : season < 2.5 ? half3(0.10,0.44,0.16)
                        : season < 3.5 ? half3(0.59,0.34,0.065) : half3(0.30,0.44,0.39);
                    float patchNoise = CosmiNoise(pos*0.84+21.0);
                    float bank = smoothstep(0.36,0.62,dot(grain,float3(0.18,0.41,0.21)) + patchNoise*0.20 - g.slope*0.16);
                    float channel = uv.x*0.23 + grain.y*1.35 + patchNoise*0.16;
                    float root = frac(channel + 0.5) - 0.5;
                    float fork = saturate((CosmiNoise(pos*0.39+11.0)-0.37)*2.4);
                    float twig = (root - fork*fork*0.28)*1.9;
                    if (abs(twig) < abs(root)) root = twig;
                    float bark = (1.0-smoothstep(0.009,0.045,abs(root))) * smoothstep(0.34,0.61,grain.y)*detail;
                    half3 bed = lerp(half3(0.026,0.075,0.079),moss,bank);
                    bed = lerp(bed,ground,0.16);
                    bed = lerp(bed,half3(0.105,0.047,0.024) + half3(0.31,0.16,0.045)
                        * smoothstep(-0.015,0.021,root),bark);

                    // Scatter tapered leaves with a pale midrib along the banks.
                    float2 grid = uv*1.24 + grain.xy*0.8;
                    float2 seed = float2(CosmiHash(float3(floor(grid),5)),CosmiHash(float3(floor(grid),13)));
                    float2 q = frac(grid) - 0.5 + (seed-0.5)*0.32;
                    float angle = seed.x*3.14159;
                    q = float2(q.x*cos(angle)-q.y*sin(angle),q.x*sin(angle)+q.y*cos(angle));
                    float leaf = (1.0-smoothstep(0.088,0.129,abs(q.y)+1.96*q.x*q.x))
                        * smoothstep(0.38,0.54,seed.y+grain.z*0.2) * detail;
                    half3 litter = season == 3 ? half3(0.97,0.24,0.034) : lerp(moss,half3(0.98,0.70,0.19),seed.y);
                    bed = lerp(bed,litter + 0.19*(1.0-smoothstep(0.0,0.024,abs(q.y))),leaf);
                    float pool = (1.0-bank)*(1.0-bark)*saturate(wet-0.3*_SurfaceWeather.y);
                    bed *= 1.0-0.27*wet;
                    bed = lerp(bed,half3(0.085,0.29,0.32),pool);
                    bed += half3(0.21,0.35,0.31)*pool*smoothstep(0.62,0.76,grain.z)*detail;
                    float cover = 0.58 + grain.y + 0.28*(1.0-bank);
                    bed = lerp(bed,_Shore.rgb,saturate(_IceWeather.z*cover));
                    bed = lerp(bed,half3(0.135,0.118,0.145),saturate(_AshCover*cover));
                    float snow = smoothstep(0.0,0.78,_IceWeather.x*cover);
                    float motes = smoothstep(0.68,0.80,grain.z)*(0.55+0.45*sin(_Time.y*1.9+channel*8.0));
                    glow = mask*(1.0-snow)*detail*(_MazeExotic*half3(0.21,0.97,0.62)*(motes+leaf*0.52)
                        + _RadDust*half3(0.66,0.78,0.08)*bark);
                    return lerp(ground,lerp(bed,_Snow.rgb,snow),mask);
                }

                // Two oblique fracture families share a displaced bank, with frost only on the raised lip.
                float2 phase = float2(uv.x + 0.58*uv.y, uv.y - 0.32*uv.x) * float2(0.16,0.29)
                    + grain.xz * float2(1.3,0.06) + grain.y * 0.19;
                float2 gap = frac(phase + 0.5) - 0.5;
                float cut = abs(gap.x) < abs(gap.y) || grain.y < 0.47 ? gap.x : gap.y;
                float fissure = (1.0 - smoothstep(0.008,0.042,abs(cut))) * detail;
                float rim = (1.0 - smoothstep(0.0,0.023,abs(cut - 0.045))) * detail;
                float frost = smoothstep(0.38,0.72, dot(grain,float3(0.64,0.29,0.07)) + g.slope*0.32 - wet*0.18 + _MazeExtent.z);
                half3 ice = lerp(half3(0.045,0.23,0.43), half3(0.25,0.73,0.80), smoothstep(0.18,0.54,grain.x));
                ice = lerp(ice, _Snow.rgb, frost);
                ice = lerp(ice, _Mid.rgb, 0.19 * (1.0 - frost));
                ice = lerp(ice, half3(0.012,0.11,0.24), fissure * (0.94 - frost*0.66));
                ice += half3(0.49,0.83,0.93) * rim * (1.0 - frost);
                float cover = 0.55 + grain.y + fissure*0.35;
                ice = lerp(ice, _Shore.rgb, saturate(_IceWeather.z*cover));
                ice = lerp(ice, half3(0.14,0.12,0.16), saturate(_AshCover*cover));
                ice = lerp(ice, _Snow.rgb, smoothstep(0.0,0.65,_IceWeather.x*cover));
                float sparkle = smoothstep(0.68,0.84,grain.z) * pow(saturate(sin(phase.x*13.0 + _Time.y*2.2)),6.0);
                glow = mask * _IceWeather.w * half3(0.46,0.89,1.0) * (0.30*rim + sparkle*detail);
                glow += mask * _RadDust * half3(0.32,0.48,0.045) * (rim + 0.12*frost);
                return lerp(ground, ice, mask);
            }

            float4 _CosmiPoolPose[19];
            float _CosmiPoolPoseValid;

            // Project the segment onto the plane perpendicular to the unit reflection ray.
            float PoolBone(float3 ws, float3 ray, int a, int b, float radius)
            {
                float3 p = _CosmiPoolPose[a].xyz - ws;
                float3 v = _CosmiPoolPose[b].xyz - _CosmiPoolPose[a].xyz;
                float3 axis = v - ray * dot(ray, v);
                float u = saturate(-dot(p, axis) / max(dot(axis, axis), 1e-6));
                float3 q = p + u * v;
                return length(q - ray * max(0, dot(q, ray))) - radius;
            }

            float PoolRig(float3 ws, float3 ray)
            {
                float edge = min(PoolBone(ws, ray, 0, 1, 0.18), PoolBone(ws, ray, 1, 2, 0.105));
                edge = min(edge, PoolBone(ws, ray, 2, 2, 0.165));
                edge = min(edge, PoolBone(ws, ray, 3, 6, 0.095));
                [unroll] for (int i = 3; i < 15; i += 3)
                {
                    edge = min(edge, PoolBone(ws, ray, i, i + 1, i < 9 ? 0.078 : 0.102));
                    edge = min(edge, PoolBone(ws, ray, i + 1, i + 2, i < 9 ? 0.057 : 0.073));
                }
                edge = min(edge, PoolBone(ws, ray, 5, 15, 0.045));
                edge = min(edge, PoolBone(ws, ray, 8, 16, 0.045));
                edge = min(edge, PoolBone(ws, ray, 11, 17, 0.063));
                edge = min(edge, PoolBone(ws, ray, 14, 18, 0.063));
                return edge;
            }

            // Trace the reflected ray through the bole, lower boughs and crown.
            // The root channel also contains rocks, so require canopy at the trunk.
            float PoolSilhouette(float3 ws, float3 ray, float3 up, float elevation)
            {
                float3 stepWS = ray / max(0.14, elevation);
                half2 trunk = CosmiFloorMask(ws + stepWS * 1.05);
                float3 bough = ws + stepWS * 2.85;
                float3 top = ws + stepWS * 4.6;
                // Inverse sample displacement follows the canopy, leaving the bole fixed.
                float3 wind = CosmiWindDir(up);
                float3 rel = top - _CosmiPlanet.xyz;
                float along = dot(rel, wind);
                float sway = CosmiCrownSway(along, dot(rel, cross(up, wind)));
                float3 bend = wind * (_CosmiWind.x * (0.09 + 0.21 * sway));
                bough -= bend * 0.43;
                top -= bend;
                float lower = CosmiFloorMask(bough).y;
                float crown = CosmiFloorMask(top).y;
                float trees = smoothstep(0.42, 0.92, trunk.x) * trunk.y;
                UNITY_BRANCH if (max(lower, crown) > 0.1)
                {
                    // World-anchored gaps keep the leaf edge stable during a camera orbit.
                    float leaves = CosmiNoise(lerp(bough, top, smoothstep(-0.15, 0.15, crown - lower)) * 3.8);
                    // Separate the low fork from the fine leaf clusters above it.
                    float flutter = sin(_Time.y * 4.6 + along * 1.7) * _CosmiWind.x;
                    float tuft = CosmiNoise((top + up * (0.036 * flutter)) * 8.1);
                    float fork = CosmiFloorMask(ws + stepWS * 1.95).x;
                    trees = max(trees, smoothstep(0.38, 0.85, fork) * lower * 0.87);
                    float canopy = max(lower * (0.72 + 0.23 * leaves), crown * (0.83 + 0.29 * tuft));
                    trees = max(trees, smoothstep(0.32, 0.68, canopy + (leaves - 0.5) * 0.52)
                        * (0.71 + leaves * 0.23));
                }

                // A view-facing slice at the actor's feet keeps the head and shoulders
                // anchored while the camera turns. Ignore stale grass wakes.
                float3 lateral = ray - up * elevation;
                float invLength = rcp(max(0.001, dot(lateral, lateral)));
                float actor = 0;
                float3 feet = _CosmiPlayer.xyz - ws;
                float t = dot(feet, lateral) * invLength;
                if (_CosmiPlayer.w > 0 && t > 0 && t < 12)
                {
                    float3 delta = ray * t - feet;
                    float h = dot(delta, up);
                    float d = length(delta - up * h);
                    UNITY_BRANCH if (_CosmiPoolPoseValid > 0.5)
                    {
                        UNITY_BRANCH if (d < 1.6 && abs(h - 0.9) < 1.7)
                        {
                            float aa = 0.016 + t * 0.002;
                            actor = (1.0 - smoothstep(-aa, aa, PoolRig(ws, ray))) * (1.0 - smoothstep(9.0, 12.0, t));
                        }
                    }
                    else
                    {
                        float head = length(float2(d, (h - 1.55) * 0.82)) - 0.154;
                        float width = 0.165 + 0.06 * smoothstep(0.96, 1.24, h);
                        width += 0.055 * (1.0 - smoothstep(0.73, 0.96, h));
                        width -= 0.14 * smoothstep(1.24, 1.39, h);
                        float torso = max(d - width, abs(h - 1.06) - 0.36);
                        float sleeve = smoothstep(0.86, 1.25, h);
                        float arm = length(float2(d - 0.30 + sleeve * 0.07, max(0, abs(h - 1.04) - 0.20)))
                            - (0.05 + sleeve * 0.035);
                        float leg = length(float2(d - 0.12 + h * 0.045, max(0, abs(h - 0.41) - 0.36)))
                            - (0.072 + 0.025 * smoothstep(0.45, 0.76, h));
                        float edge = min(min(head, torso), min(arm, leg));
                        float aa = 0.016 + t * 0.002;
                        float body = 1.0 - smoothstep(-aa, aa, edge);
                        actor = body * (1.0 - smoothstep(9.0, 12.0, t));
                    }
                }
                return max(trees, actor) * smoothstep(0.03, 0.16, elevation);
            }

            // Recover the surface gradient in metres without a UV frame at cube-face seams.
            float3 GeologicalNormal(float3 p, float3 normalWS, float reliefM)
            {
                float3 dx = ddx(p), dy = ddy(p);
                float2 dh = float2(ddx(reliefM), ddy(reliefM));
                float footprint = max(dot(dx, dx), dot(dy, dy));
                float fade = 1.0 - smoothstep(0.0016, 0.0324, footprint);
                UNITY_BRANCH if (fade <= 0.0 || all(dh == 0.0)) return normalWS;

                float3 u = cross(dy, normalWS), v = cross(normalWS, dx);
                float det = dot(dx, u);
                float3 grad = (dh.x * u + dh.y * v) * sign(det);
                // Limit the tilt on silhouettes and across abrupt changes of stone.
                grad *= rsqrt(max(1e-20, det * det + 2.25 * dot(grad, grad)));
                return normalize(normalWS - grad * fade);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                CosmiGround g = CosmiGroundAt(i.positionWS, n);
                half3 albedo, glow = 0;
                half2 floorMask = 0;
                float pool = 0;
                float rockFilm = 0;
                float reliefM = 0;
                UNITY_BRANCH if (_LabLight.w > 0.0)
                {
                    albedo = LabFloor(i.positionWS, g, glow);
                }
                else if (_LabyrinthLight.w > 0.0 && _MazeExtent.x == 0.0)
                {
                    albedo = LabyrinthFloor(i.positionWS, g, glow);
                }
                else if (_TempleLight.w > 0.0)
                {
                    albedo = TempleFloor(i.positionWS, g, glow);
                }
                else if (_SpaceLight.w > 0.0)
                {
                    albedo = SpaceFloor(i.positionWS, g, glow);
                }
                else if (_TowerLight.w > 0.0)
                {
                    albedo = TowerFloor(i.positionWS, g, glow);
                }
                else if (_CaveGlow.w > 0.5)
                {
                    albedo = CaveFloor(i.positionWS, g, glow);
                }
                else if (_ReefGlow.w > 0.5)
                {
                    albedo = ReefFloor(i.positionWS, g, glow);
                }
                else
                {
                    float grass, flowers;
                    float3 nNoise, fineStroke;
                    albedo = CosmiBiomeColor(i.positionWS, g, i.river, grass, nNoise, fineStroke, flowers, rockFilm, reliefM);
                    // Carry the clumps' cool contact shadows into the midground using the sampled
                    // brush texture. Suppress litter on snow and riverbeds.
                    float turf = grass * _StrokeStrength * (1.0 - saturate(_IceWeather.x * 2.0 + i.river * 4.0));
                    // Group small strokes into broad gold and cool green patches along the slopes.
                    float tuft = fineStroke.r * 0.58 + fineStroke.b * 0.26 + (nNoise.x - 0.5) * 0.46;
                    float fleck = smoothstep(-0.095, 0.14, tuft + fineStroke.g * 0.16);
                    albedo *= 1.0 + turf * lerp(half3(-0.23, -0.105, 0.04), half3(0.30, 0.13, -0.055), fleck);
                    floorMask = CosmiFloorMask(i.positionWS);
                    albedo = CosmiMeadowTint(albedo, i.positionWS, g, flowers * (1.0 - floorMask.y), nNoise, fineStroke);
                    float scorch = CosmiScorchMask(i.positionWS);
                    albedo = ForestLitter(albedo, i.positionWS, g.up, saturate(turf * floorMask.y * 1.5) * (1.0 - scorch),
                        length(fwidth(i.positionWS)), floorMask.x);
                    // V19: Outdoor concave wetness (trapped in hollows/root pockets post-rain) vs convex dry/snow ridges.
                    if (_FrozenGround < 0.5 && (_CosmiSceneryWeather.x > 0.01 || _CosmiSceneryWeather.y > 0.01))
                    {
                        float flat = 1.0 - smoothstep(0.12, 0.42, g.slope);
                        float hollow = saturate((0.55 - nNoise.y) * 1.8 + floorMask.x * 0.65);
                        float liveRain = _CosmiWeatherActive.x;
                        float postWet = lerp(smoothstep(0.18, 0.72, hollow), lerp(0.55, 1.0, hollow), smoothstep(0.02, 0.16, liveRain));
                        float wetTerrain = _CosmiSceneryWeather.y * flat * postWet * (1.0 - _CosmiSceneryWeather.x * 0.75);
                        albedo *= 1.0 - wetTerrain * 0.24;
                        if (_MazeExtent.x == 0.0)
                            pool = wetTerrain * smoothstep(0.19, 0.58, hollow + fineStroke.g * 0.16)
                                * (1.0 - smoothstep(0.004, 0.035, g.slope)) * (1.0 - _CosmiSceneryWeather.x);
                        float convex = saturate((nNoise.y - 0.35) * 1.6) * (1.0 - hollow * 0.5);
                        float ridgeSnow = smoothstep(0.18, 0.78, _CosmiSceneryWeather.x * flat * convex);
                        albedo = lerp(albedo, _Snow.rgb, ridgeSnow * 0.45);
                    }
                    // V26: Blend fire scorch discs seamlessly into darkened ash soil.
                    if (scorch > 0.001)
                    {
                        albedo = lerp(albedo, half3(0.09, 0.075, 0.065), scorch * 0.85);
                        rockFilm *= 1.0 - scorch;
                    }
                    albedo = CosmiRiverbed(albedo, i.positionWS, g, i.river, nNoise, fineStroke);
                    UNITY_BRANCH if (_MazeExtent.x > 0.0)
                        albedo = MazeFloor(i.positionWS, g, nNoise, albedo, glow);
                }

                n = CosmiCliffNormal(i.positionWS, n, g.up);
                float3 faceNormal = n;
                if (_MazeExtent.x == 0.0)
                    n = GeologicalNormal(i.positionWS, n, reliefM);
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float shadowAtten = light.shadowAttenuation;
                // V16: Outdoor-only fusion of contact occlusion with URP main-light shadows (indoor floors have floorMask == 0).
                albedo = CosmiFloorShadowBlend(albedo, floorMask, shadowAtten);
                float cloudLight = CosmiCloudLight(i.positionWS);
                // Hemisphere ambient: faces turned to the sky take the zenith colour, undersides the ground bounce.
                half3 ambient = SampleSH(n) * lerp(0.75, 1.25, saturate(dot(n, g.up)));
                half3 lit = CosmiToonLit(albedo, n, i.positionWS, light.color, light.direction, shadowAtten,
                    cloudLight, _Shadow.rgb, _Bands, ambient);
                // Keep bevels readable within a single cel band, including faces in full shade.
                float3 fill = g.up * 0.62 + light.direction * (0.46 * shadowAtten * cloudLight);
                float cavity = saturate(-reliefM * 11.0) * (_MazeExtent.x == 0.0 ? 1.0 : 0.0);
                lit *= clamp(1.0 + dot(n - faceNormal, fill) - cavity * 0.34, 0.48, 1.42);
                // V17: Wind-synced canopy dappled light on outdoor forest floor only.
                if (floorMask.y > 0.08)
                {
                    float dapple = CosmiCanopyDapple(i.positionWS, g.up, light.direction, floorMask, cloudLight, light.shadowAttenuation);
                    lit = CosmiCanopyLight(lit, albedo, light.color, dapple);
                }
                // Thin films follow the rock normal. Reserve cloud and silhouette sampling for pools.
                UNITY_BRANCH if (rockFilm > 0.001 && _CosmiUnderwater.x <= 0.0 && _MazeExtent.x == 0.0)
                {
                    float3 view = GetWorldSpaceNormalizeViewDir(i.positionWS);
                    float3 reflected = reflect(-view, n);
                    float elevation = dot(reflected, g.up);
                    float rim = 1.0 - saturate(dot(n, view));
                    half3 sky = lerp(_CosmiSkyHorizon.rgb, _CosmiSkyZenith.rgb, saturate(elevation));
                    float gloss = smoothstep(0.94, 0.998, dot(reflected, light.direction));
                    lit += rockFilm * (sky * smoothstep(-0.12, 0.24, elevation) * (0.085 + 0.52 * rim * rim)
                        + light.color * (gloss * shadowAtten * cloudLight * 0.38));
                }
                UNITY_BRANCH if (pool > 0.01 && _CosmiUnderwater.x <= 0.0)
                {
                    float3 view = SafeNormalize(_WorldSpaceCameraPos - i.positionWS);
                    float3 normal = normalize(lerp(n, g.up, 0.78));
                    float3 reflected = reflect(-view, normal);
                    float elevation = saturate(dot(reflected, g.up));
                    float grazing = 1.0 - saturate(dot(normal, view));
                    float fresnel = 0.12 + 0.68 * grazing * grazing * grazing;
                    half3 sky = lerp(_CosmiSkyHorizon.rgb, _CosmiSkyZenith.rgb, sqrt(elevation));
                    float3 hit = CosmiCloudHit(i.positionWS, reflected);
                    float cloud = CosmiCloudDensity(CosmiUp(hit)) * smoothstep(0.015, 0.12, elevation);
                    sky = lerp(sky, _CosmiSkyHorizon.rgb * 0.55 + _CosmiSunColor.rgb * 0.65, cloud);
                    float glint = pow(saturate(dot(reflected, light.direction)), 144.0);
                    float silhouette = 0;
                    float3 toEye = _WorldSpaceCameraPos - i.positionWS;
                    float rangeSq = dot(toEye, toEye);
                    UNITY_BRANCH if (rangeSq < 324.0 && elevation > 0.03)
                    {
                        silhouette = PoolSilhouette(i.positionWS, reflected, g.up, elevation)
                            * (1.0 - smoothstep(144.0, 324.0, rangeSq));
                        sky = lerp(sky, lit * 0.24 + _CosmiSkyHorizon.rgb * 0.045, silhouette);
                    }
                    lit = lerp(lit, sky, pool * fresnel * (1.0 - floorMask.y * 0.72 * (1.0 - silhouette)));
                    lit += light.color * (glint * pool * shadowAtten * cloudLight * 0.85 * (1.0 - silhouette));
                }
                lit += CosmiPointLights(albedo, n, i.positionWS, i.positionCS);
                return half4(CosmiAtmosphere(lit + glow, i.positionWS, i.fog, light.direction), 1);
            }
            ENDHLSL
        }

        // Keep the forward UnityPerMaterial layout for SRP batching, including shadow draws.
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ColorMask 0
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_instancing
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "CosmiBiome.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "CosmiBiome.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }
    }
}
