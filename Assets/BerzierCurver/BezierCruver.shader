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
        
        [Header(Shading)]
        _TopColor    ("Top Color",    Color)  = (0.25, 0.5, 5, 1)
        _ButtomColor ("Buttom Color", Color)  = (0.1, 0.3, 0.05, 1)
        _GrassAlbedo ("Grass Albedo", 2D) = "green"{}
        _GrassGloss  ("Grass Gloss", 2D) = "green"{}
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
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS_CASCADE

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            #include "BezierCurver.hlsl"

            struct GrassBlade 
            {
                float3 position;
            };
            
            //定义顶点各项属性的缓冲区
            StructuredBuffer<GrassBlade> _GrassBlades;
            StructuredBuffer<int> Triangles;
            StructuredBuffer<float4> Colors;
            StructuredBuffer<float2> UVs;
            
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
            TEXTURE2D(_GrassAlbedo);
            SAMPLER(sampler_GrassAlbedo);
            TEXTURE2D(_GrassGloss);
            SAMPLER(sampler_GrassGloss);
            
            struct Attributes
            {
                uint vertexID : SV_VertexID;
                uint instanceID : SV_InstanceID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS     : TEXCOORD0;
                float3 curvedNorm : TEXCOORD1;
                float3 orginalNorm : TEXCOORD2;
                float2 uv : TEXCOORD3;
                float t : TEXCOORD4;
                float4 color      : COLOR;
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

            Varyings vert(Attributes IN)
            {
                Varyings OUT;

                float3 p0 = GetP0();
                float3 p3 = GetP3(_Height, _Tilt);

                float3 p1 = float3(0, 0, 0);
                float3 p2 = float3(0, 0, 0);
                GetP1P2(p0, p3, p1, p2);  // 注意顺序：p0, p3, 然后 out p1, out p2
                
                int positionIndex = Triangles[IN.vertexID]; // 从 GPU Buffer 读三角形索引
                float4 vextexColor = Colors[positionIndex]; // 从 GPU Buffer 读顶点色
                float2 vextexUV = UVs[positionIndex];       // 从 GPU Buffer 读 UV
                
                GrassBlade blade = _GrassBlades[IN.instanceID];

                float  t         = vextexColor.r;
                float3 centerPos = BezierEvaluate(p0, p1, p2, p3, t);

                float  width     = _BladeWidth * (1.0 - t * _TaperAmount);
                float  side      = vextexColor.g * 2.0 - 1.0;
                float3 worldPos  = blade.position + centerPos + float3(0, 0, side * width);
                
                // 根据切线实现基于法线偏移的伪厚度效果
                float3 tangent = normalize(BezierTangent(p0, p1, p2, p3, t));
                float3 normal = normalize(cross(tangent, float3(0, 0, 1)));
                
                float3 curvedNorm = normal;
                curvedNorm += side * _CurvedNormalAmount;
                curvedNorm = normalize(curvedNorm);

                // 计算最终的顶点位置
                OUT.positionCS = TransformWorldToHClip(worldPos);
                OUT.curvedNorm = curvedNorm;
                OUT.orginalNorm = normal;
                OUT.positionWS = worldPos;
                OUT.uv = vextexUV;
                OUT.t = t;
                
                return OUT;
            }

            half4 frag(Varyings i, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                float3 n = isFrontFace 
                        ? normalize(i.curvedNorm) 
                        : -reflect(-normalize(i.curvedNorm), normalize(i.orginalNorm));
                
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float3 v = normalize(_WorldSpaceCameraPos - i.positionWS);
                
                // 贴图基础色（草叶纹理细节）
                float3 grassAlbedo = saturate(_GrassAlbedo.Sample(sampler_GrassAlbedo, i.uv));

                // 根部到叶尖的颜色渐变（根部深绿→叶尖浅绿）
                float4 grassCol = lerp(_ButtomColor, _TopColor, i.t);

                // 两者相乘 = 最终固有色
                float3 albedo = grassCol.rgb * grassAlbedo;

                // 光泽度（从贴图R通道读，反相是因为贴图存的是粗糙度）
                float gloss = (1 - _GrassGloss.Sample(sampler_GrassGloss, i.uv).r) * 0.2;
                    
                // 基于球谐函数计算全局光照
                half GI = SampleSH(n);
                
                // 计算BRDF
                BRDFData brdfData;
                half alpha = 1;
                InitializeBRDFData(albedo, 0, half3(1,1,1), gloss, alpha, brdfData);
                float3 directBRDF = DirectBRDF(brdfData, n, mainLight.direction, v) * mainLight.color;
                
                float3 finalColor = GI * albedo                          // 环境间接光
                  + directBRDF * (mainLight.shadowAttenuation            // 直接光 × 阴影
                                * mainLight.distanceAttenuation);        // × 距离衰减
                
                return half4(finalColor, grassCol.a);
            }
            ENDHLSL
        }
    }
}