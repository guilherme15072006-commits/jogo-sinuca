using System;
using System.Collections.Generic;

namespace Sinuca.Core.Rede
{
    /// <summary>Uma chamada RPC (no jogo: UnityWebRequest para o PostgREST do Supabase; nos testes: servidor falso).</summary>
    public interface ITransporteRpc
    {
        /// <param name="funcao">nome da função SQL (ex.: sinuca_entrar_fila)</param>
        /// <param name="corpoJson">argumentos como objeto JSON</param>
        /// <param name="fim">chamado uma vez, na thread do jogo</param>
        void Chamar(string funcao, string corpoJson, Action<RespostaRpc> fim);
    }

    public struct RespostaRpc
    {
        public int Status;          // HTTP (0 = não chegou ao servidor)
        public string Corpo;
        public string ErroRede;     // preenchido quando não houve resposta
        public bool Ok => ErroRede == null && Status >= 200 && Status < 300;
    }

    /// <summary>Onde o aparelho guarda o jogador (no jogo: PlayerPrefs).</summary>
    public interface IArmazem
    {
        string Ler(string chave);
        void Gravar(string chave, string valor);
    }

    public enum FaseOnline
    {
        Desligado,    // ainda não iniciou
        Conectando,   // registrando ou lendo o perfil
        Pronto,       // com perfil, fora da fila
        NaFila,       // procurando adversário
        EmPartida,    // pareado (jogando ou acabou de encerrar)
        SemServidor,  // não configurado
    }

    /// <summary>
    /// Cliente do modo online, sem Unity: perfil anônimo, fila de matchmaking, partida (ações em ordem, mira ao vivo,
    /// relógio da vez, W.O.). Quem usa chama <see cref="Tick"/> todo quadro com o relógio em segundos.
    ///
    /// Partida: cada lado aplica as próprias ações na hora (<see cref="Enviar"/>) e as do adversário pela fila
    /// <see cref="ProximaAcao"/>, sempre em ordem de seq. O envio é idempotente: se a resposta se perde, a mesma ação
    /// é reenviada com a mesma seq até o servidor confirmar. Se algo sair de ordem (desistência cruzando com uma
    /// tacada, aparelho reaberto), o cliente baixa a partida inteira e pede a reconstrução (<see cref="AoReconstruir"/>).
    /// </summary>
    public sealed class ClienteOnline
    {
        public const string ChaveId = "sinuca.online.id", ChaveSegredo = "sinuca.online.segredo", ChaveModo = "sinuca.online.modo";
        public const double IntervaloFila = 1.5, IntervaloPartida = 0.5, IntervaloPerfil = 30;
        public const double FolgaWO = 27;     // s depois do prazo (servidor: 25 s) para pedir W.O.
        public const long SemSinalWO = 42000; // ms sem sinal do adversário (servidor: 40 s)

        readonly ITransporteRpc _rpc;
        readonly IArmazem _armazem;
        string _id, _segredo, _apelidoInicial;
        double _agora;

        public FaseOnline Fase { get; private set; } = FaseOnline.Desligado;
        public PerfilOnline Perfil { get; private set; }
        public EstadoFila Fila { get; private set; }
        public InfoPartida Partida { get; private set; }
        public List<LinhaRanking> Ranking { get; private set; } = new List<LinhaRanking>();
        public string UltimoErro { get; private set; }
        /// <summary>A última conversa com o servidor deu certo.</summary>
        public bool Conectado { get; private set; }
        public double UltimaResposta { get; private set; } = double.NegativeInfinity;

        // ------------------------------------------------------------------ partida
        public int SeqAplicada { get; private set; }
        public bool AdvOnline { get; private set; } = true;
        public long AdvSemSinalMs { get; private set; }
        /// <summary>Mira ao vivo do adversário (ângulo, força, efeito, branca), ou null.</summary>
        public Dictionary<string, object> MiraAdv { get; private set; }
        public double MiraAdvEm { get; private set; }
        /// <summary>Instante (no relógio do Tick) em que acaba o tempo da vez.</summary>
        public double PrazoLocal { get; private set; } = double.PositiveInfinity;
        /// <summary>A partida precisa ser reconstruída do zero com estas ações (início, retomada ou dessincronia).</summary>
        public event Action<InfoPartida, List<AcaoOnline>> AoReconstruir;
        public event Action<InfoPartida> AoEncerrar;
        public event Action<string> AoAviso;

        readonly Queue<AcaoOnline> _recebidas = new Queue<AcaoOnline>();
        readonly Queue<Pendente> _saida = new Queue<Pendente>();
        Dictionary<string, object> _miraPendente;
        bool _avisouFim, _reconstruindo;

        sealed class Pendente
        {
            public int Seq, ProximaVez;
            public int? Vencedor;
            public string Tipo;
            public Dictionary<string, object> Dados;
            public int Tentativas;
            public double ProximaTentativa;
        }

        // ------------------------------------------------------------------ agenda
        bool _vooFila, _vooSync, _vooAcao, _vooPerfil, _vooWO, _vooRanking;
        double _proxFila, _proxSync, _proxPerfil, _proxWO, _proxConectar;
        int _falhasSeguidas;

        public ClienteOnline(ITransporteRpc rpc, IArmazem armazem)
        {
            _rpc = rpc; _armazem = armazem;
            if (rpc == null) Fase = FaseOnline.SemServidor;
        }

        public bool TemServidor => _rpc != null;
        public bool Pronto => Perfil != null && Fase != FaseOnline.Conectando && Fase != FaseOnline.Desligado && Fase != FaseOnline.SemServidor;
        public bool MinhaVez => Partida != null && !Partida.Encerrada && Partida.Vez == Partida.Eu;
        public int AcoesNaFila => _recebidas.Count;
        public bool EnviandoAcao => _saida.Count > 0;
        public string ModoPreferido
        {
            get { var m = _armazem?.Ler(ChaveModo); return m == "sinuca" ? "sinuca" : "bola8"; }
            set => _armazem?.Gravar(ChaveModo, value);
        }

        // ================================================================== começo
        public void Iniciar(string apelidoSugerido)
        {
            if (_rpc == null) return;
            _apelidoInicial = apelidoSugerido;
            _id = _armazem?.Ler(ChaveId);
            _segredo = _armazem?.Ler(ChaveSegredo);
            Fase = FaseOnline.Conectando;
            _proxConectar = _agora;
        }

        void Conectar()
        {
            if (_vooPerfil) return;
            _vooPerfil = true;
            if (string.IsNullOrEmpty(_id) || string.IsNullOrEmpty(_segredo))
            {
                Chamar("sinuca_registrar", new Dictionary<string, object> { ["p_apelido"] = _apelidoInicial }, (r, erro, cod) =>
                {
                    _vooPerfil = false;
                    var d = Json.Obj(r);
                    if (d == null) { Falhou(erro); _proxConectar = _agora + Espera(); return; }
                    _id = d.PegarTxt("id"); _segredo = d.PegarTxt("segredo");
                    _armazem?.Gravar(ChaveId, _id); _armazem?.Gravar(ChaveSegredo, _segredo);
                    Perfil = PerfilOnline.De(d);
                    Fase = FaseOnline.Pronto;
                    _proxPerfil = _agora + IntervaloPerfil;
                });
                return;
            }
            Chamar("sinuca_perfil", Cred(), (r, erro, cod) =>
            {
                _vooPerfil = false;
                if (cod == "28000") { EsquecerJogador(); _proxConectar = _agora; return; }   // banco novo: registra de novo
                var d = Json.Obj(r);
                if (d == null) { Falhou(erro); _proxConectar = _agora + Espera(); return; }
                Perfil = PerfilOnline.De(d);
                _proxPerfil = _agora + IntervaloPerfil;
                if (Fase == FaseOnline.Conectando) Fase = FaseOnline.Pronto;
                if (Perfil.PartidaAtiva != null && Partida == null) VerificarFila();   // volta para a partida em andamento
            });
        }

        void EsquecerJogador()
        {
            _id = null; _segredo = null;
            _armazem?.Gravar(ChaveId, ""); _armazem?.Gravar(ChaveSegredo, "");
        }

        public void TrocarApelido(string apelido, Action<bool, string> fim = null)
        {
            if (!Pronto) { fim?.Invoke(false, "sem conexão"); return; }
            var a = Cred(); a["p_apelido"] = apelido;
            Chamar("sinuca_perfil", a, (r, erro, cod) =>
            {
                var d = Json.Obj(r);
                if (d != null) Perfil = PerfilOnline.De(d);
                fim?.Invoke(d != null, d != null ? null : erro);
            });
        }

        public void AtualizarRanking(Action fim = null)
        {
            if (_rpc == null || _vooRanking) return;
            _vooRanking = true;
            Chamar("sinuca_ranking", new Dictionary<string, object> { ["p_limite"] = 30 }, (r, erro, cod) =>
            {
                _vooRanking = false;
                if (r is List<object>) Ranking = LinhaRanking.Lista(r);
                fim?.Invoke();
            });
        }

        // ================================================================== fila
        public void EntrarNaFila(string modo)
        {
            if (!Pronto || Fase == FaseOnline.EmPartida && Partida != null && !Partida.Encerrada) return;
            ModoPreferido = modo;
            Partida = null;
            Fase = FaseOnline.NaFila;
            Fila = new EstadoFila { Estado = "fila", Modo = modo, Janela = 100 };
            var a = Cred(); a["p_modo"] = modo;
            _vooFila = true;
            Chamar("sinuca_entrar_fila", a, (r, erro, cod) =>
            {
                _vooFila = false;
                _proxFila = _agora + IntervaloFila;
                if (Fase != FaseOnline.NaFila) return;   // cancelou enquanto esperava
                TratarFila(Json.Obj(r), erro);
            });
        }

        public void SairDaFila()
        {
            if (Fase != FaseOnline.NaFila) return;
            Fase = FaseOnline.Pronto;
            Fila = null;
            Chamar("sinuca_sair_fila", Cred(), (r, erro, cod) =>
            {
                // se o pareamento aconteceu no mesmo instante, a partida existe: entra nela (não deixa o outro esperando)
                var f = EstadoFila.De(Json.Obj(r));
                if (f?.Partida != null && !f.Partida.Encerrada) Pareou(f.Partida);
            });
        }

        void VerificarFila()
        {
            if (_vooFila) return;
            _vooFila = true;
            Chamar("sinuca_fila_status", Cred(), (r, erro, cod) =>
            {
                _vooFila = false;
                _proxFila = _agora + IntervaloFila;
                TratarFila(Json.Obj(r), erro);
            });
        }

        void TratarFila(Dictionary<string, object> d, string erro)
        {
            if (d == null) { Falhou(erro); return; }
            var f = EstadoFila.De(d);
            if (f.Partida != null && !f.Partida.Encerrada)
            {
                if (!_desistidas.Contains(f.Partida.Id)) { Pareou(f.Partida); return; }
                if (Fase == FaseOnline.NaFila) { _reentrarNaFila = true; return; }   // entra de verdade quando a desistência registrar
                return;
            }
            if (Fase == FaseOnline.NaFila)
            {
                if (f.Estado == "fora") { EntrarNaFilaDeNovo(); return; }   // a fila expirou (aparelho dormiu)
                Fila = f;
            }
        }

        void EntrarNaFilaDeNovo()
        {
            var modo = Fila?.Modo;
            if (string.IsNullOrEmpty(modo)) modo = ModoPreferido;
            Fase = FaseOnline.Pronto;
            EntrarNaFila(modo);
        }

        /// <summary>Partidas de que eu desisti: se a fila ainda as devolver (a desistência não chegou), não volto para elas.</summary>
        readonly HashSet<string> _desistidas = new HashSet<string>();

        void Pareou(InfoPartida p)
        {
            if (_desistidas.Contains(p.Id))
            {
                // a desistência ainda está a caminho: espera na fila; a próxima batida já vem sem essa partida
                if (Fase != FaseOnline.NaFila) Fase = FaseOnline.Pronto;
                return;
            }
            Fase = FaseOnline.EmPartida;
            Fila = null;
            Partida = p;
            _recebidas.Clear(); _saida.Clear();
            SeqAplicada = 0;
            _avisouFim = false;
            MiraAdv = null;
            AdvOnline = true;
            PrazoLocal = _agora + p.PrazoMs / 1000.0;
            Reconstruir();
        }

        // ================================================================== partida
        /// <summary>Baixa todas as ações e pede para a tela montar a partida a partir delas.</summary>
        void Reconstruir()
        {
            if (Partida == null || _reconstruindo) return;
            _reconstruindo = true;
            var a = Cred(); a["p_partida"] = Partida.Id; a["p_desde"] = 0; a["p_mira"] = null;
            Chamar("sinuca_sincronizar", a, (r, erro, cod) =>
            {
                _reconstruindo = false;
                var d = Json.Obj(r);
                if (d == null) { Falhou(erro); _proxSync = _agora + Espera(); _precisaReconstruir = true; return; }
                LerSincronia(d, true);
            });
        }

        bool _precisaReconstruir, _reentrarNaFila;

        /// <summary>Próxima ação do adversário, na ordem, quando a tela estiver pronta para mostrá-la.</summary>
        public bool ProximaAcao(out AcaoOnline acao)
        {
            if (_recebidas.Count > 0) { acao = _recebidas.Dequeue(); return true; }
            acao = null;
            return false;
        }

        /// <summary>
        /// Registra uma ação minha (já aplicada na tela). Devolve a seq. A vez passa a <paramref name="proximaVez"/>
        /// aqui na hora; o servidor confirma depois.
        /// </summary>
        public int Enviar(string tipo, Dictionary<string, object> dados, int proximaVez, int? vencedor = null)
        {
            if (Partida == null) throw new InvalidOperationException("sem partida");
            var p = new Pendente
            {
                Seq = ++SeqAplicada, Tipo = tipo, Dados = dados ?? new Dictionary<string, object>(),
                ProximaVez = proximaVez, Vencedor = vencedor, ProximaTentativa = _agora,
            };
            _saida.Enqueue(p);
            Partida.Vez = proximaVez;
            Partida.Seq = p.Seq;
            if (vencedor.HasValue || tipo == TipoAcao.Desistir)
            {
                Partida.Estado = "encerrada";
                Partida.Vencedor = vencedor ?? Partida.Adv;
            }
            // a jogada leva ~8 s rolando na tela do outro antes de ele mirar (o servidor soma o mesmo)
            PrazoLocal = _agora + 45 + (tipo == TipoAcao.Tacada || tipo == TipoAcao.Tempo ? 8 : 0);
            _miraPendente = null;
            _proxSync = Math.Min(_proxSync, _agora + 0.1);
            return p.Seq;
        }

        /// <summary>
        /// Desiste (vale fora da vez). Não depende da tela: insiste até o servidor registrar, mesmo depois de
        /// <see cref="Largar"/>, usando a seq que o servidor informar.
        /// </summary>
        public void Desistir()
        {
            if (Partida == null || Partida.Encerrada) return;
            string id = Partida.Id;
            _desistidas.Add(id);
            int eu = Partida.Eu;
            int seq = SeqAplicada + 1;
            _saida.Clear();
            Partida.Estado = "encerrada";
            Partida.Vencedor = 1 - eu;
            _avisouFim = true;
            DesistirEm(id, seq, eu, 0);
        }

        void DesistirEm(string idPartida, int seq, int eu, int tentativa)
        {
            if (tentativa > 6) return;
            var a = Cred();
            a["p_partida"] = idPartida; a["p_seq"] = seq; a["p_tipo"] = TipoAcao.Desistir; a["p_dados"] = new Dictionary<string, object>();
            a["p_proxima_vez"] = 1 - eu; a["p_vencedor"] = null;
            Chamar("sinuca_agir", a, (r, erro, cod) =>
            {
                var d = Json.Obj(r);
                if (d == null) { _pendentesDesistencia.Add((idPartida, seq, eu, tentativa + 1, _agora + 1.5 * (tentativa + 1))); return; }
                if (d.PegarBool("ok") || d.PegarTxt("erro") == "encerrada") { _proxPerfil = _agora; return; }
                var info = InfoPartida.De(d.PegarObj("partida"));
                if (info != null) DesistirEm(idPartida, info.Seq + 1, eu, tentativa + 1);
            });
        }

        readonly List<(string id, int seq, int eu, int tentativa, double quando)> _pendentesDesistencia = new List<(string, int, int, int, double)>();

        public void DefinirMira(Dictionary<string, object> mira) { if (MinhaVez) _miraPendente = mira; }

        /// <summary>Sai da partida para o menu (depois de encerrada).</summary>
        public void Largar()
        {
            Partida = null;
            _recebidas.Clear();
            _saida.Clear();
            if (Fase == FaseOnline.EmPartida) Fase = FaseOnline.Pronto;
            _proxPerfil = _agora;   // atualiza o rating
        }

        void EnviarPendente()
        {
            if (_vooAcao || _saida.Count == 0 || Partida == null) return;
            var p = _saida.Peek();
            if (_agora < p.ProximaTentativa) return;
            _vooAcao = true;
            var a = Cred();
            a["p_partida"] = Partida.Id; a["p_seq"] = p.Seq; a["p_tipo"] = p.Tipo; a["p_dados"] = p.Dados;
            a["p_proxima_vez"] = p.ProximaVez; a["p_vencedor"] = p.Vencedor.HasValue ? (object)p.Vencedor.Value : null;
            string idPartida = Partida.Id;
            Chamar("sinuca_agir", a, (r, erro, cod) =>
            {
                _vooAcao = false;
                if (Partida == null || Partida.Id != idPartida) return;
                var d = Json.Obj(r);
                if (d == null)
                {
                    // sem resposta: tenta de novo com a mesma seq (o servidor reconhece a repetida)
                    p.Tentativas++;
                    p.ProximaTentativa = _agora + Math.Min(5, 0.4 * Math.Pow(2, p.Tentativas));
                    Falhou(erro);
                    return;
                }
                if (d.PegarBool("ok"))
                {
                    _saida.Dequeue();
                    AtualizarPartida(InfoPartida.De(d.PegarObj("partida")));
                    VerificarFim();
                    return;
                }
                string motivo = d.PegarTxt("erro");
                _saida.Clear();
                if (motivo == "encerrada")
                {
                    AtualizarPartida(InfoPartida.De(d.PegarObj("partida")));
                    AoAviso?.Invoke("A partida já tinha acabado.");
                }
                else AoAviso?.Invoke("Ressincronizando a partida…");
                Reconstruir();
            });
        }

        void Sincronizar()
        {
            if (_vooSync || Partida == null) return;
            if (_precisaReconstruir) { _precisaReconstruir = false; Reconstruir(); return; }
            if (_saida.Count > 0) return;   // espera a ação sair (senão a vez "volta" na resposta)
            _vooSync = true;
            var a = Cred();
            a["p_partida"] = Partida.Id; a["p_desde"] = SeqAplicada;
            a["p_mira"] = MinhaVez ? _miraPendente : null;
            _miraPendente = null;
            string idPartida = Partida.Id;
            Chamar("sinuca_sincronizar", a, (r, erro, cod) =>
            {
                _vooSync = false;
                _proxSync = _agora + IntervaloPartida;
                if (Partida == null || Partida.Id != idPartida) return;
                var d = Json.Obj(r);
                if (d == null) { Falhou(erro); _proxSync = _agora + Espera(); return; }
                LerSincronia(d, false);
            });
        }

        void LerSincronia(Dictionary<string, object> d, bool reconstruir)
        {
            var info = InfoPartida.De(d.PegarObj("partida"));
            if (info == null) return;
            var acoes = new List<AcaoOnline>();
            foreach (var x in d.PegarLst("acoes")) { var o = Json.Obj(x); if (o != null) acoes.Add(AcaoOnline.De(o)); }
            AdvOnline = d.PegarBool("adv_online", true);
            AdvSemSinalMs = (long)d.PegarNum("adv_sem_sinal_ms");
            var mira = d.PegarObj("mira");
            if (mira != null) { MiraAdv = mira; MiraAdvEm = _agora; }

            if (reconstruir)
            {
                _recebidas.Clear();
                _saida.Clear();
                SeqAplicada = acoes.Count > 0 ? acoes[acoes.Count - 1].Seq : 0;
                _avisouFim = false;
                AtualizarPartida(info);
                AoReconstruir?.Invoke(info, acoes);
                VerificarFim();
                return;
            }

            if (_saida.Count > 0) return;   // uma ação minha saiu enquanto esta resposta vinha: a próxima batida resolve
            foreach (var a in acoes)
            {
                if (a.Seq <= SeqAplicada) continue;
                if (a.Seq != SeqAplicada + 1 || a.Jogador == info.Eu) { _precisaReconstruir = true; return; }   // buraco ou ação minha que eu não conheço
                _recebidas.Enqueue(a);
                SeqAplicada = a.Seq;
            }
            if (info.Seq > SeqAplicada) { _precisaReconstruir = true; return; }
            AtualizarPartida(info);
            VerificarFim();
        }

        void AtualizarPartida(InfoPartida info)
        {
            if (info == null || Partida == null || info.Id != Partida.Id) return;
            // o servidor só manda o que já confirmou: não volta atrás de uma ação minha que ainda está saindo
            if (_saida.Count > 0 && info.Seq < SeqAplicada) return;
            Partida = info;
            PrazoLocal = _agora + info.PrazoMs / 1000.0;
            if (info.Vez == info.Eu) MiraAdv = null;
        }

        void VerificarFim()
        {
            if (Partida == null || !Partida.Encerrada || _avisouFim || _saida.Count > 0) return;
            _avisouFim = true;
            _proxPerfil = _agora;
            AoEncerrar?.Invoke(Partida);
        }

        /// <summary>Quanto falta do relógio da vez (s).</summary>
        public double TempoRestante => Math.Max(0, PrazoLocal - _agora);

        void TalvezPedirWO()
        {
            if (Partida == null || Partida.Encerrada || _vooWO || _agora < _proxWO) return;
            bool estourou = Partida.Vez == Partida.Adv && _agora > PrazoLocal + FolgaWO;
            bool sumiu = AdvSemSinalMs > SemSinalWO;
            if (!estourou && !sumiu) return;
            _vooWO = true;
            _proxWO = _agora + 5;
            var a = Cred(); a["p_partida"] = Partida.Id;
            Chamar("sinuca_reivindicar_wo", a, (r, erro, cod) =>
            {
                _vooWO = false;
                var d = Json.Obj(r);
                if (d != null && d.PegarBool("ok")) { AtualizarPartida(InfoPartida.De(d.PegarObj("partida"))); VerificarFim(); }
            });
        }

        // ================================================================== relógio
        public void Tick(double agora)
        {
            _agora = agora;
            if (_rpc == null) return;
            for (int i = _pendentesDesistencia.Count - 1; i >= 0; i--)
            {
                var x = _pendentesDesistencia[i];
                if (agora < x.quando) continue;
                _pendentesDesistencia.RemoveAt(i);
                DesistirEm(x.id, x.seq, x.eu, x.tentativa);
            }
            switch (Fase)
            {
                case FaseOnline.Conectando:
                    if (agora >= _proxConectar) Conectar();
                    break;
                case FaseOnline.Pronto:
                    if (agora >= _proxPerfil && !_vooPerfil) { _proxPerfil = agora + IntervaloPerfil; AtualizarPerfil(); }
                    break;
                case FaseOnline.NaFila:
                    if (agora >= _proxFila)
                    {
                        if (_reentrarNaFila && !_vooFila) { _reentrarNaFila = false; EntrarNaFila(Fila?.Modo ?? ModoPreferido); }
                        else VerificarFila();
                    }
                    break;
                case FaseOnline.EmPartida:
                    EnviarPendente();
                    if (agora >= _proxSync && Partida != null && !(Partida.Encerrada && _avisouFim)) Sincronizar();
                    TalvezPedirWO();
                    break;
            }
        }

        void AtualizarPerfil()
        {
            if (_vooPerfil) return;
            _vooPerfil = true;
            Chamar("sinuca_perfil", Cred(), (r, erro, cod) =>
            {
                _vooPerfil = false;
                var d = Json.Obj(r);
                if (d != null) Perfil = PerfilOnline.De(d);
                if (Perfil?.PartidaAtiva != null && Fase == FaseOnline.Pronto) VerificarFila();
            });
        }

        // ================================================================== chamadas
        Dictionary<string, object> Cred() => new Dictionary<string, object> { ["p_jogador"] = _id, ["p_segredo"] = _segredo };

        double Espera() => Math.Min(8, 0.5 * Math.Pow(2, Math.Min(_falhasSeguidas, 5)));

        void Falhou(string erro)
        {
            UltimoErro = erro;
            Conectado = false;
            _falhasSeguidas++;
        }

        /// <summary>Chama a função e entrega (resultado, erro, código SQL). Resultado null = falhou.</summary>
        void Chamar(string funcao, Dictionary<string, object> args, Action<object, string, string> fim)
        {
            _rpc.Chamar(funcao, Json.Escrever(args), resp =>
            {
                object corpo = null;
                if (!string.IsNullOrEmpty(resp.Corpo)) Json.TentarLer(resp.Corpo, out corpo);
                if (resp.Ok)
                {
                    Conectado = true;
                    _falhasSeguidas = 0;
                    UltimaResposta = _agora;
                    fim(corpo, null, null);
                    return;
                }
                var e = Json.Obj(corpo);
                string cod = e.PegarTxt("code", null);
                string msg = resp.ErroRede ?? e.PegarTxt("message", null) ?? $"HTTP {resp.Status}";
                if (resp.ErroRede == null) { Conectado = true; UltimaResposta = _agora; }   // o servidor respondeu (com erro)
                else Conectado = false;
                UltimoErro = msg;
                fim(null, msg, cod);
            });
        }
    }
}
