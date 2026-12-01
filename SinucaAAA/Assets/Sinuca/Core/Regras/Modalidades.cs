using System;
using System.Collections.Generic;
using System.Linq;

namespace Sinuca.Core
{
    /// <summary>Sorteio determinístico e clonável (xorshift64*): os dois aparelhos sorteiam igual a partir da mesma semente.</summary>
    public sealed class Aleatorio
    {
        ulong _s;
        public Aleatorio(int semente) { _s = (ulong)(uint)semente * 0x9E3779B97F4A7C15UL ^ 0xD1B54A32D192ED03UL; if (_s == 0) _s = 1; }
        Aleatorio(ulong s) { _s = s; }
        public Aleatorio Clonar() => new Aleatorio(_s);

        public ulong ProximoBruto()
        {
            _s ^= _s >> 12; _s ^= _s << 25; _s ^= _s >> 27;
            return _s * 0x2545F4914F6CDD1DUL;
        }

        /// <summary>Inteiro em [0, n).</summary>
        public int Proximo(int n) => n <= 1 ? 0 : (int)(ProximoBruto() % (ulong)n);
        /// <summary>Inteiro em [1, int.MaxValue) para servir de semente.</summary>
        public int Semente() => 1 + (int)(ProximoBruto() % (ulong)(int.MaxValue - 1));
    }

    /// <summary>Resultado de uma tacada, já traduzido para a tela.</summary>
    public sealed class ResultadoTacada
    {
        public string Texto = "";
        public bool Falta, FimDePartida, PodeRecusar, PodeArrumarDeNovo;
        public int Vencedor = -1;
        public int EncacapadasDoJogador;
        /// <summary>Quem bateu.</summary>
        public int Jogador;
        /// <summary>Bolas que caíram (sem a branca), na ordem.</summary>
        public readonly List<int> Encacapadas = new List<int>();
        /// <summary>Bolas que contaram para quem bateu (do grupo na bola 8; convertidas sem falta na sinuca).</summary>
        public readonly List<int> Pontuadas = new List<int>();
    }

    /// <summary>
    /// Uma modalidade (bola 8 ou sinuca brasileira) do jeito que a tela e a rede precisam: estado, regras e textos.
    /// Tudo determinístico: mesma semente e mesmas ações ⇒ mesmo estado em qualquer aparelho.
    /// </summary>
    public interface IModalidade
    {
        string Nome { get; }
        /// <summary>"bola8" ou "sinuca" (o nome no servidor).</summary>
        string Codigo { get; }
        EspecMesa Mesa { get; }
        int NumBolas { get; }
        int Vez { get; }
        bool BrancaNaMao { get; }
        bool Encerrada { get; }
        int Vencedor { get; }
        void Iniciar(Simulador sim, int quemSai, int semente);
        V2 PosicionarBranca(Simulador sim, V2 p);
        void Aceitar();
        /// <summary>Bolas que o jogador da vez pode (ou deve) tocar primeiro: a linha fica vermelha fora delas.</summary>
        IEnumerable<int> Alvos(Simulador sim);
        /// <summary>Sinuca: a bola visada (cantada). Bola 8: −1 (só a 8 tem caçapa cantada).</summary>
        int VisadaPadrao(Simulador sim);
        bool PodeVisar(int bola);
        bool PrecisaCantarCacapa(Simulador sim);
        ResultadoTacada Julgar(RelatorioTacada rel, Simulador sim, int visada, int cacapaCantada);
        void Recusar();
        void ArrumarDeNovo(Simulador sim, int semente);
        bool PodeEncerrar { get; }
        void Encerrar();
        void Desistir(int jogador);
        IRegrasIA RegrasIA();
        bool Listrada(int i);
        /// <summary>Placar do lado de cada jogador (pontos na sinuca; grupo e bolas restantes na bola 8).</summary>
        string Placar(int jogador, Simulador sim);
        /// <summary>Bolinhas do grupo de cada jogador no placar (bola 8); vazio enquanto a mesa está aberta.</summary>
        IEnumerable<int> BolasDoPlacar(int jogador, Simulador sim);
        string Situacao(Simulador sim);
        /// <summary>Cópia independente (o simulador é clonado à parte).</summary>
        IModalidade Clonar();
    }

    public static class Modalidades
    {
        public static IModalidade Criar(string codigo) => codigo == "sinuca" ? new ModalidadeSinuca() : (IModalidade)new ModalidadeBola8();
    }

    // ============================================================================================ BOLA 8
    public sealed class ModalidadeBola8 : IModalidade
    {
        Partida8 _p;
        public string Nome => "Bola 8";
        public string Codigo => "bola8";
        public EspecMesa Mesa { get; private set; } = EspecMesa.Jogo2D();
        public int NumBolas => 16;
        public int Vez => _p.Vez;
        public bool BrancaNaMao => _p.BrancaNaMao;
        public bool Encerrada => _p.Fase == Fase.Encerrada;
        public int Vencedor => _p.Vencedor;
        public Partida8 Partida => _p;

        public void Iniciar(Simulador sim, int quemSai, int semente)
        {
            _p = new Partida8(Mesa, quemSai);
            _p.ArrumarTriangulo(sim, semente);
        }

        public IModalidade Clonar() => new ModalidadeBola8 { _p = _p.Clonar(), Mesa = Mesa };

        public V2 PosicionarBranca(Simulador sim, V2 p) => _p.PosicionarBranca(sim, p);
        public void Aceitar() => _p.Aceitar();
        public IEnumerable<int> Alvos(Simulador sim) => _p.Alvos(sim);
        public int VisadaPadrao(Simulador sim) => -1;
        public bool PodeVisar(int bola) => false;
        public bool PrecisaCantarCacapa(Simulador sim) => !_p.Saida && _p.NaOito(sim);

        public ResultadoTacada Julgar(RelatorioTacada rel, Simulador sim, int visada, int cacapa)
        {
            int quem = _p.Vez;
            var grupoAntes = _p.Grupos[quem];
            var d = _p.Julgar(rel, sim, cacapa);
            var grupo = _p.Grupos[quem];
            var r = new ResultadoTacada
            {
                Texto = d.Texto, Falta = d.Falta != Falta8.Nenhuma, FimDePartida = d.FimDePartida, Vencedor = d.Vencedor,
                PodeArrumarDeNovo = d.PodeArrumarDeNovo, Jogador = quem,
                EncacapadasDoJogador = d.Encacapadas.Count(b => b != 8 && (grupoAntes == Grupo.Nenhum || Partida8.DoGrupo(b, grupoAntes))),
            };
            r.Encacapadas.AddRange(d.Encacapadas);
            if (grupo != Grupo.Nenhum) r.Pontuadas.AddRange(d.Encacapadas.Where(b => Partida8.DoGrupo(b, grupo)));
            return r;
        }

        public void Recusar() { }
        public void ArrumarDeNovo(Simulador sim, int semente) => _p.ArrumarDeNovo(sim, semente);
        public bool PodeEncerrar => false;
        public void Encerrar() { }
        public void Desistir(int jogador) => _p.Desistir(jogador);
        public IRegrasIA RegrasIA() => new RegrasIA8(_p);
        public bool Listrada(int i) => i >= 9;

        public string Placar(int j, Simulador sim)
        {
            var g = _p.Grupos[j];
            if (g == Grupo.Nenhum) return _p.Saida ? "saída" : "mesa aberta";
            int r = _p.Restantes(sim, g);
            return r == 0 ? "na 8" : $"{Partida8.NomeGrupo[(int)g]} · {r}";
        }

        public IEnumerable<int> BolasDoPlacar(int j, Simulador sim)
        {
            var g = _p.Grupos[j];
            if (g == Grupo.Nenhum) yield break;
            for (int b = 1; b <= 15; b++) if (Partida8.DoGrupo(b, g)) yield return b;
        }

        public string Situacao(Simulador sim)
        {
            if (_p.Saida) return "saída: bata forte no triângulo";
            if (PrecisaCantarCacapa(sim)) return "na 8: toque numa caçapa para cantar";
            if (_p.Aberta) return "mesa aberta";
            return "";
        }
    }

    // ============================================================================================ SINUCA
    public sealed class ModalidadeSinuca : IModalidade
    {
        Partida _p;
        Aleatorio _sorteio = new Aleatorio(1);
        public string Nome => "Sinuca brasileira";
        public string Codigo => "sinuca";
        public EspecMesa Mesa { get; private set; } = EspecMesa.Jogo2D();
        public int NumBolas => 8;
        public int Vez => _p.Vez;
        public bool BrancaNaMao => _p.BrancaNaMao;
        public bool Encerrada => _p.Fase == Fase.Encerrada;
        public int Vencedor => _p.Vencedor;
        public Partida Partida => _p;

        public void Iniciar(Simulador sim, int quemSai, int semente)
        {
            _p = new Partida(Mesa, quemSai);
            _sorteio = new Aleatorio(semente);
            _p.ArrumarSaida(sim);
        }

        public IModalidade Clonar() => new ModalidadeSinuca { _p = _p.Clonar(), _sorteio = _sorteio.Clonar(), Mesa = Mesa };

        public V2 PosicionarBranca(Simulador sim, V2 p) => _p.PosicionarBrancaNaMao(sim, p);
        public void Aceitar() => _p.Aceitar();
        public IEnumerable<int> Alvos(Simulador sim) => _p.Visaveis();
        public int VisadaPadrao(Simulador sim) => _p.BolaDaVez;
        public bool PodeVisar(int bola) => _p.PodeVisar(bola);
        public bool PrecisaCantarCacapa(Simulador sim) => false;

        public ResultadoTacada Julgar(RelatorioTacada rel, Simulador sim, int visada, int cacapa)
        {
            int quem = _p.Vez;
            var d = _p.Julgar(visada, rel, sim);
            var r = new ResultadoTacada
            {
                Texto = d.Falta != Falta.Nenhuma ? $"Falta ({Partida.TextoFalta(d.Falta)}): 7 pontos para o adversário." : d.Texto,
                Falta = d.Falta != Falta.Nenhuma, FimDePartida = _p.Fase == Fase.Encerrada, Vencedor = _p.Vencedor,
                PodeRecusar = _p.RecusaDisponivel, EncacapadasDoJogador = d.PontosJogador > 0 ? 1 : 0, Jogador = quem,
            };
            r.Encacapadas.AddRange(rel.Encacapadas.Where(b => b != 0));
            if (d.Falta == Falta.Nenhuma && d.PontosJogador > 0) r.Pontuadas.AddRange(rel.Encacapadas.Where(b => b != 0));
            if (_p.Complementar && _p.Etapa == Etapa.Saida)
            {
                _p.DefinirSaida(_sorteio.Proximo(2));   // sorteio da complementar: igual nos dois aparelhos
                _p.ArrumarSaida(sim);
            }
            return r;
        }

        public void Recusar() => _p.Recusar();
        public void ArrumarDeNovo(Simulador sim, int semente) { }
        public bool PodeEncerrar => _p.EncerramentoDisponivel;
        public void Encerrar() => _p.Encerrar();
        public void Desistir(int jogador) => _p.Desistir(jogador);
        public IRegrasIA RegrasIA() => new RegrasIASinuca(_p);
        public bool Listrada(int i) => false;
        public string Placar(int j, Simulador sim) => $"{_p.Placar[j]} pts";
        public IEnumerable<int> BolasDoPlacar(int j, Simulador sim) { yield break; }

        public string Situacao(Simulador sim)
        {
            return _p.Etapa switch
            {
                Etapa.Saida => _p.Complementar ? "complementar: saída na preta" : "saída: vise a vermelha",
                Etapa.SoDaVez => "obrigatório: bola da vez",
                Etapa.ColoridaLivre => "colorida livre",
                _ => "da vez (livre) ou colorida com castigo",
            };
        }
    }
}
