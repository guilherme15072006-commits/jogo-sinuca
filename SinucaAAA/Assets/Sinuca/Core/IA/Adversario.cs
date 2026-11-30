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
        public static readonly NivelIA[] Todos = { Iniciante, Amador, Bom, Craque };
    }

    public struct Jogada
    {
        public int Visada;
        public int Cacapa;       // caçapa mirada (a bola 8 exige cantar)
        public Tacada Tacada;
        public V2 PosBranca;     // onde pôr a branca se estiver na mão
        public double Nota;
    }

    /// <summary>O que o adversário precisa saber de uma modalidade para escolher a tacada.</summary>
    public interface IRegrasIA
    {
        EspecMesa Mesa { get; }
        bool BrancaNaMao { get; }
        /// <summary>Lugares onde vale testar a branca quando ela está na mão.</summary>
        IEnumerable<V2> LugaresDaBranca(Simulador mesa);
        IEnumerable<int> Alvos(Simulador mesa);
        /// <summary>Nota da tacada simulada (alto = bom). Falta: bem negativo; perder a partida: muito negativo.</summary>
        double Nota(int alvo, int cacapa, RelatorioTacada rel, Simulador depois);
        /// <summary>Próximos alvos depois desta tacada (para premiar a posição da branca).</summary>
        IEnumerable<int> ProximosAlvos(int alvo, RelatorioTacada rel, Simulador depois);
    }

    /// <summary>
    /// Adversário: testa jogadas no simulador (bola fantasma para cada alvo e caçapa, várias forças e efeitos),
    /// dá nota pelas regras da modalidade e pela posição da branca, e executa a melhor com erro humano do nível.
    /// </summary>
    public sealed class Adversario
    {
        readonly NivelIA _nivel;
        readonly Random _rng;
        public Adversario(NivelIA nivel, int semente) { _nivel = nivel; _rng = new Random(semente); }

        public Jogada Escolher(Partida partida, Simulador mesa) => Escolher(new RegrasIASinuca(partida), mesa);

        public Jogada Escolher(IRegrasIA regras, Simulador mesa)
        {
            Jogada r = default;
            foreach (var _ in Pensar(regras, mesa, j => r = j)) { }
            return r;
        }

        public IEnumerable<int> Pensar(Partida partida, Simulador mesa, Action<Jogada> pronto) => Pensar(new RegrasIASinuca(partida), mesa, pronto);

        /// <summary>
        /// Pensa aos poucos: cada item do enumerador é uma tacada testada no simulador. No navegador (sem threads)
        /// o jogo avança alguns itens por quadro; no fim chama <paramref name="pronto"/> com a jogada escolhida.
        /// </summary>
        public IEnumerable<int> Pensar(IRegrasIA regras, Simulador mesa, Action<Jogada> pronto)
        {
            var espec = regras.Mesa;
            if (regras is RegrasIA8 r8 && r8.NaSaida)
            {
                // saída da bola 8: forte, no meio da bola da frente do triângulo
                var pb = r8.PosicaoDeSaida;
                var frente = Enumerable.Range(1, 15).Where(b => mesa.Bolas[b].NaMesa).OrderBy(b => (mesa.Bolas[b].Pos - espec.PontoDoPe).Len).First();
                var ang = (mesa.Bolas[frente].Pos - pb).Ang + Gauss() * _nivel.ErroAngulo * 0.5;
                pronto(new Jogada { Visada = frente, Cacapa = -1, PosBranca = pb, Tacada = new Tacada(ang, 7.0 * (1 + Gauss() * _nivel.ErroForca * 0.3), 0, -0.1) });
                yield break;
            }
            var lugares = regras.BrancaNaMao ? regras.LugaresDaBranca(mesa).ToList() : new List<V2> { mesa.Bolas[0].Pos };
            if (lugares.Count == 0) lugares.Add(mesa.Bolas[0].Pos);

            Jogada melhor = new Jogada { Nota = double.NegativeInfinity, Cacapa = -1 };
            var forcas = Enumerable.Range(0, Math.Max(2, _nivel.Variacoes / 2 + 1)).Select(i => 1.2 + i * 1.3).ToArray();
            var efeitos = _nivel.Variacoes >= 6 ? new[] { 0.0, 0.35, -0.35 } : _nivel.Variacoes >= 4 ? new[] { 0.0, -0.3 } : new[] { 0.0 };

            foreach (var pb in lugares)
            {
                var base0 = mesa.Clonar();
                if (regras.BrancaNaMao) base0.Colocar(0, pb);
                var alvos = regras.Alvos(base0).ToList();
                foreach (var v in alvos)
                    foreach (var cp in espec.Cacapas)
                    {
                        if (!Mira(base0, espec, v, cp, out double ang)) continue;
                        foreach (var f in forcas)
                            foreach (var e in efeitos)
                            {
                                var t = new Tacada(ang, f, 0, e);
                                var s = base0.Clonar();
                                s.Bater(t);
                                var rel = s.SimularAteParar();
                                double nota = regras.Nota(v, cp.Id, rel, s);
                                if (nota > -50) nota += Posicao(regras, v, rel, s) - t.Velocidade * 0.5;
                                if (nota > melhor.Nota) melhor = new Jogada { Visada = v, Cacapa = cp.Id, Tacada = t, PosBranca = pb, Nota = nota };
                                yield return 0;
                            }
                    }
            }

            if (double.IsNegativeInfinity(melhor.Nota) || melhor.Nota < -40)
            {
                // nenhuma caçapa boa: encosta de leve no primeiro alvo (tacada de segurança simples)
                var alvos = regras.Alvos(mesa).ToList();
                if (alvos.Count > 0)
                {
                    var pb = lugares[0];
                    int v = alvos.OrderBy(b => (mesa.Bolas[b].Pos - pb).Len).First();
                    var dir = mesa.Bolas[v].Pos - pb;
                    var seg = new Jogada { Visada = v, PosBranca = pb, Cacapa = -1, Tacada = new Tacada(dir.Ang, 1.6) };
                    if (double.IsNegativeInfinity(melhor.Nota)) melhor = seg;
                }
            }

            var tc = melhor.Tacada;
            tc.Angulo += Gauss() * _nivel.ErroAngulo;
            tc.Velocidade *= 1 + Gauss() * _nivel.ErroForca;
            melhor.Tacada = tc;
            pronto(melhor);
        }

        static double Posicao(IRegrasIA regras, int alvo, RelatorioTacada rel, Simulador s)
        {
            if (!s.Bolas[0].NaMesa) return 0;
            int opcoes = 0;
            foreach (var p in regras.ProximosAlvos(alvo, rel, s))
                foreach (var cp in regras.Mesa.Cacapas) if (Mira(s, regras.Mesa, p, cp, out _)) opcoes++;
            return Math.Min(opcoes, 6) * 4;
        }

        /// <summary>Ângulo da branca para mandar o alvo na caçapa (bola fantasma), se o caminho estiver livre.</summary>
        public static bool Mira(Simulador s, EspecMesa espec, int v, Cacapa cp, out double ang)
        {
            ang = 0;
            if (!s.Bolas[v].NaMesa || !s.Bolas[0].NaMesa) return false;
            var alvo = s.Bolas[v].Pos;
            var boca = cp.CentroBoca - cp.Fora * (espec.RaioBola * 0.3);
            var paraCacapa = (boca - alvo).Norm;
            if (paraCacapa.Dot(cp.Fora) < (cp.Tipo == TipoCacapa.Meio ? 0.55 : 0.35)) return false;
            // o caminho da bola até a caçapa também tem de estar livre
            for (int i = 1; i < s.Bolas.Length; i++)
            {
                if (i == v || !s.Bolas[i].NaMesa) continue;
                if (AnaliseSinuca.Contato(alvo, paraCacapa, s.Bolas[i].Pos, 2 * espec.RaioBola) < (boca - alvo).Len) return false;
            }
            var fantasma = alvo - paraCacapa * (2 * espec.RaioBola);
            var dir = fantasma - s.Bolas[0].Pos;
            if (dir.Len < 1e-6) return false;
            var corte = Math.Acos(Math.Max(-1, Math.Min(1, dir.Norm.Dot(paraCacapa))));
            if (corte > 1.35) return false;
            ang = dir.Ang;
            return AnaliseSinuca.Livre(s, espec, s.Bolas[0].Pos, dir.Norm, v);
        }

        double Gauss()
        {
            double u1 = 1.0 - _rng.NextDouble(), u2 = _rng.NextDouble();
            return Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
        }
    }

    /// <summary>Sinuca brasileira (CBBS) vista pelo adversário.</summary>
    public sealed class RegrasIASinuca : IRegrasIA
    {
        readonly Partida _p;
        public RegrasIASinuca(Partida p) { _p = p; }
        public EspecMesa Mesa => _p.Mesa;
        public bool BrancaNaMao => _p.BrancaNaMao;

        public IEnumerable<V2> LugaresDaBranca(Simulador mesa)
        {
            var e = _p.Mesa;
            for (int i = 0; i < 7; i++)
                yield return e.PrenderNoD(e.CentroD + V2.Angulo(Math.PI * (1 + i / 6.0)) * e.RaioD * 0.7);
            yield return e.CentroD + new V2(0, -e.RaioBola * 1.5);
        }

        public IEnumerable<int> Alvos(Simulador mesa) => _p.Visaveis();

        public double Nota(int v, int cacapa, RelatorioTacada rel, Simulador s)
        {
            bool castigo = _p.ComCastigo(v);
            var caiu = rel.Encacapadas;
            bool falta = rel.BrancaEncacapada || rel.PrimeiroContato != v || caiu.Count > 1 || (caiu.Count == 1 && caiu[0] != v)
                         || (castigo && !caiu.Contains(v));
            if (falta) return -70;
            if (caiu.Count == 0) return castigo ? -70 : -5;
            return Bolas.Valor(v) * 10;
        }

        public IEnumerable<int> ProximosAlvos(int v, RelatorioTacada rel, Simulador s)
        {
            if (_p.BolaDaVez != v) { yield return _p.BolaDaVez; yield break; }
            foreach (var b in _p.EmJogo) if (b != v) { yield return b; yield break; }
        }
    }

    /// <summary>Bola 8 (WPA) vista pelo adversário.</summary>
    public sealed class RegrasIA8 : IRegrasIA
    {
        readonly Partida8 _p;
        public RegrasIA8(Partida8 p) { _p = p; }
        public bool NaSaida => _p.Saida;
        public V2 PosicaoDeSaida => _p.PosicaoDeSaida;
        public EspecMesa Mesa => _p.Mesa;
        public bool BrancaNaMao => _p.BrancaNaMao;

        public IEnumerable<V2> LugaresDaBranca(Simulador mesa)
        {
            var e = _p.Mesa;
            if (_p.SoAtrasDaCabeceira)
            {
                for (int i = -2; i <= 2; i++) yield return new V2(i * e.Largura * 0.15, e.YLinhaCabeceira - e.RaioBola * 2);
                yield break;
            }
            // mesa toda: atrás de cada alvo, alinhado com cada caçapa (bola fácil)
            foreach (var v in _p.Alvos(mesa).Take(4))
                foreach (var cp in e.Cacapas)
                {
                    var dir = (cp.CentroBoca - mesa.Bolas[v].Pos).Norm;
                    var p = mesa.Bolas[v].Pos - dir * (e.RaioBola * 2 + 0.25);
                    if (e.DentroDoCampo(p)) yield return p;
                }
        }

        public IEnumerable<int> Alvos(Simulador mesa) => _p.Alvos(mesa);

        public double Nota(int v, int cacapa, RelatorioTacada rel, Simulador s)
        {
            var caiu = rel.Encacapadas.Where(b => b != 0).ToList();
            bool naOito = _p.NaOito(s) || (v == 8);
            Grupo meu = _p.Grupos[_p.Vez];
            bool falta = rel.BrancaEncacapada || rel.PrimeiroContato < 0
                         || (_p.Aberta ? rel.PrimeiroContato == 8 : (v == 8 ? rel.PrimeiroContato != 8 : !Partida8.DoGrupo(rel.PrimeiroContato, meu)))
                         || (caiu.Count == 0 && rel.TabelaDepoisDoContato.Count == 0);
            if (caiu.Contains(8))
                return v == 8 && !falta && s.Bolas[8].Cacapa == cacapa ? 1000 : -1000;
            if (falta) return -70;
            int meus = caiu.Count(b => _p.Aberta || Partida8.DoGrupo(b, meu));
            if (meus == 0) return -5;
            // prefere não encaçapar bolas do adversário de graça
            int deles = caiu.Count - meus;
            return 12 * meus - 3 * deles;
        }

        public IEnumerable<int> ProximosAlvos(int v, RelatorioTacada rel, Simulador s)
        {
            Grupo meu = _p.Aberta ? Partida8.GrupoDa(v) : _p.Grupos[_p.Vez];
            bool algum = false;
            for (int b = 1; b <= 15; b++)
                if (b != 8 && Partida8.DoGrupo(b, meu) && s.Bolas[b].NaMesa) { algum = true; yield return b; }
            if (!algum && s.Bolas[8].NaMesa) yield return 8;
        }
    }
}
