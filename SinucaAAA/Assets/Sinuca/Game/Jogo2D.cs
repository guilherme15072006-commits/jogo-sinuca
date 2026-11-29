using System;
using System.Linq;
using Sinuca.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.EnhancedTouch;
using Toque = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace Sinuca.Game
{
    /// <summary>
    /// Sinuca 2D vista de cima, para celular deitado (também roda no PC com o mouse).
    /// A mesa é a imagem renderizada do modelo do Ateliê; bolas e taco são desenhados por cima.
    /// Física e regras vêm do núcleo (Sinuca.Core), igual à versão 3D.
    ///
    /// Plano do núcleo (X largura, Y comprimento) → tela: x = Y (comprimento na horizontal), y = −X.
    /// </summary>
    public sealed class Jogo2D : MonoBehaviour
    {
        enum Modo { BrancaNaMao, Mirando, Rolando, Recusa, IAPensando, Fim }

        [Header("Cena")]
        public Camera Camera;
        public Transform[] Bolas = new Transform[8];
        public Transform[] Sombras = new Transform[8];
        public Transform Taco;
        public LineRenderer Guia, GuiaVisada, GuiaBranca;
        public Transform Fantasma;
        public Texture2D TexBolaHud;

        [Header("Partida")]
        public bool ContraIA = true;
        [Range(0, 3)] public int Dificuldade = 1;
        public string[] Nomes = { "Você", "Computador" };

        EspecMesa _mesa;
        Simulador _sim;
        Partida _partida;
        Adversario _ia;
        Modo _modo;
        int _visada;
        double _angulo;
        float _forca;
        Vector2 _efeito;
        System.Collections.Generic.IEnumerator<int> _pensamento;
        Jogada? _jogadaIA;
        float _tacadaAnimada;      // animação do taco indo para a bola
        Tacada _tacadaPendente;
        bool _temPendente;
        string _mensagem = "";
        float _mensagemAte;
        readonly float[] _cair = new float[8];
        readonly Matrix4x4[] _rot = new Matrix4x4[8];
        Material[] _matBola;

        // controle por toque
        int _dedoMira = -1, _dedoForca = -1, _dedoFino = -1, _dedoEfeito = -1;
        Vector2 _inicioFino;
        double _anguloInicioFino;
        bool _painelEfeito;

        const float VelMax = 7.0f;

        // ------------------------------------------------------------------ conversões
        public static Vector3 Tela(V2 p, float z = 0) => new Vector3((float)p.Y, -(float)p.X, z);
        public static V2 Plano(Vector3 t) => new V2(-t.y, t.x);
        static Vector3 DirTela(double ang) { var d = V2.Angulo(ang); return new Vector3((float)d.Y, -(float)d.X, 0); }

        void OnEnable() => EnhancedTouchSupport.Enable();
        void OnDisable() => EnhancedTouchSupport.Disable();

        void Start()
        {
            Application.targetFrameRate = 60;
            _mesa = new EspecMesa();
            _sim = new Simulador(_mesa);
            _matBola = Bolas.Select(b => b ? b.GetComponent<Renderer>().material : null).ToArray();
            for (int i = 0; i < 8; i++)
            {
                // cada bola começa com a pinta virada num sentido diferente
                _rot[i] = Matrix4x4.Rotate(Quaternion.Euler(70 + i * 23, i * 47, 0));
            }
            Enquadrar();
            NovaPartida();
        }

        /// <summary>Só a mesa na tela: cabe a mesa inteira (madeira incluída) com uma margem pequena.</summary>
        void Enquadrar()
        {
            if (!Camera) return;
            float compTotal = 2.89f, largTotal = 1.62f;  // mesa por fora (receita do Ateliê)
            float aspecto = (float)Screen.width / Mathf.Max(1, Screen.height);
            Camera.orthographic = true;
            Camera.orthographicSize = Mathf.Max(largTotal / 2 * 1.06f, compTotal / 2 * 1.04f / aspecto);
            Camera.transform.position = new Vector3(0, 0, -10);
        }

        void NovaPartida()
        {
            int quemSai = UnityEngine.Random.value < 0.5f ? 0 : 1;
            _partida = new Partida(_mesa, quemSai);
            _partida.ArrumarSaida(_sim);
            _ia = new Adversario(new[] { NivelIA.Iniciante, NivelIA.Amador, NivelIA.Bom, NivelIA.Craque }[Dificuldade], Environment.TickCount);
            Avisar($"Sorteio: {Nomes[quemSai]} sai.");
            ComecarVez();
        }

        bool VezDaIA => ContraIA && _partida.Vez == 1;

        void ComecarVez()
        {
            if (_partida.Fase == Fase.Encerrada) { _modo = Modo.Fim; return; }
            _visada = _partida.BolaDaVez;
            _forca = 0; _efeito = Vector2.zero; _painelEfeito = false;
            MirarNaVisada();
            if (VezDaIA)
            {
                _modo = Modo.IAPensando;
                // pensa aos poucos (o navegador não tem threads): alguns milissegundos por quadro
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
                        if (_tacadaAnimada >= 1) { _temPendente = false; _sim.Bater(_tacadaPendente); }
                    }
                    else if (!_sim.Avancar(dt)) Terminou();
                    break;
                case Modo.IAPensando:
                    if (_pensamento != null)
                    {
                        var relogio = System.Diagnostics.Stopwatch.StartNew();
                        while (relogio.ElapsedMilliseconds < 10 && _pensamento.MoveNext()) { }
                        if (_jogadaIA.HasValue) { _pensamento = null; ExecutarIA(_jogadaIA.Value); }
                    }
                    break;
                case Modo.Recusa:
                    if (VezDaIA) { _partida.Aceitar(); ComecarVez(); }
                    break;
            }
            Desenhar(dt);
        }
        int _ultimaLargura, _ultimaAltura;

        // ------------------------------------------------------------------ entrada (toque e mouse)
        // Zonas da tela: faixa da esquerda = força (puxa para baixo e solta); faixa da direita = mira fina;
        // botão de efeito no canto de cima à direita; o resto (a mesa) = mirar apontando / tocar numa bola para cantar.
        Rect ZonaForca => new Rect(0, 0, Screen.width * 0.11f, Screen.height);
        Rect ZonaFino => new Rect(Screen.width * 0.89f, 0, Screen.width * 0.11f, Screen.height * 0.78f);
        Rect BotaoEfeito => new Rect(Screen.width * 0.89f, Screen.height * 0.8f, Screen.width * 0.1f, Screen.height * 0.18f);
        Rect PainelEfeito { get { float s = Screen.height * 0.5f; return new Rect(Screen.width / 2 - s / 2, Screen.height / 2 - s / 2, s, s); } }

        struct Ponteiro { public int Id; public Vector2 Pos, Delta; public bool Comecou, Terminou; }

        /// <summary>Toques e mouse em coordenadas do GUI (origem em cima, y para baixo), as mesmas dos botões desenhados.</summary>
        System.Collections.Generic.List<Ponteiro> Ponteiros()
        {
            var l = Ponteiros0();
            for (int i = 0; i < l.Count; i++)
            {
                var p = l[i];
                p.Pos = new Vector2(p.Pos.x, Screen.height - p.Pos.y);
                p.Delta = new Vector2(p.Delta.x, -p.Delta.y);
                l[i] = p;
            }
            return l;
        }

        System.Collections.Generic.List<Ponteiro> Ponteiros0()
        {
            var l = new System.Collections.Generic.List<Ponteiro>();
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

        void Entrada()
        {
            var kb = Keyboard.current;
            foreach (var p in Ponteiros())
            {
                if (p.Comecou)
                {
                    if (_painelEfeito) { _dedoEfeito = p.Id; }
                    else if (BotaoEfeito.Contains(p.Pos)) { _painelEfeito = true; continue; }
                    else if (ZonaForca.Contains(p.Pos) && _modo == Modo.Mirando) { _dedoForca = p.Id; _forca = 0; }
                    else if (ZonaFino.Contains(p.Pos)) { _dedoFino = p.Id; _inicioFino = p.Pos; _anguloInicioFino = _angulo; }
                    else _dedoMira = p.Id;
                }

                if (p.Id == _dedoEfeito)
                {
                    var r = PainelEfeito;
                    var v = (p.Pos - r.center) / (r.width * 0.45f);
                    _efeito = Vector2.ClampMagnitude(new Vector2(v.x, -v.y), 1f) * 0.5f;
                    if (p.Terminou) { _dedoEfeito = -1; if (!r.Contains(p.Pos) || p.Delta.sqrMagnitude < 1) _painelEfeito = false; }
                }
                else if (p.Id == _dedoForca)
                {
                    float curso = Screen.height * 0.45f;
                    _forca = Mathf.Clamp01(_forca + p.Delta.y / curso);   // puxar para baixo carrega
                    if (p.Terminou)
                    {
                        _dedoForca = -1;
                        if (_forca > 0.02f) Bater(new Tacada(_angulo, VelocidadeDaForca(_forca), _efeito.x, _efeito.y));
                        else _forca = 0;
                    }
                }
                else if (p.Id == _dedoFino)
                {
                    // arrastar 1 tela de altura = 6 graus
                    _angulo = _anguloInicioFino + (p.Pos.y - _inicioFino.y) / Screen.height * (6 * Math.PI / 180);
                    if (p.Terminou) _dedoFino = -1;
                }
                else if (p.Id == _dedoMira)
                {
                    var mundo = Camera.ScreenToWorldPoint(new Vector3(p.Pos.x, Screen.height - p.Pos.y, 10));
                    var alvo = Plano(mundo);
                    if (_modo == Modo.BrancaNaMao)
                    {
                        // primeiro toque perto da branca: arrasta a branca no D; longe: mira
                        _partida.PosicionarBrancaNaMao(_sim, alvo);
                        MirarNaVisada();
                        if (p.Terminou) { _dedoMira = -1; _partida.Aceitar(); _modo = Modo.Mirando; }
                        continue;
                    }
                    if (p.Comecou)
                    {
                        // tocou numa bola que pode ser cantada: canta e mira nela
                        for (int v = 1; v <= 7; v++)
                            if (_sim.Bolas[v].NaMesa && (_sim.Bolas[v].Pos - alvo).Len < _mesa.RaioBola * 1.6 && _partida.PodeVisar(v))
                            {
                                _visada = v; Avisar(TextoVisada());
                            }
                    }
                    var d = alvo - _sim.Bolas[0].Pos;
                    if (d.Len > _mesa.RaioBola * 1.2) _angulo = d.Ang;
                    if (p.Terminou) _dedoMira = -1;
                }
            }
            // teclado (PC): A/D gira, setas/IJKL efeito, espaço bate com a força da barra
            if (kb != null)
            {
                bool fino = kb.leftShiftKey.isPressed;
                double g = (fino ? .05 : .5) * Time.deltaTime;
                if (kb.aKey.isPressed) _angulo += g;
                if (kb.dKey.isPressed) _angulo -= g;
                for (int v = 1; v <= 7; v++)
                    if (kb[(Key)((int)Key.Digit1 + v - 1)].wasPressedThisFrame && _partida.PodeVisar(v)) { _visada = v; Avisar(TextoVisada()); }
            }
        }

        string TextoVisada() => $"Visada: {Core.Bolas.Nome[_visada]}" + (_partida.ComCastigo(_visada) ? " (com castigo)" : " (livre)");

        void ExecutarIA(Jogada j)
        {
            if (_partida.BrancaNaMao) _partida.PosicionarBrancaNaMao(_sim, j.PosBranca);
            _partida.Aceitar();
            _visada = j.Visada;
            _angulo = j.Tacada.Angulo;
            _forca = Mathf.Clamp01((float)Math.Pow(Math.Max(0, (j.Tacada.Velocidade - 0.3) / (VelMax - 0.3)), 1 / 1.5));
            Avisar($"{Nomes[1]} visa a {Core.Bolas.Nome[_visada]}.");
            Bater(j.Tacada);
        }

        /// <summary>Força 0..1 da barra → velocidade da branca (m/s). Curva suave: controle fino nas tacadas leves.</summary>
        static double VelocidadeDaForca(float f) => 0.3 + Math.Pow(f, 1.5) * (VelMax - 0.3);

        void Bater(Tacada t)
        {
            _tacadaPendente = t; _temPendente = true; _tacadaAnimada = 0;
            _modo = Modo.Rolando;
        }

        void Terminou()
        {
            int quem = _partida.Vez;
            var d = _partida.Julgar(_visada, _sim.Relatorio, _sim);
            Avisar($"{Nomes[quem]}: {d.Texto}");
            for (int i = 0; i < 8; i++) if (_sim.Bolas[i].NaMesa) _cair[i] = 0;
            _forca = 0;
            if (_partida.Fase == Fase.Encerrada) { _modo = Modo.Fim; return; }
            if (_partida.Complementar && _partida.Etapa == Etapa.Saida)
            {
                _partida.DefinirSaida(UnityEngine.Random.value < 0.5f ? 0 : 1);
                _partida.ArrumarSaida(_sim);
            }
            if (_partida.RecusaDisponivel && !VezDaIA) { _modo = Modo.Recusa; return; }
            ComecarVez();
        }

        void Avisar(string s) { _mensagem = s; _mensagemAte = Time.time + 4f; }

        // ------------------------------------------------------------------ desenho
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
                    // cai na caçapa: encolhe e escurece
                    _cair[i] = Mathf.Min(1, _cair[i] + dt * 4f);
                    escala *= Mathf.Lerp(1f, 0.7f, _cair[i]);
                    _matBola[i].SetColor("_Cor", Color.Lerp(CorBola(i), Color.black, _cair[i] * .8f));
                }
                else if (_matBola[i]) _matBola[i].SetColor("_Cor", CorBola(i));
                Bolas[i].position = new Vector3(pos.x, pos.y, -0.1f - i * 0.001f);
                Bolas[i].localScale = new Vector3(escala, escala, 1);
                if (Sombras[i]) Sombras[i].position = new Vector3(pos.x + R * 0.18f, pos.y - R * 0.22f, -0.05f);
                // gira: ω no espaço da vista = (ωY, −ωX, ωZ) (a troca de eixos é uma rotação, não um espelho)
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
                if (_temPendente) recuo = Mathf.Lerp(R + 0.012f + _forca * 0.22f, R * 0.9f, _tacadaAnimada);
                var lado = new Vector3(-dir.y, dir.x, 0);
                Taco.position = branca - dir * recuo + lado * (-_efeito.x * R * 0.8f) + new Vector3(0, 0, -0.2f);
                Taco.rotation = Quaternion.FromToRotation(Vector3.right, dir);
            }

            bool guia = mirando && !VezDaIA && !_temPendente;
            if (Guia) Guia.enabled = guia;
            if (GuiaVisada) GuiaVisada.enabled = false;
            if (GuiaBranca) GuiaBranca.enabled = false;
            if (Fantasma) Fantasma.gameObject.SetActive(false);
            if (guia && Guia)
            {
                var o = _sim.Bolas[0].Pos; var d2 = V2.Angulo(_angulo);
                double melhor = 4.0; int bate = -1;
                for (int i = 1; i < 8; i++)
                {
                    if (!_sim.Bolas[i].NaMesa) continue;
                    double t = AnaliseSinuca.Contato(o, d2, _sim.Bolas[i].Pos, 2 * _mesa.RaioBola);
                    if (t < melhor) { melhor = t; bate = i; }
                }
                double tx = d2.X > 0 ? (_mesa.MeioW - _mesa.RaioBola - o.X) / d2.X : d2.X < 0 ? (-_mesa.MeioW + _mesa.RaioBola - o.X) / d2.X : 9;
                double ty = d2.Y > 0 ? (_mesa.MeioL - _mesa.RaioBola - o.Y) / d2.Y : d2.Y < 0 ? (-_mesa.MeioL + _mesa.RaioBola - o.Y) / d2.Y : 9;
                if (Math.Min(tx, ty) < melhor) { melhor = Math.Min(tx, ty); bate = -1; }
                var fim = o + d2 * melhor;
                Guia.positionCount = 2;
                Guia.SetPosition(0, Tela(o, -0.08f));
                Guia.SetPosition(1, Tela(fim, -0.08f));
                if (Fantasma) { Fantasma.gameObject.SetActive(true); Fantasma.position = Tela(fim, -0.09f); Fantasma.localScale = Vector3.one * 2 * R; }
                if (bate > 0)
                {
                    var alvo = _sim.Bolas[bate].Pos;
                    var sai = (alvo - fim).Norm;
                    bool certa = bate == _visada || (_visada < 0);
                    if (GuiaVisada)
                    {
                        GuiaVisada.enabled = true;
                        GuiaVisada.positionCount = 2;
                        GuiaVisada.SetPosition(0, Tela(alvo, -0.08f));
                        GuiaVisada.SetPosition(1, Tela(alvo + sai * 0.25, -0.08f));
                        GuiaVisada.startColor = GuiaVisada.endColor = certa ? new Color(1, 1, 1, .85f) : new Color(1, .3f, .25f, .9f);
                    }
                    if (GuiaBranca)
                    {
                        // a branca sai perpendicular à linha dos centros (regra dos 90°), para o lado do corte
                        var tang = new V2(-sai.Y, sai.X);
                        if (tang.Dot(d2) < 0) tang = -tang;
                        double corte = Math.Abs(d2.Dot(new V2(-sai.Y, sai.X)));
                        GuiaBranca.enabled = corte > 0.02;
                        GuiaBranca.positionCount = 2;
                        GuiaBranca.SetPosition(0, Tela(fim, -0.08f));
                        GuiaBranca.SetPosition(1, Tela(fim + tang * (0.18 * corte), -0.08f));
                    }
                }
            }
        }

        /// <summary>Rotação destra (regra da mão direita) em torno de um eixo unitário, como matriz.</summary>
        static Matrix4x4 RotacaoDireita(Vector3 k, float a)
        {
            float c = Mathf.Cos(a), s = Mathf.Sin(a), t = 1 - c;
            var m = Matrix4x4.identity;
            m.m00 = t * k.x * k.x + c;       m.m01 = t * k.x * k.y - s * k.z; m.m02 = t * k.x * k.z + s * k.y;
            m.m10 = t * k.x * k.y + s * k.z; m.m11 = t * k.y * k.y + c;       m.m12 = t * k.y * k.z - s * k.x;
            m.m20 = t * k.x * k.z - s * k.y; m.m21 = t * k.y * k.z + s * k.x; m.m22 = t * k.z * k.z + c;
            return m;
        }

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

        // ------------------------------------------------------------------ placar e controles na tela (provisório: IMGUI)
        GUIStyle _st, _stG, _caixa;
        Texture2D _branco;

        void OnGUI()
        {
            if (_partida == null) return;
            if (_st == null)
            {
                _branco = Texture2D.whiteTexture;
                _st = new GUIStyle(GUI.skin.label) { richText = true, fontSize = Mathf.RoundToInt(Screen.height * 0.032f), alignment = TextAnchor.MiddleLeft };
                _stG = new GUIStyle(_st) { fontSize = Mathf.RoundToInt(Screen.height * 0.05f), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                _caixa = new GUIStyle(GUI.skin.box);
            }
            float H = Screen.height, W = Screen.width;

            // placar no topo, centralizado, sobre a madeira
            Painel(new Rect(W / 2 - H * 0.55f, H * 0.008f, H * 1.1f, H * 0.075f), .55f);
            string n0 = (_partida.Vez == 0 ? "▶ " : "") + $"{Nomes[0]}  <b>{_partida.Placar[0]}</b>";
            string n1 = $"<b>{_partida.Placar[1]}</b>  {Nomes[1]}" + (_partida.Vez == 1 ? " ◀" : "");
            GUI.Label(new Rect(W / 2 - H * 0.52f, H * 0.008f, H * 0.45f, H * 0.075f), n0, _st);
            GUI.Label(new Rect(W / 2 + H * 0.07f, H * 0.008f, H * 0.45f, H * 0.075f), n1, new GUIStyle(_st) { alignment = TextAnchor.MiddleRight });
            // bola da vez no meio do placar
            int dv = _partida.BolaDaVez;
            if (dv > 0) Disco(new Vector2(W / 2, H * 0.045f), H * 0.026f, CorBola(dv));

            // barra de força (esquerda)
            if (_modo == Modo.Mirando || _modo == Modo.BrancaNaMao)
            {
                var zb = new Rect(W * 0.03f, H * 0.2f, W * 0.035f, H * 0.6f);
                Painel(zb, .5f);
                GUI.color = Color.Lerp(new Color(.3f, .9f, .4f), new Color(1f, .3f, .2f), _forca);
                GUI.DrawTexture(new Rect(zb.x + 3, zb.y + 3, zb.width - 6, (zb.height - 6) * _forca), _branco);
                GUI.color = Color.white;
                GUI.Label(new Rect(zb.x - W * 0.01f, zb.yMax + 4, W * 0.08f, H * 0.05f), "<size=" + (int)(H * .022f) + ">puxe ↓</size>", _st);

                // mira fina (direita)
                var zf = new Rect(W * 0.925f, H * 0.2f, W * 0.04f, H * 0.5f);
                Painel(zf, .35f);
                for (int k = 0; k < 14; k++)
                {
                    float y = zf.y + ((k * 0.07f + (float)(_angulo * 8 % 0.07)) % 1f) * zf.height;
                    GUI.color = new Color(1, 1, 1, .35f);
                    GUI.DrawTexture(new Rect(zf.x + 4, y, zf.width - 8, 2), _branco);
                }
                GUI.color = Color.white;

                // botão de efeito: bola branca com o ponto do taco
                var be = BotaoEfeito;
                var c = be.center; float r = Mathf.Min(be.width, be.height) * 0.38f;
                Disco(c, r, CorBola(0));
                Disco(c + new Vector2(_efeito.x, -_efeito.y) * 2 * r, r * 0.16f, new Color(.85f, .1f, .1f));

                GUI.Label(new Rect(W * 0.12f, H * 0.92f, W * 0.6f, H * 0.07f), TextoVisada() + "  <size=" + (int)(H * .022f) + ">(toque numa bola para cantar)</size>", _st);
            }
            if (_painelEfeito)
            {
                var r = PainelEfeito;
                Painel(new Rect(0, 0, W, H), .45f);
                Disco(r.center, r.width * 0.45f, CorBola(0));
                Disco(r.center + new Vector2(_efeito.x, -_efeito.y) * 2 * r.width * 0.45f, r.width * 0.05f, new Color(.85f, .1f, .1f));
                GUI.Label(new Rect(r.x, r.yMax, r.width, H * 0.06f), "onde o taco bate · toque fora para fechar", new GUIStyle(_st) { alignment = TextAnchor.MiddleCenter });
            }
            if (_modo == Modo.BrancaNaMao)
                GUI.Label(new Rect(0, H * 0.1f, W, H * 0.07f), "Branca na mão: arraste a branca no D", _stG);
            if (_modo == Modo.IAPensando)
                GUI.Label(new Rect(0, H * 0.1f, W, H * 0.07f), $"{Nomes[1]} pensando…", _stG);
            if (_modo == Modo.Recusa)
            {
                Painel(new Rect(W / 2 - H * 0.4f, H * 0.38f, H * 0.8f, H * 0.24f), .7f);
                GUI.Label(new Rect(W / 2 - H * 0.4f, H * 0.39f, H * 0.8f, H * 0.08f), "Jogar ou passar a vez?", _stG);
                if (GUI.Button(new Rect(W / 2 - H * 0.36f, H * 0.49f, H * 0.33f, H * 0.1f), "Jogar")) { _partida.Aceitar(); ComecarVez(); }
                if (GUI.Button(new Rect(W / 2 + H * 0.03f, H * 0.49f, H * 0.33f, H * 0.1f), "Passar")) { _partida.Recusar(); ComecarVez(); }
            }
            if (_partida.EncerramentoDisponivel && !VezDaIA && _modo == Modo.Mirando)
                if (GUI.Button(new Rect(W * 0.75f, H * 0.9f, W * 0.13f, H * 0.08f), "Encerrar")) { _partida.Encerrar(); _modo = Modo.Fim; }
            if (_modo == Modo.Fim)
            {
                Painel(new Rect(W / 2 - H * 0.45f, H * 0.33f, H * 0.9f, H * 0.34f), .75f);
                GUI.Label(new Rect(0, H * 0.35f, W, H * 0.1f), $"{Nomes[_partida.Vencedor]} venceu!", _stG);
                GUI.Label(new Rect(0, H * 0.44f, W, H * 0.07f), $"{_partida.Placar[0]} × {_partida.Placar[1]}", new GUIStyle(_st) { alignment = TextAnchor.MiddleCenter });
                if (GUI.Button(new Rect(W / 2 - H * 0.2f, H * 0.53f, H * 0.4f, H * 0.1f), "Nova partida")) NovaPartida();
            }
            if (Time.time < _mensagemAte)
                GUI.Label(new Rect(0, H * 0.86f, W, H * 0.06f), "<b>" + _mensagem + "</b>", new GUIStyle(_st) { alignment = TextAnchor.MiddleCenter, fontSize = (int)(H * .028f) });
        }

        void Painel(Rect r, float a)
        {
            GUI.color = new Color(0, 0, 0, a);
            GUI.DrawTexture(r, _branco);
            GUI.color = Color.white;
        }

        void Disco(Vector2 c, float r, Color cor)
        {
            if (!TexBolaHud) { GUI.color = cor; GUI.DrawTexture(new Rect(c.x - r, c.y - r, 2 * r, 2 * r), _branco); GUI.color = Color.white; return; }
            GUI.color = cor;
            GUI.DrawTexture(new Rect(c.x - r, c.y - r, 2 * r, 2 * r), TexBolaHud);
            GUI.color = Color.white;
        }
    }
}
