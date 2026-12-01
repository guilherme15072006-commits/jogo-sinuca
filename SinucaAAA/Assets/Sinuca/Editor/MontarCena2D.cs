using System.IO;
using Sinuca.Core;
using Sinuca.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Sinuca.EditorTools
{
    /// <summary>
    /// Cena 2D para celular deitado (estilo "clube clássico flat"): mesa de bola 8 e de sinuca desenhadas a partir das
    /// medidas da física (ferramentas/arte_flat.py → arte2d/), 16 bolas com o shader Bola2D (números e listras),
    /// sombras, taco, linhas de mira e marcas para cantar a caçapa da 8.
    ///     Unity -batchmode -executeMethod Sinuca.EditorTools.MontarCena2D.Tudo
    /// </summary>
    public static class MontarCena2D
    {
        const string Arte = "Assets/Sinuca/Arte2D";
        const string Cena = "Assets/Sinuca/Cenas/Mesa2D.unity";
        static string ArteFora => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "arte2d"));
        const float PxPorMetroMesa = 4096f / 3.2f;
        const float ComprimentoTaco = 1.45f;

        [MenuItem("Sinuca/2D/Montar cena 2D")]
        public static void Tudo()
        {
            Directory.CreateDirectory(Arte);
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;

            // mesa e taco realistas (modelos do Ateliê renderizados de cima): a mesma mesa serve às duas modalidades
            var mesaPool = Sprite("mesa.png", PxPorMetroMesa, new Vector2(.5f, .5f));
            var mesaSinuca = mesaPool;
            var taco = Sprite("taco.png", 4096f / (ComprimentoTaco * 1.01f), new Vector2(.5f + .5f / 1.01f, .5f), comprimir: false);
            var sombra = SpriteGerado("sombra.png", 128, (x, y) =>
            {
                float d = Mathf.Sqrt(x * x + y * y);
                return new Color(0, 0, 0, Mathf.Clamp01(1 - Mathf.SmoothStep(0.45f, 1f, d)) * 0.55f);
            }, 128f / (2 * 0.027f * 1.35f));
            var anel = SpriteGerado("anel.png", 256, (x, y) =>
            {
                float d = Mathf.Sqrt(x * x + y * y);
                return new Color(1, 1, 1, Mathf.Clamp01(1 - Mathf.Abs(d - 0.93f) / 0.05f) * 0.85f);
            }, 256f);
            var anelGrosso = SpriteGerado("anel_grosso.png", 256, (x, y) =>
            {
                float d = Mathf.Sqrt(x * x + y * y);
                return new Color(1, 1, 1, Mathf.Clamp01(1 - Mathf.Abs(d - 0.85f) / 0.12f));
            }, 256f);
            var circulo = TexturaGerada("disco_hud.png", 128, (x, y) =>
            {
                float d = Mathf.Sqrt(x * x + y * y);
                return new Color(1, 1, 1, Mathf.Clamp01((1 - d) * 40f));
            });
            var numeros = Textura("numeros.png");

            // um material por sprite, com a textura no próprio material (o SRP Batcher ignora a textura por bloco)
            Material MatSprite(string nome, Sprite sp)
            {
                var c = $"{Arte}/Sprite_{nome}.mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(c);
                if (!m) { m = new Material(Shader.Find("Sprites/Default")); AssetDatabase.CreateAsset(m, c); }
                m.mainTexture = sp.texture;
                EditorUtility.SetDirty(m);
                return m;
            }
            var linhaMat = AssetDatabase.LoadAssetAtPath<Material>(Arte + "/Linha.mat");
            if (!linhaMat) { linhaMat = new Material(Shader.Find("Sprites/Default")); AssetDatabase.CreateAsset(linhaMat, Arte + "/Linha.mat"); }

            Directory.CreateDirectory("Assets/Sinuca/Cenas");
            var cena = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.orthographic = true;
            cam.orthographicSize = 0.95f;
            cam.transform.position = new Vector3(0, 0, -10);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.055f, .045f, .04f);
            cam.nearClipPlane = 0.1f; cam.farClipPlane = 50;
            var cd = cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            cd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            cam.gameObject.AddComponent<AudioListener>();

            var mesa = new GameObject("Mesa").AddComponent<SpriteRenderer>();
            mesa.sprite = mesaPool;
            mesa.sharedMaterial = MatSprite("mesa", mesaPool);
            mesa.sortingOrder = 0;

            var jogo = new GameObject("Jogo").AddComponent<Jogo2D>();
            jogo.Camera = cam;
            jogo.SpriteMesa = mesa;
            jogo.MesaPool = mesaPool;
            jogo.MesaSinuca = mesaSinuca;
            jogo.TexCirculo = circulo;
            jogo.Numeros = numeros;
            jogo.ShaderVidro = Shader.Find("Sinuca/UIVidro");
            jogo.ShaderLiquido = Shader.Find("Sinuca/UILiquido");
            jogo.ShaderBola = Shader.Find("Sinuca/UIBola");     // placar e trilho das encaçapadas
            jogo.ShaderAnel = Shader.Find("Sinuca/UIAnel");     // relógio da vez
            jogo.MesaDesfocada = Desfocar("mesa.png", "mesa_desfocada.png", 512, 288, 6, 3);
            jogo.FonteNormal = AssetDatabase.LoadAssetAtPath<Font>("Assets/Sinuca/Fontes/Manrope-Medium.ttf");
            jogo.FonteForte = AssetDatabase.LoadAssetAtPath<Font>("Assets/Sinuca/Fontes/Manrope-Bold.ttf");
            jogo.FonteSerif = AssetDatabase.LoadAssetAtPath<Font>("Assets/Sinuca/Fontes/Cormorant-SemiBold.ttf");

            var sh = Shader.Find("Sinuca/Bola2D");
            var matSombra = MatSprite("sombra", sombra);
            for (int i = 0; i < 16; i++)
            {
                var s = new GameObject("Sombra" + i).AddComponent<SpriteRenderer>();
                s.sprite = sombra; s.sortingOrder = 1; s.sharedMaterial = matSombra;
                jogo.Sombras[i] = s.transform;

                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                q.name = "Bola" + i;
                Object.DestroyImmediate(q.GetComponent<Collider>());
                var caminho = $"{Arte}/Bola2D_{i}.mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(caminho);
                if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, caminho); }
                m.shader = sh;
                m.SetTexture("_Numeros", numeros);
                EditorUtility.SetDirty(m);
                var mr = q.GetComponent<MeshRenderer>();
                mr.sharedMaterial = m;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                q.transform.localScale = Vector3.one * 0.062f;
                jogo.Bolas[i] = q.transform;
            }

            var tacoGo = new GameObject("Taco").AddComponent<SpriteRenderer>();
            tacoGo.sprite = taco; tacoGo.sortingOrder = 5;
            tacoGo.sharedMaterial = MatSprite("taco", taco);
            jogo.Taco = tacoGo;

            LineRenderer Linha(string nome, Color cor, float largura)
            {
                var lr = new GameObject(nome).AddComponent<LineRenderer>();
                lr.sharedMaterial = linhaMat;
                lr.widthMultiplier = largura;
                lr.startColor = lr.endColor = cor;
                lr.numCapVertices = 4;
                lr.sortingOrder = 3;
                lr.useWorldSpace = true;
                return lr;
            }
            jogo.Guia = Linha("Guia", new Color(1, 1, 1, .8f), 0.0035f);
            jogo.GuiaVisada = Linha("GuiaVisada", Color.white, 0.0035f);
            jogo.GuiaBranca = Linha("GuiaBranca", new Color(1, 1, 1, .5f), 0.0025f);
            var fantasma = new GameObject("Fantasma").AddComponent<SpriteRenderer>();
            fantasma.sprite = anel; fantasma.sortingOrder = 4; fantasma.sharedMaterial = MatSprite("anel", anel);
            jogo.Fantasma = fantasma.transform;
            var matAnelGrosso = MatSprite("anel_grosso", anelGrosso);
            for (int k = 0; k < 6; k++)
            {
                var mc = new GameObject("MarcaCacapa" + k).AddComponent<SpriteRenderer>();
                mc.sprite = anelGrosso; mc.sortingOrder = 6; mc.sharedMaterial = matAnelGrosso;
                mc.gameObject.SetActive(false);
                jogo.MarcasCacapa[k] = mc;
            }

            EditorSceneManager.SaveScene(cena, Cena);
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(Cena, true),
                new EditorBuildSettingsScene("Assets/Sinuca/Cenas/Salao.unity", false),
            };
            AssetDatabase.SaveAssets();
            Debug.Log("[Sinuca] cena 2D: " + Cena);
        }

        static Sprite Sprite(string arquivo, float ppu, Vector2 pivo, bool comprimir = true)
        {
            var dst = $"{Arte}/{arquivo}";
            File.Copy(Path.Combine(ArteFora, arquivo), dst, true);
            AssetDatabase.ImportAsset(dst);
            var ti = (TextureImporter)AssetImporter.GetAtPath(dst);
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.spritePixelsPerUnit = ppu;
            var ts = new TextureImporterSettings();
            ti.ReadTextureSettings(ts);
            ts.spriteAlignment = (int)SpriteAlignment.Custom;
            ts.spritePivot = pivo;
            ts.spriteMeshType = SpriteMeshType.FullRect;
            ti.SetTextureSettings(ts);
            ti.maxTextureSize = 4096;
            ti.mipmapEnabled = true;
            ti.textureCompression = comprimir ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Uncompressed;
            ti.alphaIsTransparency = true;
            ti.filterMode = FilterMode.Trilinear;
            ti.anisoLevel = 4;
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(dst);
        }

        static Texture2D Textura(string arquivo)
        {
            var dst = $"{Arte}/{arquivo}";
            File.Copy(Path.Combine(ArteFora, arquivo), dst, true);
            AssetDatabase.ImportAsset(dst);
            var ti = (TextureImporter)AssetImporter.GetAtPath(dst);
            ti.textureType = TextureImporterType.Default;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(dst);
        }

        /// <summary>Mesa reduzida e desfocada (caixa separável, várias passadas): o "atrás" do vidro fosco.</summary>
        static Texture2D Desfocar(string origem, string arquivo, int w, int h, int raio, int passadas)
        {
            var src = new Texture2D(2, 2);
            src.LoadImage(File.ReadAllBytes(Path.Combine(ArteFora, origem)));
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[y * w + x] = src.GetPixelBilinear((x + .5f) / w, (y + .5f) / h);
            Object.DestroyImmediate(src);
            var tmp = new Color[w * h];
            for (int k = 0; k < passadas; k++)
            {
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        Color s = default; int n = 0;
                        for (int d = -raio; d <= raio; d++) { s += px[y * w + Mathf.Clamp(x + d, 0, w - 1)]; n++; }
                        tmp[y * w + x] = s / n;
                    }
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        Color s = default; int n = 0;
                        for (int d = -raio; d <= raio; d++) { s += tmp[Mathf.Clamp(y + d, 0, h - 1) * w + x]; n++; }
                        px[y * w + x] = s / n;
                    }
            }
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.SetPixels(px); t.Apply();
            var dst = $"{Arte}/{arquivo}";
            File.WriteAllBytes(dst, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(dst);
            var ti = (TextureImporter)AssetImporter.GetAtPath(dst);
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(dst);
        }

        static Texture2D TexturaGerada(string arquivo, int n, System.Func<float, float, Color> f)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    t.SetPixel(x, y, f((x + .5f) / n * 2 - 1, (y + .5f) / n * 2 - 1));
            t.Apply();
            var dst = $"{Arte}/{arquivo}";
            File.WriteAllBytes(dst, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(dst);
            var ti = (TextureImporter)AssetImporter.GetAtPath(dst);
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = true;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(dst);
        }

        static Sprite SpriteGerado(string arquivo, int n, System.Func<float, float, Color> f, float ppu)
        {
            TexturaGerada(arquivo, n, f);
            var dst = $"{Arte}/{arquivo}";
            var ti = (TextureImporter)AssetImporter.GetAtPath(dst);
            ti.textureType = TextureImporterType.Sprite;
            ti.spritePixelsPerUnit = ppu;
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(dst);
        }
    }
}
