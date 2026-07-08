Shader "Raymarch/Quest URP Mandelbox"
{
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent-50"
        }

        Pass
        {
            Name "Raymarch Full Screen"
            Cull Off
            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON
            #pragma shader_feature_local_fragment _RAYMARCH_AO
            #pragma shader_feature_local_fragment _RAYMARCH_SHADOWS
            #pragma shader_feature_local_fragment _RAYMARCH_REFLECTIONS
            #pragma shader_feature_local_fragment _RAYMARCH_SCENE_DEPTH

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #if defined(_RAYMARCH_SCENE_DEPTH)
                #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #endif

            struct Attributes
            {
                uint vertexID : SV_VertexID;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            int _MaxSteps;
            int _FractalIterations;
            float _MaxDistance;
            float _HitEpsilon;
            float _AdaptiveEpsilon;
            float3 _FractalCenter;
            float _FractalScale;
            float _MandelboxBounds;
            float _ScaleBox;
            float _FoldingLimit;
            float _FixedRadius2;
            float _MinRadius2;
            float _BoxBreathe;
            float _RotationRadians;
            float _FractalTime;
            float3 _LightDirection;
            float4 _LightColor;
            float _LightIntensity;
            float4 _PaletteA;
            float4 _PaletteB;
            float _GlowIntensity;
            float _Exposure;
            float _Saturation;
            float _HueShift;
            float _PaletteWarmth;

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = GetFullScreenTriangleVertexPosition(input.vertexID);
                output.uv = GetFullScreenTriangleTexCoord(input.vertexID);
                return output;
            }

            float3 RotateY(float3 p, float angle)
            {
                float sineValue;
                float cosineValue;
                sincos(angle, sineValue, cosineValue);
                return float3(
                    cosineValue * p.x + sineValue * p.z,
                    p.y,
                    -sineValue * p.x + cosineValue * p.z);
            }

            float MandelboxDistance(float3 worldPosition, out float orbitTrap)
            {
                float3 p = RotateY((worldPosition - _FractalCenter) / _FractalScale, _RotationRadians);
                float bound = (length(p) - _MandelboxBounds) * _FractalScale;
                if (bound > 0.0)
                {
                    orbitTrap = 16.0;
                    return bound;
                }

                float3 offset = p;
                float derivative = 1.0;
                orbitTrap = dot(p, p);
                float breathe = sin(_FractalTime * 0.7) * _BoxBreathe;

                [loop]
                for (int iteration = 0; iteration < _FractalIterations; iteration++)
                {
                    p = clamp(p + breathe, -_FoldingLimit, _FoldingLimit) * 2.0 - p;

                    float radius2 = dot(p, p);
                    if (radius2 < _MinRadius2)
                    {
                        float factor = _FixedRadius2 / _MinRadius2;
                        p *= factor;
                        derivative *= factor;
                    }
                    else if (radius2 < _FixedRadius2)
                    {
                        float factor = _FixedRadius2 / max(radius2, 0.000001);
                        p *= factor;
                        derivative *= factor;
                    }

                    orbitTrap = min(orbitTrap, dot(p, p));
                    p = _ScaleBox * p + offset;
                    derivative = derivative * abs(_ScaleBox) + 1.0;
                }

                return length(p) / abs(derivative) * _FractalScale;
            }

            bool IntersectBoundingSphere(float3 rayOrigin, float3 rayDirection, out float nearDistance, out float farDistance)
            {
                float3 toOrigin = rayOrigin - _FractalCenter;
                float radius = _MandelboxBounds * _FractalScale;
                float b = dot(toOrigin, rayDirection);
                float c = dot(toOrigin, toOrigin) - radius * radius;
                float discriminant = b * b - c;
                if (discriminant < 0.0)
                {
                    nearDistance = 0.0;
                    farDistance = 0.0;
                    return false;
                }

                float root = sqrt(discriminant);
                nearDistance = max(0.001, -b - root);
                farDistance = -b + root;
                return farDistance > nearDistance;
            }

            bool Trace(
                float3 rayOrigin,
                float3 rayDirection,
                float maximumDistance,
                int stepLimit,
                out float3 hitPosition,
                out float hitDistance,
                out float orbitTrap,
                out float glow)
            {
                hitPosition = 0.0;
                hitDistance = 0.0;
                orbitTrap = 16.0;
                glow = 0.0;

                float nearDistance;
                float farDistance;
                if (!IntersectBoundingSphere(rayOrigin, rayDirection, nearDistance, farDistance))
                {
                    return false;
                }

                float travel = nearDistance;
                float endDistance = min(min(farDistance, maximumDistance), _MaxDistance);

                [loop]
                for (int step = 0; step < stepLimit; step++)
                {
                    if (travel >= endDistance)
                    {
                        break;
                    }

                    float3 position = rayOrigin + rayDirection * travel;
                    float sampleTrap;
                    float distance = MandelboxDistance(position, sampleTrap);
                    float epsilon = max(_HitEpsilon, travel * _AdaptiveEpsilon);
                    glow += exp2(-10.0 * max(distance / max(_FractalScale, 0.001), 0.0)) * 0.012;

                    if (distance <= epsilon)
                    {
                        hitPosition = position;
                        hitDistance = travel;
                        orbitTrap = sampleTrap;
                        return true;
                    }

                    travel += max(distance, epsilon * 0.5);
                }

                hitDistance = travel;
                return false;
            }

            float3 EstimateNormal(float3 p, float distanceFromCamera)
            {
                float epsilon = max(_HitEpsilon * 2.0, distanceFromCamera * _AdaptiveEpsilon);
                float orbitTrap;
                float3 e1 = float3(1.0, -1.0, -1.0);
                float3 e2 = float3(-1.0, -1.0, 1.0);
                float3 e3 = float3(-1.0, 1.0, -1.0);
                float3 e4 = float3(1.0, 1.0, 1.0);
                return normalize(
                    e1 * MandelboxDistance(p + e1 * epsilon, orbitTrap)
                    + e2 * MandelboxDistance(p + e2 * epsilon, orbitTrap)
                    + e3 * MandelboxDistance(p + e3 * epsilon, orbitTrap)
                    + e4 * MandelboxDistance(p + e4 * epsilon, orbitTrap));
            }

            float AmbientOcclusion(float3 p, float3 normal, float epsilon)
            {
                #if defined(_RAYMARCH_AO)
                    float occlusion = 0.0;
                    float weight = 1.0;
                    float orbitTrap;
                    [unroll]
                    for (int i = 1; i <= 3; i++)
                    {
                        float offset = epsilon * (3.0 * i);
                        occlusion += max(0.0, offset - MandelboxDistance(p + normal * offset, orbitTrap)) * weight;
                        weight *= 0.55;
                    }
                    return saturate(1.0 - occlusion / max(epsilon * 5.0, 0.0001));
                #else
                    return 1.0;
                #endif
            }

            float Shadow(float3 p, float3 lightDirection, float epsilon)
            {
                #if defined(_RAYMARCH_SHADOWS)
                    float travel = epsilon * 4.0;
                    float shadow = 1.0;
                    float orbitTrap;
                    [loop]
                    for (int i = 0; i < 16; i++)
                    {
                        float distance = MandelboxDistance(p + lightDirection * travel, orbitTrap);
                        if (distance < epsilon)
                        {
                            return 0.25;
                        }
                        shadow = min(shadow, 10.0 * distance / travel);
                        travel += max(distance, epsilon);
                        if (travel > 8.0)
                        {
                            break;
                        }
                    }
                    return saturate(shadow);
                #else
                    return 1.0;
                #endif
            }

            float3 RgbToHsv(float3 color)
            {
                float4 k = float4(0.0, -0.3333333, 0.6666667, -1.0);
                float4 p = lerp(float4(color.bg, k.wz), float4(color.gb, k.xy), step(color.b, color.g));
                float4 q = lerp(float4(p.xyw, color.r), float4(color.r, p.yzx), step(p.x, color.r));
                float delta = q.x - min(q.w, q.y);
                float e = 0.0000001;
                return float3(abs(q.z + (q.w - q.y) / (6.0 * delta + e)), delta / (q.x + e), q.x);
            }

            float3 HsvToRgb(float3 color)
            {
                float3 p = abs(frac(color.xxx + float3(0.0, 0.6666667, 0.3333333)) * 6.0 - 3.0);
                return color.z * lerp(1.0.xxx, saturate(p - 1.0), color.y);
            }

            float3 Shade(float3 p, float3 normal, float3 viewDirection, float travel, float orbitTrap, float glow)
            {
                float palettePhase = frac(log2(max(orbitTrap, 0.00001)) * 0.23 + _FractalTime * 0.035);
                palettePhase = palettePhase * palettePhase * (3.0 - 2.0 * palettePhase);
                float3 baseColor = lerp(_PaletteA.rgb, _PaletteB.rgb, palettePhase);

                float3 lightDirection = normalize(-_LightDirection);
                float diffuse = saturate(dot(normal, lightDirection));
                float rim = pow(1.0 - saturate(dot(normal, viewDirection)), 3.0);
                float epsilon = max(_HitEpsilon, travel * _AdaptiveEpsilon);
                float lighting = (0.22 + diffuse * _LightIntensity)
                    * AmbientOcclusion(p, normal, epsilon)
                    * Shadow(p + normal * epsilon * 2.0, lightDirection, epsilon);
                float3 color = baseColor * _LightColor.rgb * lighting;
                color += lerp(_PaletteA.rgb, _PaletteB.rgb, 1.0 - palettePhase)
                    * (rim * 0.7 + glow) * _GlowIntensity;

                #if defined(_RAYMARCH_REFLECTIONS)
                    float reflectedTrap;
                    float reflectedDistance;
                    float reflectedGlow;
                    float3 reflectedPosition;
                    float3 reflectedDirection = reflect(-viewDirection, normal);
                    bool reflectedHit = Trace(
                        p + normal * epsilon * 3.0,
                        reflectedDirection,
                        min(_MaxDistance, 10.0),
                        max(12, _MaxSteps / 3),
                        reflectedPosition,
                        reflectedDistance,
                        reflectedTrap,
                        reflectedGlow);
                    float reflectedPhase = frac(log2(max(reflectedTrap, 0.00001)) * 0.23);
                    color += reflectedHit
                        ? lerp(_PaletteA.rgb, _PaletteB.rgb, reflectedPhase) * 0.18
                        : _PaletteA.rgb * 0.04;
                #endif

                float luminance = dot(color, float3(0.2126, 0.7152, 0.0722));
                color = luminance + (color - luminance) * (1.0 + _Saturation);
                color.r *= 1.0 + max(_PaletteWarmth, 0.0) * 0.2;
                color.b *= 1.0 + max(-_PaletteWarmth, 0.0) * 0.2;
                float3 hsv = RgbToHsv(max(color, 0.0));
                hsv.x = frac(hsv.x + _HueShift);
                return HsvToRgb(hsv) * exp2(_Exposure);
            }

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = input.positionCS.xy / _ScaledScreenParams.xy;
                float rawFarDepth = UNITY_RAW_FAR_CLIP_VALUE;
                float3 farPosition = ComputeWorldSpacePosition(uv, rawFarDepth, UNITY_MATRIX_I_VP);
                float3 rayOrigin = GetCameraPositionWS();
                float3 rayDirection = normalize(farPosition - rayOrigin);
                float maximumDistance = _MaxDistance;

                #if defined(_RAYMARCH_SCENE_DEPTH)
                    float sceneDepth = SampleSceneDepth(uv);
                    float3 scenePosition = ComputeWorldSpacePosition(uv, sceneDepth, UNITY_MATRIX_I_VP);
                    maximumDistance = min(maximumDistance, distance(rayOrigin, scenePosition));
                #endif

                float3 hitPosition;
                float hitDistance;
                float orbitTrap;
                float glow;
                bool hit = Trace(
                    rayOrigin,
                    rayDirection,
                    maximumDistance,
                    _MaxSteps,
                    hitPosition,
                    hitDistance,
                    orbitTrap,
                    glow);

                if (!hit)
                {
                    float glowAlpha = saturate(glow * _GlowIntensity);
                    return float4(_PaletteA.rgb, glowAlpha);
                }

                float3 normal = EstimateNormal(hitPosition, hitDistance);
                float3 color = Shade(hitPosition, normal, -rayDirection, hitDistance, orbitTrap, glow);
                return float4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
