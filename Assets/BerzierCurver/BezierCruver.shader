Shader "Unlit/BezierCruver"
{
    Properties
    {
        [Header(Shape)]
        _Height      ("Height",       Float)  = 1.0
        _BladeWidth  ("Blade Width",  Float)  = 0.5
        _Tilt        ("Tilt",         Float)  = 0.0
        _TaperAmount ("Taper Amount", Float)  = 0.0
        _p1Offset    ("P1 Offset",    Float)  = 0.0
        _p2Offset    ("P2 Offset",    Float)  = 0.0
        _BaseColor   ("Base Color",   Color)  = (0.2, 0.6, 0.1, 1)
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
            #include "BezierCurver.hlsl"

            // 名字必须和 Properties 完全一致
            float  _Height;
            float  _BladeWidth;
            float  _Tilt;
            float  _TaperAmount;
            float  _p1Offset;
            float  _p2Offset;
            float4 _BaseColor;

            struct Attributes
            {
                float4 vertex : POSITION;
                float4 color  : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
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

                float  t         = IN.color.r;
                float3 centerPos = BezierEvaluate(p0, p1, p2, p3, t);

                float  width     = _BladeWidth * (1.0 - t * _TaperAmount);
                float  side      = IN.color.g * 2.0 - 1.0;
                float3 vertexPos = centerPos + float3(0, 0, side * width);

                OUT.positionCS = TransformObjectToHClip(vertexPos);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                return _BaseColor;
            }
            ENDHLSL
        }
    }
}