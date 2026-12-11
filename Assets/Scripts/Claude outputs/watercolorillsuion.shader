Shader "Custom/WatercolorIllusion"
{
    Properties
    {
        _BgColor ("Background Color", Color) = (1, 1, 1, 1)
        _OuterColor ("Outer Dark Contour", Color) = (0.35, 0.0, 0.55, 1) // Morado oscuro
        _InnerColor ("Inner Bright Contour", Color) = (1.0, 0.55, 0.0, 1) // Naranja brillante
        _Radius ("Shape Radius", Range(0.1, 0.45)) = 0.28
        _WiggleAmp ("Wiggle Amplitude", Range(0.0, 0.05)) = 0.015
        _WiggleFreq ("Wiggle Frequency", Range(1.0, 30.0)) = 14.0
        _BorderWidth ("Contour Width", Range(0.001, 0.02)) = 0.004
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 100

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float2 uv : TEXCOORD0;
                float4 vertex : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            fixed4 _BgColor;
            fixed4 _OuterColor;
            fixed4 _InnerColor;
            float _Radius;
            float _WiggleAmp;
            float _WiggleFreq;
            float _BorderWidth;

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                // Centrar UVs de -0.5 a 0.5
                float2 p = i.uv - 0.5;
                float angle = atan2(p.y, p.x);
                
                // Borde ondulado (potencia mucho la ilusión frente a un círculo liso)
                float wiggle = sin(angle * _WiggleFreq) * _WiggleAmp;
                float dist = length(p) - (_Radius + wiggle);

                // Suavizado antialiasing mínimo para evitar escalonado en VR
                float aa = fwidth(dist);

                // Contorno exterior (oscuro) y contorno interior (luminoso/cromático).
                // Bandas adyacentes, sin solape y del mismo grosor (_BorderWidth):
                //   exterior: 0 <= dist <= _BorderWidth
                //   interior: -_BorderWidth <= dist <= 0
                float halfW = _BorderWidth * 0.5;
                float outerMask = 1.0 - smoothstep(halfW - aa, halfW + aa, abs(dist - halfW));
                float innerMask = 1.0 - smoothstep(halfW - aa, halfW + aa, abs(dist + halfW));

                fixed4 col = _BgColor;
                col = lerp(col, _OuterColor, outerMask);
                col = lerp(col, _InnerColor, innerMask);

                return col;
            }
            ENDCG
        }
    }
}