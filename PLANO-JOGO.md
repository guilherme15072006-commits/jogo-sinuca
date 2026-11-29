# Sinuca: plano do jogo

Jogo de sinuca brasileira (regras CBBS, ver `REGRAS.md`) em **Unity 6.6 (6000.6.3f1) URP**, no mesmo molde do
Vaquejada e do Tênis: **núcleo em C# puro** (física e regras, testado fora da cena) + **Ateliê 3D** para os modelos +
IA para texturas, som e voz.

Meta de qualidade: parecer transmissão de TV de sinuca. Pano com fibra visível, bolas com reflexo de verniz, madeira
de verdade, luz de luminária baixa, e câmeras de TV no replay.

---

## 1. Por que sinuca é diferente de vaquejada e tênis

Em sinuca **a física é o jogo**. Um erro de 1 grau ou 2 cm/s muda a jogada, e jogador de sinuca percebe na hora.
Por isso:

- **Não usar o PhysX da Unity** para as bolas. Ele não modela deslizar → rolar, efeito (inglês, puxada, seguida),
  "throw" no contato entre bolas nem a tabela de borracha. Nenhum jogo de sinuca bom usa.
- Física própria, em `double`, com passo fixo pequeno (1 ms, subpassos), **determinística**: a mesma tacada dá sempre
  o mesmo resultado. Isso permite replay, IA que testa tacadas e, mais tarde, partida online.
- O modelo segue a literatura de bilhar: atrito de deslizamento, rolamento e giro na mesa; colisão bola-bola com
  atrito (throw e transferência de efeito); tabela com restituição e contato acima do centro da bola (modelo de Han);
  caçapas com boca e bicos de verdade.

## 2. Arquitetura

```
Sinuca/
  REGRAS.md, PLANO-JOGO.md
  SinucaAAA/                 projeto Unity
    Assets/Sinuca/
      Core/                  C# puro (noEngineReferences): Mat/, Fisica/, Mesa/, Regras/, IA/
      Game/                  MonoBehaviours: cena, câmera, taco, mira, entrada, interface
      Editor/                montagem da cena, importadores do Ateliê, build
      Tests/EditMode/        testes do núcleo (física e regras)
  ferramentas/               scripts (Blender/Ateliê, testes em lote, build WebGL)
```

- `Core/Fisica`: `Bola`, `EstadoBola` (parada, deslizando, rolando, girando, caçapada), `Simulador` (passo fixo,
  eventos de contato: primeiro toque, tabela, caçapa, fora da mesa), `Tacada` (força, direção, ponto de impacto no taco,
  elevação do taco).
- `Core/Mesa`: `EspecMesa` (medidas paramétricas), marcas, D, caçapas, tabelas em segmentos com bicos.
- `Core/Regras`: `Partida` (estado da vez, placar, bola da vez, castigo, recusa, saída, fim), `Arbitro` (recebe o
  relatório da simulação e decide falta, pontos e quem joga), `Recolocacao` (Art. 6º).
- `Core/IA`: busca de tacada sobre o simulador (amostra direções, força e efeito; nota por bola convertida, posição da
  branca para a próxima e risco). Níveis = ruído na execução + profundidade da busca.
- `Game`: só desenha o que o núcleo diz. A cena nunca decide regra nem física.

## 3. Fases

### F0: fundação (começando agora)
- Projeto Unity URP, pacotes (Input System, Test Framework, glTFast, MCP for Unity).
- Núcleo: vetores, mesa paramétrica, física básica (deslizar/rolar, bola-bola, tabela, caçapa), regras CBBS completas
  e testes automatizados.
- Cena gerada por código: mesa provisória, 8 bolas, câmera orbital, mira com linha-guia, força por arrasto, placar
  simples. **Já dá para jogar uma partida contra outra pessoa no mesmo PC.**

### F1: física de verdade
- Efeito no taco (ponto de impacto 2D): puxada, seguida, efeito lateral, com o desvio da branca ("squirt") e a curva.
- Throw por atrito no corte, transferência de efeito, tabela de Han, bicos das caçapas com rebote.
- Massé e salto: elevação do taco, só no nível avançado.
- **Validação com números conhecidos**: distância de parada, ângulo de 30° da seguida e 90° da bola parada no corte,
  ângulo de saída da tabela. Cada um vira teste.

### F2: Ateliê 3D (modelos)
Pelas famílias do Ateliê do Vaquejada, por receita JSON, com portões e folha de 8 vistas antes de entrar na Unity:
- **D. Objetos duros**: mesa brasileira clássica (madeira, pés torneados, caçapas de couro com rede, tabela de
  borracha, pano), taco (madeira, ponteira, virola, anel), giz, porta-tacos, placar de bolinhas de parede,
  luminária de mesa (3 cúpulas), banquetas.
- **E. Arquitetura**: salão de sinuca / bar (paredes, piso, balcão, janelas, quadros), com versões dia e noite.
- **H. Materiais**: pano de lã (fibra e direção), imbuia/mogno envernizado, couro, latão, borracha, resina das bolas.
- **B. Pessoas** (mais tarde): adversário e plateia, com as animações de taco por vídeo → animação
  (`Tools/Atelie/video`).
- Objetos únicos (enfeites do bar): TRELLIS/Tripo como fonte, sempre limpos e passando nos portões.

### F3: visual "transmissão de TV"
- URP Forward+, HDR, tonemapping ACES, SSAO, bloom leve, profundidade de campo no replay.
- Pano: shader próprio com brilho de fibra (sheen) e marcas de direção; bolas com Complex Lit e verniz (clear coat),
  sonda de reflexo em tempo real só para a mesa.
- Luz: a luminária faz a luz principal (sombras suaves das bolas); o salão vem com luz assada.
- Câmeras: mira (atrás da branca), aérea, de TV (lateral alta) e câmera de caçapa no replay; corte automático.
- Som: estalo bola-bola por velocidade, tabela, caçapa com rede, giz, ambiente do bar. Fonte livre (CC0) ou gerado.
- Locutor/narrador com Piper (voz pt_BR), igual ao Vaquejada.

### F4: jogo completo
- Interface: cantada da colorida (tocar na bola), escolher jogar ou passar (recusa), branca na mão no D, placar,
  tacada contínua, histórico.
- IA adversária em 4 níveis; modo treino (posicionar bolas, repetir tacada); desafios.
- Partida em melhor de N, partida complementar no empate.
- Controle no PC (mouse) e no celular (toque: arrasta para mirar, puxa para força, botão de efeito), build WebGL no
  GitHub Pages como o Tênis.

### F5: depois
- Replays salvos, estatísticas, tutorial das regras, outras modalidades (bola 8, "mata-mata"), partida online
  (a física determinística permite).

## 4. Como cada parte é testada
- Núcleo: testes EditMode rodados pela Unity em modo batch (`ferramentas/testes.bat`), sem abrir o editor.
- Física: cenários com resultado conhecido (seção F1) e testes de propriedade (energia nunca aumenta, bolas nunca se
  sobrepõem, a simulação sempre termina).
- Regras: uma partida inteira por roteiro de tacadas, com placar esperado a cada passo, para cada artigo.
- Visual: capturas da cena por script, comparadas a fotos de referência de mesas reais.

## 5. Pendências que dependem do Leonardo
- Medidas oficiais da mesa e das bolas (Regulamento dos Esportes do Bilhar da CBBS) ou a mesa que serve de modelo.
- Fotos de referência (mesa, salão) do estilo que você quer.
- Projeto comercial ou não (define se GVHMR pode ser usado nas animações, como no Vaquejada).
