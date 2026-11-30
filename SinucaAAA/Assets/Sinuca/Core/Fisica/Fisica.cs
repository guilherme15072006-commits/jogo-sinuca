using System;
using System.Collections.Generic;

namespace Sinuca.Core
{
    /// <summary>Coeficientes físicos. Valores de partida da literatura de bilhar (Han 2005, Alciatore, pooltool).</summary>
    public sealed class ParametrosFisica
    {
        public double G = 9.81;
        public double AtritoDeslize = 0.20;     // μs bola-pano deslizando
        public double AtritoRolamento = 0.010;  // μr pano de sinuca
        public double AtritoGiroK = 0.444;      // μsp = k · R (giro em torno do eixo vertical)
        public double RestituicaoBolas = 0.95;
        // Atrito bola-bola depende do escorregamento no contato (Alciatore, "TP A-14"): μ = a + b·e^(−c·v).
        // Corte lento joga mais a bola ("throw") que corte rápido, como na mesa de verdade.
        public double AtritoBolasA = 0.00995, AtritoBolasB = 0.108, AtritoBolasC = 1.088;
        // Tabela: devolve menos quanto mais forte a pancada (borracha medida: ~0,93 devagar, ~0,75 forte)
        public double RestituicaoTabelaLenta = 0.93, RestituicaoTabelaPorMs = 0.035, RestituicaoTabelaMin = 0.74;
        public double AtritoTabela = 0.20;
        public double MassaTaco = 0.54;         // kg: a branca perde velocidade quando o taco bate fora do centro
        public double Passo = 0.0005;           // s (2000 Hz): a bola mais rápida anda < 4 mm por passo
        public double TempoMaximo = 60;
        public double SquirtPorEfeito = 0.05;   // rad de desvio da branca por unidade de efeito lateral
        public double LimiteEfeito = 0.55;      // fora disso é "espirrada" (miscue): o jogo limita a mira
    }

    public enum EstadoMovimento { Parada, Deslizando, Rolando, Girando, Cacapada }

    public struct BolaFis
    {
        public int Id;        // 0 = branca, 1..7 = valor
        public V2 Pos;
        public V2 Vel;
        public V3 W;          // velocidade angular (rad/s)
        public bool NaMesa;
        public EstadoMovimento Estado;
        public int Cacapa;    // caçapa onde caiu (-1 se não caiu)
    }

    /// <summary>Tacada: direção no plano, velocidade da branca e ponto de impacto do taco (efeito).</summary>
    public struct Tacada
    {
        public double Angulo;      // rad, direção do taco no plano da mesa
        public double Velocidade;  // m/s logo depois do impacto (0,3 a 7)
        public double EfeitoX;     // lateral: +direita, -esquerda (em raios da bola)
        public double EfeitoY;     // vertical: + seguida (topo), - puxada (baixo)

        public Tacada(double angulo, double velocidade, double efeitoX = 0, double efeitoY = 0)
        { Angulo = angulo; Velocidade = velocidade; EfeitoX = efeitoX; EfeitoY = efeitoY; }
    }

    public enum TipoEvento { BolaBola, Tabela, Bico, Cacapa }

    public struct EventoFisico
    {
        public TipoEvento Tipo;
        public int A, B;          // bolas (B = -1 em tabela; em caçapa B = id da caçapa)
        public double Intensidade; // velocidade relativa normal (m/s)
        public double T;
        public V2 Onde;
    }

    /// <summary>O que aconteceu na tacada, para o árbitro.</summary>
    public sealed class RelatorioTacada
    {
        public int PrimeiroContato = -1;               // primeira bola que a branca tocou
        public readonly List<int> Encacapadas = new List<int>(); // em ordem
        public readonly List<EventoFisico> Eventos = new List<EventoFisico>();
        public int TabelasAntesDoPrimeiroContato;
        public double TempoPrimeiroContato = -1;
        /// <summary>Bolas (qualquer uma, inclusive a branca) que tocaram tabela depois do primeiro contato.</summary>
        public readonly HashSet<int> TabelaDepoisDoContato = new HashSet<int>();
        /// <summary>Bolas-objeto que tocaram tabela em algum momento (saída da bola 8: 4 bolas na tabela).</summary>
        public readonly HashSet<int> BolasQueTocaramTabela = new HashSet<int>();
        public double Duracao;
        public bool BrancaEncacapada => Encacapadas.Contains(0);
    }

    /// <summary>
    /// Simulador determinístico de passo fixo. Tudo em double e sem aleatoriedade: a mesma tacada sempre dá o mesmo
    /// resultado (base para replay, IA e partida online).
    /// </summary>
    public sealed class Simulador
    {
        public readonly EspecMesa Mesa;
        public readonly ParametrosFisica P;
        public BolaFis[] Bolas;
        public double Tempo;
        public RelatorioTacada Relatorio = new RelatorioTacada();
        double _acumulado;

        const double VelParada = 0.002;   // m/s
        const double GiroParado = 0.2;    // rad/s

        /// <param name="bolas">8 na sinuca (branca + 7), 16 na bola 8 (branca + 15).</param>
        public Simulador(EspecMesa mesa, ParametrosFisica p = null, int bolas = 8)
        {
            Mesa = mesa; P = p ?? new ParametrosFisica();
            Bolas = new BolaFis[bolas];
            for (int i = 0; i < bolas; i++) Bolas[i] = new BolaFis { Id = i, NaMesa = false, Cacapa = -1 };
        }

        public Simulador Clonar()
        {
            var s = new Simulador(Mesa, P, Bolas.Length) { Tempo = Tempo };
            s.Bolas = (BolaFis[])Bolas.Clone();
            return s;
        }

        public void Colocar(int id, V2 pos)
        {
            Bolas[id] = new BolaFis { Id = id, Pos = pos, NaMesa = true, Estado = EstadoMovimento.Parada, Cacapa = -1 };
        }

        public void Retirar(int id)
        {
            Bolas[id].NaMesa = false; Bolas[id].Vel = V2.Zero; Bolas[id].W = V3.Zero; Bolas[id].Estado = EstadoMovimento.Cacapada;
        }

        public bool EmMovimento
        {
            get
            {
                for (int i = 0; i < Bolas.Length; i++)
                    if (Bolas[i].NaMesa && Bolas[i].Estado != EstadoMovimento.Parada) return true;
                return false;
            }
        }

        /// <summary>Aplica o golpe do taco na branca e zera o relatório.</summary>
        public void Bater(Tacada t)
        {
            Relatorio = new RelatorioTacada();
            Tempo = 0; _acumulado = 0;
            double R = Mesa.RaioBola;
            double a = t.EfeitoX, b = t.EfeitoY;
            double mag = Math.Sqrt(a * a + b * b);
            if (mag > P.LimiteEfeito) { a *= P.LimiteEfeito / mag; b *= P.LimiteEfeito / mag; }

            // desvio da branca (squirt): efeito à direita empurra a branca um pouco para a esquerda
            var ang = t.Angulo - P.SquirtPorEfeito * a;
            var d = V2.Angulo(ang);
            var d3 = d.ComZ(0);
            var direita = (-d.Perp).ComZ(0);
            double frente = Math.Sqrt(Math.Max(0, 1 - a * a - b * b));
            // Bater fora do centro gasta parte do golpe em giro: v = V·(1 + m/M) / (1 + m/M + 5/2·(a² + b²))
            double mm = Mesa.MassaBola / P.MassaTaco;
            double vBola = t.Velocidade * (1 + mm) / (1 + mm + 2.5 * (a * a + b * b));
            var r = (-d3 * frente + direita * a + V3.Up * b) * R;
            // impulso J = m·V·d no ponto r ⇒ Δω = r × J / I, I = 2/5 m R²
            var w = r.Cross(d3) * (vBola / (0.4 * R * R));

            ref var c = ref Bolas[0];
            c.Vel = d * vBola;
            c.W = w;
            c.Estado = EstadoMovimento.Deslizando;
        }

        /// <summary>Avança em tempo real (para a cena). Retorna true enquanto houver movimento.</summary>
        public bool Avancar(double dt)
        {
            _acumulado += dt;
            while (_acumulado >= P.Passo)
            {
                _acumulado -= P.Passo;
                if (!Passo()) { _acumulado = 0; return false; }
            }
            return EmMovimento;
        }

        /// <summary>Simula até tudo parar (para a IA e os testes).</summary>
        public RelatorioTacada SimularAteParar()
        {
            while (Passo()) { }
            return Relatorio;
        }

        /// <summary>Um passo fixo. Retorna false quando tudo parou.</summary>
        public bool Passo()
        {
            if (!EmMovimento || Tempo >= P.TempoMaximo) { Relatorio.Duracao = Tempo; PararTudo(); return false; }
            double dt = P.Passo;
            for (int i = 0; i < Bolas.Length; i++)
                if (Bolas[i].NaMesa && Bolas[i].Estado != EstadoMovimento.Parada) Atrito(ref Bolas[i], dt);
            for (int i = 0; i < Bolas.Length; i++)
                if (Bolas[i].NaMesa) Bolas[i].Pos += Bolas[i].Vel * dt;
            Tempo += dt;
            ColisoesBolas();
            ColisoesTabelas();
            ColisoesBolas(segundaPassada: true);   // grupos de bolas encostadas: resolve o que a tabela empurrou
            Cacapas();
            return true;
        }

        void PararTudo()
        {
            for (int i = 0; i < Bolas.Length; i++)
                if (Bolas[i].NaMesa) { Bolas[i].Vel = V2.Zero; Bolas[i].W = V3.Zero; Bolas[i].Estado = EstadoMovimento.Parada; }
        }

        // Velocidade do ponto de contato com o pano: u = v + ω × (−R ẑ) = (vx − R ωy, vy + R ωx)
        static V2 Escorregamento(in BolaFis b, double R) => new V2(b.Vel.X - R * b.W.Y, b.Vel.Y + R * b.W.X);

        void Atrito(ref BolaFis b, double dt)
        {
            double R = Mesa.RaioBola, g = P.G;
            var u = Escorregamento(b, R);
            double ul = u.Len;
            double ex = b.W.X, ey = b.W.Y, ez = b.W.Z;

            if (ul > 1e-6)
            {
                // deslizando: atrito contrário ao escorregamento. du = −(7/2) μs g û dt
                double du = 3.5 * P.AtritoDeslize * g * dt;
                double f = du >= ul ? ul / 3.5 : P.AtritoDeslize * g * dt; // não passa do rolamento puro
                var uh = u / ul;
                var dv = -uh * f;
                b.Vel += dv;
                // Δω = (5/2R)·(ẑ × Δv)·(−1)… derivado de τ = r_c × F, r_c = −R ẑ
                ex += -2.5 * f * uh.Y / R;
                ey += 2.5 * f * uh.X / R;
                b.Estado = EstadoMovimento.Deslizando;
            }
            else
            {
                // rolando: desacelera por μr e mantém a condição de rolamento
                double vl = b.Vel.Len;
                double dv = P.AtritoRolamento * g * dt;
                if (vl <= dv) b.Vel = V2.Zero;
                else b.Vel -= b.Vel / vl * dv;
                ex = -b.Vel.Y / R;
                ey = b.Vel.X / R;
                b.Estado = b.Vel.Len2 > 0 ? EstadoMovimento.Rolando : EstadoMovimento.Girando;
            }

            // giro em torno do eixo vertical
            double dwz = 2.5 * (P.AtritoGiroK * R) * g / R * dt;
            if (Math.Abs(ez) <= dwz) ez = 0; else ez -= Math.Sign(ez) * dwz;
            b.W = new V3(ex, ey, ez);

            if (b.Vel.Len < VelParada && Escorregamento(b, R).Len < VelParada && Math.Abs(ez) < GiroParado)
            {
                b.Vel = V2.Zero; b.W = V3.Zero; b.Estado = EstadoMovimento.Parada;
            }
            else if (b.Vel.Len2 == 0 && b.Estado != EstadoMovimento.Deslizando)
            {
                b.Estado = Math.Abs(ez) >= GiroParado ? EstadoMovimento.Girando : EstadoMovimento.Parada;
            }
        }

        void ColisoesBolas(bool segundaPassada = false)
        {
            double R = Mesa.RaioBola, D = 2 * R;
            double I = 0.4 * R * R; // por unidade de massa
            for (int i = 0; i < Bolas.Length; i++)
            {
                if (!Bolas[i].NaMesa) continue;
                for (int j = i + 1; j < Bolas.Length; j++)
                {
                    if (!Bolas[j].NaMesa) continue;
                    if (Bolas[i].Estado == EstadoMovimento.Parada && Bolas[j].Estado == EstadoMovimento.Parada) continue;
                    ref var A = ref Bolas[i];
                    ref var B = ref Bolas[j];
                    var dp = B.Pos - A.Pos;
                    double dist = dp.Len;
                    if (dist >= D || dist < 1e-12) continue;
                    var n = dp / dist;
                    // separa (sem sobreposição)
                    var corr = n * ((D - dist) * 0.5);
                    A.Pos -= corr; B.Pos += corr;

                    var vrel = A.Vel - B.Vel;
                    double vn = vrel.Dot(n);
                    if (vn <= 0) continue; // já se afastando

                    // impulso normal (massa igual): Jn = (1+e)/2 · vn (por unidade de massa)
                    double jn = (1 + P.RestituicaoBolas) * 0.5 * vn;
                    var n3 = n.ComZ(0);
                    // escorregamento entre as superfícies no ponto de contato
                    var vA = A.Vel.ComZ(0) + A.W.Cross(n3 * R);
                    var vB = B.Vel.ComZ(0) + B.W.Cross(-n3 * R);
                    var rel = vA - vB;
                    var tang = rel - n3 * rel.Dot(n3);
                    double tl = tang.Len;
                    V3 jt = V3.Zero;
                    if (tl > 1e-9)
                    {
                        // massa efetiva tangencial do par: 2·(1 + R²/I) = 7 (por unidade de massa)
                        double mu = P.AtritoBolasA + P.AtritoBolasB * Math.Exp(-P.AtritoBolasC * tl);
                        double mag = Math.Min(mu * jn, tl / 7.0);
                        jt = -tang / tl * mag;
                    }
                    var JA = -n3 * jn + jt; // impulso sobre A (por unidade de massa)
                    A.Vel += JA.XY;
                    B.Vel -= JA.XY;
                    A.W += (n3 * R).Cross(JA) / I;
                    B.W += (-n3 * R).Cross(-JA) / I;
                    A.Estado = EstadoMovimento.Deslizando;
                    B.Estado = EstadoMovimento.Deslizando;

                    if (segundaPassada && vn < 0.002) continue;
                    if (Relatorio.PrimeiroContato < 0)
                    {
                        if (A.Id == 0) Relatorio.PrimeiroContato = B.Id;
                        else if (B.Id == 0) Relatorio.PrimeiroContato = A.Id;
                        if (Relatorio.PrimeiroContato >= 0) Relatorio.TempoPrimeiroContato = Tempo;
                    }
                    Relatorio.Eventos.Add(new EventoFisico { Tipo = TipoEvento.BolaBola, A = A.Id, B = B.Id, Intensidade = vn, T = Tempo, Onde = A.Pos + n * R });
                }
            }
        }

        void ColisoesTabelas()
        {
            double R = Mesa.RaioBola;
            double I = 0.4 * R * R;
            double sinT = Math.Max(-0.9, Math.Min(0.9, (Mesa.AlturaTabela - R) / R));
            double cosT = Math.Sqrt(1 - sinT * sinT);
            var segs = Mesa.Segmentos;
            for (int i = 0; i < Bolas.Length; i++)
            {
                if (!Bolas[i].NaMesa) continue;
                ref var b = ref Bolas[i];
                // longe das bordas não há o que testar
                if (Math.Abs(b.Pos.X) < Mesa.MeioW - R - 0.002 && Math.Abs(b.Pos.Y) < Mesa.MeioL - R - 0.002) continue;
                for (int s = 0; s < segs.Count; s++)
                {
                    var seg = segs[s];
                    var q = seg.MaisProximo(b.Pos);
                    var dp = b.Pos - q;
                    double dist = dp.Len;
                    if (dist >= R || dist < 1e-12) continue;
                    var n = dp / dist;       // da tabela para o centro da bola
                    b.Pos += n * (R - dist);
                    double vn = b.Vel.Dot(n);
                    if (vn >= 0) continue;

                    var n3 = n.ComZ(0);
                    // contato acima do centro da bola (nariz da borracha): r_c = −n·R·cosθ + ẑ·R·sinθ
                    var rc = -n3 * (R * cosT) + V3.Up * (R * sinT);
                    // Impulso de corpo rígido no ponto de contato, com a bola presa ao pano (o pano absorve a parte
                    // vertical do impulso, aplicada no ponto de baixo, sem torque). Normal com restituição e atrito de
                    // Coulomb limitado ao "grude": cada parte só tira energia.
                    V3 Dv(V3 j) => new V3(j.X, j.Y, 0) + rc.Cross(j).Cross(rc) / I; // Δv do ponto de contato por impulso j
                    var bW = b.W; var bV = b.Vel;
                    V3 VelContato() => bV.ComZ(0) + bW.Cross(rc);
                    void Aplicar(V3 j) { bV += j.XY; bW += rc.Cross(j) / I; }

                    double vcn = VelContato().Dot(n3);
                    double jn = 0;
                    double eTab = Math.Max(P.RestituicaoTabelaMin, P.RestituicaoTabelaLenta - P.RestituicaoTabelaPorMs * -vn);
                    if (vcn < 0)
                    {
                        jn = -(1 + eTab) * vcn / Dv(n3).Dot(n3);
                        Aplicar(n3 * jn);
                    }
                    else
                    {
                        // o ponto de contato já se afasta (muito efeito): rebate só o centro, sem torque
                        jn = -vn * (1 + eTab);
                        bV += n * jn;
                    }
                    var vc = VelContato();
                    var tang = vc - n3 * vc.Dot(n3);
                    double tl = tang.Len;
                    if (tl > 1e-9)
                    {
                        var t = tang / tl;
                        double grude = tl / Math.Max(1e-9, Dv(t).Dot(t));
                        Aplicar(-t * Math.Min(P.AtritoTabela * jn, grude));
                    }
                    b.Vel = bV; b.W = bW;
                    b.Estado = EstadoMovimento.Deslizando;

                    if (b.Id == 0 && Relatorio.PrimeiroContato < 0) Relatorio.TabelasAntesDoPrimeiroContato++;
                    if (Relatorio.PrimeiroContato >= 0) Relatorio.TabelaDepoisDoContato.Add(b.Id);
                    if (b.Id != 0) Relatorio.BolasQueTocaramTabela.Add(b.Id);
                    Relatorio.Eventos.Add(new EventoFisico { Tipo = seg.Bico ? TipoEvento.Bico : TipoEvento.Tabela, A = b.Id, B = -1, Intensidade = -vn, T = Tempo, Onde = q });
                }
            }
        }

        void Cacapas()
        {
            double R = Mesa.RaioBola;
            var cs = Mesa.Cacapas;
            for (int i = 0; i < Bolas.Length; i++)
            {
                if (!Bolas[i].NaMesa) continue;
                ref var b = ref Bolas[i];
                for (int k = 0; k < cs.Count; k++)
                {
                    var c = cs[k];
                    // cai quando o centro passa por cima do furo (o mesmo do modelo 3D); raspando a borda, não cai
                    if ((b.Pos - c.Furo).Len < c.RaioFuro - R * 0.12 && c.Profundidade(b.Pos) > -R)
                    {
                        Relatorio.Eventos.Add(new EventoFisico { Tipo = TipoEvento.Cacapa, A = b.Id, B = c.Id, Intensidade = b.Vel.Len, T = Tempo, Onde = b.Pos });
                        b.Cacapa = c.Id;
                        b.Pos = c.Fundo;
                        b.NaMesa = false; b.Vel = V2.Zero; b.W = V3.Zero; b.Estado = EstadoMovimento.Cacapada;
                        Relatorio.Encacapadas.Add(b.Id);
                        break;
                    }
                }
            }
        }
    }
}
