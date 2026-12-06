// Readable weapon shader with a tangent-space normal map.
// Based on "MADFINGER/Environment/Weapon (Readable)", for Unity 2018 (Vita and mobile).
//
// The normal map is applied in world space: the tangent frame is built from the mesh tangents
// (Gram-Schmidt orthogonalised), and the sampled normal is rotated into world space through it.
// The light probe colour, the diffuse term and the specular term all use the bumped normal.
//
// Notes:
//  - The probe colour is now evaluated per pixel, using the bumped normal. Without a per-pixel
//    normal the bumps would not show in the lighting at all.
//  - The normal map uses the main texture's UVs. If the normal map is tiled differently, add a
//    separate _BumpMap_ST.
//  - _BumpScale scales the strength of the bumps. Set it to 0 to see the shader without them.
//
// Normal maps should be imported as "Normal map" in Unity, so that UnpackNormal can decode them
// on every platform, including compressed formats.

Shader "MADFINGER/Environment/Weapon Bumped (Readable)"
{
    Properties
    {
        _MainTex ("Base (RGB) Gloss (A)", 2D) = "white" {}
        _BumpMap ("Normal map", 2D) = "bump" {}
        _BumpScale ("Normal strength", Range(0, 2)) = 1
        _Shininess ("Shininess", Range(0.01, 1)) = 0.078125
        _SHLightingScale ("Light probe influence scale", Float) = 1
    }

    SubShader
    {
        LOD 100
        Tags { "LightMode" = "ForwardBase" "RenderType" = "Opaque" }

        Pass
        {
            Name "FORWARD"
            Tags { "LightMode" = "ForwardBase" "RenderType" = "Opaque" }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            sampler2D _BumpMap;
            float     _BumpScale;
            float     _Shininess;
            float     _SHLightingScale;

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float3 normal   : NORMAL;
                float4 tangent  : TANGENT;
                float4 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos          : SV_POSITION;
                float2 uv           : TEXCOORD0;
                float3 worldPos     : TEXCOORD1;
                float3 worldNormal  : TEXCOORD2;
                float3 worldTangent : TEXCOORD3;
                float3 worldBinorm  : TEXCOORD4;
            };

            v2f vert(appdata_t v)
            {
                v2f o;
                UNITY_INITIALIZE_OUTPUT(v2f, o);

                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;

                // Normal: inverse transpose of the object-to-world matrix, normalised
                float3 worldNormal = normalize(mul(normalize(v.normal), (float3x3)unity_WorldToObject));

                // Tangent: the object-to-world matrix applied to the tangent direction,
                // then made perpendicular to the normal (Gram-Schmidt)
                float3 worldTangent = normalize(mul((float3x3)unity_ObjectToWorld, v.tangent.xyz));
                worldTangent = normalize(worldTangent - worldNormal * dot(worldNormal, worldTangent));

                // Binormal: sign from tangent.w, as Unity's standard shaders use
                float3 worldBinormal = cross(worldNormal, worldTangent) * v.tangent.w;

                o.worldNormal = worldNormal;
                o.worldTangent = worldTangent;
                o.worldBinorm = worldBinormal;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 albedoGloss = tex2D(_MainTex, i.uv);

                // Tangent-space normal from the map, with its strength applied
                float3 normalTS = UnpackNormal(tex2D(_BumpMap, i.uv));
                normalTS.xy *= _BumpScale;
                normalTS = normalize(normalTS);

                // Rows are T, B, N, so mul(normalTS, TBN) rotates the normal into world space
                float3x3 TBN = float3x3(normalize(i.worldTangent),
                                        normalize(i.worldBinorm),
                                        normalize(i.worldNormal));
                float3 N = normalize(mul(normalTS, TBN));

                // Light probes for the bumped normal
                half3 probe = ShadeSH9(float4(N, 1.0));

                // No directional light reaching this object (e.g. the light's culling mask leaves its layer
                // out) gives a zero light vector, and normalising zero gives NaN, which wrecked the whole
                // colour. Fall back to straight down, and drop the specular in that case.
                float lightLen = length(_WorldSpaceLightPos0.xyz);
                float3 L = (lightLen > 1e-4) ? _WorldSpaceLightPos0.xyz / lightLen : float3(0.0, 1.0, 0.0);
                float hasLight = (lightLen > 1e-4) ? 1.0 : 0.0;
                float3 V = normalize(i.worldPos - _WorldSpaceCameraPos);
                float3 R = reflect(V, N);

                // Specular lobe, with the exponent from the shininess range
                float specLobe = pow(saturate(dot(L, R)), _Shininess * 128.0);

                // Specular colour: the probe colour's direction, guarded against zero length
                half3 probeDir = probe / max(length(probe), 1e-4);
                half3 specular = probeDir * specLobe * 2.0 * hasLight;

                half3 color = albedoGloss.rgb * probe * _SHLightingScale
                            + specular * albedoGloss.a;

                return fixed4(color, albedoGloss.a);
            }
            ENDCG
        }
    }
}
