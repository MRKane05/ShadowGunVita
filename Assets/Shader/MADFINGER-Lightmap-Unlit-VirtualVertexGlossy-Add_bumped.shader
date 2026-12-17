// Normal-mapped version of "MADFINGER/Environment/Virtual Gloss Per-Vertex Additive (Supports Lightmap)".
//
// Same idea as the original: a specular highlight from a "virtual" light at a fixed offset from the
// camera (_SpecOffset, view space), fading with distance (_SpecRange), weighted by the texture's
// alpha (gloss), added to the albedo and multiplied by the baked lightmap.
//
// The difference: the highlight is worked out per pixel against the normal map (_BumpMap), so it
// breaks up across bumps, seams and panel lines instead of sliding smoothly over each triangle.
// To keep it cheap on the Vita, the half vector and the distance fade are still computed per
// vertex; the vertex shader moves the half vector into tangent space, and the pixel shader only
// samples the normal map, renormalises and does one dot product and pow.
//
//  _BumpMap       tangent-space normal map (texture type "Normal map" in the import settings)
//  _BumpStrength  0 = flat (looks like the original shader), 1 = as authored, >1 exaggerated
//  _BumpTiling    repeats the normal map independently of the base texture (1 = same UVs)
//
// The base UV scrolls by _ScrollingSpeed, as in the original, and the normal map scrolls with it.
// Needs mesh tangents (every mesh in Assets/Mesh has them).

Shader "MADFINGER/Environment/Virtual Gloss Per-Vertex Additive (Supports Lightmap)_bumped"
{
    Properties
    {
        _MainTex ("Base (RGB) Gloss (A)", 2D) = "white" {}
        _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpStrength ("Normal Map Strength", Range(0,2)) = 1
        _BumpTiling ("Normal Map Tiling", Float) = 1
        _SpecOffset ("Specular Offset from Camera", Vector) = (1,10,2,0)
        _SpecRange ("Specular Range", Float) = 20
        _SpecColor ("Specular Color", Color) = (0.5,0.5,0.5,1)
        _Shininess ("Shininess", Range(0.01,1)) = 0.078125
        _ScrollingSpeed ("Scrolling speed", Vector) = (0,0,0,0)
    }

    SubShader
    {
        LOD 100
        Tags { "LIGHTMODE" = "ForwardBase" "RenderType" = "Opaque" }

        Pass
        {
            Tags { "LIGHTMODE" = "ForwardBase" "RenderType" = "Opaque" }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            sampler2D _BumpMap;
            half      _BumpStrength;
            float     _BumpTiling;
            float4    _ScrollingSpeed;
            float3    _SpecOffset;
            float     _SpecRange;
            half3     _SpecColor;
            half      _Shininess;

            struct appdata_t
            {
                float4 vertex    : POSITION;
                float3 normal    : NORMAL;
                float4 tangent   : TANGENT;
                float4 texcoord  : TEXCOORD0;
                float4 texcoord1 : TEXCOORD1;
            };

            struct v2f
            {
                float4 pos        : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float2 uvLightmap : TEXCOORD1;
                half3  halfDirTS  : TEXCOORD2; // half vector in tangent space (renormalised per pixel)
                half3  specScale  : TEXCOORD3; // specular colour x 2 x distance fade
                float2 uvBump     : TEXCOORD4;
            };

            v2f vert(appdata_t v)
            {
                v2f o;
                UNITY_INITIALIZE_OUTPUT(v2f, o);

                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = (v.texcoord + frac(_ScrollingSpeed * _Time.y)).xy;
                o.uvBump = o.uv * _BumpTiling;
                o.uvLightmap = v.texcoord1.xy * unity_LightmapST.xy + unity_LightmapST.zw;

                // View-space tangent frame (camera at the origin looking down -Z)
                float3 viewNormal  = normalize(mul((float3x3)UNITY_MATRIX_IT_MV, v.normal));
                float3 viewTangent = mul((float3x3)UNITY_MATRIX_MV, v.tangent.xyz);
                // Gram-Schmidt: keep the tangent at right angles to the normal (also on scaled objects)
                viewTangent = normalize(viewTangent - viewNormal * dot(viewNormal, viewTangent));
                float  handedness  = v.tangent.w * unity_WorldTransformParams.w; // mirrored UVs / negative scale
                float3 viewBinormal = cross(viewNormal, viewTangent) * handedness;

                float3 viewPos = mul(UNITY_MATRIX_MV, v.vertex).xyz;

                // Vector from the virtual light (offset from the camera) to the vertex
                float3 fromLight = viewPos - _SpecOffset * float3(1.0, 1.0, -1.0);

                // Blinn half vector between the light direction and the view axis (+Z), as in the original
                float3 halfDir = normalize(float3(0.0, 0.0, 1.0) + normalize(-fromLight));

                o.halfDirTS = half3(dot(halfDir, viewTangent), dot(halfDir, viewBinormal), dot(halfDir, viewNormal));

                float rangeFade = 1.0 - saturate(length(fromLight) / _SpecRange);
                o.specScale = _SpecColor * (2.0 * rangeFade);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                half4 color = tex2D(_MainTex, i.uv);

                half3 n = UnpackNormal(tex2D(_BumpMap, i.uvBump));
                n.xy *= _BumpStrength;
                n = normalize(n);

                half3 h = normalize(i.halfDirTS);
                half specLobe = pow(saturate(dot(n, h)), _Shininess * 128.0);

                color.rgb += i.specScale * specLobe * color.a;

                // The lightmap is stored at half intensity, so it is doubled
                color.rgb *= 2.0 * UNITY_SAMPLE_TEX2D(unity_Lightmap, i.uvLightmap).rgb;
                return color;
            }
            ENDCG
        }
    }

    Fallback "MADFINGER/Environment/Virtual Gloss Per-Vertex Additive (Supports Lightmap)"
}
