# Servidor online da sinuca (PvP + matchmaking)

O jogo online é **só PvP**: dois jogadores de verdade, pareados por rating, nunca contra bot.
O servidor é um banco Postgres no **Supabase** com funções SQL; o jogo fala com ele pelo PostgREST
(`POST /rest/v1/rpc/<função>`), que já vem em todo projeto Supabase. Não há servidor de jogo rodando:
a física é determinística, então o banco só guarda **a ordem das ações** de cada partida e os dois
aparelhos chegam ao mesmo resultado.

```
aparelho A ──(sinuca_agir: tacada #7 + mesa final)──▶ Postgres ◀──(sinuca_sincronizar a cada 0,5 s)── aparelho B
            ◀──────────(mira ao vivo de B, ações novas)──────────
```

## O que tem aqui

| Arquivo | O quê |
|---|---|
| `supabase/migrations/20261201000000_sinuca_online.sql` | tabelas, funções, permissões (aplicar uma vez) |
| `testes/teste_online.sql` | 45 verificações do servidor, numa transação desfeita no fim |

## Como funciona

- **Jogador anônimo**: o aparelho chama `sinuca_registrar(apelido)` e recebe `id` + `segredo` (o banco guarda só o
  hash). Fica salvo no aparelho; não tem cadastro nem senha.
- **Segurança**: as 4 tabelas têm RLS ligado e **nenhuma policy**, e o papel `anon` não tem acesso a elas. A chave
  pública só consegue chamar as funções, e toda função confere `(jogador, segredo)`.
- **Matchmaking** (`sinuca_entrar_fila`, `sinuca_fila_status` a cada 1,5 s, `sinuca_sair_fila`):
  - uma fila por modalidade (`bola8`, `sinuca`);
  - pareia com quem espera há mais tempo dentro da janela de rating, que abre com a espera:
    **±(100 + 15 por segundo)**, até ±800;
  - evita repetir na hora o adversário da última partida, se houver outra opção;
  - `FOR UPDATE SKIP LOCKED`: dois pedidos ao mesmo tempo nunca pegam o mesmo adversário
    (testado com 31 jogadores entrando juntos: 15 partidas, 1 na fila, ninguém em duas);
  - quem fecha o jogo na fila sai dela sozinho em 30 s.
- **Partida** (`sinuca_agir`, `sinuca_sincronizar`):
  - cada ação tem `seq`; o servidor só aceita a próxima, só de quem está na vez (desistir vale a qualquer hora);
  - reenviar a mesma ação é seguro (idempotente): a resposta perdida na rede não duplica a tacada;
  - a tacada vai com a **mesa final** de quem bateu; se outro aparelho arredondar diferente, ele adota essa mesa;
  - mira ao vivo: quem está na vez manda ângulo, força, efeito e branca; o outro vê o taco se mexendo.
- **Relógio**: 45 s por tacada (+8 s para a tacada anterior rolar na tela). Estourou: o aparelho manda uma tacada
  nula (falta). **Três tempos esgotados seguidos = derrota por W.O.**
- **W.O.** (`sinuca_reivindicar_wo`): se o adversário some (40 s sem sinal) ou passa do prazo + 25 s, quem espera
  ganha. O próprio jogo pede sozinho.
- **Rating Elo**: começa em 1200; K = 40 nas 10 primeiras partidas, depois 24; quem vence ganha pelo menos 1.
  Atualizado uma vez só, quando a partida acaba (vitória, desistência ou W.O.).
- **Retomar**: fechou o jogo no meio da partida? Ao abrir, o perfil diz que há partida ativa e ela é remontada do
  registro de ações.

## Ligar o online (uma vez)

1. **Projeto Supabase**: crie um projeto (o plano grátis basta) ou use um existente.
2. **Aplicar a migração**: no painel, *SQL Editor* → colar `supabase/migrations/20261201000000_sinuca_online.sql`
   → *Run*. (Com a CLI: `supabase db push`.)
3. **(Opcional) Conferir**: rodar `testes/teste_online.sql` no SQL Editor; termina com
   `todos os testes do servidor passaram` e não deixa nada no banco.
4. **Endereço no jogo**: em *Project Settings → API*, copie a *Project URL* e a chave **publishable** (ou `anon`) e
   coloque em `SinucaAAA/Assets/Sinuca/Game/Resources/SinucaOnline.json`:
   ```json
   { "url": "https://SEU-PROJETO.supabase.co", "chave": "sb_publishable_..." }
   ```
   A chave pública pode ir no jogo (é feita para isso: sem policy, ela não lê nenhuma tabela).
5. **Build**: na Unity, `Sinuca/Build/Navegador (WebGL → docs)` e publicar o `docs/`.

Sem o passo 4 o jogo abre normal, o botão *Jogar online* fica apagado com o aviso, e o treino funciona.

**Limpeza** (opcional, se o projeto tiver `pg_cron`): `select cron.schedule('sinuca-faxina', '*/10 * * * *',
'select public.sinuca_faxina()');` encerra partidas paradas há mais de um dia e limpa a fila.

## Testes

```bash
# servidor (num Postgres com a migração aplicada)
psql -v ON_ERROR_STOP=1 -f servidor/testes/teste_online.sql

# núcleo do jogo fora da Unity: física, regras, rede (71 testes)
dotnet test ferramentas/nucleo

# + partida inteira de verdade contra o banco (dois clientes jogando por RPC até acabar)
SINUCA_PG="Host=localhost;Port=5432;Username=postgres;Database=postgres" dotnet test ferramentas/nucleo
```

## Limites conhecidos

- O servidor confia no resultado que o aparelho de quem bateu calcula (quem é a vez, quem venceu). Um cliente
  adulterado conseguiria mentir o resultado da própria tacada. Para um ranking com prêmio, o próximo passo é
  conferir a tacada no servidor (o núcleo em C# roda fora da Unity; daria para validar numa Edge Function ou num
  verificador em lote).
- A mira ao vivo chega a cada ~0,5 s (vai junto da batida de sincronização) e é suavizada na tela.
  Se precisar de mais fluidez, dá para trocar só esse pedaço por Supabase Realtime (broadcast).
