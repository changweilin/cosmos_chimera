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
                // Gentle low-altitude mist enrichment inside canopy near dawn/dusk.
                float sunElev = _CosmiPlanet.w > 0.0 ? dot(CosmiUp(cam), sun.direction) : sun.direction.y;
                float dawnFactor = saturate(1.0 - abs(sunElev - 0.16) / 0.28) * saturate(_CosmiSunDisc.a * 2.0);
                [loop] for (int i = 0; i < COSMI_MAX_SHAFT_STEPS; i++)
                {
                    if (i >= steps) break;
                    float sampleDist = (i + jitter) * stepLen;
                    float3 p = cam + dir * sampleDist;
                    float sigma = CosmiVolDensity(p);
                    if (dawnFactor > 0.01 && _CosmiFloorOrigin.w > 0.5)
                    {
                        float canopy = CosmiFloorMask(p).y;
                        float lowAlt = exp(-max(CosmiVolAltitude(p), 0.0) / 14.0);
                        sigma *= 1.0 + canopy * lowAlt * dawnFactor * 0.65;
                    }
                    float nearAtten = smoothstep(2.0, 9.5, sampleDist);
                    float lit = MainLightRealtimeShadow(TransformWorldToShadowCoord(p)) * CosmiCloudLight(p);
                    // Only the light lost over this segment can scatter toward the eye.
                    float next = transmittance * exp(-sigma * stepLen);
                    scatter += (transmittance - next) * lit * nearAtten;
                    transmittance = next;
                }

                float phase = CosmiPhase(dot(dir, sun.direction), _CosmiVolFog.w);
                // The sky dome already paints its own halo round the sun: half the air in front of it keeps the
                // clouds readable instead of washing the whole sky out at dawn.
                if (sky) phase *= 0.5;
                // Match the composite's eye depth even where the ray march stops early.
                float eyeDist = sky ? maxDist : min(abs(dot(ray, -UNITY_MATRIX_V[2].xyz)), maxDist);
                return half4(scatter * phase * _CosmiVolShaft.x, eyeDist, 0, 1);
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "../../Art/Shaders/CosmiAtmosphere.hlsl"

            float4 _ShaftTexel; // xy = 1 / size of the march texture (Blitter does not set _BlitTexture_TexelSize)

            float2 TapWeight(float2 sampleUV, float centerDepth, float invSigma, float baseWeight)
            {
                float2 sd = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, sampleUV).rg;
                float w = baseWeight * exp(-abs(sd.y - centerDepth) * invSigma);
                return float2(sd.x * w, w);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                float2 texel = _ShaftTexel.xy;
                float raw = SampleSceneDepth(uv);
            #if UNITY_REVERSED_Z
                bool sky = raw <= 1e-6;
            #else
                bool sky = raw >= 1.0 - 1e-6;
            #endif
                float maxDist = max(_CosmiVolShaft.y, 1.0);
                float centerDepth = sky ? maxDist : min(LinearEyeDepth(raw, _ZBufferParams), maxDist);
                float invSigma = 1.0 / max(centerDepth * 0.12, 1.5);

                // Depth-aware bilateral 5-tap upsample prevents shafts from bleeding across ridges & tree silhouettes.
                float2 acc = TapWeight(uv, centerDepth, invSigma, 0.40);
                acc += TapWeight(uv + texel * float2(1.0, 1.0), centerDepth, invSigma, 0.15);
                acc += TapWeight(uv + texel * float2(-1.0, 1.0), centerDepth, invSigma, 0.15);
                acc += TapWeight(uv + texel * float2(1.0, -1.0), centerDepth, invSigma, 0.15);
                acc += TapWeight(uv + texel * float2(-1.0, -1.0), centerDepth, invSigma, 0.15);
                // A thin branch may have no matching tap. Fade instead of importing bright sky.
                float s = acc.x / max(acc.y, 0.05);

                // Soft cap keeps dark forest shadows crisp instead of washing out toward the sun.
                s = 0.46 * (1.0 - exp(-s * 1.1));
                float bands = _CosmiVolShaft.w;
                if (bands > 0.5)
                {
                    // Toon option: flat steps with a narrow soft edge, like the cel ramp on the ground.
                    float y = s * bands;
                    s = (floor(y) + smoothstep(0.75, 1.0, frac(y))) / bands;
                }

                // Attenuate after quantisation so dense fog keeps the same visible bands.
                float dense = smoothstep(0.012, 0.045, _CosmiVolFog.x);
                return half4(_CosmiSunColor.rgb * (s * (1.0 - 0.8 * dense)), 0);
            }
            ENDHLSL
        }
    }
}
