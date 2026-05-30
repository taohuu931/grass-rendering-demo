Shader "Hidden/ContactShadows"
{
    Properties
    {
        _NumSteps       ("Num Steps",        Int)        = 12
        _MaxRayLength   ("Max Ray Length",   Float)      = 0.5
        _ShadowStrength ("Shadow Strength",  Range(0,1)) = 0.6
        _Thickness      ("Thickness",        Float)      = 0.02
    }

    SubShader
    {
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            int   _NumSteps;
            float _MaxRayLength;
            float _ShadowStrength;
            float _Thickness;

            TEXTURE2D(_BlitTexture);
            SAMPLER(sampler_BlitTexture);

            TEXTURE2D_X(_CameraDepthTexture);
            SAMPLER(sampler_CameraDepthTexture);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
            };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = float4(IN.positionOS.xy * 2.0 - 1.0, 0.0, 1.0);
                OUT.uv = IN.uv;
                return OUT;
            }

            float4 Frag(Varyings IN) : SV_Target
            {
                float2 uv    = IN.uv;
                float4 color = SAMPLE_TEXTURE2D(_BlitTexture, sampler_BlitTexture, uv);

                float  depth    = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, sampler_CameraDepthTexture, uv);
                float3 worldPos = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);

                float3 lightDir = _MainLightPosition.xyz;
                float  stepSize = _MaxRayLength / _NumSteps;

                float shadow = 1.0;

                [loop] //全屏射线步进 → 地面像素沿光源方向检测草叶遮挡→ 变暗
                for (int i = 0; i < _NumSteps; i++)
                {
                    float3 rayPos   = worldPos + lightDir * stepSize * (i + 1);
                    float4 rayClip  = TransformWorldToHClip(rayPos);
                    float2 rayUV    = rayClip.xy / max(rayClip.w, 0.0001) * 0.5 + 0.5;

                    if (rayUV.x < 0.0 || rayUV.x > 1.0 || rayUV.y < 0.0 || rayUV.y > 1.0)
                        break;

                    float  rayDepth    = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, sampler_CameraDepthTexture, rayUV);
                    float3 rayWorldPos = ComputeWorldSpacePosition(rayUV, rayDepth, UNITY_MATRIX_I_VP);

                    float bufferViewZ = -TransformWorldToView(rayWorldPos).z;
                    float currentViewZ = -TransformWorldToView(rayPos).z;

                    // 检测草叶遮挡
                    if (bufferViewZ < currentViewZ - _Thickness)
                    {
                        float attenuation = 1.0 - (float)i / _NumSteps;
                        shadow -= attenuation * _ShadowStrength / _NumSteps;
                    }
                }

                color.rgb *= saturate(shadow);
                return color;
            }
            ENDHLSL
        }
    }
}
