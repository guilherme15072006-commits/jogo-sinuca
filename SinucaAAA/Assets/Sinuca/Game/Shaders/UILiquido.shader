// Tubo de vidro com ouro líquido (barra de força), na linha do LiquidFill do Áurea:
// superfície ondulada em duas camadas, menisco claro, ouro metálico com reflexo andando, bolhas subindo.
Shader "Sinuca/UILiquido"
{
    Properties
    {
        [PerRendererData] _MainTex ("(sprite)", 2D) = "white" {}
        _Tam ("Tamanho em px", Vector) = (90, 560, 0, 0)
        _Nivel ("Nível (0..1)", Range(0, 1)) = 0.4
        _Agito ("Agitação da superfície", Range(0, 2)) = 1
        _Quente ("Calor (força alta)", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off Cull Off ZTest [unity_GUIZTestMode]
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _Tam;
            float _Nivel, _Agito, _Quente;

            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; float4 cor : COLOR; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 cor : COLOR; };
            V vert(A a) { V v; v.pos = UnityObjectToClipPos(a.pos); v.uv = a.uv; v.cor = a.cor; return v; }

            float caixa(float2 p, float2 b, float r) { float2 q = abs(p) - b + r; return length(max(q, 0)) + min(max(q.x, q.y), 0) - r; }
            float hash(float n) { return frac(sin(n * 127.1) * 43758.5453); }

            float4 frag(V i) : SV_Target
            {
                float2 tam = _Tam.xy;
                float2 p = (i.uv - 0.5) * tam;
                float r = tam.x * 0.5;
                float d = caixa(p, tam * 0.5 - 1, r);
                if (d > 0.5) discard;
                float dentro = saturate(0.5 - d);
                float x = i.uv.x, y = i.uv.y;
                float t = _Time.y;

                // superfície: duas ondas que andam em sentidos opostos
                float amp = (0.006 + 0.01 * _Agito) * (tam.x / tam.y) * 6.0;
                float onda1 = sin(x * 9.0 + t * 3.1) * amp;
                float onda2 = sin(x * 15.0 - t * 2.2 + 1.3) * amp * 0.7;
                float nivel = lerp(0.04, 0.96, _Nivel);
                float sup1 = nivel + onda1, sup2 = nivel + onda2 - amp * 0.4;
                float liq = smoothstep(0.004, -0.004, y - max(sup1, sup2));
                float liqFrente = smoothstep(0.004, -0.004, y - sup2);

                // ouro metálico (degradê do Áurea na diagonal) com reflexo andando
                float g = frac(x * 0.8 + y * 0.35 - t * 0.08);
                float3 ouro = g < 0.35 ? lerp(float3(1.0, 0.96, 0.8), float3(0.83, 0.69, 0.22), g / 0.35)
                            : g < 0.6 ? lerp(float3(0.83, 0.69, 0.22), float3(0.55, 0.41, 0.11), (g - 0.35) / 0.25)
                                      : lerp(float3(0.55, 0.41, 0.11), float3(0.96, 0.84, 0.48), (g - 0.6) / 0.4);
                ouro = lerp(ouro, ouro * float3(1.15, 0.62, 0.35), _Quente * smoothstep(0.5, 1.0, y));   // esquenta no alto
                ouro *= lerp(0.72, 1.08, y / max(nivel, 0.05));                  // mais escuro no fundo
                ouro = lerp(ouro * 0.85, ouro, liqFrente);                       // a onda de trás mais escura
                // faixa de luz vertical no vidro sobre o líquido
                ouro += smoothstep(0.08, 0.0, abs(x - 0.25)) * 0.25;
                // menisco: linha clara logo abaixo da superfície
                float menisco = smoothstep(0.02, 0.0, abs(y - (max(sup1, sup2) - 0.008)));
                ouro += menisco * 0.35 * float3(1, 0.96, 0.8);

                // bolhas subindo dentro do líquido
                float bolhas = 0;
                [unroll] for (int k = 0; k < 7; k++)
                {
                    float bx = 0.2 + 0.6 * hash(k + 1.0);
                    float vel = 0.08 + 0.06 * hash(k + 9.0);
                    float by = frac(hash(k + 4.0) + t * vel) * nivel;
                    float rb = (2.0 + 3.0 * hash(k + 7.0)) / tam.x;
                    float2 dd = (float2(x, y) - float2(bx, by)) * float2(1, tam.y / tam.x);
                    float anel = smoothstep(rb, rb * 0.6, length(dd)) - smoothstep(rb * 0.6, rb * 0.3, length(dd)) * 0.6;
                    bolhas += anel * step(0.03, nivel);
                }
                ouro += bolhas * 0.4;

                // vidro vazio por cima do líquido
                float3 vidro = float3(0.05, 0.05, 0.07) + smoothstep(0.6, 1.0, y) * 0.03;
                vidro += smoothstep(0.06, 0.0, abs(x - 0.22)) * 0.07;
                float3 cor = lerp(vidro, ouro, liq);

                // borda dourada
                float faixa = saturate(1 - abs(d + 1.0) / 1.0);
                cor = lerp(cor, lerp(float3(0.55, 0.41, 0.11), float3(1, 0.96, 0.8), y), faixa * 0.8);
                float alfa = dentro * lerp(0.82, 1.0, liq) * i.cor.a;
                cor = saturate(cor);
                #if !defined(UNITY_COLORSPACE_GAMMA)
                cor = GammaToLinearSpace(cor);
                #endif
                return float4(cor, alfa);
            }
            ENDHLSL
        }
    }
}
