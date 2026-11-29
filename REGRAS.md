# Regras da Sinuca: o que o jogo implementa

Fonte primária: **CBBS, "Regras da Sinuca", consolidação aprovada em assembleia em 10/11/2012** (PDF publicado no
site do Juventus). Complemento: o artigo "Sinuca brasileira" da Wikipedia. O PDF remete as medidas da mesa e as
definições gerais ao *Regulamento dos Esportes do Bilhar* da CBBS, que ainda não lemos. Por isso as medidas abaixo
estão marcadas como **a conferir**.

O motor de regras fica em `SinucaAAA/Assets/Sinuca/Core/Regras/`. Cada regra cita o artigo de onde veio.

## Bolas (Art. 1º)
| Bola | Valor |
|---|---|
| branca ("tacadeira") | — |
| vermelha | 1 |
| amarela | 2 |
| verde | 3 |
| marrom | 4 |
| azul | 5 |
| rosa | 6 |
| preta | 7 |

- **Bola da vez** = a bola de menor valor ainda na mesa. As outras são as **coloridas**.
- **Bola livre**: se errar, não há penalidade. **Bola com castigo**: se não encaçapar, é falta (7 pontos).

## A tacada contínua (Art. 1º, 6 a 10)
1. A vez começa pela **bola da vez** (livre) ou, se o jogador quiser, por uma **colorida com castigo**.
2. Encaçapou uma colorida no começo da vez: a próxima tem de ser a **bola da vez**.
3. Encaçapou a bola da vez: pode jogar uma **colorida livre** (sempre "no ataque", não pode ser defesa). Se a
   encaçapar, pode jogar **mais uma colorida, agora com castigo**. Depois disso, de novo a bola da vez, e assim até o
   fim da partida.
4. **Voltam às marcas** todas as bolas encaçapadas, jogadas para fora ou encaçapadas com falta, *inclusive a da vez*.
   Só a bola da vez encaçapada **sem falta** sai de vez da mesa.
5. Encaçapada a bola da vez e jogada em seguida a colorida de valor imediatamente acima: se entrar, conta como
   colorida (e volta à marca); se não entrar, ou se foi jogada em defesa, passa a ser tratada como bola da vez.

## Saída (Art. 2º)
- Bolas 1 a 7 nas marcas; a branca "na mão" em qualquer ponto do semicírculo **D** (incluindo a linha).
- A primeira saída é por sorteio: quem ganha joga ou passa a vez, e o outro não pode recusar. Depois as saídas se
  alternam.
- Na saída a bola visada é a 1 (vermelha). A saída **se repete sem penalidade** se: a vermelha entrar; houver falta;
  ou não for possível "tirar fino" dos dois lados da vermelha em tacada direta. Neste último caso o adversário pode
  escolher jogar assim mesmo.

## Sinuca (Art. 3º)
- Há sinuca quando a branca não consegue tocar os dois lados da bola visada em linha direta. **Total**: não toca em
  ponto nenhum. **Parcial**: toca em pelo menos um ponto.
- A sinuca é lícita, mesmo acidental, quando nasce de jogada sem falta na bola da vez (exceto na saída).
- Só o **bico** da tabela conta como obstáculo; a tabela reta não conta.

## Recusa (Art. 4º)
- Quem recebe a vez pode **passá-la** de volta ao adversário (que não pode recusar de novo) quando o adversário
  cometeu falta ou jogou colorida sem encaçapar.

## Cantada (Art. 5º)
- Jogada que não é evidente tem de ser **cantada** (só a bola, não a caçapa). Jogada na bola da vez não precisa.
- No jogo: a bola da vez é cantada sozinha. Para colorida, o jogador escolhe a bola antes de bater (a IA também).
- Com a branca "na mão", posição e cantada podem mudar antes da tacada, e isso continua valendo se a vez passar.

## Volta da bola à marca (Art. 6º)
- Marca ocupada: a bola vai para a marca livre da bola de **maior valor** seguinte. Todas ocupadas: **ponto neutro**.
- Várias bolas voltando juntas: a de maior valor é colocada primeiro.
- **Marca da vermelha**: na linha transversal da marca da rosa, a meio caminho entre a rosa e a tabela lateral
  superior direita. **Ponto neutro**: no arco do D, sobre a linha longitudinal central.

## Penalidade (Art. 7º)
- Falta técnica: **7 pontos para o adversário**, o infrator perde a vez, e quem se beneficiou escolhe jogar ou passar
  (sem direito de recusa para o outro). Faltas técnicas da mesma ação **não somam**: vale uma só (7).
- Faltas disciplinares e graves (intencionais, conduta) existem no regulamento, mas no jogo só cabem em partida online.

## Faltas técnicas (Art. 8º): como o jogo detecta cada uma
| Falta (alínea) | Detecção na simulação |
|---|---|
| a. encaçapar a branca ("suicidar") | branca entrou em caçapa |
| b. bi-toque · c. carretão | taco toca a branca mais de uma vez: impossível no nosso controle, não se aplica |
| d. jogar colorida em defesa | colorida cantada sem tentativa de caçapa: o jogo exige caçapa-alvo no modo "ataque"; ver nota |
| e. bola fora da mesa | bola com altura acima da tabela e fora do campo |
| f. branca salta sobre outra bola | trajetória da branca passa por cima de bola não visada |
| g. bola errada | primeiro contato não é a bola visada |
| h. bola em movimento | impossível no nosso controle |
| i, j. ponteira, pé no chão | não se aplica |
| k. branca fora do D quando "na mão" | o posicionamento é limitado ao D |
| l. encaçapar bola não visada | qualquer bola não visada entrou |
| m. duas ou mais bolas na mesma tacada | mais de uma bola entrou |
| n. colorida não cantada | coberto por "bola não visada" |
| o. não encaçapar colorida com castigo | castigo e a visada não entrou |
| p. não tocar primeiro a visada | primeiro contato ausente ou de outra bola |
| q. não cantar colorida | o jogo sempre exige a cantada |
| r. tocar bola indevidamente | não se aplica |

Nota (d): "defesa" é intenção. No jogo, quem visa uma colorida está em modo ataque. A defesa só é possível na bola
da vez, o que fecha a falta por construção.

## Fim de partida (Art. 9º)
- A preta (7) entra de vez com o jogador na frente; ou a rosa (6) entra de vez e a diferença fica **maior que 7**.
- Um jogador desiste.
- A diferença passa de **46** com a azul (5) da vez, de **27** com a rosa (6) da vez, ou de **7** com a preta (7) da
  vez. Se isso acontece por falta do adversário, ou ao fim da vez do jogador que está atrás, o árbitro encerra. Se
  acontece na vez de quem está na frente, ele pode parar ou seguir (e uma falta depois volta a contar).
- **Empate**: "partida complementar" só com a preta na marca e a branca na mão no D. Sorteio de saída. Na saída
  joga-se a preta, repetida sem penalidade pelos mesmos motivos da saída normal.

## Fim de jogo (Art. 10)
- Número de partidas vencidas definido antes (ex.: melhor de 3, 5, 7), desistência ou desclassificação.

## Medidas da mesa (a conferir no Regulamento dos Esportes do Bilhar)
O jogo usa uma especificação paramétrica (`EspecMesa`). Valores padrão até a conferência:
- campo de jogo 2,54 × 1,27 m (mesa de 2,84 × 1,42 m por fora), bolas de 54 mm, 6 caçapas;
- marcas nas proporções do snooker: linha de fundo a 20,7% do comprimento, raio do D 16,4% da largura, azul no
  centro, rosa no meio entre o centro e a tabela de cima, preta a 9,1% da tabela de cima.
