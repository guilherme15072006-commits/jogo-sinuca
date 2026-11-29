using System;

namespace Sinuca.Core
{
    public enum TipoSinuca { Nenhuma, Parcial, Total }

    /// <summary>
    /// Situação de sinuca (Art. 3º): a branca consegue, em linha reta, "tirar fino" dos dois lados da bola visada?
    /// Total = não acerta ponto nenhum; Parcial = acerta, mas não os dois lados. Só o bico da tabela é obstáculo.
    /// </summary>
    public static class AnaliseSinuca
    {
        public static TipoSinuca Avaliar(Simulador sim, EspecMesa mesa, int visada)
        {
            var b = sim.Bolas;
            if (visada < 0 || !b[visada].NaMesa || !b[0].NaMesa) return TipoSinuca.Nenhuma;
            var c = b[0].Pos; var alvo = b[visada].Pos;
            double R = mesa.RaioBola, D = 2 * R;
            var d = alvo - c; double dist = d.Len;
            if (dist <= D + 1e-9) return TipoSinuca.Nenhuma; // coladas
            double meio = Math.Asin(Math.Min(1, D / dist));  // ângulo até o toque fino
            const int N = 41;
            bool esquerda = false, direita = false, algum = false;
            for (int i = 0; i < N; i++)
            {
                double f = -1 + 2.0 * i / (N - 1);
                double ang = d.Ang + f * meio * 0.999;
                if (Livre(sim, mesa, c, V2.Angulo(ang), visada))
                {
                    algum = true;
                    if (i == 0) direita = true;
                    if (i == N - 1) esquerda = true;
                }
            }
            if (esquerda && direita) return TipoSinuca.Nenhuma;
            return algum ? TipoSinuca.Parcial : TipoSinuca.Total;
        }

        /// <summary>A branca, andando em linha reta na direção dir, chega na visada antes de tocar outra coisa?</summary>
        public static bool Livre(Simulador sim, EspecMesa mesa, V2 origem, V2 dir, int visada)
        {
            double R = mesa.RaioBola, D = 2 * R;
            double tAlvo = Contato(origem, dir, sim.Bolas[visada].Pos, D);
            if (double.IsInfinity(tAlvo)) return false;
            for (int i = 1; i < sim.Bolas.Length; i++)
            {
                if (i == visada || !sim.Bolas[i].NaMesa) continue;
                if (Contato(origem, dir, sim.Bolas[i].Pos, D) < tAlvo) return false;
            }
            foreach (var s in mesa.Segmentos)
            {
                if (!s.Bico) continue;
                if (ContatoSegmento(origem, dir, s, R) < tAlvo) return false;
            }
            return true;
        }

        /// <summary>Distância que a bola anda até encostar num círculo de raio rr centrado em p (∞ se não encosta).</summary>
        public static double Contato(V2 o, V2 dir, V2 p, double rr)
        {
            var m = p - o;
            double proj = m.Dot(dir);
            if (proj <= 0) return double.PositiveInfinity;
            double perp2 = m.Len2 - proj * proj;
            double r2 = rr * rr;
            if (perp2 > r2) return double.PositiveInfinity;
            return proj - Math.Sqrt(r2 - perp2);
        }

        static double ContatoSegmento(V2 o, V2 dir, Segmento s, double R)
        {
            // amostra o segmento (é curto) como pontos
            double melhor = double.PositiveInfinity;
            for (int k = 0; k <= 6; k++)
            {
                var p = s.A + (s.B - s.A) * (k / 6.0);
                melhor = Math.Min(melhor, Contato(o, dir, p, R));
            }
            return melhor;
        }
    }
}
