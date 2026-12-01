// P1-14 light shafts (vision.md#美術投資 第 4 項): sunlight scattered by the height-fog medium, marched at reduced
// resolution through the main-light shadow map and the cloud shadows, then added over the frame. Trees, cliffs and
// cloud gaps cut it into beams. Driven by VolumetricAtmosphere; the underwater shafts are UnderwaterView's, not this.
Shader "Hidden/Cosmimera/VolumetricShafts"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        ENDHLSL

        Pass
        {
            Name "March"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "../../Art/Shaders/CosmiAtmosphere.hlsl"

            #define COSMI_MAX_SHAFT_STEPS 32

            // Distance along dir from origin to the sea surface sphere, or -1. The depth texture holds opaques only,
            // so without this the march would run on under the water down to the seabed.
            float SeaHit(float3 origin, float3 dir)
            {
                float seaR = _CosmiUnderwater.z;
                if (seaR <= 0.0) return -1.0;
                float3 oc = origin - _CosmiPlanet.xyz;
                float b = dot(oc, dir);
                float c = dot(oc, oc) - seaR * seaR;
                float disc = b * b - c;
                if (c < 0.0 || disc < 0.0) return -1.0;
                float t = -b - sqrt(disc);
                return t > 0.0 ? t : -1.0;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                float raw = SampleSceneDepth(uv);
            #if UNITY_REVERSED_Z
                bool sky = raw <= 1e-6;
            #else
                bool sky = raw >= 1.0 - 1e-6;
                raw = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, raw);
            #endif
                float3 cam = _WorldSpaceCameraPos;
                float3 target = ComputeWorldSpacePosition(uv, raw, UNITY_MATRIX_I_VP);
                float3 ray = target - cam;
                float dist = length(ray);
                float3 dir = ray / max(dist, 1e-4);
                float maxDist = _CosmiVolShaft.y;
                dist = sky ? maxDist : min(dist, maxDist);
                float sea = SeaHit(cam, dir);
                if (sea > 0.0) dist = min(dist, sea);

                Light sun = GetMainLight();
                int steps = clamp((int)_CosmiVolShaft.z, 1, COSMI_MAX_SHAFT_STEPS);
                float stepLen = dist / steps;
                // Per-pixel start offset turns banding between steps into fine noise the composite blur removes.
                // Not animated: without TAA a moving pattern would crawl.
                float jitter = InterleavedGradientNoise(input.positionCS.xy, 0);
                float transmittance = 1.0;
                float scatter = 0.0;
                [loop] for (int i = 0; i < COSMI_MAX_SHAFT_STEPS; i++)
                {
                    if (i >= steps) break;
                    float3 p = cam + dir * ((i + jitter) * stepLen);
                    float sigma = CosmiVolDensity(p);
                    float lit = MainLightRealtimeShadow(TransformWorldToShadowCoord(p)) * CosmiCloudLight(p);
                    scatter += transmittance * sigma * stepLen * lit;
                    transmittance *= exp(-sigma * stepLen);
                }

                float phase = CosmiPhase(dot(dir, sun.direction), _CosmiVolFog.w);
                // The sky dome already paints its own halo round the sun: half the air in front of it keeps the
                // clouds readable instead of washing the whole sky out at dawn.
                if (sky) phase *= 0.5;
                return half4(scatter * phase * _CosmiVolShaft.x, 0, 0, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Composite"
            Blend One One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "../../Art/Shaders/CosmiAtmosphere.hlsl"

            float4 _ShaftTexel; // xy = 1 / size of the march texture (Blitter does not set _BlitTexture_TexelSize)

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                float2 texel = _ShaftTexel.xy;
                // Five-tap tent over the low-resolution march: hides its jitter and its blocky upsample.
                float s = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).r * 0.4;
                s += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + texel * float2(1.0, 1.0)).r * 0.15;
                s += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + texel * float2(-1.0, 1.0)).r * 0.15;
                s += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + texel * float2(1.0, -1.0)).r * 0.15;
                s += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + texel * float2(-1.0, -1.0)).r * 0.15;
                // Soft cap: looking into the sun through dense fog the integral runs away and whites out the frame;
                // the shafts stay below the sun's own colour so what is behind them still reads.
                s = 0.6 * (1.0 - exp(-s));
                float bands = _CosmiVolShaft.w;
                if (bands > 0.5)
                {
                    // Toon option: flat steps with a narrow soft edge, like the cel ramp on the ground.
                    float y = s * bands;
                    s = (floor(y) + smoothstep(0.75, 1.0, frac(y))) / bands;
                }

                return half4(_CosmiSunColor.rgb * s, 0);
            }
            ENDHLSL
        }
    }
}
