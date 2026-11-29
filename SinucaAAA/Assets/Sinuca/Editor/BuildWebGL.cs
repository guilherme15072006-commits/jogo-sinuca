using System.IO;
using UnityEditor;
using UnityEngine;

namespace Sinuca.EditorTools
{
    /// <summary>
    /// Versão de navegador (joga no celular com toque). Saída em ../docs, servida pelo GitHub Pages.
    ///     Unity -batchmode -quit -projectPath SinucaAAA -executeMethod Sinuca.EditorTools.BuildWebGL.Rodar
    /// </summary>
    public static class BuildWebGL
    {
        const string Cena = "Assets/Sinuca/Cenas/Mesa2D.unity";

        [MenuItem("Sinuca/Build/Navegador (WebGL → docs)")]
        public static void Rodar()
        {
            PlayerSettings.companyName = "Leonardo";
            PlayerSettings.productName = "Sinuca";
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.runInBackground = false;
            // o GitHub Pages não manda o cabeçalho Content-Encoding: build comprimido + descompressão em JS
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.nameFilesAsHashes = true;   // versão nova nunca se mistura com a antiga no cache
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            PlayerSettings.WebGL.template = "APPLICATION:Default";
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.WebGL, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.WebGL, new[] { UnityEngine.Rendering.GraphicsDeviceType.OpenGLES3 });

            string saida = Path.GetFullPath(Path.Combine(Application.dataPath, "../../docs"));
            var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { Cena },
                locationPathName = saida,
                target = BuildTarget.WebGL,
                options = BuildOptions.None,
            });
            bool ok = r.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded;
            if (ok) AjustarParaCelular(Path.Combine(saida, "index.html"));
            Debug.Log($"[Sinuca] build WebGL: {r.summary.result} · {r.summary.totalSize / (1024 * 1024)} MB · erros {r.summary.totalErrors} → {saida}");
            if (!ok && Application.isBatchMode) EditorApplication.Exit(1);
        }

        /// <summary>Tela cheia e deitado no primeiro toque, sem rolagem/zoom do navegador, aviso para girar o celular.</summary>
        static void AjustarParaCelular(string index)
        {
            string html = File.ReadAllText(index);
            html = html.Replace("// config.devicePixelRatio = 1;", "config.devicePixelRatio = Math.min(window.devicePixelRatio || 1, 2);");
            // no PC a página padrão prende o jogo numa janela de 960×600: a mesa ocupa a janela toda
            html = html.Replace("fullscreenContainer.style.width = \"960px\";", "fullscreenContainer.style.width = \"100%\";");
            html = html.Replace("fullscreenContainer.style.height = \"600px\";", "fullscreenContainer.style.height = \"100%\";");
            const string css = @"<style>
      html,body{margin:0;height:100%;overflow:hidden;background:#0e0b0a;overscroll-behavior:none}
      #unity-container.unity-desktop{left:0;top:0;transform:none;width:100%;height:100%}
      #unity-fullscreen-container{width:100%;height:100%}
      #unity-canvas{width:100% !important;height:100% !important;touch-action:none;-webkit-user-select:none;user-select:none;-webkit-touch-callout:none}
      #unity-footer{display:none}
      #girar{display:none;position:fixed;inset:0;z-index:9;background:#0e0b0a;color:#fff;font:600 22px system-ui,sans-serif;
             align-items:center;justify-content:center;text-align:center;padding:24px}
      @media (orientation:portrait){ body.mobile #girar{display:flex} }
    </style>";
            const string aviso = "<div id=\"girar\">Gire o celular para jogar deitado 📱↻</div>";
            const string js = @"
      if (/iPhone|iPad|iPod|Android/i.test(navigator.userAgent)) {
        document.body.classList.add('mobile');
        const cheia = () => {
          const el = document.documentElement;
          const req = el.requestFullscreen || el.webkitRequestFullscreen;
          if (req && !document.fullscreenElement) { try { const p = req.call(el); if (p && p.then) p.then(() => screen.orientation && screen.orientation.lock && screen.orientation.lock('landscape').catch(() => {})).catch(() => {}); } catch (e) {} }
        };
        document.addEventListener('touchend', cheia, { passive: true });
        document.addEventListener('gesturestart', e => e.preventDefault());
      }
    </script>";
            if (!html.Contains("id=\"girar\""))
            {
                html = html.Replace("</head>", css + "\n  </head>");
                html = html.Replace("<body>", "<body>\n    " + aviso);
                int ultimo = html.LastIndexOf("</script>");
                if (ultimo >= 0) html = html.Substring(0, ultimo) + js + html.Substring(ultimo + "</script>".Length);
            }
            File.WriteAllText(index, html);
        }
    }
}
