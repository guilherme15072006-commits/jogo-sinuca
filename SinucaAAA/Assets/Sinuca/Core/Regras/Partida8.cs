using System;
using System.Collections.Generic;
using System.Linq;

namespace Sinuca.Core
{
    public enum Grupo { Nenhum, Lisas, Listradas }

    public enum Falta8
    {
        Nenhuma,
        BrancaEncacapada,     // WPA 8.6 (scratch)
        NaoTocou,             // 8.6: nenhuma bola tocada
        BolaErrada,           // 8.6: primeiro contato fora do grupo (ou a 8 antes da hora)
        SemTabela,            // 8.6: nada caiu e nenhuma bola foi à tabela depois do contato
        SaidaIlegal,          // 2.4: saída sem bola encaçapada e sem 4 bolas na tabela
    }

    public sealed class Decisao8
    {
        public Falta8 Falta;
        public bool ContinuaJogando;
        public bool BrancaNaMao;
        public bool SoAtrasDaCabeceira;   // branca na mão só atrás da linha de cabeceira (falta na saída)
        public bool PodeArrumarDeNovo;    // saída ilegal: quem entra pode pedir o triângulo de novo
        public bool GrupoDefinido;
        public bool FimDePartida;
        public int Vencedor = -1;
        public readonly List<int> Encacapadas = new List<int>();
        public string Texto = "";
    }

    /// <summary>
    /// Bola 8 pelas regras mundiais (WPA), como um jogo de celular aplica:
    ///  • saída de trás da linha de cabeceira; saída válida = encaçapar ou levar 4 bolas à tabela;
    ///  • a 8 na saída volta para o ponto do pé (quem saiu continua, a menos que a branca caia);
    ///  • mesa aberta depois da saída; o grupo é de quem encaçapar primeiro numa tacada válida (a primeira bola que cai);
    ///  • falta = branca na caçapa, não tocar nada, tocar primeiro bola fora do grupo (ou a 8 antes da hora),
    ///    nenhuma bola na tabela depois do contato sem nada cair; a vez passa e a branca fica onde parou (só vai para
    ///    a mão, na mesa toda, quando cai na caçapa);
    ///  • a 8 tem caçapa cantada; cai com o grupo limpo, sem falta e na caçapa cantada = vitória; qualquer outro
    ///    jeito = derrota.
    /// </summary>
    public sealed class Partida8
    {
        public readonly EspecMesa Mesa;
        public int Vez { get; private set; }
        public readonly Grupo[] Grupos = new Grupo[2];
        public bool Saida { get; private set; } = true;
        public bool BrancaNaMao { get; private set; } = true;
        public bool SoAtrasDaCabeceira { get; private set; } = true;
        public Fase Fase { get; private set; } = Fase.EmJogo;
        public int Vencedor { get; private set; } = -1;
        public bool PodeArrumarDeNovo { get; private set; }
        public int QuemSaiu { get; private set; }
        public Decisao8 UltimaDecisao { get; private set; }
        public readonly int[] EncacapadasPor = new int[2];

        public Partida8(EspecMesa mesa, int quemSai) { Mesa = mesa; Vez = quemSai; QuemSaiu = quemSai; }

        /// <summary>Cópia independente do estado (para saber o resultado de uma tacada antes de ela rolar na tela).</summary>
        public Partida8 Clonar()
        {
            var c = new Partida8(Mesa, QuemSaiu)
            {
                Vez = Vez, Saida = Saida, BrancaNaMao = BrancaNaMao, SoAtrasDaCabeceira = SoAtrasDaCabeceira, Fase = Fase,
                Vencedor = Vencedor, PodeArrumarDeNovo = PodeArrumarDeNovo, UltimaDecisao = UltimaDecisao,
            };
            Array.Copy(Grupos, c.Grupos, 2);
            Array.Copy(EncacapadasPor, c.EncacapadasPor, 2);
            return c;
        }

        public bool Aberta => Grupos[0] == Grupo.Nenhum;
        public static Grupo GrupoDa(int bola) => bola >= 1 && bola <= 7 ? Grupo.Lisas : bola >= 9 && bola <= 15 ? Grupo.Listradas : Grupo.Nenhum;
        public static bool DoGrupo(int bola, Grupo g) => g != Grupo.Nenhum && GrupoDa(bola) == g;
        public int Adversario(int j) => 1 - j;

        public static readonly string[] NomeGrupo = { "mesa aberta", "lisas", "listradas" };

        public int Restantes(Simulador sim, Grupo g)
        {
            if (g == Grupo.Nenhum) return 7;
            int n = 0;
            for (int b = 1; b <= 15; b++) if (DoGrupo(b, g) && sim.Bolas[b].NaMesa) n++;
            return n;
        }

        /// <summary>O jogador da vez já limpou o grupo: agora é a 8 (com caçapa cantada).</summary>
        public bool NaOito(Simulador sim) => !Aberta && Restantes(sim, Grupos[Vez]) == 0;

        /// <summary>Bolas que o jogador da vez pode tocar primeiro.</summary>
        public IEnumerable<int> Alvos(Simulador sim)
        {
            if (Fase != Fase.EmJogo) yield break;
            if (Saida) { for (int b = 1; b <= 15; b++) if (sim.Bolas[b].NaMesa) yield return b; yield break; }
            if (NaOito(sim)) { if (sim.Bolas[8].NaMesa) yield return 8; yield break; }
            for (int b = 1; b <= 15; b++)
            {
                if (b == 8 || !sim.Bolas[b].NaMesa) continue;
                if (Aberta || DoGrupo(b, Grupos[Vez])) yield return b;
            }
        }

        // ------------------------------------------------------------------ triângulo
        /// <summary>
        /// Arruma as 15 bolas no triângulo com a da frente no ponto do pé: a 8 no meio da terceira fileira, uma lisa e
        /// uma listrada nos cantos de trás (WPA 3.3), o resto sorteado. A branca vai para trás da linha de cabeceira.
        /// </summary>
        public void ArrumarTriangulo(Simulador sim, int semente)
        {
            for (int i = 0; i < sim.Bolas.Length; i++) sim.Retirar(i);
            var rng = new Random(semente);
            double R = Mesa.RaioBola, d = 2 * R + 0.0002;
            double dy = d * Math.Sqrt(3) / 2;
            var lisas = Enumerable.Range(1, 7).OrderBy(_ => rng.Next()).ToList();
            var listradas = Enumerable.Range(9, 7).OrderBy(_ => rng.Next()).ToList();
            bool lisaNaEsquerda = rng.Next(2) == 0;
            int cantoE = lisaNaEsquerda ? lisas[0] : listradas[0];
            int cantoD = lisaNaEsquerda ? listradas[0] : lisas[0];
            lisas.RemoveAt(0); listradas.RemoveAt(0);
            var resto = lisas.Concat(listradas).OrderBy(_ => rng.Next()).ToList();
            int r = 0;
            var p0 = Mesa.PontoDoPe;
            for (int fila = 0; fila < 5; fila++)
                for (int k = 0; k <= fila; k++)
                {
                    int bola;
                    if (fila == 2 && k == 1) bola = 8;
                    else if (fila == 4 && k == 0) bola = cantoE;
                    else if (fila == 4 && k == 4) bola = cantoD;
                    else bola = resto[r++];
                    sim.Colocar(bola, new V2((k - fila / 2.0) * d, p0.Y + fila * dy));
                }
            sim.Colocar(0, PosicaoDeSaida);
            Saida = true; BrancaNaMao = true; SoAtrasDaCabeceira = true; PodeArrumarDeNovo = false;
        }

        public V2 PosicaoDeSaida => new V2(Mesa.Largura * 0.12, Mesa.YLinhaCabeceira - Mesa.RaioBola * 2);

        /// <summary>Branca na mão: na mesa toda, ou só atrás da linha de cabeceira. Retorna a posição aceita.</summary>
        public V2 PosicionarBranca(Simulador sim, V2 desejado)
        {
            if (!BrancaNaMao) throw new InvalidOperationException("a branca não está na mão");
            double R = Mesa.RaioBola;
            var p = new V2(Math.Max(-Mesa.MeioW + R, Math.Min(Mesa.MeioW - R, desejado.X)),
                           Math.Max(-Mesa.MeioL + R, Math.Min(Mesa.MeioL - R, desejado.Y)));
            if (SoAtrasDaCabeceira && p.Y > Mesa.YLinhaCabeceira) p = new V2(p.X, Mesa.YLinhaCabeceira);
            for (int i = 1; i < sim.Bolas.Length; i++)
                if (sim.Bolas[i].NaMesa && (sim.Bolas[i].Pos - p).Len < 2 * R) return sim.Bolas[0].Pos;
            sim.Colocar(0, p);
            return p;
        }

        public void Aceitar() { PodeArrumarDeNovo = false; }

        /// <summary>Quem recebeu uma saída ilegal pede o triângulo de novo e sai (WPA 2.4).</summary>
        public void ArrumarDeNovo(Simulador sim, int semente)
        {
            if (!PodeArrumarDeNovo) throw new InvalidOperationException("não pode");
            QuemSaiu = Vez;
            ArrumarTriangulo(sim, semente);
        }

        public void Desistir(int jogador) { Fase = Fase.Encerrada; Vencedor = Adversario(jogador); }

        // ------------------------------------------------------------------ árbitro
        /// <param name="cacapaCantada">caçapa cantada para a 8 (id da caçapa), ou −1.</param>
        public Decisao8 Julgar(RelatorioTacada rel, Simulador sim, int cacapaCantada = -1)
        {
            if (Fase != Fase.EmJogo) throw new InvalidOperationException("partida encerrada");
            var d = new Decisao8();
            int jogador = Vez, adv = Adversario(Vez);
            var caiu = rel.Encacapadas.Where(b => b != 0).ToList();
            d.Encacapadas.AddRange(caiu);
            bool branca = rel.BrancaEncacapada;
            bool caiu8 = caiu.Contains(8);
            EncacapadasPor[jogador] += caiu.Count(b => b != 8);

            if (Saida)
            {
                Saida = false;
                bool valida = caiu.Count > 0 || rel.BolasQueTocaramTabela.Count >= 4;
                if (caiu8)
                {
                    // 8 na saída: volta ao ponto do pé (WPA 3.6, opção de recolocar)
                    RecolocarOito(sim);
                    d.Texto = "A 8 caiu na saída e voltou ao ponto do pé.";
                }
                if (branca)
                {
                    d.Falta = Falta8.BrancaEncacapada;
                    PassarComBranca(d, sim, atrasDaCabeceira: true);
                    d.Texto += " Branca na caçapa na saída: branca na mão atrás da linha.";
                }
                else if (!valida)
                {
                    d.Falta = Falta8.SaidaIlegal;
                    Vez = adv;
                    BrancaNaMao = false; SoAtrasDaCabeceira = false;
                    PodeArrumarDeNovo = true; d.PodeArrumarDeNovo = true;
                    d.Texto += " Saída ilegal (menos de 4 bolas na tabela): o adversário joga assim ou arruma de novo.";
                }
                else if (caiu.Count(b => b != 8) > 0 || caiu8)
                {
                    d.ContinuaJogando = true;
                    BrancaNaMao = false; SoAtrasDaCabeceira = false;
                    d.Texto += " Boa saída: continua (a mesa segue aberta).";
                }
                else
                {
                    Vez = adv;
                    BrancaNaMao = false; SoAtrasDaCabeceira = false;
                    d.Texto += " Saída válida. Vez do adversário.";
                }
                d.Texto = d.Texto.Trim();
                UltimaDecisao = d;
                return d;
            }

            Grupo meu = Grupos[jogador];
            // o grupo estava limpo ANTES da tacada? (as bolas do grupo que caíram agora contam como ainda na mesa)
            int restantesAntes = meu == Grupo.Nenhum ? 7 : Restantes(sim, meu) + caiu.Count(b => DoGrupo(b, meu));
            bool naOitoAntes = meu != Grupo.Nenhum && restantesAntes == 0;
            int primeiro = rel.PrimeiroContato;

            if (branca) d.Falta = Falta8.BrancaEncacapada;
            else if (primeiro < 0) d.Falta = Falta8.NaoTocou;
            else if (Aberta ? primeiro == 8 : naOitoAntes ? primeiro != 8 : !DoGrupo(primeiro, meu)) d.Falta = Falta8.BolaErrada;
            else if (caiu.Count == 0 && rel.TabelaDepoisDoContato.Count == 0) d.Falta = Falta8.SemTabela;

            if (caiu8)
            {
                int cacapa = sim.Bolas[8].Cacapa;
                bool ganhou = naOitoAntes && d.Falta == Falta8.Nenhuma && (cacapaCantada < 0 || cacapa == cacapaCantada);
                Fase = Fase.Encerrada;
                Vencedor = ganhou ? jogador : adv;
                d.FimDePartida = true; d.Vencedor = Vencedor;
                d.Texto = ganhou ? "Encaçapou a 8! Fim de partida."
                        : !naOitoAntes ? "A 8 caiu antes da hora: derrota."
                        : d.Falta != Falta8.Nenhuma ? "A 8 caiu com falta: derrota."
                        : "A 8 caiu na caçapa errada: derrota.";
                UltimaDecisao = d;
                return d;
            }

            if (d.Falta != Falta8.Nenhuma)
            {
                // a branca fica exatamente onde parou; só vai para a mão quando cai na caçapa
                if (branca) PassarComBranca(d, sim, atrasDaCabeceira: false);
                else { Vez = adv; BrancaNaMao = false; SoAtrasDaCabeceira = false; }
                d.Texto = branca ? "Falta: branca na caçapa. Branca na mão para o adversário."
                                 : $"Falta: {TextoFalta(d.Falta)}. Vez do adversário.";
                UltimaDecisao = d;
                return d;
            }

            BrancaNaMao = false; SoAtrasDaCabeceira = false;
            if (Aberta && caiu.Count > 0)
            {
                var g = GrupoDa(caiu[0]);
                Grupos[jogador] = g;
                Grupos[adv] = g == Grupo.Lisas ? Grupo.Listradas : Grupo.Lisas;
                d.GrupoDefinido = true;
                d.ContinuaJogando = true;
                d.Texto = $"Você ficou com as {NomeGrupo[(int)g]}.";
            }
            else if (caiu.Any(b => DoGrupo(b, Grupos[jogador])))
            {
                d.ContinuaJogando = true;
                d.Texto = Restantes(sim, Grupos[jogador]) == 0 ? "Grupo limpo! Agora a 8: cante a caçapa." : "Encaçapou. Continua.";
            }
            else
            {
                Vez = adv;
                d.Texto = "Não encaçapou. Vez do adversário.";
            }
            UltimaDecisao = d;
            return d;
        }

        void PassarComBranca(Decisao8 d, Simulador sim, bool atrasDaCabeceira)
        {
            Vez = Adversario(Vez);
            BrancaNaMao = true; SoAtrasDaCabeceira = atrasDaCabeceira;
            d.BrancaNaMao = true; d.SoAtrasDaCabeceira = atrasDaCabeceira;
            // a branca reaparece num lugar livre (o jogador arrasta para onde quiser)
            var p = atrasDaCabeceira ? PosicaoDeSaida : (sim.Bolas[0].NaMesa ? sim.Bolas[0].Pos : PosicaoDeSaida);
            sim.Colocar(0, LugarLivre(sim, p));
        }

        void RecolocarOito(Simulador sim)
        {
            sim.Colocar(8, LugarLivre(sim, Mesa.PontoDoPe, 8));
        }

        /// <summary>Ponto livre mais perto de p, andando pela linha longitudinal (como a recolocação no ponto do pé).</summary>
        V2 LugarLivre(Simulador sim, V2 p, int ignorar = 0)
        {
            double R = Mesa.RaioBola, passo = R * 0.5;
            for (int k = 0; k < 400; k++)
            {
                double off = (k == 0 ? 0 : (k / 2 + 1) * passo * (k % 2 == 0 ? 1 : -1));
                var q = new V2(p.X, p.Y + off);
                if (!Mesa.DentroDoCampo(q)) continue;
                bool livre = true;
                for (int i = 0; i < sim.Bolas.Length; i++)
                    if (i != ignorar && sim.Bolas[i].NaMesa && (sim.Bolas[i].Pos - q).Len < 2 * R) { livre = false; break; }
                if (livre) return q;
            }
            return p;
        }

        public static string TextoFalta(Falta8 f) => f switch
        {
            Falta8.BrancaEncacapada => "branca na caçapa",
            Falta8.NaoTocou => "não tocou nenhuma bola",
            Falta8.BolaErrada => "tocou primeiro a bola errada",
            Falta8.SemTabela => "nenhuma bola foi à tabela",
            Falta8.SaidaIlegal => "saída ilegal",
            _ => "",
        };
    }
}
