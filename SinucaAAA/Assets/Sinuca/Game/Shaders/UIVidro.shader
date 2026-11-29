// Vidro fosco "Liquid Gold Glass" (identidade do Áurea) para a interface uGUI.
// Retângulo arredondado por SDF; o fundo é a imagem da mesa já desfocada (_Fundo), amostrada na posição de tela,
// então o vidro mostra a mesa embaçada por trás de verdade. Borda dourada em degradê, luz em cima, sombra embaixo e
// um reflexo especular que segue o dedo/mouse (_Luz).
Shader "Sinuca/UIVidro"
{
    Properties
    {
        [PerRendererData] _MainTex ("(sprite)", 2D) = "white" {}
        _Fundo ("Mesa desfocada", 2D) = "black" {}
        _FundoST ("Tela→fundo (escala xy, desloc zw)", Vector) = (1, 1, 0, 0)
        _Tam ("Tamanho em px", Vector) = (400, 100, 0, 0)
        _Raio ("Raio dos cantos (px)", Float) = 22
        _Borda ("Espessura da borda (px)", Float) = 1.5
        _Tinta ("Tinta do vidro", Color) = (1, 1, 1, 0.07)
        _Ouro ("Força do ouro (0 vidro · 1 dourado)", Range(0, 1)) = 0
        _Aceso ("Borda acesa", Range(0, 1)) = 0
        _Luz ("Posição da luz (0..1 da tela)", Vector) = (0.3, 0.8, 0, 0)
        _Opacidade ("Opacidade", Range(0, 1)) = 1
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

            sampler2D _Fundo;
            float4 _FundoST, _Tam, _Tinta, _Luz;
            float _Raio, _Borda, _Ouro, _Aceso, _Opacidade;

            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; float4 cor : COLOR; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 tela : TEXCOORD1; float4 cor : COLOR; };

            V vert(A a)
            {
                V v;
                v.pos = UnityObjectToClipPos(a.pos);
                v.uv = a.uv;
                v.tela = ComputeScreenPos(v.pos);
                v.cor = a.cor;
                return v;
            }

            float caixa(float2 p, float2 b, float r)
            {
                float2 q = abs(p) - b + r;
                return length(max(q, 0)) + min(max(q.x, q.y), 0) - r;
            }

            float4 frag(V i) : SV_Target
            {
                float2 tam = _Tam.xy;
                float2 p = (i.uv - 0.5) * tam;
                float r = min(_Raio, min(tam.x, tam.y) * 0.5);
                float d = caixa(p, tam * 0.5 - 1, r);
                float dentro = saturate(0.5 - d);
                if (dentro <= 0) discard;

                float2 suv = i.tela.xy / i.tela.w;
                float4 fundo = tex2D(_Fundo, suv * _FundoST.xy + _FundoST.zw);
                // as cores do Áurea são de CSS (espaço gama): calcula tudo em gama e converte na saída
                #if !defined(UNITY_COLORSPACE_GAMMA)
                fundo.rgb = LinearToGammaSpace(fundo.rgb);
                #endif
                // "saturate(180%)": o vidro realça a cor do que está atrás
                float cinza = dot(fundo.rgb, float3(0.299, 0.587, 0.114));
                // vidro escuro (tinta do Áurea): a mesa aparece embaçada e bem apagada por trás
                float3 tinta = float3(0.027, 0.027, 0.04);
                float3 atras = lerp(tinta, tinta + lerp(cinza.xxx, fundo.rgb, 1.3) * 0.34, fundo.a);

                float y = i.uv.y;   // 0 embaixo, 1 em cima
                float3 cor = lerp(atras, _Tinta.rgb, _Tinta.a);
                // ouro: véu dourado translúcido (variante "gold")
                cor = lerp(cor, lerp(float3(0.55, 0.41, 0.11), float3(0.83, 0.69, 0.22), y), _Ouro * 0.35);
                // luz por dentro em cima, sombra por dentro embaixo
                cor += smoothstep(0.55, 1.0, y) * 0.05;
                cor *= lerp(0.78, 1.0, smoothstep(0.0, 0.35, y));

                // borda dourada em degradê (clara em cima, bronze embaixo)
                float faixa = saturate(1 - abs(d + _Borda * 0.5) / max(_Borda * 0.5, 0.5));
                float3 ouroBorda = lerp(float3(0.55, 0.41, 0.11), float3(1.0, 0.96, 0.8), smoothstep(0.1, 1.0, y));
                float forcaBorda = lerp(0.45, 1.0, _Aceso);
                cor = lerp(cor, ouroBorda, faixa * forcaBorda * lerp(0.55, 1.0, y));
                // fio de luz no topo (inset 0 1px branco)
                float topo = saturate(1 - abs(p.y - (tam.y * 0.5 - _Borda - 1.0)) / 1.2) * smoothstep(-6, -2, d);
                cor += topo * 0.12;

                // reflexo especular: mancha suave que acompanha a luz + faixa diagonal
                float2 l = (_Luz.xy - 0.5) * float2(1.6, 0.9);
                float mancha = exp(-dot(suv - 0.5 - l, suv - 0.5 - l) * 7.0);
                float diag = smoothstep(0.35, 0.0, abs(i.uv.x * 0.35 + (1 - y) - 0.55 - (_Luz.x - 0.5) * 0.25));
                cor += (mancha * 0.08 + diag * 0.035) * float3(1, 0.97, 0.9);

                // brilho externo quando aceso (vez do jogador)
                float alfa = dentro * _Opacidade * i.cor.a;
                cor = saturate(cor);
                #if !defined(UNITY_COLORSPACE_GAMMA)
                cor = GammaToLinearSpace(cor);
                #endif
                return float4(cor * i.cor.rgb, alfa);
            }
            ENDHLSL
        }
    }
}
