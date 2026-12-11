// 3D world viewer: vertex-coloured low-poly, lit by the sun (directional light) with shadows plus a flat ambient
// term the viewer sets (_WorldAmbient). Built-in pipeline; loaded from Resources so player builds include it.
Shader "World/Lit Vertex Colour"
{
    Properties { _Color ("Tint", Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "AutoLight.cginc"
            fixed4 _Color;
            fixed4 _LightColor0;
            float4 _WorldAmbient;
            struct v2f
            {
                float4 pos : SV_POSITION;
                fixed4 col : COLOR;
                float3 nrm : TEXCOORD0;
                SHADOW_COORDS(1)
                UNITY_FOG_COORDS(2)
            };
            v2f vert (appdata_full v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.col = v.color * _Color;
                o.nrm = UnityObjectToWorldNormal(v.normal);
                TRANSFER_SHADOW(o);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                float ndl = saturate(dot(normalize(i.nrm), _WorldSpaceLightPos0.xyz));
                float sh = SHADOW_ATTENUATION(i);
                fixed4 c = i.col;
                c.rgb *= _WorldAmbient.rgb + _LightColor0.rgb * ndl * lerp(0.35, 1, sh);
                c.a = 1;
                UNITY_APPLY_FOG(unity_FogColor, c);
                return c;
            }
            ENDCG
        }
        UsePass "Legacy Shaders/VertexLit/SHADOWCASTER"
    }
}
