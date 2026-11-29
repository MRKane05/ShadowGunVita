// Additive lightning beam for the plasma rifle's LIGHTNING mode (drawn by a LineRenderer).
// No texture: the glow is worked out from the V coordinate across the line's width, a soft
// _Color halo with a thin bright _CoreColor centre. Vertex colour (LineRenderer start/end colour)
// scales it, so alpha can fade the beam toward its end.

Shader "Shadowgun/FX/Lightning Beam"
{
    Properties
    {
        _Color ("Glow color", Color) = (0.35,0.75,1,1)
        _CoreColor ("Core color", Color) = (0.9,0.95,1,1)
        _Intensity ("Intensity", Float) = 1.5
        _CoreWidth ("Core width (0..1)", Float) = 0.25
    }

    SubShader
    {
        Tags { "QUEUE" = "Transparent" "IGNOREPROJECTOR" = "True" "RenderType" = "Transparent" }

        Pass
        {
            ZWrite Off
            Cull Off
            Fog { Mode Off }
            Blend One One

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _Color;
            float4 _CoreColor;
            float  _Intensity;
            float  _CoreWidth;

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos   : SV_POSITION;
                float  across : TEXCOORD0; // -1 at one edge, 0 at the centre, 1 at the other
                half4  color : COLOR0;
            };

            v2f vert(appdata_t v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.across = v.texcoord.y * 2.0 - 1.0;
                o.color = v.color * v.color.a * _Intensity;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                half d = abs(i.across);
                half glow = 1.0 - d;
                glow *= glow;
                half core = saturate(1.0 - d / max(_CoreWidth, 0.01));
                core *= core;
                return (half4)(_Color * glow + _CoreColor * core) * i.color;
            }
            ENDCG
        }
    }
}
