Shader "Unlit/BezierCruver"
{
    Properties
    {
        [Header(Shape)]
        _Height      ("Height",       Float)  = 1.0
        _BladeWidth  ("Blade Width",  Float)  = 0.5
        _Tilt        ("Tilt",         Float)  = 1.0
        _TaperAmount ("Taper Amount", Float)  = 0.0
        _CurvedNormalAmount ("Curved Normal Amount", Range(0, 5)) = 1.0
        _p1Offset    ("P1 Offset",    Float)  = 0.0
        _p2Offset    ("P2 Offset",    Float)  = 0.0
        _TipJitterStrength  ("Tip Jitter Strength", Float) = 0.8
        _BaseColor   ("Base Color",   Color)  = (0.2, 0.6, 0.1, 1)

        [Header(Density AO)]
        _DensityMap          ("Density Map", 2D) = "white" {}
        _DensityAOStrength   ("Density AO Strength", Range(0, 2)) = 0.8

        [Header(Shading)]
        _TopColor    ("Top Color",    Color)  = (0.9, 0.8, 0.0,  1)
        _ButtomColor ("Buttom Color", Color)  = (0.1, 0.3, 0.05, 1)
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }

        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            #include "BezierCurver.hlsl"

            struct GrassBlade
            {
                float3 position;
                float rotation;
            };
            
            //定义顶点各项属性的缓冲区
            StructuredBuffer<GrassBlade> _GrassBlades;
            StructuredBuffer<int> Triangles;
            StructuredBuffer<float4> Colors;
            
            // 名字必须和 Properties 完全一致
            float  _Height;
            float  _BladeWidth;
            float  _Tilt;
            float  _TaperAmount;
            float  _CurvedNormalAmount;
            float  _p1Offset;
            float  _p2Offset;
            float  _TipJitterStength;
            float4 _BaseColor;
            
            float4  _TopColor;
            float4  _ButtomColor;

            Texture2D<float> _DensityMap;
            float  _DensityAOStrength;
            float  _Resolution;
            float  _GlassSpacing;
            float3 _Origin;

            struct Attributes
            {
                uint vertexID : SV_VertexID;
                uint instanceID : SV_InstanceID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float t : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                float3 worldNormal : TEXCOORD2;
            };

            float3 GetP0()
            {
                return float3(0, 0, 0);
            }

            float3 GetP3(float height, float tilt)
            {
                float p3y = tilt * height;
                float p3x = sqrt(max(0, height * height - p3y * p3y));
                return float3(-p3x, p3y, 0);
            }

            void GetP1P2(float3 p0, float3 p3, out float3 p1, out float3 p2)
            {
                p1 = lerp(p0, p3, 0.33);
                p2 = lerp(p0, p3, 0.66);

                float3 bladeDir         = normalize(p3 - p0);
                float3 bezCtrlOffsetDir = normalize(cross(bladeDir, float3(0, 0, 1)));

                p1 += bezCtrlOffsetDir * _p1Offset;
                p2 += bezCtrlOffsetDir * _p2Offset;
            }

            float SampleDensity(float2 uv)
            {
                float density = 0.0;
                float2 texelSize = 1.0 / _Resolution;
                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        float2 sampleUV = uv + float2(dx, dy) * texelSize;
                        density += _DensityMap.SampleLevel(sampler_LinearClamp, sampleUV, 0); // shader 3×3 采样衰减 ambient
                    }
                }
                return density / 9.0;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;

                float3 p0 = GetP0();
                float3 p3 = GetP3(_Height, _Tilt);

                float3 p1 = float3(0, 0, 0);
                float3 p2 = float3(0, 0, 0);
                GetP1P2(p0, p3, p1, p2);  // 注意顺序：p0, p3, 然后 out p1, out p2
                
                int positionIndex = Triangles[IN.vertexID];
                float4 vextexColor = Colors[positionIndex];

                GrassBlade blade = _GrassBlades[IN.instanceID];

                float  t         = vextexColor.r;
                float3 centerPos = BezierEvaluate(p0, p1, p2, p3, t);

                float  width     = _BladeWidth * (1.0 - t * _TaperAmount);
                float  side      = vextexColor.g * 2.0 - 1.0;
                float3 localPos  = centerPos + float3(0, 0, side * width);

                float s = sin(blade.rotation);
                float c = cos(blade.rotation);
                float3 rotatedLocalPos = float3(
                    localPos.x * c + localPos.z * s,
                    localPos.y,
                    -localPos.x * s + localPos.z * c);
                float3 worldPos = blade.position + rotatedLocalPos;
                
                // 根据切线实现基于法线偏移的伪厚度效果
                float3 tangent = normalize(BezierTangent(p0, p1, p2, p3, t));
                float3 normal = normalize(cross(tangent, float3(0, 0, 1)));
                
                float3 curvedNorm = normal;
                curvedNorm += side * _CurvedNormalAmount;
                curvedNorm = normalize(curvedNorm);

                OUT.worldPos = worldPos;
                OUT.worldNormal = curvedNorm;
                OUT.positionCS = TransformWorldToHClip(worldPos);
                OUT.t = t;
                return OUT;
            }

            half4 frag(Varyings i, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                half3 albedo = lerp(_ButtomColor.rgb, _TopColor.rgb, i.t);
                
                float2 densityUV = (i.worldPos.xz - _Origin.xz) / (_Resolution * _GlassSpacing); // GrassCS 每帧写密度图 
                float  density   = SampleDensity(densityUV);
                float  densityAO = 1.0 - density * _DensityAOStrength * (1.0 - i.t);
                densityAO = saturate(densityAO);

                float3 N = isFrontFace ? i.worldNormal : -i.worldNormal;
                Light mainLight = GetMainLight();

                // 渐变基础色+Lambert漫反射+环境光
                half3 diffuse = albedo * saturate(dot(N, mainLight.direction)) * mainLight.color * densityAO;
                half3 color = diffuse + SampleSH(N) * albedo * 0.5 * densityAO;

                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
}