using System;
using System.Linq;
using System.Threading.Tasks;
using Sinuca.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Sinuca.Game
{
    /// <summary>
    /// Liga o núcleo (física + regras) à cena: entrada, câmera, taco, mira, bolas e placar.
    /// A cena só desenha: quem decide física e regra é o núcleo.
    /// </summary>
    public sealed class Jogo : MonoBehaviour
    {
        enum Modo { BrancaNaMao, Mirando, Rolando, Recusa, IAPensando, Fim }

        [Header("Cena")]
        public Transform[] Bolas = new Transform[8];
        public Transform Taco;
        public Camera Camera;
        public LineRenderer Guia, GuiaVisada;
        public Transform Fantasma;

        [Header("Partida")]
        public bool ContraIA = true;
        public int Dificuldade = 2; // 0..3
        public string[] Nomes = { "Você", "Computador" };

        EspecMesa _mesa;
        Simulador _sim;
        Partida _partida;
        Adversario _ia;
        Modo _modo;
        int _visada;
        double _angulo = Math.PI / 2;
        float _forca;          // 0..1
        Vector2 _efeito;       // x lateral, y vertical (em raios)
        bool _puxando;
        float _camOrbita, _camAltura = 0.32f, _camDist = 0.95f;
        bool _vistaDeCima;
        string _mensagem = "";
        float _mensagemAte;
        Task<Jogada> _pensando;
        float _afundar;        // animação das bolas caindo
        readonly float[] _cair = new float[8];
        Quaternion[] _rot = new Quaternion[8];
        GUIStyle _st, _stG, _stP;

        const float VelMax = 7.0f;

        void Start()
        {
            _mesa = new EspecMesa();
            _sim = new Simulador(_mesa);
            for (int i = 0; i < 8; i++) _rot[i] = Bolas[i] ? Bolas[i].rotation : Quaternion.identity;
            NovaPartida();
        }

        void NovaPartida()
        {
            int quemSai = UnityEngine.Random.value < 0.5f ? 0 : 1; // sorteio (Art. 2º, 2)
            _partida = new Partida(_mesa, quemSai);
            _partida.ArrumarSaida(_sim);
            _ia = new Adversario(new[] { Core.NivelIA.Iniciante, Core.NivelIA.Amador, Core.NivelIA.Bom, Core.NivelIA.Craque }[Mathf.Clamp(Dificuldade, 0, 3)],
                                 Environment.TickCount);
            Avisar($"Sorteio: {Nomes[quemSai]} sai.");
            ComecarVez();
        }

        bool VezDaIA => ContraIA && _partida.Vez == 1;

        void ComecarVez()
        {
            if (_partida.Fase == Fase.Encerrada) { _modo = Modo.Fim; return; }
            _visada = _partida.BolaDaVez;
            _forca = 0; _efeito = Vector2.zero; _puxando = false;
            if (_partida.BrancaNaMao || _partida.Etapa == Etapa.Saida) MirarNaVisada();
            if (VezDaIA)
            {
                _modo = Modo.IAPensando;
                var sim = _sim.Clonar();
                var p = _partida;
                _pensando = Task.Run(() => _ia.Escolher(p, sim));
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
            var kb = Keyboard.current; var ms = Mouse.current;
            float dt = Time.deltaTime;

            switch (_modo)
            {
                case Modo.BrancaNaMao: AtualizarBrancaNaMao(ms, kb); break;
                case Modo.Mirando: AtualizarMira(ms, kb, dt); break;
                case Modo.Rolando:
                    if (!_sim.Avancar(dt)) Terminou();
                    break;
                case Modo.IAPensando:
                    if (_pensando != null && _pensando.IsCompleted) ExecutarIA(_pensando.Result);
                    break;
                case Modo.Recusa:
                    if (VezDaIA) { _partida.Aceitar(); ComecarVez(); }
                    break;
            }
            if (kb != null)
            {
                if (kb.tabKey.wasPressedThisFrame) _vistaDeCima = !_vistaDeCima;
                if (kb.nKey.wasPressedThisFrame && _modo == Modo.Fim) NovaPartida();
                if (kb.eKey.wasPressedThisFrame && _partida.EncerramentoDisponivel && !VezDaIA) { _partida.Encerrar(); _modo = Modo.Fim; }
            }
            Desenhar(dt);
        }

        // ------------------------------------------------------------------ entrada
        void AtualizarBrancaNaMao(Mouse ms, Keyboard kb)
        {
            _vistaDeCima = true;
            if (ms == null) return;
            var raio = Camera.ScreenPointToRay(ms.position.ReadValue());
            var plano = new Plane(Vector3.up, new Vector3(0, (float)_mesa.RaioBola, 0));
            if (plano.Raycast(raio, out float t))
            {
                var p = Conv.Plano(raio.GetPoint(t));
                _partida.PosicionarBrancaNaMao(_sim, p);
                MirarNaVisada();
            }
            if (ms.leftButton.wasPressedThisFrame || (kb != null && kb.spaceKey.wasPressedThisFrame))
            {
                _partida.Aceitar();
                _modo = Modo.Mirando;
                _vistaDeCima = false;
            }
        }

        void AtualizarMira(Mouse ms, Keyboard kb, float dt)
        {
            if (_vistaDeCima && _partida.BrancaNaMao && kb != null && kb.bKey.wasPressedThisFrame) { _modo = Modo.BrancaNaMao; return; }
            bool fino = kb != null && kb.leftShiftKey.isPressed;
            if (ms != null)
            {
                var d = ms.delta.ReadValue();
                if (ms.rightButton.isPressed)
                {
                    _camAltura = Mathf.Clamp(_camAltura - d.y * 0.002f, 0.08f, 1.6f);
                }
                else if (!_puxando)
                {
                    _angulo -= d.x * (fino ? 0.00015 : 0.0015);
                }
                float sc = ms.scroll.ReadValue().y;
                if (Mathf.Abs(sc) > 0.01f) _camDist = Mathf.Clamp(_camDist - sc * 0.0008f, 0.35f, 2.2f);

                if (ms.leftButton.wasPressedThisFrame) { _puxando = true; _forca = 0; }
                if (_puxando)
                {
                    _forca = Mathf.Clamp01(_forca - d.y * 0.0025f);
                    if (ms.leftButton.wasReleasedThisFrame)
                    {
                        _puxando = false;
                        if (_forca > 0.02f) Bater(new Tacada(_angulo, 0.25 + _forca * (VelMax - 0.25), _efeito.x, _efeito.y));
                        _forca = 0;
                    }
                }
            }
            if (kb != null)
            {
                double giro = (fino ? 0.08 : 0.6) * dt;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) _angulo += giro;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) _angulo -= giro;
                float ef = 0.6f * dt;
                if (kb.iKey.isPressed) _efeito.y += ef;
                if (kb.kKey.isPressed) _efeito.y -= ef;
                if (kb.jKey.isPressed) _efeito.x -= ef;
                if (kb.lKey.isPressed) _efeito.x += ef;
                if (kb.oKey.wasPressedThisFrame) _efeito = Vector2.zero;
                _efeito = Vector2.ClampMagnitude(_efeito, 0.5f);
                // cantada: teclas 1..7 escolhem a bola visada
                for (int v = 1; v <= 7; v++)
                    if (Teclas(kb, v) && _partida.PodeVisar(v)) { _visada = v; Avisar(TextoVisada()); }
            }
        }

        static bool Teclas(Keyboard kb, int v)
        {
            switch (v)
            {
                case 1: return kb.digit1Key.wasPressedThisFrame;
                case 2: return kb.digit2Key.wasPressedThisFrame;
                case 3: return kb.digit3Key.wasPressedThisFrame;
                case 4: return kb.digit4Key.wasPressedThisFrame;
                case 5: return kb.digit5Key.wasPressedThisFrame;
                case 6: return kb.digit6Key.wasPressedThisFrame;
                default: return kb.digit7Key.wasPressedThisFrame;
            }
        }

        string TextoVisada() => $"Visada: {Core.Bolas.Nome[_visada]}" + (_partida.ComCastigo(_visada) ? " (com castigo)" : " (livre)");

        void ExecutarIA(Jogada j)
        {
            _pensando = null;
            if (_partida.BrancaNaMao) _partida.PosicionarBrancaNaMao(_sim, j.PosBranca);
            _partida.Aceitar();
            _visada = j.Visada;
            _angulo = j.Tacada.Angulo;
            Avisar($"{Nomes[1]} visa a {Core.Bolas.Nome[_visada]}.");
            Bater(j.Tacada);
        }

        void Bater(Tacada t)
        {
            _sim.Bater(t);
            _modo = Modo.Rolando;
        }

        void Terminou()
        {
            int quem = _partida.Vez;
            var rel = _sim.Relatorio;
            var d = _partida.Julgar(_visada, rel, _sim);
            Avisar($"{Nomes[quem]}: {d.Texto}");
            for (int i = 0; i < 8; i++) if (_sim.Bolas[i].NaMesa) _cair[i] = 0;

            if (_partida.Fase == Fase.Encerrada) { _modo = Modo.Fim; return; }
            if (_partida.Complementar && _partida.Etapa == Etapa.Saida)
            {
                _partida.DefinirSaida(UnityEngine.Random.value < 0.5f ? 0 : 1);
                _partida.ArrumarSaida(_sim);
            }
            if (_partida.RecusaDisponivel && !VezDaIA) { _modo = Modo.Recusa; return; }
            ComecarVez();
        }

        void Avisar(string s) { _mensagem = s; _mensagemAte = Time.time + 5f; Debug.Log("[Sinuca] " + s); }

        // ------------------------------------------------------------------ desenho
        void Desenhar(float dt)
        {
            float R = (float)_mesa.RaioBola;
            for (int i = 0; i < 8; i++)
            {
                if (!Bolas[i]) continue;
                var b = _sim.Bolas[i];
                bool caida = !b.NaMesa && b.Cacapa >= 0 && b.Estado == EstadoMovimento.Cacapada;
                if (!b.NaMesa && !caida) { Bolas[i].gameObject.SetActive(false); continue; }
                Bolas[i].gameObject.SetActive(true);
                float y = R;
                if (caida) { _cair[i] = Mathf.Min(1, _cair[i] + dt * 3f); y = Mathf.Lerp(R, -R * 1.6f, _cair[i]); if (_cair[i] >= 1) Bolas[i].gameObject.SetActive(false); }
                Bolas[i].position = Conv.Mundo(b.Pos, y);
                var w = Conv.Giro(b.W);
                float ang = w.magnitude * dt * Mathf.Rad2Deg;
                if (ang > 0.0001f) _rot[i] = Quaternion.AngleAxis(ang, w.normalized) * _rot[i];
                Bolas[i].rotation = _rot[i];
            }

            var branca = Conv.Mundo(_sim.Bolas[0].Pos, R);
            var dir = new Vector3(Mathf.Cos((float)_angulo), 0, Mathf.Sin((float)_angulo));
            bool mirando = _modo == Modo.Mirando || _modo == Modo.IAPensando || _modo == Modo.BrancaNaMao;

            // taco: atrás da branca, recua com a força, levemente inclinado
            if (Taco)
            {
                Taco.gameObject.SetActive(mirando && _sim.Bolas[0].NaMesa);
                float recuo = 0.02f + _forca * 0.25f;
                var ponta = branca - dir * (R + recuo) + new Vector3(0, _efeito.y * R, 0) + Vector3.Cross(Vector3.up, dir) * (-_efeito.x * R);
                Taco.position = ponta;
                Taco.rotation = Quaternion.LookRotation(dir, Vector3.up) * Quaternion.Euler(-4f, 0, 0);
            }

            // linha-guia até o primeiro contato e direção da bola atingida
            if (Guia)
            {
                Guia.enabled = mirando && !VezDaIA;
                if (GuiaVisada) GuiaVisada.enabled = false;
                if (Fantasma) Fantasma.gameObject.SetActive(false);
                if (Guia.enabled)
                {
                    var o = _sim.Bolas[0].Pos; var d2 = V2.Angulo(_angulo);
                    double melhor = 3.0; int bate = -1;
                    for (int i = 1; i < 8; i++)
                    {
                        if (!_sim.Bolas[i].NaMesa) continue;
                        double t = AnaliseSinuca.Contato(o, d2, _sim.Bolas[i].Pos, 2 * _mesa.RaioBola);
                        if (t < melhor) { melhor = t; bate = i; }
                    }
                    // limita pela tabela
                    double tx = d2.X > 0 ? (_mesa.MeioW - _mesa.RaioBola - o.X) / d2.X : d2.X < 0 ? (-_mesa.MeioW + _mesa.RaioBola - o.X) / d2.X : 9;
                    double ty = d2.Y > 0 ? (_mesa.MeioL - _mesa.RaioBola - o.Y) / d2.Y : d2.Y < 0 ? (-_mesa.MeioL + _mesa.RaioBola - o.Y) / d2.Y : 9;
                    double tTab = Math.Min(tx, ty);
                    if (tTab < melhor) { melhor = tTab; bate = -1; }
                    var fim = o + d2 * melhor;
                    Guia.positionCount = 2;
                    Guia.SetPosition(0, Conv.Mundo(o, R * 0.2f));
                    Guia.SetPosition(1, Conv.Mundo(fim, R * 0.2f));
                    if (Fantasma) { Fantasma.gameObject.SetActive(true); Fantasma.position = Conv.Mundo(fim, R); }
                    if (bate > 0 && GuiaVisada)
                    {
                        var alvo = _sim.Bolas[bate].Pos;
                        var sai = (alvo - fim).Norm;
                        GuiaVisada.enabled = true;
                        GuiaVisada.positionCount = 2;
                        GuiaVisada.SetPosition(0, Conv.Mundo(alvo, R * 0.2f));
                        GuiaVisada.SetPosition(1, Conv.Mundo(alvo + sai * 0.35, R * 0.2f));
                        var cor = bate == _visada ? new Color(1, 1, 1, 0.8f) : new Color(1, 0.3f, 0.2f, 0.9f);
                        GuiaVisada.startColor = GuiaVisada.endColor = cor;
                    }
                }
            }

            // câmera
            if (Camera)
            {
                Vector3 alvoPos, camPos;
                if (_vistaDeCima)
                {
                    alvoPos = Vector3.zero;
                    camPos = new Vector3(0, 3.1f, -0.25f);
                }
                else if (_modo == Modo.Rolando || _modo == Modo.Fim || _modo == Modo.Recusa)
                {
                    alvoPos = new Vector3(0, 0, 0.1f);
                    camPos = new Vector3(0, 1.85f, -2.15f);
                }
                else
                {
                    alvoPos = branca + dir * 0.35f;
                    camPos = branca - dir * _camDist + Vector3.up * _camAltura;
                }
                float k = 1 - Mathf.Exp(-dt * 6f);
                Camera.transform.position = Vector3.Lerp(Camera.transform.position, camPos, k);
                var rot = Quaternion.LookRotation(alvoPos - Camera.transform.position, Vector3.up);
                Camera.transform.rotation = Quaternion.Slerp(Camera.transform.rotation, rot, k);
            }
        }

        // ------------------------------------------------------------------ placar e avisos
        void OnGUI()
        {
            if (_partida == null) return;
            if (_st == null)
            {
                _st = new GUIStyle(GUI.skin.label) { fontSize = 18, richText = true };
                _stG = new GUIStyle(_st) { fontSize = 30, fontStyle = FontStyle.Bold };
                _stP = new GUIStyle(GUI.skin.box) { fontSize = 16, alignment = TextAnchor.UpperLeft, richText = true, padding = new RectOffset(12, 12, 10, 10) };
            }
            float s = Screen.height / 1080f;
            var m = GUI.matrix; GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1));
            float w = Screen.width / s;

            // placar
            string Linha(int j) => (_partida.Vez == j ? "▶ " : "   ") + $"{Nomes[j]}  <b>{_partida.Placar[j]}</b>";
            GUI.Box(new Rect(20, 20, 360, 120), "", _stP);
            GUI.Label(new Rect(36, 28, 340, 30), Linha(0), _st);
            GUI.Label(new Rect(36, 56, 340, 30), Linha(1), _st);
            string etapa = _partida.Etapa switch
            {
                Etapa.Saida => _partida.Complementar ? "Partida complementar: saída na preta" : "Saída: visar a vermelha",
                Etapa.DaVezOuCastigo => "Da vez (livre) ou colorida com castigo",
                Etapa.SoDaVez => "Obrigatório: bola da vez",
                _ => "Colorida livre",
            };
            GUI.Label(new Rect(36, 86, 340, 50), $"<size=14>Da vez: <b>{Core.Bolas.Nome[Math.Max(0, _partida.BolaDaVez)]}</b>  ·  tacada {_partida.TacadaContinua}\n{etapa}</size>", _st);

            // visada, força e efeito
            if (_modo == Modo.Mirando || _modo == Modo.BrancaNaMao)
            {
                GUI.Label(new Rect(20, 150, 600, 30), TextoVisada() + "   <size=13>(1–7 canta outra bola)</size>", _st);
                GUI.Box(new Rect(20, 190, 24, 200), "");
                GUI.Box(new Rect(22, 388 - 196 * _forca, 20, 196 * _forca), "", _stP);
                // efeito: bola com ponto
                var c = new Vector2(100, 290);
                GUI.Box(new Rect(c.x - 40, c.y - 40, 80, 80), "");
                GUI.Box(new Rect(c.x - 5 + _efeito.x * 70, c.y - 5 - _efeito.y * 70, 10, 10), "", _stP);
                GUI.Label(new Rect(20, 400, 900, 90),
                    "<size=14>Mouse: mirar (Shift fino) · segure o botão esquerdo e puxe para trás: força · solte: tacada\n" +
                    "I/K: seguida/puxada · J/L: efeito lateral · O: zera · direito+arrastar: altura · roda: zoom · Tab: vista de cima" +
                    (_partida.BrancaNaMao ? " · B: reposicionar a branca" : "") + "</size>", _st);
            }
            if (_modo == Modo.BrancaNaMao)
                GUI.Label(new Rect(w / 2 - 300, 60, 600, 40), "Branca na mão: posicione no D e clique", _stG);
            if (_modo == Modo.IAPensando)
                GUI.Label(new Rect(w / 2 - 200, 60, 400, 40), $"{Nomes[1]} pensando…", _stG);
            if (_partida.EncerramentoDisponivel && !VezDaIA)
                GUI.Label(new Rect(w / 2 - 300, 110, 600, 40), "Vantagem decisiva: E para encerrar a partida", _st);

            if (_modo == Modo.Recusa)
            {
                GUI.Box(new Rect(w / 2 - 220, 380, 440, 150), "", _stP);
                GUI.Label(new Rect(w / 2 - 200, 395, 400, 40), $"{Nomes[_partida.Vez]}: jogar ou passar a vez?", _st);
                if (GUI.Button(new Rect(w / 2 - 190, 450, 170, 50), "Jogar")) { _partida.Aceitar(); ComecarVez(); }
                if (GUI.Button(new Rect(w / 2 + 20, 450, 170, 50), "Passar")) { _partida.Recusar(); ComecarVez(); }
            }

            if (_modo == Modo.Fim)
            {
                GUI.Box(new Rect(w / 2 - 260, 360, 520, 170), "", _stP);
                GUI.Label(new Rect(w / 2 - 230, 380, 480, 50), $"{Nomes[_partida.Vencedor]} venceu!", _stG);
                GUI.Label(new Rect(w / 2 - 230, 430, 480, 30), $"{_partida.Placar[0]} × {_partida.Placar[1]}", _st);
                if (GUI.Button(new Rect(w / 2 - 100, 470, 200, 44), "Nova partida (N)")) NovaPartida();
            }

            if (Time.time < _mensagemAte)
                GUI.Label(new Rect(w / 2 - 450, 1080 - 90, 900, 40), "<b>" + _mensagem + "</b>", new GUIStyle(_st) { alignment = TextAnchor.MiddleCenter, fontSize = 22 });
            GUI.matrix = m;
        }
    }
}
