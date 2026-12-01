using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Sinuca.Core.Rede
{
    /// <summary>Uma tacada minha já resolvida (num clone) antes de rolar na tela: o que vai para o servidor.</summary>
    public sealed class JogadaLocal
    {
        public string Tipo = TipoAcao.Tacada;
        public DadosTacada Dados;
        public int ProximaVez;
        public int? Vencedor;
        public ResultadoTacada Resultado;
    }

    /// <summary>
    /// A mesa e as regras de uma partida online, iguais nos dois aparelhos. Toda mudança passa por aqui, nos mesmos
    /// passos, venha a ação de mim (tela) ou do adversário (rede), animada ou instantânea (reconstrução).
    ///
    /// Tacada = <see cref="IniciarTacada"/> (branca na mão, aceitar) → física (<c>Sim.Bater</c> + avançar) →
    /// <see cref="TerminarTacada"/> (a mesa final de quem bateu substitui a local, depois o árbitro julga).
    /// </summary>
    public sealed class PartidaReplicada
    {
        public readonly IModalidade Modo;
        public Simulador Sim;
        public readonly int Semente;
        /// <summary>Quantas tacadas chegaram com a mesa diferente da simulada aqui (e quanto, no pior caso).</summary>
        public int Divergencias { get; private set; }
        public double MaiorDivergencia { get; private set; }

        public PartidaReplicada(string codigo, int quemSai, int semente)
        {
            Semente = semente;
            Modo = Modalidades.Criar(codigo);
            Sim = new Simulador(Modo.Mesa, null, Modo.NumBolas);
            Modo.Iniciar(Sim, quemSai, semente);
        }

        /// <summary>Usa uma modalidade e um simulador já montados (a tela cria os dela).</summary>
        public PartidaReplicada(IModalidade modo, Simulador sim, int semente)
        {
            Modo = modo; Sim = sim; Semente = semente;
        }

        // ------------------------------------------------------------------ tacada
        /// <summary>Põe a branca (se estava na mão) e aceita a mesa. Devolve o golpe para a física.</summary>
        public Tacada IniciarTacada(DadosTacada d)
        {
            if (Modo.BrancaNaMao && d.Branca.HasValue) Modo.PosicionarBranca(Sim, d.Branca.Value);
            Modo.Aceitar();
            return d.Golpe;
        }

        /// <summary>Depois que a física parou: usa a mesa final de quem bateu (se veio) e julga.</summary>
        public ResultadoTacada TerminarTacada(DadosTacada d)
        {
            if (d.Final != null)
            {
                double dif = d.Final.Diferenca(Sim);
                if (dif > 1e-9)
                {
                    Divergencias++;
                    MaiorDivergencia = Math.Max(MaiorDivergencia, dif);
                }
                d.Final.Aplicar(Sim);
            }
            return Modo.Julgar(Sim.Relatorio, Sim, d.Visada, d.Cacapa);
        }

        /// <summary>
        /// Resolve num clone a tacada que eu vou dar: a mesa final, quem joga depois e se a partida acaba. A tela anima a
        /// mesma tacada no estado real e chega ao mesmo lugar (física determinística).
        /// </summary>
        public JogadaLocal PrepararTacada(V2? branca, int visada, int cacapa, Tacada golpe, bool tempo = false)
        {
            var d = new DadosTacada
            {
                Branca = Modo.BrancaNaMao ? (branca ?? Sim.Bolas[0].Pos) : (V2?)null,
                Visada = visada, Cacapa = cacapa, Golpe = golpe,
            };
            var modo = Modo.Clonar();
            var sim = Sim.Clonar();
            var copia = new PartidaReplicada(modo, sim, Semente);
            copia.Sim.Bater(copia.IniciarTacada(d));
            copia.Sim.SimularAteParar();
            d.Final = MesaFinal.Da(copia.Sim);
            var r = copia.Modo.Julgar(copia.Sim.Relatorio, copia.Sim, visada, cacapa);
            return new JogadaLocal
            {
                Tipo = tempo ? TipoAcao.Tempo : TipoAcao.Tacada,
                Dados = d,
                ProximaVez = copia.Modo.Vez,
                Vencedor = copia.Modo.Encerrada ? copia.Modo.Vencedor : (int?)null,
                Resultado = r,
            };
        }

        /// <summary>Tacada nula de quem deixou o relógio estourar: a branca não sai do lugar (falta de não tocar bola).</summary>
        public JogadaLocal PrepararTempoEsgotado(int visada)
            => PrepararTacada(null, visada, -1, new Tacada(0, 0), tempo: true);

        // ------------------------------------------------------------------ decisões
        public void AplicarDecisao(string escolha, int semente)
        {
            switch (escolha)
            {
                case Escolha.Recusar: Modo.Recusar(); break;
                case Escolha.Arrumar: Modo.ArrumarDeNovo(Sim, semente); break;
                default: Modo.Aceitar(); break;
            }
        }

        /// <summary>Quem decide (o jogador da vez) prepara a decisão: dados e de quem é a vez depois.</summary>
        public (Dictionary<string, object> dados, int proximaVez) PrepararDecisao(string escolha, int semente)
        {
            var modo = Modo.Clonar();
            var sim = Sim.Clonar();
            new PartidaReplicada(modo, sim, Semente).AplicarDecisao(escolha, semente);
            return (new Dictionary<string, object> { ["escolha"] = escolha, ["semente"] = semente }, modo.Vez);
        }

        public (int proximaVez, int? vencedor) PrepararEncerrar()
        {
            var modo = Modo.Clonar();
            modo.Encerrar();
            return (modo.Vez, modo.Encerrada ? modo.Vencedor : (int?)null);
        }

        // ------------------------------------------------------------------ reconstrução
        /// <summary>Aplica uma ação sem animação (montar a partida a partir do registro).</summary>
        public ResultadoTacada AplicarInstantaneo(AcaoOnline a)
        {
            if (Modo.Encerrada) return null;
            switch (a.Tipo)
            {
                case TipoAcao.Tacada:
                case TipoAcao.Tempo:
                {
                    var d = DadosTacada.De(a.Dados);
                    Sim.Bater(IniciarTacada(d));
                    Sim.SimularAteParar();
                    return TerminarTacada(d);
                }
                case TipoAcao.Decisao:
                    AplicarDecisao(a.Dados.PegarTxt("escolha"), a.Dados.PegarInt("semente", 1));
                    return null;
                case TipoAcao.Encerrar:
                    Modo.Encerrar();
                    return null;
                case TipoAcao.Desistir:
                    Modo.Desistir(a.Jogador);
                    return null;
            }
            return null;
        }

        /// <summary>Impressão digital do estado (testes e diagnóstico de dessincronia).</summary>
        public string Assinatura()
        {
            var sb = new StringBuilder();
            sb.Append(Modo.Codigo).Append('|').Append(Modo.Vez).Append('|').Append(Modo.Encerrada ? Modo.Vencedor : -9).Append('|');
            sb.Append(Modo.BrancaNaMao ? 'm' : '-').Append('|');
            for (int i = 0; i < Sim.Bolas.Length; i++)
            {
                var b = Sim.Bolas[i];
                if (!b.NaMesa) { sb.Append('x'); continue; }
                sb.Append(Math.Round(b.Pos.X, 7).ToString(CultureInfo.InvariantCulture)).Append(',')
                  .Append(Math.Round(b.Pos.Y, 7).ToString(CultureInfo.InvariantCulture)).Append(';');
            }
            sb.Append('|').Append(Modo.Placar(0, Sim)).Append('/').Append(Modo.Placar(1, Sim));
            return sb.ToString();
        }
    }
}
