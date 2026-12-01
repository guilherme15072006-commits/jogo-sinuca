using Sinuca.Core;
using UnityEngine;

namespace Sinuca.Game
{
    /// <summary>
    /// Aparência das modalidades. As regras e o estado (bola 8 e sinuca) estão no núcleo (<see cref="IModalidade"/>),
    /// iguais nos dois aparelhos de uma partida online; aqui só o que é da tela.
    /// </summary>
    public static class Visual
    {
        static readonly Color[] CoresBola8 =
        {
            new Color(.95f, .94f, .89f), // branca
            new Color(.98f, .76f, .12f), // 1 amarela
            new Color(.12f, .32f, .78f), // 2 azul
            new Color(.86f, .16f, .14f), // 3 vermelha
            new Color(.44f, .22f, .62f), // 4 roxa
            new Color(.98f, .48f, .12f), // 5 laranja
            new Color(.1f, .55f, .3f),   // 6 verde
            new Color(.52f, .12f, .14f), // 7 vinho
            new Color(.06f, .06f, .07f), // 8 preta
        };

        static readonly Color[] CoresSinuca =
        {
            new Color(.95f, .94f, .89f), new Color(.82f, .1f, .1f), new Color(.98f, .78f, .12f), new Color(.08f, .5f, .24f),
            new Color(.42f, .22f, .1f), new Color(.1f, .26f, .72f), new Color(.98f, .55f, .68f), new Color(.06f, .06f, .07f),
        };

        public static Color CorBola(IModalidade m, int i)
        {
            if (m is ModalidadeSinuca) return CoresSinuca[Mathf.Clamp(i, 0, 7)];
            return i <= 8 ? CoresBola8[Mathf.Clamp(i, 0, 8)] : CoresBola8[Mathf.Clamp(i - 8, 0, 8)];
        }

        /// <summary>Número pintado na bola (a sinuca brasileira tem número de valor também: 1 a 7).</summary>
        public static int Numero(IModalidade m, int i) => i;
    }
}
