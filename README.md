# Sinuca

Jogo de bilhar em Unity 6.6 (URP), 2D visto de cima, para celular deitado e PC. Tem **bola 8** e **sinuca brasileira**,
contra o computador ou para 2 jogadores no mesmo aparelho.

**▶ Jogar no navegador:** https://guilherme15072006-commits.github.io/jogo-sinuca/ (no celular, deite a tela)

**👨‍💻 É desenvolvedor? Comece pelo [guia do desenvolvedor](DESENVOLVEDOR.md):** como abrir, como funciona, onde mexer e
como publicar.

## Controles
- **Mirar:** arraste o dedo na mesa.
- **Força:** puxe a barra da esquerda para baixo e solte para bater.
- **Ajuste fino:** faixa da direita.
- **Efeito:** bola branca da direita.
- **Branca na mão:** arraste a branca.
- **Cantar:** na 8, toque na caçapa; na sinuca, toque na bola.

## O que tem dentro
- `DESENVOLVEDOR.md`: guia para quem vai programar.
- `REGRAS.md`: as regras da CBBS (2012) que o jogo implementa, artigo por artigo.
- `PLANO-JOGO.md`: o plano do jogo.
- `SinucaAAA/`: projeto Unity.
  - `Assets/Sinuca/Core`: C# puro, sem Unity. Física própria determinística (deslizar e rolar, efeito, throw,
    tabela, caçapas com bico), motor de regras e adversário (IA). 50 testes automáticos.
  - `Assets/Sinuca/Game`: cena 2D (`Jogo2D`), shader da bola (`Bola2D`), versão 3D (`Jogo`).
  - `Assets/Sinuca/Editor`: monta as cenas, importa os modelos do Ateliê 3D, build do navegador.
- `arte2d/`: mesa e taco renderizados de cima no Blender a partir dos modelos do Ateliê 3D.
- `ferramentas/`: `testes.bat`, `montar_cena.bat`, `render_topo.py`.
- `docs/`: versão de navegador publicada (GitHub Pages).
