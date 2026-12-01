using System;
using System.Collections.Generic;
using System.Linq;

namespace Sinuca.Core.Rede
{
    /// <summary>Tipos de ação registrados no servidor (a ordem das ações = a partida).</summary>
    public static class TipoAcao
    {
        public const string Tacada = "tacada";     // tacada normal
        public const string Tempo = "tempo";       // relógio estourou: tacada nula (a branca não sai do lugar → falta)
        public const string Decisao = "decisao";   // depois de falta/saída ilegal: aceitar, recusar ou arrumar de novo
        public const string Encerrar = "encerrar"; // sinuca: quem está na frente com vantagem encerra (Art. 9º)
        public const string Desistir = "desistir";
    }

    public static class Escolha
    {
        public const string Aceitar = "aceitar", Recusar = "recusar", Arrumar = "arrumar";
    }

    public sealed class AcaoOnline
    {
        public int Seq;
        public int Jogador;
        public string Tipo = "";
        public Dictionary<string, object> Dados = new Dictionary<string, object>();

        public static AcaoOnline De(Dictionary<string, object> d) => new AcaoOnline
        {
            Seq = d.PegarInt("seq"), Jogador = d.PegarInt("jogador"), Tipo = d.PegarTxt("tipo"),
            Dados = d.PegarObj("dados") ?? new Dictionary<string, object>(),
        };

        public override string ToString() => $"#{Seq} j{Jogador} {Tipo}";
    }

    /// <summary>
    /// Uma tacada como vai pela rede: onde a branca foi posta (se estava na mão), a bola visada e a caçapa cantada,
    /// o golpe, e a mesa como ficou no aparelho de quem bateu (corrige diferença de arredondamento entre aparelhos).
    /// </summary>
    public sealed class DadosTacada
    {
        public V2? Branca;
        public int Visada = -1, Cacapa = -1;
        public Tacada Golpe;
        public MesaFinal Final;

        public Dictionary<string, object> ParaDict()
        {
            var d = new Dictionary<string, object>
            {
                ["v"] = Visada, ["c"] = Cacapa,
                ["a"] = Golpe.Angulo, ["vel"] = Golpe.Velocidade, ["ex"] = Golpe.EfeitoX, ["ey"] = Golpe.EfeitoY,
            };
            if (Branca.HasValue) { d["bx"] = Branca.Value.X; d["by"] = Branca.Value.Y; }
            if (Final != null) d["fim"] = Final.ParaLista();
            return d;
        }

        public static DadosTacada De(Dictionary<string, object> d)
        {
            var t = new DadosTacada
            {
                Visada = d.PegarInt("v", -1), Cacapa = d.PegarInt("c", -1),
                Golpe = new Tacada(d.PegarNum("a"), Limitar(d.PegarNum("vel"), 0, 8), Limitar(d.PegarNum("ex"), -1, 1), Limitar(d.PegarNum("ey"), -1, 1)),
            };
            if (d.Pegar("bx") is double bx && d.Pegar("by") is double by) t.Branca = new V2(bx, by);
            if (d.Pegar("fim") is List<object> f) t.Final = MesaFinal.De(f);
            return t;
        }

        static double Limitar(double x, double a, double b) => double.IsNaN(x) ? 0 : Math.Max(a, Math.Min(b, x));
    }

    /// <summary>Posição de cada bola no fim da tacada: [x, y, caçapa] (caçapa −1 = na mesa).</summary>
    public sealed class MesaFinal
    {
        public struct Bola { public V2 Pos; public bool NaMesa; public int Cacapa; }
        public Bola[] Bolas = Array.Empty<Bola>();

        public static MesaFinal Da(Simulador sim)
        {
            var m = new MesaFinal { Bolas = new Bola[sim.Bolas.Length] };
            for (int i = 0; i < sim.Bolas.Length; i++)
                m.Bolas[i] = new Bola { Pos = sim.Bolas[i].Pos, NaMesa = sim.Bolas[i].NaMesa, Cacapa = sim.Bolas[i].NaMesa ? -1 : sim.Bolas[i].Cacapa };
            return m;
        }

        public List<object> ParaLista()
        {
            var l = new List<object>(Bolas.Length * 3);
            foreach (var b in Bolas)
            {
                l.Add(b.Pos.X); l.Add(b.Pos.Y);
                l.Add(b.NaMesa ? -1 : b.Cacapa >= 0 ? b.Cacapa : -2);   // −1 = na mesa · −2 = fora da mesa sem caçapa
            }
            return l;
        }

        public static MesaFinal De(List<object> l)
        {
            int n = l.Count / 3;
            var m = new MesaFinal { Bolas = new Bola[n] };
            for (int i = 0; i < n; i++)
            {
                double x = l[i * 3] is double a ? a : 0, y = l[i * 3 + 1] is double b ? b : 0;
                int c = l[i * 3 + 2] is double cc ? (int)Math.Round(cc) : -1;
                m.Bolas[i] = new Bola { Pos = new V2(x, y), NaMesa = c == -1, Cacapa = c >= 0 ? c : -1 };
            }
            return m;
        }

        /// <summary>Maior distância entre esta mesa e a do simulador (m); infinito se uma bola está num lugar e não no outro.</summary>
        public double Diferenca(Simulador sim)
        {
            if (Bolas.Length != sim.Bolas.Length) return double.PositiveInfinity;
            double pior = 0;
            for (int i = 0; i < Bolas.Length; i++)
            {
                if (Bolas[i].NaMesa != sim.Bolas[i].NaMesa) return double.PositiveInfinity;
                if (Bolas[i].NaMesa) pior = Math.Max(pior, (Bolas[i].Pos - sim.Bolas[i].Pos).Len);
            }
            return pior;
        }

        /// <summary>Põe a mesa do simulador igual a esta (bolas paradas). O relatório da tacada não muda.</summary>
        public void Aplicar(Simulador sim)
        {
            int n = Math.Min(Bolas.Length, sim.Bolas.Length);
            for (int i = 0; i < n; i++)
            {
                var b = Bolas[i];
                if (b.NaMesa) sim.Colocar(i, b.Pos);
                else
                {
                    sim.Retirar(i);
                    sim.Bolas[i].Pos = b.Pos;
                    if (b.Cacapa >= 0 || sim.Bolas[i].Cacapa < 0) sim.Bolas[i].Cacapa = b.Cacapa;
                }
            }
        }
    }

    // ===================================================================================================== respostas
    public sealed class PerfilOnline
    {
        public string Id = "", Apelido = "";
        public int Rating = 1200, Partidas, Vitorias, Derrotas, Sequencia, MelhorSequencia, Posicao;
        public string PartidaAtiva;

        public static PerfilOnline De(Dictionary<string, object> d) => d == null ? null : new PerfilOnline
        {
            Id = d.PegarTxt("id"), Apelido = d.PegarTxt("apelido"), Rating = d.PegarInt("rating", 1200),
            Partidas = d.PegarInt("partidas"), Vitorias = d.PegarInt("vitorias"), Derrotas = d.PegarInt("derrotas"),
            Sequencia = d.PegarInt("sequencia"), MelhorSequencia = d.PegarInt("melhor_sequencia"), Posicao = d.PegarInt("posicao"),
            PartidaAtiva = d.Pegar("partida_ativa") as string,
        };

        public int Aproveitamento => Partidas == 0 ? 0 : (int)Math.Round(100.0 * Vitorias / Partidas);
    }

    public sealed class JogadorDaPartida
    {
        public string Apelido = "";
        public int Rating, Partidas, Vitorias;
    }

    public sealed class InfoPartida
    {
        public string Id = "", Modo = "bola8", Estado = "jogando", Motivo;
        public int Semente, QuemSai, Vez, Seq, Eu;
        public int? Vencedor, Delta;
        public long PrazoMs;
        public JogadorDaPartida[] Jogadores = { new JogadorDaPartida(), new JogadorDaPartida() };

        public bool Encerrada => Estado == "encerrada";
        public int Adv => 1 - Eu;

        public static InfoPartida De(Dictionary<string, object> d)
        {
            if (d == null) return null;
            var p = new InfoPartida
            {
                Id = d.PegarTxt("id"), Modo = d.PegarTxt("modo", "bola8"), Estado = d.PegarTxt("estado", "jogando"),
                Motivo = d.Pegar("motivo") as string, Semente = d.PegarInt("semente"), QuemSai = d.PegarInt("quem_sai"),
                Vez = d.PegarInt("vez"), Seq = d.PegarInt("seq"), Eu = d.PegarInt("eu"),
                Vencedor = d.PegarIntOuNulo("vencedor"), Delta = d.PegarIntOuNulo("delta"), PrazoMs = (long)d.PegarNum("prazo_ms"),
            };
            var js = d.PegarLst("jogadores");
            for (int i = 0; i < 2 && i < js.Count; i++)
            {
                var j = Json.Obj(js[i]);
                p.Jogadores[i] = new JogadorDaPartida
                {
                    Apelido = j.PegarTxt("apelido", "?"), Rating = j.PegarInt("rating"), Partidas = j.PegarInt("partidas"), Vitorias = j.PegarInt("vitorias"),
                };
            }
            return p;
        }
    }

    public sealed class EstadoFila
    {
        public string Estado = "fora", Modo = "";
        public long EsperaMs;
        public int Janela, NaFila, Jogando;
        public InfoPartida Partida;

        public static EstadoFila De(Dictionary<string, object> d) => d == null ? null : new EstadoFila
        {
            Estado = d.PegarTxt("estado", "fora"), Modo = d.PegarTxt("modo"), EsperaMs = (long)d.PegarNum("espera_ms"),
            Janela = d.PegarInt("janela"), NaFila = d.PegarInt("na_fila"), Jogando = d.PegarInt("jogando"),
            Partida = InfoPartida.De(d.PegarObj("partida")),
        };
    }

    public sealed class LinhaRanking
    {
        public int Posicao, Rating, Partidas, Vitorias, MelhorSequencia;
        public string Apelido = "";

        public static List<LinhaRanking> Lista(object v) => Json.Lst(v).Select(Json.Obj).Where(d => d != null).Select(d => new LinhaRanking
        {
            Posicao = d.PegarInt("pos"), Apelido = d.PegarTxt("apelido"), Rating = d.PegarInt("rating"), Partidas = d.PegarInt("partidas"),
            Vitorias = d.PegarInt("vitorias"), MelhorSequencia = d.PegarInt("melhor_sequencia"),
        }).ToList();
    }
}
