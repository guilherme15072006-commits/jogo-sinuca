# Sinuca brasileira

Jogo de sinuca com as regras oficiais da CBBS, em Unity 6.6 (URP). Vista 2D de cima, feita para o celular deitado.

**Jogar no navegador (celular ou PC):** https://guilherme15072006-commits.github.io/jogo-sinuca/
Gire o celular na horizontal.

## Controles
- **Mirar:** aponte o dedo na mesa (a linha mostra a bola fantasma e para onde as bolas vão).
- **Cantar a bola:** toque na bola que você quer visar (a da vez já vem cantada).
- **Força:** faixa da esquerda: arraste para baixo e solte para bater.
- **Mira fina:** faixa da direita: arraste para cima ou para baixo.
- **Efeito:** bola branca no canto de baixo à direita: escolha onde o taco bate (seguida, puxada, lateral).
- **Branca na mão:** arraste a branca dentro do D.
- No PC: mouse no lugar do dedo; A/D giram a mira, Shift deixa fino, teclas 1–7 cantam a bola.

## O que tem dentro
- `REGRAS.md`: as regras da CBBS (2012) que o jogo implementa, artigo por artigo.
- `PLANO-JOGO.md`: o plano do jogo.
- `SinucaAAA/`: projeto Unity.
  - `Assets/Sinuca/Core`: C# puro, sem Unity. Física própria determinística (deslizar e rolar, efeito, throw,
    tabela, caçapas com bico), motor de regras e adversário (IA). 30 testes automáticos.
  - `Assets/Sinuca/Game`: cena 2D (`Jogo2D`), shader da bola (`Bola2D`), versão 3D (`Jogo`).
  - `Assets/Sinuca/Editor`: monta as cenas, importa os modelos do Ateliê 3D, build do navegador.
- `arte2d/`: mesa e taco renderizados de cima no Blender a partir dos modelos do Ateliê 3D.
- `ferramentas/`: `testes.bat`, `montar_cena.bat`, `render_topo.py`.
- `docs/`: versão de navegador publicada (GitHub Pages).
