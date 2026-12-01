using System;
using System.Collections.Generic;
using System.Linq;
using Sinuca.Core;
using Sinuca.Core.Rede;
using UnityEngine;

namespace Sinuca.Game
{
    /// <summary>
    /// Modo online (só PvP, nunca bot): o <see cref="ClienteOnline"/> cuida do servidor; aqui a tela reage.
    ///  • Fila: "Jogar online" entra na fila da modalidade; ao parear, o cliente pede a reconstrução (ações vazias)
    ///    e a tela mostra o VS e começa.
    ///  • Minha vez: mando a mira ao vivo a cada 0,2 s; ao bater, a tacada já vai resolvida (mesa final, vez, fim).
    ///  • Vez do outro: o taco dele segue a mira que chega; as ações dele entram na ordem, animadas como as minhas.
    ///  • Relógio: 45 s por tacada; estourou = tacada nula (falta). Três seguidas = W.O. (o servidor decide).
    ///  • Fechou o jogo no meio? Ao abrir, o perfil diz que há partida ativa e ela é reconstruída do registro.
    /// </summary>
    public sealed partial class Jogo2D
    {
        ClienteOnline _online;
        int _eu;
        InfoPartida _infoFim;
        bool _tempoEnviado, _miraRecebida, _folhaDecisaoRemota;
        int _temposSeguidos;
        string _modoEscolhido = "bola8";
        float _proxMira;
        string _idPartidaMostrada;

        bool MinhaVezOnline => _tipo == Tipo.Online && _partida != null && !_modo.Encerrada && _modo.Vez == _eu;

        void IniciarOnline()
        {
            ConfigOnline.Ler();
            ITransporteRpc rpc = ConfigOnline.Configurado ? new RpcSupabase(this, ConfigOnline.Url, ConfigOnline.Chave) : null;
            _online = new ClienteOnline(rpc, new ArmazemPrefs());
            _online.AoReconstruir += AoReconstruir;
            _online.AoEncerrar += AoEncerrarOnline;
            _online.AoAviso += s => { if (_tela == Tela.Jogo) Avisar(s); };
            _modoEscolhido = _online.ModoPreferido;
            var apelido = PlayerPrefs.GetString("sinuca.apelido", "");
            if (string.IsNullOrWhiteSpace(apelido)) apelido = "Jogador " + UnityEngine.Random.Range(1000, 10000);
            _online.Iniciar(apelido);
        }

        void JogarOnlineBotao() => JogarOnline(_modoEscolhido);

        void JogarOnline(string modo)
        {
            if (_online == null || !_online.Pronto)
            {
                MostrarInicio();
                return;
            }
            _modoEscolhido = modo;
            _infoFim = null;
            _online.EntrarNaFila(modo);
            MostrarFila();
        }

        void CancelarFila()
        {
            _online?.SairDaFila();
            MostrarInicio();
        }

        // ------------------------------------------------------------------ quadro a quadro
        void AtualizarOnline(float dt)
        {
            if (_online == null) return;
            _online.Tick(Time.realtimeSinceStartupAsDouble);
            if (_tela != Tela.Jogo || _tipo != Tipo.Online || _partida == null) return;

            if (MinhaVezOnline && !_rolando)
            {
                if (Time.time >= _proxMira) { _proxMira = Time.time + .2f; _online.DefinirMira(MiraAtual()); }
                if (!IntroAtiva)
                {
                    double resta = _online.TempoRestante;
                    int seg = (int)Math.Ceiling(resta);
                    if (seg <= 10 && seg > 0 && seg != _ultimoSegundo) { _ultimoSegundo = seg; _sons.Tique(seg <= 5); }
                    if (resta <= 0) TempoEsgotado();
                }
            }
            else if (!_rolando) SeguirMiraDoAdversario(dt);

            // o servidor encerrou sem a última jogada passar por aqui (W.O., três tempos esgotados)
            if (_infoFim != null && !_rolando && _online.AcoesNaFila == 0 && !_modo.Encerrada) FimDaPartida();
        }

        Dictionary<string, object> MiraAtual()
        {
            var m = new Dictionary<string, object>
            {
                ["a"] = Math.Round(_angulo, 5), ["f"] = Math.Round(_forca, 3),
                ["ex"] = Math.Round(_efeito.x, 3), ["ey"] = Math.Round(_efeito.y, 3), ["v"] = _visada,
            };
            if (_modo.BrancaNaMao) { m["bx"] = Math.Round(_sim.Bolas[0].Pos.X, 4); m["by"] = Math.Round(_sim.Bolas[0].Pos.Y, 4); }
            return m;
        }

        /// <summary>O taco do adversário segue a mira dele (suavizada: chega a cada meio segundo).</summary>
        void SeguirMiraDoAdversario(float dt)
        {
            var m = _online.MiraAdv;
            if (m == null || _modo.Encerrada) return;
            _miraRecebida = true;
            double alvo = m.PegarNum("a", _angulo);
            double da = alvo - _angulo;
            while (da > Math.PI) da -= 2 * Math.PI;
            while (da < -Math.PI) da += 2 * Math.PI;
            _angulo += da * (1 - Math.Exp(-dt * 12));
            float k = 1 - Mathf.Exp(-dt * 10);
            _forca = Mathf.Lerp(_forca, Mathf.Clamp01((float)m.PegarNum("f")), k);
            _efeito = Vector2.Lerp(_efeito, Vector2.ClampMagnitude(new Vector2((float)m.PegarNum("ex"), (float)m.PegarNum("ey")), EfeitoMaximo), k);
            int v = m.PegarInt("v", _visada);
            if (_modo is ModalidadeSinuca && v != _visada && v > 0 && _modo.PodeVisar(v)) _visada = v;
            if (_modo.BrancaNaMao && m.Pegar("bx") is double bx && m.Pegar("by") is double by)
            {
                var b = new V2(bx, by);
                if ((b - _sim.Bolas[0].Pos).Len > 0.002) { _modo.PosicionarBranca(_sim, b); _versaoMesa++; }
            }
        }

        // ------------------------------------------------------------------ ações do adversário
        void ProcessarAcaoRemota()
        {
            if (IntroAtiva || _rolando || _partida == null || _tela != Tela.Jogo) return;
            if (!_online.ProximaAcao(out var a)) return;
            _folhaDecisaoRemota = false;
            _miraRecebida = false;
            string adv = _nomes[1 - _eu];
            switch (a.Tipo)
            {
                case TipoAcao.Tacada:
                case TipoAcao.Tempo:
                {
                    var d = DadosTacada.De(a.Dados);
                    if (_modo is ModalidadeSinuca && d.Visada > 0) _visada = d.Visada;
                    _cacapaCantada = d.Cacapa;
                    _angulo = d.Golpe.Angulo;
                    _efeito = new Vector2((float)d.Golpe.EfeitoX, (float)d.Golpe.EfeitoY);
                    _forca = ForcaDaVelocidade(d.Golpe.Velocidade);
                    if (a.Tipo == TipoAcao.Tempo) Avisar($"O tempo de {adv} acabou: falta.");
                    ComecarTacada(d, remota: true);
                    break;
                }
                case TipoAcao.Decisao:
                {
                    var esc = a.Dados.PegarTxt("escolha");
                    _partida.AplicarDecisao(esc, a.Dados.PegarInt("semente", 1));
                    _versaoMesa++;
                    Avisar(esc == Escolha.Recusar ? $"{adv} devolveu a vez: jogue você." : esc == Escolha.Arrumar ? $"{adv} pediu o triângulo de novo e vai sair." : "");
                    ComecarVez();
                    break;
                }
                case TipoAcao.Encerrar:
                    _modo.Encerrar();
                    FimDaPartida();
                    break;
                case TipoAcao.Desistir:
                    _modo.Desistir(a.Jogador);
                    FimDaPartida();
                    break;
            }
        }

        // ------------------------------------------------------------------ eventos do cliente
        /// <summary>Partida nova (sem ações), retomada (app reaberto) ou ressincronizada: monta tudo do registro.</summary>
        void AoReconstruir(InfoPartida info, List<AcaoOnline> acoes)
        {
            _tipo = Tipo.Online;
            _eu = info.Eu;
            _infoFim = info.Encerrada ? info : null;
            _nomes = new[] { info.Jogadores[0].Apelido, info.Jogadores[1].Apelido };
            bool nova = _idPartidaMostrada != info.Id;
            _idPartidaMostrada = info.Id;
            _modoEscolhido = info.Modo;

            var p = new PartidaReplicada(info.Modo, info.QuemSai, info.Semente);
            var resultados = new List<ResultadoTacada>();
            ResultadoTacada ultimo = null;
            foreach (var a in acoes)
            {
                var r = p.AplicarInstantaneo(a);
                if (r != null) resultados.Add(r);
                ultimo = a.Tipo == TipoAcao.Tacada || a.Tipo == TipoAcao.Tempo ? r : null;
            }
            PrepararPartida(p);
            foreach (var r in resultados) RegistrarResultado(r);
            // tempos esgotados seguidos meus (para o aviso "mais um e você perde")
            _temposSeguidos = 0;
            foreach (var a in acoes.Where(x => x.Jogador == _eu).Reverse())
            {
                if (a.Tipo != TipoAcao.Tempo) break;
                _temposSeguidos++;
            }

            EntrarNaMesa();
            _folhaDecisaoRemota = false;
            if (nova && acoes.Count == 0)
            {
                MostrarVs(info);
                _sons.Encontrou();
            }
            else if (acoes.Count > 0) Avisar(nova ? "Partida retomada de onde parou." : "Partida ressincronizada.");
            ComecarVez();
            if (_tela != Tela.Jogo) return;   // já acabou
            if (ultimo != null && (ultimo.PodeRecusar || ultimo.PodeArrumarDeNovo))
            {
                if (MinhaVezOnline) MostrarDecisao(ultimo);
                else _folhaDecisaoRemota = true;
            }
        }

        void AoEncerrarOnline(InfoPartida info)
        {
            if (info == null || info.Id != _idPartidaMostrada) return;
            _infoFim = info;
            if (_tela == Tela.Resultado) AtualizarResultado();
        }
    }
}
