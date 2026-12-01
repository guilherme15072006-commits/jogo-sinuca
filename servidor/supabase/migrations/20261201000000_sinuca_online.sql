-- =====================================================================================================================
-- Sinuca online: jogadores, fila de matchmaking (só PvP, nunca bot), partidas e registro de jogadas.
--
-- Modelo:
--   * O jogo tem física determinística: o servidor não simula nada. Ele guarda a sequência de AÇÕES (tacada,
--     decisão, tempo esgotado, desistência) de cada partida, garante a ordem (seq), quem pode agir (vez) e o relógio
--     da vez (prazo). Os dois aparelhos reproduzem as mesmas ações e chegam ao mesmo estado; a tacada leva também o
--     estado final da mesa de quem bateu, para corrigir qualquer diferença de arredondamento entre aparelhos.
--   * Sem login: o aparelho cria um jogador anônimo e recebe um SEGREDO (só o hash fica no banco). Toda função
--     recebe (jogador, segredo). As tabelas têm RLS ligado e nenhuma policy: o cliente (chave anon) só fala por RPC.
--   * Matchmaking: fila por modalidade; parear com o adversário mais antigo cuja diferença de rating esteja na
--     janela, que abre com o tempo de espera (100 + 15/s, até 800). Travas com FOR UPDATE SKIP LOCKED: dois
--     pedidos simultâneos nunca pegam o mesmo adversário.
--   * Rating Elo (K 40 nas 10 primeiras partidas, depois 24), atualizado uma única vez quando a partida encerra.
-- =====================================================================================================================

create table if not exists public.sinuca_jogadores (
    id                uuid primary key default gen_random_uuid(),
    segredo_hash      text        not null,
    apelido           text        not null check (char_length(apelido) between 3 and 16),
    rating            integer     not null default 1200,
    partidas          integer     not null default 0,
    vitorias          integer     not null default 0,
    sequencia         integer     not null default 0,   -- vitórias seguidas agora
    melhor_sequencia  integer     not null default 0,
    criado_em         timestamptz not null default now(),
    visto_em          timestamptz not null default now()
);

create table if not exists public.sinuca_fila (
    jogador_id  uuid primary key references public.sinuca_jogadores(id) on delete cascade,
    modo        text        not null check (modo in ('bola8', 'sinuca')),
    rating      integer     not null,
    entrou_em   timestamptz not null default now(),
    visto_em    timestamptz not null default now()
);
create index if not exists sinuca_fila_modo_idx on public.sinuca_fila (modo, entrou_em);

create table if not exists public.sinuca_partidas (
    id            uuid primary key default gen_random_uuid(),
    modo          text        not null check (modo in ('bola8', 'sinuca')),
    jogador0      uuid        not null references public.sinuca_jogadores(id),
    jogador1      uuid        not null references public.sinuca_jogadores(id),
    semente       integer     not null,
    quem_sai      smallint    not null check (quem_sai in (0, 1)),
    vez           smallint    not null check (vez in (0, 1)),
    seq           integer     not null default 0,
    estado        text        not null default 'jogando' check (estado in ('jogando', 'encerrada')),
    vencedor      smallint    check (vencedor in (0, 1)),
    motivo        text        check (motivo in ('normal', 'desistencia', 'wo')),
    rating0       integer     not null,                 -- rating de cada um no começo
    rating1       integer     not null,
    delta0        integer,                              -- quanto cada um ganhou/perdeu no fim
    delta1        integer,
    prazo         timestamptz not null,                 -- fim do relógio da vez
    mira0         jsonb,                                -- mira ao vivo (ângulo, força, efeito, branca)
    mira1         jsonb,
    visto0        timestamptz not null default now(),
    visto1        timestamptz not null default now(),
    criada_em     timestamptz not null default now(),
    atualizada_em timestamptz not null default now(),
    check (jogador0 <> jogador1)
);
create index if not exists sinuca_partidas_j0_idx on public.sinuca_partidas (jogador0) where estado = 'jogando';
create index if not exists sinuca_partidas_j1_idx on public.sinuca_partidas (jogador1) where estado = 'jogando';

create table if not exists public.sinuca_acoes (
    partida_id  uuid        not null references public.sinuca_partidas(id) on delete cascade,
    seq         integer     not null check (seq > 0),
    jogador     smallint    not null check (jogador in (0, 1)),
    tipo        text        not null check (tipo in ('tacada', 'tempo', 'decisao', 'encerrar', 'desistir')),
    dados       jsonb       not null default '{}'::jsonb,
    criada_em   timestamptz not null default now(),
    primary key (partida_id, seq)
);

alter table public.sinuca_jogadores enable row level security;
alter table public.sinuca_fila      enable row level security;
alter table public.sinuca_partidas  enable row level security;
alter table public.sinuca_acoes     enable row level security;
revoke all on public.sinuca_jogadores, public.sinuca_fila, public.sinuca_partidas, public.sinuca_acoes from anon, authenticated;

-- ===================================================================================================== constantes
create or replace function public._sinuca_tempo_vez() returns interval language sql immutable as $$ select interval '45 seconds' $$;
-- depois do prazo, o adversário ainda espera esta folga (o aparelho da vez manda a ação "tempo") antes de poder pedir W.O.
create or replace function public._sinuca_folga_wo() returns interval language sql immutable as $$ select interval '25 seconds' $$;
-- sem sinal do aparelho por este tempo = desconectado (o adversário pode pedir W.O.)
create or replace function public._sinuca_sem_sinal() returns interval language sql immutable as $$ select interval '40 seconds' $$;

-- ===================================================================================================== autenticação
create or replace function public._sinuca_hash(segredo text) returns text language sql immutable as $$
    select encode(sha256(convert_to('sinuca:' || segredo, 'UTF8')), 'hex')
$$;

create or replace function public._sinuca_auth(p_jogador uuid, p_segredo text)
returns public.sinuca_jogadores
language plpgsql security definer set search_path = public as $$
declare j public.sinuca_jogadores;
begin
    if p_jogador is null or p_segredo is null or char_length(p_segredo) < 32 then
        raise exception 'credenciais inválidas' using errcode = '28000';
    end if;
    update public.sinuca_jogadores set visto_em = now()
     where id = p_jogador and segredo_hash = public._sinuca_hash(p_segredo)
     returning * into j;
    if j.id is null then raise exception 'credenciais inválidas' using errcode = '28000'; end if;
    return j;
end $$;

create or replace function public._sinuca_apelido(p text) returns text language plpgsql immutable as $$
declare a text;
begin
    a := regexp_replace(btrim(coalesce(p, '')), '\s+', ' ', 'g');
    a := regexp_replace(a, '[^[:alnum:] _.\-]', '', 'g');
    if char_length(a) < 3 then raise exception 'apelido precisa de 3 a 16 letras' using errcode = '22023'; end if;
    return left(a, 16);
end $$;

-- ===================================================================================================== jogador
create or replace function public._sinuca_perfil_json(j public.sinuca_jogadores) returns jsonb
language sql stable security definer set search_path = public as $$
    select jsonb_build_object(
        'id', j.id, 'apelido', j.apelido, 'rating', j.rating, 'partidas', j.partidas, 'vitorias', j.vitorias,
        'derrotas', j.partidas - j.vitorias, 'sequencia', j.sequencia, 'melhor_sequencia', j.melhor_sequencia,
        'posicao', (select count(*) + 1 from public.sinuca_jogadores o
                     where o.partidas > 0 and (o.rating > j.rating or (o.rating = j.rating and o.criado_em < j.criado_em))))
$$;

/** Cria um jogador anônimo. Devolve o id e o segredo (o segredo só aparece aqui, uma vez). */
create or replace function public.sinuca_registrar(p_apelido text)
returns jsonb language plpgsql security definer set search_path = public as $$
declare
    s text := replace(gen_random_uuid()::text || gen_random_uuid()::text, '-', '');
    j public.sinuca_jogadores;
begin
    insert into public.sinuca_jogadores (segredo_hash, apelido)
    values (public._sinuca_hash(s), public._sinuca_apelido(p_apelido))
    returning * into j;
    return public._sinuca_perfil_json(j) || jsonb_build_object('segredo', s);
end $$;

/** Perfil (e troca de apelido, se p_apelido vier). Também diz se há partida em andamento para retomar. */
create or replace function public.sinuca_perfil(p_jogador uuid, p_segredo text, p_apelido text default null)
returns jsonb language plpgsql security definer set search_path = public as $$
declare j public.sinuca_jogadores; pid uuid;
begin
    j := public._sinuca_auth(p_jogador, p_segredo);
    if p_apelido is not null and btrim(p_apelido) <> '' and public._sinuca_apelido(p_apelido) <> j.apelido then
        update public.sinuca_jogadores set apelido = public._sinuca_apelido(p_apelido) where id = j.id returning * into j;
    end if;
    select id into pid from public.sinuca_partidas
     where estado = 'jogando' and (jogador0 = j.id or jogador1 = j.id) order by criada_em desc limit 1;
    return public._sinuca_perfil_json(j) || jsonb_build_object('partida_ativa', pid);
end $$;

create or replace function public.sinuca_ranking(p_limite integer default 20)
returns jsonb language sql stable security definer set search_path = public as $$
    select coalesce(jsonb_agg(r order by r.pos), '[]'::jsonb) from (
        select row_number() over (order by rating desc, criado_em) as pos, apelido, rating, partidas, vitorias, melhor_sequencia
          from public.sinuca_jogadores where partidas > 0
         order by rating desc, criado_em limit least(greatest(coalesce(p_limite, 20), 1), 100)
    ) r
$$;

-- ===================================================================================================== partida (json)
create or replace function public._sinuca_partida_json(p public.sinuca_partidas, eu uuid) returns jsonb
language sql stable security definer set search_path = public as $$
    select jsonb_build_object(
        'id', p.id, 'modo', p.modo, 'semente', p.semente, 'quem_sai', p.quem_sai, 'vez', p.vez, 'seq', p.seq,
        'estado', p.estado, 'vencedor', p.vencedor, 'motivo', p.motivo,
        'eu', case when p.jogador0 = eu then 0 else 1 end,
        'prazo_ms', floor(extract(epoch from (p.prazo - now())) * 1000)::bigint,   -- negativo = estourou
        'delta', case when p.jogador0 = eu then p.delta0 else p.delta1 end,
        'jogadores', jsonb_build_array(
            (select jsonb_build_object('apelido', apelido, 'rating', p.rating0, 'partidas', partidas, 'vitorias', vitorias)
               from public.sinuca_jogadores where id = p.jogador0),
            (select jsonb_build_object('apelido', apelido, 'rating', p.rating1, 'partidas', partidas, 'vitorias', vitorias)
               from public.sinuca_jogadores where id = p.jogador1)))
$$;

-- ===================================================================================================== matchmaking
create or replace function public._sinuca_janela(espera interval) returns integer language sql immutable as $$
    select least(800, 100 + floor(extract(epoch from espera) * 15))::integer
$$;

/** Tenta parear quem está na fila. Devolve a partida criada (ou null). Chamada com a linha do jogador já na fila. */
create or replace function public._sinuca_parear(p_jogador uuid)
returns public.sinuca_partidas language plpgsql security definer set search_path = public as $$
declare
    eu  public.sinuca_fila;
    adv public.sinuca_fila;
    p   public.sinuca_partidas;
    sai smallint;
begin
    select * into eu from public.sinuca_fila where jogador_id = p_jogador for update skip locked;
    if eu.jogador_id is null then return null; end if;   -- outro pedido já está pareando este jogador

    -- a janela é a mais larga das duas esperas: quem espera há mais tempo aceita adversários mais distantes
    select f.* into adv from public.sinuca_fila f
     where f.modo = eu.modo and f.jogador_id <> eu.jogador_id
       and f.visto_em > now() - interval '12 seconds'
       and abs(f.rating - eu.rating) <= greatest(public._sinuca_janela(now() - eu.entrou_em), public._sinuca_janela(now() - f.entrou_em))
       -- não reencontra na hora o mesmo adversário da última partida, se houver outra opção (o pior caso pareia)
     order by (exists (select 1 from public.sinuca_partidas x
                        where x.criada_em > now() - interval '2 minutes'
                          and ((x.jogador0 = eu.jogador_id and x.jogador1 = f.jogador_id) or (x.jogador1 = eu.jogador_id and x.jogador0 = f.jogador_id)))),
              f.entrou_em
     limit 1
     for update skip locked;
    if adv.jogador_id is null then return null; end if;

    delete from public.sinuca_fila where jogador_id in (eu.jogador_id, adv.jogador_id);
    sai := (floor(random() * 2))::smallint;
    -- jogador0 = quem está esperando há mais tempo
    insert into public.sinuca_partidas (modo, jogador0, jogador1, semente, quem_sai, vez, rating0, rating1, prazo)
    values (eu.modo,
            case when adv.entrou_em <= eu.entrou_em then adv.jogador_id else eu.jogador_id end,
            case when adv.entrou_em <= eu.entrou_em then eu.jogador_id else adv.jogador_id end,
            (floor(random() * 2147483646) + 1)::integer, sai, sai,
            case when adv.entrou_em <= eu.entrou_em then adv.rating else eu.rating end,
            case when adv.entrou_em <= eu.entrou_em then eu.rating else adv.rating end,
            now() + public._sinuca_tempo_vez() + interval '6 seconds')   -- folga da apresentação "VS"
    returning * into p;
    return p;
end $$;

create or replace function public._sinuca_status_fila(j public.sinuca_jogadores) returns jsonb
language plpgsql security definer set search_path = public as $$
declare f public.sinuca_fila; p public.sinuca_partidas;
begin
    select * into p from public.sinuca_partidas
     where estado = 'jogando' and (jogador0 = j.id or jogador1 = j.id) order by criada_em desc limit 1;
    if p.id is not null then
        return jsonb_build_object('estado', 'pareado', 'partida', public._sinuca_partida_json(p, j.id));
    end if;
    select * into f from public.sinuca_fila where jogador_id = j.id;
    if f.jogador_id is null then return jsonb_build_object('estado', 'fora'); end if;
    return jsonb_build_object(
        'estado', 'fila', 'modo', f.modo,
        'espera_ms', floor(extract(epoch from (now() - f.entrou_em)) * 1000)::bigint,
        'janela', public._sinuca_janela(now() - f.entrou_em),
        'na_fila', (select count(*) from public.sinuca_fila o where o.modo = f.modo and o.visto_em > now() - interval '12 seconds'),
        'jogando', (select count(*) from public.sinuca_partidas x where x.estado = 'jogando' and x.atualizada_em > now() - interval '2 minutes'));
end $$;

/** Entra na fila (ou volta para a partida em andamento). */
create or replace function public.sinuca_entrar_fila(p_jogador uuid, p_segredo text, p_modo text)
returns jsonb language plpgsql security definer set search_path = public as $$
declare j public.sinuca_jogadores; ativa uuid;
begin
    j := public._sinuca_auth(p_jogador, p_segredo);
    if p_modo not in ('bola8', 'sinuca') then raise exception 'modo inválido' using errcode = '22023'; end if;
    select id into ativa from public.sinuca_partidas where estado = 'jogando' and (jogador0 = j.id or jogador1 = j.id) limit 1;
    if ativa is null then
        insert into public.sinuca_fila (jogador_id, modo, rating) values (j.id, p_modo, j.rating)
        on conflict (jogador_id) do update
           set modo = excluded.modo, rating = excluded.rating, visto_em = now(),
               entrou_em = case when public.sinuca_fila.modo = excluded.modo then public.sinuca_fila.entrou_em else now() end;
        perform public._sinuca_parear(j.id);
    end if;
    return public._sinuca_status_fila(j);
end $$;

/** Batida do aparelho na fila (a cada ~1,5 s): mantém o lugar, tenta parear com a janela já aberta. */
create or replace function public.sinuca_fila_status(p_jogador uuid, p_segredo text)
returns jsonb language plpgsql security definer set search_path = public as $$
declare j public.sinuca_jogadores;
begin
    j := public._sinuca_auth(p_jogador, p_segredo);
    update public.sinuca_fila set visto_em = now() where jogador_id = j.id;
    if found then perform public._sinuca_parear(j.id); end if;
    -- limpeza: quem sumiu da fila sem avisar
    delete from public.sinuca_fila where visto_em < now() - interval '30 seconds';
    return public._sinuca_status_fila(j);
end $$;

create or replace function public.sinuca_sair_fila(p_jogador uuid, p_segredo text)
returns jsonb language plpgsql security definer set search_path = public as $$
declare j public.sinuca_jogadores;
begin
    j := public._sinuca_auth(p_jogador, p_segredo);
    delete from public.sinuca_fila where jogador_id = j.id;
    return public._sinuca_status_fila(j);
end $$;

-- ===================================================================================================== fim e rating
create or replace function public._sinuca_encerrar(p_partida uuid, p_vencedor smallint, p_motivo text)
returns public.sinuca_partidas language plpgsql security definer set search_path = public as $$
declare
    p  public.sinuca_partidas;
    a  public.sinuca_jogadores;
    b  public.sinuca_jogadores;
    ea double precision; ka integer; kb integer; d0 integer; d1 integer; s0 double precision;
begin
    select * into p from public.sinuca_partidas where id = p_partida for update;
    if p.estado = 'encerrada' then return p; end if;   -- idempotente: o rating só muda uma vez
    select * into a from public.sinuca_jogadores where id = p.jogador0 for update;
    select * into b from public.sinuca_jogadores where id = p.jogador1 for update;
    ea := 1.0 / (1.0 + power(10.0, (b.rating - a.rating) / 400.0));
    ka := case when a.partidas < 10 then 40 else 24 end;
    kb := case when b.partidas < 10 then 40 else 24 end;
    s0 := case when p_vencedor = 0 then 1.0 else 0.0 end;
    d0 := round(ka * (s0 - ea));
    d1 := round(kb * ((1 - s0) - (1 - ea)));
    -- quem vence sempre ganha pelo menos 1 ponto
    if p_vencedor = 0 then d0 := greatest(d0, 1); else d1 := greatest(d1, 1); end if;

    update public.sinuca_jogadores set
        rating = greatest(100, rating + case when id = p.jogador0 then d0 else d1 end),
        partidas = partidas + 1,
        vitorias = vitorias + case when (id = p.jogador0 and p_vencedor = 0) or (id = p.jogador1 and p_vencedor = 1) then 1 else 0 end,
        sequencia = case when (id = p.jogador0 and p_vencedor = 0) or (id = p.jogador1 and p_vencedor = 1) then sequencia + 1 else 0 end,
        melhor_sequencia = greatest(melhor_sequencia,
            case when (id = p.jogador0 and p_vencedor = 0) or (id = p.jogador1 and p_vencedor = 1) then sequencia + 1 else 0 end)
     where id in (p.jogador0, p.jogador1);

    update public.sinuca_partidas set estado = 'encerrada', vencedor = p_vencedor, motivo = p_motivo,
           delta0 = d0, delta1 = d1, atualizada_em = now()
     where id = p.id returning * into p;
    return p;
end $$;

-- ===================================================================================================== jogo
/**
 * Registra uma ação. p_seq = seq atual + 1 (idempotente: reenviar a mesma ação devolve ok).
 * p_proxima_vez: de quem é a vez depois da ação (calculado pelo motor de regras do aparelho).
 * p_vencedor: preenchido quando a ação encerra a partida.
 */
create or replace function public.sinuca_agir(
    p_jogador uuid, p_segredo text, p_partida uuid, p_seq integer, p_tipo text, p_dados jsonb,
    p_proxima_vez integer, p_vencedor integer default null)
returns jsonb language plpgsql security definer set search_path = public as $$
declare
    j  public.sinuca_jogadores;
    p  public.sinuca_partidas;
    eu smallint;
    ja public.sinuca_acoes;
begin
    j := public._sinuca_auth(p_jogador, p_segredo);
    select * into p from public.sinuca_partidas where id = p_partida for update;
    if p.id is null or (p.jogador0 <> j.id and p.jogador1 <> j.id) then
        raise exception 'partida não encontrada' using errcode = 'P0002';
    end if;
    eu := case when p.jogador0 = j.id then 0 else 1 end;

    -- reenvio (a resposta anterior se perdeu na rede): mesma seq, mesmo autor → ok sem repetir
    select * into ja from public.sinuca_acoes where partida_id = p.id and seq = p_seq;
    if ja.partida_id is not null then
        if ja.jogador = eu and ja.tipo = p_tipo then
            return jsonb_build_object('ok', true, 'repetida', true, 'partida', public._sinuca_partida_json(p, j.id));
        end if;
        return jsonb_build_object('ok', false, 'erro', 'fora_de_ordem', 'partida', public._sinuca_partida_json(p, j.id));
    end if;

    if p.estado <> 'jogando' then
        return jsonb_build_object('ok', false, 'erro', 'encerrada', 'partida', public._sinuca_partida_json(p, j.id));
    end if;
    if p_seq <> p.seq + 1 then
        return jsonb_build_object('ok', false, 'erro', 'fora_de_ordem', 'partida', public._sinuca_partida_json(p, j.id));
    end if;
    if p_tipo not in ('tacada', 'tempo', 'decisao', 'encerrar', 'desistir') then
        raise exception 'tipo inválido' using errcode = '22023';
    end if;
    if p_tipo <> 'desistir' and p.vez <> eu then
        return jsonb_build_object('ok', false, 'erro', 'nao_e_sua_vez', 'partida', public._sinuca_partida_json(p, j.id));
    end if;
    if p_proxima_vez is null or p_proxima_vez not in (0, 1) then
        raise exception 'próxima vez inválida' using errcode = '22023';
    end if;
    if p_vencedor is not null and p_vencedor not in (0, 1) then
        raise exception 'vencedor inválido' using errcode = '22023';
    end if;
    if octet_length(coalesce(p_dados, '{}'::jsonb)::text) > 8192 then
        raise exception 'ação grande demais' using errcode = '22023';
    end if;

    insert into public.sinuca_acoes (partida_id, seq, jogador, tipo, dados)
    values (p.id, p_seq, eu, p_tipo, coalesce(p_dados, '{}'::jsonb));

    update public.sinuca_partidas set
        seq = p_seq, vez = p_proxima_vez,
        prazo = now() + public._sinuca_tempo_vez()
              -- a tacada ainda vai rolar na tela do adversário antes de ele poder mirar
              + case when p_tipo in ('tacada', 'tempo') then interval '8 seconds' else interval '0' end,
        mira0 = null, mira1 = null,
        atualizada_em = now(),
        visto0 = case when eu = 0 then now() else visto0 end,
        visto1 = case when eu = 1 then now() else visto1 end
     where id = p.id returning * into p;

    if p_tipo = 'desistir' then
        p := public._sinuca_encerrar(p.id, (1 - eu)::smallint, 'desistencia');
    elsif p_tipo = 'tempo' and (select count(*) from (
            select a.tipo from public.sinuca_acoes a where a.partida_id = p.id and a.jogador = eu order by a.seq desc limit 3) u
          where u.tipo = 'tempo') = 3 then
        -- ausente: 3 vezes seguidas deixou o relógio estourar (na saída da sinuca a falta só repete a saída)
        p := public._sinuca_encerrar(p.id, (1 - eu)::smallint, 'wo');
    elsif p_vencedor is not null then
        p := public._sinuca_encerrar(p.id, p_vencedor::smallint, 'normal');
    end if;
    return jsonb_build_object('ok', true, 'partida', public._sinuca_partida_json(p, j.id));
end $$;

/**
 * Batida do aparelho durante a partida (~2 por segundo): manda a mira ao vivo de quem joga e recebe as ações novas,
 * a mira do adversário e se ele está conectado.
 */
create or replace function public.sinuca_sincronizar(
    p_jogador uuid, p_segredo text, p_partida uuid, p_desde integer, p_mira jsonb default null)
returns jsonb language plpgsql security definer set search_path = public as $$
declare
    j  public.sinuca_jogadores;
    p  public.sinuca_partidas;
    eu smallint;
    visto_adv timestamptz;
begin
    j := public._sinuca_auth(p_jogador, p_segredo);
    select * into p from public.sinuca_partidas where id = p_partida;
    if p.id is null or (p.jogador0 <> j.id and p.jogador1 <> j.id) then
        raise exception 'partida não encontrada' using errcode = 'P0002';
    end if;
    eu := case when p.jogador0 = j.id then 0 else 1 end;
    if p.estado = 'jogando' then
        update public.sinuca_partidas set
            visto0 = case when eu = 0 then now() else visto0 end,
            visto1 = case when eu = 1 then now() else visto1 end,
            mira0 = case when eu = 0 and p.vez = 0 and p_mira is not null and octet_length(p_mira::text) < 512 then p_mira else mira0 end,
            mira1 = case when eu = 1 and p.vez = 1 and p_mira is not null and octet_length(p_mira::text) < 512 then p_mira else mira1 end
         where id = p.id returning * into p;
    end if;
    visto_adv := case when eu = 0 then p.visto1 else p.visto0 end;
    return jsonb_build_object(
        'partida', public._sinuca_partida_json(p, j.id),
        'acoes', coalesce((select jsonb_agg(jsonb_build_object('seq', a.seq, 'jogador', a.jogador, 'tipo', a.tipo, 'dados', a.dados) order by a.seq)
                             from public.sinuca_acoes a where a.partida_id = p.id and a.seq > coalesce(p_desde, 0)), '[]'::jsonb),
        'mira', case when eu = 0 then p.mira1 else p.mira0 end,
        'adv_online', visto_adv > now() - interval '8 seconds',
        'adv_sem_sinal_ms', floor(extract(epoch from (now() - visto_adv)) * 1000)::bigint);
end $$;

/** Vitória por W.O.: o adversário estourou o relógio sem mandar a ação de tempo, ou sumiu. */
create or replace function public.sinuca_reivindicar_wo(p_jogador uuid, p_segredo text, p_partida uuid)
returns jsonb language plpgsql security definer set search_path = public as $$
declare
    j  public.sinuca_jogadores;
    p  public.sinuca_partidas;
    eu smallint;
    visto_adv timestamptz;
begin
    j := public._sinuca_auth(p_jogador, p_segredo);
    select * into p from public.sinuca_partidas where id = p_partida for update;
    if p.id is null or (p.jogador0 <> j.id and p.jogador1 <> j.id) then
        raise exception 'partida não encontrada' using errcode = 'P0002';
    end if;
    eu := case when p.jogador0 = j.id then 0 else 1 end;
    if p.estado <> 'jogando' then
        return jsonb_build_object('ok', false, 'erro', 'encerrada', 'partida', public._sinuca_partida_json(p, j.id));
    end if;
    visto_adv := case when eu = 0 then p.visto1 else p.visto0 end;
    if (p.vez <> eu and now() > p.prazo + public._sinuca_folga_wo())
       or visto_adv < now() - public._sinuca_sem_sinal() then
        p := public._sinuca_encerrar(p.id, eu, 'wo');
        return jsonb_build_object('ok', true, 'partida', public._sinuca_partida_json(p, j.id));
    end if;
    return jsonb_build_object('ok', false, 'erro', 'cedo_demais', 'partida', public._sinuca_partida_json(p, j.id));
end $$;

-- ===================================================================================================== permissões
revoke all on function public._sinuca_tempo_vez(), public._sinuca_folga_wo(), public._sinuca_sem_sinal(),
    public._sinuca_hash(text), public._sinuca_auth(uuid, text), public._sinuca_apelido(text),
    public._sinuca_perfil_json(public.sinuca_jogadores), public._sinuca_partida_json(public.sinuca_partidas, uuid),
    public._sinuca_janela(interval), public._sinuca_parear(uuid), public._sinuca_status_fila(public.sinuca_jogadores),
    public._sinuca_encerrar(uuid, smallint, text)
    from public, anon, authenticated;

revoke all on function public.sinuca_registrar(text), public.sinuca_perfil(uuid, text, text), public.sinuca_ranking(integer),
    public.sinuca_entrar_fila(uuid, text, text), public.sinuca_fila_status(uuid, text), public.sinuca_sair_fila(uuid, text),
    public.sinuca_agir(uuid, text, uuid, integer, text, jsonb, integer, integer),
    public.sinuca_sincronizar(uuid, text, uuid, integer, jsonb), public.sinuca_reivindicar_wo(uuid, text, uuid)
    from public;
grant execute on function public.sinuca_registrar(text), public.sinuca_perfil(uuid, text, text), public.sinuca_ranking(integer),
    public.sinuca_entrar_fila(uuid, text, text), public.sinuca_fila_status(uuid, text), public.sinuca_sair_fila(uuid, text),
    public.sinuca_agir(uuid, text, uuid, integer, text, jsonb, integer, integer),
    public.sinuca_sincronizar(uuid, text, uuid, integer, jsonb), public.sinuca_reivindicar_wo(uuid, text, uuid)
    to anon, authenticated;

-- limpeza periódica opcional (se pg_cron estiver ligado): partidas abandonadas há mais de 1 dia viram W.O. de quem
-- estava esperando; filas velhas somem. Rodar: select public.sinuca_faxina();
create or replace function public.sinuca_faxina() returns integer
language plpgsql security definer set search_path = public as $$
declare n integer := 0; r record;
begin
    delete from public.sinuca_fila where visto_em < now() - interval '30 seconds';
    for r in select id, vez from public.sinuca_partidas where estado = 'jogando' and atualizada_em < now() - interval '1 day' loop
        perform public._sinuca_encerrar(r.id, (1 - r.vez)::smallint, 'wo');
        n := n + 1;
    end loop;
    return n;
end $$;
revoke all on function public.sinuca_faxina() from public, anon, authenticated;
