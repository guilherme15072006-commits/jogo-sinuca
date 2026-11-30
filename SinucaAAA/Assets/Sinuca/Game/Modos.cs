using System.Collections.Generic;
using System.Linq;
using Sinuca.Core;
using UnityEngine;

namespace Sinuca.Game
{
    /// <summary>Resultado de uma tacada, já traduzido para a tela.</summary>
    public sealed class ResultadoTacada
    {
        public string Texto = "";
        public bool Falta, FimDePartida, PodeRecusar, PodeArrumarDeNovo;
        public int Vencedor = -1;
        public int EncacapadasDoJogador;
    }

    /// <summary>O que a tela precisa de uma modalidade (bola 8 ou sinuca brasileira).</summary>
    public interface IModo
    {
        string Nome { get; }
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
        Color CorBola(int i);
        bool Listrada(int i);
        /// <summary>Placar do lado de cada jogador (pontos na sinuca; grupo e bolas restantes na bola 8).</summary>
        string Placar(int jogador, Simulador sim);
        /// <summary>Bolinhas que aparecem no placar de cada jogador (as que faltam encaçapar).</summary>
        IEnumerable<int> BolasDoPlacar(int jogador, Simulador sim);
        string Situacao(Simulador sim);
    }

    // ============================================================================================ BOLA 8
    public sealed class ModoBola8 : IModo
    {
        Partida8 _p;
        public string Nome => "Bola 8";
        public EspecMesa Mesa { get; } = EspecMesa.Jogo2D();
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

        public V2 PosicionarBranca(Simulador sim, V2 p) => _p.PosicionarBranca(sim, p);
        public void Aceitar() => _p.Aceitar();
        public IEnumerable<int> Alvos(Simulador sim) => _p.Alvos(sim);
        public int VisadaPadrao(Simulador sim) => -1;
        public bool PodeVisar(int bola) => false;
        public bool PrecisaCantarCacapa(Simulador sim) => !_p.Saida && _p.NaOito(sim);

        public ResultadoTacada Julgar(RelatorioTacada rel, Simulador sim, int visada, int cacapa)
        {
            int quem = _p.Vez;
            var d = _p.Julgar(rel, sim, cacapa);
            return new ResultadoTacada
            {
                Texto = d.Texto, Falta = d.Falta != Falta8.Nenhuma, FimDePartida = d.FimDePartida, Vencedor = d.Vencedor,
                PodeArrumarDeNovo = d.PodeArrumarDeNovo,
                EncacapadasDoJogador = d.Encacapadas.Count(b => b != 8 && (_p.Grupos[quem] == Grupo.Nenhum || Partida8.DoGrupo(b, _p.Grupos[quem]))),
            };
        }

        public void Recusar() { }
        public void ArrumarDeNovo(Simulador sim, int semente) => _p.ArrumarDeNovo(sim, semente);
        public bool PodeEncerrar => false;
        public void Encerrar() { }
        public void Desistir(int jogador) => _p.Desistir(jogador);
        public IRegrasIA RegrasIA() => new RegrasIA8(_p);

        static readonly Color[] Cores =
        {
            new Color(.95f, .94f, .89f), // branca
            new Color(.98f, .76f, .12f), // 1 amarela
            new Color(.12f, .32f, .78f), // 2 azul
            new Color(.86f, .16f, .14f), // 3 vermelha
            new Color(.44f, .22f, .62f), // 4 roxa
            new Color(.98f, .48f, .12f), // 5 laranja
            new Color(.1f, .55f, .3f),   // 6 verde
            new Color(.52f, .12f, .14f), // 7 vinho
            new Color(.06f, .06f, .07f), // 8 preta
        };
        public Color CorBola(int i) => i <= 8 ? Cores[i] : Cores[i - 8];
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
    public sealed class ModoSinuca : IModo
    {
        Partida _p;
        public string Nome => "Sinuca brasileira";
        public EspecMesa Mesa { get; } = EspecMesa.Jogo2D();
        public int NumBolas => 8;
        public int Vez => _p.Vez;
        public bool BrancaNaMao => _p.BrancaNaMao;
        public bool Encerrada => _p.Fase == Fase.Encerrada;
        public int Vencedor => _p.Vencedor;
        public Partida Partida => _p;

        public void Iniciar(Simulador sim, int quemSai, int semente)
        {
            _p = new Partida(Mesa, quemSai);
            _p.ArrumarSaida(sim);
        }

        public V2 PosicionarBranca(Simulador sim, V2 p) => _p.PosicionarBrancaNaMao(sim, p);
        public void Aceitar() => _p.Aceitar();
        public IEnumerable<int> Alvos(Simulador sim) => _p.Visaveis();
        public int VisadaPadrao(Simulador sim) => _p.BolaDaVez;
        public bool PodeVisar(int bola) => _p.PodeVisar(bola);
        public bool PrecisaCantarCacapa(Simulador sim) => false;

        public ResultadoTacada Julgar(RelatorioTacada rel, Simulador sim, int visada, int cacapa)
        {
            var d = _p.Julgar(visada, rel, sim);
            var r = new ResultadoTacada
            {
                Texto = d.Falta != Falta.Nenhuma ? $"Falta ({Partida.TextoFalta(d.Falta)}): 7 pontos para o adversário." : d.Texto,
                Falta = d.Falta != Falta.Nenhuma, FimDePartida = _p.Fase == Fase.Encerrada, Vencedor = _p.Vencedor,
                PodeRecusar = _p.RecusaDisponivel, EncacapadasDoJogador = d.PontosJogador > 0 ? 1 : 0,
            };
            if (_p.Complementar && _p.Etapa == Etapa.Saida)
            {
                _p.DefinirSaida(Random.value < 0.5f ? 0 : 1);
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

        static readonly Color[] Cores =
        {
            new Color(.95f, .94f, .89f), new Color(.82f, .1f, .1f), new Color(.98f, .78f, .12f), new Color(.08f, .5f, .24f),
            new Color(.42f, .22f, .1f), new Color(.1f, .26f, .72f), new Color(.98f, .55f, .68f), new Color(.06f, .06f, .07f),
        };
        public Color CorBola(int i) => Cores[Mathf.Clamp(i, 0, 7)];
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
