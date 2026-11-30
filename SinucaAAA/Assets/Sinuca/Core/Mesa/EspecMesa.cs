using System;
using System.Collections.Generic;

namespace Sinuca.Core
{
    /// <summary>Segmento de tabela (linha do nariz da borracha). A normal aponta para dentro do campo.</summary>
    public readonly struct Segmento
    {
        public readonly V2 A, B;
        public readonly bool Bico; // true = segmento de boca de caçapa (bico/garganta)
        public Segmento(V2 a, V2 b, bool bico) { A = a; B = b; Bico = bico; }

        /// <summary>Ponto do segmento mais próximo de p.</summary>
        public V2 MaisProximo(V2 p)
        {
            var ab = B - A;
            var t = (p - A).Dot(ab) / ab.Len2;
            if (t < 0) t = 0; else if (t > 1) t = 1;
            return A + ab * t;
        }
    }

    public enum TipoCacapa { Canto, Meio }

    /// <summary>Caçapa: a boca é a linha entre os dois bicos. A bola cai quando o centro passa da boca para dentro.</summary>
    public sealed class Cacapa
    {
        public int Id;
        public TipoCacapa Tipo;
        public V2 BicoA, BicoB;
        /// <summary>Normal da boca apontando para fora do campo (para dentro da caçapa).</summary>
        public V2 Fora;
        /// <summary>Onde a bola "descansa" dentro da caçapa (só para desenho).</summary>
        public V2 Fundo;
        /// <summary>Centro e raio do furo na ardósia (iguais aos do modelo 3D do Ateliê).</summary>
        public V2 Furo;
        public double RaioFuro;
        public V2 CentroBoca => (BicoA + BicoB) * 0.5;
        public double Largura => (BicoB - BicoA).Len;
        /// <summary>Quanto o ponto está além da linha da boca (positivo = dentro da caçapa).</summary>
        public double Profundidade(V2 p) => (p - CentroBoca).Dot(Fora);
        public bool NaFaixaDaBoca(V2 p, double folga)
        {
            var eixo = (BicoB - BicoA).Norm;
            var t = (p - BicoA).Dot(eixo);
            return t >= -folga && t <= Largura + folga;
        }
    }

    /// <summary>
    /// Especificação paramétrica da mesa. Medidas padrão a conferir no Regulamento dos Esportes do Bilhar (CBBS).
    /// Origem no centro do campo de jogo; X na largura (direita positiva vista do D), Y no comprimento (D em Y negativo).
    /// </summary>
    public sealed class EspecMesa
    {
        /// <summary>Mesa de sinuca brasileira (padrão do jogo até aqui): bola de 54 mm, bocas apertadas.</summary>
        public static EspecMesa Sinuca() => new EspecMesa();

        /// <summary>
        /// Mesa de pool de 9 pés (bola 8, regras WPA): bola de 57,15 mm, boca de canto 4,6" e do meio 5,1".
        /// Linha de cabeceira a 1/4 do comprimento (a branca sai de trás dela), ponto do pé a 1/4 do outro lado.
        /// </summary>
        public static EspecMesa Pool() => new EspecMesa
        {
            RaioBola = 0.028575, MassaBola = 0.17, BocaCanto = 0.117, BocaMeio = 0.130, ProfundidadeBico = 0.05,
            AlturaTabela = 0.0365,
        };

        /// <summary>
        /// Mesa do jogo 2D: a mesa de sinuca desenhada (bocas e furos do modelo do Ateliê) com bolas maiores (62 mm),
        /// para ler bem no celular. O furo das caçapas continua o mesmo do desenho (raio 58 mm).
        /// </summary>
        public static EspecMesa Jogo2D()
        {
            var e = new EspecMesa { RaioBola = 0.031, MassaBola = 0.17 };
            e.RaioFuroEmBolas = 0.027 * 2.15 / e.RaioBola;
            return e;
        }

        /// <summary>Linha de cabeceira (pool): a branca na mão na saída fica atrás dela (Y menor).</summary>
        public double YLinhaCabeceira => -Comprimento / 4;
        /// <summary>Ponto do pé (pool): onde fica a bola da frente do triângulo.</summary>
        public V2 PontoDoPe => new V2(0, Comprimento / 4);

        public double Comprimento = 2.54;    // campo de jogo, nariz a nariz da tabela (m)
        public double Largura = 1.27;
        public double RaioBola = 0.027;       // bola de 54 mm
        public double MassaBola = 0.165;      // kg
        public double BocaCanto = 0.110;      // distância entre bicos da caçapa de canto
        public double BocaMeio = 0.118;
        public double ProfundidadeBico = 0.055;
        public double AlturaTabela = 0.036;   // altura do nariz da borracha acima do pano (≈ 0,67 do diâmetro)
        public double RaioFuroEmBolas = 2.15; // raio do furo / raio da bola (receita do Ateliê: r_furo = R·2,15)

        // Proporções das marcas (snooker)
        public double FracaoLinhaFundo = 0.2065;  // distância da linha de fundo à tabela de baixo / comprimento
        public double FracaoRaioD = 0.1642;       // raio do D / largura
        public double FracaoPreta = 0.0908;       // distância da preta à tabela de cima / comprimento

        public double MeioL => Comprimento / 2;
        public double MeioW => Largura / 2;
        public double YLinhaFundo => -MeioL + FracaoLinhaFundo * Comprimento;
        public double RaioD => FracaoRaioD * Largura;
        public V2 CentroD => new V2(0, YLinhaFundo);

        /// <summary>Marca de cada bola (1 = vermelha ... 7 = preta), Art. 1º, 11 (vermelha) e padrão do snooker.</summary>
        public V2 Marca(int valor)
        {
            switch (valor)
            {
                case 1: return new V2(MeioW / 2, Comprimento / 4);          // na linha da rosa, meio caminho até a tabela direita
                case 2: return new V2(RaioD, YLinhaFundo);                    // amarela: direita do D
                case 3: return new V2(-RaioD, YLinhaFundo);                   // verde: esquerda do D
                case 4: return new V2(0, YLinhaFundo);                        // marrom: centro da linha de fundo
                case 5: return V2.Zero;                                       // azul: centro
                case 6: return new V2(0, Comprimento / 4);                    // rosa
                case 7: return new V2(0, MeioL - FracaoPreta * Comprimento);  // preta
                default: throw new ArgumentOutOfRangeException(nameof(valor));
            }
        }

        /// <summary>Ponto neutro: no arco do D, sobre a linha longitudinal (Art. 1º, 11b).</summary>
        public V2 PontoNeutro => new V2(0, YLinhaFundo - RaioD);

        /// <summary>A branca "na mão" pode ficar sobre ou dentro do D (Art. 2º, 1).</summary>
        public bool DentroDoD(V2 p)
        {
            if (p.Y > YLinhaFundo + 1e-9) return false;
            return (p - CentroD).Len <= RaioD + 1e-9;
        }

        /// <summary>Leva um ponto para o D mais próximo (para o arraste da branca na mão).</summary>
        public V2 PrenderNoD(V2 p)
        {
            var y = Math.Min(p.Y, YLinhaFundo);
            var q = new V2(p.X, y);
            var d = q - CentroD;
            if (d.Len > RaioD) q = CentroD + d.Norm * RaioD;
            // a bola tem de ficar inteira no campo
            var minY = -MeioL + RaioBola;
            if (q.Y < minY) q = new V2(q.X, minY);
            return q;
        }

        public bool DentroDoCampo(V2 p) => Math.Abs(p.X) <= MeioW - RaioBola + 1e-9 && Math.Abs(p.Y) <= MeioL - RaioBola + 1e-9;

        List<Cacapa> _cacapas;
        List<Segmento> _segmentos;
        public IReadOnlyList<Cacapa> Cacapas { get { if (_cacapas == null) Construir(); return _cacapas; } }
        public IReadOnlyList<Segmento> Segmentos { get { if (_segmentos == null) Construir(); return _segmentos; } }

        /// <summary>Refaz a geometria (chame depois de mudar medidas).</summary>
        public void Construir()
        {
            _cacapas = new List<Cacapa>();
            _segmentos = new List<Segmento>();
            double w = MeioW, l = MeioL;
            double c = BocaCanto / Math.Sqrt(2);  // recuo dos bicos de canto ao longo de cada tabela
            double m = BocaMeio / 2;
            double jd = ProfundidadeBico;
            const double kCanto = 0.45, kMeio = 0.08;  // inclinação dos bicos (estreitam a garganta)

            // Tabelas retas (nariz) entre bicos: lados direito e esquerdo têm 2 trechos (caçapa do meio), cima e baixo 1.
            foreach (var sx in new[] { 1, -1 })
            {
                _segmentos.Add(new Segmento(new V2(sx * w, -l + c), new V2(sx * w, -m), false));
                _segmentos.Add(new Segmento(new V2(sx * w, m), new V2(sx * w, l - c), false));
            }
            foreach (var sy in new[] { 1, -1 })
                _segmentos.Add(new Segmento(new V2(-w + c, sy * l), new V2(w - c, sy * l), false));

            int id = 0;
            // Caçapas de canto
            foreach (var sy in new[] { -1, 1 })
                foreach (var sx in new[] { -1, 1 })
                {
                    var bLado = new V2(sx * w, sy * (l - c));   // bico na tabela lateral
                    var bTopo = new V2(sx * (w - c), sy * l);   // bico na tabela de cima/baixo
                    double rf = RaioBola * RaioFuroEmBolas;
                    var cp = new Cacapa
                    {
                        Id = id++, Tipo = TipoCacapa.Canto, BicoA = bLado, BicoB = bTopo,
                        Fora = new V2(sx, sy).Norm,
                        Fundo = new V2(sx * (w + RaioBola * 0.8), sy * (l + RaioBola * 0.8)),
                        Furo = new V2(sx * w, sy * l) + new V2(sx, sy).Norm * (rf - BocaCanto / 2), RaioFuro = rf,
                    };
                    _cacapas.Add(cp);
                    // garganta: cada bico entra na caçapa e estreita para o canto
                    var dirLado = (new V2(sx, 0) + new V2(0, sy) * kCanto).Norm;
                    var dirTopo = (new V2(0, sy) + new V2(sx, 0) * kCanto).Norm;
                    _segmentos.Add(new Segmento(bLado, bLado + dirLado * jd, true));
                    _segmentos.Add(new Segmento(bTopo, bTopo + dirTopo * jd, true));
                }
            // Caçapas do meio
            foreach (var sx in new[] { -1, 1 })
            {
                var a = new V2(sx * w, -m);
                var b = new V2(sx * w, m);
                _cacapas.Add(new Cacapa
                {
                    Id = id++, Tipo = TipoCacapa.Meio, BicoA = a, BicoB = b, Fora = new V2(sx, 0),
                    Fundo = new V2(sx * (w + RaioBola * 1.2), 0),
                    Furo = new V2(sx * (w + RaioBola * RaioFuroEmBolas * 0.5), 0), RaioFuro = RaioBola * RaioFuroEmBolas,
                });
                _segmentos.Add(new Segmento(a, a + (new V2(sx, 0) + new V2(0, 1) * kMeio).Norm * jd, true));
                _segmentos.Add(new Segmento(b, b + (new V2(sx, 0) + new V2(0, -1) * kMeio).Norm * jd, true));
            }
        }
    }
}
