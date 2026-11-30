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
    /// Jogo 2D vista de cima para celular deitado (e PC): bola 8 (regras WPA) e sinuca brasileira (CBBS).
    /// Telas: início (contra o computador, 2 jogadores, treino, sinuca, regras), partida e resultado.
    /// A mesa é desenhada a partir das medidas da física; física, regras e adversário vêm do núcleo (Sinuca.Core).
    ///
    /// Plano do núcleo (X largura, Y comprimento) → tela: x = Y (comprimento na horizontal), y = −X.
    /// </summary>
    public sealed class Jogo2D : MonoBehaviour
    {
        enum Tela { Inicio, Jogo, Resultado }
        enum Tipo { ContraPC, DoisJogadores, Treino, Sinuca }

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
        public Texture2D MesaDesfocada;
        public Font FonteNormal, FonteForte, FonteSerif;

        const float VelMax = 7.2f;
        const double LinhaBranca = 0.3, LinhaAtingida = 0.55;
        const float EfeitoMaximo = 0.5f;

        IModo _modo;
        Simulador _sim;
        Adversario _ia;
        Tipo _tipo;
        int _dificuldade = 1;
        string[] _nomes = { "Você", "Computador" };
        Tela _tela = Tela.Inicio;
        bool _rolando, _pensandoIA;
        int _visada = -1, _cacapaCantada = -1;
        double _angulo;
        float _forca;
        Vector2 _efeito;
        IEnumerator<int> _pensamento;
        Jogada? _jogadaIA;
        float _tacadaAnimada;
        Tacada _tacadaPendente;
        bool _temPendente;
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

        bool ContraComputador => _tipo == Tipo.ContraPC || _tipo == Tipo.Sinuca;
        bool VezDaIA => ContraComputador && _modo != null && _modo.Vez == 1;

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
            MontarInterface();
            PrepararModo(new ModoBola8(), 0);   // atrás do início: o triângulo arrumado
            Enquadrar();
            MostrarInicio();
        }

        void Enquadrar()
        {
            if (!Camera) return;
            // mesa grande na tela: enquadra o pano e as tabelas (a moldura de madeira fica quase toda fora),
            // com uma faixa em cima para o placar
            // (mais perto: o pano ocupa a tela; as tabelas de cima e de baixo ficam rentes à borda e o placar passa
            // por cima da tabela de cima)
            float comp = 2.54f + 2 * 0.02f, larg = 1.27f + 2 * 0.02f;
            float aspecto = (float)Screen.width / Mathf.Max(1, Screen.height);
            Camera.orthographic = true;
            Camera.orthographicSize = Mathf.Max(larg / 2, comp / 2 / aspecto);
            Camera.transform.position = new Vector3(0, 0, -10);
        }

        void PrepararModo(IModo modo, int quemSai)
        {
            _modo = modo;
            _sim = new Simulador(modo.Mesa, null, modo.NumBolas);
            modo.Iniciar(_sim, quemSai, Environment.TickCount);
            SpriteMesa.sprite = modo is ModoSinuca ? MesaSinuca : MesaPool;
            SpriteMesa.material.mainTexture = SpriteMesa.sprite.texture;   // material próprio (o batcher ignora a textura do sprite)
            for (int i = 0; i < 16; i++)
            {
                bool usa = i < modo.NumBolas;
                Bolas[i].gameObject.SetActive(usa);
                Sombras[i].gameObject.SetActive(usa);
                if (!usa) continue;
                _matBola[i].SetColor("_Cor", modo.CorBola(i));
                _matBola[i].SetFloat("_Listrada", modo.Listrada(i) ? 1 : 0);
                _matBola[i].SetFloat("_Numero", i == 0 ? 0 : i);
                _matBola[i].SetFloat("_Escurecer", 0);
                _cair[i] = 0;
            }
            for (int k = 0; k < MarcasCacapa.Length; k++)
                if (MarcasCacapa[k] && k < modo.Mesa.Cacapas.Count) MarcasCacapa[k].transform.position = TelaDe(modo.Mesa.Cacapas[k].Furo, -0.12f);
            _versaoMesa++;
        }

        static readonly string[] NomesNivel = { "Iniciante", "Amador", "Bom de taco", "Craque" };

        void NovaPartida(Tipo tipo)
        {
            _tipo = tipo;
            _nomes = tipo switch
            {
                Tipo.ContraPC => new[] { "Você", NomesNivel[_dificuldade] },
                Tipo.Sinuca => new[] { "Você", NomesNivel[_dificuldade] },
                Tipo.DoisJogadores => new[] { "Jogador 1", "Jogador 2" },
                _ => new[] { "Treino", "Treino" },
            };
            int quemSai = tipo == Tipo.Treino ? 0 : (UnityEngine.Random.value < 0.5f ? 0 : 1);
            PrepararModo(tipo == Tipo.Sinuca ? new ModoSinuca() : new ModoBola8(), quemSai);
            _ia = new Adversario(NivelIA.Todos[_dificuldade], Environment.TickCount);
            _tela = Tela.Jogo;
            Esconder();
            _hud.SetActive(true);
            Avisar(tipo == Tipo.Treino ? "Treino livre: jogue sozinho." : $"Sorteio: {_nomes[quemSai]} sai.");
            ComecarVez();
        }

        void ComecarVez()
        {
            if (_modo.Encerrada) { MostrarResultado(); return; }
            _visada = _modo.VisadaPadrao(_sim);
            _cacapaCantada = -1;
            _forca = 0; _efeito = Vector2.zero;
            MirarNoAlvo();
            if (VezDaIA)
            {
                _pensandoIA = true;
                _pensamento = _ia.Pensar(_modo.RegrasIA(), _sim.Clonar(), j => _jogadaIA = j).GetEnumerator();
                _jogadaIA = null;
            }
        }

        void MirarNoAlvo()
        {
            int alvo = _visada > 0 ? _visada : _modo.Alvos(_sim).OrderBy(b => (_sim.Bolas[b].Pos - _sim.Bolas[0].Pos).Len).DefaultIfEmpty(-1).First();
            if (alvo > 0 && _sim.Bolas[alvo].NaMesa) _angulo = (_sim.Bolas[alvo].Pos - _sim.Bolas[0].Pos).Ang;
        }

        int _ultimaLargura, _ultimaAltura;

        void Update()
        {
            if (Screen.width != _ultimaLargura || Screen.height != _ultimaAltura) { Enquadrar(); _ultimaLargura = Screen.width; _ultimaAltura = Screen.height; }
            float dt = Time.deltaTime;
            if (_tela == Tela.Jogo)
            {
                if (_rolando)
                {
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
                }
                else if (_pensandoIA)
                {
                    var relogio = System.Diagnostics.Stopwatch.StartNew();
                    while (relogio.ElapsedMilliseconds < 12 && _pensamento.MoveNext()) { }
                    if (_jogadaIA.HasValue) { _pensandoIA = false; ExecutarIA(_jogadaIA.Value); }
                }
                else if (!_folhaDecisao.activeSelf && !_regras.activeSelf) Entrada();
            }
            Desenhar(dt);
            AtualizarInterface(dt);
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
                    if (_modo.PodeVisar(v) && _modo is ModoSinuca ms)
                    {
                        _visada = v;
                        Avisar($"Visada: {Core.Bolas.Nome[v]}" + (ms.Partida.ComCastigo(v) ? " (com castigo)" : " (livre)"));
                    }
                    _angulo = (_sim.Bolas[v].Pos - _sim.Bolas[0].Pos).Ang;
                    return;
                }
            var d = alvo - _sim.Bolas[0].Pos;
            if (d.Len > _modo.Mesa.RaioBola * 1.2) _angulo = d.Ang;
        }

        static double VelocidadeDaForca(float f) => 0.3 + Math.Pow(f, 1.5) * (VelMax - 0.3);

        void ExecutarIA(Jogada j)
        {
            if (_modo.BrancaNaMao) _modo.PosicionarBranca(_sim, j.PosBranca);
            _modo.Aceitar();
            if (_modo is ModoSinuca) _visada = j.Visada;
            _cacapaCantada = j.Cacapa;
            _angulo = j.Tacada.Angulo;
            _efeito = new Vector2((float)j.Tacada.EfeitoX, (float)j.Tacada.EfeitoY);
            _forca = Mathf.Clamp01((float)Math.Pow(Math.Max(0, (j.Tacada.Velocidade - 0.3) / (VelMax - 0.3)), 1 / 1.5));
            Bater(j.Tacada);
        }

        void Bater(Tacada t)
        {
            // sem caçapa cantada para a 8: canta a caçapa para onde a previsão manda a bola
            if (_modo.PrecisaCantarCacapa(_sim) && _cacapaCantada < 0) _cacapaCantada = CacapaProvavel();
            _modo.Aceitar();
            _tacadaPendente = t; _temPendente = true; _tacadaAnimada = 0;
            _rolando = true;
        }

        int CacapaProvavel()
        {
            var alvo = _previsao != null && _previsao.Atingida.Count > 0 ? _previsao.Atingida[_previsao.Atingida.Count - 1] : _sim.Bolas[Math.Min(8, _modo.NumBolas - 1)].Pos;
            return _modo.Mesa.Cacapas.OrderBy(c => (c.Furo - alvo).Len).First().Id;
        }

        void Terminou()
        {
            _rolando = false;
            var r = _modo.Julgar(_sim.Relatorio, _sim, _visada, _cacapaCantada);
            _versaoMesa++;
            Avisar(r.Texto, r.Falta);
            for (int i = 0; i < _modo.NumBolas; i++) if (_sim.Bolas[i].NaMesa) { _cair[i] = 0; _matBola[i].SetFloat("_Escurecer", 0); }
            _forca = 0;
            if (_modo.Encerrada) { MostrarResultado(); return; }
            if ((r.PodeRecusar || r.PodeArrumarDeNovo) && !VezDaIA && _tipo != Tipo.Treino) { MostrarDecisao(r); return; }
            if (r.PodeRecusar || r.PodeArrumarDeNovo) _modo.Aceitar();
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
                bool caindo = !b.NaMesa && b.Cacapa >= 0 && b.Estado == EstadoMovimento.Cacapada && _cair[i] < 1;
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
            bool emJogo = _tela == Tela.Jogo && !_folhaDecisao.activeSelf;
            bool mirando = emJogo && (!_rolando || _temPendente) && _sim.Bolas[0].NaMesa;

            Taco.gameObject.SetActive(mirando);
            float recuo = R + 0.012f + _forca * 0.22f;
            if (_temPendente) recuo = Mathf.Lerp(recuo, R * 0.9f, _tacadaAnimada * _tacadaAnimada);
            var lado = new Vector3(-dir.y, dir.x, 0);
            Taco.transform.position = branca - dir * recuo + lado * (-_efeito.x * R * 0.8f) + new Vector3(0, 0, -0.2f);
            Taco.transform.rotation = Quaternion.FromToRotation(Vector3.right, dir);

            // marcas das caçapas quando é preciso cantar a da 8
            bool cantar = mirando && !_pensandoIA && _modo.PrecisaCantarCacapa(_sim);
            for (int k = 0; k < MarcasCacapa.Length; k++)
            {
                if (!MarcasCacapa[k]) continue;
                MarcasCacapa[k].gameObject.SetActive(cantar);
                bool esta = k == _cacapaCantada;
                MarcasCacapa[k].color = esta ? Vidro.Ouro400 : new Color(1, 1, 1, .35f + .25f * Mathf.Sin(Time.time * 4));
                MarcasCacapa[k].transform.localScale = Vector3.one * (esta ? 0.16f : 0.13f);
            }

            bool guia = mirando && !_pensandoIA && !_temPendente;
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
            int k0 = pv.BolaAtingida >= 0 ? IndiceDoContato(pv) : pv.Branca.Count - 1;
            Linha(Guia, pv.Branca, 0, k0);
            if (pv.BolaAtingida >= 0)
            {
                Fantasma.gameObject.SetActive(true);
                Fantasma.position = TelaDe(pv.PontoDeContato, -0.09f);
                Fantasma.localScale = Vector3.one * 2 * R;
                // só a linha da branca até a bola que ela vai acertar (sem os caminhos depois do choque)
                bool certa = _modo.Alvos(_sim).Contains(pv.BolaAtingida) && (!(_modo is ModoSinuca) || pv.BolaAtingida == _visada);
                GuiaVisada.startColor = GuiaVisada.endColor = certa ? new Color(1, 1, 1, .9f) : new Color(1f, .35f, .3f, .95f);
                Guia.startColor = Guia.endColor = certa ? new Color(1, 1, 1, .85f) : new Color(1f, .45f, .4f, .85f);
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

        // ================================================================== interface (vidro e ouro líquido, identidade do Áurea)
        const float LarguraImagemMesa = 3.2f, AlturaImagemMesa = 1.8f;
        Vidro _ui;
        GameObject _inicio, _hud, _resultado, _regras, _painelEfeito, _folhaDecisao;
        readonly Image[] _botoesNivel = new Image[4];
        readonly Text[] _txtNiveis = new Text[4];
        Image _placar, _lado0, _lado1, _barraForca, _ajuste, _pontoEfeito, _bolaEfeitoGrande, _pontoEfeitoGrande, _aviso, _faixa, _liquidoFim;
        Text _nome0, _nome1, _info0, _info1, _txtSituacao, _txtAviso, _txtForca, _txtFaixa;
        readonly Image[][] _bolinhas = { new Image[7], new Image[7] };
        readonly Image[] _tracos = new Image[11];
        Button _encerrar;
        float _avisoAte, _avisoAlfa, _fimTempo;
        Text _txtResultado, _txtResultadoSub, _txtDecisao, _txtDecisaoA, _txtDecisaoB;
        Action _acaoA, _acaoB;
        Vector2 _luz = new Vector2(.3f, .8f);

        void MontarInterface()
        {
            _ui = new Vidro(transform, ShaderVidro, ShaderLiquido, MesaDesfocada, FonteNormal, FonteForte, FonteSerif, TexCirculo);
            var c = new Vector2(.5f, .5f);
            var raiz = _ui.Raiz;

            // ---------------------------------------------------------------- INÍCIO
            _inicio = new GameObject("Inicio", typeof(RectTransform), typeof(Image));
            Vidro.Esticar(Vidro.Rt(_inicio, raiz, c, c, Vector2.zero, Vector2.zero));
            _inicio.GetComponent<Image>().color = new Color(.027f, .027f, .04f, .5f);
            var col = _ui.Painel(_inicio.transform, "Coluna", c, c, new Vector2(0, -10), new Vector2(780, 980), Vidro.RaioLg, .35f, .06f, true).transform;
            _ui.Texto(col, "Titulo", "Sinuca", 150, Vidro.Ouro200, TextAnchor.MiddleCenter, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -24), new Vector2(760, 170), serif: true);
            _ui.Texto(col, "Sub", "bola 8 · regras mundiais", 26, Vidro.TextoFraco, TextAnchor.MiddleCenter, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -186), new Vector2(760, 40));
            _ui.Botao(col, "ContraPC", "Contra o computador", new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -250), new Vector2(640, 96), () => NovaPartida(Tipo.ContraPC), true, 34);
            for (int i = 0; i < 4; i++)
            {
                int n = i;
                var bn = _ui.Botao(col, "Nivel" + i, new[] { "Iniciante", "Amador", "Bom", "Craque" }[i], new Vector2(.5f, 1), new Vector2(.5f, 1),
                                   new Vector2(-240 + i * 160, -362), new Vector2(150, 58), () => { _dificuldade = n; MarcarNivel(); }, false, 22);
                _botoesNivel[i] = bn.GetComponent<Image>();
                _txtNiveis[i] = bn.GetComponentInChildren<Text>();
            }
            MarcarNivel();
            _ui.Botao(col, "Dois", "2 jogadores", new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(-163, -452), new Vector2(314, 88), () => NovaPartida(Tipo.DoisJogadores), false, 30);
            _ui.Botao(col, "Treino", "Treino", new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(163, -452), new Vector2(314, 88), () => NovaPartida(Tipo.Treino), false, 30);
            _ui.Botao(col, "Sinuca", "Sinuca brasileira", new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -556), new Vector2(640, 88), () => NovaPartida(Tipo.Sinuca), false, 30);
            _ui.Botao(col, "Regras", "Regras", new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(-163, -660), new Vector2(314, 84), () => _regras.SetActive(true), false, 28);
            Text txtSom = null;
            var som = _ui.Botao(col, "Som", "Som: ligado", new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(163, -660), new Vector2(314, 84),
                                () => { _sons.Ligado = !_sons.Ligado; txtSom.text = _sons.Ligado ? "Som: ligado" : "Som: desligado"; }, false, 28);
            txtSom = som.GetComponentInChildren<Text>();
            _ui.Texto(col, "Dicas", "Arraste na mesa para mirar · puxe o tubo de ouro para baixo e solte para bater", 20, Vidro.TextoFraco,
                      TextAnchor.MiddleCenter, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 40), new Vector2(700, 80));

            // ---------------------------------------------------------------- HUD
            _hud = new GameObject("HUD", typeof(RectTransform));
            Vidro.Esticar(Vidro.Rt(_hud, raiz, c, c, Vector2.zero, Vector2.zero));
            _placar = _ui.Painel(_hud.transform, "Placar", new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -4), new Vector2(1000, 74), 37);
            (Image lado, Text nome, Text info) Lado(int j)
            {
                var anc = new Vector2(j == 0 ? 0 : 1, .5f);
                var l = _ui.Painel(_placar.transform, "Lado" + j, anc, anc, new Vector2(j == 0 ? 6 : -6, 0), new Vector2(420, 62), 31, 0, .05f);
                var al = j == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight;
                var nome = _ui.Texto(l.transform, "Nome", "", 28, Vidro.Claro, al, anc, anc, new Vector2(j == 0 ? 26 : -26, 14), new Vector2(240, 40), true);
                var info = _ui.Texto(l.transform, "Info", "", 20, Vidro.Ouro200, al, anc, anc, new Vector2(j == 0 ? 26 : -26, -18), new Vector2(240, 30), true);
                for (int k = 0; k < 7; k++)
                {
                    float x = j == 0 ? 236 + k * 27 : -236 - (6 - k) * 27;
                    _bolinhas[j][k] = Bolinha(l.transform, anc, new Vector2(x, 0), 23);
                }
                return (l, nome, info);
            }
            (_lado0, _nome0, _info0) = Lado(0);
            (_lado1, _nome1, _info1) = Lado(1);
            _txtSituacao = _ui.Texto(_placar.transform, "Situacao", "", 17, Vidro.Ouro200, TextAnchor.MiddleCenter, c, c, Vector2.zero, new Vector2(160, 84), true);

            var bMenu = _ui.Botao(_hud.transform, "BotaoMenu", "", new Vector2(0, 1), new Vector2(0, 1), new Vector2(22, -14), new Vector2(84, 84), Sair, false, 44);
            for (int i = -1; i <= 1; i++)
            {
                var barra = new GameObject("Barra", typeof(RectTransform), typeof(Image));
                Vidro.Rt(barra, bMenu.transform, c, c, new Vector2(0, i * 13), new Vector2(34, 4));
                var bi = barra.GetComponent<Image>(); bi.color = Vidro.Ouro200; bi.raycastTarget = false;
            }

            _barraForca = _ui.Liquido(_hud.transform, "Forca", new Vector2(0, .5f), new Vector2(.5f, .5f), new Vector2(66, -40), new Vector2(80, 580));
            _txtForca = _ui.Texto(_hud.transform, "RotuloForca", "FORÇA", 18, Vidro.Ouro200, TextAnchor.MiddleCenter, new Vector2(0, .5f), new Vector2(.5f, .5f), new Vector2(66, 270), new Vector2(160, 30), true);
            _ui.Texto(_hud.transform, "DicaForca", "puxe", 17, Vidro.TextoFraco, TextAnchor.MiddleCenter, new Vector2(0, .5f), new Vector2(.5f, .5f), new Vector2(66, -350), new Vector2(160, 30));

            _ajuste = _ui.Painel(_hud.transform, "Ajuste", new Vector2(1, .5f), new Vector2(.5f, .5f), new Vector2(-62, 120), new Vector2(70, 300), 35, 0, .06f);
            for (int i = 0; i < _tracos.Length; i++)
            {
                var g = new GameObject("Traco", typeof(RectTransform), typeof(Image));
                Vidro.Rt(g, _ajuste.transform, c, c, Vector2.zero, new Vector2(40, 3));
                _tracos[i] = g.GetComponent<Image>(); _tracos[i].raycastTarget = false;
            }

            var orbe = _ui.Painel(_hud.transform, "Efeito", new Vector2(1, .5f), new Vector2(.5f, .5f), new Vector2(-72, -150), new Vector2(130, 130), 65, 0, .06f, true);
            orbe.gameObject.AddComponent<Button>().onClick.AddListener(() => _painelEfeito.SetActive(true));
            _ui.Disco(orbe.transform, "Branca", c, Vector2.zero, 98, new Color(.93f, .91f, .84f));
            _pontoEfeito = _ui.Disco(orbe.transform, "Ponto", c, Vector2.zero, 20, new Color(.85f, .12f, .12f));

            _faixa = _ui.Painel(_hud.transform, "Faixa", new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 84), new Vector2(560, 50), 25, .6f);
            _txtFaixa = _ui.Texto(_faixa.transform, "Texto", "", 24, Vidro.Ouro100, TextAnchor.MiddleCenter, c, c, Vector2.zero, new Vector2(620, 50), true);
            _aviso = _ui.Painel(_hud.transform, "Aviso", new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 16), new Vector2(1000, 60), 30);
            _txtAviso = _ui.Texto(_aviso.transform, "Texto", "", 25, Vidro.Claro, TextAnchor.MiddleCenter, c, c, Vector2.zero, new Vector2(970, 54), true);
            _encerrar = _ui.Botao(_hud.transform, "Encerrar", "Encerrar partida", new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 90), new Vector2(360, 70),
                                  () => { _modo.Encerrar(); MostrarResultado(); }, true, 26);

            _painelEfeito = new GameObject("PainelEfeito", typeof(RectTransform), typeof(Image));
            Vidro.Esticar(Vidro.Rt(_painelEfeito, raiz, c, c, Vector2.zero, Vector2.zero));
            _painelEfeito.GetComponent<Image>().color = new Color(.03f, .03f, .04f, .55f);
            var folhaEf = _ui.Painel(_painelEfeito.transform, "Folha", c, c, Vector2.zero, new Vector2(560, 640), Vidro.RaioLg, 0, .08f, true);
            _ui.Texto(folhaEf.transform, "Titulo", "Efeito", 44, Vidro.Ouro200, TextAnchor.MiddleCenter, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -20), new Vector2(500, 60), serif: true);
            _bolaEfeitoGrande = _ui.Disco(folhaEf.transform, "Branca", c, new Vector2(0, 10), 380, new Color(.93f, .91f, .84f));
            _pontoEfeitoGrande = _ui.Disco(_bolaEfeitoGrande.transform, "Ponto", c, Vector2.zero, 40, new Color(.85f, .12f, .12f));
            _ui.Botao(folhaEf.transform, "Zerar", "Centro", new Vector2(.5f, 0), new Vector2(1, 0), new Vector2(-8, 18), new Vector2(200, 56), () => _efeito = Vector2.zero, false, 24);
            _ui.Botao(folhaEf.transform, "Ok", "Pronto", new Vector2(.5f, 0), new Vector2(0, 0), new Vector2(8, 18), new Vector2(200, 56), () => { _painelEfeito.SetActive(false); _dedoEfeito = -1; }, true, 24);

            _folhaDecisao = Folha("Decisao", new Vector2(760, 340), out var fd);
            _txtDecisao = _ui.Texto(fd, "Texto", "", 28, Vidro.Claro, TextAnchor.MiddleCenter, c, c, new Vector2(0, 50), new Vector2(700, 160), true);
            var bA = _ui.Botao(fd, "A", "", new Vector2(.5f, 0), new Vector2(1, 0), new Vector2(-10, 28), new Vector2(320, 80), () => _acaoA?.Invoke(), true, 28);
            var bB = _ui.Botao(fd, "B", "", new Vector2(.5f, 0), new Vector2(0, 0), new Vector2(10, 28), new Vector2(320, 80), () => _acaoB?.Invoke(), false, 28);
            _txtDecisaoA = bA.GetComponentInChildren<Text>(); _txtDecisaoB = bB.GetComponentInChildren<Text>();

            _resultado = Folha("Resultado", new Vector2(780, 480), out var fr);
            _liquidoFim = _ui.Liquido(fr, "Ouro", c, c, Vector2.zero, new Vector2(760, 460));
            _txtResultado = _ui.Texto(fr, "Titulo", "", 80, Vidro.Ouro100, TextAnchor.MiddleCenter, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -36), new Vector2(740, 110), serif: true);
            _txtResultadoSub = _ui.Texto(fr, "Sub", "", 30, Vidro.Claro, TextAnchor.MiddleCenter, c, c, new Vector2(0, 30), new Vector2(740, 80), true);
            _ui.Botao(fr, "DeNovo", "Jogar de novo", new Vector2(.5f, 0), new Vector2(1, 0), new Vector2(-10, 34), new Vector2(320, 84), () => NovaPartida(_tipo), true, 30);
            _ui.Botao(fr, "Inicio", "Início", new Vector2(.5f, 0), new Vector2(0, 0), new Vector2(10, 34), new Vector2(320, 84), MostrarInicio, false, 30);

            _regras = Folha("Regras", new Vector2(1640, 900), out var fg);
            _ui.Texto(fg, "T1", "Bola 8 (regras mundiais WPA)", 40, Vidro.Ouro200, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(50, -36), new Vector2(760, 56), serif: true);
            _ui.Texto(fg, "R1", RegrasBola8, 22, Vidro.Claro, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(50, -104), new Vector2(740, 680));
            _ui.Texto(fg, "T2", "Sinuca brasileira (CBBS)", 40, Vidro.Ouro200, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(850, -36), new Vector2(760, 56), serif: true);
            _ui.Texto(fg, "R2", RegrasSinuca, 22, Vidro.Claro, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(850, -104), new Vector2(740, 680));
            _ui.Botao(fg, "Fechar", "Entendi", new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 28), new Vector2(320, 76), () => _regras.SetActive(false), true, 28);
        }

        /// <summary>Bolinha do placar: lisa = disco de cor; listrada = disco branco com o meio colorido.</summary>
        Image Bolinha(Transform pai, Vector2 ancora, Vector2 pos, float d)
        {
            var b = _ui.Disco(pai, "Bolinha", ancora, pos, d, Color.white);
            _ui.Disco(b.transform, "Faixa", new Vector2(.5f, .5f), Vector2.zero, d * .62f, Color.white);
            return b;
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
                _ui.Acender(_botoesNivel[i], i == _dificuldade ? 1 : 0);
                _botoesNivel[i].material.SetFloat("_Ouro", i == _dificuldade ? 1 : 0);
                _txtNiveis[i].color = i == _dificuldade ? Vidro.Ouro100 : Vidro.TextoFraco;
            }
        }

        void Esconder()
        {
            _inicio.SetActive(false); _hud.SetActive(false); _resultado.SetActive(false); _regras.SetActive(false);
            _painelEfeito.SetActive(false); _folhaDecisao.SetActive(false);
        }

        void MostrarInicio()
        {
            Esconder();
            _tela = Tela.Inicio;
            _rolando = false; _pensandoIA = false;
            _inicio.SetActive(true);
        }

        void MostrarDecisao(ResultadoTacada r)
        {
            _folhaDecisao.SetActive(true);
            if (r.PodeArrumarDeNovo)
            {
                _txtDecisao.text = "Saída ilegal do adversário.\nJogar com as bolas como estão ou arrumar o triângulo e sair?";
                _txtDecisaoA.text = "Jogar assim"; _txtDecisaoB.text = "Arrumar e sair";
                _acaoA = () => { _modo.Aceitar(); _folhaDecisao.SetActive(false); ComecarVez(); };
                _acaoB = () => { _modo.ArrumarDeNovo(_sim, Environment.TickCount); _versaoMesa++; _folhaDecisao.SetActive(false); ComecarVez(); };
            }
            else
            {
                _txtDecisao.text = (r.Falta ? "O adversário fez falta." : "O adversário jogou colorida e errou.") + "\nJogar ou devolver a vez?";
                _txtDecisaoA.text = "Jogar"; _txtDecisaoB.text = "Passar a vez";
                _acaoA = () => { _modo.Aceitar(); _folhaDecisao.SetActive(false); ComecarVez(); };
                _acaoB = () => { _modo.Recusar(); _folhaDecisao.SetActive(false); ComecarVez(); };
            }
        }

        void MostrarResultado()
        {
            _tela = Tela.Resultado;
            _rolando = false; _pensandoIA = false;
            _hud.SetActive(false);
            _resultado.SetActive(true);
            _fimTempo = 0;
            int v = Mathf.Max(0, _modo.Vencedor);
            _txtResultado.text = ContraComputador ? (v == 0 ? "Vitória!" : "Derrota") : $"{_nomes[v]} venceu!";
            _txtResultadoSub.text = _modo is ModoSinuca ms ? $"{_nomes[0]}  {ms.Partida.Placar[0]}  ×  {ms.Partida.Placar[1]}  {_nomes[1]}"
                                                         : ((_modo as ModoBola8).Partida.UltimaDecisao?.Texto ?? "");
            if (!ContraComputador || v == 0) _sons.Vibrar(80);
        }

        void Sair()
        {
            if (_tela == Tela.Jogo && ContraComputador && !_modo.Encerrada)
            {
                _folhaDecisao.SetActive(true);
                _txtDecisao.text = "Sair da partida?\nEla conta como derrota.";
                _txtDecisaoA.text = "Continuar"; _txtDecisaoB.text = "Sair";
                _acaoA = () => _folhaDecisao.SetActive(false);
                _acaoB = () => { _folhaDecisao.SetActive(false); MostrarInicio(); };
                return;
            }
            MostrarInicio();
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
            var m = Mouse.current;
            if (m != null) _luz = m.position.ReadValue() / new Vector2(Screen.width, Screen.height);
            _ui.Atualizar(Camera, _luz, LarguraImagemMesa, AlturaImagemMesa);
            float alvo = Time.time < _avisoAte ? 1 : 0;
            _avisoAlfa = Mathf.MoveTowards(_avisoAlfa, alvo, dt * 4);
            _aviso.gameObject.SetActive(_avisoAlfa > 0.01f);
            _ui.Opacidade(_aviso, _avisoAlfa);
            var ct = _txtAviso.color; ct.a = _avisoAlfa; _txtAviso.color = ct;
            if (_tela == Tela.Resultado)
            {
                _fimTempo += dt;
                _liquidoFim.material.SetFloat("_Nivel", Mathf.SmoothStep(0, 0.42f, Mathf.Clamp01(_fimTempo / 1.6f)));
                _liquidoFim.material.SetFloat("_Agito", 1.2f);
                return;
            }
            if (_tela != Tela.Jogo) return;

            _nome0.text = _nomes[0]; _nome1.text = _nomes[1];
            _info0.text = _modo.Placar(0, _sim); _info1.text = _modo.Placar(1, _sim);
            _ui.Acender(_lado0, _modo.Vez == 0 ? 1 : 0); _ui.Acender(_lado1, _modo.Vez == 1 ? 1 : 0);
            _lado0.material.SetFloat("_Ouro", _modo.Vez == 0 ? .7f : 0); _lado1.material.SetFloat("_Ouro", _modo.Vez == 1 ? .7f : 0);
            for (int j = 0; j < 2; j++)
            {
                var bolas = _modo.BolasDoPlacar(j, _sim).ToList();
                for (int k = 0; k < 7; k++)
                {
                    var im = _bolinhas[j][k];
                    bool mostra = k < bolas.Count;
                    im.gameObject.SetActive(mostra);
                    if (!mostra) continue;
                    int b = bolas[k];
                    float a = _sim.Bolas[b].NaMesa ? 1 : .2f;
                    var cor = _modo.CorBola(b);
                    bool listrada = _modo.Listrada(b);
                    im.color = listrada ? new Color(.95f, .94f, .9f, a) : new Color(cor.r, cor.g, cor.b, a);
                    var faixa = im.transform.GetChild(0).GetComponent<Image>();
                    faixa.gameObject.SetActive(listrada);
                    faixa.color = new Color(cor.r, cor.g, cor.b, a);
                }
            }
            _txtSituacao.text = _modo.Situacao(_sim);
            string faixaTxt = _pensandoIA ? $"{_nomes[1]} pensando…"
                            : _modo.BrancaNaMao && !_rolando ? "Branca na mão: arraste a branca" : "";
            _faixa.gameObject.SetActive(faixaTxt.Length > 0);
            _txtFaixa.text = faixaTxt;

            bool mira = !_rolando && !_pensandoIA;
            var mt = _barraForca.material;
            mt.SetFloat("_Nivel", Mathf.Lerp(mt.GetFloat("_Nivel"), _forca, 1 - Mathf.Exp(-dt * 18)));
            mt.SetFloat("_Agito", _dedoForca >= 0 ? 1.6f : 0.6f);
            mt.SetFloat("_Quente", _forca);
            _barraForca.color = new Color(1, 1, 1, mira ? 1 : .45f);
            _txtForca.text = _forca > 0.01f ? $"{Mathf.RoundToInt(_forca * 100)}%" : "FORÇA";

            var ra = _ajuste.rectTransform.rect;
            float util = Mathf.Max(1, ra.height - 40);
            float desloc = (float)(_angulo * 180 / Math.PI * 9);
            for (int i = 0; i < _tracos.Length; i++)
            {
                float y = -ra.height / 2 + 20 + (((i * 40 + desloc) % util) + util) % util;
                _tracos[i].rectTransform.anchoredPosition = new Vector2(0, y);
                float meio = 1 - Mathf.Abs(y) / (ra.height / 2);
                _tracos[i].color = new Color(Vidro.Ouro200.r, Vidro.Ouro200.g, Vidro.Ouro200.b, .15f + .6f * meio);
            }
            _pontoEfeito.rectTransform.anchoredPosition = _efeito / EfeitoMaximo * 40;
            _pontoEfeitoGrande.rectTransform.anchoredPosition = _efeito / EfeitoMaximo * 170;
            _encerrar.gameObject.SetActive(_modo.PodeEncerrar && !VezDaIA && !_rolando);
        }

        const string RegrasBola8 =
            "<b>Mesa</b>: 15 bolas no triângulo. Lisas 1–7, listradas 9–15 e a 8 preta.\n\n" +
            "<b>Saída</b>: a branca sai de trás da linha. Vale se uma bola cair ou se 4 bolas tocarem a tabela; senão o adversário escolhe jogar assim ou arrumar e sair. A 8 na saída volta para o ponto.\n\n" +
            "<b>Grupos</b>: a mesa fica aberta depois da saída. Quem encaçapar primeiro numa tacada válida fica com o grupo daquela bola.\n\n" +
            "<b>Faltas</b> (branca na mão para o adversário, em qualquer lugar): branca na caçapa, não tocar nenhuma bola, tocar primeiro uma bola que não é do seu grupo (ou a 8 antes da hora), ou nenhuma bola ir à tabela depois do contato sem nada cair.\n\n" +
            "<b>A 8</b>: só depois de limpar o seu grupo, cantando a caçapa (toque nela). Vence quem encaçapar a 8 assim. Perde quem a encaçapar antes da hora, na caçapa errada ou junto com uma falta.";

        const string RegrasSinuca =
            "<b>Bolas</b>: vermelha 1 · amarela 2 · verde 3 · marrom 4 · azul 5 · rosa 6 · preta 7. A bola da vez é a de menor valor.\n\n" +
            "<b>A vez</b>: comece pela da vez (livre) ou por uma colorida com castigo (errar dá 7 ao adversário). Encaçapou a da vez: pode jogar uma colorida livre; acertou: outra com castigo; depois, a da vez. Coloridas voltam à marca.\n\n" +
            "<b>Faltas</b> (7 pontos): branca na caçapa, tocar primeiro outra bola, encaçapar bola não visada ou duas bolas, errar colorida com castigo. Depois de falta, quem recebe pode jogar ou devolver.\n\n" +
            "<b>Fim</b>: a preta sai com alguém na frente, ou a diferença não pode mais ser tirada. Empate: partida só com a preta.";
    }
}
