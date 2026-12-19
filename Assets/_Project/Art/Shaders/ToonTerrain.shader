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
        [HideInInspector] _IceWeather ("Snow, water, sand, diamond dust", Vector) = (0,0,0,0)
        [HideInInspector] _SurfaceWeather ("Rain, heat, spores, miasma", Vector) = (0,0,0,0)
        [HideInInspector] _DuneWeather ("Wind, blowing sand, tornado, crystal dust", Vector) = (0,0,0,0)
        [HideInInspector] _ReefGlow ("Deep sea bioluminescence", Vector) = (0,0,0,0)
        [HideInInspector] _SaltSpray ("Salt spray", Float) = 0
        [HideInInspector] _SolarFlare ("Solar flare", Float) = 0
        [HideInInspector] _RadDust ("Radiation dust", Float) = 0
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

            half4 Frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                CosmiGround g = CosmiGroundAt(i.positionWS, n);
                half3 albedo, glow = 0;
                UNITY_BRANCH if (_ReefGlow.w > 0.5)
                {
                    albedo = ReefFloor(i.positionWS, g, glow);
                }
                else
                {
                    float grass;
                    float3 nNoise, fineStroke;
                    albedo = CosmiBiomeColor(i.positionWS, g, i.river, grass, nNoise, fineStroke);
                    albedo = CosmiMeadowTint(albedo, i.positionWS, g, grass);
                    albedo = CosmiRiverbed(albedo, i.positionWS, g, i.river, nNoise, fineStroke);
                }

                n = CosmiCliffNormal(i.positionWS, n, g.up);
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                // Hemisphere ambient: faces turned to the sky take the zenith colour, undersides the ground bounce.
                half3 ambient = SampleSH(n) * lerp(0.75, 1.25, saturate(dot(n, g.up)));
                half3 lit = CosmiToon(albedo, n, i.positionWS, light.color, light.direction, light.shadowAttenuation,
                    _Shadow.rgb, _Bands, ambient);
                lit += CosmiPointLights(albedo, n, i.positionWS, i.positionCS);
                return half4(CosmiAtmosphere(lit + glow, i.positionWS, i.fog, light.direction), 1);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
