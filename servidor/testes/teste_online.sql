-- Testes do servidor online da sinuca. Rodar num banco com a migração aplicada (ver servidor/README.md):
--   psql -v ON_ERROR_STOP=1 -f servidor/testes/teste_online.sql
-- Tudo roda numa transação desfeita no fim (não suja o banco). Cada falha aborta com a mensagem do caso.
begin;

create or replace function pg_temp.checar(cond boolean, caso text) returns void language plpgsql as $$
begin
    if cond is not true then raise exception 'FALHOU: %', caso; end if;
    raise notice 'ok  %', caso;
end $$;

-- o cliente fala como "anon" (chave pública do Supabase)
set local role anon;

do $$
declare
    a jsonb; b jsonb; c jsonb; r jsonb; p uuid; eu_a int; seq int;
    ida uuid; idb uuid; idc uuid; sa text; sb text; sc text;
    negado boolean;
begin
    -- ------------------------------------------------------------------ registro e credenciais
    a := sinuca_registrar('  Ana   Paula  '); b := sinuca_registrar('Beto<script>'); c := sinuca_registrar('Caio');
    ida := (a->>'id')::uuid; sa := a->>'segredo';
    idb := (b->>'id')::uuid; sb := b->>'segredo';
    idc := (c->>'id')::uuid; sc := c->>'segredo';
    perform pg_temp.checar(a->>'apelido' = 'Ana Paula', 'apelido normalizado (espaços)');
    perform pg_temp.checar(b->>'apelido' = 'Betoscript', 'apelido sem caracteres perigosos');
    perform pg_temp.checar((a->>'rating')::int = 1200 and char_length(sa) = 64, 'rating inicial 1200 e segredo de 64');

    negado := false;
    begin perform sinuca_perfil(ida, repeat('x', 64)); exception when others then negado := sqlstate = '28000'; end;
    perform pg_temp.checar(negado, 'segredo errado é recusado');
    negado := false;
    begin perform sinuca_registrar('ab'); exception when others then negado := true; end;
    perform pg_temp.checar(negado, 'apelido curto é recusado');
    negado := false;
    begin perform count(*) from sinuca_jogadores; exception when insufficient_privilege then negado := true; end;
    perform pg_temp.checar(negado, 'anon não lê a tabela de jogadores direto (só RPC)');

    r := sinuca_perfil(ida, sa, 'Ana');
    perform pg_temp.checar(r->>'apelido' = 'Ana' and r->'partida_ativa' = 'null'::jsonb, 'troca de apelido e sem partida ativa');

    -- ------------------------------------------------------------------ fila
    r := sinuca_entrar_fila(ida, sa, 'bola8');
    perform pg_temp.checar(r->>'estado' = 'fila' and (r->>'na_fila')::int = 1, 'A sozinha na fila da bola 8');
    r := sinuca_entrar_fila(idc, sc, 'sinuca');
    perform pg_temp.checar(r->>'estado' = 'fila', 'C na fila da sinuca não pareia com A (outra modalidade)');
    r := sinuca_fila_status(ida, sa);
    perform pg_temp.checar(r->>'estado' = 'fila', 'A continua esperando');

    r := sinuca_entrar_fila(idb, sb, 'bola8');
    perform pg_temp.checar(r->>'estado' = 'pareado', 'B entra e pareia com A');
    p := (r->'partida'->>'id')::uuid;
    perform pg_temp.checar((r->'partida'->>'eu')::int = 1, 'B é o jogador 1 (A esperava há mais tempo)');
    perform pg_temp.checar(r->'partida'->'jogadores'->0->>'apelido' = 'Ana', 'nomes na partida');
    r := sinuca_fila_status(ida, sa);
    perform pg_temp.checar(r->>'estado' = 'pareado' and (r->'partida'->>'id')::uuid = p and (r->'partida'->>'eu')::int = 0,
                           'A descobre a partida na batida da fila');
    r := sinuca_entrar_fila(ida, sa, 'bola8');
    perform pg_temp.checar(r->>'estado' = 'pareado', 'entrar na fila com partida ativa devolve a partida (retomar)');
    r := sinuca_fila_status(idc, sc);
    perform pg_temp.checar(r->>'estado' = 'fila', 'C segue sozinho na sinuca');
    r := sinuca_sair_fila(idc, sc);
    perform pg_temp.checar(r->>'estado' = 'fora', 'C sai da fila');

    -- ------------------------------------------------------------------ jogo
    r := sinuca_sincronizar(ida, sa, p, 0, null);
    eu_a := 0;
    -- quem está na vez?
    if (r->'partida'->>'vez')::int = 0 then
        -- A joga
        r := sinuca_agir(idb, sb, p, 1, 'tacada', '{"a":1}', 1);
        perform pg_temp.checar(r->>'erro' = 'nao_e_sua_vez', 'fora da vez é recusado');
        r := sinuca_agir(ida, sa, p, 2, 'tacada', '{"a":1}', 1);
        perform pg_temp.checar(r->>'erro' = 'fora_de_ordem', 'seq pulada é recusada');
        r := sinuca_agir(ida, sa, p, 1, 'tacada', '{"a":1}', 1);
        perform pg_temp.checar((r->>'ok')::boolean and (r->'partida'->>'vez')::int = 1, 'A bate e a vez passa para B');
        r := sinuca_agir(ida, sa, p, 1, 'tacada', '{"a":1}', 1);
        perform pg_temp.checar((r->>'ok')::boolean and (r->>'repetida')::boolean, 'reenvio da mesma ação é idempotente');
    else
        r := sinuca_agir(ida, sa, p, 1, 'tacada', '{"a":1}', 0);
        perform pg_temp.checar(r->>'erro' = 'nao_e_sua_vez', 'fora da vez é recusado');
        r := sinuca_agir(idb, sb, p, 1, 'tacada', '{"a":1}', 1);   -- B encaçapa e continua
        perform pg_temp.checar((r->>'ok')::boolean and (r->'partida'->>'vez')::int = 1, 'B bate e continua');
        r := sinuca_agir(idb, sb, p, 1, 'tacada', '{"a":1}', 1);
        perform pg_temp.checar((r->>'repetida')::boolean, 'reenvio da mesma ação é idempotente');
        -- B passa a vez para A com uma ação de tempo esgotado
        r := sinuca_agir(idb, sb, p, 2, 'tempo', '{}', 0);
        perform pg_temp.checar((r->'partida'->>'vez')::int = 0, 'tempo esgotado passa a vez');
        r := sinuca_agir(ida, sa, p, 3, 'tacada', '{"a":1}', 1);
        perform pg_temp.checar((r->'partida'->>'vez')::int = 1, 'A bate, vez de B');
    end if;
    seq := (r->'partida'->>'seq')::int;

    -- B (na vez) manda a mira; A recebe
    r := sinuca_sincronizar(idb, sb, p, seq, '{"ang":1.5,"f":0.3}');
    r := sinuca_sincronizar(ida, sa, p, 0, null);
    perform pg_temp.checar((r->'mira'->>'ang')::float = 1.5, 'A vê a mira ao vivo de B');
    perform pg_temp.checar(jsonb_array_length(r->'acoes') = seq, 'A recebe todas as ações desde o começo');
    perform pg_temp.checar((r->>'adv_online')::boolean, 'B aparece conectado');
    r := sinuca_sincronizar(ida, sa, p, seq, '{"ang":9}');
    r := sinuca_sincronizar(idb, sb, p, seq, null);
    perform pg_temp.checar(r->'mira' is null or r->'mira' = 'null'::jsonb, 'mira de quem não está na vez é ignorada');
    perform pg_temp.checar(jsonb_array_length(r->'acoes') = 0, 'sem ações novas desde a seq');

    -- W.O. cedo demais
    r := sinuca_reivindicar_wo(ida, sa, p);
    perform pg_temp.checar(r->>'erro' = 'cedo_demais', 'W.O. antes do prazo é recusado');

    -- B encaçapa a 8 e vence
    r := sinuca_agir(idb, sb, p, seq + 1, 'tacada', '{"oito":true}', 1, 1);
    perform pg_temp.checar(r->'partida'->>'estado' = 'encerrada' and (r->'partida'->>'vencedor')::int = 1, 'B vence');
    perform pg_temp.checar((r->'partida'->>'delta')::int = 20, 'Elo: +20 para quem vence com rating igual (K 40)');
    r := sinuca_sincronizar(ida, sa, p, 0, null);
    perform pg_temp.checar((r->'partida'->>'delta')::int = -20, 'Elo: −20 para quem perde');
    r := sinuca_agir(ida, sa, p, seq + 2, 'tacada', '{}', 0);
    perform pg_temp.checar(r->>'erro' = 'encerrada', 'partida encerrada não aceita ações');

    r := sinuca_perfil(idb, sb);
    perform pg_temp.checar((r->>'rating')::int = 1220 and (r->>'vitorias')::int = 1 and (r->>'sequencia')::int = 1
                           and (r->>'posicao')::int = 1, 'perfil de B: 1220, 1 vitória, 1º no ranking');
    r := sinuca_perfil(ida, sa);
    perform pg_temp.checar((r->>'rating')::int = 1180 and (r->>'derrotas')::int = 1, 'perfil de A: 1180, 1 derrota');
    r := sinuca_ranking(10);
    perform pg_temp.checar(jsonb_array_length(r) = 2 and r->0->>'apelido' = 'Betoscript', 'ranking só com quem jogou, em ordem');

    -- ------------------------------------------------------------------ revanche: mesmo par volta a se encontrar
    r := sinuca_entrar_fila(ida, sa, 'sinuca');
    r := sinuca_entrar_fila(idb, sb, 'sinuca');
    perform pg_temp.checar(r->>'estado' = 'pareado', 'revanche (sem outra opção, o mesmo par se encontra)');
    p := (r->'partida'->>'id')::uuid;

    -- desistência: vale fora da vez
    r := sinuca_agir(ida, sa, p, 1, 'desistir', '{}', 0);
    perform pg_temp.checar((r->'partida'->>'vencedor')::int = 1 and r->'partida'->>'motivo' = 'desistencia', 'desistência dá a vitória ao outro');

    -- ------------------------------------------------------------------ W.O. por relógio
    r := sinuca_entrar_fila(ida, sa, 'bola8');
    r := sinuca_entrar_fila(idc, sc, 'bola8');
    p := (r->'partida'->>'id')::uuid;
    perform pg_temp.checar(r->>'estado' = 'pareado', 'A × C pareados');
end $$;

-- simula o relógio estourado: volta o prazo da partida A × C (como dono, fora do papel anon)
reset role;
update sinuca_partidas set prazo = now() - interval '1 minute' where estado = 'jogando';
reset role;
do $$
declare pt sinuca_partidas; esperando uuid; r jsonb; s text := repeat('a', 64);
begin
    select * into pt from sinuca_partidas where estado = 'jogando' limit 1;
    -- quem NÃO está na vez reivindica
    esperando := case when pt.vez = 0 then pt.jogador1 else pt.jogador0 end;
    update sinuca_jogadores set segredo_hash = _sinuca_hash(s) where id = esperando;
    set local role anon;
    r := sinuca_reivindicar_wo(esperando, s, pt.id);
    perform pg_temp.checar((r->>'ok')::boolean and r->'partida'->>'motivo' = 'wo', 'W.O. depois do prazo + folga');
    r := sinuca_reivindicar_wo(esperando, s, pt.id);
    perform pg_temp.checar(r->>'erro' = 'encerrada', 'W.O. não conta duas vezes');
    reset role;
end $$;

-- ------------------------------------------------------------------ ausente: 3 tempos esgotados seguidos
do $$
declare x jsonb; y jsonb; r jsonb; p uuid; quem jsonb; outro jsonb; v int;
begin
    x := sinuca_registrar('Ausente'); y := sinuca_registrar('Presente');
    perform sinuca_entrar_fila((x->>'id')::uuid, x->>'segredo', 'sinuca');
    r := sinuca_entrar_fila((y->>'id')::uuid, y->>'segredo', 'sinuca');
    p := (r->'partida'->>'id')::uuid;
    v := (r->'partida'->>'vez')::int;
    -- quem está na vez = jogador v; Y é o jogador 1 (entrou depois)
    if v = 1 then quem := y; outro := x; else quem := x; outro := y; end if;
    r := sinuca_agir((quem->>'id')::uuid, quem->>'segredo', p, 1, 'tempo', '{}', v);
    r := sinuca_agir((quem->>'id')::uuid, quem->>'segredo', p, 2, 'tempo', '{}', v);
    perform pg_temp.checar(r->'partida'->>'estado' = 'jogando', '2 tempos esgotados: ainda joga');
    r := sinuca_agir((quem->>'id')::uuid, quem->>'segredo', p, 3, 'tempo', '{}', v);
    perform pg_temp.checar(r->'partida'->>'estado' = 'encerrada' and (r->'partida'->>'vencedor')::int = 1 - v
                           and r->'partida'->>'motivo' = 'wo', '3 tempos esgotados seguidos = W.O. para o outro');
end $$;

-- ------------------------------------------------------------------ janela de rating
do $$
declare x jsonb; y jsonb; r jsonb;
begin
    x := sinuca_registrar('Xavier'); y := sinuca_registrar('Yuri');
    update sinuca_jogadores set rating = 2000 where id = (y->>'id')::uuid;
    r := sinuca_entrar_fila((x->>'id')::uuid, x->>'segredo', 'sinuca');
    r := sinuca_entrar_fila((y->>'id')::uuid, y->>'segredo', 'sinuca');
    perform pg_temp.checar(r->>'estado' = 'fila', 'rating muito diferente não pareia logo (janela 100)');
    -- 60 s depois a janela chega a 800
    update sinuca_fila set entrou_em = now() - interval '60 seconds' where jogador_id = (x->>'id')::uuid;
    r := sinuca_fila_status((y->>'id')::uuid, y->>'segredo');
    perform pg_temp.checar(r->>'estado' = 'pareado', 'com a espera a janela abre e pareia');
    perform pg_temp.checar(_sinuca_janela(interval '0') = 100 and _sinuca_janela(interval '10 seconds') = 250
                           and _sinuca_janela(interval '1 hour') = 800, 'janela 100 + 15/s até 800');
end $$;

rollback;
\echo 'todos os testes do servidor passaram'
