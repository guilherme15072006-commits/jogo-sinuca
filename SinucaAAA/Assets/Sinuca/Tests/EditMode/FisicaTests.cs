using System;
using NUnit.Framework;
using Sinuca.Core;

namespace Sinuca.Tests
{
    public class FisicaTests
    {
        EspecMesa _mesa;
        ParametrosFisica _p;

        [SetUp]
        public void Montar() { _mesa = new EspecMesa(); _p = new ParametrosFisica(); }

        Simulador SoBranca(V2 pos)
        {
            var s = new Simulador(_mesa, _p);
            s.Colocar(0, pos);
            return s;
        }

        const double Frente = Math.PI / 2; // +Y: do D para a preta

        [Test]
        public void BolaRolandoParaNaDistanciaTeorica()
        {
            // rolamento natural (taco a 0,4 R acima do centro): d = v² / (2 μr g)
            var s = SoBranca(new V2(0, -1.15));
            s.Bater(new Tacada(Frente, 0.8, 0, 0.4));
            double v = s.Bolas[0].Vel.Len;   // bater acima do centro gasta parte do golpe em giro
            s.SimularAteParar();
            double andou = s.Bolas[0].Pos.Y + 1.15;
            double esperado = v * v / (2 * _p.AtritoRolamento * _p.G);
            Assert.That(andou, Is.EqualTo(esperado).Within(esperado * 0.03), $"andou {andou:0.000} m");
        }

        [Test]
        public void TacadaNoCentroDeslizaEPassaARolarComCincoSetimos()
        {
            var s = SoBranca(new V2(0, -1.15));
            double v0 = 1.0;
            s.Bater(new Tacada(Frente, v0));
            Assert.AreEqual(EstadoMovimento.Deslizando, s.Bolas[0].Estado);
            // tempo de deslize: t = 2 v0 / (7 μs g)
            double ts = 2 * v0 / (7 * _p.AtritoDeslize * _p.G);
            while (s.Tempo < ts + 0.01) s.Passo();
            Assert.AreEqual(EstadoMovimento.Rolando, s.Bolas[0].Estado);
            double esperado = 5.0 / 7.0 * v0 - _p.AtritoRolamento * _p.G * (s.Tempo - ts);
            Assert.That(s.Bolas[0].Vel.Len, Is.EqualTo(esperado).Within(0.01));
        }

        [Test]
        public void BatidaSecaDeFrentePara()
        {
            // bola deslizando bate de frente: a branca quase para e a visada sai com quase toda a velocidade
            var s = SoBranca(new V2(0, -0.30));
            s.Colocar(1, new V2(0, -0.15));
            s.Bater(new Tacada(Frente, 3.0)); // no centro, perto: chega ainda deslizando, quase sem rolar
            int passos = 0;
            while (s.Relatorio.PrimeiroContato < 0 && passos++ < 20000) s.Passo();
            Assert.AreEqual(1, s.Relatorio.PrimeiroContato);
            double contato = s.Bolas[0].Pos.Y;
            // olha 0,5 s depois do choque (antes de a vermelha voltar da tabela)
            double t0 = s.Tempo;
            while (s.Tempo < t0 + 0.5) s.Passo();
            double branca = s.Bolas[0].Pos.Y - contato;
            Assert.That(System.Math.Abs(branca), Is.LessThan(0.12), $"branca andou {branca:0.000} m depois do choque");
            Assert.That(s.Bolas[0].Vel.Len, Is.LessThan(0.3));
            Assert.That(s.Bolas[1].Pos.Y, Is.GreaterThan(0.3));
        }

        [Test]
        public void CorteDeslizandoSaiANoventaGraus()
        {
            // regra dos 90°: no corte com a branca deslizando, as duas saem perpendiculares (±10° pelo throw/restituição)
            var s = SoBranca(new V2(0, -0.40));
            var alvo = new V2(0, -0.20);
            s.Colocar(1, alvo);
            // mira um corte de 30°: fantasma deslocada
            var dirCorte = V2.Angulo(Frente + 30 * Math.PI / 180);
            var fantasma = alvo - dirCorte * (2 * _mesa.RaioBola);
            var dir = (fantasma - s.Bolas[0].Pos);
            s.Bater(new Tacada(dir.Ang, 2.5, 0, -0.2));
            while (s.Relatorio.PrimeiroContato < 0) s.Passo();
            for (int i = 0; i < 4; i++) s.Passo();
            var vb = s.Bolas[0].Vel; var vo = s.Bolas[1].Vel;
            double ang = Math.Acos(vb.Norm.Dot(vo.Norm)) * 180 / Math.PI;
            Assert.That(ang, Is.EqualTo(90).Within(10), $"ângulo entre as bolas {ang:0.0}°");
            // a visada sai perto da linha dos centros (o throw desvia poucos graus)
            double desvio = Math.Acos(vo.Norm.Dot(dirCorte)) * 180 / Math.PI;
            Assert.That(desvio, Is.LessThan(4), $"throw de {desvio:0.0}°");
        }

        [Test]
        public void BolaRetaEntraNaCacapaDeCanto()
        {
            var cp = _mesa.Cacapas[3]; // canto de cima, à direita
            var alvo = cp.CentroBoca - cp.Fora * 0.4;
            var s = SoBranca(alvo - cp.Fora * 0.5);
            s.Colocar(1, alvo);
            s.Bater(new Tacada(cp.Fora.Ang, 2.0));
            var rel = s.SimularAteParar();
            CollectionAssert.Contains(rel.Encacapadas, 1);
            Assert.IsFalse(s.Bolas[1].NaMesa);
        }

        [Test]
        public void EfeitoDireitaVoltaParaDireitaNaTabela()
        {
            // bola reta na tabela de cima com efeito à direita: volta puxando para +X (direita de quem bate)
            var s = SoBranca(new V2(0, 0.6));
            s.Bater(new Tacada(Frente, 1.5, 0.45, 0));
            int passos = 0;
            while (s.Bolas[0].Vel.Y >= 0 && passos++ < 100000) s.Passo();
            for (int i = 0; i < 400; i++) s.Passo();
            Assert.That(s.Bolas[0].Vel.X, Is.GreaterThan(0.02), $"vel depois da tabela {s.Bolas[0].Vel}");
        }

        [Test]
        public void PuxadaVoltaDepoisDoChoque()
        {
            var s = SoBranca(new V2(0, -0.6));
            s.Colocar(1, new V2(0, -0.3));
            s.Bater(new Tacada(Frente, 3.0, 0, -0.5));
            while (s.Relatorio.PrimeiroContato < 0) s.Passo();
            double contato = s.Bolas[0].Pos.Y, menor = contato;
            while (s.Passo()) menor = System.Math.Min(menor, s.Bolas[0].Pos.Y);
            Assert.That(contato - menor, Is.GreaterThan(0.15), $"a branca voltou só {contato - menor:0.000} m com a puxada");
        }

        [Test]
        public void SeguidaAcompanhaDepoisDoChoque()
        {
            var s = SoBranca(new V2(0, -0.6));
            s.Colocar(1, new V2(0, -0.3));
            s.Bater(new Tacada(Frente, 1.5, 0, 0.45));
            while (s.Relatorio.PrimeiroContato < 0) s.Passo();
            double contato = s.Bolas[0].Pos.Y;
            s.SimularAteParar();
            Assert.That(s.Bolas[0].Pos.Y - contato, Is.GreaterThan(0.15), "a branca deveria seguir a bola");
        }

        [Test]
        public void MesmaTacadaMesmoResultado()
        {
            Simulador Rodar()
            {
                var s = SoBranca(_mesa.PontoNeutro + new V2(0.05, 0.1));
                for (int v = 1; v <= 7; v++) s.Colocar(v, _mesa.Marca(v));
                s.Bater(new Tacada(1.2, 6.5, 0.2, 0.3));
                s.SimularAteParar();
                return s;
            }
            var a = Rodar(); var b = Rodar();
            for (int i = 0; i < 8; i++) Assert.AreEqual(a.Bolas[i].Pos, b.Bolas[i].Pos);
        }

        [Test]
        public void TacadaForteTerminaSemBolasSobrepostasNemFora()
        {
            var rng = new Random(7);
            for (int k = 0; k < 15; k++)
            {
                var s = SoBranca(_mesa.PontoNeutro + new V2(0, 0.1));
                for (int v = 1; v <= 7; v++) s.Colocar(v, _mesa.Marca(v));
                s.Bater(new Tacada(rng.NextDouble() * Math.PI * 2, 7.0, rng.NextDouble() - 0.5, rng.NextDouble() - 0.5));
                s.SimularAteParar();
                Assert.That(s.Tempo, Is.LessThan(_p.TempoMaximo), "a simulação tem de parar sozinha");
                for (int i = 0; i < 8; i++)
                {
                    if (!s.Bolas[i].NaMesa) continue;
                    Assert.That(Math.Abs(s.Bolas[i].Pos.X), Is.LessThanOrEqualTo(_mesa.MeioW + 0.001), $"bola {i} fora em X");
                    Assert.That(Math.Abs(s.Bolas[i].Pos.Y), Is.LessThanOrEqualTo(_mesa.MeioL + 0.001), $"bola {i} fora em Y");
                    for (int j = i + 1; j < 8; j++)
                        if (s.Bolas[j].NaMesa)
                            Assert.That((s.Bolas[i].Pos - s.Bolas[j].Pos).Len, Is.GreaterThan(2 * _mesa.RaioBola - 0.001));
                }
            }
        }

        [Test]
        public void EnergiaNuncaAumenta()
        {
            var s = SoBranca(_mesa.PontoNeutro + new V2(0, 0.1));
            for (int v = 1; v <= 7; v++) s.Colocar(v, _mesa.Marca(v));
            s.Bater(new Tacada(Math.PI / 2 + 0.01, 6.0, 0.3, 0.2));
            double R = _mesa.RaioBola;
            double E() { double e = 0; foreach (var b in s.Bolas) if (b.NaMesa) e += 0.5 * b.Vel.Len2 + 0.5 * 0.4 * R * R * b.W.Dot(b.W); return e; }
            double ant = E();
            while (s.Passo())
            {
                double e = E();
                Assert.That(e, Is.LessThanOrEqualTo(ant * 1.0001 + 1e-9), $"energia subiu em t={s.Tempo:0.000}");
                ant = e;
            }
        }

        double ThrowNoCorte(double velocidade)
        {
            var s = SoBranca(new V2(0, -0.40));
            var alvo = new V2(0, -0.20);
            s.Colocar(1, alvo);
            var dirCorte = V2.Angulo(Frente + 30 * Math.PI / 180);
            var fantasma = alvo - dirCorte * (2 * _mesa.RaioBola);
            s.Bater(new Tacada((fantasma - s.Bolas[0].Pos).Ang, velocidade, 0, -0.2));
            while (s.Relatorio.PrimeiroContato < 0) s.Passo();
            for (int i = 0; i < 4; i++) s.Passo();
            return Math.Acos(s.Bolas[1].Vel.Norm.Dot(dirCorte)) * 180 / Math.PI;
        }

        [Test]
        public void CorteLentoJogaMaisQueCorteRapido()
        {
            double lento = ThrowNoCorte(0.6), rapido = ThrowNoCorte(5.0);
            Assert.That(lento, Is.GreaterThan(rapido + 0.5), $"throw lento {lento:0.00}° · rápido {rapido:0.00}°");
            Assert.That(lento, Is.InRange(1.5, 6.0));
        }

        double VoltaDaTabela(double v)
        {
            var s = SoBranca(new V2(0.2, 0.9));
            s.Bater(new Tacada(Frente, v, 0, 0.4));   // rolando
            while (s.Bolas[0].Vel.Y >= 0) s.Passo();
            for (int i = 0; i < 20; i++) s.Passo();
            return s.Bolas[0].Vel.Len;
        }

        [Test]
        public void TabelaDevolveMenosNaPancadaForte()
        {
            // compara a velocidade de volta logo depois da tabela, relativa à de chegada
            double fracaoLenta = VoltaDaTabela(0.8) / 0.8, fracaoForte = VoltaDaTabela(5.0) / 5.0;
            Assert.That(fracaoForte, Is.LessThan(fracaoLenta), $"lenta {fracaoLenta:0.00} · forte {fracaoForte:0.00}");
        }

        [Test]
        public void BaterForaDoCentroDaMenosVelocidade()
        {
            var a = SoBranca(V2.Zero); a.Bater(new Tacada(Frente, 2.0));
            var b = SoBranca(V2.Zero); b.Bater(new Tacada(Frente, 2.0, 0.45, 0));
            Assert.That(b.Bolas[0].Vel.Len, Is.LessThan(a.Bolas[0].Vel.Len * 0.9));
        }

        [Test]
        public void BolaRaspandoAEntradaDaCacapaDoMeioNaoCai()
        {
            // rolando junto à tabela lateral, devagar, passa pela caçapa do meio sem cair
            var s = SoBranca(new V2(_mesa.MeioW - _mesa.RaioBola - 0.004, -0.4));
            s.Bater(new Tacada(Frente, 0.62, 0, 0.4));
            var rel = s.SimularAteParar();
            CollectionAssert.DoesNotContain(rel.Encacapadas, 0);
            Assert.That(s.Bolas[0].Pos.Y, Is.GreaterThan(0.1), "tem de ter passado pela boca do meio");
        }

        [Test]
        public void PrevisaoMostraAPuxadaVoltando()
        {
            var s = SoBranca(new V2(0, -0.6));
            s.Colocar(1, new V2(0, -0.3));
            var p = Previsao.Calcular(s, new Tacada(Frente, 2.0, 0, -0.5));
            Assert.AreEqual(1, p.BolaAtingida);
            Assert.That(p.Branca[p.Branca.Count - 1].Y, Is.LessThan(p.PontoDeContato.Y - 0.05), "a linha da branca tem de voltar");
            Assert.That(p.Atingida[p.Atingida.Count - 1].Y, Is.GreaterThan(-0.3 + 0.3));
        }
    }
}
