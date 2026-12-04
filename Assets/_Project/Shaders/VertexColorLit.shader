// 土层专用：底色贴图 × 顶点色 + 简易光照。
//
// 为什么不用 Standard
//   这套土层网格逐格算了颜色（生土 / 保护土），存在顶点色里。
//   Standard 不读顶点色，那套颜色会整个丢掉，
//   保护土和普通土看起来一模一样。
//
// 为什么不用 surface shader
//   试过 `#pragma surface surf Standard`，在这个引擎上会静默回退，
//   整块土变白，顶点色同样不起作用。所以用显式 vert/frag。
//
// 颜色怎么来
//   最终颜色 = 底色贴图 × 顶点色
//   顶点色 RGB 由 SoilLayer 逐格算出（哪一格是保护土就偏深），
//   A 存环境光遮蔽。贴图只负责颗粒质感，色调仍由顶点色控制，
//   所以换贴图不会破坏「普通土 / 保护土」的颜色区分。
Shader "SanXingDui/VertexColorLit"
{
    Properties
    {
        _MainTex ("Albedo", 2D) = "white" {}
        _BumpMap ("Normal", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Range(0, 2)) = 0.9
        _Color ("Tint", Color) = (1,1,1,1)
        _Glossiness ("Smoothness", Range(0,1)) = 0.12
        _AmbSky ("Ambient Sky", Color) = (0.46, 0.47, 0.52, 1)
        _AmbGround ("Ambient Ground", Color) = (0.26, 0.22, 0.17, 1)
        _AoStrength ("AO Strength", Range(0,1)) = 1
        _Cull ("Cull", Float) = 2
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 200

        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Cull [_Cull]
            ZWrite On

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase

            // 立体渲染必需：Single Pass Instanced 下，右眼是第二个 instance，
            // 没有这几个宏的话右眼会画错位置或者直接被剔除，
            // 表现就是「左眼正常、右眼看不到这层土」。
            #pragma multi_compile_instancing

            #include "UnityCG.cginc"
            #include "Lighting.cginc"

            // 同一份 shader 要同时支持单目和立体：USE_MULTIVIEW 是中间方案，
            // 而 INSTANCING_ON 才是 Quest / OpenXR 默认的 Single Pass Instanced。
            UNITY_INSTANCING_BUFFER_START(Props)
            UNITY_INSTANCING_BUFFER_END(Props)

            sampler2D _MainTex;
            sampler2D _BumpMap;
            float4 _MainTex_ST;
            float4 _BumpMap_ST;
            float _BumpScale;
            fixed4 _Color;
            half _Glossiness;
            fixed4 _AmbSky;
            fixed4 _AmbGround;
            half _AoStrength;
            float _Cull;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                float4 color  : COLOR;
                float2 uv     : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos    : SV_POSITION;
                float2 uv     : TEXCOORD0;
                float4 color  : COLOR;
                float3 wNormal: TEXCOORD1;
                float3 wTangent: TEXCOORD2;
                float3 wBinormal: TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert (appdata v)
            {
                v2f o;

                // 立体渲染的标志位：把 instance id 带进来、把 stereo 标签带出去。
                // 少了这两行，右眼拿不到正确的摄像机参数。
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                o.wNormal = UnityObjectToWorldNormal(v.normal);
                o.wTangent = UnityObjectToWorldDir(v.tangent.xyz);
                o.wBinormal = cross(o.wNormal, o.wTangent) * v.tangent.w;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                // 立体渲染：片元里也要认一眼当前是哪个眼
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                // 底色贴图 × 顶点色
                float3 albedo = tex2D(_MainTex, i.uv).rgb * i.color.rgb * _Color.rgb;

                // 法线贴图（切线空间）
                float3 nTex = UnpackNormal(tex2D(_BumpMap, i.uv));
                nTex.xy *= _BumpScale;
                float3 n = normalize(nTex.x * normalize(i.wTangent)
                                   + nTex.y * normalize(i.wBinormal)
                                   + nTex.z * normalize(i.wNormal));

                // 简易光照：主方向光 + 半球环境光
                float3 l = normalize(_WorldSpaceLightPos0.xyz);
                float ndl = saturate(dot(n, l));
                float hemi = saturate(n.y * 0.5 + 0.5);

                // 环境光用固定的一组半球色，不跟随场景 ambient。
                // 原因：坑壁是垂直面，拿不到主光，只剩环境光。
                // 之前直接用 UNITY_LIGHTMODEL_AMBIENT（场景里只有 0.21），
                // 背光那侧坑壁会黑成一片，挖出来的坑像个空洞。
                // 固定成天空/地面两色后，坑壁不论朝哪边都保持可见的亮度，
                // 而且换场景、改 ambient 时土层外观不会突变。
                float3 ambient = lerp(_AmbGround.rgb, _AmbSky.rgb, hemi);

                // AO 强度按材质可调。
                // 顶面用 1（保留高度场算出来的凹凸暗角）；
                // 坑壁用 0，因为高度场在断面上的梯度极大，
                // AO 会被一路钳到下限，把整面墙压暗，看起来像空洞。
                float ao = lerp(0.60, 1.0, saturate(i.color.a));
                ao = lerp(1.0, ao, _AoStrength);
                float3 col = albedo * (ambient + _LightColor0.rgb * ndl) * ao;

                return fixed4(col, 1.0);
            }
            ENDCG
        }
    }

    FallBack "Diffuse"
}
