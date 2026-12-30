Shader "CivilXR/SurveyPaint"
{
    Properties { _Opacity ("Opacity",Range(0,1))=.5 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            struct Vertex
            {
                float4 point: POSITION;
                float4 color: COLOR;
                float4 bands: TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varying
            {
                float4 point: SV_POSITION;
                float4 color: COLOR;
                float4 bands: TEXCOORD0;
                float2 local: TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            float _Opacity;
            Varying vert(Vertex v)
            {
                Varying o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.point=UnityObjectToClipPos(v.point); o.color=v.color; o.bands=v.bands;
                o.local=v.point.xz;
                return o;
            }
            fixed4 frag(Varying i): SV_Target
            {
                float4 c=i.color;
                float stripe=frac((i.local.x+i.local.y)*17);
                if(i.bands.a>.5 && stripe<.25) c.rgb=i.bands.rgb;
                c.a*=_Opacity;
                return c;
            }
            ENDCG
        }
    }
}
