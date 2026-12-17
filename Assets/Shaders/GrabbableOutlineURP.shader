// Outline-only highlight used by GrabbableOutline.
//
// GrabbableOutline draws the object's mesh twice with this shader:
//   1. Mask pass  (queue 3100): no color, no extrusion, marks the silhouette in the stencil buffer.
//   2. Fill pass  (queue 3110): extruded by _OutlineWidth screen pixels, colors only pixels outside the mask.
// The result is a ring around the silhouette and never a fill, so transparent objects (glassware)
// and inner parts (liquid, caps) are never tinted.
Shader "Custom/GrabbableOutlineURP"
{
    Properties
    {
        _OutlineColor ("Outline Color", Color) = (0, 1, 0, 1)
        _OutlineWidth ("Outline Width (pixels)", Float) = 4

        [MaterialToggle] _Extrude ("Extrude", Float) = 1
        [IntRange] _StencilRef ("Stencil Bit", Range(1, 255)) = 8
        [Enum(UnityEngine.Rendering.CompareFunction)] _StencilComp ("Stencil Compare", Float) = 6   // NotEqual
        [Enum(UnityEngine.Rendering.StencilOp)] _StencilPass ("Stencil Pass", Float) = 0            // Keep
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("ZTest", Float) = 4                   // LessEqual
        _ColorMask ("Color Mask", Float) = 15
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+110" "RenderType"="Transparent" "IgnoreProjector"="True" }

        Pass
        {
            Name "Outline"
            Tags { "LightMode"="UniversalForward" }

            Cull Off
            ZWrite Off
            ZTest [_ZTest]
            ColorMask [_ColorMask]
            Blend SrcAlpha OneMinusSrcAlpha

            Stencil
            {
                Ref [_StencilRef]
                ReadMask [_StencilRef]
                WriteMask [_StencilRef]
                Comp [_StencilComp]
                Pass [_StencilPass]
            }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _OutlineColor;
                float _OutlineWidth;
                float _Extrude;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float4 positionCS = TransformObjectToHClip(IN.positionOS.xyz);

                // Push the vertex outward along its normal in screen space so the ring is a constant
                // pixel width regardless of object size or distance.
                float3 normalCS = TransformWorldToHClipDir(TransformObjectToWorldNormal(IN.normalOS));
                float2 dirPx = normalCS.xy * _ScaledScreenParams.xy;
                float len = length(dirPx);
                if (len > 1e-5)
                {
                    dirPx /= len;
                    positionCS.xy += dirPx * (_OutlineWidth * _Extrude * 2.0) / _ScaledScreenParams.xy * positionCS.w;
                }

                OUT.positionCS = positionCS;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
                return _OutlineColor;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
