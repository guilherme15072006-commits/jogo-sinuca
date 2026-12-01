using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Sinuca.Core;
using Sinuca.Core.Rede;

namespace Sinuca.Tests
{
    /// <summary>
    /// Modo online: JSON, mesa final, sorteio, clones das regras e — o principal — duas cópias da partida (dois
    /// aparelhos) recebendo as mesmas ações e terminando sempre no mesmo estado, inclusive reconstruindo do registro.
    /// </summary>
    public class RedeTests
    {
        // ================================================================== JSON
        [Test]
        public void Json_IdaEVolta_ComEscapesENumerosExatos()
        {
            var rng = new Random(7);
            var nums = Enumerable.Range(0, 200).Select(_ => (rng.NextDouble() - 0.5) * Math.Pow(10, rng.Next(-8, 8))).ToList();
            var obj = new Dictionary<string, object>
            {
                ["texto"] = "aspas \" barra \\ quebra \n tab \t acento ç ã \u2028 fim",
                ["lista"] = nums.Cast<object>().ToList(),
                ["sim"] = true, ["nao"] = false, ["nada"] = null,
                ["dentro"] = new Dictionary<string, object> { ["x"] = 1.5, ["vazio"] = new List<object>() },
            };
            var s = Json.Escrever(obj);
            var volta = Json.Obj(Json.Ler(s));
            Assert.AreEqual(obj["texto"], volta.PegarTxt("texto"));
            var l = volta.PegarLst("lista");
            for (int i = 0; i < nums.Count; i++)
                Assert.AreEqual(BitConverter.DoubleToInt64Bits(nums[i]), BitConverter.DoubleToInt64Bits((double)l[i]), "double tem de voltar bit a bit");
            Assert.IsTrue(volta.PegarBool("sim"));
            Assert.IsFalse(volta.PegarBool("nao", true));
            Assert.IsTrue(volta.ContainsKey("nada") && volta["nada"] == null);
            Assert.AreEqual(1.5, volta.PegarObj("dentro").PegarNum("x"));
            Assert.AreEqual(s, Json.Escrever(volta), "escrever de novo dá o mesmo texto");
        }

        [Test]
        public void Json_RecusaLixo()
        {
            foreach (var ruim in new[] { "", "{", "[1,", "{\"a\" 1}", "tru", "\"sem fim", "{} x", "[1 2]" })
                Assert.IsFalse(Json.TentarLer(ruim, out _), ruim);
            Assert.IsTrue(Json.TentarLer(" { \"a\" : [ 1 , -2.5e3 , \"\\u00e7\" ] } ", out var ok));
            Assert.AreEqual("ç", Json.Obj(ok).PegarLst("a")[2]);
        }

        // ================================================================== sorteio
        [Test]
        public void Aleatorio_MesmaSementeMesmaSequencia_EClonarContinuaIgual()
        {
            var a = new Aleatorio(12345); var b = new Aleatorio(12345);
            for (int i = 0; i < 100; i++) Assert.AreEqual(a.ProximoBruto(), b.ProximoBruto());
            var c = a.Clonar();
            for (int i = 0; i < 100; i++) Assert.AreEqual(a.Proximo(1000), c.Proximo(1000));
            var d = new Aleatorio(1);
            var vistos = new HashSet<int>();
            for (int i = 0; i < 2000; i++) { int x = d.Proximo(2); Assert.That(x, Is.InRange(0, 1)); vistos.Add(x); }
            Assert.AreEqual(2, vistos.Count, "sorteia os dois lados");
            for (int i = 0; i < 1000; i++) Assert.That(d.Semente(), Is.GreaterThan(0));
        }

        // ================================================================== clones das regras
        [Test]
        public void Clonar_JulgarNoCloneNaoMexeNoOriginal([Values("bola8", "sinuca")] string modo)
        {
            var p = new PartidaReplicada(modo, 0, 99);
            string antes = p.Assinatura();
            var j = p.PrepararTacada(null, p.Modo.VisadaPadrao(p.Sim), -1, new Tacada(Math.PI / 2, 6.5));
            Assert.AreEqual(antes, p.Assinatura(), "preparar a tacada não pode mudar a partida");
            Assert.IsNotNull(j.Dados.Final);
            Assert.AreEqual(p.Modo.NumBolas, j.Dados.Final.Bolas.Length);
        }

        // ================================================================== mesa final
        [Test]
        public void MesaFinal_IdaEVoltaPeloJson_E_Aplicar()
        {
            var p = new PartidaReplicada("bola8", 0, 5);
            p.Sim.Retirar(3);
            p.Sim.Bolas[3].Cacapa = 4;
            var m = MesaFinal.Da(p.Sim);
            var volta = MesaFinal.De(Json.Lst(Json.Ler(Json.Escrever(m.ParaLista()))));
            Assert.AreEqual(0, volta.Diferenca(p.Sim));
            Assert.IsFalse(volta.Bolas[3].NaMesa);
            Assert.AreEqual(4, volta.Bolas[3].Cacapa);

            var outra = new PartidaReplicada("bola8", 0, 6);   // outro triângulo
            Assert.Greater(volta.Diferenca(outra.Sim), 0);
            volta.Aplicar(outra.Sim);
            Assert.AreEqual(0, volta.Diferenca(outra.Sim));
            Assert.IsFalse(outra.Sim.Bolas[3].NaMesa);
        }

        // ================================================================== tacada local × remota
        static ResultadoTacada AnimarComoATela(PartidaReplicada p, JogadaLocal j)
        {
            // a tela: inicia, bate, avança em quadros de 1/60 s até parar, termina
            p.Sim.Bater(p.IniciarTacada(j.Dados));
            int quadros = 0;
            while (p.Sim.Avancar(1 / 60.0)) Assert.Less(++quadros, 60 * 120, "a tacada tem de parar");
            return p.TerminarTacada(j.Dados);
        }

        static AcaoOnline PelaRede(JogadaLocal j, int seq, int jogador)
        {
            var texto = Json.Escrever(new Dictionary<string, object>
            {
                ["seq"] = seq, ["jogador"] = jogador, ["tipo"] = j.Tipo, ["dados"] = j.Dados.ParaDict(),
            });
            return AcaoOnline.De(Json.Obj(Json.Ler(texto)));
        }

        [Test]
        public void Saida_LocalAnimada_E_RemotaInstantanea_ChegamAoMesmoEstado([Values("bola8", "sinuca")] string modo)
        {
            var eu = new PartidaReplicada(modo, 0, 2024);
            var ele = new PartidaReplicada(modo, 0, 2024);
            Assert.AreEqual(eu.Assinatura(), ele.Assinatura(), "mesma semente = mesma mesa inicial");

            var j = eu.PrepararTacada(null, eu.Modo.VisadaPadrao(eu.Sim), -1, new Tacada(Math.PI / 2 + 0.01, 6.8, 0.1, -0.2));
            var r = AnimarComoATela(eu, j);
            Assert.AreEqual(0, eu.Divergencias, "a animação na tela chega na mesma mesa do clone");
            Assert.AreEqual(j.ProximaVez, eu.Modo.Vez);
            Assert.AreEqual(j.Resultado.Texto, r.Texto);

            ele.AplicarInstantaneo(PelaRede(j, 1, 0));
            Assert.AreEqual(0, ele.Divergencias);
            Assert.AreEqual(eu.Assinatura(), ele.Assinatura());
        }

        [Test]
        public void TempoEsgotado_ViraFalta([Values("bola8", "sinuca")] string modo)
        {
            var p = new PartidaReplicada(modo, 0, 77);
            // joga a saída até ela valer (na sinuca, falta ou bola na saída repete a saída sem pena: Art. 2º, 3)
            for (int k = 0; k < 40; k++)
            {
                if (p.Modo is ModalidadeSinuca sn && sn.Partida.Etapa != Etapa.Saida) break;
                if (p.Modo is ModalidadeBola8 b8 && !b8.Partida.Saida) break;
                int alvo = Math.Max(1, p.Modo.VisadaPadrao(p.Sim));
                double ang = (p.Sim.Bolas[alvo].Pos - p.Sim.Bolas[0].Pos).Ang + (k % 5 - 2) * 0.004;
                AnimarComoATela(p, p.PrepararTacada(null, p.Modo.VisadaPadrao(p.Sim), -1, new Tacada(ang, 1.2 + k * 0.2)));
            }
            p.Modo.Aceitar();
            int quem = p.Modo.Vez;
            var branca = p.Sim.Bolas[0].Pos;
            var j = p.PrepararTempoEsgotado(p.Modo.VisadaPadrao(p.Sim));
            Assert.AreEqual(TipoAcao.Tempo, j.Tipo);
            var r = AnimarComoATela(p, j);
            Assert.IsTrue(p.Modo is ModalidadeBola8 || ((ModalidadeSinuca)p.Modo).Partida.Etapa != Etapa.Saida || r.Falta, "saída");
            Assert.IsTrue(r.Falta, $"tempo esgotado tem de ser falta: {r.Texto}");
            Assert.AreEqual(1 - quem, p.Modo.Vez, "a vez passa");
            if (!p.Modo.BrancaNaMao) Assert.AreEqual(0, (p.Sim.Bolas[0].Pos - branca).Len, 1e-12, "a branca não sai do lugar");
            if (p.Modo is ModalidadeSinuca s) Assert.AreEqual(7, s.Partida.Placar[1 - quem], "7 pontos para o adversário");
        }

        [Test]
        public void Divergencia_AMesaDeQuemBateuPrevalece()
        {
            var eu = new PartidaReplicada("bola8", 1, 31);
            var ele = new PartidaReplicada("bola8", 1, 31);
            var j = eu.PrepararTacada(null, -1, -1, new Tacada(Math.PI / 2, 6.6));
            AnimarComoATela(eu, j);
            var acao = PelaRede(j, 1, 1);
            // um aparelho com arredondamento diferente: mexe 0,3 mm numa bola da mesa que chegou
            var fim = acao.Dados.PegarLst("fim");
            fim[3 * 5] = (double)fim[3 * 5] + 0.0003;
            ((List<object>)acao.Dados["fim"])[3 * 5] = fim[3 * 5];
            eu.Sim.Bolas[5].Pos = new V2((double)fim[3 * 5], eu.Sim.Bolas[5].Pos.Y);   // (o "eu" desta história tinha essa mesa)
            ele.AplicarInstantaneo(acao);
            Assert.AreEqual(1, ele.Divergencias);
            Assert.AreEqual(0.0003, ele.MaiorDivergencia, 1e-6);
            Assert.AreEqual(eu.Assinatura(), ele.Assinatura(), "o outro aparelho adota a mesa de quem bateu");
        }

        // ================================================================== partidas inteiras
        /// <summary>
        /// Joga uma partida inteira com tacadas sorteadas (às vezes deixando o tempo estourar, recusando, arrumando de
        /// novo, encerrando ou desistindo). Depois de cada ação: o aparelho de quem agiu (animado), o do outro
        /// (instantâneo, pelo JSON) e um terceiro que reconstrói tudo do registro têm de estar iguais.
        /// </summary>
        [Test]
        public void PartidaInteira_DoisAparelhosEReconstrucao_SempreIguais([Values("bola8", "sinuca")] string modo, [Values(1, 2, 3)] int semente)
        {
            var rng = new Random(semente * 7919);
            int sementePartida = 1000 + semente;
            int quemSai = semente % 2;
            var aparelhos = new[] { new PartidaReplicada(modo, quemSai, sementePartida), new PartidaReplicada(modo, quemSai, sementePartida) };
            var registro = new List<AcaoOnline>();
            int seq = 0;
            bool pendenteDecisao = false;

            for (int passo = 0; passo < 160 && !aparelhos[0].Modo.Encerrada; passo++)
            {
                int vez = aparelhos[0].Modo.Vez;
                var meu = aparelhos[vez];
                var outro = aparelhos[1 - vez];
                AcaoOnline acao;

                if (pendenteDecisao && rng.NextDouble() < 0.5)
                {
                    string escolha = meu.Modo is ModalidadeBola8 ? Escolha.Arrumar : Escolha.Recusar;
                    int sem = rng.Next(1, 1 << 30);
                    var (dados, prox) = meu.PrepararDecisao(escolha, sem);
                    meu.AplicarDecisao(escolha, sem);
                    Assert.AreEqual(prox, meu.Modo.Vez);
                    acao = new AcaoOnline { Seq = ++seq, Jogador = vez, Tipo = TipoAcao.Decisao, Dados = Json.Obj(Json.Ler(Json.Escrever(dados))) };
                    pendenteDecisao = false;
                }
                else if (meu.Modo.PodeEncerrar && rng.NextDouble() < 0.5)
                {
                    var (prox, venc) = meu.PrepararEncerrar();
                    meu.Modo.Encerrar();
                    Assert.AreEqual(prox, meu.Modo.Vez);
                    Assert.AreEqual(venc.HasValue, meu.Modo.Encerrada);
                    acao = new AcaoOnline { Seq = ++seq, Jogador = vez, Tipo = TipoAcao.Encerrar };
                }
                else if (passo > 30 && rng.NextDouble() < 0.01)
                {
                    int quem = rng.Next(2);
                    aparelhos[quem].Modo.Desistir(quem);
                    acao = new AcaoOnline { Seq = ++seq, Jogador = quem, Tipo = TipoAcao.Desistir };
                    meu = aparelhos[quem]; outro = aparelhos[1 - quem];
                }
                else
                {
                    pendenteDecisao = false;
                    JogadaLocal j;
                    int visada = meu.Modo.VisadaPadrao(meu.Sim);
                    if (rng.NextDouble() < 0.06) j = meu.PrepararTempoEsgotado(visada);
                    else
                    {
                        var alvos = meu.Modo.Alvos(meu.Sim).Where(b => meu.Sim.Bolas[b].NaMesa).ToList();
                        int alvo = alvos.Count > 0 ? alvos[rng.Next(alvos.Count)] : -1;
                        if (meu.Modo is ModalidadeSinuca && alvo > 0 && meu.Modo.PodeVisar(alvo)) visada = alvo;
                        V2? branca = null;
                        if (meu.Modo.BrancaNaMao && rng.NextDouble() < 0.5)
                            branca = new V2((rng.NextDouble() - 0.5) * meu.Modo.Mesa.Largura * 0.8, (rng.NextDouble() - 0.5) * meu.Modo.Mesa.Comprimento * 0.8);
                        var origem = branca ?? meu.Sim.Bolas[0].Pos;
                        double ang = alvo > 0 ? (meu.Sim.Bolas[alvo].Pos - origem).Ang + (rng.NextDouble() - 0.5) * 0.06 : rng.NextDouble() * 2 * Math.PI;
                        int cacapa = meu.Modo.PrecisaCantarCacapa(meu.Sim) ? rng.Next(6) : -1;
                        j = meu.PrepararTacada(branca, visada, cacapa,
                            new Tacada(ang, 0.5 + rng.NextDouble() * 6, (rng.NextDouble() - 0.5) * 0.6, (rng.NextDouble() - 0.5) * 0.6));
                    }
                    var r = AnimarComoATela(meu, j);
                    Assert.AreEqual(0, meu.Divergencias);
                    Assert.AreEqual(j.ProximaVez, meu.Modo.Vez, "a vez prevista no clone = a vez depois da animação");
                    Assert.AreEqual(j.Vencedor.HasValue, meu.Modo.Encerrada);
                    acao = PelaRede(j, ++seq, vez);
                    pendenteDecisao = r.PodeRecusar || r.PodeArrumarDeNovo;
                }

                registro.Add(acao);
                // o outro aparelho recebe pelo JSON
                var recebida = AcaoOnline.De(Json.Obj(Json.Ler(Json.Escrever(new Dictionary<string, object>
                {
                    ["seq"] = acao.Seq, ["jogador"] = acao.Jogador, ["tipo"] = acao.Tipo, ["dados"] = acao.Dados,
                }))));
                outro.AplicarInstantaneo(recebida);
                Assert.AreEqual(meu.Assinatura(), outro.Assinatura(), $"dessincronizou na ação {acao}");
                Assert.AreEqual(0, outro.Divergencias, $"o outro simulou diferente na ação {acao}");
            }

            // terceiro aparelho: abre o jogo no meio e reconstrói do registro
            var c = new PartidaReplicada(modo, quemSai, sementePartida);
            foreach (var a in registro) c.AplicarInstantaneo(a);
            Assert.AreEqual(aparelhos[0].Assinatura(), c.Assinatura(), "reconstrução do registro");
            Assert.Greater(registro.Count, 3);
        }

        // ================================================================== cliente com servidor falso
        sealed class Armazem : IArmazem
        {
            readonly Dictionary<string, string> _d = new Dictionary<string, string>();
            public string Ler(string k) => _d.TryGetValue(k, out var v) ? v : null;
            public void Gravar(string k, string v) => _d[k] = v;
        }

        /// <summary>Servidor em memória com a mesma interface das funções SQL (o suficiente para o cliente).</summary>
        sealed class ServidorFalso
        {
            public sealed class Jogador { public string Id, Segredo, Apelido; public int Rating = 1200; }
            public readonly List<Jogador> Jogadores = new List<Jogador>();
            public readonly List<(string id, string modo)> Fila = new List<(string, string)>();
            public sealed class Partida
            {
                public string Id, Modo; public string[] J = new string[2]; public int Vez, Seq, Semente = 4242, QuemSai;
                public bool Encerrada; public int? Vencedor; public string Motivo; public double Prazo;
                public readonly List<AcaoOnline> Acoes = new List<AcaoOnline>();
            }
            public readonly List<Partida> Partidas = new List<Partida>();
            public double Agora;
            public int ChamadasAgir;

            /// <param name="perderResposta">o servidor executa, mas a resposta se perde</param>
            /// <param name="perderPedido">o pedido nem chega ao servidor</param>
            public Transporte Para(Func<string, bool> perderResposta = null, Func<string, bool> perderPedido = null) => new Transporte(this, perderResposta, perderPedido);

            public sealed class Transporte : ITransporteRpc
            {
                readonly ServidorFalso _s; readonly Func<string, bool> _perder, _perderPedido;
                public readonly List<Action> Pendentes = new List<Action>();
                public Transporte(ServidorFalso s, Func<string, bool> perder, Func<string, bool> perderPedido) { _s = s; _perder = perder; _perderPedido = perderPedido; }
                public void Chamar(string funcao, string corpo, Action<RespostaRpc> fim)
                {
                    if (_perderPedido != null && _perderPedido(funcao)) { Pendentes.Add(() => fim(new RespostaRpc { ErroRede = "sem rede" })); return; }
                    // a resposta chega "depois" (no próximo Entregar), como na rede
                    var args = Json.Obj(Json.Ler(corpo));
                    RespostaRpc r;
                    try { r = new RespostaRpc { Status = 200, Corpo = Json.Escrever(_s.Executar(funcao, args)) }; }
                    catch (InvalidOperationException e) { r = new RespostaRpc { Status = 400, Corpo = Json.Escrever(new Dictionary<string, object> { ["code"] = e.Message, ["message"] = e.Message }) }; }
                    if (_perder != null && _perder(funcao)) r = new RespostaRpc { ErroRede = "tempo esgotado" };
                    Pendentes.Add(() => fim(r));
                }
                public void Entregar() { var l = Pendentes.ToList(); Pendentes.Clear(); foreach (var a in l) a(); }
            }

            Jogador Auth(Dictionary<string, object> a)
            {
                var j = Jogadores.FirstOrDefault(x => x.Id == a.PegarTxt("p_jogador") && x.Segredo == a.PegarTxt("p_segredo"));
                if (j == null) throw new InvalidOperationException("28000");
                return j;
            }

            Dictionary<string, object> PartidaJson(Partida p, string eu) => new Dictionary<string, object>
            {
                ["id"] = p.Id, ["modo"] = p.Modo, ["semente"] = p.Semente, ["quem_sai"] = p.QuemSai, ["vez"] = p.Vez, ["seq"] = p.Seq,
                ["estado"] = p.Encerrada ? "encerrada" : "jogando", ["vencedor"] = p.Vencedor.HasValue ? (object)p.Vencedor.Value : null,
                ["motivo"] = p.Motivo, ["eu"] = p.J[0] == eu ? 0 : 1, ["prazo_ms"] = (p.Prazo - Agora) * 1000,
                ["jogadores"] = new List<object>
                {
                    new Dictionary<string, object> { ["apelido"] = Jogadores.First(x => x.Id == p.J[0]).Apelido, ["rating"] = 1200 },
                    new Dictionary<string, object> { ["apelido"] = Jogadores.First(x => x.Id == p.J[1]).Apelido, ["rating"] = 1200 },
                },
            };

            Dictionary<string, object> StatusFila(Jogador j)
            {
                var p = Partidas.FirstOrDefault(x => !x.Encerrada && x.J.Contains(j.Id));
                if (p != null) return new Dictionary<string, object> { ["estado"] = "pareado", ["partida"] = PartidaJson(p, j.Id) };
                var f = Fila.FirstOrDefault(x => x.id == j.Id);
                if (f.id == null) return new Dictionary<string, object> { ["estado"] = "fora" };
                return new Dictionary<string, object> { ["estado"] = "fila", ["modo"] = f.modo, ["janela"] = 100, ["na_fila"] = Fila.Count(x => x.modo == f.modo) };
            }

            object Executar(string fn, Dictionary<string, object> a)
            {
                switch (fn)
                {
                    case "sinuca_registrar":
                    {
                        var j = new Jogador { Id = Guid.NewGuid().ToString(), Segredo = new string('s', 64), Apelido = a.PegarTxt("p_apelido") };
                        Jogadores.Add(j);
                        return new Dictionary<string, object> { ["id"] = j.Id, ["segredo"] = j.Segredo, ["apelido"] = j.Apelido, ["rating"] = 1200 };
                    }
                    case "sinuca_perfil":
                    {
                        var j = Auth(a);
                        var p = Partidas.FirstOrDefault(x => !x.Encerrada && x.J.Contains(j.Id));
                        return new Dictionary<string, object> { ["id"] = j.Id, ["apelido"] = j.Apelido, ["rating"] = j.Rating, ["partida_ativa"] = p?.Id };
                    }
                    case "sinuca_entrar_fila":
                    {
                        var j = Auth(a);
                        if (!Partidas.Any(x => !x.Encerrada && x.J.Contains(j.Id)))
                        {
                            Fila.RemoveAll(x => x.id == j.Id);
                            var adv = Fila.FirstOrDefault(x => x.modo == a.PegarTxt("p_modo"));
                            if (adv.id != null)
                            {
                                Fila.Remove(adv);
                                Partidas.Add(new Partida { Id = Guid.NewGuid().ToString(), Modo = adv.modo, J = new[] { adv.id, j.Id }, QuemSai = 0, Vez = 0, Prazo = Agora + 51 });
                            }
                            else Fila.Add((j.Id, a.PegarTxt("p_modo")));
                        }
                        return StatusFila(j);
                    }
                    case "sinuca_fila_status": return StatusFila(Auth(a));
                    case "sinuca_sair_fila": { var j = Auth(a); Fila.RemoveAll(x => x.id == j.Id); return StatusFila(j); }
                    case "sinuca_agir":
                    {
                        ChamadasAgir++;
                        var j = Auth(a);
                        var p = Partidas.First(x => x.Id == a.PegarTxt("p_partida"));
                        int eu = p.J[0] == j.Id ? 0 : 1, seq = a.PegarInt("p_seq");
                        var ja = p.Acoes.FirstOrDefault(x => x.Seq == seq);
                        if (ja != null) return new Dictionary<string, object> { ["ok"] = ja.Jogador == eu, ["repetida"] = true, ["erro"] = ja.Jogador == eu ? null : "fora_de_ordem", ["partida"] = PartidaJson(p, j.Id) };
                        if (p.Encerrada) return new Dictionary<string, object> { ["ok"] = false, ["erro"] = "encerrada", ["partida"] = PartidaJson(p, j.Id) };
                        if (seq != p.Seq + 1) return new Dictionary<string, object> { ["ok"] = false, ["erro"] = "fora_de_ordem", ["partida"] = PartidaJson(p, j.Id) };
                        string tipo = a.PegarTxt("p_tipo");
                        if (tipo != TipoAcao.Desistir && p.Vez != eu) return new Dictionary<string, object> { ["ok"] = false, ["erro"] = "nao_e_sua_vez", ["partida"] = PartidaJson(p, j.Id) };
                        p.Acoes.Add(new AcaoOnline { Seq = seq, Jogador = eu, Tipo = tipo, Dados = a.PegarObj("p_dados") });
                        p.Seq = seq; p.Vez = a.PegarInt("p_proxima_vez"); p.Prazo = Agora + 53;
                        if (tipo == TipoAcao.Desistir) { p.Encerrada = true; p.Vencedor = 1 - eu; p.Motivo = "desistencia"; }
                        else if (a.PegarIntOuNulo("p_vencedor") is int v) { p.Encerrada = true; p.Vencedor = v; p.Motivo = "normal"; }
                        return new Dictionary<string, object> { ["ok"] = true, ["partida"] = PartidaJson(p, j.Id) };
                    }
                    case "sinuca_sincronizar":
                    {
                        var j = Auth(a);
                        var p = Partidas.First(x => x.Id == a.PegarTxt("p_partida"));
                        int desde = a.PegarInt("p_desde");
                        return new Dictionary<string, object>
                        {
                            ["partida"] = PartidaJson(p, j.Id),
                            ["acoes"] = p.Acoes.Where(x => x.Seq > desde).Select(x => (object)new Dictionary<string, object>
                                { ["seq"] = x.Seq, ["jogador"] = x.Jogador, ["tipo"] = x.Tipo, ["dados"] = x.Dados }).ToList(),
                            ["mira"] = null, ["adv_online"] = true, ["adv_sem_sinal_ms"] = 0,
                        };
                    }
                    case "sinuca_reivindicar_wo":
                    {
                        var j = Auth(a);
                        var p = Partidas.First(x => x.Id == a.PegarTxt("p_partida"));
                        int eu = p.J[0] == j.Id ? 0 : 1;
                        if (!p.Encerrada && p.Vez != eu && Agora > p.Prazo + 25) { p.Encerrada = true; p.Vencedor = eu; p.Motivo = "wo"; return new Dictionary<string, object> { ["ok"] = true, ["partida"] = PartidaJson(p, j.Id) }; }
                        return new Dictionary<string, object> { ["ok"] = false, ["erro"] = "cedo_demais", ["partida"] = PartidaJson(p, j.Id) };
                    }
                }
                throw new InvalidOperationException("função desconhecida " + fn);
            }
        }

        static void Rodar(ServidorFalso s, double ate, double passo, params (ClienteOnline c, ServidorFalso.Transporte t)[] lados)
        {
            for (; s.Agora < ate; s.Agora += passo)
                foreach (var (c, t) in lados) { c.Tick(s.Agora); t.Entregar(); }
        }

        [Test]
        public void Cliente_Pareia_Joga_ReenviaQuandoARespostaSePerde_ETerminaIgual()
        {
            var s = new ServidorFalso();
            int perdidas = 0;
            var ta = s.Para(fn => fn == "sinuca_agir" && perdidas++ < 2);   // as 2 primeiras respostas de A se perdem
            var tb = s.Para();
            var a = new ClienteOnline(ta, new Armazem());
            var b = new ClienteOnline(tb, new Armazem());
            PartidaReplicada pa = null, pb = null;
            a.AoReconstruir += (info, acoes) => { pa = new PartidaReplicada(info.Modo, info.QuemSai, info.Semente); foreach (var x in acoes) pa.AplicarInstantaneo(x); };
            b.AoReconstruir += (info, acoes) => { pb = new PartidaReplicada(info.Modo, info.QuemSai, info.Semente); foreach (var x in acoes) pb.AplicarInstantaneo(x); };

            a.Iniciar("Ana"); b.Iniciar("Beto");
            Rodar(s, 1, 0.1, (a, ta), (b, tb));
            Assert.AreEqual(FaseOnline.Pronto, a.Fase);
            Assert.AreEqual("Ana", a.Perfil.Apelido);

            a.EntrarNaFila("sinuca");
            Rodar(s, 2, 0.1, (a, ta), (b, tb));
            Assert.AreEqual(FaseOnline.NaFila, a.Fase);
            b.EntrarNaFila("sinuca");
            Rodar(s, 5, 0.1, (a, ta), (b, tb));
            Assert.AreEqual(FaseOnline.EmPartida, a.Fase);
            Assert.AreEqual(FaseOnline.EmPartida, b.Fase);
            Assert.IsNotNull(pa); Assert.IsNotNull(pb);
            Assert.AreEqual(0, a.Partida.Eu); Assert.AreEqual(1, b.Partida.Eu);
            Assert.AreEqual(pa.Assinatura(), pb.Assinatura());

            // A (vez 0) bate; as respostas se perdem duas vezes; o servidor registra uma vez só
            Assert.IsTrue(a.MinhaVez);
            var j = pa.PrepararTacada(null, pa.Modo.VisadaPadrao(pa.Sim), -1, new Tacada(Math.PI / 2, 6.6));
            pa.Sim.Bater(pa.IniciarTacada(j.Dados)); pa.Sim.SimularAteParar(); pa.TerminarTacada(j.Dados);
            a.Enviar(j.Tipo, j.Dados.ParaDict(), j.ProximaVez, j.Vencedor);
            Rodar(s, 12, 0.1, (a, ta), (b, tb));
            Assert.GreaterOrEqual(s.ChamadasAgir, 3, "reenviou");
            Assert.AreEqual(1, s.Partidas[0].Acoes.Count, "registrada uma vez só");
            Assert.IsTrue(b.ProximaAcao(out var recebida));
            Assert.AreEqual(1, recebida.Seq);
            pb.AplicarInstantaneo(recebida);
            Assert.AreEqual(pa.Assinatura(), pb.Assinatura());
            Assert.IsFalse(b.ProximaAcao(out _), "nada repetido");

            // quem está na vez some: o outro ganha por W.O. depois do prazo + folga
            int vez = pa.Modo.Vez;
            var quemEspera = vez == 0 ? b : a;
            bool acabou = false;
            quemEspera.AoEncerrar += p => acabou = true;
            Rodar(s, s.Agora + 90, 0.5, (quemEspera, quemEspera == a ? ta : tb));
            Assert.IsTrue(acabou);
            Assert.AreEqual("wo", s.Partidas[0].Motivo);
            Assert.AreEqual(quemEspera.Partida.Eu, s.Partidas[0].Vencedor);
        }

        [Test]
        public void Cliente_DesistenciaCruzandoComTacada_Reconstroi()
        {
            var s = new ServidorFalso();
            var ta = s.Para(); var tb = s.Para();
            var a = new ClienteOnline(ta, new Armazem());
            var b = new ClienteOnline(tb, new Armazem());
            int reconstrucoesA = 0;
            List<AcaoOnline> ultimas = null;
            a.AoReconstruir += (i, l) => { reconstrucoesA++; ultimas = l; };
            a.Iniciar("Ana"); b.Iniciar("Beto");
            Rodar(s, 1, 0.1, (a, ta), (b, tb));
            a.EntrarNaFila("bola8"); Rodar(s, 2, 0.1, (a, ta), (b, tb));
            b.EntrarNaFila("bola8"); Rodar(s, 4, 0.1, (a, ta), (b, tb));
            Assert.AreEqual(1, reconstrucoesA);

            // B desiste fora da vez; A manda uma tacada que chega depois
            b.Desistir();
            tb.Entregar();
            a.Enviar(TipoAcao.Tacada, new Dictionary<string, object> { ["a"] = 0.0, ["vel"] = 1.0 }, 1);
            Rodar(s, 8, 0.1, (a, ta), (b, tb));
            Assert.AreEqual(2, reconstrucoesA, "a tacada foi recusada: A reconstrói a partida");
            Assert.AreEqual(TipoAcao.Desistir, ultimas.Last().Tipo);
            Assert.IsTrue(a.Partida.Encerrada);
            Assert.AreEqual(0, a.Partida.Vencedor);
        }

        [Test]
        public void Cliente_DesistiuENovaPartidaNaHora_NaoVoltaParaAAbandonada()
        {
            var s = new ServidorFalso();
            int perdas = 0;
            var ta = s.Para(); var tb = s.Para(perderPedido: fn => fn == "sinuca_agir" && perdas++ < 1);   // a 1ª desistência de B nem chega
            var a = new ClienteOnline(ta, new Armazem());
            var b = new ClienteOnline(tb, new Armazem());
            string partidaB = null;
            b.AoReconstruir += (i, l) => partidaB = i.Id;
            a.Iniciar("Ana"); b.Iniciar("Beto");
            Rodar(s, 1, 0.1, (a, ta), (b, tb));
            a.EntrarNaFila("bola8"); Rodar(s, 2, 0.1, (a, ta), (b, tb));
            b.EntrarNaFila("bola8"); Rodar(s, 4, 0.1, (a, ta), (b, tb));
            string abandonada = partidaB;
            Assert.IsNotNull(abandonada);

            b.Desistir();
            b.Largar();
            b.EntrarNaFila("bola8");      // na mesma hora: o servidor ainda acha que B está jogando
            tb.Entregar();
            Assert.IsFalse(s.Partidas[0].Encerrada, "(o cenário: a desistência ainda não chegou)");
            Rodar(s, 12, 0.1, (a, ta), (b, tb));
            Assert.AreEqual(abandonada, partidaB, "não reconstruiu a partida abandonada");
            Assert.AreEqual(FaseOnline.NaFila, b.Fase, "B ficou na fila esperando outro adversário");
            Assert.IsTrue(s.Partidas[0].Encerrada && s.Partidas[0].Motivo == "desistencia");
            Assert.IsTrue(s.Fila.Any(x => x.modo == "bola8"), "B entrou de verdade na fila depois que a desistência registrou");
        }
    }
}
