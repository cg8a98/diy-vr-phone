// Matte look for loaded CAD parts: one colour, lit from a fixed direction in the shader (no realtime light).
// The face direction comes from the screen-space slope of the surface, so every face is flat and crisp, files need no
// normals and a triangle wound the wrong way still shades correctly. _SrcBlend/_DstBlend/_ZWrite make it see-through.
Shader "DiyVr/ModelMatte"
{
    Properties
    {
        _Color ("Color", Color) = (0.75,0.77,0.8,1)
        [HideInInspector] _SrcBlend ("Src", Float) = 1
        [HideInInspector] _DstBlend ("Dst", Float) = 0
        [HideInInspector] _ZWrite ("ZWrite", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Cull Off
        Blend [_SrcBlend] [_DstBlend]
        ZWrite [_ZWrite]
        ZTest LEqual
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Color;

            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float3 fromEye : TEXCOORD0; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.fromEye = mul(unity_ObjectToWorld, v.vertex).xyz - _WorldSpaceCameraPos;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 n = normalize(cross(ddy(i.fromEye), ddx(i.fromEye)));
                if (dot(n, i.fromEye) > 0) n = -n; // towards the eye
                // Chosen so that the six sides of a box all get a different brightness.
                float light = 0.55 + 0.35 * dot(n, float3(0.467, 0.810, -0.355));
                return fixed4(_Color.rgb * light, _Color.a);
            }
            ENDCG
        }
    }
}
