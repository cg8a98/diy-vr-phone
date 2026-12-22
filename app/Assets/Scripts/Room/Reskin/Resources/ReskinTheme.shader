// Re-skin theme (ticket 3.8). Draws the room scan with a procedural world-space pattern instead of the photo texture.
// No textures, no mesh normals needed: the surface direction comes from screen-space derivatives of the world position.
// Triplanar: the pattern is evaluated on the three world planes and blended by the surface direction (three cheap
// evaluations, no loops). Tinted by direction: floor (up-facing, near the floor height), up-facing furniture, walls.
// Fog by distance from the camera that is drawing (_WorldSpaceCameraPos is per eye camera, so both eyes are right).
// Lives in a Resources folder so it survives build stripping.
Shader "DiyVr/ReskinTheme"
{
    Properties
    {
        _Floor ("Floor colour", Color) = (0.05, 0.1, 0.2, 1)
        _Wall ("Wall colour", Color) = (0.1, 0.05, 0.2, 1)
        _Up ("Up-facing furniture colour", Color) = (0.1, 0.2, 0.3, 1)
        _Line ("Pattern line colour", Color) = (0, 1, 1, 1)
        _Fog ("Fog colour", Color) = (0, 0, 0.05, 1)
        // x = cells per metre, y = line width (0..0.5 of a cell), z = brick pattern 0 or 1, w = colour variation 0..1
        _Params ("Pattern (scale, width, brick, variation)", Vector) = (2, 0.04, 0, 0)
        // x = fog start m, y = fog end m, z = floor height (world y)
        _FogParams ("Fog (start, end, floorY)", Vector) = (2, 8, 0, 0)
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
            #pragma target 3.0
            #include "UnityCG.cginc"

            fixed4 _Floor;
            fixed4 _Wall;
            fixed4 _Up;
            fixed4 _Line;
            fixed4 _Fog;
            float4 _Params;
            float4 _FogParams;

            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float3 wpos : TEXCOORD0; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            // x = line strength 0..1, y = per-cell random 0..1
            float2 pattern (float2 p)
            {
                p *= _Params.x;
                p.x *= lerp(1.0, 0.5, _Params.z);
                p.x += _Params.z * 0.5 * step(0.25, frac(floor(p.y) * 0.5));
                float2 cell = floor(p);
                float2 f = frac(p);
                float2 d = min(f, 1.0 - f);
                float e = min(d.x, d.y);
                float ln = 1.0 - smoothstep(0.0, _Params.y, e);
                float h = frac(sin(dot(cell, float2(12.9898, 78.233))) * 43758.5453);
                return float2(ln, h);
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 toCam = _WorldSpaceCameraPos - i.wpos;
                float3 n = normalize(cross(ddx(i.wpos), ddy(i.wpos)));
                n = dot(n, toCam) < 0.0 ? -n : n;

                float3 w = pow(abs(n), 4.0);
                w /= (w.x + w.y + w.z + 1e-4);
                float2 pat = pattern(i.wpos.zy) * w.x + pattern(i.wpos.xz) * w.y + pattern(i.wpos.xy) * w.z;

                float up = smoothstep(0.6, 0.85, n.y);
                float onFloor = up * (1.0 - smoothstep(0.1, 0.25, i.wpos.y - _FogParams.z));
                float3 baseCol = lerp(_Wall.rgb, _Up.rgb, up);
                baseCol = lerp(baseCol, _Floor.rgb, onFloor);
                baseCol *= lerp(1.0, 0.6, step(n.y, -0.6)); // ceilings a bit darker
                baseCol *= 1.0 - _Params.w * pat.y;

                float3 col = lerp(baseCol, _Line.rgb, saturate(pat.x) * 0.9);
                float fog = saturate((length(toCam) - _FogParams.x) / max(_FogParams.y - _FogParams.x, 0.01));
                col = lerp(col, _Fog.rgb, fog);
                return fixed4(col, 1.0);
            }
            ENDCG
        }
    }
}
