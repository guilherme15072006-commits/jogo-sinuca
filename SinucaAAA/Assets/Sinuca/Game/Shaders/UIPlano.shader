// Interface "clube clássico flat": retângulo arredondado por SDF, cor sólida (a cor do Image), um "lábio" mais escuro
// embaixo que dá cara de botão de jogo, e opcionalmente uma barra que enche (força, experiência).
Shader "Sinuca/UIPlano"
{
    Properties
    {
        [PerRendererData] _MainTex ("(sprite)", 2D) = "white" {}
        _Tam ("Tamanho em px", Vector) = (300, 80, 0, 0)
        _Raio ("Raio (px)", Float) = 16
        _Labio ("Lábio embaixo (px)", Float) = 0
        _Nivel ("Nível da barra (-1 = sem barra)", Float) = -1
        _Horizontal ("Barra horizontal", Float) = 0
        _CorBarra ("Cor da barra", Color) = (0.94, 0.62, 0.15, 1)
        _CorBarra2 ("Cor da barra no fim", Color) = (0.89, 0.29, 0.29, 1)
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
            float4 _Tam, _CorBarra, _CorBarra2;
            float _Raio, _Labio, _Nivel, _Horizontal;
            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; float4 cor : COLOR; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 cor : COLOR; };
            V vert(A a) { V v; v.pos = UnityObjectToClipPos(a.pos); v.uv = a.uv; v.cor = a.cor; return v; }
            float caixa(float2 p, float2 b, float r) { float2 q = abs(p) - b + r; return length(max(q, 0)) + min(max(q.x, q.y), 0) - r; }

            float4 frag(V i) : SV_Target
            {
                float2 tam = _Tam.xy;
                float2 p = (i.uv - 0.5) * tam;
                float r = min(_Raio, min(tam.x, tam.y) * 0.5);
                float d = caixa(p, tam * 0.5 - 0.5, r);
                float a = saturate(0.5 - d);
                if (a <= 0) discard;
                float4 cor = i.cor;
                // o Canvas manda a cor do vértice em gama (vertexColorAlwaysGammaSpace): converte num projeto linear
                #if !defined(UNITY_COLORSPACE_GAMMA)
                cor.rgb = GammaToLinearSpace(cor.rgb);
                #endif
                // lábio: faixa de baixo mais escura (botão "levantado")
                if (_Labio > 0)
                {
                    float y = p.y + tam.y * 0.5;              // 0 embaixo
                    float lab = 1 - smoothstep(_Labio - 0.75, _Labio + 0.75, y);
                    cor.rgb = lerp(cor.rgb, cor.rgb * 0.72, lab);
                }
                if (_Nivel >= 0)
                {
                    float t = _Horizontal > 0.5 ? i.uv.x : i.uv.y;
                    float cheio = 1 - smoothstep(_Nivel - 0.004, _Nivel + 0.004, t);
                    // a barra também é arredondada: recua das bordas
                    float dIn = caixa(p, tam * 0.5 - 6, max(r - 6, 1));
                    float dentroBarra = saturate(0.5 - dIn) * cheio;
                    float4 cb = lerp(_CorBarra, _CorBarra2, saturate(t * 1.2 - 0.2) * step(0.5, 1 - _Horizontal));
                    cor.rgb = lerp(cor.rgb, cb.rgb, dentroBarra);
                }
                return float4(cor.rgb, cor.a * a);
            }
            ENDHLSL
        }
    }
}
