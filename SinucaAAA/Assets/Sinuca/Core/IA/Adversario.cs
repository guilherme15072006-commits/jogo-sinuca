using System;
using System.Collections.Generic;
using System.Linq;

namespace Sinuca.Core
{
    public sealed class NivelIA
    {
        public string Nome;
        public double ErroAngulo;     // desvio-padrão do erro de mira (rad)
        public double ErroForca;      // fração
        public int Variacoes;         // forças × efeitos testados por caçapa
        public static readonly NivelIA Iniciante = new NivelIA { Nome = "Iniciante", ErroAngulo = 0.012, ErroForca = 0.15, Variacoes = 2 };
        public static readonly NivelIA Amador = new NivelIA { Nome = "Amador", ErroAngulo = 0.006, ErroForca = 0.08, Variacoes = 4 };
        public static readonly NivelIA Bom = new NivelIA { Nome = "Bom", ErroAngulo = 0.0025, ErroForca = 0.04, Variacoes = 6 };
        public static readonly NivelIA Craque = new NivelIA { Nome = "Craque", ErroAngulo = 0.0008, ErroForca = 0.02, Variacoes = 9 };
    }

    public struct Jogada
    {
        public int Visada;
        public Tacada Tacada;
        public V2 PosBranca;     // onde pôr a branca se estiver na mão
        public double Nota;
    }

    /// <summary>
    /// Adversário: testa jogadas no simulador (bola fantasma para cada bola visável e caçapa, várias forças e efeitos),
    /// dá nota (pontos, falta, posição da branca para a próxima) e executa a melhor com erro humano do nível.
    /// </summary>
    public sealed class Adversario
    {
        readonly NivelIA _nivel;
        readonly Random _rng;
        public Adversario(NivelIA nivel, int semente) { _nivel = nivel; _rng = new Random(semente); }

        /// <summary>Pensa de uma vez (testes, threads).</summary>
        public Jogada Escolher(Partida partida, Simulador mesa)
        {
            Jogada r = default;
            foreach (var _ in Pensar(partida, mesa, j => r = j)) { }
            return r;
        }

        /// <summary>
        /// Pensa aos poucos: cada item do enumerador é uma tacada testada no simulador. No navegador (sem threads)
        /// o jogo avança alguns itens por quadro; no fim chama <paramref name="pronto"/> com a jogada escolhida.
        /// </summary>
        public IEnumerable<int> Pensar(Partida partida, Simulador mesa, Action<Jogada> pronto)
        {
            var espec = partida.Mesa;
            var candidatasBranca = new List<V2>();
            if (partida.BrancaNaMao)
            {
                for (int i = 0; i < 7; i++)
                {
                    double a = Math.PI * (1 + i / 6.0); // meia-lua do D (lado de baixo)
                    candidatasBranca.Add(espec.PrenderNoD(espec.CentroD + V2.Angulo(a) * espec.RaioD * 0.7));
                }
                candidatasBranca.Add(espec.CentroD + new V2(0, -espec.RaioBola * 1.5));
            }
            else candidatasBranca.Add(mesa.Bolas[0].Pos);

            Jogada melhor = new Jogada { Nota = double.NegativeInfinity };
            var visaveis = partida.Visaveis().ToList();
            var forcas = Enumerable.Range(0, Math.Max(2, _nivel.Variacoes / 2 + 1)).Select(i => 1.2 + i * 1.3).ToArray();
            var efeitos = _nivel.Variacoes >= 6 ? new[] { 0.0, 0.35, -0.35 } : _nivel.Variacoes >= 4 ? new[] { 0.0, -0.3 } : new[] { 0.0 };

            foreach (var pb in candidatasBranca)
            {
                var base0 = mesa.Clonar();
                if (partida.BrancaNaMao) base0.Colocar(0, pb);
                foreach (var v in visaveis)
                {
                    bool castigo = partida.ComCastigo(v);
                    foreach (var cp in espec.Cacapas)
                    {
                        if (!Mira(base0, espec, v, cp, out double ang)) continue;
                        foreach (var f in forcas)
                            foreach (var e in efeitos)
                            {
                                var t = new Tacada(ang, f, 0, e);
                                double nota = Avaliar(partida, base0, v, t, castigo);
                                if (nota > melhor.Nota) melhor = new Jogada { Visada = v, Tacada = t, PosBranca = pb, Nota = nota };
                                yield return 0;
                            }
                    }
                }
            }

            if (double.IsNegativeInfinity(melhor.Nota))
            {
                // nenhuma caçapa viável: joga na bola da vez para tocar (defesa simples)
                int v = partida.BolaDaVez;
                var pb = candidatasBranca[0];
                var dir = mesa.Bolas[v].Pos - pb;
                melhor = new Jogada { Visada = v, PosBranca = pb, Tacada = new Tacada(dir.Ang, 1.5) };
            }

            // erro humano
            var tc = melhor.Tacada;
            tc.Angulo += Gauss() * _nivel.ErroAngulo;
            tc.Velocidade *= 1 + Gauss() * _nivel.ErroForca;
            melhor.Tacada = tc;
            pronto(melhor);
        }

        /// <summary>Ângulo da branca para mandar a visada na caçapa (bola fantasma), se o caminho estiver livre.</summary>
        static bool Mira(Simulador s, EspecMesa espec, int v, Cacapa cp, out double ang)
        {
            ang = 0;
            var alvo = s.Bolas[v].Pos;
            var boca = cp.CentroBoca - cp.Fora * (espec.RaioBola * 0.3);
            var paraCacapa = (boca - alvo).Norm;
            // a bola tem de entrar de frente para a boca
            if (paraCacapa.Dot(cp.Fora) < (cp.Tipo == TipoCacapa.Meio ? 0.55 : 0.35)) return false;
            var fantasma = alvo - paraCacapa * (2 * espec.RaioBola);
            var dir = fantasma - s.Bolas[0].Pos;
            if (dir.Len < 1e-6) return false;
            var corte = Math.Acos(Math.Max(-1, Math.Min(1, dir.Norm.Dot(paraCacapa))));
            if (corte > 1.35) return false; // mais de ~77°
            ang = dir.Ang;
            return AnaliseSinuca.Livre(s, espec, s.Bolas[0].Pos, dir.Norm, v);
        }

        static double Avaliar(Partida partida, Simulador base0, int v, Tacada t, bool castigo)
        {
            var s = base0.Clonar();
            s.Bater(t);
            var rel = s.SimularAteParar();
            var caiu = rel.Encacapadas;
            bool falta = rel.BrancaEncacapada || rel.PrimeiroContato != v || caiu.Count > 1 || (caiu.Count == 1 && caiu[0] != v)
                         || (castigo && !caiu.Contains(v));
            if (falta) return -70;
            if (caiu.Count == 0) return castigo ? -70 : -5;
            double nota = Bolas.Valor(v) * 10;
            // posição: quantas jogadas a branca tem na próxima bola (a da vez, se esta foi convertida)
            int proxima = partida.BolaDaVez == v ? NovaDaVez(partida, v) : partida.BolaDaVez;
            if (proxima > 0 && s.Bolas[proxima].NaMesa)
            {
                int opcoes = 0;
                foreach (var cp in partida.Mesa.Cacapas) if (Mira(s, partida.Mesa, proxima, cp, out _)) opcoes++;
                nota += opcoes * 4;
            }
            nota -= t.Velocidade * 0.5; // prefere tacadas controladas
            return nota;
        }

        static int NovaDaVez(Partida p, int saindo)
        {
            foreach (var b in p.EmJogo) if (b != saindo) return b;
            return -1;
        }

        double Gauss()
        {
            double u1 = 1.0 - _rng.NextDouble(), u2 = _rng.NextDouble();
            return Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
        }
    }
}
