// Bola vista de cima, desenhada num quadrado: esfera com luz suave (estilo flat do jogo), número num círculo branco
// nos dois polos e, nas listradas, a faixa colorida no equador. Tudo preso ao corpo da bola: gira com a física (_Rot).
// Espaço da vista: x para a direita, y para cima na tela, z saindo da tela.
Shader "Sinuca/Bola2D"
{
    Properties
    {
        _Cor ("Cor", Color) = (0.7, 0.03, 0.03, 1)
        _Listrada ("Listrada", Float) = 0
        _Numero ("Número (0 = sem)", Float) = 1
        _Numeros ("Atlas de números 4x4", 2D) = "white" {}
        _Circulo ("Tamanho do círculo do número (cos)", Range(0.5, 1)) = 0.84
        _Faixa ("Meia largura da faixa (|z|)", Range(0, 1)) = 0.52
        _Luz ("Direção da luz", Vector) = (-0.25, 0.3, 1, 0)
        _Brilho ("Brilho", Range(0, 2)) = 0.8
        _Escurecer ("Escurecer (caindo na caçapa)", Range(0, 1)) = 0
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

            TEXTURE2D(_Numeros); SAMPLER(sampler_Numeros);
            CBUFFER_START(UnityPerMaterial)
                float4 _Cor;
                float _Listrada, _Numero, _Circulo, _Faixa, _Brilho, _Escurecer;
                float4 _Luz;
                float4x4 _Rot;
                float4 _Numeros_ST;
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
                float r = length(i.uv);
                float aa = fwidth(r) * 1.5;
                float alfa = 1 - smoothstep(1 - aa, 1, r);
                if (alfa <= 0) discard;
                float3 n = float3(i.uv, sqrt(saturate(1 - r * r)));
                float3 p = mul(transpose((float3x3)_Rot), n);   // ponto do corpo da bola

                float3 branco = float3(0.96, 0.95, 0.91);
                float3 cor = _Cor.rgb;
                float az = abs(p.z);
                if (_Listrada > 0.5)
                {
                    float b = fwidth(az) * 1.2;
                    cor = lerp(cor, branco, smoothstep(_Faixa - b, _Faixa + b, az));
                }
                if (_Numero > 0.5)
                {
                    float b = fwidth(az) * 1.2;
                    float dentro = smoothstep(_Circulo - b, _Circulo + b, az);
                    cor = lerp(cor, branco, dentro);
                    // número: coordenadas no plano tangente do polo, giradas com a bola
                    float s = sqrt(1 - _Circulo * _Circulo);
                    float2 q = float2(p.x, p.y) * sign(p.z) / s;          // −1..1 dentro do círculo
                    float2 uv = q * 0.5 * 0.92 + 0.5;
                    float k = round(_Numero);
                    float2 celula = float2(fmod(k, 4), 3 - floor(k / 4));
                    float4 num = SAMPLE_TEXTURE2D(_Numeros, sampler_Numeros, (celula + uv) / 4);
                    cor = lerp(cor, num.rgb, num.a * dentro);
                }

                // luz suave de estilo flat: difuso "embrulhado" + um brilho pequeno
                float3 L = normalize(_Luz.xyz);
                float dif = saturate(dot(n, L) * 0.6 + 0.45);
                float3 H = normalize(L + float3(0, 0, 1));
                float esp = pow(saturate(dot(n, H)), 90) * 0.55 * _Brilho;
                float3 final = cor * (0.35 + 0.7 * dif) + esp;
                final *= lerp(1, 0.78, smoothstep(0.8, 1, r));
                final = lerp(final, final * 0.15, _Escurecer);
                return float4(final, alfa);
            }
            ENDHLSL
        }
    }
}
