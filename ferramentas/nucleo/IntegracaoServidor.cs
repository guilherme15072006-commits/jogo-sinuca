using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Npgsql;
using NpgsqlTypes;
using NUnit.Framework;
using Sinuca.Core;
using Sinuca.Core.Rede;

namespace Sinuca.Tests
{
    /// <summary>
    /// Ponta a ponta contra o servidor de verdade (as funções SQL da migração): dois clientes entram na fila,
    /// pareiam e jogam uma partida inteira com tacadas sorteadas. O transporte chama as funções como o PostgREST do
    /// Supabase faz (argumentos nomeados vindos do JSON, papel anon), então o contrato cliente ↔ SQL é o real.
    ///
    /// Rodar: SINUCA_PG="Host=/var/tmp/pgsinuca;Port=5499;Username=postgres;Database=postgres" dotnet test ferramentas/nucleo
    /// Sem a variável, o teste é pulado.
    /// </summary>
    [TestFixture, Category("Integracao")]
    public class IntegracaoServidor
    {
        sealed class TransportePg : ITransporteRpc
        {
            readonly string _conexao;
            public int Chamadas;
            public TransportePg(string conexao) { _conexao = conexao; }

            public void Chamar(string funcao, string corpoJson, Action<RespostaRpc> fim)
            {
                Chamadas++;
                var args = Json.Obj(Json.Ler(corpoJson));
                try
                {
                    using var con = new NpgsqlConnection(_conexao);
                    con.Open();
                    using (var papel = new NpgsqlCommand("set role anon", con)) papel.ExecuteNonQuery();
                    var nomes = args.Keys.ToList();
                    // como o PostgREST: cada argumento pelo nome; o valor vai como texto sem tipo e o Postgres converte
                    var sql = $"select public.{funcao}({string.Join(", ", nomes.Select((k, i) => $"{k} => ${i + 1}"))})::text";
                    using var cmd = new NpgsqlCommand(sql, con);
                    foreach (var k in nomes)
                    {
                        var v = args[k];
                        string texto = v switch
                        {
                            null => null,
                            string s => s,
                            bool b => b ? "true" : "false",
                            double d => d.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                            _ => Json.Escrever(v),
                        };
                        cmd.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Unknown, Value = (object)texto ?? DBNull.Value });
                    }
                    var r = cmd.ExecuteScalar() as string;
                    fim(new RespostaRpc { Status = 200, Corpo = r ?? "null" });
                }
                catch (PostgresException e)
                {
                    fim(new RespostaRpc
                    {
                        Status = e.SqlState == "28000" ? 401 : 400,
                        Corpo = Json.Escrever(new Dictionary<string, object> { ["code"] = e.SqlState, ["message"] = e.MessageText }),
                    });
                }
            }
        }

        sealed class Armazem : IArmazem
        {
            readonly Dictionary<string, string> _d = new Dictionary<string, string>();
            public string Ler(string k) => _d.TryGetValue(k, out var v) ? v : null;
            public void Gravar(string k, string v) => _d[k] = v;
        }

        /// <summary>Um "aparelho": cliente + a partida replicada + um robô que joga quando é a vez dele.</summary>
        sealed class Aparelho
        {
            public readonly ClienteOnline Cliente;
            public PartidaReplicada Partida;
            public bool Acabou;
            public InfoPartida Final;
            public int Reconstrucoes, Jogadas;
            public bool DecisaoPendente;
            readonly Random _rng;

            public Aparelho(string conexao, string nome, int semente)
            {
                _rng = new Random(semente);
                Cliente = new ClienteOnline(new TransportePg(conexao), new Armazem());
                Cliente.AoReconstruir += (info, acoes) =>
                {
                    Reconstrucoes++;
                    Partida = new PartidaReplicada(info.Modo, info.QuemSai, info.Semente);
                    foreach (var a in acoes) Partida.AplicarInstantaneo(a);
                };
                Cliente.AoEncerrar += info => { Acabou = true; Final = info; };
                Cliente.Iniciar(nome);
            }

            public void Passo()
            {
                if (Partida == null) return;
                while (Cliente.ProximaAcao(out var a))
                {
                    var r = Partida.AplicarInstantaneo(a);
                    DecisaoPendente = r != null && (r.PodeRecusar || r.PodeArrumarDeNovo);
                }
                if (!Cliente.MinhaVez || Cliente.EnviandoAcao || Partida.Modo.Encerrada || Partida.Modo.Vez != Cliente.Partida.Eu) return;

                if (DecisaoPendente && _rng.NextDouble() < 0.5)
                {
                    string escolha = Partida.Modo is ModalidadeBola8 ? Escolha.Arrumar : Escolha.Recusar;
                    int sem = _rng.Next(1, 1 << 30);
                    var (dados, prox) = Partida.PrepararDecisao(escolha, sem);
                    Partida.AplicarDecisao(escolha, sem);
                    DecisaoPendente = false;
                    Cliente.Enviar(TipoAcao.Decisao, dados, prox);
                    return;
                }
                DecisaoPendente = false;
                var m = Partida.Modo;
                int visada = m.VisadaPadrao(Partida.Sim);
                var alvos = m.Alvos(Partida.Sim).Where(b => Partida.Sim.Bolas[b].NaMesa).ToList();
                int alvo = alvos.Count > 0 ? alvos[_rng.Next(alvos.Count)] : -1;
                if (m is ModalidadeSinuca && alvo > 0 && m.PodeVisar(alvo)) visada = alvo;
                double ang = alvo > 0 ? (Partida.Sim.Bolas[alvo].Pos - Partida.Sim.Bolas[0].Pos).Ang + (_rng.NextDouble() - 0.5) * 0.04 : _rng.NextDouble() * 6.28;
                int cacapa = m.PrecisaCantarCacapa(Partida.Sim) ? _rng.Next(6) : -1;
                var j = Partida.PrepararTacada(null, visada, cacapa, new Tacada(ang, 1 + _rng.NextDouble() * 5.5, (_rng.NextDouble() - .5) * .4, (_rng.NextDouble() - .5) * .4));
                Partida.Sim.Bater(Partida.IniciarTacada(j.Dados));
                Partida.Sim.SimularAteParar();
                var res = Partida.TerminarTacada(j.Dados);
                Jogadas++;
                Cliente.Enviar(j.Tipo, j.Dados.ParaDict(), j.ProximaVez, j.Vencedor);
            }
        }

        [Test]
        public void PartidaInteira_PeloServidorDeVerdade([Values("bola8", "sinuca")] string modo)
        {
            var conexao = Environment.GetEnvironmentVariable("SINUCA_PG");
            if (string.IsNullOrEmpty(conexao)) Assert.Ignore("defina SINUCA_PG para rodar contra o banco");

            var a = new Aparelho(conexao, "Robo Ana", 11);
            var b = new Aparelho(conexao, "Robo Beto", 22);
            var relogio = Stopwatch.StartNew();
            double Agora() => relogio.Elapsed.TotalSeconds * 4;   // o cliente bate 4× mais rápido (o servidor usa o relógio real)

            bool entrou = false;
            while (relogio.Elapsed.TotalSeconds < 240 && !(a.Acabou && b.Acabou))
            {
                double t = Agora();
                a.Cliente.Tick(t); b.Cliente.Tick(t);
                if (!entrou && a.Cliente.Pronto && b.Cliente.Pronto)
                {
                    entrou = true;
                    a.Cliente.EntrarNaFila(modo);
                    b.Cliente.EntrarNaFila(modo);
                }
                a.Passo(); b.Passo();
                if (a.Partida != null && b.Partida != null && a.Cliente.AcoesNaFila == 0 && b.Cliente.AcoesNaFila == 0
                    && !a.Cliente.EnviandoAcao && !b.Cliente.EnviandoAcao && a.Cliente.SeqAplicada == b.Cliente.SeqAplicada)
                    Assert.AreEqual(a.Partida.Assinatura(), b.Partida.Assinatura(), $"dessincronizou na seq {a.Cliente.SeqAplicada}");
                System.Threading.Thread.Sleep(5);
            }
            TestContext.WriteLine($"{modo}: {a.Jogadas}+{b.Jogadas} tacadas, seq {a.Cliente.SeqAplicada}, {relogio.Elapsed.TotalSeconds:F1} s, " +
                                  $"reconstruções {a.Reconstrucoes}/{b.Reconstrucoes}, vencedor {a.Final?.Vencedor} ({a.Final?.Motivo}), Δ {a.Final?.Delta}/{b.Final?.Delta}");
            Assert.IsTrue(a.Acabou && b.Acabou, "a partida tem de acabar");
            Assert.AreEqual(a.Final.Id, b.Final.Id);
            Assert.AreEqual(a.Final.Vencedor, b.Final.Vencedor);
            Assert.AreEqual(a.Partida.Assinatura(), b.Partida.Assinatura());
            Assert.AreEqual(0, a.Partida.Divergencias + b.Partida.Divergencias, "nenhuma diferença de física entre os aparelhos");
            Assert.AreEqual(1, a.Reconstrucoes); Assert.AreEqual(1, b.Reconstrucoes);
            Assert.IsTrue(a.Final.Delta.HasValue && b.Final.Delta.HasValue);
            Assert.AreEqual(Math.Sign(a.Final.Delta.Value), -Math.Sign(b.Final.Delta.Value), "um ganha rating, o outro perde");

            // o perfil reflete a partida
            a.Cliente.Largar(); b.Cliente.Largar();
            var fimPerfil = Stopwatch.StartNew();
            while (fimPerfil.Elapsed.TotalSeconds < 5 && (a.Cliente.Perfil.Partidas == 0 || b.Cliente.Perfil.Partidas == 0))
            {
                a.Cliente.Tick(Agora()); b.Cliente.Tick(Agora());
                System.Threading.Thread.Sleep(20);
            }
            Assert.AreEqual(1, a.Cliente.Perfil.Partidas);
            Assert.AreEqual(1, a.Cliente.Perfil.Vitorias + b.Cliente.Perfil.Vitorias);
        }
    }
}
