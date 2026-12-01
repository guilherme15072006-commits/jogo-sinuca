using System;
using System.Collections.Generic;
using System.Linq;

namespace Sinuca.Core
{
    public static class Bolas
    {
        public const int Branca = 0;
        public static readonly string[] Nome = { "branca", "vermelha", "amarela", "verde", "marrom", "azul", "rosa", "preta" };
        public static int Valor(int id) => id; // a bola 1 vale 1 ... a 7 vale 7
    }

    /// <summary>Em que ponto da tacada contínua o jogador está (Art. 1º, 6 a 8).</summary>
    public enum Etapa
    {
        /// <summary>Saída da partida: visa a bola 1 (ou a 7 na complementar). Art. 2º.</summary>
        Saida,
        /// <summary>Pode jogar a bola da vez (livre) ou uma colorida com castigo.</summary>
        DaVezOuCastigo,
        /// <summary>Encaçapou colorida com castigo: agora é obrigatória a bola da vez.</summary>
        SoDaVez,
        /// <summary>Encaçapou a bola da vez: pode jogar uma colorida livre (no ataque).</summary>
        ColoridaLivre,
    }

    public enum Fase { EmJogo, Encerrada }

    public enum Falta
    {
        Nenhuma,
        BrancaEncacapada,        // Art. 8º, 1a
        NaoTocouBolaVisada,      // 1p
        TocouBolaErrada,         // 1g / 1p
        EncacapouBolaNaoVisada,  // 1l / 1n
        DuasOuMaisBolas,         // 1m
        CastigoNaoConvertido,    // 1o
        BrancaForaDoD,           // 1k
    }

    /// <summary>Decisão do árbitro sobre uma tacada.</summary>
    public sealed class Decisao
    {
        public Falta Falta;
        public int PontosJogador;     // creditados a quem bateu
        public int PontosAdversario;  // creditados ao adversário (falta)
        public bool ContinuaJogando;
        public bool RepeteSaida;
        public bool BrancaNaMao;      // a próxima tacada é com a branca no D
        public bool PodeRecusar;      // quem recebe a vez pode passá-la (Art. 4º)
        public bool PodeEncerrar;     // quem está na frente já atingiu a vantagem e pode parar (Art. 9º, 3)
        public readonly List<int> Recolocadas = new List<int>();
        public string Texto = "";
    }

    /// <summary>
    /// Estado e regras de uma partida de sinuca (CBBS 2012). Não sabe nada de física: recebe a bola visada e o
    /// relatório da simulação, e devolve a decisão. Também cuida da recolocação das bolas (Art. 6º).
    /// </summary>
    public sealed class Partida
    {
        public readonly EspecMesa Mesa;
        public readonly int[] Placar = new int[2];
        public int Vez { get; private set; }          // 0 ou 1
        public int QuemSaiu { get; private set; }
        public Etapa Etapa { get; private set; } = Etapa.Saida;
        public Fase Fase { get; private set; } = Fase.EmJogo;
        public bool BrancaNaMao { get; private set; } = true;
        public bool Complementar { get; private set; }
        public int Vencedor { get; private set; } = -1;
        public bool RecusaDisponivel { get; private set; }
        public bool EncerramentoDisponivel { get; private set; }
        public int TacadaContinua { get; private set; }  // pontos da vez atual
        public Decisao UltimaDecisao { get; private set; }

        /// <summary>Bolas 1..7 que ainda estão no jogo (as da vez encaçapadas sem falta saem daqui).</summary>
        public readonly SortedSet<int> EmJogo = new SortedSet<int>();

        public Partida(EspecMesa mesa, int quemSai)
        {
            Mesa = mesa;
            Vez = quemSai; QuemSaiu = quemSai;
            for (int v = 1; v <= 7; v++) EmJogo.Add(v);
        }

        /// <summary>Cópia independente do estado (para saber o resultado de uma tacada antes de ela rolar na tela).</summary>
        public Partida Clonar()
        {
            var c = new Partida(Mesa, QuemSaiu)
            {
                Vez = Vez, Etapa = Etapa, Fase = Fase, BrancaNaMao = BrancaNaMao, Complementar = Complementar,
                Vencedor = Vencedor, RecusaDisponivel = RecusaDisponivel, EncerramentoDisponivel = EncerramentoDisponivel,
                TacadaContinua = TacadaContinua, UltimaDecisao = UltimaDecisao,
            };
            Array.Copy(Placar, c.Placar, 2);
            c.EmJogo.Clear();
            c.EmJogo.UnionWith(EmJogo);
            return c;
        }

        /// <summary>Bola da vez = a de menor valor em jogo (Art. 1º, 3).</summary>
        public int BolaDaVez => EmJogo.Count > 0 ? EmJogo.Min : -1;

        public int Adversario(int j) => 1 - j;

        /// <summary>Onde a branca aparece "na mão": no D, à direita da marrom, com a vermelha à vista.</summary>
        public V2 PosicaoInicialBranca => new V2(Mesa.RaioD * 0.5, Mesa.YLinhaFundo - Mesa.RaioD * 0.3);

        /// <summary>Monta a mesa para a saída (Art. 2º, 1). A branca fica no centro do D até o jogador mover.</summary>
        public void ArrumarSaida(Simulador sim)
        {
            for (int i = 0; i < sim.Bolas.Length; i++) sim.Retirar(i);
            foreach (var v in EmJogo) sim.Colocar(v, Mesa.Marca(v));
            sim.Colocar(Bolas.Branca, PosicaoInicialBranca);
            BrancaNaMao = true;
            Etapa = Etapa.Saida;
        }

        /// <summary>Bolas que o jogador pode visar agora.</summary>
        public IEnumerable<int> Visaveis()
        {
            if (Fase != Fase.EmJogo) yield break;
            switch (Etapa)
            {
                case Etapa.Saida:
                case Etapa.SoDaVez:
                    yield return BolaDaVez; break;
                default:
                    foreach (var v in EmJogo) yield return v; break;
            }
        }

        /// <summary>A bola visada estaria "com castigo" (falta se não entrar)?</summary>
        public bool ComCastigo(int visada) => Etapa == Etapa.DaVezOuCastigo && visada != BolaDaVez;

        public bool PodeVisar(int visada) => Visaveis().Contains(visada);

        /// <summary>
        /// Julga a tacada e aplica o resultado na partida e na mesa (recoloca bolas, tira a da vez convertida).
        /// </summary>
        public Decisao Julgar(int visada, RelatorioTacada rel, Simulador sim, bool brancaSaiuDoD = false)
        {
            if (Fase != Fase.EmJogo) throw new InvalidOperationException("partida encerrada");
            if (!PodeVisar(visada)) throw new ArgumentException($"não pode visar a bola {visada} agora ({Etapa})");

            var d = new Decisao();
            int jogador = Vez, adv = Adversario(Vez);
            bool castigo = ComCastigo(visada);
            bool eraDaVez = visada == BolaDaVez;
            var caiu = rel.Encacapadas.Where(b => b != Bolas.Branca).ToList();

            // ---- faltas (Art. 8º). Penas da mesma ação não somam: vale uma de 7 (Art. 7º, 3).
            if (brancaSaiuDoD) d.Falta = Falta.BrancaForaDoD;
            else if (rel.BrancaEncacapada) d.Falta = Falta.BrancaEncacapada;
            else if (rel.PrimeiroContato < 0) d.Falta = Falta.NaoTocouBolaVisada;
            else if (rel.PrimeiroContato != visada) d.Falta = Falta.TocouBolaErrada;
            else if (caiu.Count > 1) d.Falta = Falta.DuasOuMaisBolas;
            else if (caiu.Count == 1 && caiu[0] != visada) d.Falta = Falta.EncacapouBolaNaoVisada;
            else if (castigo && !caiu.Contains(visada)) d.Falta = Falta.CastigoNaoConvertido;

            bool converteu = d.Falta == Falta.Nenhuma && caiu.Count == 1 && caiu[0] == visada;

            if (Etapa == Etapa.Saida)
            {
                // Art. 2º, 3: a saída se repete sem penalidade se a bola visada entrar ou houver falta.
                // Art. 3º, 3: a sinuca vinda da saída não é lícita: também repete.
                bool deixouSinuca = d.Falta == Falta.Nenhuma && !caiu.Any() &&
                                    AnaliseSinuca.Avaliar(sim, Mesa, BolaDaVez) == TipoSinuca.Total;
                if (d.Falta != Falta.Nenhuma || caiu.Count > 0 || deixouSinuca)
                {
                    d.RepeteSaida = true;
                    d.Falta = Falta.Nenhuma;
                    d.Texto = deixouSinuca ? "Saída deixou sinuca: repete sem penalidade."
                                           : "Saída repetida sem penalidade.";
                    UltimaDecisao = d;
                    ArrumarSaida(sim);
                    return d;
                }
                d.Texto = "Saída válida. Vez do adversário.";
                PassarVez(d, podeRecusar: false);
                Etapa = Etapa.DaVezOuCastigo;
                BrancaNaMao = false;   // depois da saída a branca fica onde parou
                UltimaDecisao = d;
                ChecarFim(d, jogadorQueBateu: jogador, acabouVez: true);
                return d;
            }

            if (d.Falta != Falta.Nenhuma)
            {
                d.PontosAdversario = 7;
                Placar[adv] += 7;
                // todas as encaçapadas voltam, inclusive a da vez (Art. 1º, 9)
                d.Recolocadas.AddRange(caiu);
                Recolocar(sim, caiu);
                if (rel.BrancaEncacapada || brancaSaiuDoD) { d.BrancaNaMao = true; }
                d.Texto = $"Falta ({TextoFalta(d.Falta)}): 7 pontos para o adversário.";
                PassarVez(d, podeRecusar: true);
                BrancaNaMao = d.BrancaNaMao;
                if (BrancaNaMao) ColocarBrancaNaMao(sim);
                UltimaDecisao = d;
                ChecarFim(d, jogadorQueBateu: jogador, acabouVez: true);
                return d;
            }

            if (converteu)
            {
                int pts = Bolas.Valor(visada);
                d.PontosJogador = pts;
                Placar[jogador] += pts;
                TacadaContinua += pts;
                d.ContinuaJogando = true;
                if (eraDaVez && Etapa != Etapa.ColoridaLivre)
                {
                    // a bola da vez convertida sai de vez (Art. 1º, 9)
                    EmJogo.Remove(visada);
                    Etapa = Etapa.ColoridaLivre;
                    d.Texto = $"{Cap(Bolas.Nome[visada])} da vez: +{pts}.";
                }
                else
                {
                    // colorida: volta à marca (Art. 1º, 9 e 10)
                    d.Recolocadas.Add(visada);
                    Recolocar(sim, new List<int> { visada });
                    if (Etapa == Etapa.ColoridaLivre) { Etapa = Etapa.DaVezOuCastigo; d.Texto = $"Colorida livre ({Bolas.Nome[visada]}): +{pts}."; }
                    else { Etapa = Etapa.SoDaVez; d.Texto = $"Colorida com castigo ({Bolas.Nome[visada]}): +{pts}. Agora a da vez."; }
                }
                BrancaNaMao = false;
                UltimaDecisao = d;
                ChecarFim(d, jogadorQueBateu: jogador, acabouVez: false);
                return d;
            }

            // errou sem falta: bola livre, só perde a vez. Recusa se jogou colorida sem encaçapar (Art. 4º, 1b).
            bool jogouColorida = !eraDaVez || Etapa == Etapa.ColoridaLivre;
            d.Texto = "Não converteu. Vez do adversário.";
            PassarVez(d, podeRecusar: jogouColorida);
            BrancaNaMao = false;
            UltimaDecisao = d;
            ChecarFim(d, jogadorQueBateu: jogador, acabouVez: true);
            return d;
        }

        void PassarVez(Decisao d, bool podeRecusar)
        {
            Vez = Adversario(Vez);
            TacadaContinua = 0;
            if (Etapa != Etapa.Saida) Etapa = Etapa.DaVezOuCastigo;
            d.ContinuaJogando = false;
            d.PodeRecusar = podeRecusar;
            RecusaDisponivel = podeRecusar;
        }

        /// <summary>Quem recebeu a vez a passa de volta (Art. 4º e 7º, 2a-III). O outro não pode recusar.</summary>
        public void Recusar()
        {
            if (!RecusaDisponivel) throw new InvalidOperationException("recusa não disponível");
            RecusaDisponivel = false;
            Vez = Adversario(Vez);
            Etapa = Etapa.DaVezOuCastigo;
            TacadaContinua = 0;
        }

        /// <summary>O jogador da vez começou a jogar: a recusa deixa de valer.</summary>
        public void Aceitar() => RecusaDisponivel = false;

        /// <summary>Jogador na frente, com a vantagem atingida, decide parar (Art. 9º, 3a).</summary>
        public void Encerrar()
        {
            if (!EncerramentoDisponivel) throw new InvalidOperationException("não pode encerrar");
            Terminar(Placar[0] > Placar[1] ? 0 : 1);
        }

        public void Desistir(int jogador) => Terminar(Adversario(jogador));

        void Terminar(int vencedor)
        {
            Fase = Fase.Encerrada; Vencedor = vencedor; EncerramentoDisponivel = false; RecusaDisponivel = false;
        }

        /// <summary>Art. 9º: preta convertida, rosa convertida com mais de 7, ou diferença impossível de tirar.</summary>
        void ChecarFim(Decisao d, int jogadorQueBateu, bool acabouVez)
        {
            EncerramentoDisponivel = false;
            int dif = Math.Abs(Placar[0] - Placar[1]);
            int lider = Placar[0] > Placar[1] ? 0 : Placar[1] > Placar[0] ? 1 : -1;

            if (EmJogo.Count == 0)
            {
                if (lider >= 0) { Terminar(lider); d.Texto += " Fim da partida."; }
                else IniciarComplementar(d);
                return;
            }
            // rosa convertida de vez (só resta a preta) com diferença acima de 7
            int daVez = BolaDaVez;
            int limite = daVez == 5 ? 46 : daVez == 6 ? 27 : daVez == 7 ? 7 : int.MaxValue;
            if (lider < 0 || dif <= limite) return;

            if (lider == jogadorQueBateu && !acabouVez)
            {
                // quem está na frente atingiu a vantagem na própria vez: pode parar ou seguir (Art. 9º, 3)
                EncerramentoDisponivel = true;
                d.PodeEncerrar = true;
                d.Texto += " Vantagem decisiva: pode encerrar.";
            }
            else
            {
                Terminar(lider);
                d.Texto += " Fim da partida (diferença impossível de tirar).";
            }
        }

        void IniciarComplementar(Decisao d)
        {
            // Art. 9º, 4: só a preta na marca, branca na mão, sorteio de saída (a cena sorteia e chama DefinirSaida).
            Complementar = true;
            EmJogo.Clear(); EmJogo.Add(7);
            Etapa = Etapa.Saida;
            BrancaNaMao = true;
            d.Texto += " Empate: partida complementar só com a preta.";
        }

        /// <summary>Quem sai (sorteio no começo ou na complementar).</summary>
        public void DefinirSaida(int jogador) { Vez = jogador; QuemSaiu = jogador; }

        void ColocarBrancaNaMao(Simulador sim)
        {
            sim.Colocar(Bolas.Branca, AcharLugarLivre(sim, PosicaoInicialBranca, Bolas.Branca));
        }

        /// <summary>Posiciona a branca na mão (limitada ao D). Retorna a posição aceita.</summary>
        public V2 PosicionarBrancaNaMao(Simulador sim, V2 desejado)
        {
            if (!BrancaNaMao) throw new InvalidOperationException("a branca não está na mão");
            var p = Mesa.PrenderNoD(desejado);
            if (Ocupado(sim, p, Bolas.Branca)) return sim.Bolas[0].Pos;
            sim.Colocar(Bolas.Branca, p);
            return p;
        }

        // ---------------------------------------------------------------- Art. 6º: volta das bolas
        void Recolocar(Simulador sim, List<int> bolas)
        {
            foreach (var v in bolas.OrderByDescending(x => x)) // a de maior valor tem preferência
            {
                if (!EmJogo.Contains(v)) EmJogo.Add(v);
                sim.Colocar(v, AcharMarca(sim, v));
            }
        }

        V2 AcharMarca(Simulador sim, int v)
        {
            if (!Ocupado(sim, Mesa.Marca(v), v)) return Mesa.Marca(v);
            for (int maior = v + 1; maior <= 7; maior++)
                if (!Ocupado(sim, Mesa.Marca(maior), v)) return Mesa.Marca(maior);
            if (!Ocupado(sim, Mesa.PontoNeutro, v)) return Mesa.PontoNeutro;
            return AcharLugarLivre(sim, Mesa.PontoNeutro, v);
        }

        V2 AcharLugarLivre(Simulador sim, V2 inicio, int id)
        {
            // procura na linha longitudinal, alternando para cima e para baixo do ponto
            double passo = Mesa.RaioBola * 0.5;
            for (int k = 0; k < 400; k++)
            {
                double off = (k / 2 + 1) * passo * (k % 2 == 0 ? 1 : -1);
                var p = new V2(inicio.X, inicio.Y + (k == 0 ? 0 : off));
                if (Mesa.DentroDoCampo(p) && !Ocupado(sim, p, id)) return p;
            }
            return inicio;
        }

        bool Ocupado(Simulador sim, V2 p, int ignorar)
        {
            double D = 2 * Mesa.RaioBola;
            foreach (var b in sim.Bolas)
                if (b.NaMesa && b.Id != ignorar && (b.Pos - p).Len < D) return true;
            return false;
        }

        static string Cap(string s) => char.ToUpperInvariant(s[0]) + s.Substring(1);

        public static string TextoFalta(Falta f)
        {
            switch (f)
            {
                case Falta.BrancaEncacapada: return "branca encaçapada";
                case Falta.NaoTocouBolaVisada: return "não tocou a bola visada";
                case Falta.TocouBolaErrada: return "tocou primeiro outra bola";
                case Falta.EncacapouBolaNaoVisada: return "encaçapou bola não visada";
                case Falta.DuasOuMaisBolas: return "duas bolas na mesma tacada";
                case Falta.CastigoNaoConvertido: return "colorida com castigo não convertida";
                case Falta.BrancaForaDoD: return "branca fora do D";
                default: return "";
            }
        }
    }
}
