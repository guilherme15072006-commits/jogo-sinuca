using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Sinuca.Game
{
    /// <summary>
    /// Kit de interface "Liquid Gold Glass" (a identidade do Áurea) em uGUI, montado por código:
    /// painéis de vidro fosco com borda dourada (shader UIVidro), tubo de ouro líquido (UILiquido), textos em
    /// Manrope/Cormorant e botões de vidro. Cores e raios vêm dos tokens do Áurea.
    /// </summary>
    public sealed class Vidro
    {
        // tokens do Áurea
        public static readonly Color Ouro100 = Hex(0xFFF4CC), Ouro200 = Hex(0xF5D77A), Ouro400 = Hex(0xD4AF37), Ouro600 = Hex(0x8C6A1C);
        public static readonly Color Tinta900 = Hex(0x07070A), Claro = Hex(0xFAF7EE), TextoFraco = new Color(.98f, .97f, .93f, .68f);
        public static readonly Color Perigo = Hex(0xFF7A7A), Sucesso = Hex(0x7FE0A8);
        public const float RaioSm = 14, RaioMd = 22, RaioLg = 32;

        public readonly Canvas Canvas;
        public readonly RectTransform Raiz;
        readonly Shader _vidro, _liquido;
        readonly Texture _fundo;
        readonly Font _sans, _sansForte, _serif;
        readonly List<(Material m, RectTransform rt)> _vidros = new List<(Material, RectTransform)>();
        public Sprite Circulo;

        static Color Hex(int h) => new Color(((h >> 16) & 255) / 255f, ((h >> 8) & 255) / 255f, (h & 255) / 255f);

        public Vidro(Transform pai, Shader vidro, Shader liquido, Texture fundo, Font sans, Font sansForte, Font serif, Texture2D circulo)
        {
            _vidro = vidro; _liquido = liquido; _fundo = fundo; _sans = sans; _sansForte = sansForte; _serif = serif;
            if (circulo) Circulo = Sprite.Create(circulo, new Rect(0, 0, circulo.width, circulo.height), new Vector2(.5f, .5f));
            var go = new GameObject("Interface", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(pai, false);
            Canvas = go.GetComponent<Canvas>();
            Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            Canvas.sortingOrder = 10;
            var cs = go.GetComponent<CanvasScaler>();
            cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            cs.referenceResolution = new Vector2(1920, 1080);
            cs.matchWidthOrHeight = 1;
            Raiz = (RectTransform)go.transform;
            if (!UnityEngine.Object.FindFirstObjectByType<EventSystem>())
            {
                var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                es.transform.SetParent(pai, false);
            }
        }

        /// <summary>Atualiza o que o vidro "vê" atrás (mapa tela → imagem desfocada da mesa) e a luz especular.</summary>
        public void Atualizar(Camera cam, Vector2 luz, float larguraImagemMesa, float alturaImagemMesa)
        {
            float tam = cam.orthographicSize, asp = cam.aspect;
            var st = new Vector4(2 * tam * asp / larguraImagemMesa, 2 * tam / alturaImagemMesa,
                                 0.5f - tam * asp / larguraImagemMesa, 0.5f - tam / alturaImagemMesa);
            foreach (var (m, rt) in _vidros)
            {
                if (!m || !rt) continue;
                m.SetVector("_FundoST", st);
                m.SetVector("_Luz", luz);
                var r = rt.rect;
                m.SetVector("_Tam", new Vector4(r.width, r.height, 0, 0));
            }
        }

        // ------------------------------------------------------------------ construtores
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

        public Image Painel(Transform pai, string nome, Vector2 ancora, Vector2 pivo, Vector2 pos, Vector2 tam,
                            float raio = RaioMd, float ouro = 0, float tinta = .07f, bool clicavel = false)
        {
            var go = new GameObject(nome, typeof(RectTransform), typeof(Image));
            var rt = Rt(go, pai, ancora, pivo, pos, tam);
            var img = go.GetComponent<Image>();
            var m = new Material(_vidro);
            m.SetTexture("_Fundo", _fundo);
            m.SetFloat("_Raio", raio);
            m.SetFloat("_Ouro", ouro);
            m.SetColor("_Tinta", new Color(1, 1, 1, tinta));
            img.material = m;
            img.raycastTarget = clicavel;
            _vidros.Add((m, rt));
            return img;
        }

        public Image Liquido(Transform pai, string nome, Vector2 ancora, Vector2 pivo, Vector2 pos, Vector2 tam)
        {
            var go = new GameObject(nome, typeof(RectTransform), typeof(Image));
            Rt(go, pai, ancora, pivo, pos, tam);
            var img = go.GetComponent<Image>();
            var m = new Material(_liquido);
            m.SetVector("_Tam", new Vector4(tam.x, tam.y, 0, 0));
            img.material = m;
            img.raycastTarget = false;
            return img;
        }

        public Text Texto(Transform pai, string nome, string texto, int tamanho, Color cor, TextAnchor alinhar,
                          Vector2 ancora, Vector2 pivo, Vector2 pos, Vector2 tam, bool forte = false, bool serif = false)
        {
            var go = new GameObject(nome, typeof(RectTransform), typeof(Text));
            Rt(go, pai, ancora, pivo, pos, tam);
            var t = go.GetComponent<Text>();
            t.font = serif ? _serif : forte ? _sansForte : _sans;
            t.text = texto;
            t.fontSize = tamanho;
            t.color = cor;
            t.alignment = alinhar;
            t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            var sombra = go.AddComponent<Shadow>();
            sombra.effectColor = new Color(0, 0, 0, .45f);
            sombra.effectDistance = new Vector2(0, -2);
            return t;
        }

        public Button Botao(Transform pai, string nome, string rotulo, Vector2 ancora, Vector2 pivo, Vector2 pos, Vector2 tam,
                            Action aoClicar, bool ouro = false, int tamanhoTexto = 34)
        {
            var img = Painel(pai, nome, ancora, pivo, pos, tam, Mathf.Min(RaioLg, tam.y / 2), ouro ? 1 : 0, ouro ? .1f : .09f, true);
            var b = img.gameObject.AddComponent<Button>();
            var cores = b.colors;
            cores.normalColor = Color.white;
            cores.highlightedColor = new Color(1.1f, 1.08f, 1f);
            cores.pressedColor = new Color(.8f, .78f, .7f);
            cores.fadeDuration = .08f;
            b.colors = cores;
            b.onClick.AddListener(() => aoClicar());
            var t = Texto(img.transform, "Rotulo", rotulo, tamanhoTexto, ouro ? Ouro100 : Claro, TextAnchor.MiddleCenter,
                          new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, tam, forte: true);
            Esticar(t.rectTransform);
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

        public void Acender(Image painel, float aceso) { if (painel && painel.material) painel.material.SetFloat("_Aceso", aceso); }
        public void Opacidade(Image painel, float a) { if (painel && painel.material) painel.material.SetFloat("_Opacidade", a); }
    }
}
