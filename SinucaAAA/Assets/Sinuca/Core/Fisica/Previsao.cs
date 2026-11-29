using System.Collections.Generic;

namespace Sinuca.Core
{
    /// <summary>
    /// Linha de mira "de verdade": roda a tacada no simulador (cópia da mesa) e devolve o caminho da branca e da
    /// primeira bola atingida, com efeito, throw e tabela. Os caminhos são cortados num comprimento curto depois do
    /// choque, para ajudar sem tirar a graça.
    /// </summary>
    public sealed class Previsao
    {
        public readonly List<V2> Branca = new List<V2>();
        public readonly List<V2> Atingida = new List<V2>();
        public int BolaAtingida = -1;
        public V2 PontoDeContato;      // centro da branca no momento do choque (bola fantasma)
        public bool Caiu;              // a atingida entra na caçapa dentro do trecho mostrado

        public static Previsao Calcular(Simulador mesa, Tacada t, double brancaDepois = 0.32, double atingidaDepois = 0.55,
                                        double tempoMax = 4.0)
        {
            var p = new Previsao();
            var s = mesa.Clonar();
            s.Bater(t);
            int amostra = 0;
            double andouBranca = 0, andouAtingida = 0;
            V2 ultBranca = s.Bolas[0].Pos, ultAtingida = default;
            p.Branca.Add(ultBranca);
            bool contato = false;
            while (s.Tempo < tempoMax)
            {
                bool seguiu = s.Passo();
                if (!contato && s.Relatorio.PrimeiroContato >= 0)
                {
                    contato = true;
                    p.BolaAtingida = s.Relatorio.PrimeiroContato;
                    p.PontoDeContato = s.Bolas[0].Pos;
                    p.Branca.Add(s.Bolas[0].Pos);
                    ultBranca = s.Bolas[0].Pos;
                    ultAtingida = s.Bolas[p.BolaAtingida].Pos;
                    p.Atingida.Add(ultAtingida);
                    andouBranca = 0;
                }
                if (++amostra % 8 == 0 || !seguiu)
                {
                    if (s.Bolas[0].NaMesa && (!contato || andouBranca < brancaDepois))
                    {
                        var q = s.Bolas[0].Pos;
                        if (contato) andouBranca += (q - ultBranca).Len;
                        if ((q - ultBranca).Len > 1e-4) { p.Branca.Add(q); ultBranca = q; }
                    }
                    if (contato && andouAtingida < atingidaDepois)
                    {
                        var b = s.Bolas[p.BolaAtingida];
                        if (!b.NaMesa) { p.Caiu = true; andouAtingida = atingidaDepois; }
                        else
                        {
                            andouAtingida += (b.Pos - ultAtingida).Len;
                            if ((b.Pos - ultAtingida).Len > 1e-4) { p.Atingida.Add(b.Pos); ultAtingida = b.Pos; }
                        }
                    }
                }
                if (!seguiu) break;
                bool brancaPronta = !s.Bolas[0].NaMesa || (contato && andouBranca >= brancaDepois);
                bool atingidaPronta = contato && andouAtingida >= atingidaDepois;
                if (brancaPronta && (atingidaPronta || !contato)) break;
                if (!contato && s.Tempo > tempoMax * 0.5 && !s.Bolas[0].NaMesa) break;
            }
            return p;
        }
    }
}
