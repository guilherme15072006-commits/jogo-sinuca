# Sinuca brasileira

Jogo de sinuca com as regras oficiais da CBBS, em Unity 6.6 (URP). Vista 2D de cima, feita para o celular deitado.

**Jogar no navegador (celular ou PC):** https://guilherme15072006-commits.github.io/jogo-sinuca/
Gire o celular na horizontal.

## Online (só PvP)
- **Jogar online**: escolha *Bola 8* ou *Sinuca brasileira* e entre na fila. O matchmaking pareia com outra pessoa
  de rating parecido (a faixa abre com a espera). Nunca é contra bot.
- **Ranqueado**: rating Elo (começa em 1200), ranking, campanha e sequência de vitórias no início.
- **Relógio**: 45 s por tacada; estourou = falta; três seguidas = derrota por W.O. Sair da partida = derrota.
- **Ao vivo**: você vê o taco do adversário mirando; caiu a conexão, a partida continua de onde parou.
- **Treino**: mesa livre sozinho, sem rating.
- Para ligar o online num build: `servidor/README.md` (Supabase + uma migração SQL + o endereço no jogo).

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
    tabela, caçapas com bico), motor de regras (bola 8 e sinuca), adversário (IA) e `Rede/` (cliente online,
    partida replicada igual nos dois aparelhos, JSON). 71 testes automáticos.
  - `Assets/Sinuca/Game`: `Jogo2D` em partes (mesa, interface, placar, online), shaders `UIBola` (bolinhas 3D do
    placar e do trilho) e `UIAnel` (relógio da vez) em `Resources/Shaders`.
  - `Assets/Sinuca/Game`: cena 2D (`Jogo2D`), shader da bola (`Bola2D`), versão 3D (`Jogo`).
  - `Assets/Sinuca/Editor`: monta as cenas, importa os modelos do Ateliê 3D, build do navegador.
- `arte2d/`: mesa e taco renderizados de cima no Blender a partir dos modelos do Ateliê 3D.
- `servidor/`: o online (Supabase): migração SQL, testes e o passo a passo.
- `ferramentas/`: `testes.bat`, `montar_cena.bat`, `render_topo.py`, `nucleo/` (roda os testes do núcleo fora da
  Unity: `dotnet test ferramentas/nucleo`) e `previa_placar.py` (prévia das bolinhas do placar sem abrir a Unity).
- `docs/`: versão de navegador publicada (GitHub Pages).
