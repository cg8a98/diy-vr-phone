// The cinema screen. Shows one eye's part of the video frame. Which eye is drawing is a global the screen script sets
// just before each eye camera renders (_DiyVrCinemaEye: 0 = left, 1 = right), so one mesh serves both eyes without
// any Unity XR stereo macros. The video texture holds sRGB-encoded colours as raw bytes; in a linear colour space
// project they are converted here.
Shader "DiyVr/CinemaScreen"
{
    Properties
    {
        _MainTex ("Video", 2D) = "black" {}
        _UvLeft ("Left eye rect (x, y, w, h)", Vector) = (0, 0, 1, 1)
        _UvRight ("Right eye rect (x, y, w, h)", Vector) = (0, 0, 1, 1)
        _Brightness ("Brightness", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Cull Off
        ZWrite On
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _UvLeft;
            float4 _UvRight;
            float _Brightness;
            float _DiyVrCinemaEye;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                float4 rect = _DiyVrCinemaEye > 0.5 ? _UvRight : _UvLeft;
                o.uv = rect.xy + v.uv * rect.zw;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                half3 c = tex2D(_MainTex, i.uv).rgb * _Brightness;
                #if !defined(UNITY_COLORSPACE_GAMMA)
                c = GammaToLinearSpace(c);
                #endif
                return fixed4(c, 1);
            }
            ENDCG
        }
    }
}
