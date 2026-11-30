using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Sinuca.Game
{
    /// <summary>
    /// Kit de interface "clube clássico flat" (direção B): superfícies sólidas carvão, texto creme, destaque âmbar,
    /// botões com "lábio" embaixo (cara de botão de jogo), sem vidro nem contorno. Tudo montado por código em uGUI.
    /// </summary>
    public sealed class Plano
    {
        public static readonly Color Fundo = Hex(0x1C1C1A), Carvao = Hex(0x2C2C2A), Superficie = Hex(0x444441), SuperficieClara = Hex(0x5F5E5A);
        public static readonly Color Creme = Hex(0xF1EFE8), CremeFraco = Hex(0xB4B2A9), Ambar = Hex(0xEF9F27), AmbarEscuro = Hex(0x412402);
        public static readonly Color Moeda = Hex(0xFAC775), Verde = Hex(0x639922), VerdeClaro = Hex(0x97C459), Vermelho = Hex(0xE24B4A), Azul = Hex(0x378ADD);

        public readonly Canvas Canvas;
        public readonly RectTransform Raiz;
        readonly Shader _shader;
        readonly Font _normal, _forte;
        public readonly Sprite Circulo;
        readonly List<(Material m, RectTransform rt)> _formas = new List<(Material, RectTransform)>();

        public static Color Hex(int h) => new Color(((h >> 16) & 255) / 255f, ((h >> 8) & 255) / 255f, (h & 255) / 255f);

        public Plano(Transform pai, Shader shader, Font normal, Font forte, Texture2D circulo)
        {
            _shader = shader; _normal = normal; _forte = forte;
            if (circulo) Circulo = Sprite.Create(circulo, new Rect(0, 0, circulo.width, circulo.height), new Vector2(.5f, .5f));
            var go = new GameObject("Interface", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(pai, false);
            Canvas = go.GetComponent<Canvas>();
            Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            Canvas.sortingOrder = 10;
            Canvas.vertexColorAlwaysGammaSpace = true;
            var cs = go.GetComponent<CanvasScaler>();
            cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            cs.referenceResolution = new Vector2(1920, 1080);
            cs.matchWidthOrHeight = 1;
            Raiz = (RectTransform)go.transform;
            if (!UnityEngine.Object.FindFirstObjectByType<EventSystem>())
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule)).transform.SetParent(pai, false);
        }

        public void Atualizar()
        {
            foreach (var (m, rt) in _formas)
            {
                if (!m || !rt) continue;
                var r = rt.rect;
                m.SetVector("_Tam", new Vector4(r.width, r.height, 0, 0));
            }
        }

        public static RectTransform Rt(GameObject go, Transform pai, Vector2 ancora, Vector2 pivo, Vector2 pos, Vector2 tam)
        {
            var rt = go.GetComponent<RectTransform>();
            if (!rt) rt = go.AddComponent<RectTransform>();
            rt.SetParent(pai, false);
            rt.anchorMin = rt.anchorMax = ancora;
            rt.pivot = pivo;
            rt.anchoredPosition = pos;
            rt.sizeDelta = tam;
            return rt;
        }

        public static void Esticar(RectTransform rt, float margem = 0)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(margem, margem); rt.offsetMax = new Vector2(-margem, -margem);
        }

        public GameObject Vazio(Transform pai, string nome)
        {
            var go = new GameObject(nome, typeof(RectTransform));
            Esticar(Rt(go, pai, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, Vector2.zero));
            return go;
        }

        public Image Forma(Transform pai, string nome, Vector2 ancora, Vector2 pivo, Vector2 pos, Vector2 tam, Color cor,
                           float raio = 18, float labio = 0, bool clicavel = false)
        {
            var go = new GameObject(nome, typeof(RectTransform), typeof(Image));
            var rt = Rt(go, pai, ancora, pivo, pos, tam);
            var img = go.GetComponent<Image>();
            var m = new Material(_shader);
            m.SetFloat("_Raio", raio);
            m.SetFloat("_Labio", labio);
            m.SetVector("_Tam", new Vector4(tam.x, tam.y, 0, 0));
            img.material = m;
            img.color = cor;
            img.raycastTarget = clicavel;
            _formas.Add((m, rt));
            return img;
        }

        /// <summary>Barra que enche (força vertical, experiência horizontal).</summary>
        public Image Barra(Transform pai, string nome, Vector2 ancora, Vector2 pivo, Vector2 pos, Vector2 tam, bool horizontal,
                           Color fundo, Color cheio, Color cheioFim, float raio = 14)
        {
            var img = Forma(pai, nome, ancora, pivo, pos, tam, fundo, raio);
            img.material.SetFloat("_Nivel", 0);
            img.material.SetFloat("_Horizontal", horizontal ? 1 : 0);
            img.material.SetColor("_CorBarra", cheio);
            img.material.SetColor("_CorBarra2", cheioFim);
            return img;
        }

        public Text Texto(Transform pai, string nome, string texto, int tamanho, Color cor, TextAnchor alinhar,
                          Vector2 ancora, Vector2 pivo, Vector2 pos, Vector2 tam, bool forte = false)
        {
            var go = new GameObject(nome, typeof(RectTransform), typeof(Text));
            Rt(go, pai, ancora, pivo, pos, tam);
            var t = go.GetComponent<Text>();
            t.font = forte ? _forte : _normal;
            t.text = texto;
            t.fontSize = tamanho;
            t.color = cor;
            t.alignment = alinhar;
            t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        public enum Estilo { Primario, Secundario, Discreto }

        public Button Botao(Transform pai, string nome, string rotulo, Vector2 ancora, Vector2 pivo, Vector2 pos, Vector2 tam,
                            Action aoClicar, Estilo estilo = Estilo.Secundario, int tamanhoTexto = 32)
        {
            Color fundo = estilo == Estilo.Primario ? Ambar : estilo == Estilo.Secundario ? Superficie : Carvao;
            Color texto = estilo == Estilo.Primario ? AmbarEscuro : Creme;
            var img = Forma(pai, nome, ancora, pivo, pos, tam, fundo, Mathf.Min(20, tam.y / 2), 7, true);
            var b = img.gameObject.AddComponent<Button>();
            var cores = b.colors;
            cores.normalColor = Color.white; cores.highlightedColor = new Color(1.06f, 1.06f, 1.06f);
            cores.pressedColor = new Color(.82f, .82f, .82f); cores.selectedColor = Color.white; cores.fadeDuration = .06f;
            b.colors = cores;
            b.onClick.AddListener(() => aoClicar());
            var t = Texto(img.transform, "Rotulo", rotulo, tamanhoTexto, texto, TextAnchor.MiddleCenter, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, 3), tam, true);
            Esticar(t.rectTransform);
            t.rectTransform.offsetMin = new Vector2(8, 10);
            return b;
        }

        public Image Disco(Transform pai, string nome, Vector2 ancora, Vector2 pos, float diametro, Color cor)
        {
            var go = new GameObject(nome, typeof(RectTransform), typeof(Image));
            Rt(go, pai, ancora, new Vector2(.5f, .5f), pos, new Vector2(diametro, diametro));
            var img = go.GetComponent<Image>();
            img.sprite = Circulo;
            img.color = cor;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>Bolinha do placar: lisa = disco de cor; listrada = disco branco com faixa de cor.</summary>
        public Image Bolinha(Transform pai, string nome, Vector2 ancora, Vector2 pos, float d, Color cor, bool listrada)
        {
            var b = Disco(pai, nome, ancora, pos, d, listrada ? new Color(.95f, .94f, .9f) : cor);
            if (listrada)
            {
                var faixa = Forma(b.transform, "Faixa", new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(d * .92f, d * .46f), cor, d * .2f);
                faixa.raycastTarget = false;
            }
            return b;
        }

        /// <summary>Moeda: disco dourado com um aro mais escuro.</summary>
        public Image Moedinha(Transform pai, Vector2 ancora, Vector2 pos, float d)
        {
            var m = Disco(pai, "Moeda", ancora, pos, d, Hex(0xBA7517));
            Disco(m.transform, "Face", new Vector2(.5f, .5f), Vector2.zero, d * .76f, Moeda);
            return m;
        }
    }
}
