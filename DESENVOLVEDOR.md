# Guia do desenvolvedor

Como abrir, entender, alterar e publicar o jogo. Para só jogar: https://guilherme15072006-commits.github.io/jogo-sinuca/

## 1. Abrir o projeto

1. Instale o **Unity 6000.6.3f1** pelo Unity Hub, com o módulo **Web Build Support** (só é preciso para publicar).
2. Tenha o **Git** instalado: um dos pacotes (`com.coplaydev.unity-mcp`, ferramenta de editor) é baixado do GitHub.
3. Baixe o código:
   ```
   git clone https://github.com/guilherme15072006-commits/jogo-sinuca.git
   ```
4. No Unity Hub, adicione a pasta **`SinucaAAA`** (não a raiz do repositório).
5. Abra `Assets/Sinuca/Cenas/Mesa2D.unity` e aperte **Play**. Use a janela Game em formato deitado (por exemplo 844×390).

A primeira abertura demora alguns minutos, porque o Unity recria a pasta `Library`.

## 2. O que o jogo faz

| Modo | Como funciona |
|---|---|
| Contra o computador | Bola 8, com 4 níveis: Iniciante, Amador, Bom e Craque |
| 2 jogadores | Bola 8, revezando no mesmo aparelho |
| Treino | Bola 8 livre, sem adversário |
| Sinuca brasileira | Regras da CBBS, 7 bolas, contra o computador |

Não há servidor, conta, banco de dados nem jogo online: tudo roda no aparelho.

### Controles
- **Mirar:** arraste o dedo na mesa. Um toque rápido numa bola ou no pano aponta direto para lá.
- **Força:** puxe a barra da esquerda para baixo e solte para bater.
- **Ajuste fino:** faixa da direita.
- **Efeito:** bola branca da direita (seguida, puxada e lateral).
- **Branca na mão:** arraste a branca.
- **Cantar:** na 8, toque na caçapa. Na sinuca, toque na bola visada.
- **PC:** mouse no lugar do dedo; A/D giram a mira e Shift deixa mais fino.

A linha de mira vai só da branca até a bola que ela vai acertar. Fica vermelha quando essa bola não é permitida.

### Regras da bola 8 (`Partida8.cs`)
Base nas regras mundiais (WPA), com uma mudança pedida para este jogo: **depois de uma falta, a branca fica onde parou.
Ela só vai para a mão quando cai na caçapa.**

- **Saída:** vale se cair uma bola ou se 4 bolas tocarem a tabela. Senão, o adversário joga assim ou arruma de novo.
- **8 na saída:** volta ao ponto do pé.
- **Branca na caçapa na saída:** branca na mão só atrás da linha de cabeceira. Depois da saída, na mesa toda.
- **Grupos:** a mesa fica aberta depois da saída; a primeira bola que cai numa tacada válida define lisas ou listradas.
- **Faltas:** branca na caçapa, não tocar nada, tocar primeiro a bola errada, ou nada cair e nada ir à tabela.
- **Vitória:** 8 na caçapa cantada, sem falta e com o grupo já limpo. A 8 em qualquer outra situação é derrota.
- **8 sem cantar:** se o jogador bater sem cantar, o jogo canta a caçapa mais provável pela linha de previsão.

As regras da sinuca estão em [REGRAS.md](REGRAS.md), artigo por artigo, e no código em `Partida.cs`.

## 3. Organização do código

Tudo em `SinucaAAA/Assets/Sinuca/`:

```
Core/        C# puro, sem Unity (asmdef com noEngineReferences)
  Mat/       V2 e V3, vetores em double
  Mesa/      EspecMesa: medidas, tabelas e caçapas
  Fisica/    Simulador (física) e Previsao (linha de mira)
  Regras/    Partida8 (bola 8), Partida (sinuca), AnaliseSinuca
  IA/        Adversario e adaptadores de regra (RegrasIA8, RegrasIASinuca)
Game/        O que aparece na tela
  Jogo2D.cs  Classe principal: telas, toque, desenho e interface
  Modos.cs   IModo: liga cada modalidade à tela (ModoBola8, ModoSinuca)
  Vidro.cs   Peças da interface de vidro e ouro
  Sons.cs    Sons sintetizados por código
  Shaders/   Bola2D (bolas rolando), UIVidro, UILiquido
Editor/      Montagem da cena e publicação
Tests/       50 testes automáticos (física, regras, bola 8)
```

Sem uso na versão atual: `Game/Jogo.cs` e `MesaVisual.cs` (versão 3D antiga, cena `Salao`), e `Plano.cs` e
`UIPlano.shader` (visual alternativo).

### Caminho de uma tacada
1. `Jogo2D.Entrada()` lê o toque e monta uma `Tacada` (ângulo, velocidade, efeito X e Y).
2. `Simulador.Bater(tacada)` dá o impulso na branca.
3. `Simulador.Avancar(dt)` roda a cada quadro até tudo parar; `Desenhar()` mostra as bolas.
4. O `RelatorioTacada` guarda o que houve: primeiro contato, bolas encaçapadas e toques na tabela.
5. `IModo.Julgar(relatorio)` aplica as regras: falta, quem joga, fim de partida.
6. `Jogo2D.ComecarVez()` passa a vez. Se for do computador, `Adversario.Pensar()` escolhe a jogada.

### Física
Própria, sem o motor do Unity: passo fixo de 0,5 ms, em `double`. Inclui deslizar e rolar, efeito, atrito entre bolas
(throw) e tabela que devolve menos em batida forte. Todos os coeficientes estão em `ParametrosFisica`, no começo de
`Fisica.cs`.

### Computador (IA)
Para cada bola e caçapa possíveis, testa várias forças e efeitos no próprio simulador, dá nota pelas regras e pela
posição final da branca, e executa a melhor com um erro conforme o nível. `Pensar` é um enumerador que roda até 12 ms por
quadro, porque o navegador não tem threads.

### Coordenadas
No núcleo, X é a largura e Y o comprimento da mesa, em metros, com origem no centro. Na tela: `x = Y` e `y = -X`. Use
`Jogo2D.TelaDe` e `Jogo2D.ParaPlano` para converter.

## 4. Onde mexer

| Para mudar | Arquivo |
|---|---|
| Zoom da mesa | `Jogo2D.Enquadrar()` |
| Força máxima | `VelMax` em `Jogo2D.cs` |
| Tamanho das bolas | `EspecMesa.Jogo2D()` |
| Atrito e elasticidade | `ParametrosFisica` em `Fisica.cs` |
| Regras da bola 8 | `Partida8.Julgar()` |
| Dificuldade do computador | `NivelIA` em `Adversario.cs` |
| Botões, painéis e placar | `Jogo2D.MontarInterface()` |
| Cores da interface | `Vidro.cs` |
| Nova modalidade | Criar uma classe que implemente `IModo` e outra `IRegrasIA` |

### Cuidados
- **A cena é gerada por código.** `Editor/MontarCena2D.cs` recria a `Mesa2D.unity` e apaga ajustes feitos à mão nela.
  Mudança permanente na cena vai nesse arquivo (método `Sinuca.EditorTools.MontarCena2D.Tudo`).
- **A interface também é por código.** Não há Canvas editável na cena; ela nasce em `MontarInterface()` ao dar Play.
- **Um material por sprite.** O SRP Batcher do URP ignora a textura individual do SpriteRenderer.
- **O `Core` não pode usar `UnityEngine`.** É o que permite testá-lo isolado ou usá-lo num servidor.
- **Os arquivos `.bat`** em `ferramentas/` têm o caminho do Unity fixo; ajuste a linha `set UNITY=`.
- `Editor/ImportarAtelie.cs` aponta para uma pasta do PC original. Só serve para reimportar os modelos 3D antigos.

## 5. Testes
No editor: **Window > General > Test Runner > EditMode > Run All**. Por linha de comando: `ferramentas\testes.bat`.

## 6. Publicar uma versão nova
1. No Unity, menu **Sinuca > Build > Navegador (WebGL → docs)**. Leva de 8 a 15 minutos.
2. Faça commit da pasta `docs/` e push na `main`.
3. O GitHub Pages atualiza o link sozinho em alguns minutos.

Para enviar mudanças é preciso ser colaborador do repositório (Settings > Collaborators), ou fazer um fork e abrir um
pull request.

## 7. Situação atual e pendências
- Testado no navegador do PC, inclusive simulando celular deitado. **Falta testar em celular de verdade**: toque,
  vibração e desempenho.
- Só existe a versão de navegador; não há APK nem versão para iPhone.
- O texto de regras **dentro do jogo** (`RegrasBola8` em `Jogo2D.cs`) ainda diz que toda falta dá branca na mão. Está
  desatualizado: vale a regra da seção 2.
- O aviso "sair conta como derrota" não grava nada, porque ainda não há histórico de partidas.
- Nada fica salvo entre sessões (nível e som voltam ao padrão).
- As caçapas dos cantos ficam um pouco cortadas em algumas telas, por causa do zoom.
- O download inicial é de cerca de 26 MB.
