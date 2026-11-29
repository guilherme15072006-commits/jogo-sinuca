using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Sinuca.EditorTools
{
    /// <summary>
    /// Traz modelos do Ateliê 3D (fábrica do Vaquejada: Vaquejada/Tools/Atelie/saida/&lt;nome&gt;_vN) para a Sinuca:
    ///   • FBX com LODs (_LOD0.._LOD2) → prefab com LODGroup;
    ///   • texturas assadas (cor, normal, ORM do glTF) → material URP Lit;
    ///   • o pano (material "pano_sinuca", que o Ateliê não assa) → material de pano do jogo, com fibra própria.
    /// Pega sempre a versão mais nova que passou nos portões (resultado.json).
    /// </summary>
    public static class ImportarAtelie
    {
        public const string Saida = @"C:\Users\Leonardo\Desktop\Vaquejada\Tools\Atelie\saida";
        const string Destino = "Assets/Sinuca/Modelos";

        [MenuItem("Sinuca/Ateliê/Importar mesa de sinuca")]
        public static void Mesa() => Importar("mesa_sinuca");

        /// <summary>Pasta da versão mais nova aprovada nos portões (ou null).</summary>
        public static string VersaoMaisNova(string nome)
        {
            if (!Directory.Exists(Saida)) return null;
            return Directory.GetDirectories(Saida, nome + "_v*")
                .Select(d => (d, v: int.TryParse(Path.GetFileName(d).Substring(nome.Length + 2), out var n) ? n : -1))
                .Where(x => x.v >= 0 && File.Exists(Path.Combine(x.d, nome + ".fbx")) && Aprovado(x.d))
                .OrderByDescending(x => x.v).Select(x => x.d).FirstOrDefault();
        }

        static bool Aprovado(string pasta)
        {
            var r = Path.Combine(pasta, "resultado.json");
            if (!File.Exists(r)) return false;
            var txt = File.ReadAllText(r);
            // "jogo": {... "portoes": {... "aprovado": true ...}}: basta não haver reprovação no relatório do jogo
            int i = txt.IndexOf("\"jogo\"", StringComparison.Ordinal);
            return i >= 0 && txt.IndexOf("\"aprovado\": true", i, StringComparison.Ordinal) >= 0;
        }

        public static GameObject Importar(string nome)
        {
            var src = VersaoMaisNova(nome);
            if (src == null) { Debug.LogError($"[Sinuca] nenhuma versão aprovada de {nome} em {Saida}"); return null; }
            if (nome == "mesa_sinuca" && !MedidasBatem(File.ReadAllText(Path.Combine(src, "resultado.json")))) return null;
            string pasta = $"{Destino}/{nome}";
            string texDir = $"{pasta}/Texturas";
            Directory.CreateDirectory(texDir);
            string dst = $"{pasta}/{nome}.fbx";
            File.Copy(Path.Combine(src, nome + ".fbx"), dst, true);
            foreach (var f in Directory.GetFiles(Path.Combine(src, "texturas"), "*.png"))
                File.Copy(f, Path.Combine(texDir, Path.GetFileName(f)), true);
            File.Copy(Path.Combine(src, "resultado.json"), $"{pasta}/resultado_atelie.json", true);
            AssetDatabase.Refresh();

            string cor = $"{texDir}/{nome}_cor.png", nor = $"{texDir}/{nome}_normal.png", orm = $"{texDir}/{nome}_orm.png";
            Ajustar(cor, t => { t.sRGBTexture = true; t.maxTextureSize = 2048; t.anisoLevel = 8; });
            Ajustar(nor, t => { t.textureType = TextureImporterType.NormalMap; t.maxTextureSize = 2048; t.anisoLevel = 8; });
            var (metalSuave, oclusao) = ConverterOrm(orm);

            var imp = (ModelImporter)AssetImporter.GetAtPath(dst);
            imp.globalScale = 1f;
            imp.useFileScale = true;
            imp.bakeAxisConversion = true;
            imp.importAnimation = false;
            imp.animationType = ModelImporterAnimationType.None;
            imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            imp.importCameras = false;
            imp.importLights = false;
            imp.importNormals = ModelImporterNormals.Import;
            imp.importTangents = ModelImporterTangents.CalculateMikk;
            imp.SaveAndReimport();

            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var pbr = CriarMaterial(lit, $"{pasta}/{nome}_PBR.mat", mat =>
            {
                Tex(mat, "_BaseMap", cor);
                mat.SetColor("_BaseColor", Color.white);
                if (Tex(mat, "_BumpMap", nor)) { mat.SetFloat("_BumpScale", 1f); mat.EnableKeyword("_NORMALMAP"); }
                if (Tex(mat, "_MetallicGlossMap", metalSuave))
                {
                    mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                    mat.SetFloat("_Metallic", 1f);
                    mat.SetFloat("_Smoothness", 1f);
                }
                if (Tex(mat, "_OcclusionMap", oclusao)) { mat.SetFloat("_OcclusionStrength", 1f); mat.EnableKeyword("_OCCLUSIONMAP"); }
            });
            var pano = MaterialPano.Obter();
            foreach (var orig in AssetDatabase.LoadAllAssetsAtPath(dst).OfType<Material>())
            {
                var alvo = orig.name.ToLowerInvariant().Contains("pano") ? pano : pbr;
                imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), orig.name), alvo);
            }
            imp.SaveAndReimport();

            var modelo = AssetDatabase.LoadAssetAtPath<GameObject>(dst);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(modelo);
            inst.name = nome;
            var rends = inst.GetComponentsInChildren<Renderer>(true);
            var porNivel = new SortedDictionary<int, List<Renderer>>();
            foreach (var r in rends)
            {
                int k = 0;
                int i = r.name.LastIndexOf("_LOD", StringComparison.Ordinal);
                if (i >= 0 && i + 4 < r.name.Length) int.TryParse(r.name.Substring(i + 4, 1), out k);
                if (!porNivel.ContainsKey(k)) porNivel[k] = new List<Renderer>();
                porNivel[k].Add(r);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            float[] tela = { .25f, .08f, .01f, .002f }; // a mesa é o centro da cena: LOD0 até bem longe
            var lods = porNivel.Select((kv, idx) => new LOD(tela[Mathf.Min(idx, tela.Length - 1)], kv.Value.ToArray())).ToArray();
            var lg = inst.GetComponent<LODGroup>() ?? inst.AddComponent<LODGroup>();
            lg.SetLODs(lods);
            lg.RecalculateBounds();
            GameObjectUtility.SetStaticEditorFlags(inst, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI |
                                                         StaticEditorFlags.ReflectionProbeStatic);
            string prefab = $"{pasta}/{nome}.prefab";
            var p = PrefabUtility.SaveAsPrefabAsset(inst, prefab);
            UnityEngine.Object.DestroyImmediate(inst);
            Debug.Log($"[Sinuca] Ateliê {Path.GetFileName(src)} → {prefab} ({porNivel.Count} LODs, {rends.Length} renderers)");
            return p;
        }

        /// <summary>
        /// A mesa só entra se as medidas de jogo da receita forem as da EspecMesa: senão a bola bateria numa tabela
        /// que não está onde o desenho mostra.
        /// </summary>
        public static bool MedidasBatem(string resultadoJson)
        {
            var e = new Core.EspecMesa();
            var pares = new (string chave, double valor)[]
            {
                ("comprimento_m", e.Comprimento), ("largura_m", e.Largura), ("raio_bola_m", e.RaioBola),
                ("boca_canto_m", e.BocaCanto), ("boca_meio_m", e.BocaMeio), ("profundidade_bico_m", e.ProfundidadeBico),
                ("altura_tabela_m", e.AlturaTabela),
            };
            bool ok = true;
            foreach (var (chave, valor) in pares)
            {
                var m = System.Text.RegularExpressions.Regex.Match(resultadoJson, $"\"{chave}\"\\s*:\\s*([-0-9.eE]+)");
                if (!m.Success || Math.Abs(double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) - valor) > 1e-6)
                {
                    Debug.LogError($"[Sinuca] mesa do Ateliê com {chave} = {(m.Success ? m.Groups[1].Value : "?")}, o jogo usa {valor}");
                    ok = false;
                }
            }
            return ok;
        }

        static void Ajustar(string path, Action<TextureImporter> f)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter t)) return;
            f(t);
            t.SaveAndReimport();
        }

        static bool Tex(Material mat, string prop, string path)
        {
            if (path == null) return false;
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (!t) return false;
            mat.SetTexture(prop, t);
            return true;
        }

        internal static Material CriarMaterial(Shader sh, string path, Action<Material> preencher)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat) { mat = new Material(sh); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = sh;
            preencher(mat);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>ORM do glTF (R oclusão, G rugosidade, B metal) → Unity: metal+suavidade (R, A) e oclusão.</summary>
        static (string, string) ConverterOrm(string ormPath)
        {
            if (!(AssetImporter.GetAtPath(ormPath) is TextureImporter ti)) return (null, null);
            ti.isReadable = true; ti.sRGBTexture = false;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.SaveAndReimport();
            var src = AssetDatabase.LoadAssetAtPath<Texture2D>(ormPath);
            var px = src.GetPixels();
            var ms = new Color[px.Length];
            var oc = new Color[px.Length];
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                ms[i] = new Color(c.b, 0f, 0f, 1f - c.g);
                oc[i] = new Color(c.r, c.r, c.r, 1f);
            }
            string b = Path.Combine(Path.GetDirectoryName(ormPath), Path.GetFileNameWithoutExtension(ormPath)).Replace('\\', '/');
            var r = (Gravar(b + "_metalsuave.png", ms, src.width, src.height, true), Gravar(b + "_oclusao.png", oc, src.width, src.height, false));
            ti.isReadable = false; ti.textureCompression = TextureImporterCompression.Compressed;
            ti.SaveAndReimport();
            return r;
        }

        internal static string Gravar(string path, Color[] px, int w, int h, bool alfa, bool linear = true, bool normal = false)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true, linear);
            t.SetPixels(px); t.Apply();
            File.WriteAllBytes(path, t.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path);
            Ajustar(path, ti =>
            {
                ti.sRGBTexture = !linear;
                if (normal) ti.textureType = TextureImporterType.NormalMap;
                ti.alphaSource = alfa ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
                ti.maxTextureSize = 2048;
                ti.anisoLevel = 8;
                ti.wrapMode = TextureWrapMode.Repeat;
            });
            return path;
        }
    }

    /// <summary>
    /// Pano de sinuca: lã verde com fibra (textura repetível gerada aqui, sem foto de terceiros), leve variação de tom
    /// e normal de trama. Na F3 vira shader próprio com brilho de fibra e direção do pelo.
    /// </summary>
    public static class MaterialPano
    {
        const string Pasta = "Assets/Sinuca/Materiais";
        const int N = 1024;

        public static Material Obter()
        {
            Directory.CreateDirectory(Pasta + "/Pano");
            string corP = Pasta + "/Pano/pano_cor.png", norP = Pasta + "/Pano/pano_normal.png";
            if (!File.Exists(corP) || !File.Exists(norP)) Gerar(corP, norP);
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            return ImportarAtelie.CriarMaterial(lit, Pasta + "/Pano.mat", m =>
            {
                m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(corP));
                m.SetColor("_BaseColor", new Color(.075f, .42f, .19f)); // verde de pano de torneio
                m.SetTextureScale("_BaseMap", new Vector2(4, 4)); // UV do Ateliê em metros: 1 repetição a cada 25 cm
                m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(norP));
                m.SetFloat("_BumpScale", .45f);
                m.EnableKeyword("_NORMALMAP");
                m.SetFloat("_Smoothness", .16f);
                m.SetFloat("_Metallic", 0f);
                m.SetFloat("_SpecularHighlights", 1f);
                m.SetFloat("_EnvironmentReflections", 1f);
            });
        }

        // ruído de valor repetível (periódico em N)
        static float Hash(int x, int y, int p) { x = ((x % p) + p) % p; y = ((y % p) + p) % p; uint h = (uint)(x * 374761393 + y * 668265263); h = (h ^ (h >> 13)) * 1274126177u; return (h ^ (h >> 16)) / (float)uint.MaxValue; }
        static float Ruido(float x, float y, int p)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            float a = Hash(xi, yi, p), b = Hash(xi + 1, yi, p), c = Hash(xi, yi + 1, p), d = Hash(xi + 1, yi + 1, p);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        static void Gerar(string corP, string norP)
        {
            var alt = new float[N * N];
            var cor = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = x / (float)N, v = y / (float)N;
                    // manchas largas (tom do pano), fibra fina e uma leve direção do pelo ao longo de V
                    float manchas = Ruido(u * 4, v * 4, 4) * .6f + Ruido(u * 9, v * 9, 9) * .4f;
                    float fibra = Ruido(u * 256, v * 64, 64) * .55f + Ruido(u * 512, v * 512, 512) * .45f;
                    float h = fibra * .8f + manchas * .2f;
                    alt[y * N + x] = h;
                    float t = .9f + manchas * .14f + (fibra - .5f) * .1f;
                    cor[y * N + x] = new Color(t, t, t, 1);
                }
            var nor = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = alt[y * N + (x + 1) % N] - alt[y * N + (x + N - 1) % N];
                    float dy = alt[((y + 1) % N) * N + x] - alt[((y + N - 1) % N) * N + x];
                    var n = new Vector3(-dx * 2.2f, -dy * 2.2f, 1).normalized;
                    nor[y * N + x] = new Color(n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f, 1);
                }
            ImportarAtelie.Gravar(corP, cor, N, N, false, linear: false);
            ImportarAtelie.Gravar(norP, nor, N, N, false, linear: true, normal: true);
        }
    }
}
