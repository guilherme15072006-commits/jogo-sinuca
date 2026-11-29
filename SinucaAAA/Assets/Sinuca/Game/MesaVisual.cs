using System.Collections.Generic;
using Sinuca.Core;
using UnityEngine;

namespace Sinuca.Game
{
    /// <summary>Conversão entre o plano do núcleo (X, Y; Z para cima) e a Unity (X, Y para cima, Z).</summary>
    public static class Conv
    {
        public static Vector3 Mundo(V2 p, float altura = 0f) => new Vector3((float)p.X, altura, (float)p.Y);
        public static V2 Plano(Vector3 v) => new V2(v.x, v.z);
        /// <summary>Velocidade angular do núcleo (destro, Z para cima) para a Unity (canhoto, Y para cima).</summary>
        public static Vector3 Giro(V3 w) => -new Vector3((float)w.X, (float)w.Z, (float)w.Y);
    }

    [System.Serializable]
    public sealed class MateriaisMesa
    {
        public Material Pano, Tabela, Madeira, Cacapa, Metal, Piso, Parede, Cupula, Linha, Taco, Ponteira;
        public Material[] Bolas = new Material[8];
    }

    /// <summary>
    /// Mesa provisória gerada por código a partir da EspecMesa (F0). Na F2 ela é trocada pelo modelo do Ateliê,
    /// mas as medidas continuam vindo da mesma especificação, então física e desenho batem sempre.
    /// </summary>
    public static class MesaVisual
    {
        public const float LarguraBorracha = 0.048f;
        public const float LarguraMadeira = 0.115f;
        public const float AlturaMesa = 0.80f; // o pano fica em y = 0; o chão em y = -AlturaMesa

        public static GameObject Construir(EspecMesa e, MateriaisMesa m, Transform pai)
        {
            var raiz = new GameObject("Mesa");
            raiz.transform.SetParent(pai, false);
            float W = (float)e.Largura, L = (float)e.Comprimento;
            float hT = (float)e.AlturaTabela * 1.18f; // topo da borracha
            float bw = LarguraBorracha, mw = LarguraMadeira;

            // ardósia + pano (um pouco maior que o campo, entra embaixo das tabelas)
            Caixa(raiz, "Pano", new Vector3(0, -0.02f, 0), new Vector3(W + 2 * bw, 0.04f, L + 2 * bw), m.Pano);

            // borrachas: uma caixa por trecho reto, com a face de dentro no nariz da tabela
            foreach (var s in e.Segmentos)
            {
                var a = Conv.Mundo(s.A); var b = Conv.Mundo(s.B);
                var dir = (b - a);
                float comp = dir.magnitude;
                if (comp < 1e-4f) continue;
                dir /= comp;
                var fora = Vector3.Cross(Vector3.up, dir); // aponta para um dos lados; corrige para fora do campo
                var meio = (a + b) * 0.5f;
                if (Vector3.Dot(fora, meio) < 0) fora = -fora;
                float largura = s.Bico ? 0.02f : bw;
                var centro = meio + fora * (largura * 0.5f) + Vector3.up * (hT * 0.5f);
                var go = Caixa(raiz, s.Bico ? "Bico" : "Borracha", centro, new Vector3(largura, hT, comp + (s.Bico ? 0.004f : 0)), m.Tabela);
                go.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            }

            // moldura de madeira por fora das borrachas
            float topo = hT + 0.006f;
            float xMad = W / 2 + bw + mw / 2, zMad = L / 2 + bw + mw / 2;
            Caixa(raiz, "Madeira_D", new Vector3(xMad, topo / 2 - 0.05f, 0), new Vector3(mw, topo + 0.10f, L + 2 * (bw + mw)), m.Madeira);
            Caixa(raiz, "Madeira_E", new Vector3(-xMad, topo / 2 - 0.05f, 0), new Vector3(mw, topo + 0.10f, L + 2 * (bw + mw)), m.Madeira);
            Caixa(raiz, "Madeira_C", new Vector3(0, topo / 2 - 0.05f, zMad), new Vector3(W + 2 * bw, topo + 0.10f, mw), m.Madeira);
            Caixa(raiz, "Madeira_B", new Vector3(0, topo / 2 - 0.05f, -zMad), new Vector3(W + 2 * bw, topo + 0.10f, mw), m.Madeira);
            // saia da mesa
            Caixa(raiz, "Saia", new Vector3(0, -0.16f, 0), new Vector3(W + 2 * (bw + mw) - 0.03f, 0.24f, L + 2 * (bw + mw) - 0.03f), m.Madeira);
            // pés
            float px = W / 2 + bw, pz = L / 2 + bw;
            foreach (var x in new[] { -px, px })
                foreach (var z in new[] { -pz, 0f, pz })
                {
                    var pe = Cilindro(raiz, "Pe", new Vector3(x, -AlturaMesa / 2 - 0.14f, z), 0.13f, AlturaMesa - 0.28f, m.Madeira);
                    pe.transform.localScale = new Vector3(0.13f, (AlturaMesa - 0.28f) / 2, 0.13f);
                }

            // caçapas: copo de couro escuro com aro de metal, saindo acima da madeira
            foreach (var c in e.Cacapas)
            {
                var centro = Conv.Mundo(c.Fundo);
                float r = (float)(c.Largura * 0.5 + 0.004);
                var copo = Cilindro(raiz, "Cacapa", centro + Vector3.up * (topo * 0.5f - 0.03f), r * 2, topo + 0.06f, m.Cacapa);
                copo.transform.localScale = new Vector3(r * 2, (topo + 0.06f) / 2, r * 2);
                var aro = Cilindro(raiz, "Aro", centro + Vector3.up * (topo + 0.004f), r * 2 + 0.03f, 0.008f, m.Metal);
                aro.transform.localScale = new Vector3(r * 2 + 0.03f, 0.004f, r * 2 + 0.03f);
                var boca = Cilindro(raiz, "Boca", centro + Vector3.up * (topo + 0.0085f), r * 2, 0.002f, m.Cacapa);
                boca.transform.localScale = new Vector3(r * 2, 0.001f, r * 2);
            }

            Marcas(e, m, raiz.transform);

            return raiz;
        }

        /// <summary>Marcas das bolas e a linha de fundo com o D, desenhadas sobre o pano (servem para qualquer mesa).</summary>
        public static GameObject Marcas(EspecMesa e, MateriaisMesa m, Transform pai)
        {
            // marcas (pontinhos) e linha de fundo com o D, como na mesa de verdade
            var marcas = new GameObject("Marcas"); marcas.transform.SetParent(pai, false);
            float W = (float)e.Largura;
            for (int v = 1; v <= 7; v++)
            {
                var d = Cilindro(marcas, "Marca" + v, Conv.Mundo(e.Marca(v), 0.0004f), 0.008f, 0.0006f, m.Linha);
                d.transform.localScale = new Vector3(0.008f, 0.0003f, 0.008f);
            }
            var lr = new GameObject("LinhaDoD").AddComponent<LineRenderer>();
            lr.transform.SetParent(marcas.transform, false);
            var pts = new List<Vector3>();
            float yl = (float)e.YLinhaFundo, rD = (float)e.RaioD;
            pts.Add(new Vector3(-W / 2, 0.0005f, yl));
            pts.Add(new Vector3(-rD, 0.0005f, yl));
            for (int i = 0; i <= 32; i++)
            {
                float a = Mathf.PI + Mathf.PI * i / 32f;
                pts.Add(new Vector3(Mathf.Cos(a) * rD, 0.0005f, yl + Mathf.Sin(a) * rD));
            }
            pts.Add(new Vector3(rD, 0.0005f, yl));
            pts.Add(new Vector3(W / 2, 0.0005f, yl));
            lr.positionCount = pts.Count; lr.SetPositions(pts.ToArray());
            lr.widthMultiplier = 0.003f; lr.sharedMaterial = m.Linha; lr.alignment = LineAlignment.TransformZ;
            lr.transform.rotation = Quaternion.Euler(90, 0, 0); lr.useWorldSpace = true;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            return marcas;
        }

        public static GameObject Caixa(GameObject pai, string nome, Vector3 pos, Vector3 tam, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = nome;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(pai.transform, false);
            go.transform.localPosition = pos; go.transform.localScale = tam;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        public static GameObject Cilindro(GameObject pai, string nome, Vector3 pos, float diam, float alt, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = nome;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(pai.transform, false);
            go.transform.localPosition = pos; go.transform.localScale = new Vector3(diam, alt / 2, diam);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }
    }
}
