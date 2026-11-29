using NUnit.Framework;
using Sinuca.Core;

namespace Sinuca.Tests
{
    public class RegrasTests
    {
        EspecMesa _mesa;
        Simulador _sim;
        Partida _p;

        [SetUp]
        public void Montar()
        {
            _mesa = new EspecMesa();
            _sim = new Simulador(_mesa);
            _p = new Partida(_mesa, quemSai: 0);
            _p.ArrumarSaida(_sim);
        }

        RelatorioTacada Rel(int primeiro, params int[] caiu)
        {
            var r = new RelatorioTacada { PrimeiroContato = primeiro };
            foreach (var b in caiu) { r.Encacapadas.Add(b); _sim.Retirar(b); }
            return r;
        }

        void SaidaValida() { var d = _p.Julgar(1, Rel(1), _sim); Assert.IsFalse(d.RepeteSaida); }

        [Test]
        public void SaidaValidaPassaAVez()
        {
            SaidaValida();
            Assert.AreEqual(1, _p.Vez);
            Assert.AreEqual(Etapa.DaVezOuCastigo, _p.Etapa);
            Assert.AreEqual(0, _p.Placar[0] + _p.Placar[1]);
            Assert.IsFalse(_p.BrancaNaMao, "depois da saída a branca joga de onde parou");
        }

        [Test]
        public void SaidaComVermelhaEncacapadaRepeteSemPenalidade()
        {
            var d = _p.Julgar(1, Rel(1, 1), _sim);
            Assert.IsTrue(d.RepeteSaida);
            Assert.AreEqual(0, _p.Vez);
            Assert.AreEqual(0, _p.Placar[1]);
            Assert.IsTrue(_sim.Bolas[1].NaMesa, "a vermelha volta à marca");
        }

        [Test]
        public void SaidaComFaltaRepeteSemPenalidade()
        {
            var d = _p.Julgar(1, Rel(-1), _sim);
            Assert.IsTrue(d.RepeteSaida);
            Assert.AreEqual(0, _p.Placar[1]);
        }

        [Test]
        public void ConverterDaVezTiraDaMesaEDaColoridaLivre()
        {
            SaidaValida();
            var d = _p.Julgar(1, Rel(1, 1), _sim);
            Assert.AreEqual(1, d.PontosJogador);
            Assert.IsTrue(d.ContinuaJogando);
            Assert.IsFalse(_p.EmJogo.Contains(1));
            Assert.AreEqual(2, _p.BolaDaVez);
            Assert.AreEqual(Etapa.ColoridaLivre, _p.Etapa);
            Assert.IsFalse(_p.ComCastigo(7), "colorida depois da da vez é livre");
        }

        [Test]
        public void ColoridaLivreConvertidaVoltaAMarca()
        {
            SaidaValida();
            _p.Julgar(1, Rel(1, 1), _sim);
            var d = _p.Julgar(7, Rel(7, 7), _sim);
            Assert.AreEqual(1 + 7, _p.Placar[1]);
            Assert.IsTrue(_sim.Bolas[7].NaMesa);
            Assert.AreEqual(_mesa.Marca(7), _sim.Bolas[7].Pos);
            Assert.AreEqual(Etapa.DaVezOuCastigo, _p.Etapa);
            Assert.IsTrue(_p.ComCastigo(6), "a segunda colorida é com castigo");
        }

        [Test]
        public void ColoridaLivreErradaSoPassaAVezComRecusa()
        {
            SaidaValida();
            _p.Julgar(1, Rel(1, 1), _sim);
            var d = _p.Julgar(7, Rel(7), _sim);
            Assert.AreEqual(Falta.Nenhuma, d.Falta);
            Assert.AreEqual(0, _p.Vez);
            Assert.IsTrue(d.PodeRecusar, "jogou colorida sem encaçapar: o outro pode recusar (Art. 4º, 1b)");
        }

        [Test]
        public void CastigoNaoConvertidoDaSetePontos()
        {
            SaidaValida();
            var d = _p.Julgar(5, Rel(5), _sim); // começou a vez por colorida (castigo) e errou
            Assert.AreEqual(Falta.CastigoNaoConvertido, d.Falta);
            Assert.AreEqual(7, _p.Placar[0]);
            Assert.AreEqual(0, _p.Vez);
            Assert.IsTrue(_p.RecusaDisponivel);
        }

        [Test]
        public void CastigoConvertidoObrigaADaVez()
        {
            SaidaValida();
            _p.Julgar(5, Rel(5, 5), _sim);
            Assert.AreEqual(5, _p.Placar[1]);
            Assert.AreEqual(Etapa.SoDaVez, _p.Etapa);
            CollectionAssert.AreEqual(new[] { 1 }, _p.Visaveis());
            Assert.IsTrue(_sim.Bolas[5].NaMesa);
        }

        [Test]
        public void BrancaEncacapadaEFaltaComBolaNaMao()
        {
            SaidaValida();
            var d = _p.Julgar(1, Rel(1, 0), _sim);
            Assert.AreEqual(Falta.BrancaEncacapada, d.Falta);
            Assert.AreEqual(7, _p.Placar[0]);
            Assert.IsTrue(_p.BrancaNaMao);
            Assert.IsTrue(_mesa.DentroDoD(_sim.Bolas[0].Pos));
        }

        [Test]
        public void DuasBolasNaMesmaTacadaEFaltaEAmbasVoltam()
        {
            SaidaValida();
            var d = _p.Julgar(1, Rel(1, 1, 3), _sim);
            Assert.AreEqual(Falta.DuasOuMaisBolas, d.Falta);
            Assert.AreEqual(7, d.PontosAdversario);
            Assert.IsTrue(_p.EmJogo.Contains(1), "a da vez encaçapada com falta volta");
            Assert.IsTrue(_sim.Bolas[1].NaMesa && _sim.Bolas[3].NaMesa);
        }

        [Test]
        public void TocarOutraBolaPrimeiroEFalta()
        {
            SaidaValida();
            var d = _p.Julgar(1, Rel(4), _sim);
            Assert.AreEqual(Falta.TocouBolaErrada, d.Falta);
        }

        [Test]
        public void PenasNaoSomam()
        {
            SaidaValida();
            var d = _p.Julgar(5, Rel(3, 0, 3), _sim); // castigo, bola errada, branca e outra bola: só 7
            Assert.AreEqual(7, d.PontosAdversario);
            Assert.AreEqual(7, _p.Placar[0]);
        }

        [Test]
        public void MarcaOcupadaUsaAMarcaDaMaiorLivre()
        {
            SaidaValida();
            // pôe a branca em cima da marca da preta, encaçapa a preta como colorida livre
            _p.Julgar(1, Rel(1, 1), _sim);
            _sim.Colocar(0, _mesa.Marca(7));
            _p.Julgar(7, Rel(7, 7), _sim);
            Assert.AreEqual(_mesa.PontoNeutro, _sim.Bolas[7].Pos, "sem marca maior livre: ponto neutro");

            // rosa com a marca ocupada vai para a marca livre da preta? A preta está no neutro e a marca dela livre.
            _sim.Colocar(0, _mesa.Marca(6));
            _p.Julgar(2, Rel(2, 2), _sim);           // da vez (amarela)
            _p.Julgar(6, Rel(6, 6), _sim);           // colorida livre: rosa
            Assert.AreEqual(_mesa.Marca(7), _sim.Bolas[6].Pos);
        }

        [Test]
        public void RecusaDevolveAVez()
        {
            SaidaValida();
            _p.Julgar(1, Rel(4), _sim); // falta do jogador 1
            Assert.AreEqual(0, _p.Vez);
            _p.Recusar();
            Assert.AreEqual(1, _p.Vez);
            Assert.IsFalse(_p.RecusaDisponivel, "quem recebeu a recusa não pode recusar de volta");
        }

        [Test]
        public void PartidaAcabaQuandoAPretaSaiComVantagem()
        {
            SaidaValida();
            // jogador 1 limpa a mesa só com bolas da vez
            for (int v = 1; v <= 7; v++)
            {
                if (_p.Fase == Fase.Encerrada) break;
                _p.Julgar(v, Rel(v, v), _sim);
                if (_p.Fase == Fase.Encerrada) break;
                // depois da da vez ele está em ColoridaLivre; joga a próxima da vez como "colorida"?
                // não: aqui ele erra de propósito a colorida e o adversário erra de volta, para seguir só com da vez
                if (_p.Etapa == Etapa.ColoridaLivre && _p.Fase == Fase.EmJogo && v < 7)
                {
                    _p.Julgar(_p.BolaDaVez, Rel(_p.BolaDaVez), _sim); // erra (livre)
                    if (_p.Fase == Fase.EmJogo) _p.Julgar(_p.BolaDaVez, Rel(_p.BolaDaVez), _sim); // adversário erra
                }
            }
            Assert.AreEqual(Fase.Encerrada, _p.Fase);
            Assert.AreEqual(1, _p.Vencedor);
        }

        [Test]
        public void DiferencaImpossivelComAPretaDaVezEncerra()
        {
            SaidaValida();
            // tira 1..6 de jogo com o jogador 1 e deixa a diferença em 21 com a preta da vez
            for (int v = 1; v <= 6; v++)
            {
                _p.Julgar(v, Rel(v, v), _sim);
                if (_p.Fase == Fase.Encerrada) break;
                if (v < 6) { _p.Julgar(_p.BolaDaVez, Rel(_p.BolaDaVez), _sim); _p.Julgar(_p.BolaDaVez, Rel(_p.BolaDaVez), _sim); }
            }
            // 21 a 0 com a preta da vez e diferença > 7: a rosa saiu na vez do líder → pode encerrar
            Assert.AreEqual(21, _p.Placar[1]);
            Assert.IsTrue(_p.EncerramentoDisponivel);
            _p.Encerrar();
            Assert.AreEqual(1, _p.Vencedor);
        }

        void Converter(int jogador, int v)
        {
            // erra (sem falta) até chegar a vez do jogador no começo de uma tacada contínua
            int guarda = 0;
            while (!(_p.Vez == jogador && _p.Etapa == Etapa.DaVezOuCastigo) && guarda++ < 10)
                _p.Julgar(_p.BolaDaVez, Rel(_p.BolaDaVez), _sim);
            _p.Julgar(v, Rel(v, v), _sim);
        }

        [Test]
        public void EmpateVaiParaComplementarSoComAPreta()
        {
            SaidaValida();
            // 1: 1+2+4+7 = 14 · 0: 3+5+6 = 14
            Converter(1, 1); Converter(1, 2); Converter(0, 3); Converter(1, 4);
            Converter(0, 5); Converter(0, 6); Converter(1, 7);
            Assert.AreEqual(14, _p.Placar[0]);
            Assert.AreEqual(14, _p.Placar[1]);
            Assert.AreEqual(Fase.EmJogo, _p.Fase);
            Assert.IsTrue(_p.Complementar);
            Assert.AreEqual(Etapa.Saida, _p.Etapa);
            CollectionAssert.AreEqual(new[] { 7 }, _p.EmJogo);
            _p.ArrumarSaida(_sim);
            Assert.IsTrue(_sim.Bolas[7].NaMesa);
            Assert.IsFalse(_sim.Bolas[1].NaMesa);
        }

        [Test]
        public void DaVezLogoDepoisDaDaVezContaComoColorida()
        {
            SaidaValida();
            _p.Julgar(1, Rel(1, 1), _sim);   // da vez: sai
            _p.Julgar(2, Rel(2, 2), _sim);   // a amarela agora conta como colorida (Art. 1º, 10) e volta
            Assert.AreEqual(3, _p.Placar[1]);
            Assert.IsTrue(_sim.Bolas[2].NaMesa);
            Assert.IsTrue(_p.EmJogo.Contains(2));
        }

        [Test]
        public void SinucaTotalAtrasDeOutraBola()
        {
            var s = new Simulador(_mesa);
            s.Colocar(0, new V2(0, -0.5));
            s.Colocar(4, new V2(0, -0.35));
            s.Colocar(1, new V2(0, -0.1));
            Assert.AreEqual(TipoSinuca.Total, AnaliseSinuca.Avaliar(s, _mesa, 1));
            s.Colocar(4, new V2(0.06, -0.35));
            Assert.AreEqual(TipoSinuca.Parcial, AnaliseSinuca.Avaliar(s, _mesa, 1));
            s.Colocar(4, new V2(0.3, -0.35));
            Assert.AreEqual(TipoSinuca.Nenhuma, AnaliseSinuca.Avaliar(s, _mesa, 1));
        }
    }
}
