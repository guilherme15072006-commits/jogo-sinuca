using System;
using System.Linq;
using Sinuca.Core;
using Sinuca.Core.Rede;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Sinuca.Game
{
    /// <summary>Telas e controles (vidro e ouro líquido, identidade do Áurea).</summary>
    public sealed partial class Jogo2D
    {
        const float LarguraImagemMesa = 3.2f, AlturaImagemMesa = 1.8f;
        Vidro _ui;
        GameObject _inicio, _hud, _resultado, _regras, _painelEfeito, _folhaDecisao, _fila, _vs, _ranking, _apelido;
        Image _barraForca, _ajuste, _pontoEfeito, _bolaEfeitoGrande, _pontoEfeitoGrande, _aviso, _faixa, _liquidoFim;
        Text _txtAviso, _txtForca, _txtFaixa;
        readonly Image[] _tracos = new Image[11];
        Button _encerrar;
        float _avisoAte, _avisoAlfa, _fimTempo;
        Text _txtResultado, _txtResultadoSub, _txtRating, _txtDecisao, _txtDecisaoA, _txtDecisaoB, _txtDeNovo;
        Action _acaoA, _acaoB;
        Vector2 _luz = new Vector2(.3f, .8f);
        bool _resultadoMostrado;

        // início
        Text _txtPerfilNome, _txtPerfilRating, _txtPerfilLinha, _txtInicial, _txtStatus, _txtJogar, _txtJogarSub, _txtSom;
        Image _botaoJogar, _modoBola8, _modoSinuca;
        Text _txtModoBola8, _txtModoSinuca;
        // fila
        Text _txtFilaTempo, _txtFilaInfo, _txtFilaTitulo;
        RectTransform _orbita;
        Image[] _bolasOrbita;
        // vs
        Text[] _txtVsNome = new Text[2], _txtVsInfo = new Text[2];
        Text _txtVsSai, _txtVsModo;
        RectTransform[] _cartaoVs = new RectTransform[2];
        // ranking
        Text _txtRankPos, _txtRankNome, _txtRankRating, _txtRankStats, _txtRankRodape;
        // apelido
        InputField _campoApelido;
        Text _txtApelidoErro;

        static readonly Vector2 C = new Vector2(.5f, .5f), Topo = new Vector2(.5f, 1), Base = new Vector2(.5f, 0);

        void MontarInterface()
        {
            _ui = new Vidro(transform, ShaderVidro, ShaderLiquido, MesaDesfocada, FonteNormal, FonteForte, FonteSerif, TexCirculo);
            var raiz = _ui.Raiz;

            MontarInicio(raiz);
            MontarHud(raiz);

            // ---------------------------------------------------------------- efeito
            _painelEfeito = new GameObject("PainelEfeito", typeof(RectTransform), typeof(Image));
            Vidro.Esticar(Vidro.Rt(_painelEfeito, raiz, C, C, Vector2.zero, Vector2.zero));
            _painelEfeito.GetComponent<Image>().color = new Color(.03f, .03f, .04f, .55f);
            var folhaEf = _ui.Painel(_painelEfeito.transform, "Folha", C, C, Vector2.zero, new Vector2(560, 640), Vidro.RaioLg, 0, .08f, true);
            _ui.Texto(folhaEf.transform, "Titulo", "Efeito", 44, Vidro.Ouro200, TextAnchor.MiddleCenter, Topo, Topo, new Vector2(0, -20), new Vector2(500, 60), serif: true);
            _bolaEfeitoGrande = _ui.Disco(folhaEf.transform, "Branca", C, new Vector2(0, 10), 380, new Color(.93f, .91f, .84f));
            _pontoEfeitoGrande = _ui.Disco(_bolaEfeitoGrande.transform, "Ponto", C, Vector2.zero, 40, new Color(.85f, .12f, .12f));
            _ui.Botao(folhaEf.transform, "Zerar", "Centro", Base, new Vector2(1, 0), new Vector2(-8, 18), new Vector2(200, 56), () => _efeito = Vector2.zero, false, 24);
            _ui.Botao(folhaEf.transform, "Ok", "Pronto", Base, new Vector2(0, 0), new Vector2(8, 18), new Vector2(200, 56), () => { _painelEfeito.SetActive(false); _dedoEfeito = -1; }, true, 24);

            // ---------------------------------------------------------------- decisão / confirmação
            _folhaDecisao = Folha("Decisao", new Vector2(780, 360), out var fd);
            _txtDecisao = _ui.Texto(fd, "Texto", "", 28, Vidro.Claro, TextAnchor.MiddleCenter, C, C, new Vector2(0, 52), new Vector2(720, 170), true);
            var bA = _ui.Botao(fd, "A", "", Base, new Vector2(1, 0), new Vector2(-10, 30), new Vector2(330, 84), () => _acaoA?.Invoke(), true, 28);
            var bB = _ui.Botao(fd, "B", "", Base, new Vector2(0, 0), new Vector2(10, 30), new Vector2(330, 84), () => _acaoB?.Invoke(), false, 28);
            _txtDecisaoA = bA.GetComponentInChildren<Text>(); _txtDecisaoB = bB.GetComponentInChildren<Text>();

            MontarResultado();
            MontarFila(raiz);
            MontarVs(raiz);
            MontarRanking();
            MontarApelido();

            // ---------------------------------------------------------------- regras
            _regras = Folha("Regras", new Vector2(1640, 900), out var fg);
            _ui.Texto(fg, "T1", "Bola 8 (regras mundiais WPA)", 40, Vidro.Ouro200, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(50, -36), new Vector2(760, 56), serif: true);
            _ui.Texto(fg, "R1", RegrasBola8, 22, Vidro.Claro, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(50, -104), new Vector2(740, 680));
            _ui.Texto(fg, "T2", "Sinuca brasileira (CBBS)", 40, Vidro.Ouro200, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(850, -36), new Vector2(760, 56), serif: true);
            _ui.Texto(fg, "R2", RegrasSinuca, 22, Vidro.Claro, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(850, -104), new Vector2(740, 680));
            _ui.Botao(fg, "Fechar", "Entendi", Base, Base, new Vector2(0, 28), new Vector2(320, 76), () => _regras.SetActive(false), true, 28);
        }

        // ==================================================================== INÍCIO
        void MontarInicio(RectTransform raiz)
        {
            _inicio = new GameObject("Inicio", typeof(RectTransform), typeof(Image));
            Vidro.Esticar(Vidro.Rt(_inicio, raiz, C, C, Vector2.zero, Vector2.zero));
            _inicio.GetComponent<Image>().color = new Color(.027f, .027f, .04f, .55f);
            var col = _ui.Painel(_inicio.transform, "Coluna", C, C, new Vector2(0, -6), new Vector2(800, 1010), Vidro.RaioLg, .35f, .06f, true).transform;

            _ui.Texto(col, "Titulo", "Sinuca", 128, Vidro.Ouro200, TextAnchor.MiddleCenter, Topo, Topo, new Vector2(0, -14), new Vector2(760, 150), serif: true);
            _ui.Texto(col, "Sub", "PvP online · ranqueado · regras oficiais", 24, Vidro.TextoFraco, TextAnchor.MiddleCenter, Topo, Topo, new Vector2(0, -158), new Vector2(760, 36));

            // ---- cartão do jogador: inicial, apelido (toque para trocar), rating e campanha
            var cartao = _ui.Painel(col, "Perfil", Topo, Topo, new Vector2(0, -206), new Vector2(680, 132), Vidro.RaioMd, .2f, .07f, true);
            cartao.gameObject.AddComponent<Button>().onClick.AddListener(AbrirApelido);
            var av = _ui.Disco(cartao.transform, "Avatar", new Vector2(0, .5f), new Vector2(72, 0), 92, Vidro.Ouro400);
            _ui.Disco(av.transform, "Fundo", C, Vector2.zero, 84, new Color(.09f, .08f, .07f));
            _txtInicial = _ui.Texto(av.transform, "Inicial", "?", 44, Vidro.Ouro200, TextAnchor.MiddleCenter, C, C, new Vector2(0, 2), new Vector2(84, 84), serif: true);
            _txtPerfilNome = _ui.Texto(cartao.transform, "Nome", "conectando…", 32, Vidro.Claro, TextAnchor.MiddleLeft, new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(136, 22), new Vector2(330, 44), true);
            _txtPerfilLinha = _ui.Texto(cartao.transform, "Linha", "", 20, Vidro.TextoFraco, TextAnchor.MiddleLeft, new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(136, -22), new Vector2(330, 34));
            _txtPerfilRating = _ui.Texto(cartao.transform, "Rating", "", 54, Vidro.Ouro100, TextAnchor.MiddleRight, new Vector2(1, .5f), new Vector2(1, .5f), new Vector2(-30, 12), new Vector2(200, 64), serif: true);
            _ui.Texto(cartao.transform, "RotuloRating", "RATING", 15, Vidro.Ouro200, TextAnchor.MiddleRight, new Vector2(1, .5f), new Vector2(1, .5f), new Vector2(-32, -32), new Vector2(200, 24), true);

            // ---- modalidade
            var bm8 = _ui.Botao(col, "ModoBola8", "Bola 8", Topo, Topo, new Vector2(-172, -366), new Vector2(336, 74), () => EscolherModo("bola8"), false, 28);
            var bms = _ui.Botao(col, "ModoSinuca", "Sinuca brasileira", Topo, Topo, new Vector2(172, -366), new Vector2(336, 74), () => EscolherModo("sinuca"), false, 28);
            _modoBola8 = bm8.GetComponent<Image>(); _modoSinuca = bms.GetComponent<Image>();
            _txtModoBola8 = bm8.GetComponentInChildren<Text>(); _txtModoSinuca = bms.GetComponentInChildren<Text>();

            // ---- chamada principal
            var jogar = _ui.Botao(col, "Jogar", "", Topo, Topo, new Vector2(0, -466), new Vector2(680, 124), JogarOnlineBotao, true, 44);
            _botaoJogar = jogar.GetComponent<Image>();
            _txtJogar = jogar.GetComponentInChildren<Text>();
            _txtJogar.rectTransform.offsetMin = new Vector2(0, 26);
            _txtJogar.text = "Jogar online";
            _txtJogarSub = _ui.Texto(jogar.transform, "Sub", "", 20, Vidro.Ouro100, TextAnchor.MiddleCenter, Base, Base, new Vector2(0, 14), new Vector2(640, 30));

            // ---- atalhos
            var nomes = new[] { "Ranking", "Treino", "Regras", "Som" };
            Action[] acoes = { AbrirRanking, () => NovoTreino(_online?.ModoPreferido ?? "bola8"), () => _regras.SetActive(true), AlternarSom };
            for (int i = 0; i < 4; i++)
            {
                var b = _ui.Botao(col, nomes[i], nomes[i], Topo, Topo, new Vector2(-255 + i * 170, -634), new Vector2(160, 70), acoes[i], false, 24);
                if (i == 3) _txtSom = b.GetComponentInChildren<Text>();
            }
            _txtStatus = _ui.Texto(col, "Status", "", 20, Vidro.TextoFraco, TextAnchor.MiddleCenter, Topo, Topo, new Vector2(0, -712), new Vector2(720, 60));
            _ui.Texto(col, "Dicas", "Arraste na mesa para mirar · puxe o tubo de ouro para baixo e solte para bater · 45 s por tacada",
                      19, Vidro.TextoFraco, TextAnchor.MiddleCenter, Base, Base, new Vector2(0, 30), new Vector2(720, 70));
        }

        void AlternarSom()
        {
            _sons.Ligado = !_sons.Ligado;
            _txtSom.text = _sons.Ligado ? "Som" : "Mudo";
        }

        void EscolherModo(string modo)
        {
            if (_online != null) _online.ModoPreferido = modo;
            _modoEscolhido = modo;
            AtualizarModoEscolhido();
        }

        void AtualizarModoEscolhido()
        {
            bool b8 = _modoEscolhido != "sinuca";
            _ui.Acender(_modoBola8, b8 ? 1 : 0); _modoBola8.material.SetFloat("_Ouro", b8 ? .8f : 0);
            _ui.Acender(_modoSinuca, b8 ? 0 : 1); _modoSinuca.material.SetFloat("_Ouro", b8 ? 0 : .8f);
            _txtModoBola8.color = b8 ? Vidro.Ouro100 : Vidro.TextoFraco;
            _txtModoSinuca.color = b8 ? Vidro.TextoFraco : Vidro.Ouro100;
        }

        void AtualizarInicio()
        {
            var o = _online;
            bool pronto = o != null && o.Pronto;
            var p = o?.Perfil;
            if (p != null)
            {
                _txtPerfilNome.text = p.Apelido;
                _txtInicial.text = p.Apelido.Length > 0 ? char.ToUpperInvariant(p.Apelido[0]).ToString() : "?";
                _txtPerfilRating.text = p.Rating.ToString();
                _txtPerfilLinha.text = p.Partidas == 0
                    ? "toque para trocar o apelido · ainda sem partidas"
                    : $"{p.Vitorias}V  {p.Derrotas}D  ·  {p.Aproveitamento}%  ·  #{p.Posicao}" + (p.Sequencia >= 2 ? $"  ·  {p.Sequencia} seguidas" : "");
            }
            else
            {
                _txtPerfilNome.text = o == null || !o.TemServidor ? "Offline" : "conectando…";
                _txtPerfilLinha.text = "";
                _txtPerfilRating.text = "—";
                _txtInicial.text = "?";
            }
            _botaoJogar.color = new Color(1, 1, 1, pronto ? 1 : .45f);
            _txtJogarSub.text = pronto ? (_modoEscolhido == "sinuca" ? "sinuca brasileira · 1 contra 1" : "bola 8 · 1 contra 1") : "";
            if (o == null || !o.TemServidor) _txtStatus.text = "Online não configurado neste build (veja servidor/README.md). O treino funciona.";
            else if (!pronto) _txtStatus.text = o.UltimoErro != null ? $"Sem conexão com o servidor ({o.UltimoErro}). Tentando de novo…" : "Conectando ao servidor…";
            else _txtStatus.text = o.Conectado ? "" : "Conexão instável…";
        }

        // ==================================================================== HUD (controles da tacada)
        void MontarHud(RectTransform raiz)
        {
            _hud = new GameObject("HUD", typeof(RectTransform));
            Vidro.Esticar(Vidro.Rt(_hud, raiz, C, C, Vector2.zero, Vector2.zero));

            var bMenu = _ui.Botao(_hud.transform, "BotaoMenu", "", new Vector2(0, 1), new Vector2(0, 1), new Vector2(22, -14), new Vector2(84, 84), Sair, false, 44);
            for (int i = -1; i <= 1; i++)
            {
                var barra = new GameObject("Barra", typeof(RectTransform), typeof(Image));
                Vidro.Rt(barra, bMenu.transform, C, C, new Vector2(0, i * 13), new Vector2(34, 4));
                var bi = barra.GetComponent<Image>(); bi.color = Vidro.Ouro200; bi.raycastTarget = false;
            }

            _barraForca = _ui.Liquido(_hud.transform, "Forca", new Vector2(0, .5f), C, new Vector2(66, -40), new Vector2(80, 580));
            _txtForca = _ui.Texto(_hud.transform, "RotuloForca", "FORÇA", 18, Vidro.Ouro200, TextAnchor.MiddleCenter, new Vector2(0, .5f), C, new Vector2(66, 270), new Vector2(160, 30), true);
            _ui.Texto(_hud.transform, "DicaForca", "puxe", 17, Vidro.TextoFraco, TextAnchor.MiddleCenter, new Vector2(0, .5f), C, new Vector2(66, -350), new Vector2(160, 30));

            _ajuste = _ui.Painel(_hud.transform, "Ajuste", new Vector2(1, .5f), C, new Vector2(-62, 120), new Vector2(70, 300), 35, 0, .06f);
            for (int i = 0; i < _tracos.Length; i++)
            {
                var g = new GameObject("Traco", typeof(RectTransform), typeof(Image));
                Vidro.Rt(g, _ajuste.transform, C, C, Vector2.zero, new Vector2(40, 3));
                _tracos[i] = g.GetComponent<Image>(); _tracos[i].raycastTarget = false;
            }

            var orbe = _ui.Painel(_hud.transform, "Efeito", new Vector2(1, .5f), C, new Vector2(-72, -150), new Vector2(130, 130), 65, 0, .06f, true);
            orbe.gameObject.AddComponent<Button>().onClick.AddListener(() => { if (PossoJogar) _painelEfeito.SetActive(true); });
            _ui.Disco(orbe.transform, "Branca", C, Vector2.zero, 98, new Color(.93f, .91f, .84f));
            _pontoEfeito = _ui.Disco(orbe.transform, "Ponto", C, Vector2.zero, 20, new Color(.85f, .12f, .12f));

            _faixa = _ui.Painel(_hud.transform, "Faixa", Base, Base, new Vector2(0, 84), new Vector2(620, 50), 25, .6f);
            _txtFaixa = _ui.Texto(_faixa.transform, "Texto", "", 24, Vidro.Ouro100, TextAnchor.MiddleCenter, C, C, Vector2.zero, new Vector2(680, 50), true);
            _aviso = _ui.Painel(_hud.transform, "Aviso", Base, Base, new Vector2(0, 16), new Vector2(1000, 60), 30);
            _txtAviso = _ui.Texto(_aviso.transform, "Texto", "", 25, Vidro.Claro, TextAnchor.MiddleCenter, C, C, Vector2.zero, new Vector2(970, 54), true);
            _encerrar = _ui.Botao(_hud.transform, "Encerrar", "Encerrar partida", Base, Base, new Vector2(0, 146), new Vector2(360, 70), EncerrarPartida, true, 26);
        }

        void EncerrarPartida()
        {
            if (!PossoJogar || !_modo.PodeEncerrar) return;
            if (_tipo == Tipo.Online)
            {
                var (prox, venc) = _partida.PrepararEncerrar();
                _modo.Encerrar();
                _online.Enviar(TipoAcao.Encerrar, null, prox, venc);
            }
            else _modo.Encerrar();
            FimDaPartida();
        }

        // ==================================================================== FILA (matchmaking)
        void MontarFila(RectTransform raiz)
        {
            _fila = Folha("Fila", new Vector2(760, 640), out var f);
            _txtFilaTitulo = _ui.Texto(f, "Titulo", "Procurando adversário", 48, Vidro.Ouro200, TextAnchor.MiddleCenter, Topo, Topo, new Vector2(0, -34), new Vector2(720, 64), serif: true);
            // bolas em órbita (a "roleta" da fila)
            var o = new GameObject("Orbita", typeof(RectTransform));
            _orbita = Vidro.Rt(o, f, C, C, new Vector2(0, 40), new Vector2(240, 240));
            _bolasOrbita = new Image[8];
            for (int i = 0; i < 8; i++)
            {
                _bolasOrbita[i] = BolaUI(_orbita, C, Vector2.zero, 46);
                ConfigurarBolaUI(_bolasOrbita[i], i == 0 ? 8 : i, _modoEscolhido);
            }
            _txtFilaTempo = _ui.Texto(o.transform, "Tempo", "0:00", 44, Vidro.Claro, TextAnchor.MiddleCenter, C, C, Vector2.zero, new Vector2(200, 60), true);
            _txtFilaInfo = _ui.Texto(f, "Info", "", 22, Vidro.TextoFraco, TextAnchor.MiddleCenter, Base, Base, new Vector2(0, 140), new Vector2(700, 70));
            _ui.Botao(f, "Cancelar", "Cancelar", Base, Base, new Vector2(0, 30), new Vector2(320, 80), CancelarFila, false, 28);
        }

        void MostrarFila()
        {
            Esconder();
            _fila.SetActive(true);
            _filaDesde = Time.time;
            int[] bola8 = { 8, 1, 9, 3, 11, 5, 13, 7 };
            for (int i = 0; i < _bolasOrbita.Length; i++)
                ConfigurarBolaUI(_bolasOrbita[i], _modoEscolhido == "sinuca" ? 1 + i % 7 : bola8[i], _modoEscolhido);
        }

        float _filaDesde;

        void AtualizarFila()
        {
            if (!_fila.activeSelf) return;
            float t = Time.time - _filaDesde;
            int s = Mathf.FloorToInt(t);
            _txtFilaTempo.text = $"{s / 60}:{s % 60:00}";
            float raio = 104;
            for (int i = 0; i < _bolasOrbita.Length; i++)
            {
                float a = t * 1.6f + i * Mathf.PI * 2 / _bolasOrbita.Length;
                // "respira": as bolas se afastam e voltam como numa roleta
                float r = raio + Mathf.Sin(t * 2.2f + i) * 6;
                _bolasOrbita[i].rectTransform.anchoredPosition = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                _bolasOrbita[i].material.SetVector("_Giro", new Vector4(t * 3 + i, 0.32f, 0, 0));
            }
            var fila = _online?.Fila;
            string modo = (fila?.Modo ?? _modoEscolhido) == "sinuca" ? "sinuca brasileira" : "bola 8";
            if (fila == null || fila.Estado != "fila") _txtFilaInfo.text = $"{modo} · entrando na fila…";
            else
            {
                string gente = fila.NaFila <= 1 ? "só você na fila agora" : $"{fila.NaFila} na fila";
                if (fila.Jogando > 0) gente += $" · {fila.Jogando} jogando";
                _txtFilaInfo.text = $"{modo} · {gente}\nadversários até ±{fila.Janela} de rating (abre com a espera)";
            }
            _txtFilaTitulo.text = _online != null && !_online.Conectado && t > 3 ? "Reconectando…" : "Procurando adversário";
        }

        // ==================================================================== VS (adversário encontrado)
        void MontarVs(RectTransform raiz)
        {
            _vs = new GameObject("VS", typeof(RectTransform), typeof(Image));
            Vidro.Esticar(Vidro.Rt(_vs, raiz, C, C, Vector2.zero, Vector2.zero));
            _vs.GetComponent<Image>().color = new Color(.02f, .02f, .03f, .62f);
            for (int j = 0; j < 2; j++)
            {
                var cartao = _ui.Painel(_vs.transform, "Cartao" + j, C, C, new Vector2(j == 0 ? -330 : 330, 0), new Vector2(520, 360), Vidro.RaioLg, j == 0 ? .7f : .25f, .08f);
                _cartaoVs[j] = cartao.rectTransform;
                var av = _ui.Disco(cartao.transform, "Avatar", Topo, new Vector2(0, -96), 128, j == 0 ? Vidro.Ouro400 : new Color(.85f, .85f, .9f));
                _ui.Disco(av.transform, "Fundo", C, Vector2.zero, 118, new Color(.09f, .08f, .07f));
                _ui.Texto(av.transform, "Inicial", "", 64, j == 0 ? Vidro.Ouro200 : Vidro.Claro, TextAnchor.MiddleCenter, C, C, new Vector2(0, 3), new Vector2(118, 118), serif: true);
                _txtVsNome[j] = _ui.Texto(cartao.transform, "Nome", "", 40, Vidro.Claro, TextAnchor.MiddleCenter, Base, Base, new Vector2(0, 104), new Vector2(500, 56), true);
                _ui.Texto(cartao.transform, "Rotulo", j == 0 ? "VOCÊ" : "ADVERSÁRIO", 16, Vidro.Ouro200, TextAnchor.MiddleCenter, Topo, Topo, new Vector2(0, -16), new Vector2(300, 24), true);
            }
            // a linha de baixo de cada cartão: rating · campanha
            for (int j = 0; j < 2; j++)
                _txtVsInfo[j] = _ui.Texto(_cartaoVs[j], "Info", "", 22, Vidro.TextoFraco, TextAnchor.MiddleCenter, Base, Base, new Vector2(0, 56), new Vector2(500, 34));
            _ui.Texto(_vs.transform, "VS", "VS", 110, Vidro.Ouro100, TextAnchor.MiddleCenter, C, C, new Vector2(0, 6), new Vector2(200, 130), serif: true);
            _txtVsModo = _ui.Texto(_vs.transform, "Modo", "", 26, Vidro.Ouro200, TextAnchor.MiddleCenter, C, C, new Vector2(0, 250), new Vector2(900, 40), true);
            _txtVsSai = _ui.Texto(_vs.transform, "Sai", "", 30, Vidro.Claro, TextAnchor.MiddleCenter, C, C, new Vector2(0, -240), new Vector2(900, 46), true);
            _vs.SetActive(false);
        }

        void MostrarVs(InfoPartida info)
        {
            _vs.SetActive(true);
            _vsDesde = Time.time;
            int eu = info.Eu;
            for (int lado = 0; lado < 2; lado++)
            {
                var j = info.Jogadores[lado == 0 ? eu : 1 - eu];
                _txtVsNome[lado].text = j.Apelido;
                int derrotas = j.Partidas - j.Vitorias;
                _txtVsInfo[lado].text = j.Partidas == 0 ? $"{j.Rating} · estreante" : $"{j.Rating} · {j.Vitorias}V {derrotas}D";
                var inicial = _cartaoVs[lado].Find("Avatar/Inicial")?.GetComponent<Text>();
                if (inicial) inicial.text = j.Apelido.Length > 0 ? char.ToUpperInvariant(j.Apelido[0]).ToString() : "?";
            }
            _txtVsModo.text = info.Modo == "sinuca" ? "SINUCA BRASILEIRA · RANQUEADA" : "BOLA 8 · RANQUEADA";
            _txtVsSai.text = info.QuemSai == eu ? "Sorteio: você sai." : $"Sorteio: {info.Jogadores[1 - eu].Apelido} sai.";
        }

        float _vsDesde = -10;
        const float DuracaoVs = 3.2f;
        bool IntroAtiva => _vs != null && _vs.activeSelf;

        void AtualizarVs()
        {
            if (!_vs.activeSelf) return;
            float t = Time.time - _vsDesde;
            // os cartões entram dos lados com mola e saem juntos no fim
            for (int lado = 0; lado < 2; lado++)
            {
                float e = Mola(Mathf.Clamp01(t / 0.55f));
                float s = lado == 0 ? -1 : 1;
                float x = Mathf.Lerp(s * 1400, s * 330, e);
                if (t > DuracaoVs - 0.35f) x = Mathf.Lerp(s * 330, s * 1400, Mathf.SmoothStep(0, 1, (t - (DuracaoVs - 0.35f)) / 0.35f));
                _cartaoVs[lado].anchoredPosition = new Vector2(x, 0);
            }
            if (t >= DuracaoVs) _vs.SetActive(false);
        }

        /// <summary>Mola subamortecida 0→1 (passa um pouco e volta).</summary>
        static float Mola(float x) => 1 - Mathf.Exp(-6 * x) * Mathf.Cos(9 * x);

        // ==================================================================== RESULTADO
        void MontarResultado()
        {
            _resultado = Folha("Resultado", new Vector2(820, 560), out var fr);
            _liquidoFim = _ui.Liquido(fr, "Ouro", C, C, Vector2.zero, new Vector2(800, 540));
            _txtResultado = _ui.Texto(fr, "Titulo", "", 84, Vidro.Ouro100, TextAnchor.MiddleCenter, Topo, Topo, new Vector2(0, -30), new Vector2(780, 110), serif: true);
            _txtResultadoSub = _ui.Texto(fr, "Sub", "", 28, Vidro.Claro, TextAnchor.MiddleCenter, C, C, new Vector2(0, 66), new Vector2(760, 90), true);
            _txtRating = _ui.Texto(fr, "Rating", "", 34, Vidro.Ouro200, TextAnchor.MiddleCenter, C, C, new Vector2(0, -26), new Vector2(760, 90), true);
            var deNovo = _ui.Botao(fr, "DeNovo", "Jogar de novo", Base, new Vector2(1, 0), new Vector2(-10, 34), new Vector2(340, 88), JogarDeNovo, true, 30);
            _txtDeNovo = deNovo.GetComponentInChildren<Text>();
            _ui.Botao(fr, "Inicio", "Início", Base, new Vector2(0, 0), new Vector2(10, 34), new Vector2(340, 88), VoltarAoInicio, false, 30);
        }

        void JogarDeNovo()
        {
            if (_tipo == Tipo.Treino) { NovoTreino(_modo.Codigo); return; }
            _online.Largar();
            JogarOnline(_modo.Codigo);
        }

        void VoltarAoInicio()
        {
            if (_tipo == Tipo.Online) _online?.Largar();
            MostrarInicio();
        }

        /// <summary>A partida acabou (regras aqui, ou o servidor: W.O./desistência). Mostra o resultado uma vez.</summary>
        void FimDaPartida()
        {
            if (_tela != Tela.Jogo && _tela != Tela.Resultado) return;
            _tela = Tela.Resultado;
            _rolando = false;
            _folhaDecisao.SetActive(false);
            _painelEfeito.SetActive(false);
            _hud.SetActive(false);
            _resultado.SetActive(true);
            if (!_resultadoMostrado) { _fimTempo = 0; }
            AtualizarResultado();
            if (!_resultadoMostrado)
            {
                _resultadoMostrado = true;
                bool venceu = _tipo == Tipo.Treino || VencedorFinal == _eu;
                _sons.Fim(venceu);
            }
        }

        int VencedorFinal => _infoFim?.Vencedor ?? (_modo.Encerrada ? _modo.Vencedor : -1);

        void AtualizarResultado()
        {
            int v = Mathf.Max(0, VencedorFinal);
            if (_tipo == Tipo.Treino)
            {
                _txtResultado.text = "Fim do treino";
                _txtResultadoSub.text = TextoPlacarFinal();
                _txtRating.text = "treino não vale rating";
                _txtDeNovo.text = "Treinar de novo";
                return;
            }
            bool venceu = v == _eu;
            string motivo = _infoFim?.Motivo ?? "normal";
            _txtResultado.text = venceu ? "Vitória!" : "Derrota";
            _txtResultado.color = venceu ? Vidro.Ouro100 : Vidro.Claro;
            string adv = _nomes[1 - _eu];
            _txtResultadoSub.text = motivo switch
            {
                "wo" => venceu ? $"{adv} saiu ou deixou o tempo acabar (W.O.)." : "Você ficou sem jogar e perdeu por W.O.",
                "desistencia" => venceu ? $"{adv} desistiu." : "Você desistiu.",
                _ => TextoPlacarFinal(),
            };
            var d = _infoFim?.Delta;
            if (d.HasValue)
            {
                int antes = _infoFim.Jogadores[_eu].Rating;
                _txtRating.text = $"{(d.Value >= 0 ? "+" : "−")}{Math.Abs(d.Value)}  ·  rating {antes + d.Value}";
                _txtRating.color = d.Value >= 0 ? Vidro.Ouro200 : Vidro.Perigo;
            }
            else if (motivo == "desistencia" && !venceu)
            {
                _txtRating.text = "a derrota conta no ranking";
                _txtRating.color = Vidro.TextoFraco;
            }
            else
            {
                _txtRating.text = _online != null && _online.EnviandoAcao ? "registrando a partida…" : "calculando o rating…";
                _txtRating.color = Vidro.TextoFraco;
            }
            _txtDeNovo.text = "Nova partida";
        }

        string TextoPlacarFinal()
        {
            if (_modo is ModalidadeSinuca ms) return $"{_nomes[0]}  {ms.Partida.Placar[0]}  ×  {ms.Partida.Placar[1]}  {_nomes[1]}";
            return (_modo as ModalidadeBola8)?.Partida.UltimaDecisao?.Texto ?? "";
        }

        // ==================================================================== RANKING
        void MontarRanking()
        {
            _ranking = Folha("Ranking", new Vector2(1100, 920), out var f);
            _ui.Texto(f, "Titulo", "Ranking", 56, Vidro.Ouro200, TextAnchor.MiddleCenter, Topo, Topo, new Vector2(0, -24), new Vector2(900, 72), serif: true);
            var cab = new Vector2(0, -108);
            _ui.Texto(f, "C1", "#", 18, Vidro.Ouro200, TextAnchor.MiddleRight, Topo, Topo, cab + new Vector2(-430, 0), new Vector2(80, 26), true);
            _ui.Texto(f, "C2", "JOGADOR", 18, Vidro.Ouro200, TextAnchor.MiddleLeft, Topo, Topo, cab + new Vector2(-170, 0), new Vector2(400, 26), true);
            _ui.Texto(f, "C3", "RATING", 18, Vidro.Ouro200, TextAnchor.MiddleRight, Topo, Topo, cab + new Vector2(170, 0), new Vector2(160, 26), true);
            _ui.Texto(f, "C4", "CAMPANHA", 18, Vidro.Ouro200, TextAnchor.MiddleRight, Topo, Topo, cab + new Vector2(390, 0), new Vector2(240, 26), true);
            var lin = new Vector2(0, -140);
            _txtRankPos = _ui.Texto(f, "Pos", "", 24, Vidro.TextoFraco, TextAnchor.UpperRight, Topo, Topo, lin + new Vector2(-430, 0), new Vector2(80, 640));
            _txtRankNome = _ui.Texto(f, "Nome", "", 24, Vidro.Claro, TextAnchor.UpperLeft, Topo, Topo, lin + new Vector2(-170, 0), new Vector2(400, 640), true);
            _txtRankRating = _ui.Texto(f, "Rating", "", 24, Vidro.Ouro100, TextAnchor.UpperRight, Topo, Topo, lin + new Vector2(170, 0), new Vector2(160, 640), true);
            _txtRankStats = _ui.Texto(f, "Stats", "", 22, Vidro.TextoFraco, TextAnchor.UpperRight, Topo, Topo, lin + new Vector2(390, 0), new Vector2(240, 640));
            foreach (var t in new[] { _txtRankPos, _txtRankNome, _txtRankRating, _txtRankStats }) t.lineSpacing = 1.12f;
            _txtRankRodape = _ui.Texto(f, "Rodape", "", 20, Vidro.TextoFraco, TextAnchor.MiddleCenter, Base, Base, new Vector2(0, 120), new Vector2(980, 30));
            _ui.Botao(f, "Fechar", "Fechar", Base, Base, new Vector2(0, 26), new Vector2(320, 76), () => _ranking.SetActive(false), true, 28);
        }

        void AbrirRanking()
        {
            _ranking.SetActive(true);
            PreencherRanking();
            _online?.AtualizarRanking(PreencherRanking);
        }

        void PreencherRanking()
        {
            var l = _online?.Ranking;
            var eu = _online?.Perfil;
            if (l == null || l.Count == 0)
            {
                _txtRankPos.text = _txtRankRating.text = _txtRankStats.text = "";
                _txtRankNome.text = _online == null || !_online.TemServidor ? "Online não configurado." : "Ninguém ranqueado ainda. Jogue a primeira partida!";
                _txtRankRodape.text = "";
                return;
            }
            string Linha(string s, LinhaRanking r) => eu != null && r.Apelido == eu.Apelido && r.Rating == eu.Rating ? $"<color=#F5D77A>{s}</color>" : s;
            var mostra = l.Take(18).ToList();
            _txtRankPos.text = string.Join("\n", mostra.Select(r => Linha(r.Posicao.ToString(), r)));
            _txtRankNome.text = string.Join("\n", mostra.Select(r => Linha((r.Posicao <= 3 ? "● " : "") + r.Apelido, r)));
            _txtRankRating.text = string.Join("\n", mostra.Select(r => Linha(r.Rating.ToString(), r)));
            _txtRankStats.text = string.Join("\n", mostra.Select(r => Linha($"{r.Vitorias}/{r.Partidas}  ·  {(r.Partidas == 0 ? 0 : 100 * r.Vitorias / r.Partidas)}%", r)));
            _txtRankRodape.text = eu != null && eu.Partidas > 0 ? $"Você: #{eu.Posicao} · {eu.Rating} · melhor sequência {eu.MelhorSequencia}" : "Jogue uma partida online para entrar no ranking.";
        }

        // ==================================================================== APELIDO
        void MontarApelido()
        {
            _apelido = Folha("Apelido", new Vector2(760, 420), out var f);
            _ui.Texto(f, "Titulo", "Seu apelido", 48, Vidro.Ouro200, TextAnchor.MiddleCenter, Topo, Topo, new Vector2(0, -30), new Vector2(700, 64), serif: true);
            var caixa = _ui.Painel(f, "Caixa", C, C, new Vector2(0, 30), new Vector2(620, 92), Vidro.RaioMd, .4f, .1f, true);
            var txt = _ui.Texto(caixa.transform, "Texto", "", 36, Vidro.Claro, TextAnchor.MiddleCenter, C, C, Vector2.zero, new Vector2(580, 80), true);
            var dica = _ui.Texto(caixa.transform, "Dica", "3 a 16 letras", 30, Vidro.TextoFraco, TextAnchor.MiddleCenter, C, C, Vector2.zero, new Vector2(580, 80));
            _campoApelido = caixa.gameObject.AddComponent<InputField>();
            _campoApelido.textComponent = txt;
            _campoApelido.placeholder = dica;
            _campoApelido.characterLimit = 16;
            _campoApelido.lineType = InputField.LineType.SingleLine;
            _txtApelidoErro = _ui.Texto(f, "Erro", "", 20, Vidro.Perigo, TextAnchor.MiddleCenter, C, C, new Vector2(0, -38), new Vector2(700, 30));
            _ui.Botao(f, "Salvar", "Salvar", Base, new Vector2(1, 0), new Vector2(-10, 28), new Vector2(300, 80), SalvarApelido, true, 28);
            _ui.Botao(f, "Cancelar", "Cancelar", Base, new Vector2(0, 0), new Vector2(10, 28), new Vector2(300, 80), () => _apelido.SetActive(false), false, 28);
        }

        void AbrirApelido()
        {
            if (_online == null || !_online.Pronto) return;
            _campoApelido.text = _online.Perfil?.Apelido ?? "";
            _txtApelidoErro.text = "";
            _apelido.SetActive(true);
            _campoApelido.ActivateInputField();
        }

        void SalvarApelido()
        {
            var a = (_campoApelido.text ?? "").Trim();
            if (a.Length < 3) { _txtApelidoErro.text = "Use de 3 a 16 letras."; return; }
            _txtApelidoErro.text = "salvando…";
            _online.TrocarApelido(a, (ok, erro) =>
            {
                if (ok) { _apelido.SetActive(false); PlayerPrefs.SetString("sinuca.apelido", a); }
                else _txtApelidoErro.text = erro ?? "não deu certo";
            });
        }

        // ==================================================================== utilidades
        GameObject Folha(string nome, Vector2 tam, out Transform conteudo)
        {
            var veu = new GameObject(nome, typeof(RectTransform), typeof(Image));
            Vidro.Esticar(Vidro.Rt(veu, _ui.Raiz, C, C, Vector2.zero, Vector2.zero));
            veu.GetComponent<Image>().color = new Color(.027f, .027f, .04f, .5f);
            conteudo = _ui.Painel(veu.transform, "Folha", C, C, Vector2.zero, tam, Vidro.RaioLg, .25f, .08f, true).transform;
            veu.SetActive(false);
            return veu;
        }

        void Esconder()
        {
            _inicio.SetActive(false); _hud.SetActive(false); _resultado.SetActive(false); _regras.SetActive(false);
            _painelEfeito.SetActive(false); _folhaDecisao.SetActive(false); _fila.SetActive(false); _ranking.SetActive(false);
            _apelido.SetActive(false);
        }

        void MostrarInicio()
        {
            Esconder();
            _vs.SetActive(false);
            _tela = Tela.Inicio;
            _rolando = false;
            _inicio.SetActive(true);
            if (_online != null) _modoEscolhido = _online.ModoPreferido;
            AtualizarModoEscolhido();
            AtualizarInicio();
        }

        void MostrarDecisao(ResultadoTacada r)
        {
            _folhaDecisao.SetActive(true);
            if (r.PodeArrumarDeNovo)
            {
                _txtDecisao.text = "Saída ilegal do adversário.\nJogar com as bolas como estão ou arrumar o triângulo e sair?";
                _txtDecisaoA.text = "Jogar assim"; _txtDecisaoB.text = "Arrumar e sair";
                _acaoA = () => { _modo.Aceitar(); _folhaDecisao.SetActive(false); ComecarVez(); };
                _acaoB = () => { Decidir(Escolha.Arrumar); };
            }
            else
            {
                _txtDecisao.text = (r.Falta ? "O adversário fez falta." : "O adversário jogou colorida e errou.") + "\nJogar ou devolver a vez?";
                _txtDecisaoA.text = "Jogar"; _txtDecisaoB.text = "Passar a vez";
                _acaoA = () => { _modo.Aceitar(); _folhaDecisao.SetActive(false); ComecarVez(); };
                _acaoB = () => { Decidir(Escolha.Recusar); };
            }
        }

        /// <summary>Recusar a vez ou arrumar de novo: muda a mesa ou a vez, então vai para o adversário.</summary>
        void Decidir(string escolha)
        {
            _folhaDecisao.SetActive(false);
            int semente = new System.Random().Next(1, int.MaxValue);
            if (_tipo == Tipo.Online)
            {
                var (dados, prox) = _partida.PrepararDecisao(escolha, semente);
                _partida.AplicarDecisao(escolha, semente);
                _online.Enviar(TipoAcao.Decisao, dados, prox);
            }
            else _partida.AplicarDecisao(escolha, semente);
            _versaoMesa++;
            ComecarVez();
        }

        void Sair()
        {
            if (_tela == Tela.Jogo && _tipo == Tipo.Online && !_modo.Encerrada)
            {
                _folhaDecisao.SetActive(true);
                _txtDecisao.text = "Desistir da partida?\nConta como derrota no ranking.";
                _txtDecisaoA.text = "Continuar"; _txtDecisaoB.text = "Desistir";
                _acaoA = () => _folhaDecisao.SetActive(false);
                _acaoB = () =>
                {
                    _folhaDecisao.SetActive(false);
                    _online.Desistir();
                    _modo.Desistir(_eu);
                    _infoFim = new InfoPartida { Id = _online.Partida?.Id ?? "", Eu = _eu, Vencedor = 1 - _eu, Motivo = "desistencia", Estado = "encerrada" };
                    FimDaPartida();
                };
                return;
            }
            if (_tipo == Tipo.Online) _online?.Largar();
            MostrarInicio();
        }

        void Avisar(string s, bool perigo = false)
        {
            if (_txtAviso == null || string.IsNullOrEmpty(s)) return;
            _txtAviso.text = s;
            _txtAviso.color = perigo ? Vidro.Perigo : Vidro.Claro;
            _avisoAte = Time.time + 3.5f;
        }

        void AtualizarInterface(float dt)
        {
            var m = Mouse.current;
            if (m != null) _luz = m.position.ReadValue() / new Vector2(Screen.width, Screen.height);
            _ui.Atualizar(Camera, _luz, LarguraImagemMesa, AlturaImagemMesa);
            float alvo = Time.time < _avisoAte ? 1 : 0;
            _avisoAlfa = Mathf.MoveTowards(_avisoAlfa, alvo, dt * 4);
            _aviso.gameObject.SetActive(_avisoAlfa > 0.01f);
            _ui.Opacidade(_aviso, _avisoAlfa);
            var ct = _txtAviso.color; ct.a = _avisoAlfa; _txtAviso.color = ct;
            AtualizarFila();
            AtualizarVs();
            if (_inicio.activeSelf) AtualizarInicio();
            if (_tela == Tela.Resultado)
            {
                _fimTempo += dt;
                _liquidoFim.material.SetFloat("_Nivel", Mathf.SmoothStep(0, 0.42f, Mathf.Clamp01(_fimTempo / 1.6f)));
                _liquidoFim.material.SetFloat("_Agito", 1.2f);
                AtualizarResultado();
                return;
            }
            if (_tela != Tela.Jogo) return;

            bool remoto = _tipo == Tipo.Online && !MinhaVezOnline;
            string faixaTxt = "";
            if (IntroAtiva) faixaTxt = "";
            else if (_rolando) faixaTxt = "";
            else if (remoto && !_modo.Encerrada)
            {
                if (_online != null && !_online.AdvOnline) faixaTxt = $"{_nomes[1 - _eu]} sem conexão… aguardando";
                else if (_folhaDecisaoRemota) faixaTxt = $"{_nomes[1 - _eu]} está decidindo…";
                else faixaTxt = $"Vez de {_nomes[1 - _eu]}";
            }
            else if (_modo.BrancaNaMao) faixaTxt = "Branca na mão: arraste a branca";
            else if (_tipo == Tipo.Online && _online != null && !_online.Conectado) faixaTxt = "Reconectando…";
            _faixa.gameObject.SetActive(faixaTxt.Length > 0);
            _txtFaixa.text = faixaTxt;

            bool mira = PossoJogar;
            var mt = _barraForca.material;
            mt.SetFloat("_Nivel", Mathf.Lerp(mt.GetFloat("_Nivel"), _forca, 1 - Mathf.Exp(-dt * 18)));
            mt.SetFloat("_Agito", _dedoForca >= 0 ? 1.6f : 0.6f);
            mt.SetFloat("_Quente", _forca);
            _barraForca.color = new Color(1, 1, 1, mira ? 1 : .35f);
            _ajuste.color = new Color(1, 1, 1, mira ? 1 : .35f);
            _txtForca.text = _forca > 0.01f ? $"{Mathf.RoundToInt(_forca * 100)}%" : "FORÇA";

            var ra = _ajuste.rectTransform.rect;
            float util = Mathf.Max(1, ra.height - 40);
            float desloc = (float)(_angulo * 180 / Math.PI * 9);
            for (int i = 0; i < _tracos.Length; i++)
            {
                float y = -ra.height / 2 + 20 + (((i * 40 + desloc) % util) + util) % util;
                _tracos[i].rectTransform.anchoredPosition = new Vector2(0, y);
                float meio = 1 - Mathf.Abs(y) / (ra.height / 2);
                _tracos[i].color = new Color(Vidro.Ouro200.r, Vidro.Ouro200.g, Vidro.Ouro200.b, (.15f + .6f * meio) * (mira ? 1 : .4f));
            }
            _pontoEfeito.rectTransform.anchoredPosition = _efeito / EfeitoMaximo * 40;
            _pontoEfeitoGrande.rectTransform.anchoredPosition = _efeito / EfeitoMaximo * 170;
            _encerrar.gameObject.SetActive(_modo.PodeEncerrar && PossoJogar);
        }

        const string RegrasBola8 =
            "<b>Mesa</b>: 15 bolas no triângulo. Lisas 1–7, listradas 9–15 e a 8 preta.\n\n" +
            "<b>Saída</b>: a branca sai de trás da linha. Vale se uma bola cair ou se 4 bolas tocarem a tabela; senão o adversário escolhe jogar assim ou arrumar e sair. A 8 na saída volta para o ponto.\n\n" +
            "<b>Grupos</b>: a mesa fica aberta depois da saída. Quem encaçapar primeiro numa tacada válida fica com o grupo daquela bola.\n\n" +
            "<b>Faltas</b> (branca na mão para o adversário, em qualquer lugar): branca na caçapa, não tocar nenhuma bola, tocar primeiro uma bola que não é do seu grupo (ou a 8 antes da hora), ou nenhuma bola ir à tabela depois do contato sem nada cair.\n\n" +
            "<b>A 8</b>: só depois de limpar o seu grupo, cantando a caçapa (toque nela). Vence quem encaçapar a 8 assim. Perde quem a encaçapar antes da hora, na caçapa errada ou junto com uma falta.\n\n" +
            "<b>Online</b>: 45 s por tacada. Tempo esgotado = falta; três seguidas = derrota por W.O.";

        const string RegrasSinuca =
            "<b>Bolas</b>: vermelha 1 · amarela 2 · verde 3 · marrom 4 · azul 5 · rosa 6 · preta 7. A bola da vez é a de menor valor.\n\n" +
            "<b>A vez</b>: comece pela da vez (livre) ou por uma colorida com castigo (errar dá 7 ao adversário). Encaçapou a da vez: pode jogar uma colorida livre; acertou: outra com castigo; depois, a da vez. Coloridas voltam à marca.\n\n" +
            "<b>Faltas</b> (7 pontos): branca na caçapa, tocar primeiro outra bola, encaçapar bola não visada ou duas bolas, errar colorida com castigo. Depois de falta, quem recebe pode jogar ou devolver.\n\n" +
            "<b>Fim</b>: a preta sai com alguém na frente, ou a diferença não pode mais ser tirada. Empate: partida só com a preta.\n\n" +
            "<b>Online</b>: 45 s por tacada. Sair da partida conta como derrota.";
    }
}
