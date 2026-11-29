using System;
using System.Collections.Generic;
using System.Linq;
using Sinuca.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.UI;
using Toque = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace Sinuca.Game
{
    /// <summary>
    /// Sinuca 2D vista de cima, para celular deitado (também roda no PC com o mouse).
    /// Mesa = imagem renderizada do modelo do Ateliê; bolas, taco e linhas por cima; interface de vidro e ouro
    /// líquido (identidade do Áurea). Física e regras vêm do núcleo (Sinuca.Core).
    ///
    /// Plano do núcleo (X largura, Y comprimento) → tela: x = Y (comprimento na horizontal), y = −X.
    /// </summary>
    public sealed class Jogo2D : MonoBehaviour
    {
        enum Modo { Menu, BrancaNaMao, Mirando, Rolando, Recusa, IAPensando, Fim }
        enum Tipo { ContraIA, DoisJogadores, Treino }

        [Header("Cena")]
        public Camera Camera;
        public Transform[] Bolas = new Transform[8];
        public Transform[] Sombras = new Transform[8];
        public Transform Taco;
        public LineRenderer Guia, GuiaVisada, GuiaBranca;
        public Transform Fantasma;
        public Texture2D TexBolaHud;

        [Header("Interface")]
        public Shader ShaderVidro, ShaderLiquido;
        public Texture2D MesaDesfocada;
        public Font FonteSans, FonteSansForte, FonteSerif;

        [Header("Partida")]
        [Range(0, 3)] public int Dificuldade = 1;

        const float LarguraImagemMesa = 3.2f, AlturaImagemMesa = 1.8f;
        const float VelMax = 7.0f;

        EspecMesa _mesa;
        Simulador _sim;
        Partida _partida;
        Adversario _ia;
        Tipo _tipo = Tipo.ContraIA;
        string[] _nomes = { "Você", "Computador" };
        Modo _modo = Modo.Menu;
        int _visada;
        double _angulo;
        float _forca;
        Vector2 _efeito;
        IEnumerator<int> _pensamento;
        Jogada? _jogadaIA;
        float _tacadaAnimada;
        Tacada _tacadaPendente;
        bool _temPendente;
        readonly float[] _cair = new float[8];
        readonly Matrix4x4[] _rot = new Matrix4x4[8];
        Material[] _matBola;
        Sons _sons;

        // previsão
        Previsao _previsao;
        double _prevAngulo = double.NaN;
        float _prevForca = -1;
        Vector2 _prevEfeito;
        int _prevVersao, _versaoMesa;

        // toque
        int _dedoMira = -1, _dedoForca = -1, _dedoFino = -1, _dedoEfeito = -1;
        Vector2 _inicioMira, _inicioFino;
        bool _moveuMira;
        double _anguloInicioFino, _anguloDedoAnterior;
        Vector2 _luz = new Vector2(.3f, .8f);

        // ------------------------------------------------------------------ conversões
        public static Vector3 Tela(V2 p, float z = 0) => new Vector3((float)p.Y, -(float)p.X, z);
        public static V2 Plano(Vector3 t) => new V2(-t.y, t.x);
        static Vector3 DirTela(double ang) { var d = V2.Angulo(ang); return new Vector3((float)d.Y, -(float)d.X, 0); }

        public static Color CorBola(int i) => i switch
        {
            0 => new Color(.93f, .91f, .84f),
            1 => new Color(.72f, .04f, .04f),
            2 => new Color(.96f, .74f, .06f),
            3 => new Color(.03f, .42f, .16f),
            4 => new Color(.36f, .17f, .07f),
            5 => new Color(.05f, .17f, .62f),
            6 => new Color(.95f, .48f, .62f),
            _ => new Color(.03f, .03f, .035f),
        };

        void OnEnable() => EnhancedTouchSupport.Enable();
        void OnDisable() => EnhancedTouchSupport.Disable();

        void Start()
        {
            Application.targetFrameRate = 60;
            _mesa = new EspecMesa();
            _sim = new Simulador(_mesa);
            _sons = gameObject.AddComponent<Sons>();
            _matBola = Bolas.Select(b => b ? b.GetComponent<Renderer>().material : null).ToArray();
            for (int i = 0; i < 8; i++) _rot[i] = Matrix4x4.Rotate(Quaternion.Euler(70 + i * 23, i * 47, 0));
            Enquadrar();
            MontarInterface();
            _partida = new Partida(_mesa, 0);   // a mesa arrumada fica atrás do menu
            _partida.ArrumarSaida(_sim);
            AbrirMenu();
        }

        /// <summary>Só a mesa na tela: cabe a mesa inteira (madeira incluída), com uma faixa em cima para o placar.</summary>
        void Enquadrar()
        {
            if (!Camera) return;
            float compTotal = 2.89f, largTotal = 1.62f;
            float aspecto = (float)Screen.width / Mathf.Max(1, Screen.height);
            Camera.orthographic = true;
            Camera.orthographicSize = Mathf.Max(largTotal / 2 * 1.13f, compTotal / 2 * 1.02f / aspecto);
            Camera.transform.position = new Vector3(0, 0.05f, -10);
        }

        void NovaPartida(Tipo tipo)
        {
            _tipo = tipo;
            _nomes = tipo switch
            {
                Tipo.ContraIA => new[] { "Você", new[] { "Iniciante", "Amador", "Bom de taco", "Craque" }[Dificuldade] },
                Tipo.DoisJogadores => new[] { "Jogador 1", "Jogador 2" },
                _ => new[] { "Treino", "Treino" },
            };
            int quemSai = tipo == Tipo.Treino ? 0 : (UnityEngine.Random.value < 0.5f ? 0 : 1);
            _partida = new Partida(_mesa, quemSai);
            _partida.ArrumarSaida(_sim);
            _ia = new Adversario(new[] { NivelIA.Iniciante, NivelIA.Amador, NivelIA.Bom, NivelIA.Craque }[Dificuldade], Environment.TickCount);
            _versaoMesa++;
            FecharTudo();
            Avisar(tipo == Tipo.Treino ? "Treino livre: sem adversário." : $"Sorteio: {_nomes[quemSai]} sai.");
            ComecarVez();
        }

        bool VezDaIA => _tipo == Tipo.ContraIA && _partida.Vez == 1;

        void ComecarVez()
        {
            if (_partida.Fase == Fase.Encerrada) { MostrarFim(); return; }
            _visada = _partida.BolaDaVez;
            _forca = 0; _efeito = Vector2.zero;
            MirarNaVisada();
            if (VezDaIA)
            {
                _modo = Modo.IAPensando;
                _pensamento = _ia.Pensar(_partida, _sim.Clonar(), j => _jogadaIA = j).GetEnumerator();
                _jogadaIA = null;
                return;
            }
            _modo = _partida.BrancaNaMao ? Modo.BrancaNaMao : Modo.Mirando;
        }

        void MirarNaVisada()
        {
            if (_visada < 1 || !_sim.Bolas[_visada].NaMesa) return;
            _angulo = (_sim.Bolas[_visada].Pos - _sim.Bolas[0].Pos).Ang;
        }

        int _ultimaLargura, _ultimaAltura;

        void Update()
        {
            if (Screen.width != _ultimaLargura || Screen.height != _ultimaAltura) { Enquadrar(); _ultimaLargura = Screen.width; _ultimaAltura = Screen.height; }
            float dt = Time.deltaTime;
            switch (_modo)
            {
                case Modo.BrancaNaMao:
                case Modo.Mirando:
                    if (!VezDaIA) Entrada();
                    break;
                case Modo.Rolando:
                    if (_temPendente)
                    {
                        _tacadaAnimada += dt * 9f;
                        if (_tacadaAnimada >= 1) { _temPendente = false; _sim.Bater(_tacadaPendente); _sons.NovaTacada(_forca); }
                    }
                    else
                    {
                        bool seguindo = _sim.Avancar(dt);
                        _sons.Ler(_sim.Relatorio);
                        if (!seguindo) Terminou();
                    }
                    break;
                case Modo.IAPensando:
                    if (_pensamento != null)
                    {
                        var relogio = System.Diagnostics.Stopwatch.StartNew();
                        while (relogio.ElapsedMilliseconds < 10 && _pensamento.MoveNext()) { }
                        if (_jogadaIA.HasValue) { _pensamento = null; ExecutarIA(_jogadaIA.Value); }
                    }
                    break;
            }
            Desenhar(dt);
            AtualizarInterface(dt);
        }

        // ------------------------------------------------------------------ entrada (toque e mouse, coordenadas de tela)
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
            if (l.Count == 0 && m != null)
            {
                _luz = m.position.ReadValue() / new Vector2(Screen.width, Screen.height);
                if (m.leftButton.isPressed || m.leftButton.wasReleasedThisFrame)
                    l.Add(new Ponteiro
                    {
                        Id = 999, Pos = m.position.ReadValue(), Delta = m.delta.ReadValue(),
                        Comecou = m.leftButton.wasPressedThisFrame, Terminou = m.leftButton.wasReleasedThisFrame
                    });
            }
            else if (l.Count > 0) _luz = l[0].Pos / new Vector2(Screen.width, Screen.height);
            return l;
        }

        static bool Sobre(RectTransform rt, Vector2 tela, float folga = 0)
        {
            if (!rt || !rt.gameObject.activeInHierarchy) return false;
            var cantos = new Vector3[4];
            rt.GetWorldCorners(cantos);
            return tela.x >= cantos[0].x - folga && tela.x <= cantos[2].x + folga && tela.y >= cantos[0].y - folga && tela.y <= cantos[2].y + folga;
        }

        static bool SobreBotao(int id)
        {
            var es = EventSystem.current;
            if (!es) return false;
            return id == 999 ? es.IsPointerOverGameObject() : es.IsPointerOverGameObject(id);
        }

        void Entrada()
        {
            float escala = _ui.Canvas.scaleFactor;
            foreach (var p in Ponteiros())
            {
                if (p.Comecou)
                {
                    if (_painelEfeito.activeSelf) _dedoEfeito = p.Id;
                    else if (Sobre(_tuboForca.rectTransform, p.Pos, 70 * escala) && _modo == Modo.Mirando) { _dedoForca = p.Id; _forca = 0; }
                    else if (Sobre(_ajuste.rectTransform, p.Pos, 30 * escala)) { _dedoFino = p.Id; _inicioFino = p.Pos; _anguloInicioFino = _angulo; }
                    else if (SobreBotao(p.Id)) continue;
                    else
                    {
                        _dedoMira = p.Id; _inicioMira = p.Pos; _moveuMira = false;
                        _anguloDedoAnterior = AnguloDoDedo(p.Pos);
                    }
                }

                if (p.Id == _dedoEfeito)
                {
                    var rt = _bolaEfeitoGrande.rectTransform;
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, p.Pos, null, out var local);
                    var v = local / (rt.rect.width * 0.5f);
                    if (v.magnitude <= 1.25f) _efeito = Vector2.ClampMagnitude(v, 1f) * 0.5f;
                    if (p.Terminou) _dedoEfeito = -1;
                }
                else if (p.Id == _dedoForca)
                {
                    float curso = Screen.height * 0.42f;
                    _forca = Mathf.Clamp01(_forca - p.Delta.y / curso);   // puxar para baixo carrega
                    if (p.Terminou)
                    {
                        _dedoForca = -1;
                        if (_forca > 0.02f) Bater(new Tacada(_angulo, VelocidadeDaForca(_forca), _efeito.x, _efeito.y));
                        else _forca = 0;
                    }
                }
                else if (p.Id == _dedoFino)
                {
                    // arrastar a altura da tela inteira = 5 graus
                    _angulo = _anguloInicioFino + (p.Pos.y - _inicioFino.y) / Screen.height * (5 * Math.PI / 180);
                    if (p.Terminou) _dedoFino = -1;
                }
                else if (p.Id == _dedoMira)
                {
                    var alvo = Plano(Camera.ScreenToWorldPoint(new Vector3(p.Pos.x, p.Pos.y, 10)));
                    if (_modo == Modo.BrancaNaMao)
                    {
                        _partida.PosicionarBrancaNaMao(_sim, alvo);
                        _versaoMesa++;
                        MirarNaVisada();
                        if (p.Terminou) { _dedoMira = -1; _partida.Aceitar(); _modo = Modo.Mirando; }
                        continue;
                    }
                    if ((p.Pos - _inicioMira).magnitude > 8 * escala) _moveuMira = true;
                    if (_moveuMira)
                    {
                        // arrastar gira a mira em volta da branca (relativo: o dedo não precisa estar na linha)
                        double a = AnguloDoDedo(p.Pos);
                        double da = a - _anguloDedoAnterior;
                        if (da > Math.PI) da -= 2 * Math.PI; else if (da < -Math.PI) da += 2 * Math.PI;
                        _angulo += da * 0.6;
                        _anguloDedoAnterior = a;
                    }
                    if (p.Terminou)
                    {
                        _dedoMira = -1;
                        if (!_moveuMira) TocouNaMesa(alvo);
                    }
                }
            }
            var kb = Keyboard.current;
            if (kb != null)
            {
                double g = (kb.leftShiftKey.isPressed ? .05 : .5) * Time.deltaTime;
                if (kb.aKey.isPressed) _angulo += g;
                if (kb.dKey.isPressed) _angulo -= g;
                if (kb.spaceKey.wasPressedThisFrame && _modo == Modo.Mirando) Bater(new Tacada(_angulo, VelocidadeDaForca(0.5f), _efeito.x, _efeito.y));
            }
        }

        double AnguloDoDedo(Vector2 tela)
        {
            var mundo = Camera.ScreenToWorldPoint(new Vector3(tela.x, tela.y, 10));
            return (Plano(mundo) - _sim.Bolas[0].Pos).Ang;
        }

        /// <summary>Toque rápido: numa bola visável canta e mira nela; no pano aponta a mira para lá.</summary>
        void TocouNaMesa(V2 alvo)
        {
            for (int v = 1; v <= 7; v++)
                if (_sim.Bolas[v].NaMesa && (_sim.Bolas[v].Pos - alvo).Len < _mesa.RaioBola * 1.7 && _partida.PodeVisar(v))
                {
                    _visada = v;
                    MirarNaVisada();
                    Avisar("Visada: " + TextoVisada());
                    return;
                }
            var d = alvo - _sim.Bolas[0].Pos;
            if (d.Len > _mesa.RaioBola * 1.2) _angulo = d.Ang;
        }

        string TextoVisada() => $"{Core.Bolas.Nome[_visada]} · " + (_partida.ComCastigo(_visada) ? "com castigo" : "livre");

        static double VelocidadeDaForca(float f) => 0.3 + Math.Pow(f, 1.5) * (VelMax - 0.3);

        void ExecutarIA(Jogada j)
        {
            if (_partida.BrancaNaMao) _partida.PosicionarBrancaNaMao(_sim, j.PosBranca);
            _partida.Aceitar();
            _visada = j.Visada;
            _angulo = j.Tacada.Angulo;
            _efeito = new Vector2((float)j.Tacada.EfeitoX, (float)j.Tacada.EfeitoY);
            _forca = Mathf.Clamp01((float)Math.Pow(Math.Max(0, (j.Tacada.Velocidade - 0.3) / (VelMax - 0.3)), 1 / 1.5));
            Avisar($"{_nomes[1]} visa a {Core.Bolas.Nome[_visada]}.");
            Bater(j.Tacada);
        }

        void Bater(Tacada t)
        {
            _tacadaPendente = t; _temPendente = true; _tacadaAnimada = 0;
            _modo = Modo.Rolando;
        }

        void Terminou()
        {
            int quem = _partida.Vez;
            var d = _partida.Julgar(_visada, _sim.Relatorio, _sim);
            _versaoMesa++;
            Avisar(d.Falta != Falta.Nenhuma ? $"Falta: {Partida.TextoFalta(d.Falta)} · +7 para {_nomes[1 - quem]}" : $"{_nomes[quem]}: {d.Texto}",
                   d.Falta != Falta.Nenhuma);
            for (int i = 0; i < 8; i++) if (_sim.Bolas[i].NaMesa) _cair[i] = 0;
            _forca = 0;
            if (_partida.Fase == Fase.Encerrada) { MostrarFim(); return; }
            if (_partida.Complementar && _partida.Etapa == Etapa.Saida)
            {
                _partida.DefinirSaida(UnityEngine.Random.value < 0.5f ? 0 : 1);
                _partida.ArrumarSaida(_sim);
            }
            if (_partida.RecusaDisponivel && !VezDaIA && _tipo != Tipo.Treino) { MostrarRecusa(d); return; }
            if (_partida.RecusaDisponivel) _partida.Aceitar();
            ComecarVez();
        }

        // ------------------------------------------------------------------ desenho da mesa
        void Desenhar(float dt)
        {
            float R = (float)_mesa.RaioBola;
            for (int i = 0; i < 8; i++)
            {
                if (!Bolas[i]) continue;
                var b = _sim.Bolas[i];
                bool caindo = !b.NaMesa && b.Cacapa >= 0 && b.Estado == EstadoMovimento.Cacapada && _cair[i] < 1;
                bool ve = b.NaMesa || caindo;
                Bolas[i].gameObject.SetActive(ve);
                if (Sombras[i]) Sombras[i].gameObject.SetActive(b.NaMesa);
                if (!ve) continue;
                float escala = 2 * R;
                var pos = Tela(b.Pos);
                if (caindo)
                {
                    // cai na caçapa: vai para o centro do furo, encolhe e escurece
                    _cair[i] = Mathf.Min(1, _cair[i] + dt * 3.5f);
                    var furo = Tela(_mesa.Cacapas[b.Cacapa].Furo);
                    pos = Vector3.Lerp(pos, furo, Mathf.SmoothStep(0, 1, _cair[i]));
                    escala *= Mathf.Lerp(1f, 0.72f, _cair[i]);
                    _matBola[i].SetColor("_Cor", Color.Lerp(CorBola(i), Color.black, _cair[i] * .85f));
                }
                else if (_matBola[i]) _matBola[i].SetColor("_Cor", CorBola(i));
                Bolas[i].position = new Vector3(pos.x, pos.y, -0.1f - i * 0.001f);
                Bolas[i].localScale = new Vector3(escala, escala, 1);
                if (Sombras[i]) Sombras[i].position = new Vector3(pos.x + R * 0.18f, pos.y - R * 0.22f, -0.05f);
                var w = new Vector3((float)b.W.Y, -(float)b.W.X, (float)b.W.Z);
                float ang = w.magnitude * dt;
                if (ang > 1e-5f) _rot[i] = RotacaoDireita(w / w.magnitude, ang) * _rot[i];
                if (_matBola[i]) _matBola[i].SetMatrix("_Rot", _rot[i]);
            }

            var branca = Tela(_sim.Bolas[0].Pos);
            var dir = DirTela(_angulo);
            bool mirando = (_modo == Modo.Mirando || _modo == Modo.BrancaNaMao || _modo == Modo.IAPensando || _temPendente) && _sim.Bolas[0].NaMesa;

            if (Taco)
            {
                Taco.gameObject.SetActive(mirando);
                float recuo = R + 0.012f + _forca * 0.22f;
                if (_temPendente) recuo = Mathf.Lerp(recuo, R * 0.9f, _tacadaAnimada * _tacadaAnimada);
                var lado = new Vector3(-dir.y, dir.x, 0);
                Taco.position = branca - dir * recuo + lado * (-_efeito.x * R * 0.8f) + new Vector3(0, 0, -0.2f);
                Taco.rotation = Quaternion.FromToRotation(Vector3.right, dir);
            }

            bool guia = mirando && !VezDaIA && !_temPendente && _modo != Modo.Menu;
            Guia.enabled = GuiaVisada.enabled = GuiaBranca.enabled = false;
            Fantasma.gameObject.SetActive(false);
            if (!guia) return;

            // previsão pela física: recalcula só quando a mira, a força ou o efeito mudam
            float forcaPrev = Mathf.Max(_forca, 0.45f);
            if (_previsao == null || _prevAngulo != _angulo || Mathf.Abs(_prevForca - forcaPrev) > 0.02f || _prevEfeito != _efeito || _prevVersao != _versaoMesa)
            {
                _previsao = Previsao.Calcular(_sim, new Tacada(_angulo, VelocidadeDaForca(forcaPrev), _efeito.x, _efeito.y));
                _prevAngulo = _angulo; _prevForca = forcaPrev; _prevEfeito = _efeito; _prevVersao = _versaoMesa;
            }
            var pv = _previsao;
            int k = pv.BolaAtingida >= 0 ? IndiceDoContato(pv) : pv.Branca.Count - 1;
            Linha(Guia, pv.Branca, 0, k);
            if (pv.BolaAtingida >= 0)
            {
                Fantasma.gameObject.SetActive(true);
                Fantasma.position = Tela(pv.PontoDeContato, -0.09f);
                Fantasma.localScale = Vector3.one * 2 * R;
                Linha(GuiaBranca, pv.Branca, k, pv.Branca.Count - 1);
                Linha(GuiaVisada, pv.Atingida, 0, pv.Atingida.Count - 1);
                bool certa = pv.BolaAtingida == _visada;
                GuiaVisada.startColor = GuiaVisada.endColor = certa ? new Color(1, 1, 1, .9f) : new Color(1f, .35f, .3f, .95f);
                Guia.startColor = Guia.endColor = certa ? new Color(1, 1, 1, .8f) : new Color(1f, .45f, .4f, .8f);
            }
            else Guia.startColor = Guia.endColor = new Color(1, 1, 1, .6f);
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
            for (int i = de; i <= ate; i++) lr.SetPosition(i - de, Tela(pts[i], -0.08f));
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

        // ------------------------------------------------------------------ interface de vidro
        Vidro _ui;
        GameObject _hud, _menu, _painelEfeito, _folhaRecusa, _folhaFim, _folhaRegras;
        Image _placar, _lado0, _lado1, _tuboForca, _ajuste, _orbe, _pontoEfeito, _bolaEfeitoGrande, _pontoEfeitoGrande, _chipVisada, _corVisada, _aviso, _faixa, _bolaDaVez, _liquidoFim;
        Text _nome0, _nome1, _pts0, _pts1, _txtEtapa, _txtVisada, _txtAviso, _txtFaixa, _txtFim, _txtPlacarFim, _txtRecusa, _txtForca, _txtSom;
        readonly Text[] _niveis = new Text[4];
        readonly Image[] _botoesNivel = new Image[4];
        readonly Image[] _tracos = new Image[11];
        Button _encerrar;
        float _avisoAte, _avisoAlfa, _fimTempo;

        void MontarInterface()
        {
            _ui = new Vidro(transform, ShaderVidro, ShaderLiquido, MesaDesfocada, FonteSans, FonteSansForte, FonteSerif, TexBolaHud);
            var c = new Vector2(.5f, .5f);
            var raiz = _ui.Raiz;

            // ---------------- HUD
            _hud = new GameObject("HUD", typeof(RectTransform));
            Vidro.Esticar(Vidro.Rt(_hud, raiz, c, c, Vector2.zero, Vector2.zero));

            _placar = _ui.Painel(_hud.transform, "Placar", new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -14), new Vector2(900, 92), 46);
            _lado0 = _ui.Painel(_placar.transform, "Lado0", new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(8, 0), new Vector2(360, 76), 38, 0, .05f);
            _lado1 = _ui.Painel(_placar.transform, "Lado1", new Vector2(1, .5f), new Vector2(1, .5f), new Vector2(-8, 0), new Vector2(360, 76), 38, 0, .05f);
            _nome0 = _ui.Texto(_lado0.transform, "Nome", "Você", 30, Vidro.Claro, TextAnchor.MiddleLeft, new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(28, 0), new Vector2(230, 60), true);
            _pts0 = _ui.Texto(_lado0.transform, "Pontos", "0", 48, Vidro.Ouro200, TextAnchor.MiddleRight, new Vector2(1, .5f), new Vector2(1, .5f), new Vector2(-26, 0), new Vector2(110, 70), serif: true);
            _nome1 = _ui.Texto(_lado1.transform, "Nome", "Computador", 30, Vidro.Claro, TextAnchor.MiddleRight, new Vector2(1, .5f), new Vector2(1, .5f), new Vector2(-28, 0), new Vector2(230, 60), true);
            _pts1 = _ui.Texto(_lado1.transform, "Pontos", "0", 48, Vidro.Ouro200, TextAnchor.MiddleLeft, new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(26, 0), new Vector2(110, 70), serif: true);
            _bolaDaVez = _ui.Disco(_placar.transform, "BolaDaVez", new Vector2(.5f, .5f), new Vector2(0, 10), 40, CorBola(1));
            _txtEtapa = _ui.Texto(_placar.transform, "Etapa", "da vez", 17, Vidro.TextoFraco, TextAnchor.MiddleCenter, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 4), new Vector2(170, 26));

            var bMenu = _ui.Botao(_hud.transform, "BotaoMenu", "", new Vector2(0, 1), new Vector2(0, 1), new Vector2(26, -18), new Vector2(84, 84), AbrirMenu, false, 44);
            for (int i = -1; i <= 1; i++)   // ícone de menu: três barras douradas
            {
                var barra = new GameObject("Barra", typeof(RectTransform), typeof(Image));
                Vidro.Rt(barra, bMenu.transform, c, c, new Vector2(0, i * 13), new Vector2(34, 4));
                var bi = barra.GetComponent<Image>(); bi.color = Vidro.Ouro200; bi.raycastTarget = false;
            }

            // força: tubo de vidro com ouro líquido à esquerda
            _tuboForca = _ui.Liquido(_hud.transform, "Forca", new Vector2(0, .5f), new Vector2(.5f, .5f), new Vector2(92, -30), new Vector2(84, 560));
            _txtForca = _ui.Texto(_hud.transform, "RotuloForca", "FORÇA", 18, Vidro.Ouro200, TextAnchor.MiddleCenter, new Vector2(0, .5f), new Vector2(.5f, .5f), new Vector2(92, 270), new Vector2(160, 30), true);
            _ui.Texto(_hud.transform, "DicaForca", "puxe ↓", 17, Vidro.TextoFraco, TextAnchor.MiddleCenter, new Vector2(0, .5f), new Vector2(.5f, .5f), new Vector2(92, -330), new Vector2(160, 30));

            // ajuste fino à direita
            _ajuste = _ui.Painel(_hud.transform, "Ajuste", new Vector2(1, .5f), new Vector2(.5f, .5f), new Vector2(-92, 20), new Vector2(78, 440), 39, 0, .06f);
            for (int i = 0; i < _tracos.Length; i++)
            {
                var g = new GameObject("Traco", typeof(RectTransform), typeof(Image));
                Vidro.Rt(g, _ajuste.transform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(44, 3));
                _tracos[i] = g.GetComponent<Image>(); _tracos[i].raycastTarget = false;
            }
            _ui.Texto(_hud.transform, "RotuloAjuste", "AJUSTE", 18, Vidro.Ouro200, TextAnchor.MiddleCenter, new Vector2(1, .5f), new Vector2(.5f, .5f), new Vector2(-92, 262), new Vector2(160, 30), true);

            // efeito: esfera de vidro com a branca e o ponto do taco
            _orbe = _ui.Painel(_hud.transform, "Efeito", new Vector2(1, 0), new Vector2(.5f, .5f), new Vector2(-104, 104), new Vector2(150, 150), 75, 0, .06f, true);
            _orbe.gameObject.AddComponent<Button>().onClick.AddListener(() => _painelEfeito.SetActive(true));
            _ui.Disco(_orbe.transform, "Branca", new Vector2(.5f, .5f), Vector2.zero, 112, CorBola(0));
            _pontoEfeito = _ui.Disco(_orbe.transform, "Ponto", new Vector2(.5f, .5f), Vector2.zero, 20, new Color(.85f, .12f, .12f));

            // visada (chip embaixo à esquerda)
            _chipVisada = _ui.Painel(_hud.transform, "Visada", new Vector2(0, 0), new Vector2(0, 0), new Vector2(170, 22), new Vector2(560, 64), 32);
            _corVisada = _ui.Disco(_chipVisada.transform, "Cor", new Vector2(0, .5f), new Vector2(36, 0), 34, CorBola(1));
            _txtVisada = _ui.Texto(_chipVisada.transform, "Texto", "vermelha · livre", 24, Vidro.Claro, TextAnchor.MiddleLeft, new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(66, 0), new Vector2(480, 50), true);

            // faixa de estado (branca na mão, pensando…) e aviso (toast)
            _faixa = _ui.Painel(_hud.transform, "Faixa", new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -122), new Vector2(640, 58), 29, .6f);
            _txtFaixa = _ui.Texto(_faixa.transform, "Texto", "", 26, Vidro.Ouro100, TextAnchor.MiddleCenter, c, c, Vector2.zero, new Vector2(620, 54), true);
            _aviso = _ui.Painel(_hud.transform, "Aviso", new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 100), new Vector2(980, 62), 31);
            _txtAviso = _ui.Texto(_aviso.transform, "Texto", "", 25, Vidro.Claro, TextAnchor.MiddleCenter, c, c, Vector2.zero, new Vector2(950, 56), true);

            _encerrar = _ui.Botao(_hud.transform, "Encerrar", "Encerrar partida", new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 176), new Vector2(360, 70),
                                  () => { _partida.Encerrar(); MostrarFim(); }, true, 26);

            // painel de efeito grande
            _painelEfeito = new GameObject("PainelEfeito", typeof(RectTransform), typeof(Image));
            Vidro.Esticar(Vidro.Rt(_painelEfeito, raiz, c, c, Vector2.zero, Vector2.zero));
            _painelEfeito.GetComponent<Image>().color = new Color(.03f, .03f, .04f, .55f);
            var folhaEf = _ui.Painel(_painelEfeito.transform, "Folha", c, c, Vector2.zero, new Vector2(560, 640), Vidro.RaioLg, 0, .08f, true);
            _ui.Texto(folhaEf.transform, "Titulo", "Efeito", 44, Vidro.Ouro200, TextAnchor.MiddleCenter, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -20), new Vector2(500, 60), serif: true);
            _bolaEfeitoGrande = _ui.Disco(folhaEf.transform, "Branca", c, new Vector2(0, 10), 380, CorBola(0));
            _pontoEfeitoGrande = _ui.Disco(_bolaEfeitoGrande.transform, "Ponto", c, Vector2.zero, 40, new Color(.85f, .12f, .12f));
            _ui.Texto(folhaEf.transform, "Dica", "toque onde o taco bate · em cima: seguida · embaixo: puxada", 20, Vidro.TextoFraco, TextAnchor.MiddleCenter,
                      new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 84), new Vector2(520, 50));
            _ui.Botao(folhaEf.transform, "Zerar", "Centro", new Vector2(.5f, 0), new Vector2(1, 0), new Vector2(-8, 18), new Vector2(200, 56), () => _efeito = Vector2.zero, false, 24);
            _ui.Botao(folhaEf.transform, "Ok", "Pronto", new Vector2(.5f, 0), new Vector2(0, 0), new Vector2(8, 18), new Vector2(200, 56), () => { _painelEfeito.SetActive(false); _dedoEfeito = -1; }, true, 24);
            _painelEfeito.SetActive(false);

            // ---------------- folhas
            _folhaRecusa = Folha("Recusa", new Vector2(700, 330), out var fr);
            _ui.Texto(fr, "Titulo", "Sua vez", 50, Vidro.Ouro200, TextAnchor.MiddleCenter, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -26), new Vector2(640, 64), serif: true);
            _txtRecusa = _ui.Texto(fr, "Texto", "", 25, Vidro.TextoFraco, TextAnchor.MiddleCenter, c, c, new Vector2(0, 26), new Vector2(620, 90));
            _ui.Botao(fr, "Jogar", "Jogar", new Vector2(.5f, 0), new Vector2(1, 0), new Vector2(-10, 28), new Vector2(280, 76), () => { _partida.Aceitar(); FecharTudo(); ComecarVez(); }, true);
            _ui.Botao(fr, "Passar", "Passar a vez", new Vector2(.5f, 0), new Vector2(0, 0), new Vector2(10, 28), new Vector2(280, 76), () => { _partida.Recusar(); FecharTudo(); ComecarVez(); });

            _folhaFim = Folha("Fim", new Vector2(760, 500), out var ff);
            _liquidoFim = _ui.Liquido(ff, "Ouro", c, c, Vector2.zero, new Vector2(740, 480));
            _txtFim = _ui.Texto(ff, "Titulo", "", 74, Vidro.Ouro100, TextAnchor.MiddleCenter, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -40), new Vector2(720, 100), serif: true);
            _txtPlacarFim = _ui.Texto(ff, "Placar", "", 42, Vidro.Claro, TextAnchor.MiddleCenter, c, c, new Vector2(0, 30), new Vector2(720, 70), true);
            _ui.Botao(ff, "DeNovo", "Jogar de novo", new Vector2(.5f, 0), new Vector2(1, 0), new Vector2(-10, 34), new Vector2(300, 80), () => NovaPartida(_tipo), true);
            _ui.Botao(ff, "Menu", "Menu", new Vector2(.5f, 0), new Vector2(0, 0), new Vector2(10, 34), new Vector2(300, 80), AbrirMenu);

            _folhaRegras = Folha("Regras", new Vector2(1180, 860), out var fg);
            _ui.Texto(fg, "Titulo", "Regras da sinuca", 54, Vidro.Ouro200, TextAnchor.MiddleCenter, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -28), new Vector2(1100, 70), serif: true);
            _ui.Texto(fg, "Texto", TextoRegras, 24, Vidro.Claro, TextAnchor.UpperLeft, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -116), new Vector2(1080, 600));
            _ui.Botao(fg, "Fechar", "Entendi", new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 28), new Vector2(320, 76), () => _folhaRegras.SetActive(false), true);

            // ---------------- menu
            _menu = new GameObject("Menu", typeof(RectTransform), typeof(Image));
            Vidro.Esticar(Vidro.Rt(_menu, raiz, c, c, Vector2.zero, Vector2.zero));
            _menu.GetComponent<Image>().color = new Color(.027f, .027f, .04f, .5f);
            var col = _ui.Painel(_menu.transform, "Coluna", c, c, new Vector2(0, -10), new Vector2(760, 900), Vidro.RaioLg, .35f, .06f, true).transform;
            _ui.Texto(col, "Titulo", "Sinuca", 150, Vidro.Ouro200, TextAnchor.MiddleCenter, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -30), new Vector2(740, 170), serif: true);
            _ui.Texto(col, "Sub", "brasileira · regras oficiais da CBBS", 26, Vidro.TextoFraco, TextAnchor.MiddleCenter, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -192), new Vector2(740, 40));
            _ui.Botao(col, "ContraIA", "Contra o computador", new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -262), new Vector2(620, 96), () => NovaPartida(Tipo.ContraIA), true, 34);
            string[] nomesNivel = { "Iniciante", "Amador", "Bom", "Craque" };
            for (int i = 0; i < 4; i++)
            {
                int n = i;
                var b = _ui.Botao(col, "Nivel" + i, nomesNivel[i], new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(-232 + i * 155, -374), new Vector2(146, 58),
                                  () => { Dificuldade = n; MarcarNivel(); }, false, 22);
                _botoesNivel[i] = b.GetComponent<Image>();
                _niveis[i] = b.GetComponentInChildren<Text>();
            }
            MarcarNivel();
            _ui.Botao(col, "Dois", "Dois jogadores", new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -460), new Vector2(620, 90), () => NovaPartida(Tipo.DoisJogadores), false, 32);
            _ui.Botao(col, "Treino", "Treino livre", new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -566), new Vector2(620, 90), () => NovaPartida(Tipo.Treino), false, 32);
            _ui.Botao(col, "Regras", "Regras", new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(-158, -672), new Vector2(304, 84), () => _folhaRegras.SetActive(true), false, 30);
            var som = _ui.Botao(col, "Som", "Som: ligado", new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(158, -672), new Vector2(304, 84),
                                () => { _sons.Ligado = !_sons.Ligado; _txtSom.text = _sons.Ligado ? "Som: ligado" : "Som: desligado"; }, false, 30);
            _txtSom = som.GetComponentInChildren<Text>();
            _ui.Texto(col, "Dicas", "Aponte ou arraste na mesa para mirar · toque numa bola para cantar · puxe o tubo de ouro para baixo e solte",
                      19, Vidro.TextoFraco, TextAnchor.MiddleCenter, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 40), new Vector2(680, 80));
            _menu.transform.SetAsLastSibling();
            _folhaRegras.transform.SetAsLastSibling();
        }

        GameObject Folha(string nome, Vector2 tam, out Transform conteudo)
        {
            var c = new Vector2(.5f, .5f);
            var veu = new GameObject(nome, typeof(RectTransform), typeof(Image));
            Vidro.Esticar(Vidro.Rt(veu, _ui.Raiz, c, c, Vector2.zero, Vector2.zero));
            veu.GetComponent<Image>().color = new Color(.027f, .027f, .04f, .45f);
            conteudo = _ui.Painel(veu.transform, "Folha", c, c, Vector2.zero, tam, Vidro.RaioLg, .25f, .08f, true).transform;
            veu.SetActive(false);
            return veu;
        }

        void MarcarNivel()
        {
            for (int i = 0; i < 4; i++)
            {
                _ui.Acender(_botoesNivel[i], i == Dificuldade ? 1 : 0);
                _botoesNivel[i].material.SetFloat("_Ouro", i == Dificuldade ? 1 : 0);
                _niveis[i].color = i == Dificuldade ? Vidro.Ouro100 : Vidro.TextoFraco;
            }
        }

        void AbrirMenu()
        {
            FecharTudo();
            _menu.SetActive(true);
            _hud.SetActive(false);
            _modo = Modo.Menu;
            _pensamento = null;
        }

        void FecharTudo()
        {
            _menu.SetActive(false);
            _folhaRecusa.SetActive(false);
            _folhaFim.SetActive(false);
            _folhaRegras.SetActive(false);
            _painelEfeito.SetActive(false);
            _hud.SetActive(true);
        }

        void MostrarRecusa(Decisao d)
        {
            _modo = Modo.Recusa;
            string outro = _nomes[1 - _partida.Vez];
            _txtRecusa.text = (d.Falta != Falta.Nenhuma ? $"{outro} fez falta ({Partida.TextoFalta(d.Falta)})." : $"{outro} jogou colorida e errou.")
                              + "\nVocê pode jogar ou devolver a vez.";
            _folhaRecusa.SetActive(true);
        }

        void MostrarFim()
        {
            _modo = Modo.Fim;
            _fimTempo = 0;
            int v = Mathf.Max(0, _partida.Vencedor);
            _txtFim.text = _tipo == Tipo.ContraIA ? (v == 0 ? "Você venceu!" : $"{_nomes[1]} venceu") : $"{_nomes[v]} venceu!";
            _txtPlacarFim.text = $"{_nomes[0]}  {_partida.Placar[0]}  ×  {_partida.Placar[1]}  {_nomes[1]}";
            _folhaFim.SetActive(true);
            if (v == 0 || _tipo != Tipo.ContraIA) _sons.Vibrar(60);
        }

        void Avisar(string s, bool perigo = false)
        {
            if (_txtAviso == null) return;
            _txtAviso.text = s;
            _txtAviso.color = perigo ? Vidro.Perigo : Vidro.Claro;
            _avisoAte = Time.time + 3.5f;
        }

        void AtualizarInterface(float dt)
        {
            _ui.Atualizar(Camera, _luz, LarguraImagemMesa, AlturaImagemMesa);
            if (_modo == Modo.Fim)
            {
                _fimTempo += dt;
                var ml = _liquidoFim.material;
                ml.SetFloat("_Nivel", Mathf.SmoothStep(0, 0.42f, Mathf.Clamp01(_fimTempo / 1.6f)));
                ml.SetFloat("_Agito", 1.2f);
            }
            if (_modo == Modo.Menu || _partida == null) return;

            _nome0.text = _nomes[0]; _nome1.text = _nomes[1];
            _pts0.text = _partida.Placar[0].ToString(); _pts1.text = _partida.Placar[1].ToString();
            _ui.Acender(_lado0, _partida.Vez == 0 ? 1 : 0); _ui.Acender(_lado1, _partida.Vez == 1 ? 1 : 0);
            _lado0.material.SetFloat("_Ouro", _partida.Vez == 0 ? .7f : 0); _lado1.material.SetFloat("_Ouro", _partida.Vez == 1 ? .7f : 0);
            int dv = _partida.BolaDaVez;
            _bolaDaVez.gameObject.SetActive(dv > 0);
            if (dv > 0) _bolaDaVez.color = CorBola(dv);
            _txtEtapa.text = _partida.Etapa switch
            {
                Etapa.Saida => "saída",
                Etapa.SoDaVez => "só a da vez",
                Etapa.ColoridaLivre => "colorida livre",
                _ => _partida.TacadaContinua > 0 ? $"tacada {_partida.TacadaContinua}" : "da vez",
            };

            bool mira = (_modo == Modo.Mirando || _modo == Modo.BrancaNaMao) && !VezDaIA;
            // tubo de ouro: nível = força; agita quando o dedo está puxando
            var mt = _tuboForca.material;
            mt.SetFloat("_Nivel", Mathf.Lerp(mt.GetFloat("_Nivel"), _forca, 1 - Mathf.Exp(-dt * 18)));
            mt.SetFloat("_Agito", _dedoForca >= 0 ? 1.6f : 0.6f);
            mt.SetFloat("_Quente", _forca);
            _tuboForca.color = new Color(1, 1, 1, mira ? 1 : .45f);
            _txtForca.text = _forca > 0.01f ? $"{Mathf.RoundToInt(_forca * 100)}%" : "FORÇA";

            // traços do ajuste fino andam com a mira
            var ra = _ajuste.rectTransform.rect;
            float alturaUtil = Mathf.Max(1, ra.height - 40);
            float desloc = (float)(_angulo * 180 / Math.PI * 9);
            for (int i = 0; i < _tracos.Length; i++)
            {
                float y = -ra.height / 2 + 20 + (((i * 40 + desloc) % alturaUtil) + alturaUtil) % alturaUtil;
                _tracos[i].rectTransform.anchoredPosition = new Vector2(0, y);
                float meio = 1 - Mathf.Abs(y) / (ra.height / 2);
                _tracos[i].color = new Color(Vidro.Ouro200.r, Vidro.Ouro200.g, Vidro.Ouro200.b, .15f + .6f * meio);
            }

            _pontoEfeito.rectTransform.anchoredPosition = _efeito * 2 * 56;
            _pontoEfeitoGrande.rectTransform.anchoredPosition = _efeito * 2 * 190;
            _chipVisada.gameObject.SetActive(mira && _visada > 0);
            if (_visada > 0) { _corVisada.color = CorBola(_visada); _txtVisada.text = TextoVisada() + "   <size=18><color=#FAF7EEAA>toque numa bola para cantar</color></size>"; }

            string faixa = _modo == Modo.BrancaNaMao ? "Branca na mão: arraste a branca no D"
                         : _modo == Modo.IAPensando ? $"{_nomes[1]} pensando…" : "";
            _faixa.gameObject.SetActive(faixa.Length > 0);
            _txtFaixa.text = faixa;

            _encerrar.gameObject.SetActive(_partida.EncerramentoDisponivel && !VezDaIA && _modo == Modo.Mirando);

            // aviso: aparece e some suave
            float alvo = Time.time < _avisoAte ? 1 : 0;
            _avisoAlfa = Mathf.MoveTowards(_avisoAlfa, alvo, dt * 4);
            _aviso.gameObject.SetActive(_avisoAlfa > 0.01f);
            _ui.Opacidade(_aviso, _avisoAlfa);
            var cT = _txtAviso.color; cT.a = _avisoAlfa; _txtAviso.color = cT;
        }

        const string TextoRegras =
            "<b>Bolas</b>: vermelha 1 · amarela 2 · verde 3 · marrom 4 · azul 5 · rosa 6 · preta 7. A <b>bola da vez</b> é a de menor valor na mesa.\n\n" +
            "<b>A vez</b>: comece pela bola da vez (livre: errar não é falta) ou por uma colorida <b>com castigo</b> (errar dá 7 ao adversário). " +
            "Encaçapou a da vez, ela sai da mesa e você pode jogar uma colorida livre; acertou, pode jogar outra com castigo; depois, de novo a da vez. " +
            "Coloridas encaçapadas voltam para a marca.\n\n" +
            "<b>Faltas (7 pontos para o adversário)</b>: encaçapar a branca, tocar primeiro outra bola, encaçapar bola não visada ou duas bolas, " +
            "errar colorida com castigo. Depois de falta, quem recebe a vez pode jogar ou devolver.\n\n" +
            "<b>Saída</b>: branca na mão no D, visando a vermelha; se a vermelha entrar ou houver falta, repete.\n\n" +
            "<b>Fim</b>: a preta sai com alguém na frente, ou a diferença não pode mais ser tirada (46 com a azul da vez, 27 com a rosa, 7 com a preta). " +
            "Empate vai para a partida complementar só com a preta.";
    }
}
