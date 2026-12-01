using System;
using System.Runtime.InteropServices;
using Sinuca.Core;
using UnityEngine;

namespace Sinuca.Game
{
    /// <summary>
    /// Sons sintetizados na hora (nenhum arquivo de terceiros): estalo de bola de resina, tabela de borracha, caçapa
    /// de couro e o taco. A intensidade de cada evento da física escolhe volume e timbre. No celular também vibra.
    /// </summary>
    public sealed class Sons : MonoBehaviour
    {
        const int Taxa = 44100;
        AudioClip[] _estalo, _tabela;
        AudioClip _cacapa, _taco, _tique, _encontrou, _vitoria, _derrota, _trilho;
        AudioSource[] _fontes;
        int _prox;
        int _lidos;
        public bool Ligado = true;

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void SinucaVibrar(int ms);
#else
        static void SinucaVibrar(int ms) { }
#endif

        void Awake()
        {
            _fontes = new AudioSource[10];
            for (int i = 0; i < _fontes.Length; i++)
            {
                _fontes[i] = gameObject.AddComponent<AudioSource>();
                _fontes[i].playOnAwake = false;
                _fontes[i].spatialBlend = 0;
            }
            var rng = new System.Random(5);
            _estalo = new AudioClip[4];
            for (int k = 0; k < 4; k++) _estalo[k] = Estalo(rng, k);
            _tabela = new AudioClip[2];
            for (int k = 0; k < 2; k++) _tabela[k] = Tabela(rng, k);
            _cacapa = Cacapa(rng);
            _taco = Taco(rng);
            _tique = Criar("tique", 0.05f, t => Seno(1850, t) * Mathf.Exp(-t * 120));
            _trilho = Criar("trilho", 0.18f, t => (Seno(330, t) * 0.6f + Seno(660, t) * 0.25f) * Mathf.Exp(-t * 28) * (1 - Mathf.Exp(-t * 900)));
            // dois toques de sino (quinta justa): adversário encontrado
            _encontrou = Criar("encontrou", 0.9f, t => Sino(784, t) + (t > 0.14f ? Sino(1175, t - 0.14f) : 0));
            _vitoria = Criar("vitoria", 1.3f, t => Sino(523, t) + (t > .12f ? Sino(659, t - .12f) : 0) + (t > .24f ? Sino(784, t - .24f) : 0) + (t > .36f ? Sino(1047, t - .36f) * 1.2f : 0));
            _derrota = Criar("derrota", 1.1f, t => Sino(392, t) + (t > .18f ? Sino(311, t - .18f) : 0) + (t > .36f ? Sino(262, t - .36f) : 0));
        }

        static float Sino(float hz, float t) => (Seno(hz, t) + 0.35f * Seno(hz * 2.01f, t) + 0.12f * Seno(hz * 3.02f, t)) * Mathf.Exp(-t * 4.5f) * (1 - Mathf.Exp(-t * 600));

        /// <summary>Relógio da vez nos últimos segundos (mais agudo e alto no fim).</summary>
        public void Tique(bool urgente) => Tocar(_tique, urgente ? 0.55f : 0.3f, urgente ? 1.25f : 1f);
        /// <summary>Bola chegando no trilho do placar.</summary>
        public void Trilho(float tom = 1) => Tocar(_trilho, 0.35f, tom);
        public void Encontrou() { Tocar(_encontrou, 0.7f, 1); Vibrar(40); }
        public void Fim(bool venceu) { Tocar(venceu ? _vitoria : _derrota, 0.7f, 1); Vibrar(venceu ? 80 : 30); }

        /// <summary>Começa uma tacada nova (os eventos do relatório voltam a zero).</summary>
        public void NovaTacada(float forca)
        {
            _lidos = 0;
            Tocar(_taco, Mathf.Lerp(0.35f, 1f, forca), 1f + UnityEngine.Random.Range(-0.04f, 0.04f));
            if (forca > 0.6f) Vibrar(12);
        }

        /// <summary>Toca o que a física registrou desde a última chamada.</summary>
        public void Ler(RelatorioTacada rel)
        {
            if (rel == null) return;
            var ev = rel.Eventos;
            for (; _lidos < ev.Count; _lidos++)
            {
                var e = ev[_lidos];
                float v = (float)e.Intensidade;
                switch (e.Tipo)
                {
                    case TipoEvento.BolaBola:
                        if (v < 0.02f) break;
                        float vol = Mathf.Clamp01(Mathf.Pow(v / 3.5f, 0.75f));
                        // pancada forte = som mais curto e agudo (o contato dura menos)
                        Tocar(_estalo[UnityEngine.Random.Range(0, _estalo.Length)], Mathf.Max(0.06f, vol), 0.94f + Mathf.Clamp01(v / 6f) * 0.14f);
                        if (v > 2.5f) Vibrar(18);
                        break;
                    case TipoEvento.Tabela:
                    case TipoEvento.Bico:
                        if (v < 0.05f) break;
                        Tocar(_tabela[e.Tipo == TipoEvento.Bico ? 1 : 0], Mathf.Clamp01(v / 3.5f) * 0.8f, 1f);
                        break;
                    case TipoEvento.Cacapa:
                        Tocar(_cacapa, 0.85f, 0.95f + UnityEngine.Random.Range(0f, 0.1f));
                        Vibrar(30);
                        break;
                }
            }
        }

        void Tocar(AudioClip c, float vol, float tom)
        {
            if (!Ligado || c == null) return;
            var f = _fontes[_prox = (_prox + 1) % _fontes.Length];
            f.pitch = tom;
            f.PlayOneShot(c, vol);
        }

        public void Vibrar(int ms) { if (Ligado) SinucaVibrar(ms); }

        // ------------------------------------------------------------------ síntese
        static AudioClip Criar(string nome, float seg, Func<float, float> f)
        {
            int n = Mathf.CeilToInt(seg * Taxa);
            var a = new float[n];
            for (int i = 0; i < n; i++) a[i] = f(i / (float)Taxa);
            float pico = 1e-6f;
            foreach (var x in a) pico = Mathf.Max(pico, Mathf.Abs(x));
            for (int i = 0; i < n; i++) a[i] *= 0.9f / pico;
            var c = AudioClip.Create(nome, n, 1, Taxa, false);
            c.SetData(a, 0);
            return c;
        }

        static float Seno(float hz, float t) => Mathf.Sin(2 * Mathf.PI * hz * t);

        /// <summary>Bola contra bola: modos agudos da resina amortecendo rápido + um "tic" de ruído no contato.</summary>
        static AudioClip Estalo(System.Random rng, int var)
        {
            float d = 1 + (var - 1.5f) * 0.03f;
            float[] hz = { 2950 * d, 4320 * d, 6080 * d, 8200 * d };
            float[] tau = { 0.014f, 0.009f, 0.006f, 0.004f };
            float[] amp = { 1f, 0.7f, 0.45f, 0.25f };
            var ruido = new float[(int)(0.004f * Taxa) + 1];
            for (int i = 0; i < ruido.Length; i++) ruido[i] = (float)(rng.NextDouble() * 2 - 1);
            return Criar("estalo" + var, 0.12f, t =>
            {
                float s = 0;
                for (int k = 0; k < 4; k++) s += amp[k] * Mathf.Exp(-t / tau[k]) * Seno(hz[k], t);
                int i = (int)(t * Taxa);
                if (i < ruido.Length) s += ruido[i] * 0.6f * (1 - i / (float)ruido.Length);
                return s;
            });
        }

        /// <summary>Tabela: baque grave da borracha com o tampo de madeira.</summary>
        static AudioClip Tabela(System.Random rng, int var)
        {
            float b = var == 0 ? 1f : 1.6f;
            float lp = 0;
            return Criar("tabela" + var, 0.16f, t =>
            {
                float n = (float)(rng.NextDouble() * 2 - 1);
                lp += (n - lp) * 0.12f;
                float s = Mathf.Exp(-t / 0.045f) * (Seno(170 * b, t) + 0.6f * Seno(330 * b, t) + 0.25f * Seno(720 * b, t));
                s += lp * Mathf.Exp(-t / 0.02f) * 1.5f;
                return s;
            });
        }

        /// <summary>Caçapa: a bola bate no couro (baque fofo) e rola um instante dentro.</summary>
        static AudioClip Cacapa(System.Random rng)
        {
            float lp = 0;
            return Criar("cacapa", 0.45f, t =>
            {
                float n = (float)(rng.NextDouble() * 2 - 1);
                lp += (n - lp) * 0.05f;
                float baque = Mathf.Exp(-t / 0.06f) * (Seno(95, t) + 0.5f * Seno(190, t));
                float rolar = lp * 2.2f * Mathf.Exp(-Mathf.Pow((t - 0.16f) / 0.09f, 2)) * (0.6f + 0.4f * Seno(23, t));
                return baque + rolar;
            });
        }

        /// <summary>Taco: ponteira de couro na resina, um "toc" seco de madeira.</summary>
        static AudioClip Taco(System.Random rng)
        {
            return Criar("taco", 0.08f, t =>
            {
                float n = (float)(rng.NextDouble() * 2 - 1);
                return Mathf.Exp(-t / 0.008f) * (Seno(1350, t) + 0.6f * Seno(2650, t)) + n * Mathf.Exp(-t / 0.0025f) * 0.7f;
            });
        }
    }
}
