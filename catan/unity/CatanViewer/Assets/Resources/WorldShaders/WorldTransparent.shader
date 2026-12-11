// 3D world viewer: unlit transparent colour (water, spirit routes, glows). Vertex colour times tint.
Shader "World/Transparent"
{
    Properties { _Color ("Tint", Color) = (1,1,1,0.6) }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            fixed4 _Color;
            struct v2f { float4 pos : SV_POSITION; fixed4 col : COLOR; UNITY_FOG_COORDS(1) };
            v2f vert (appdata_full v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.col = v.color * _Color; UNITY_TRANSFER_FOG(o, o.pos); return o; }
            fixed4 frag (v2f i) : SV_Target { fixed4 c = i.col; UNITY_APPLY_FOG(unity_FogColor, c); return c; }
            ENDCG
        }
    }
}
