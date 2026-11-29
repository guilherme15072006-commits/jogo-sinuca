// Bola de sinuca vista de cima, desenhada num quadrado: esfera com luz da luminária, brilho de verniz, reflexo da
// sala e duas "pintas" brancas presas ao corpo da bola (giram com a rotação real da física, _Rot).
// Espaço da vista: x para a direita, y para cima na tela, z saindo da tela (para a câmera).
Shader "Sinuca/Bola2D"
{
    Properties
    {
        _Cor ("Cor", Color) = (0.7, 0.03, 0.03, 1)
        _Pinta ("Tamanho da pinta (cos)", Range(0.5, 1)) = 0.91
        _ComPinta ("Com pinta", Float) = 1
        _Luz ("Direção da luz", Vector) = (-0.25, 0.3, 1, 0)
        _Brilho ("Brilho do verniz", Range(0, 2)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Cor;
                float _Pinta;
                float _ComPinta;
                float4 _Luz;
                float _Brilho;
                float4x4 _Rot;   // corpo → vista
            CBUFFER_END

            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            V vert(A a)
            {
                V v;
                v.pos = TransformObjectToHClip(a.pos.xyz);
                v.uv = a.uv * 2 - 1;
                return v;
            }

            float4 frag(V i) : SV_Target
            {
                float r2 = dot(i.uv, i.uv);
                float aa = fwidth(sqrt(r2)) * 1.5;
                float alfa = 1 - smoothstep(1 - aa, 1, sqrt(r2));
                if (alfa <= 0) discard;
                float3 n = float3(i.uv, sqrt(saturate(1 - r2)));

                // ponto do corpo da bola que aparece neste pixel
                float3 p = mul(transpose((float3x3)_Rot), n);
                float3 cor = _Cor.rgb;
                if (_ComPinta > 0.5)
                {
                    float c = abs(p.z);                       // duas pintas, nos polos do eixo z do corpo
                    float borda = fwidth(c) * 1.5;
                    float pinta = smoothstep(_Pinta - borda, _Pinta + borda, c);
                    float aro = smoothstep(_Pinta - 0.015 - borda, _Pinta - 0.015, c) * (1 - pinta) * 0.6;
                    cor = lerp(cor, float3(0.95, 0.94, 0.9), pinta);
                    cor = lerp(cor, cor * 0.55, aro);
                }

                float3 L = normalize(_Luz.xyz);
                float3 H = normalize(L + float3(0, 0, 1));
                float dif = saturate(dot(n, L));
                // a metade de baixo recebe a luz verde que volta do pano
                float pano = saturate(-n.z * 0.0 + (1 - n.z)) * 0.18;
                float3 luz = cor * (0.22 + 0.85 * dif) + float3(0.02, 0.09, 0.04) * pano;
                float nh = saturate(dot(n, H));
                float esp = pow(nh, 220) * 1.4 + pow(nh, 28) * 0.12;
                // reflexo das outras duas cúpulas (luminária de três) ao longo do comprimento da mesa
                float3 L2 = normalize(float3(L.x + 0.55, L.y, L.z));
                float3 L3 = normalize(float3(L.x - 0.55, L.y, L.z));
                esp += pow(saturate(dot(n, normalize(L2 + float3(0, 0, 1)))), 260) * 0.6;
                esp += pow(saturate(dot(n, normalize(L3 + float3(0, 0, 1)))), 260) * 0.6;
                float fres = pow(1 - n.z, 4);
                float3 final = luz + (esp * _Brilho) + fres * 0.08;
                // escurece a borda (oclusão de contato visual)
                final *= lerp(1, 0.55, smoothstep(0.75, 1, sqrt(r2)) * (1 - dif));
                return float4(final, alfa);
            }
            ENDHLSL
        }
    }
}
