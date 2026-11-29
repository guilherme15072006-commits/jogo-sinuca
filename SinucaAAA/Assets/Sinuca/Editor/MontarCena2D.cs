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
    /// Cena 2D para celular deitado: só a mesa na tela (imagem renderizada do modelo do Ateliê), bolas com o shader
    /// Bola2D, sombras, taco, linhas de mira. Arte em Sinuca/arte2d (saída de ferramentas/render_topo.py).
    ///     Unity -batchmode -executeMethod Sinuca.EditorTools.MontarCena2D.Tudo
    /// </summary>
    public static class MontarCena2D
    {
        const string Arte = "Assets/Sinuca/Arte2D";
        const string Cena = "Assets/Sinuca/Cenas/Mesa2D.unity";
        static string ArteFora => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "arte2d"));

        // escalas das imagens (ver render_topo.py)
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

            var mesa = Sprite("mesa.png", PxPorMetroMesa, new Vector2(.5f, .5f));
            var taco = Sprite("taco.png", 4096f / (ComprimentoTaco * 1.01f), new Vector2(.5f + .5f / 1.01f, .5f), comprimir: false);
            var sombra = SpriteGerado("sombra.png", 128, (x, y) =>
            {
                float d = Mathf.Sqrt(x * x + y * y);
                float a = Mathf.Clamp01(1 - Mathf.SmoothStep(0.45f, 1f, d)) * 0.55f;
                return new Color(0, 0, 0, a);
            }, 128f / (2 * 0.027f * 1.35f));
            var anel = SpriteGerado("anel.png", 256, (x, y) =>
            {
                float d = Mathf.Sqrt(x * x + y * y);
                float a = Mathf.Clamp01(1 - Mathf.Abs(d - 0.93f) / 0.05f);
                return new Color(1, 1, 1, a * 0.85f);
            }, 256f);
            var discoHud = TexturaGerada("disco_hud.png", 128, (x, y) =>
            {
                float d = Mathf.Sqrt(x * x + y * y);
                float a = Mathf.Clamp01((1 - d) * 40f);
                float luz = Mathf.Lerp(1.15f, .7f, Mathf.Clamp01((x * .5f - y * .6f + 1) / 2));
                return new Color(luz, luz, luz, a);
            });

            var sh = Shader.Find("Sinuca/Bola2D");
            // material de sprite que funciona no renderizador 3D do URP (o padrão de sprite do URP 2D desenha errado)
            var linhaMat = AssetDatabase.LoadAssetAtPath<Material>(Arte + "/Linha.mat");
            if (!linhaMat) { linhaMat = new Material(Shader.Find("Sprites/Default")); AssetDatabase.CreateAsset(linhaMat, Arte + "/Linha.mat"); }
            // um material por sprite, com a textura no próprio material: o SRP Batcher ignora a textura que o
            // SpriteRenderer passa por bloco de propriedades e desenharia todos com a mesma imagem
            Material MatSprite(string nome, Sprite sp)
            {
                var c = $"{Arte}/Sprite_{nome}.mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(c);
                if (!m) { m = new Material(Shader.Find("Sprites/Default")); AssetDatabase.CreateAsset(m, c); }
                m.mainTexture = sp.texture;
                EditorUtility.SetDirty(m);
                return m;
            }
            var matMesa = MatSprite("mesa", mesa);
            var matTaco = MatSprite("taco", taco);
            var matSombra = MatSprite("sombra", sombra);
            var matAnel = MatSprite("anel", anel);

            Directory.CreateDirectory("Assets/Sinuca/Cenas");
            var cena = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.orthographic = true;
            cam.orthographicSize = 0.85f;
            cam.transform.position = new Vector3(0, 0, -10);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.055f, .045f, .04f);
            cam.nearClipPlane = 0.1f; cam.farClipPlane = 50;
            var cd = cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            cd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            cam.gameObject.AddComponent<AudioListener>();

            var mesaGo = new GameObject("Mesa").AddComponent<SpriteRenderer>();
            mesaGo.sprite = mesa;
            mesaGo.sortingOrder = 0;
            mesaGo.sharedMaterial = matMesa;

            var jogo = new GameObject("Jogo").AddComponent<Jogo2D>();
            jogo.Camera = cam;
            jogo.TexBolaHud = discoHud;
            // interface de vidro e ouro líquido (identidade do Áurea)
            jogo.ShaderVidro = Shader.Find("Sinuca/UIVidro");
            jogo.ShaderLiquido = Shader.Find("Sinuca/UILiquido");
            jogo.MesaDesfocada = Desfocar("mesa.png", "mesa_desfocada.png", 512, 288, 6, 3);
            jogo.FonteSans = AssetDatabase.LoadAssetAtPath<Font>("Assets/Sinuca/Fontes/Manrope-Medium.ttf");
            jogo.FonteSansForte = AssetDatabase.LoadAssetAtPath<Font>("Assets/Sinuca/Fontes/Manrope-Bold.ttf");
            jogo.FonteSerif = AssetDatabase.LoadAssetAtPath<Font>("Assets/Sinuca/Fontes/Cormorant-SemiBold.ttf");
            for (int i = 0; i < 8; i++)
            {
                var s = new GameObject("Sombra_" + Bolas.Nome[i]).AddComponent<SpriteRenderer>();
                s.sprite = sombra; s.sortingOrder = 1; s.sharedMaterial = matSombra;
                jogo.Sombras[i] = s.transform;

                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                q.name = "Bola_" + Bolas.Nome[i];
                Object.DestroyImmediate(q.GetComponent<Collider>());
                var caminho = $"{Arte}/Bola2D_{Bolas.Nome[i]}.mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(caminho);
                if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, caminho); }
                m.shader = sh;
                m.SetColor("_Cor", Jogo2D.CorBola(i));
                m.SetFloat("_ComPinta", i == 0 ? 0 : 1);
                m.SetFloat("_Pinta", .91f);
                EditorUtility.SetDirty(m);
                var mr = q.GetComponent<MeshRenderer>();
                mr.sharedMaterial = m;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                q.transform.localScale = Vector3.one * 0.054f;
                jogo.Bolas[i] = q.transform;
            }

            var tacoGo = new GameObject("Taco").AddComponent<SpriteRenderer>();
            tacoGo.sprite = taco; tacoGo.sortingOrder = 5;
            tacoGo.sharedMaterial = matTaco;
            jogo.Taco = tacoGo.transform;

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
            jogo.Guia = Linha("Guia", new Color(1, 1, 1, .75f), 0.003f);
            jogo.GuiaVisada = Linha("GuiaVisada", Color.white, 0.003f);
            jogo.GuiaBranca = Linha("GuiaBranca", new Color(1, 1, 1, .45f), 0.002f);
            var fantasma = new GameObject("Fantasma").AddComponent<SpriteRenderer>();
            fantasma.sprite = anel; fantasma.sortingOrder = 4; fantasma.sharedMaterial = matAnel;
            jogo.Fantasma = fantasma.transform;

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

        /// <summary>Mesa reduzida e desfocada (caixa separável, várias passadas ≈ gaussiana): o "atrás" do vidro fosco.</summary>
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
                        for (int d = -raio; d <= raio; d++) { int xx = Mathf.Clamp(x + d, 0, w - 1); s += px[y * w + xx]; n++; }
                        tmp[y * w + x] = s / n;
                    }
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        Color s = default; int n = 0;
                        for (int d = -raio; d <= raio; d++) { int yy = Mathf.Clamp(y + d, 0, h - 1); s += tmp[yy * w + x]; n++; }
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

        /// <summary>Foto de celular deitado (2400×1080) com as bolas nas marcas, para conferir o visual.</summary>
        [MenuItem("Sinuca/2D/Foto da cena 2D")]
        public static void Foto()
        {
            EditorSceneManager.OpenScene(Cena);
            var jogo = Object.FindFirstObjectByType<Jogo2D>();
            var cam = jogo.Camera;
            var e = new EspecMesa();
            int w = 2400, h = 1080;
            float aspecto = (float)w / h;
            cam.orthographicSize = Mathf.Max(1.62f / 2 * 1.06f, 2.89f / 2 * 1.04f / aspecto);
            float R = (float)e.RaioBola;
            for (int i = 0; i < 8; i++)
            {
                var p = i == 0 ? new V2(0.06, e.YLinhaFundo - 0.12) : e.Marca(i);
                var t = Jogo2D.Tela(p);
                jogo.Bolas[i].position = new Vector3(t.x, t.y, -0.1f);
                jogo.Bolas[i].localScale = new Vector3(2 * R, 2 * R, 1);
                jogo.Bolas[i].GetComponent<Renderer>().sharedMaterial.SetMatrix("_Rot", Matrix4x4.Rotate(Quaternion.Euler(60 + i * 23, i * 41, 0)));
                jogo.Sombras[i].position = new Vector3(t.x + R * .18f, t.y - R * .22f, -0.05f);
            }
            // taco mirando a vermelha
            var b0 = jogo.Bolas[0].position;
            var dir = (jogo.Bolas[1].position - b0); dir.z = 0; dir.Normalize();
            jogo.Taco.position = b0 - dir * (R + 0.05f) + new Vector3(0, 0, -0.1f);
            jogo.Taco.rotation = Quaternion.FromToRotation(Vector3.right, dir);
            jogo.Guia.positionCount = 2;
            jogo.Guia.SetPosition(0, b0); jogo.Guia.SetPosition(1, jogo.Bolas[1].position - dir * 2 * R);
            jogo.Fantasma.position = jogo.Bolas[1].position - dir * 2 * R;
            jogo.Fantasma.localScale = Vector3.one * 2 * R;
            jogo.GuiaVisada.enabled = false; jogo.GuiaBranca.enabled = false;

            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            var saida = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "capturas"));
            Directory.CreateDirectory(saida);
            File.WriteAllBytes(Path.Combine(saida, "foto_2d.png"), tex.EncodeToPNG());
            cam.targetTexture = null; RenderTexture.active = null;
            Debug.Log("[Sinuca] foto 2D: " + Path.Combine(saida, "foto_2d.png"));
        }
    }
}
