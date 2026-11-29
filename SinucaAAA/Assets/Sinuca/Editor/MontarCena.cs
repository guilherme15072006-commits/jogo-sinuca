using System.IO;
using System.Reflection;
using Sinuca.Core;
using Sinuca.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Sinuca.EditorTools
{
    /// <summary>
    /// Monta o projeto do zero: URP (HDR, sombras suaves, SSAO, pós-processamento), materiais, cena do salão com a
    /// mesa paramétrica, bolas, luminária, câmera e o componente Jogo. Roda pelo menu ou em modo batch:
    /// Unity -batchmode -executeMethod Sinuca.EditorTools.MontarCena.Tudo
    /// </summary>
    public static class MontarCena
    {
        const string Raiz = "Assets/Sinuca";
        const string PastaRender = Raiz + "/Render";
        const string PastaMat = Raiz + "/Materiais";
        const string Cena = Raiz + "/Cenas/Salao.unity";

        [MenuItem("Sinuca/Montar tudo (URP + cena)")]
        public static void Tudo()
        {
            Projeto();
            var urp = Urp();
            var mats = Materiais();
            CriarCena(mats);
            Debug.Log("[Sinuca] Cena montada: " + Cena + " · URP: " + AssetDatabase.GetAssetPath(urp));
        }

        static void Pasta(string p)
        {
            if (AssetDatabase.IsValidFolder(p)) return;
            var pai = Path.GetDirectoryName(p).Replace('\\', '/');
            Pasta(pai);
            AssetDatabase.CreateFolder(pai, Path.GetFileName(p));
        }

        static void Projeto()
        {
            PlayerSettings.productName = "Sinuca";
            PlayerSettings.companyName = "Leonardo";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            // Input System + o antigo (o OnGUI do placar provisório ainda usa eventos do IMGUI)
            var ps = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (ps.Length > 0)
            {
                var so = new SerializedObject(ps[0]);
                var p = so.FindProperty("activeInputHandler");
                if (p != null) { p.intValue = 2; so.ApplyModifiedPropertiesWithoutUndo(); }
            }
        }

        static UniversalRenderPipelineAsset Urp()
        {
            Pasta(PastaRender);
            var caminho = PastaRender + "/Sinuca_URP.asset";
            var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(caminho);
            if (!urp)
            {
                // CreateRendererAsset é interno: cria o renderer com os recursos de pós-processamento padrão
                var m = typeof(UniversalRenderPipelineAsset).GetMethod("CreateRendererAsset", BindingFlags.NonPublic | BindingFlags.Static);
                var renderer = (ScriptableRendererData)m.Invoke(null, new object[] { PastaRender + "/Sinuca_Renderer.asset", RendererType.UniversalRenderer, false, "Renderer" });
                var ssao = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
                ssao.name = "SSAO";
                AssetDatabase.AddObjectToAsset(ssao, renderer);
                renderer.rendererFeatures.Add(ssao);
                EditorUtility.SetDirty(renderer);
                urp = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(urp, caminho);
            }
            var so = new SerializedObject(urp);
            void Set(string n, object v)
            {
                var p = so.FindProperty(n);
                if (p == null) { Debug.LogWarning("[Sinuca] URP sem campo " + n); return; }
                switch (v)
                {
                    case bool b: p.boolValue = b; break;
                    case int i: if (p.propertyType == SerializedPropertyType.Enum) p.enumValueIndex = i; else p.intValue = i; break;
                    case float f: p.floatValue = f; break;
                }
            }
            Set("m_SupportsHDR", true);
            Set("m_MSAA", 4);
            Set("m_RenderScale", 1f);
            Set("m_MainLightShadowsSupported", true);
            Set("m_MainLightShadowmapResolution", 4096);
            Set("m_AdditionalLightShadowsSupported", true);
            Set("m_AdditionalLightsShadowmapResolution", 4096);
            Set("m_AdditionalLightsPerObjectLimit", 8);
            Set("m_ShadowDistance", 12f);
            Set("m_ShadowCascadeCount", 2);
            Set("m_SoftShadowsSupported", true);
            Set("m_RequireDepthTexture", true);
            Set("m_RequireOpaqueTexture", true);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(urp);

            GraphicsSettings.defaultRenderPipeline = urp;
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = urp;
            }
            AssetDatabase.SaveAssets();
            return urp;
        }

        static Material Mat(string nome, Color cor, float liso, float metal = 0, Color? emissao = null, string shader = "Universal Render Pipeline/Lit")
        {
            Pasta(PastaMat);
            var caminho = $"{PastaMat}/{nome}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(caminho);
            if (!m) { m = new Material(Shader.Find(shader)); AssetDatabase.CreateAsset(m, caminho); }
            m.shader = Shader.Find(shader);
            m.SetColor("_BaseColor", cor);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", liso);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            if (emissao.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emissao.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        static MateriaisMesa Materiais()
        {
            var m = new MateriaisMesa
            {
                Pano = Mat("Pano", new Color(0.05f, 0.33f, 0.16f), 0.12f),
                Tabela = Mat("Borracha", new Color(0.045f, 0.29f, 0.14f), 0.10f),
                Madeira = Mat("Madeira", new Color(0.20f, 0.085f, 0.035f), 0.72f),
                Cacapa = Mat("Cacapa", new Color(0.03f, 0.025f, 0.02f), 0.35f),
                Metal = Mat("Latao", new Color(0.78f, 0.62f, 0.33f), 0.82f, 1f),
                Piso = Mat("Piso", new Color(0.16f, 0.11f, 0.08f), 0.45f),
                Parede = Mat("Parede", new Color(0.22f, 0.18f, 0.15f), 0.15f),
                Cupula = Mat("Cupula", new Color(0.04f, 0.16f, 0.09f), 0.65f, 0.3f, new Color(0.10f, 0.09f, 0.07f)),
                Linha = Mat("Linha", new Color(0.85f, 0.85f, 0.8f, 1f), 0.1f, 0, null, "Universal Render Pipeline/Unlit"),
                Taco = Mat("Taco", new Color(0.55f, 0.36f, 0.18f), 0.8f),
                Ponteira = Mat("Ponteira", new Color(0.12f, 0.28f, 0.55f), 0.2f),
            };
            Color[] cores =
            {
                new Color(0.93f, 0.92f, 0.86f), // branca (marfim)
                new Color(0.72f, 0.03f, 0.03f), // vermelha
                new Color(0.95f, 0.75f, 0.05f), // amarela
                new Color(0.02f, 0.40f, 0.12f), // verde
                new Color(0.35f, 0.16f, 0.06f), // marrom
                new Color(0.03f, 0.12f, 0.62f), // azul
                new Color(0.95f, 0.45f, 0.62f), // rosa
                new Color(0.02f, 0.02f, 0.02f), // preta
            };
            for (int i = 0; i < 8; i++) m.Bolas[i] = Mat("Bola_" + Bolas.Nome[i], cores[i], 0.93f);
            AssetDatabase.SaveAssets();
            return m;
        }

        static void CriarCena(MateriaisMesa mats)
        {
            Pasta(Raiz + "/Cenas");
            var cena = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var espec = new EspecMesa();
            var mundo = new GameObject("Salao").transform;

            // mesa do Ateliê 3D (versão aprovada mais nova); sem ela, a mesa provisória por código
            var mesaAtelie = ImportarAtelie.Importar("mesa_sinuca");
            if (mesaAtelie)
            {
                var mesa = (GameObject)PrefabUtility.InstantiatePrefab(mesaAtelie, mundo);
                mesa.transform.localPosition = new Vector3(0, -MesaVisual.AlturaMesa, 0); // o pano da receita fica a 0,80 m
                MesaVisual.Marcas(espec, mats, mundo);
            }
            else MesaVisual.Construir(espec, mats, mundo);

            // salão: piso e paredes (provisório até o Ateliê entregar o bar de sinuca)
            float yChao = -MesaVisual.AlturaMesa;
            var piso = MesaVisual.Caixa(mundo.gameObject, "Piso", new Vector3(0, yChao - 0.05f, 0), new Vector3(9, 0.1f, 11), mats.Piso);
            MesaVisual.Caixa(mundo.gameObject, "Parede_N", new Vector3(0, yChao + 1.6f, 5.5f), new Vector3(9, 3.2f, 0.1f), mats.Parede);
            MesaVisual.Caixa(mundo.gameObject, "Parede_S", new Vector3(0, yChao + 1.6f, -5.5f), new Vector3(9, 3.2f, 0.1f), mats.Parede);
            MesaVisual.Caixa(mundo.gameObject, "Parede_L", new Vector3(4.5f, yChao + 1.6f, 0), new Vector3(0.1f, 3.2f, 11), mats.Parede);
            MesaVisual.Caixa(mundo.gameObject, "Parede_O", new Vector3(-4.5f, yChao + 1.6f, 0), new Vector3(0.1f, 3.2f, 11), mats.Parede);

            // luminária de 3 cúpulas sobre a mesa: é a luz principal da cena
            var lum = new GameObject("Luminaria").transform; lum.SetParent(mundo, false);
            float alturaLuz = 1.05f;
            MesaVisual.Caixa(lum.gameObject, "Barra", new Vector3(0, alturaLuz + 0.17f, 0), new Vector3(0.05f, 0.03f, 2.1f), mats.Madeira);
            for (int i = -1; i <= 1; i++)
            {
                var pos = new Vector3(0, alturaLuz, i * 0.8f);
                var cup = MesaVisual.Cilindro(lum.gameObject, "Cupula", pos + Vector3.up * 0.06f, 0.36f, 0.10f, mats.Cupula);
                cup.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                var luz = new GameObject("Luz").AddComponent<Light>();
                luz.transform.SetParent(lum, false);
                luz.transform.localPosition = pos;
                luz.transform.rotation = Quaternion.Euler(90, 0, 0);
                luz.type = LightType.Spot;
                luz.spotAngle = 118; luz.innerSpotAngle = 70;
                luz.range = 4f; luz.intensity = 3.2f;
                luz.color = new Color(1f, 0.93f, 0.82f);
                luz.shadows = LightShadows.Soft;
                luz.shadowStrength = 0.92f;
                luz.shadowNearPlane = 0.1f;
                var add = luz.gameObject.AddComponent<UniversalAdditionalLightData>();
                add.softShadowQuality = SoftShadowQuality.High;
                add.usePipelineSettings = false;
                luz.shadowBias = 0.02f; luz.shadowNormalBias = 0.35f;
            }
            // luz ambiente fraca do salão
            RenderSettings.ambientMode = AmbientMode.Trilight;
            // o "chão" do ambiente é verde: imita a luz que volta do pano para a metade de baixo das bolas
            RenderSettings.ambientSkyColor = new Color(0.16f, 0.14f, 0.12f);
            RenderSettings.ambientEquatorColor = new Color(0.10f, 0.09f, 0.08f);
            RenderSettings.ambientGroundColor = new Color(0.05f, 0.16f, 0.08f);
            RenderSettings.ambientIntensity = 1f;
            var preenchimento = new GameObject("Preenchimento").AddComponent<Light>();
            preenchimento.transform.SetParent(mundo, false);
            preenchimento.type = LightType.Directional;
            preenchimento.transform.rotation = Quaternion.Euler(55, 30, 0);
            preenchimento.intensity = 0.08f; preenchimento.color = new Color(0.8f, 0.85f, 1f);
            preenchimento.shadows = LightShadows.None;

            // sonda de reflexo da mesa (o verniz das bolas reflete a luminária e o salão)
            var sonda = new GameObject("Reflexo").AddComponent<ReflectionProbe>();
            sonda.transform.SetParent(mundo, false);
            sonda.transform.position = new Vector3(0, 0.4f, 0);
            sonda.size = new Vector3(9, 4, 11);
            sonda.mode = ReflectionProbeMode.Realtime;
            sonda.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            sonda.resolution = 256;
            sonda.boxProjection = true;

            // pós-processamento
            var vol = new GameObject("Pos").AddComponent<Volume>();
            vol.isGlobal = true;
            var perfil = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.DeleteAsset(PastaRender + "/Pos_Salao.asset");
            AssetDatabase.CreateAsset(perfil, PastaRender + "/Pos_Salao.asset");
            var tm = perfil.Add<Tonemapping>(true); tm.mode.Override(TonemappingMode.ACES);
            var bl = perfil.Add<Bloom>(true); bl.intensity.Override(0.35f); bl.threshold.Override(1.1f); bl.scatter.Override(0.6f);
            var ca = perfil.Add<ColorAdjustments>(true); ca.postExposure.Override(0f); ca.contrast.Override(12f); ca.saturation.Override(4f);
            var vg = perfil.Add<Vignette>(true); vg.intensity.Override(0.28f); vg.smoothness.Override(0.5f);
            var wb = perfil.Add<WhiteBalance>(true); wb.temperature.Override(6f);
            EditorUtility.SetDirty(perfil);
            vol.sharedProfile = perfil;

            // bolas
            var bolas = new Transform[8];
            var malhaBola = Resources.GetBuiltinResource<Mesh>("New-Sphere.fbx");
            for (int i = 0; i < 8; i++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "Bola_" + Bolas.Nome[i];
                Object.DestroyImmediate(go.GetComponent<Collider>());
                go.transform.SetParent(mundo, false);
                float d = (float)espec.RaioBola * 2;
                go.transform.localScale = Vector3.one * d;
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = mats.Bolas[i];
                // a bola projeta sombra no pano, mas não recebe: a sombra dela mesma no mapa de sombra serrilha o
                // terminador (a luz da luminária já escurece a metade de baixo de forma suave)
                mr.receiveShadows = false;
                bolas[i] = go.transform;
            }

            // taco: o pivô fica na ponteira, o corpo vai para trás (−Z local)
            var taco = new GameObject("Taco").transform; taco.SetParent(mundo, false);
            var corpo = MesaVisual.Cilindro(taco.gameObject, "Corpo", new Vector3(0, 0, -0.74f), 0.022f, 1.45f, mats.Taco);
            corpo.transform.localRotation = Quaternion.Euler(90, 0, 0);
            corpo.transform.localScale = new Vector3(0.022f, 0.72f, 0.022f);
            var cabo = MesaVisual.Cilindro(taco.gameObject, "Cabo", new Vector3(0, 0, -1.25f), 0.03f, 0.45f, mats.Madeira);
            cabo.transform.localRotation = Quaternion.Euler(90, 0, 0);
            cabo.transform.localScale = new Vector3(0.03f, 0.225f, 0.03f);
            var ponta = MesaVisual.Cilindro(taco.gameObject, "Ponteira", new Vector3(0, 0, -0.006f), 0.012f, 0.012f, mats.Ponteira);
            ponta.transform.localRotation = Quaternion.Euler(90, 0, 0);
            ponta.transform.localScale = new Vector3(0.012f, 0.006f, 0.012f);

            // linhas-guia e bola fantasma
            LineRenderer Linha(string nome, Color cor)
            {
                var lr = new GameObject(nome).AddComponent<LineRenderer>();
                lr.transform.SetParent(mundo, false);
                lr.sharedMaterial = mats.Linha;
                lr.widthMultiplier = 0.003f;
                lr.startColor = lr.endColor = cor;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                return lr;
            }
            var guia = Linha("Guia", new Color(1, 1, 1, 0.7f));
            var guiaV = Linha("GuiaVisada", Color.white);
            var fantasma = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            fantasma.name = "Fantasma";
            Object.DestroyImmediate(fantasma.GetComponent<Collider>());
            fantasma.transform.SetParent(mundo, false);
            fantasma.transform.localScale = Vector3.one * (float)espec.RaioBola * 2;
            var mf = Mat("Fantasma", new Color(1, 1, 1, 0.18f), 0.5f, 0, null, "Universal Render Pipeline/Unlit");
            mf.SetFloat("_Surface", 1); mf.SetFloat("_Blend", 0);
            mf.SetOverrideTag("RenderType", "Transparent");
            mf.renderQueue = (int)RenderQueue.Transparent;
            mf.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha); mf.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha); mf.SetInt("_ZWrite", 0);
            mf.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            fantasma.GetComponent<MeshRenderer>().sharedMaterial = mf;
            fantasma.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

            // câmera
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.transform.SetParent(mundo, false);
            cam.transform.position = new Vector3(0, 1.85f, -2.15f);
            cam.transform.LookAt(Vector3.zero);
            cam.fieldOfView = 42; cam.nearClipPlane = 0.02f; cam.farClipPlane = 40;
            cam.allowHDR = true;
            var cd = cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            cd.renderPostProcessing = true;
            cd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            cd.antialiasingQuality = AntialiasingQuality.High;
            cam.gameObject.AddComponent<AudioListener>();

            var jogo = new GameObject("Jogo").AddComponent<Jogo>();
            jogo.Bolas = bolas; jogo.Taco = taco; jogo.Camera = cam;
            jogo.Guia = guia; jogo.GuiaVisada = guiaV; jogo.Fantasma = fantasma.transform;

            EditorSceneManager.SaveScene(cena, Cena);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Cena, true) };
            AssetDatabase.SaveAssets();
        }

        /// <summary>Tira uma foto da cena (para conferir o visual sem abrir o editor). Precisa de GPU (sem -nographics).</summary>
        [MenuItem("Sinuca/Foto da cena")]
        public static void Foto()
        {
            var cena = EditorSceneManager.OpenScene(Cena);
            var cam = Object.FindFirstObjectByType<Camera>();
            var jogo = Object.FindFirstObjectByType<Jogo>();
            var espec = new EspecMesa();
            jogo.Fantasma.gameObject.SetActive(false);
            jogo.Guia.enabled = false; jogo.GuiaVisada.enabled = false;
            // posiciona as bolas nas marcas, a branca no D
            for (int v = 1; v <= 7; v++) jogo.Bolas[v].position = Conv.Mundo(espec.Marca(v), (float)espec.RaioBola);
            jogo.Bolas[0].position = Conv.Mundo(espec.PontoNeutro + new V2(0.05, 0.08), (float)espec.RaioBola);
            jogo.Taco.position = jogo.Bolas[0].position - new Vector3(0, 0, 0.05f);
            jogo.Taco.rotation = Quaternion.LookRotation(Vector3.forward) * Quaternion.Euler(-4, 0, 0);
            Foto(cam, new Vector3(0, 1.55f, -2.25f), new Vector3(0, -0.05f, 0.05f), "foto_geral.png");
            Foto(cam, jogo.Bolas[0].position + new Vector3(-0.05f, 0.24f, -0.75f), Conv.Mundo(espec.Marca(1)) * 0.4f + jogo.Bolas[0].position * 0.6f, "foto_mira.png");
            Foto(cam, new Vector3(1.0f, 0.35f, 0.45f), Conv.Mundo(espec.Marca(6)), "foto_bolas.png");
        }

        static void Foto(Camera cam, Vector3 pos, Vector3 alvo, string arquivo)
        {
            cam.transform.position = pos; cam.transform.LookAt(alvo);
            int w = 1920, h = 1080;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            // a sonda de reflexo precisa renderizar antes
            foreach (var s in Object.FindObjectsByType<ReflectionProbe>(FindObjectsSortMode.None)) s.RenderProbe();
            cam.Render(); cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            var saida = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "capturas"));
            Directory.CreateDirectory(saida);
            File.WriteAllBytes(Path.Combine(saida, arquivo), tex.EncodeToPNG());
            cam.targetTexture = null; RenderTexture.active = null;
            Object.DestroyImmediate(rt);
            Debug.Log("[Sinuca] foto: " + Path.Combine(saida, arquivo));
        }
    }
}
