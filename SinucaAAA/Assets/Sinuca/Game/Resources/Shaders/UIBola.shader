// Bolinha do placar (uGUI): a mesma bola da mesa (Bola2D) em miniatura, com sombra de contato, verniz e número.
// Desenhada num quadrado: a bola ocupa 84% e o resto é a sombra (o placar fica com volume sem precisar de outra imagem).
//   _Giro.x = rolamento em torno do eixo vertical da tela (a bola rolando pelo trilho), em radianos
//   _Giro.y = inclinação para a câmera (mostra o número um pouco de lado, como uma bola de verdade parada)
//   _Apagada = já encaçapada no placar do grupo: fica um "fantasma" (contorno e cor lavada)
//   _Anel   = aro dourado (bola da vez / acabou de cair)
// Cor da imagem (vertex color) multiplica a opacidade: dá para fazer a bola aparecer e sumir.
Shader "Sinuca/UIBola"
{
    Properties
    {
        [PerRendererData] _MainTex ("(sprite)", 2D) = "white" {}
        _Cor ("Cor", Color) = (0.8, 0.1, 0.1, 1)
        _Listrada ("Listrada", Float) = 0
        _Numero ("Número (0 = sem)", Float) = 1
        _Numeros ("Atlas de números 4x4", 2D) = "white" {}
        _Circulo ("Tamanho do círculo do número (cos)", Range(0.5, 1)) = 0.8
        _Faixa ("Meia largura da faixa (|z|)", Range(0, 1)) = 0.52
        _Giro ("Rolamento (x) e inclinação (y)", Vector) = (0, 0.32, 0, 0)
        _Apagada ("Apagada (já caiu)", Range(0, 1)) = 0
        _Anel ("Aro dourado", Range(0, 1)) = 0
        _CorAnel ("Cor do aro", Color) = (0.96, 0.84, 0.48, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "PreviewType" = "Plane" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off Cull Off ZTest [unity_GUIZTestMode]
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _Numeros;
            float4 _Cor, _Giro, _CorAnel;
            float _Listrada, _Numero, _Circulo, _Faixa, _Apagada, _Anel;

            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; float4 cor : COLOR; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 cor : COLOR; };

            V vert(A a)
            {
                V v;
                v.pos = UnityObjectToClipPos(a.pos);
                v.uv = a.uv * 2 - 1;
                v.cor = a.cor;
                return v;
            }

            float3 Girar(float3 n)
            {
                // inverso das rotações aplicadas ao corpo: primeiro desfaz a inclinação (eixo x), depois o rolamento (eixo y)
                float ci = cos(_Giro.y), si = sin(_Giro.y);
                n = float3(n.x, ci * n.y + si * n.z, -si * n.y + ci * n.z);
                float cr = cos(_Giro.x), sr = sin(_Giro.x);
                return float3(cr * n.x - sr * n.z, n.y, sr * n.x + cr * n.z);
            }

            float4 frag(V i) : SV_Target
            {
                const float RB = 0.84;                       // raio da bola no quadrado
                float2 q = i.uv / RB;
                float r = length(q);
                float aa = fwidth(r) * 1.25;

                // sombra de contato (embaixo, um pouco para a direita: a mesma luz da mesa)
                float2 qs = (i.uv - float2(0.06, -0.1)) / (RB * 1.02);
                float sombra = (1 - smoothstep(0.55, 1.08, length(qs))) * 0.45 * (1 - _Apagada * 0.7);

                // aro dourado por fora da bola
                float anel = _Anel * (1 - smoothstep(0.0, aa * 2 + 0.05, abs(r - 1.1) - 0.035));

                float dentro = 1 - smoothstep(1 - aa, 1, r);
                float3 cor = 0; float alfa = 0;
                if (dentro > 0)
                {
                    float3 n = float3(q, sqrt(saturate(1 - r * r)));
                    float3 p = Girar(n);
                    float3 branco = float3(0.96, 0.95, 0.91);
                    cor = _Cor.rgb;
                    float az = abs(p.z);
                    float b = fwidth(az) * 1.2 + 1e-4;
                    if (_Listrada > 0.5) cor = lerp(cor, branco, smoothstep(_Faixa - b, _Faixa + b, az));
                    if (_Numero > 0.5)
                    {
                        float noCirculo = smoothstep(_Circulo - b, _Circulo + b, az);
                        cor = lerp(cor, branco, noCirculo);
                        float s = sqrt(1 - _Circulo * _Circulo);
                        float2 tq = float2(p.x, p.y) * sign(p.z) / s;
                        float2 uv = tq * 0.5 * 0.92 + 0.5;
                        float k = round(_Numero);
                        float2 celula = float2(fmod(k, 4), 3 - floor(k / 4));
                        float4 num = tex2D(_Numeros, (celula + saturate(uv)) / 4);
                        cor = lerp(cor, num.rgb, num.a * noCirculo);
                    }
                    // luz: difuso "embrulhado", verniz (especular apertado + reflexo largo) e borda escura
                    float3 L = normalize(float3(-0.35, 0.45, 1));
                    float dif = saturate(dot(n, L) * 0.6 + 0.45);
                    float3 H = normalize(L + float3(0, 0, 1));
                    float esp = pow(saturate(dot(n, H)), 70) * 0.7 + pow(saturate(dot(n, H)), 8) * 0.06;
                    cor = cor * (0.32 + 0.72 * dif) + esp;
                    cor *= lerp(1, 0.72, smoothstep(0.75, 1, r));
                    // fantasma: cor lavada e escura, com um contorno claro
                    float lum = dot(cor, float3(0.3, 0.59, 0.11));
                    float contorno = smoothstep(0.86, 0.95, r);
                    cor = lerp(cor, lerp(float3(lum, lum, lum) * 0.35, float3(0.9, 0.88, 0.8) * 0.55, contorno), _Apagada);
                    alfa = dentro * lerp(1, lerp(0.28, 0.7, contorno), _Apagada);
                }
                // compõe: sombra embaixo, bola, aro por cima
                float3 final = cor;
                float a = alfa + sombra * (1 - alfa);
                final = (cor * alfa) / max(a, 1e-4);
                final = lerp(final, _CorAnel.rgb, anel);
                a = max(a, anel * 0.9);
                return float4(final, a * i.cor.a);
            }
            ENDHLSL
        }
    }
}
