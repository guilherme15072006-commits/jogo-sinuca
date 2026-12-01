// Relógio da vez (uGUI): anel que esvazia no sentido horário a partir do topo, com trilho apagado por baixo,
// ponta arredondada e brilho na ponta. A cor vem da imagem (o C# passa de ouro para vermelho no fim do tempo).
//   _Progresso = quanto do anel ainda está aceso (1 = tempo cheio)
//   _Espessura = largura do anel em fração do raio
//   _Pulso     = 0..1, engrossa e clareia (últimos segundos)
Shader "Sinuca/UIAnel"
{
    Properties
    {
        [PerRendererData] _MainTex ("(sprite)", 2D) = "white" {}
        _Progresso ("Progresso", Range(0, 1)) = 1
        _Espessura ("Espessura", Range(0.02, 0.5)) = 0.14
        _Trilho ("Cor do trilho", Color) = (1, 1, 1, 0.12)
        _Pulso ("Pulso", Range(0, 1)) = 0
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

            float4 _Trilho;
            float _Progresso, _Espessura, _Pulso;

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

            float4 frag(V i) : SV_Target
            {
                float r = length(i.uv);
                float esp = _Espessura * (1 + 0.35 * _Pulso);
                float meio = 0.98 - esp * 0.5;
                float aa = fwidth(r) * 1.2;
                float noAnel = 1 - smoothstep(esp * 0.5 - aa, esp * 0.5, abs(r - meio));
                if (noAnel <= 0) discard;

                // ângulo a partir do topo, sentido horário, 0..1
                float ang = atan2(i.uv.x, i.uv.y) / 6.2831853;
                ang = frac(ang + 1);
                float p = saturate(_Progresso);
                float ab = fwidth(ang) * 1.5 + 1e-4;
                float aceso = 1 - smoothstep(p - ab, p + ab, ang);

                // pontas arredondadas: um disco no começo (topo) e no fim do arco
                float2 cTopo = float2(0, meio);
                float2 cFim = meio * float2(sin(p * 6.2831853), cos(p * 6.2831853));
                float pontas = max(1 - smoothstep(esp * 0.5 - aa, esp * 0.5, length(i.uv - cTopo)),
                                   1 - smoothstep(esp * 0.5 - aa, esp * 0.5, length(i.uv - cFim)));
                aceso = p > 0.002 ? max(aceso * noAnel, pontas) : 0;
                float brilho = p > 0.002 ? (1 - smoothstep(0, esp * 1.6, length(i.uv - cFim))) * 0.6 : 0;

                float4 cor = i.cor;
                cor.rgb = lerp(cor.rgb, float3(1, 1, 1), brilho * 0.5 + _Pulso * 0.15);
                float4 trilho = _Trilho * noAnel;
                float4 final = lerp(trilho, float4(cor.rgb, cor.a), aceso);
                final.a = max(trilho.a, aceso * cor.a);
                return final;
            }
            ENDHLSL
        }
    }
}
