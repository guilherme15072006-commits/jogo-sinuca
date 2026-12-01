using System;
using System.Collections;
using System.Text;
using Sinuca.Core.Rede;
using UnityEngine;
using UnityEngine.Networking;

namespace Sinuca.Game
{
    /// <summary>
    /// Endereço do servidor online, lido de <c>Resources/SinucaOnline.json</c>:
    /// <code>{ "url": "https://xxxx.supabase.co", "chave": "chave publishable/anon" }</code>
    /// A chave pública do Supabase pode ir no jogo: as tabelas não têm acesso direto (RLS sem policy) e tudo passa
    /// pelas funções, que conferem o segredo de cada jogador. Sem arquivo ou com campos vazios = jogo sem online.
    /// </summary>
    public static class ConfigOnline
    {
        public static string Url { get; private set; }
        public static string Chave { get; private set; }
        public static bool Configurado => !string.IsNullOrEmpty(Url) && !string.IsNullOrEmpty(Chave);

        static bool _lido;

        public static void Ler()
        {
            if (_lido) return;
            _lido = true;
            var ta = Resources.Load<TextAsset>("SinucaOnline");
            if (!ta || !Json.TentarLer(ta.text, out var v)) return;
            var d = Json.Obj(v);
            Url = d.PegarTxt("url").Trim().TrimEnd('/');
            Chave = d.PegarTxt("chave").Trim();
        }
    }

    /// <summary>Chamadas RPC ao PostgREST do Supabase (<c>POST /rest/v1/rpc/&lt;função&gt;</c>), com tempo-limite.</summary>
    public sealed class RpcSupabase : ITransporteRpc
    {
        readonly MonoBehaviour _dono;
        readonly string _base, _chave;
        public int Timeout = 10;

        public RpcSupabase(MonoBehaviour dono, string url, string chave)
        {
            _dono = dono;
            _base = url + "/rest/v1/rpc/";
            _chave = chave;
        }

        public void Chamar(string funcao, string corpoJson, Action<RespostaRpc> fim)
        {
            if (!_dono || !_dono.isActiveAndEnabled) { fim(new RespostaRpc { ErroRede = "jogo fechando" }); return; }
            _dono.StartCoroutine(Enviar(funcao, corpoJson, fim));
        }

        IEnumerator Enviar(string funcao, string corpo, Action<RespostaRpc> fim)
        {
            using (var req = new UnityWebRequest(_base + funcao, "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(corpo));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.timeout = Timeout;
                req.SetRequestHeader("Content-Type", "application/json");
                req.SetRequestHeader("Accept", "application/json");
                req.SetRequestHeader("apikey", _chave);
                // chaves antigas (anon JWT) também vão no Authorization; as novas (sb_publishable_) só no apikey
                if (!_chave.StartsWith("sb_", StringComparison.Ordinal)) req.SetRequestHeader("Authorization", "Bearer " + _chave);
                yield return req.SendWebRequest();

                var r = new RespostaRpc { Status = (int)req.responseCode, Corpo = req.downloadHandler?.text };
                if (req.result == UnityWebRequest.Result.ConnectionError || req.responseCode == 0)
                    r.ErroRede = string.IsNullOrEmpty(req.error) ? "sem conexão" : req.error;
                try { fim(r); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }
    }

    /// <summary>Guarda o jogador anônimo no aparelho (no navegador, PlayerPrefs vai para o IndexedDB).</summary>
    public sealed class ArmazemPrefs : IArmazem
    {
        public string Ler(string chave) => PlayerPrefs.GetString(chave, "");
        public void Gravar(string chave, string valor) { PlayerPrefs.SetString(chave, valor ?? ""); PlayerPrefs.Save(); }
    }
}
