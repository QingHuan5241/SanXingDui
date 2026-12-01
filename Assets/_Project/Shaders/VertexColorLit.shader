// 土层专用：顶点色直接输出（最简版）。
//
// 排查记录
//   Standard 不读顶点色 -> 保护土和生土同色
//   #pragma surface 会静默回退 -> 整块土变白
//   依赖 Unity 光照的 vert/frag Pass 也不出效果
// 这里完全不碰光照，直接把顶点色画出来，确认颜色链路是否通。
Shader "SanXingDui/VertexColorLit"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 200

        Pass
        {
            Cull Back
            ZWrite On

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 color  : COLOR;
            };

            struct v2f
            {
                float4 pos   : SV_POSITION;
                float4 color : COLOR;
                float3 n     : TEXCOORD0;
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.n = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                // 用世界法线做一个固定的假光照，避免完全平掉看不出坑
                float3 n = normalize(i.n);
                float ndl = saturate(dot(n, normalize(float3(0.35, 0.90, -0.35))));
                float shade = 0.62 + 0.55 * ndl;

                float ao = lerp(0.60, 1.0, saturate(i.color.a));
                float3 col = i.color.rgb * shade * ao;
                return fixed4(col, 1.0);
            }
            ENDCG
        }
    }

    FallBack "Diffuse"
}
