using System;
using System.Collections.Generic;
using System.Linq;
using Sinuca.Core;
using Sinuca.Core.Rede;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using Toque = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace Sinuca.Game
{
    /// <summary>
    /// Jogo 2D vista de cima para celular deitado (e PC): bola 8 (regras WPA) e sinuca brasileira (CBBS),
    /// <b>só PvP online</b> (matchmaking por rating) e um treino livre sozinho.
    ///
    /// Arquivos desta classe:
    ///  • Jogo2D.cs — mesa, entrada, fluxo da tacada (minha, do adversário ou reconstruída), desenho;
    ///  • Jogo2D.Interface.cs — telas (início, fila, VS, resultado, ranking, regras) e controles do HUD;
    ///  • Jogo2D.Placar.cs — placar do topo com as bolinhas 3D, o trilho das encaçapadas e o relógio da vez;
    ///  • Jogo2D.Online.cs — ligação com o <see cref="ClienteOnline"/> (fila, ações do adversário, mira ao vivo, W.O.).
    ///
    /// A mesa é desenhada a partir das medidas da física; física e regras vêm do núcleo (Sinuca.Core), numa
    /// <see cref="PartidaReplicada"/> que é igual nos dois aparelhos.
    /// Plano do núcleo (X largura, Y comprimento) → tela: x = Y (comprimento na horizontal), y = −X.
    /// </summary>
    public sealed partial class Jogo2D : MonoBehaviour
    {
        enum Tela { Inicio, Jogo, Resultado }
        enum Tipo { Online, Treino }

        [Header("Cena")]
        public Camera Camera;
        public SpriteRenderer SpriteMesa;
        public Sprite MesaPool, MesaSinuca;
        public Transform[] Bolas = new Transform[16];
        public Transform[] Sombras = new Transform[16];
        public SpriteRenderer Taco;
        public LineRenderer Guia, GuiaVisada, GuiaBranca;
        public Transform Fantasma;
        public SpriteRenderer[] MarcasCacapa = new SpriteRenderer[6];
        public Texture2D TexCirculo, Numeros;

        [Header("Interface")]
        public Shader ShaderVidro, ShaderLiquido;
        [Tooltip("Sinuca/UIBola (se vazio, é achado em Resources)")] public Shader ShaderBola;
        [Tooltip("Sinuca/UIAnel (se vazio, é achado em Resources)")] public Shader ShaderAnel;
        public Texture2D MesaDesfocada;
        public Font FonteNormal, FonteForte, FonteSerif;

        const float VelMax = 7.2f;
        const double LinhaBranca = 0.3, LinhaAtingida = 0.55;
        const float EfeitoMaximo = 0.5f;

        PartidaReplicada _partida;
        IModalidade _modo => _partida?.Modo;
        Simulador _sim => _partida?.Sim;
        Tipo _tipo = Tipo.Online;
        string[] _nomes = { "Você", "Adversário" };
        Tela _tela = Tela.Inicio;
        bool _rolando;
        int _visada = -1, _cacapaCantada = -1;
        double _angulo;
        float _forca;
        Vector2 _efeito;
        float _tacadaAnimada;
        Tacada _tacadaPendente;
        DadosTacada _dadosEmCurso;
        bool _temPendente, _tacadaRemota;
        readonly float[] _cair = new float[16];
        readonly Matrix4x4[] _rot = new Matrix4x4[16];
        Material[] _matBola;
        Sons _sons;

        Previsao _previsao;
        double _prevAngulo = double.NaN;
        float _prevForca = -1;
        Vector2 _prevEfeito;
        int _prevVersao, _versaoMesa;

        int _dedoMira = -1, _dedoForca = -1, _dedoFino = -1, _dedoEfeito = -1, _dedoBranca = -1;
        Vector2 _inicioMira, _inicioFino;
        bool _moveuMira;
        double _anguloInicioFino, _anguloDedoAnterior;

        // ------------------------------------------------------------------ conversões
        public static Vector3 TelaDe(V2 p, float z = 0) => new Vector3((float)p.Y, -(float)p.X, z);
        public static V2 ParaPlano(Vector3 t) => new V2(-t.y, t.x);
        static Vector3 DirTela(double ang) { var d = V2.Angulo(ang); return new Vector3((float)d.Y, -(float)d.X, 0); }

        void OnEnable() => EnhancedTouchSupport.Enable();
        void OnDisable() => EnhancedTouchSupport.Disable();

        void Start()
        {
            Application.targetFrameRate = 60;
            _sons = gameObject.AddComponent<Sons>();
            _matBola = Bolas.Select(b => b ? b.GetComponent<Renderer>().material : null).ToArray();
            foreach (var m in _matBola) if (m) m.SetTexture("_Numeros", Numeros);
            for (int i = 0; i < 16; i++) _rot[i] = Matrix4x4.Rotate(Quaternion.Euler(70 + i * 23, i * 47, 0));
            if (!ShaderBola) ShaderBola = Shader.Find("Sinuca/UIBola");
            if (!ShaderAnel) ShaderAnel = Shader.Find("Sinuca/UIAnel");
            MontarInterface();
            MontarPlacar();
            PrepararPartida(new PartidaReplicada("bola8", 0, Environment.TickCount));   // atrás do início: o triângulo arrumado
            Enquadrar();
            IniciarOnline();
            MostrarInicio();
        }

        void Enquadrar()
        {
            if (!Camera) return;
            // mesa grande na tela: o pano ocupa a tela; as tabelas de cima e de baixo ficam rentes à borda e o placar
            // passa por cima da tabela de cima
            float comp = 2.54f + 2 * 0.02f, larg = 1.27f + 2 * 0.02f;
            float aspecto = (float)Screen.width / Mathf.Max(1, Screen.height);
            Camera.orthographic = true;
            Camera.orthographicSize = Mathf.Max(larg / 2, comp / 2 / aspecto);
            Camera.transform.position = new Vector3(0, 0, -10);
        }

        /// <summary>Troca a partida mostrada (nova, treino ou reconstruída do servidor) e prepara a mesa.</summary>
        void PrepararPartida(PartidaReplicada p)
        {
            _partida = p;
            var modo = p.Modo;
            SpriteMesa.sprite = modo is ModalidadeSinuca ? MesaSinuca : MesaPool;
            SpriteMesa.material.mainTexture = SpriteMesa.sprite.texture;   // material próprio (o batcher ignora a textura do sprite)
            for (int i = 0; i < 16; i++)
            {
                bool usa = i < modo.NumBolas;
                Bolas[i].gameObject.SetActive(usa);
                Sombras[i].gameObject.SetActive(usa);
                if (!usa) continue;
                _matBola[i].SetColor("_Cor", Visual.CorBola(modo, i));
                _matBola[i].SetFloat("_Listrada", modo.Listrada(i) ? 1 : 0);
                _matBola[i].SetFloat("_Numero", i == 0 ? 0 : Visual.Numero(modo, i));
                _matBola[i].SetFloat("_Escurecer", 0);
                _cair[i] = 0;
            }
            for (int k = 0; k < MarcasCacapa.Length; k++)
                if (MarcasCacapa[k] && k < modo.Mesa.Cacapas.Count) MarcasCacapa[k].transform.position = TelaDe(modo.Mesa.Cacapas[k].Furo, -0.12f);
            _rolando = false; _temPendente = false; _dadosEmCurso = null;
            _versaoMesa++;
            ReiniciarPlacar();
        }

        void NovoTreino(string codigo)
        {
            _tipo = Tipo.Treino;
            _infoFim = null;
            _nomes = new[] { "Treino", "Treino" };
            PrepararPartida(new PartidaReplicada(codigo, 0, Environment.TickCount));
            EntrarNaMesa();
            Avisar("Treino livre: jogue sozinho, sem rating.");
            ComecarVez();
        }

        void EntrarNaMesa()
        {
            _tela = Tela.Jogo;
            _resultadoMostrado = false;
            Esconder();
            _hud.SetActive(true);
        }

        void ComecarVez()
        {
            if (_modo.Encerrada) { FimDaPartida(); return; }
            _visada = _modo.VisadaPadrao(_sim);
            _cacapaCantada = -1;
            _forca = 0; _efeito = Vector2.zero;
            _tempoEnviado = false;
            _miraRecebida = false;
            _ultimoSegundo = -1;
            MirarNoAlvo();
            if (MinhaVezOnline) _sons.Vibrar(25);   // no celular: "sua vez"
        }

        void MirarNoAlvo()
        {
            int alvo = _visada > 0 ? _visada : _modo.Alvos(_sim).OrderBy(b => (_sim.Bolas[b].Pos - _sim.Bolas[0].Pos).Len).DefaultIfEmpty(-1).First();
            if (alvo > 0 && _sim.Bolas[alvo].NaMesa) _angulo = (_sim.Bolas[alvo].Pos - _sim.Bolas[0].Pos).Ang;
        }

        /// <summary>Quem está na frente do aparelho pode mexer agora (mirar, força, efeito, bater).</summary>
        bool PossoJogar =>
            _tela == Tela.Jogo && _partida != null && !_rolando && !_modo.Encerrada && !_folhaDecisao.activeSelf && !_regras.activeSelf
            && !IntroAtiva && (_tipo == Tipo.Treino || MinhaVezOnline);

        int _ultimaLargura, _ultimaAltura;

        void Update()
        {
            if (Screen.width != _ultimaLargura || Screen.height != _ultimaAltura) { Enquadrar(); _ultimaLargura = Screen.width; _ultimaAltura = Screen.height; }
            float dt = Time.deltaTime;
            AtualizarOnline(dt);
            if (_tela == Tela.Jogo)
            {
                if (_rolando)
                {
                    if (_temPendente)
                    {
                        _tacadaAnimada += dt * (_tacadaRemota ? 7f : 9f);
                        if (_tacadaAnimada >= 1)
                        {
                            _temPendente = false;
                            _sim.Bater(_tacadaPendente);
                            _sons.NovaTacada(_forca);
                        }
                    }
                    else
                    {
                        bool seguindo = _sim.Avancar(dt);
                        _sons.Ler(_sim.Relatorio);
                        if (!seguindo) Terminou();
                    }
                }
                else
                {
                    if (_tipo == Tipo.Online) ProcessarAcaoRemota();
                    if (PossoJogar) Entrada();
                }
            }
            Desenhar(dt);
            AtualizarInterface(dt);
            AtualizarPlacar(dt);
        }

        // ------------------------------------------------------------------ entrada
        struct Ponteiro { public int Id; public Vector2 Pos, Delta; public bool Comecou, Terminou; }

        List<Ponteiro> Ponteiros()
        {
            var l = new List<Ponteiro>();
            foreach (var t in Toque.activeTouches)
                l.Add(new Ponteiro
                {
                    Id = t.touchId, Pos = t.screenPosition, Delta = t.delta,
                    Comecou = t.phase == UnityEngine.InputSystem.TouchPhase.Began,
                    Terminou = t.phase == UnityEngine.InputSystem.TouchPhase.Ended || t.phase == UnityEngine.InputSystem.TouchPhase.Canceled
                });
            var m = Mouse.current;
            if (l.Count == 0 && m != null && (m.leftButton.isPressed || m.leftButton.wasReleasedThisFrame))
                l.Add(new Ponteiro
                {
                    Id = 999, Pos = m.position.ReadValue(), Delta = m.delta.ReadValue(),
                    Comecou = m.leftButton.wasPressedThisFrame, Terminou = m.leftButton.wasReleasedThisFrame
                });
            return l;
        }

        static bool Sobre(RectTransform rt, Vector2 tela, float folga = 0)
        {
            if (!rt || !rt.gameObject.activeInHierarchy) return false;
            var c = new Vector3[4];
            rt.GetWorldCorners(c);
            return tela.x >= c[0].x - folga && tela.x <= c[2].x + folga && tela.y >= c[0].y - folga && tela.y <= c[2].y + folga;
        }

        static bool SobreBotao(int id)
        {
            var es = EventSystem.current;
            if (!es) return false;
            return id == 999 ? es.IsPointerOverGameObject() : es.IsPointerOverGameObject(id);
        }

        V2 NoPlano(Vector2 tela) => ParaPlano(Camera.ScreenToWorldPoint(new Vector3(tela.x, tela.y, 10)));

        void Entrada()
        {
            float escala = _ui.Canvas.scaleFactor;
            foreach (var p in Ponteiros())
            {
                if (p.Comecou)
                {
                    var noPlano = NoPlano(p.Pos);
                    if (_painelEfeito.activeSelf) _dedoEfeito = p.Id;
                    else if (Sobre(_barraForca.rectTransform, p.Pos, 60 * escala)) { _dedoForca = p.Id; _forca = 0; }
                    else if (Sobre(_ajuste.rectTransform, p.Pos, 30 * escala)) { _dedoFino = p.Id; _inicioFino = p.Pos; _anguloInicioFino = _angulo; }
                    else if (SobreBotao(p.Id)) continue;
                    else if (_modo.BrancaNaMao && (noPlano - _sim.Bolas[0].Pos).Len < _modo.Mesa.RaioBola * 4) _dedoBranca = p.Id;
                    else { _dedoMira = p.Id; _inicioMira = p.Pos; _moveuMira = false; _anguloDedoAnterior = AnguloDoDedo(p.Pos); }
                }

                if (p.Id == _dedoEfeito)
                {
                    var rt = _bolaEfeitoGrande.rectTransform;
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, p.Pos, null, out var local);
                    var v = local / (rt.rect.width * 0.5f);
                    if (v.magnitude <= 1.25f) _efeito = Vector2.ClampMagnitude(v, 1f) * EfeitoMaximo;
                    if (p.Terminou) _dedoEfeito = -1;
                }
                else if (p.Id == _dedoForca)
                {
                    _forca = Mathf.Clamp01(_forca - p.Delta.y / (Screen.height * 0.42f));
                    if (p.Terminou)
                    {
                        _dedoForca = -1;
                        if (_forca > 0.02f) Bater(new Tacada(_angulo, VelocidadeDaForca(_forca), _efeito.x, _efeito.y));
                        else _forca = 0;
                    }
                }
                else if (p.Id == _dedoFino)
                {
                    _angulo = _anguloInicioFino + (p.Pos.y - _inicioFino.y) / Screen.height * (5 * Math.PI / 180);
                    if (p.Terminou) _dedoFino = -1;
                }
                else if (p.Id == _dedoBranca)
                {
                    _modo.PosicionarBranca(_sim, NoPlano(p.Pos));
                    _versaoMesa++;
                    if (p.Terminou) _dedoBranca = -1;
                }
                else if (p.Id == _dedoMira)
                {
                    if ((p.Pos - _inicioMira).magnitude > 8 * escala) _moveuMira = true;
                    if (_moveuMira)
                    {
                        double a = AnguloDoDedo(p.Pos);
                        double da = a - _anguloDedoAnterior;
                        if (da > Math.PI) da -= 2 * Math.PI; else if (da < -Math.PI) da += 2 * Math.PI;
                        _angulo += da * 0.6;
                        _anguloDedoAnterior = a;
                    }
                    if (p.Terminou) { _dedoMira = -1; if (!_moveuMira) Tocou(NoPlano(p.Pos)); }
                }
            }
            var kb = Keyboard.current;
            if (kb != null)
            {
                double g = (kb.leftShiftKey.isPressed ? .05 : .5) * Time.deltaTime;
                if (kb.aKey.isPressed) _angulo += g;
                if (kb.dKey.isPressed) _angulo -= g;
                for (int n = 1; n <= 7 && _modo is ModalidadeSinuca; n++)
                    if (kb[(Key)((int)Key.Digit1 + n - 1)].wasPressedThisFrame && _modo.PodeVisar(n) && _sim.Bolas[n].NaMesa) Visar(n);
            }
        }

        double AnguloDoDedo(Vector2 tela) => (NoPlano(tela) - _sim.Bolas[0].Pos).Ang;

        /// <summary>Toque rápido: numa caçapa (quando precisa cantar) canta; numa bola (sinuca) canta a bola; no pano aponta.</summary>
        void Tocou(V2 alvo)
        {
            if (_modo.PrecisaCantarCacapa(_sim))
                foreach (var cp in _modo.Mesa.Cacapas)
                    if ((cp.Furo - alvo).Len < 0.11) { _cacapaCantada = cp.Id; Avisar("Caçapa cantada para a 8."); return; }
            for (int v = 1; v < _modo.NumBolas; v++)
                if (_sim.Bolas[v].NaMesa && (_sim.Bolas[v].Pos - alvo).Len < _modo.Mesa.RaioBola * 1.7)
                {
                    if (_modo.PodeVisar(v) && _modo is ModalidadeSinuca) Visar(v);
                    _angulo = (_sim.Bolas[v].Pos - _sim.Bolas[0].Pos).Ang;
                    return;
                }
            var d = alvo - _sim.Bolas[0].Pos;
            if (d.Len > _modo.Mesa.RaioBola * 1.2) _angulo = d.Ang;
        }

        void Visar(int v)
        {
            _visada = v;
            var ms = (ModalidadeSinuca)_modo;
            Avisar($"Visada: {Core.Bolas.Nome[v]}" + (ms.Partida.ComCastigo(v) ? " (com castigo)" : " (livre)"));
            _angulo = (_sim.Bolas[v].Pos - _sim.Bolas[0].Pos).Ang;
        }

        static double VelocidadeDaForca(float f) => 0.3 + Math.Pow(f, 1.5) * (VelMax - 0.3);
        static float ForcaDaVelocidade(double v) => Mathf.Clamp01((float)Math.Pow(Math.Max(0, (v - 0.3) / (VelMax - 0.3)), 1 / 1.5));

        // ------------------------------------------------------------------ tacada
        /// <summary>Eu bati (dedo solto na barra de força).</summary>
        void Bater(Tacada t)
        {
            // sem caçapa cantada para a 8: canta a caçapa para onde a previsão manda a bola
            if (_modo.PrecisaCantarCacapa(_sim) && _cacapaCantada < 0) _cacapaCantada = CacapaProvavel();
            V2? branca = _modo.BrancaNaMao ? _sim.Bolas[0].Pos : (V2?)null;
            DadosTacada d;
            if (_tipo == Tipo.Online)
            {
                // resolve num clone e manda na hora: o adversário começa a ver a tacada sem esperar ela parar aqui
                var j = _partida.PrepararTacada(branca, _visada, _cacapaCantada, t);
                _online.Enviar(j.Tipo, j.Dados.ParaDict(), j.ProximaVez, j.Vencedor);
                d = j.Dados;
                _temposSeguidos = 0;
            }
            else d = new DadosTacada { Branca = branca, Visada = _visada, Cacapa = _cacapaCantada, Golpe = t };
            ComecarTacada(d, remota: false);
        }

        /// <summary>Relógio estourou na minha vez: tacada nula (a branca fica parada, falta para o adversário).</summary>
        void TempoEsgotado()
        {
            if (_tempoEnviado || _rolando || _tipo != Tipo.Online) return;
            _tempoEnviado = true;
            if (_folhaDecisao.activeSelf) { _folhaDecisao.SetActive(false); _modo.Aceitar(); }
            _painelEfeito.SetActive(false);
            _dedoForca = _dedoMira = _dedoFino = _dedoBranca = _dedoEfeito = -1;
            var j = _partida.PrepararTempoEsgotado(_visada);
            _online.Enviar(j.Tipo, j.Dados.ParaDict(), j.ProximaVez, j.Vencedor);
            _temposSeguidos++;
            Avisar(_temposSeguidos >= 2 ? "Tempo esgotado! Mais um e você perde por W.O." : "Tempo esgotado: falta.", true);
            _forca = 0;
            ComecarTacada(j.Dados, remota: false);
        }

        void ComecarTacada(DadosTacada d, bool remota)
        {
            _dadosEmCurso = d;
            _tacadaRemota = remota;
            _tacadaPendente = _partida.IniciarTacada(d);
            _temPendente = true; _tacadaAnimada = 0;
            _rolando = true;
            _painelEfeito.SetActive(false);
            _versaoMesa++;
            MarcarInicioDaTacada();
        }

        int CacapaProvavel()
        {
            var alvo = _previsao != null && _previsao.Atingida.Count > 0 ? _previsao.Atingida[_previsao.Atingida.Count - 1] : _sim.Bolas[Math.Min(8, _modo.NumBolas - 1)].Pos;
            return _modo.Mesa.Cacapas.OrderBy(c => (c.Furo - alvo).Len).First().Id;
        }

        void Terminou()
        {
            _rolando = false;
            var r = _partida.TerminarTacada(_dadosEmCurso);
            _dadosEmCurso = null;
            _versaoMesa++;
            Avisar(r.Texto, r.Falta);
            for (int i = 0; i < _modo.NumBolas; i++) if (_sim.Bolas[i].NaMesa) { _cair[i] = 0; _matBola[i].SetFloat("_Escurecer", 0); }
            _forca = 0;
            RegistrarResultado(r);
            if (_modo.Encerrada) { FimDaPartida(); return; }
            if (r.PodeRecusar || r.PodeArrumarDeNovo)
            {
                if (_tipo == Tipo.Treino) _modo.Aceitar();
                else if (MinhaVezOnline) { ComecarVez(); MostrarDecisao(r); return; }
                else _folhaDecisaoRemota = true;
            }
            ComecarVez();
        }

        // ------------------------------------------------------------------ desenho da mesa
        void Desenhar(float dt)
        {
            if (_sim == null) return;
            float R = (float)_modo.Mesa.RaioBola;
            for (int i = 0; i < _modo.NumBolas; i++)
            {
                var b = _sim.Bolas[i];
                bool caindo = !b.NaMesa && b.Cacapa >= 0 && b.Estado == EstadoMovimento.Cacapada && _cair[i] < 1 && _rolando;
                bool ve = b.NaMesa || caindo;
                Bolas[i].gameObject.SetActive(ve);
                Sombras[i].gameObject.SetActive(b.NaMesa);
                if (!ve) continue;
                float escala = 2 * R;
                var pos = TelaDe(b.Pos);
                if (caindo)
                {
                    _cair[i] = Mathf.Min(1, _cair[i] + dt * 3.5f);
                    pos = Vector3.Lerp(pos, TelaDe(_modo.Mesa.Cacapas[b.Cacapa].Furo), Mathf.SmoothStep(0, 1, _cair[i]));
                    escala *= Mathf.Lerp(1f, 0.7f, _cair[i]);
                    _matBola[i].SetFloat("_Escurecer", _cair[i]);
                }
                Bolas[i].position = new Vector3(pos.x, pos.y, -0.1f - i * 0.001f);
                Bolas[i].localScale = new Vector3(escala, escala, 1);
                Sombras[i].position = new Vector3(pos.x + R * 0.15f, pos.y - R * 0.2f, -0.05f);
                Sombras[i].localScale = Vector3.one * (R / 0.027f);
                var w = new Vector3((float)b.W.Y, -(float)b.W.X, (float)b.W.Z);
                float ang = w.magnitude * dt;
                if (ang > 1e-5f) _rot[i] = RotacaoDireita(w / w.magnitude, ang) * _rot[i];
                _matBola[i].SetMatrix("_Rot", _rot[i]);
            }

            var branca = TelaDe(_sim.Bolas[0].Pos);
            var dir = DirTela(_angulo);
            bool emJogo = _tela == Tela.Jogo && !_folhaDecisao.activeSelf && !_modo.Encerrada && !IntroAtiva;
            bool remoto = _tipo == Tipo.Online && !MinhaVezOnline;
            // na vez do adversário o taco dele aparece quando a mira chega (ou na hora da tacada)
            bool tacoRemotoVisivel = !remoto || _temPendente || (_online?.MiraAdv != null && _miraRecebida);
            bool mirando = emJogo && (!_rolando || _temPendente) && _sim.Bolas[0].NaMesa && tacoRemotoVisivel;

            Taco.gameObject.SetActive(mirando);
            Taco.color = new Color(1, 1, 1, remoto ? 0.8f : 1);
            float recuo = R + 0.012f + _forca * 0.22f;
            if (_temPendente) recuo = Mathf.Lerp(recuo, R * 0.9f, _tacadaAnimada * _tacadaAnimada);
            var lado = new Vector3(-dir.y, dir.x, 0);
            Taco.transform.position = branca - dir * recuo + lado * (-_efeito.x * R * 0.8f) + new Vector3(0, 0, -0.2f);
            Taco.transform.rotation = Quaternion.FromToRotation(Vector3.right, dir);

            // marcas das caçapas quando é preciso cantar a da 8
            bool cantar = mirando && !remoto && _modo.PrecisaCantarCacapa(_sim);
            for (int k = 0; k < MarcasCacapa.Length; k++)
            {
                if (!MarcasCacapa[k]) continue;
                bool esta = k == _cacapaCantada;
                MarcasCacapa[k].gameObject.SetActive(cantar || (esta && mirando && _modo.PrecisaCantarCacapa(_sim)));
                MarcasCacapa[k].color = esta ? Vidro.Ouro400 : new Color(1, 1, 1, .35f + .25f * Mathf.Sin(Time.time * 4));
                MarcasCacapa[k].transform.localScale = Vector3.one * (esta ? 0.16f : 0.13f);
            }

            bool guia = mirando && !_temPendente;
            Guia.enabled = GuiaVisada.enabled = GuiaBranca.enabled = false;
            Fantasma.gameObject.SetActive(false);
            if (!guia) return;

            float forcaPrev = Mathf.Max(_forca, 0.45f);
            if (_previsao == null || _prevAngulo != _angulo || Mathf.Abs(_prevForca - forcaPrev) > 0.02f || _prevEfeito != _efeito || _prevVersao != _versaoMesa)
            {
                _previsao = Previsao.Calcular(_sim, new Tacada(_angulo, VelocidadeDaForca(forcaPrev), _efeito.x, _efeito.y), LinhaBranca, LinhaAtingida);
                _prevAngulo = _angulo; _prevForca = forcaPrev; _prevEfeito = _efeito; _prevVersao = _versaoMesa;
            }
            var pv = _previsao;
            float alfa = remoto ? 0.45f : 1f;
            int k0 = pv.BolaAtingida >= 0 ? IndiceDoContato(pv) : pv.Branca.Count - 1;
            Linha(Guia, pv.Branca, 0, k0);
            if (pv.BolaAtingida >= 0)
            {
                Fantasma.gameObject.SetActive(true);
                Fantasma.position = TelaDe(pv.PontoDeContato, -0.09f);
                Fantasma.localScale = Vector3.one * 2 * R;
                // só a linha da branca até a bola que ela vai acertar (sem os caminhos depois do choque)
                bool certa = _modo.Alvos(_sim).Contains(pv.BolaAtingida) && (!(_modo is ModalidadeSinuca) || pv.BolaAtingida == _visada);
                GuiaVisada.startColor = GuiaVisada.endColor = certa ? new Color(1, 1, 1, .9f * alfa) : new Color(1f, .35f, .3f, .95f * alfa);
                Guia.startColor = Guia.endColor = certa ? new Color(1, 1, 1, .85f * alfa) : new Color(1f, .45f, .4f, .85f * alfa);
            }
            else Guia.startColor = Guia.endColor = new Color(1, 1, 1, .6f * alfa);
        }

        static int IndiceDoContato(Previsao p)
        {
            for (int i = 0; i < p.Branca.Count; i++) if ((p.Branca[i] - p.PontoDeContato).Len < 1e-9) return i;
            return p.Branca.Count - 1;
        }

        static void Linha(LineRenderer lr, List<V2> pts, int de, int ate)
        {
            if (!lr || ate - de < 1) return;
            lr.enabled = true;
            lr.positionCount = ate - de + 1;
            for (int i = de; i <= ate; i++) lr.SetPosition(i - de, TelaDe(pts[i], -0.08f));
        }

        static Matrix4x4 RotacaoDireita(Vector3 k, float a)
        {
            float c = Mathf.Cos(a), s = Mathf.Sin(a), t = 1 - c;
            var m = Matrix4x4.identity;
            m.m00 = t * k.x * k.x + c; m.m01 = t * k.x * k.y - s * k.z; m.m02 = t * k.x * k.z + s * k.y;
            m.m10 = t * k.x * k.y + s * k.z; m.m11 = t * k.y * k.y + c; m.m12 = t * k.y * k.z - s * k.x;
            m.m20 = t * k.x * k.z - s * k.y; m.m21 = t * k.y * k.z + s * k.x; m.m22 = t * k.z * k.z + c;
            return m;
        }
    }
}
