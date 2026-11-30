using System;
using System.Linq;
using NUnit.Framework;
using Sinuca.Core;

namespace Sinuca.Tests
{
    public class Bola8Tests
    {
        EspecMesa _mesa;
        Simulador _sim;
        Partida8 _p;

        [SetUp]
        public void Montar()
        {
            _mesa = EspecMesa.Pool();
            _sim = new Simulador(_mesa, null, 16);
            _p = new Partida8(_mesa, quemSai: 0);
            _p.ArrumarTriangulo(_sim, semente: 3);
        }

        RelatorioTacada Rel(int primeiro, int[] caiu = null, int[] tabela = null, int[] tabelaNaSaida = null)
        {
            var r = new RelatorioTacada { PrimeiroContato = primeiro };
            foreach (var b in caiu ?? new int[0]) { r.Encacapadas.Add(b); _sim.Retirar(b); _sim.Bolas[b].Cacapa = 2; }
            foreach (var b in tabela ?? new[] { primeiro }) if (b >= 0) r.TabelaDepoisDoContato.Add(b);
            foreach (var b in tabelaNaSaida ?? new int[0]) r.BolasQueTocaramTabela.Add(b);
            return r;
        }

        void SaidaValidaSemBola() => _p.Julgar(Rel(1, tabelaNaSaida: new[] { 1, 2, 3, 4 }), _sim);

        [Test]
        public void TrianguloTemQuinzeBolasSemSobreporComAOitoNoMeio()
        {
            for (int b = 0; b <= 15; b++) Assert.IsTrue(_sim.Bolas[b].NaMesa, $"bola {b}");
            double d = 2 * _mesa.RaioBola;
            for (int i = 0; i < 16; i++)
                for (int j = i + 1; j < 16; j++)
                    Assert.That((_sim.Bolas[i].Pos - _sim.Bolas[j].Pos).Len, Is.GreaterThanOrEqualTo(d - 1e-9));
            // a 8 no meio da terceira fileira: em cima da linha longitudinal
            Assert.That(Math.Abs(_sim.Bolas[8].Pos.X), Is.LessThan(1e-9));
            Assert.That(_sim.Bolas[0].Pos.Y, Is.LessThan(_mesa.YLinhaCabeceira));
        }

        [Test]
        public void SaidaDeVerdadeEspalhaAsBolasSemSobreposicao()
        {
            var t = new Tacada((_mesa.PontoDoPe - _sim.Bolas[0].Pos).Ang, 8.0);
            _sim.Bater(t);
            var rel = _sim.SimularAteParar();
            Assert.That(rel.BolasQueTocaramTabela.Count + rel.Encacapadas.Count, Is.GreaterThanOrEqualTo(4), "saída forte tem de ser válida");
            for (int i = 0; i < 16; i++)
                for (int j = i + 1; j < 16; j++)
                    if (_sim.Bolas[i].NaMesa && _sim.Bolas[j].NaMesa)
                        Assert.That((_sim.Bolas[i].Pos - _sim.Bolas[j].Pos).Len, Is.GreaterThan(2 * _mesa.RaioBola - 0.001));
        }

        [Test]
        public void SaidaIlegalDaOpcaoDeArrumarDeNovo()
        {
            var d = _p.Julgar(Rel(1, tabelaNaSaida: new[] { 1, 2 }), _sim);
            Assert.AreEqual(Falta8.SaidaIlegal, d.Falta);
            Assert.AreEqual(1, _p.Vez);
            Assert.IsTrue(_p.PodeArrumarDeNovo);
            _p.ArrumarDeNovo(_sim, 9);
            Assert.IsTrue(_p.Saida);
            Assert.AreEqual(1, _p.QuemSaiu);
        }

        [Test]
        public void BrancaNaCacapaNaSaidaDaBrancaNaMaoAtrasDaLinha()
        {
            var d = _p.Julgar(Rel(1, new[] { 0 }, tabelaNaSaida: new[] { 1, 2, 3, 4 }), _sim);
            Assert.AreEqual(Falta8.BrancaEncacapada, d.Falta);
            Assert.IsTrue(_p.BrancaNaMao && _p.SoAtrasDaCabeceira);
            var pos = _p.PosicionarBranca(_sim, new V2(0, 0.5));
            Assert.That(pos.Y, Is.LessThanOrEqualTo(_mesa.YLinhaCabeceira + 1e-9));
        }

        [Test]
        public void OitoNaSaidaVoltaAoPontoDoPe()
        {
            var d = _p.Julgar(Rel(1, new[] { 8 }, tabelaNaSaida: new[] { 1, 2, 3, 4 }), _sim);
            Assert.AreEqual(Fase.EmJogo, _p.Fase);
            Assert.IsTrue(_sim.Bolas[8].NaMesa);
            Assert.IsTrue(d.ContinuaJogando);
        }

        [Test]
        public void MesaAbertaPrimeiraBolaQueCaiDefineOGrupo()
        {
            SaidaValidaSemBola();
            Assert.IsTrue(_p.Aberta);
            var d = _p.Julgar(Rel(12, new[] { 12, 3 }), _sim);
            Assert.AreEqual(Falta8.Nenhuma, d.Falta);
            Assert.IsTrue(d.GrupoDefinido);
            Assert.AreEqual(Grupo.Listradas, _p.Grupos[1]);
            Assert.AreEqual(Grupo.Lisas, _p.Grupos[0]);
            Assert.IsTrue(d.ContinuaJogando);
        }

        [Test]
        public void MesaAbertaTocarAOitoPrimeiroEFalta()
        {
            SaidaValidaSemBola();
            var d = _p.Julgar(Rel(8), _sim);
            Assert.AreEqual(Falta8.BolaErrada, d.Falta);
            Assert.IsFalse(_p.BrancaNaMao, "falta sem a branca cair: a branca fica onde parou");
            Assert.AreEqual(0, _p.Vez);
        }

        [Test]
        public void BrancaNaCacapaDaBrancaNaMaoNaMesaToda()
        {
            SaidaValidaSemBola();
            var d = _p.Julgar(Rel(3, new[] { 0 }), _sim);
            Assert.IsTrue(_p.BrancaNaMao);
            Assert.IsFalse(_p.SoAtrasDaCabeceira);
        }

        [Test]
        public void TocarBolaDoOutroGrupoEFalta()
        {
            SaidaValidaSemBola();
            _p.Julgar(Rel(12, new[] { 12 }), _sim);          // jogador 1 fica com as listradas
            var d = _p.Julgar(Rel(3), _sim);                // jogador 1 toca uma lisa
            Assert.AreEqual(Falta8.BolaErrada, d.Falta);
            Assert.AreEqual(0, _p.Vez);
        }

        [Test]
        public void SemBolaNaTabelaDepoisDoContatoEFalta()
        {
            SaidaValidaSemBola();
            var d = _p.Julgar(Rel(3, tabela: new int[0]), _sim);
            Assert.AreEqual(Falta8.SemTabela, d.Falta);
        }

        void LimparGrupo(Grupo g) { for (int b = 1; b <= 15; b++) if (Partida8.DoGrupo(b, g)) _sim.Retirar(b); }

        [Test]
        public void OitoComGrupoLimpoNaCacapaCantadaGanha()
        {
            SaidaValidaSemBola();
            _p.Julgar(Rel(12, new[] { 12 }), _sim);   // 1: listradas
            LimparGrupo(Grupo.Listradas);
            Assert.IsTrue(_p.NaOito(_sim));
            CollectionAssert.AreEqual(new[] { 8 }, _p.Alvos(_sim).ToArray());
            var d = _p.Julgar(Rel(8, new[] { 8 }), _sim, cacapaCantada: 2);
            Assert.IsTrue(d.FimDePartida);
            Assert.AreEqual(1, d.Vencedor);
        }

        [Test]
        public void OitoNaCacapaErradaPerde()
        {
            SaidaValidaSemBola();
            _p.Julgar(Rel(12, new[] { 12 }), _sim);
            LimparGrupo(Grupo.Listradas);
            var d = _p.Julgar(Rel(8, new[] { 8 }), _sim, cacapaCantada: 4);
            Assert.AreEqual(0, d.Vencedor);
        }

        [Test]
        public void OitoAntesDaHoraPerde()
        {
            SaidaValidaSemBola();
            _p.Julgar(Rel(12, new[] { 12 }), _sim);
            var d = _p.Julgar(Rel(13, new[] { 13, 8 }), _sim);
            Assert.IsTrue(d.FimDePartida);
            Assert.AreEqual(0, d.Vencedor);
        }

        [Test]
        public void OitoComBrancaNaCacapaPerde()
        {
            SaidaValidaSemBola();
            _p.Julgar(Rel(12, new[] { 12 }), _sim);
            LimparGrupo(Grupo.Listradas);
            var d = _p.Julgar(Rel(8, new[] { 8, 0 }), _sim, cacapaCantada: 2);
            Assert.AreEqual(0, d.Vencedor);
        }

        [Test]
        public void UltimaBolaDoGrupoCaindoNaoDeixaJogarNaOitoNaMesmaTacada()
        {
            SaidaValidaSemBola();
            _p.Julgar(Rel(12, new[] { 12 }), _sim);
            for (int b = 9; b <= 15; b++) if (b != 15) _sim.Retirar(b);
            // a última listrada cai junto com a 8: a 8 caiu antes de o grupo estar limpo → derrota
            var d = _p.Julgar(Rel(15, new[] { 15, 8 }), _sim, cacapaCantada: 2);
            Assert.AreEqual(0, d.Vencedor);
        }
    }
}
