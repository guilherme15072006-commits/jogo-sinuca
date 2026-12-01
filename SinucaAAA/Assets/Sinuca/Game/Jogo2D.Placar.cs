using System.Collections.Generic;
using System.Linq;
using Sinuca.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Sinuca.Game
{
    /// <summary>
    /// Placar do topo:
    ///  • um cartão por jogador (você sempre à esquerda no online): avatar com o relógio da vez em volta, nome,
    ///    rating/grupo e as bolinhas — na bola 8 as 7 do grupo (as que já caíram viram "fantasma"); na sinuca os
    ///    pontos e as últimas bolas convertidas;
    ///  • no meio, a bola que importa agora (a 8 ou a bola da vez da sinuca) com aro dourado e a situação;
    ///  • embaixo, o trilho: cada bola encaçapada sai voando da caçapa até a ponta do trilho e rola até o seu lugar,
    ///    na ordem em que caiu (as que voltam para a mesa, na sinuca, somem do trilho).
    /// As bolinhas usam o shader Sinuca/UIBola: a mesma bola da mesa em miniatura (número, faixa, verniz, sombra).
    /// </summary>
    public sealed partial class Jogo2D
    {
        const int BolasPorLado = 7;
        const float TamBolaLado = 34, TamBolaTrilho = 34, LarguraTrilho = 640, TempoDaVez = 45;

        sealed class Lado
        {
            public Image Painel, Anel, Avatar;
            public Text Nome, Info, Inicial, Pontos;
            public readonly Image[] Bolas = new Image[BolasPorLado];
            public readonly float[] Pop = new float[BolasPorLado];
            public readonly int[] Numero = new int[BolasPorLado];
            public readonly bool[] Apagada = new bool[BolasPorLado];
        }

        sealed class ItemTrilho
        {
            public int Bola;
            public Image Img;
            public float X, Giro, Alfa, Pop;
            public bool Saindo;
        }

        sealed class Voo
        {
            public int Bola;
            public Image Img;
            public Vector2 De, Para;
            public float T, Atraso;
        }

        readonly Lado[] _lados = { new Lado(), new Lado() };
        Image _placar, _bolaCentro, _trilho;
        Text _txtSituacao, _txtCentro;
        readonly List<ItemTrilho> _noTrilho = new List<ItemTrilho>();
        readonly List<Voo> _voos = new List<Voo>();
        readonly Stack<Image> _sobras = new Stack<Image>();
        readonly bool[] _naMesaAntes = new bool[16];
        readonly List<int>[] _pontuadas = { new List<int>(), new List<int>() };
        readonly ModalidadeBola8 _visualBola8 = new ModalidadeBola8();
        readonly ModalidadeSinuca _visualSinuca = new ModalidadeSinuca();
        int _ultimoSegundo = -1;

        // ------------------------------------------------------------------ bolinha 3D da interface
        Image BolaUI(Transform pai, Vector2 ancora, Vector2 pos, float tam)
        {
            var go = new GameObject("Bolinha", typeof(RectTransform), typeof(Image));
            Vidro.Rt(go, pai, ancora, new Vector2(.5f, .5f), pos, new Vector2(tam, tam) / 0.84f);   // a bola ocupa 84% (o resto é sombra)
            var img = go.GetComponent<Image>();
            img.raycastTarget = false;
            if (ShaderBola) img.material = new Material(ShaderBola);
            else img.sprite = _ui.Circulo;   // sem o shader: disco simples
            return img;
        }

        void ConfigurarBolaUI(Image img, int numero, string codigoModo, bool apagada = false, float anel = 0)
        {
            IModalidade m = codigoModo == "sinuca" ? (IModalidade)_visualSinuca : _visualBola8;
            var cor = numero <= 0 ? new Color(.16f, .15f, .17f) : Visual.CorBola(m, numero);
            var mat = img.material;
            if (mat && mat.shader == ShaderBola && ShaderBola)
            {
                mat.SetColor("_Cor", cor);
                mat.SetFloat("_Listrada", numero > 0 && m.Listrada(numero) ? 1 : 0);
                mat.SetFloat("_Numero", numero > 0 ? Visual.Numero(m, numero) : 0);
                mat.SetTexture("_Numeros", Numeros);
                mat.SetFloat("_Apagada", apagada ? 1 : 0);
                mat.SetFloat("_Anel", anel);
                img.color = Color.white;
            }
            else img.color = apagada ? new Color(cor.r, cor.g, cor.b, .25f) : cor;
        }

        Image PegarBolaTrilho()
        {
            var img = _sobras.Count > 0 ? _sobras.Pop() : BolaUI(_ui.Raiz, new Vector2(.5f, .5f), Vector2.zero, TamBolaTrilho);
            img.gameObject.SetActive(true);
            return img;
        }

        void DevolverBola(Image img)
        {
            img.gameObject.SetActive(false);
            img.transform.SetParent(_ui.Raiz, false);
            _sobras.Push(img);
        }

        // ------------------------------------------------------------------ montagem
        void MontarPlacar()
        {
            var topo = new Vector2(.5f, 1);
            var c = new Vector2(.5f, .5f);
            _placar = _ui.Painel(_hud.transform, "Placar", topo, topo, new Vector2(0, -6), new Vector2(1240, 98), 49);
            for (int lado = 0; lado < 2; lado++)
            {
                var L = _lados[lado];
                var anc = new Vector2(lado == 0 ? 0 : 1, .5f);
                float s = lado == 0 ? 1 : -1;
                L.Painel = _ui.Painel(_placar.transform, "Lado" + lado, anc, anc, new Vector2(s * 6, 0), new Vector2(540, 86), 43, 0, .05f);
                var t = L.Painel.transform;
                // avatar + relógio
                L.Anel = new GameObject("Relogio", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                Vidro.Rt(L.Anel.gameObject, t, anc, c, new Vector2(s * 44, 0), new Vector2(80, 80));
                L.Anel.raycastTarget = false;
                if (ShaderAnel) L.Anel.material = new Material(ShaderAnel);
                L.Avatar = _ui.Disco(t, "Avatar", anc, new Vector2(s * 44, 0), 62, new Color(.09f, .08f, .07f));
                L.Inicial = _ui.Texto(L.Avatar.transform, "Inicial", "", 32, Vidro.Ouro200, TextAnchor.MiddleCenter, c, c, new Vector2(0, 2), new Vector2(62, 62), serif: true);
                var al = lado == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight;
                L.Nome = _ui.Texto(t, "Nome", "", 26, Vidro.Claro, al, anc, anc, new Vector2(s * 94, 15), new Vector2(200, 36), true);
                L.Info = _ui.Texto(t, "Info", "", 18, Vidro.Ouro200, al, anc, anc, new Vector2(s * 94, -17), new Vector2(200, 28), true);
                L.Info.horizontalOverflow = HorizontalWrapMode.Overflow;
                L.Pontos = _ui.Texto(t, "Pontos", "", 46, Vidro.Ouro100, lado == 0 ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft,
                                     new Vector2(lado == 0 ? 1 : 0, .5f), c, new Vector2(-s * 52, 2), new Vector2(90, 60), serif: true);
                for (int k = 0; k < BolasPorLado; k++)
                {
                    // as bolinhas ficam do lado de dentro, a mais perto do meio por último
                    float x = s * (300 + k * (TamBolaLado + 2));
                    L.Bolas[k] = BolaUI(t, anc, new Vector2(x, 0), TamBolaLado);
                }
            }
            _bolaCentro = BolaUI(_placar.transform, c, new Vector2(0, 12), 44);
            _txtCentro = _ui.Texto(_placar.transform, "Centro", "", 14, Vidro.Ouro200, TextAnchor.MiddleCenter, c, c, new Vector2(0, -30), new Vector2(150, 20), true);
            _txtSituacao = _ui.Texto(_hud.transform, "Situacao", "", 19, Vidro.Ouro200, TextAnchor.MiddleCenter, topo, topo, new Vector2(0, -160), new Vector2(700, 30), true);

            _trilho = _ui.Painel(_hud.transform, "Trilho", topo, topo, new Vector2(0, -110), new Vector2(LarguraTrilho, 46), 23, .15f, .12f);
            // canaleta: uma faixa escura dentro do vidro
            var canal = new GameObject("Canal", typeof(RectTransform), typeof(Image));
            Vidro.Rt(canal, _trilho.transform, c, c, Vector2.zero, new Vector2(LarguraTrilho - 16, 34));
            var ci = canal.GetComponent<Image>(); ci.sprite = _ui.Circulo; ci.type = Image.Type.Simple; ci.color = new Color(0, 0, 0, .28f); ci.raycastTarget = false;
        }

        float XDoSlot(int k) => -LarguraTrilho / 2 + 26 + k * (TamBolaTrilho + 4);
        float XDaEntrada => LarguraTrilho / 2 - 26;

        /// <summary>Partida nova ou reconstruída: o trilho mostra na hora as bolas que estão fora da mesa (sem voo).</summary>
        void ReiniciarPlacar()
        {
            if (_placar == null || _sim == null) return;
            foreach (var it in _noTrilho) DevolverBola(it.Img);
            _noTrilho.Clear();
            foreach (var v in _voos) DevolverBola(v.Img);
            _voos.Clear();
            _pontuadas[0].Clear(); _pontuadas[1].Clear();
            for (int i = 0; i < 16; i++) _naMesaAntes[i] = i < _modo.NumBolas && _sim.Bolas[i].NaMesa;
            for (int i = 1; i < _modo.NumBolas; i++)
                if (!_sim.Bolas[i].NaMesa) ColocarNoTrilho(i, XDoSlot(_noTrilho.Count), pop: false);
            for (int lado = 0; lado < 2; lado++)
                for (int k = 0; k < BolasPorLado; k++) { _lados[lado].Numero[k] = -1; _lados[lado].Pop[k] = 0; }
        }

        ItemTrilho ColocarNoTrilho(int bola, float x, bool pop)
        {
            var img = PegarBolaTrilho();
            img.transform.SetParent(_trilho.transform, false);
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f);
            rt.anchoredPosition = new Vector2(x, 0);
            rt.sizeDelta = Vector2.one * TamBolaTrilho / 0.84f;
            ConfigurarBolaUI(img, bola, _modo.Codigo);
            var it = new ItemTrilho { Bola = bola, Img = img, X = x, Alfa = 1, Pop = pop ? 1 : 0 };
            _noTrilho.Add(it);
            return it;
        }

        /// <summary>Guarda quem estava na mesa quando a tacada começou (para achar as que caem).</summary>
        void MarcarInicioDaTacada()
        {
            for (int i = 0; i < _modo.NumBolas; i++) _naMesaAntes[i] = _sim.Bolas[i].NaMesa;
        }

        void RegistrarResultado(ResultadoTacada r)
        {
            if (r == null) return;
            var l = _pontuadas[r.Jogador];
            l.AddRange(r.Pontuadas);
            while (l.Count > BolasPorLado) l.RemoveAt(0);
        }

        /// <summary>Lado da tela de cada jogador: no online, você fica sempre à esquerda.</summary>
        int LadoDe(int jogador) => _tipo == Tipo.Online && _eu == 1 ? 1 - jogador : jogador;
        int JogadorDoLado(int lado) => LadoDe(lado);

        // ------------------------------------------------------------------ quadro a quadro
        void AtualizarPlacar(float dt)
        {
            if (_placar == null || _partida == null || !_hud.activeSelf) return;
            DetectarEncacapadas();
            AtualizarVoos(dt);
            AtualizarTrilho(dt);
            AtualizarLados(dt);
            AtualizarCentro();
        }

        void DetectarEncacapadas()
        {
            for (int i = 1; i < _modo.NumBolas; i++)
            {
                bool na = _sim.Bolas[i].NaMesa;
                if (_naMesaAntes[i] && !na)
                {
                    // caiu: voa da caçapa (depois da animação de cair) para a ponta do trilho
                    int cp = _sim.Bolas[i].Cacapa;
                    var deMundo = cp >= 0 && cp < _modo.Mesa.Cacapas.Count ? TelaDe(_modo.Mesa.Cacapas[cp].Furo) : TelaDe(_sim.Bolas[i].Pos);
                    var img = PegarBolaTrilho();
                    img.transform.SetParent(_ui.Raiz, false);
                    img.rectTransform.anchorMin = img.rectTransform.anchorMax = new Vector2(.5f, .5f);
                    img.rectTransform.sizeDelta = Vector2.one * TamBolaTrilho / 0.84f;
                    img.transform.SetAsLastSibling();
                    ConfigurarBolaUI(img, i, _modo.Codigo);
                    img.color = new Color(1, 1, 1, 0);
                    _voos.Add(new Voo { Bola = i, Img = img, De = NaInterface(deMundo), Para = Vector2.zero, T = 0, Atraso = 0.26f });
                }
                else if (!_naMesaAntes[i] && na)
                {
                    // voltou para a mesa (sinuca: colorida recolocada; bola 8: arrumou de novo): sai do trilho
                    foreach (var it in _noTrilho) if (it.Bola == i) it.Saindo = true;
                    foreach (var v in _voos) if (v.Bola == i) v.T = 99;
                }
                _naMesaAntes[i] = na;
            }
        }

        Vector2 NaInterface(Vector3 mundo)
        {
            var sp = Camera.WorldToScreenPoint(mundo);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_ui.Raiz, sp, null, out var local);
            return local;
        }

        Vector2 EntradaDoTrilhoNaInterface()
        {
            var mundo = _trilho.rectTransform.TransformPoint(new Vector3(XDaEntrada, 0, 0));
            return _ui.Raiz.InverseTransformPoint(mundo);
        }

        void AtualizarVoos(float dt)
        {
            for (int k = _voos.Count - 1; k >= 0; k--)
            {
                var v = _voos[k];
                if (v.T >= 99) { DevolverBola(v.Img); _voos.RemoveAt(k); continue; }
                if (v.Atraso > 0) { v.Atraso -= dt; continue; }
                v.T += dt / 0.62f;
                v.Para = EntradaDoTrilhoNaInterface();
                float t = Mathf.Clamp01(v.T);
                float e = t * t * (3 - 2 * t);
                // arco: sobe um pouco antes de cair no trilho (bezier quadrática com controle acima do meio)
                var meio = (v.De + v.Para) * 0.5f + new Vector2(0, 160);
                var p = Vector2.Lerp(Vector2.Lerp(v.De, meio, e), Vector2.Lerp(meio, v.Para, e), e);
                v.Img.rectTransform.anchoredPosition = p;
                float esc = Mathf.Lerp(1.5f, 1f, e) * (1 + 0.25f * Mathf.Sin(t * Mathf.PI));
                v.Img.rectTransform.localScale = Vector3.one * esc;
                v.Img.color = new Color(1, 1, 1, Mathf.Clamp01(t * 4));
                if (v.Img.material && ShaderBola) v.Img.material.SetVector("_Giro", new Vector4(-t * 9, 0.32f, 0, 0));
                if (v.T >= 1)
                {
                    DevolverBola(v.Img);
                    _voos.RemoveAt(k);
                    var it = ColocarNoTrilho(v.Bola, XDaEntrada, pop: true);
                    it.Giro = -t * 9;
                    _sons.Trilho(0.9f + 0.03f * v.Bola);
                    PiscarBolaDoLado(v.Bola);
                }
            }
        }

        void AtualizarTrilho(float dt)
        {
            int slot = 0;
            for (int k = 0; k < _noTrilho.Count; k++)
            {
                var it = _noTrilho[k];
                if (it.Saindo)
                {
                    it.Alfa -= dt * 3;
                    if (it.Alfa <= 0) { DevolverBola(it.Img); _noTrilho.RemoveAt(k); k--; continue; }
                }
                else
                {
                    float alvo = XDoSlot(slot++);
                    float antes = it.X;
                    // rola até o lugar com velocidade de bola de verdade (rápido e desacelerando)
                    it.X = Mathf.Lerp(it.X, alvo, 1 - Mathf.Exp(-dt * 5.5f));
                    if (Mathf.Abs(it.X - alvo) < 0.3f) it.X = alvo;
                    it.Giro += (it.X - antes) / (TamBolaTrilho * 0.5f);   // rola sem deslizar: ângulo = distância / raio
                    // perto do lugar, a bola "assenta" com o número virado para cima (o giro vai à volta inteira mais próxima)
                    if (Mathf.Abs(it.X - alvo) < 6)
                    {
                        float volta = Mathf.Round(it.Giro / (2 * Mathf.PI)) * 2 * Mathf.PI;
                        it.Giro = Mathf.Lerp(it.Giro, volta, 1 - Mathf.Exp(-dt * 7));
                    }
                }
                it.Pop = Mathf.MoveTowards(it.Pop, 0, dt * 2.2f);
                var rt = it.Img.rectTransform;
                rt.anchoredPosition = new Vector2(it.X, 0);
                rt.localScale = Vector3.one * (1 + 0.28f * Mathf.Sin(it.Pop * Mathf.PI) * it.Pop);
                it.Img.color = new Color(1, 1, 1, Mathf.Clamp01(it.Alfa));
                if (it.Img.material && ShaderBola)
                {
                    it.Img.material.SetVector("_Giro", new Vector4(it.Giro, 0.32f, 0, 0));
                    it.Img.material.SetFloat("_Anel", it.Pop * 0.8f);
                }
            }
            _trilho.gameObject.SetActive(_noTrilho.Count > 0 || _voos.Count > 0);
        }

        void PiscarBolaDoLado(int bola)
        {
            foreach (var L in _lados)
                for (int k = 0; k < BolasPorLado; k++)
                    if (L.Numero[k] == bola) L.Pop[k] = 1;
        }

        void AtualizarLados(float dt)
        {
            bool sinuca = _modo is ModalidadeSinuca;
            for (int lado = 0; lado < 2; lado++)
            {
                var L = _lados[lado];
                int j = JogadorDoLado(lado);
                bool daVez = !_modo.Encerrada && _modo.Vez == j;
                _ui.Acender(L.Painel, daVez ? 1 : 0);
                L.Painel.material.SetFloat("_Ouro", daVez ? .7f : 0);
                string nome = _nomes[j];
                L.Nome.text = _tipo == Tipo.Online && j == _eu ? nome + " <size=15><color=#F5D77A>· você</color></size>" : nome;
                L.Inicial.text = nome.Length > 0 ? char.ToUpperInvariant(nome[0]).ToString() : "?";

                // linha de baixo: rating (online) + situação do grupo
                string info = _modo.Placar(j, _sim);
                if (_tipo == Tipo.Online && _online?.Partida != null)
                {
                    int r = _online.Partida.Jogadores[j].Rating;
                    info = sinuca ? $"rating {r}" : $"{r} · {info}";
                }
                L.Info.text = info;
                L.Pontos.gameObject.SetActive(sinuca);
                if (sinuca) L.Pontos.text = ((ModalidadeSinuca)_modo).Partida.Placar[j].ToString();

                // bolinhas
                var bolas = sinuca ? _pontuadas[j] : _modo.BolasDoPlacar(j, _sim).ToList();
                bool grupoAberto = !sinuca && bolas.Count == 0;
                // sinuca: as 4 últimas convertidas, a mais recente junto dos pontos; bola 8: o grupo inteiro em ordem
                int mostrar = sinuca ? Mathf.Min(bolas.Count, 4) : BolasPorLado;
                for (int k = 0; k < BolasPorLado; k++)
                {
                    var img = L.Bolas[k];
                    int idx = sinuca ? (k < mostrar ? bolas.Count - mostrar + k : -1) : k;
                    int numero; bool apagada;
                    if (grupoAberto) { numero = 0; apagada = true; }
                    else if (idx >= 0 && idx < bolas.Count) { numero = bolas[idx]; apagada = !sinuca && !_sim.Bolas[numero].NaMesa; }
                    else { img.gameObject.SetActive(false); L.Numero[k] = -1; continue; }
                    img.gameObject.SetActive(true);
                    if (L.Numero[k] != numero || L.Apagada[k] != apagada)
                    {
                        if (L.Numero[k] != numero && numero > 0 && L.Numero[k] >= 0) L.Pop[k] = 1;
                        L.Numero[k] = numero; L.Apagada[k] = apagada;
                        ConfigurarBolaUI(img, numero, _modo.Codigo, apagada);
                    }
                    L.Pop[k] = Mathf.MoveTowards(L.Pop[k], 0, dt * 2.5f);
                    img.rectTransform.localScale = Vector3.one * (1 + 0.35f * Mathf.Sin(L.Pop[k] * Mathf.PI) * L.Pop[k]);
                    if (img.material && ShaderBola) img.material.SetFloat("_Anel", L.Pop[k] * 0.9f);
                }

                // relógio da vez (só online)
                bool relogio = _tipo == Tipo.Online && daVez && !_rolando && _online != null && !IntroAtiva;
                L.Anel.gameObject.SetActive(relogio);
                if (relogio)
                {
                    float resta = (float)_online.TempoRestante;
                    float p = Mathf.Clamp01(resta / TempoDaVez);
                    bool urgente = resta <= 10;
                    var cor = urgente ? Color.Lerp(Vidro.Perigo, Vidro.Ouro200, resta / 10f) : Vidro.Ouro200;
                    L.Anel.color = cor;
                    if (L.Anel.material && ShaderAnel)
                    {
                        L.Anel.material.SetFloat("_Progresso", p);
                        L.Anel.material.SetFloat("_Pulso", urgente ? 0.5f + 0.5f * Mathf.Sin(Time.time * 10) : 0);
                    }
                    else { L.Anel.sprite = _ui.Circulo; L.Anel.type = Image.Type.Filled; L.Anel.fillMethod = Image.FillMethod.Radial360; L.Anel.fillOrigin = 2; L.Anel.fillClockwise = false; L.Anel.fillAmount = p; }
                    if (urgente) L.Inicial.text = Mathf.CeilToInt(resta).ToString();
                    L.Inicial.color = urgente ? Vidro.Perigo : Vidro.Ouro200;
                }
                else L.Inicial.color = Vidro.Ouro200;
            }
        }

        void AtualizarCentro()
        {
            int bola;
            float anel;
            string rotulo;
            if (_modo is ModalidadeSinuca ms)
            {
                bola = ms.Partida.BolaDaVez;
                anel = 0.7f + 0.3f * Mathf.Sin(Time.time * 3);
                rotulo = "DA VEZ";
            }
            else
            {
                bola = 8;
                bool naOito = !_modo.Encerrada && _modo.PrecisaCantarCacapa(_sim);
                anel = naOito ? 0.7f + 0.3f * Mathf.Sin(Time.time * 4) : 0;
                rotulo = naOito ? "NA 8" : "BOLA 8";
            }
            _bolaCentro.gameObject.SetActive(bola > 0);
            if (bola > 0)
            {
                ConfigurarBolaUI(_bolaCentro, bola, _modo.Codigo, false, anel);
                if (_bolaCentro.material && ShaderBola) _bolaCentro.material.SetVector("_Giro", new Vector4(Mathf.Sin(Time.time * .7f) * .35f, 0.32f, 0, 0));
            }
            _txtCentro.text = rotulo;
            _txtSituacao.text = _rolando ? "" : _modo.Situacao(_sim);
        }
    }
}
