-- Raio-x do sistema pra decidir prioridade: o que quebra, o que e usado e o que o banco varre.
-- O log e publico: so contagem agregada, em faixa ou porcentagem. Sem nome, valor ou texto de erro.

\echo '== 1. Erros registrados (a tabela guarda 90 dias), por tipo e rota'
SELECT "Tipo" AS tipo, "Metodo" AS metodo,
       regexp_replace(regexp_replace(split_part("Caminho", '?', 1), '(?=[A-Za-z0-9_-]*[0-9])[A-Za-z0-9_-]{16,}', '{codigo}', 'g'), '[0-9]+', '{n}', 'g') AS rota,
       count(*) AS vezes,
       count(*) FILTER (WHERE "QuandoEm" >= now()::timestamp - interval '21 days') AS nos_21_dias,
       min("QuandoEm")::date AS primeira, max("QuandoEm")::date AS ultima
FROM "ErroDoSistema"
GROUP BY 1, 2, 3 ORDER BY max("QuandoEm") DESC, count(*) DESC LIMIT 45;

\echo '== 2. O que foi usado por mes (faixa: 0, 1-9, 10-99, 100-999, 1000+)'
WITH uso AS (
  SELECT 'aula' AS o_que, "DataHora" AS quando FROM "Aula"
  UNION ALL SELECT 'reserva de quadra', "CriadoEm" FROM "MarcacaoJogo"
  UNION ALL SELECT 'buscar jogo', "CriadoEm" FROM "AvisoJogo"
  UNION ALL SELECT 'sessao de grupo', "CriadoEm" FROM "SessaoGrupo"
  UNION ALL SELECT 'desafio', "PropostoEm" FROM "Desafio"
  UNION ALL SELECT 'palpite', p."DataHora" FROM "PalpitePartida" p
  UNION ALL SELECT 'jogo-aula', "CriadoEm" FROM "JogoAula"
  UNION ALL SELECT 'comanda do bar', "AbertaEm" FROM "Comanda"
  UNION ALL SELECT 'fatura do aluno', "FechadaEm" FROM "FaturaDoAluno"
  UNION ALL SELECT 'pagamento online', "CriadoEm" FROM "Pagamento"
  UNION ALL SELECT 'inscricao de dupla', "CriadoEm" FROM "Dupla"
  UNION ALL SELECT 'aviso no sininho', "CriadoEm" FROM "AvisoDoJogador"
  UNION ALL SELECT 'comentario de perfil', "CriadoEm" FROM "ComentariosPerfil"
  UNION ALL SELECT 'clique no patrocinador', "Quando" FROM "CliqueNoPatrocinador"
), meses AS (SELECT generate_series(0, 4) AS atras)
SELECT u.o_que,
       string_agg(CASE WHEN u.n = 0 THEN '0' WHEN u.n < 10 THEN '1-9' WHEN u.n < 100 THEN '10-99' WHEN u.n < 1000 THEN '100-999' ELSE '1000+' END, ' | ' ORDER BY u.atras DESC) AS ago_set_out_nov_dez
FROM (SELECT o.o_que, m.atras,
             (SELECT count(*) FROM uso x WHERE x.o_que = o.o_que
                AND x.quando >= date_trunc('month', now()::timestamp) - make_interval(months => m.atras)
                AND x.quando < date_trunc('month', now()::timestamp) - make_interval(months => m.atras - 1)) AS n
      FROM (SELECT DISTINCT o_que FROM uso) o CROSS JOIN meses m) u
GROUP BY u.o_que ORDER BY u.o_que;

\echo '== 3. Contas por mes de cadastro: quanto cada passo vira uso (%)'
SELECT to_char(date_trunc('month', j."CriadoEm"), 'YYYY-MM') AS mes,
       CASE WHEN count(*) < 10 THEN '1-9' WHEN count(*) < 100 THEN '10-99' WHEN count(*) < 300 THEN '100-299' ELSE '300+' END AS contas,
       round(100.0*count(*) FILTER (WHERE j."TermosAceitosEm" IS NOT NULL) / count(*)) AS aceitou_termos,
       round(100.0*count(*) FILTER (WHERE EXISTS (SELECT 1 FROM "Dupla" d WHERE d."Jogador1Id" = j."Id" OR d."Jogador2Id" = j."Id")) / count(*)) AS jogou_ou_inscreveu,
       round(100.0*count(*) FILTER (WHERE EXISTS (SELECT 1 FROM "PushSubscriptionJogador" p WHERE p."JogadorId" = j."Id")) / count(*)) AS com_push,
       round(100.0*count(*) FILTER (WHERE j."InstalouAppEm" IS NOT NULL) / count(*)) AS instalou,
       round(100.0*count(*) FILTER (WHERE EXISTS (SELECT 1 FROM "JogadorCategoria" c WHERE c."JogadorId" = j."Id")) / count(*)) AS marcou_categoria,
       round(100.0*count(*) FILTER (WHERE EXISTS (SELECT 1 FROM "JogadorClube" c WHERE c."JogadorId" = j."Id")) / count(*)) AS marcou_clube,
       round(100.0*count(*) FILTER (WHERE EXISTS (SELECT 1 FROM "JogadorDiaHorario" h WHERE h."JogadorId" = j."Id")) / count(*)) AS marcou_horario
FROM "Jogador" j WHERE j."ExcluidoEm" IS NULL AND j."CriadoEm" IS NOT NULL
GROUP BY 1, date_trunc('month', j."CriadoEm") ORDER BY 1;

\echo '== 4. Qualidade do cadastro (%) e nomes repetidos (grupos)'
SELECT round(100.0*count(*) FILTER (WHERE "Sexo" IS NULL OR "Sexo" = '') / count(*)) AS sem_sexo,
       round(100.0*count(*) FILTER (WHERE "Cidade" IS NULL OR "Cidade" = '') / count(*)) AS sem_cidade,
       (SELECT count(*) FROM (SELECT 1 FROM "Jogador" WHERE "ExcluidoEm" IS NULL GROUP BY lower(trim("Nome")) HAVING count(*) > 1) r) AS nomes_repetidos
FROM "Jogador" WHERE "ExcluidoEm" IS NULL;

\echo '== 5. Avisos no sininho por mes: lidos e com push (%)'
SELECT to_char(date_trunc('month', a."CriadoEm"), 'YYYY-MM') AS mes,
       round(100.0*count(a."LidaEm") / count(*)) AS lidos,
       round(100.0*count(*) FILTER (WHERE EXISTS (SELECT 1 FROM "PushSubscriptionJogador" p WHERE p."JogadorId" = a."JogadorId")) / count(*)) AS dono_com_push
FROM "AvisoDoJogador" a GROUP BY 1 ORDER BY 1;

\echo '== 6. Inscritos dos torneios ainda por jogar: quem recebe push (%)'
SELECT t."Id" AS torneio, t."Status" AS situacao, t."DataInicio"::date AS inicio,
       round(100.0*count(*) FILTER (WHERE EXISTS (SELECT 1 FROM "PushSubscriptionJogador" p WHERE p."JogadorId" = i.jid)) / count(*)) AS com_push
FROM "Torneio" t
JOIN (SELECT DISTINCT c."TorneioId" AS tid, x.jid
      FROM "Dupla" d JOIN "Categoria" c ON c."Id" = d."CategoriaId"
      CROSS JOIN LATERAL (VALUES (d."Jogador1Id"), (d."Jogador2Id")) AS x(jid) WHERE x.jid IS NOT NULL) i ON i.tid = t."Id"
WHERE t."DataInicio" >= now()::timestamp - interval '2 days' GROUP BY 1, 2, 3 ORDER BY 3;

\echo '== 7. Tabelas mais varridas por inteiro (sem indice)'
SELECT relname AS tabela, pg_size_pretty(pg_total_relation_size(relid)) AS tamanho,
       seq_scan AS varreduras, idx_scan AS por_indice, seq_tup_read / greatest(seq_scan, 1) AS linhas_por_varredura
FROM pg_stat_user_tables ORDER BY seq_tup_read DESC LIMIT 25;
SELECT stats_reset::date AS contando_desde FROM pg_stat_database WHERE datname = current_database();

\echo '== 8. Campanha no Padelimetro: tamanho dos movimentos (regra nova: +5, -2, 0)'
SELECT h."Delta" AS delta, count(*) AS vezes, min(h."CriadoEm")::date AS primeiro, max(h."CriadoEm")::date AS ultimo
FROM "HistoricoDePadelimetro" h WHERE h."Motivo" ILIKE '%campanha%'
GROUP BY 1 ORDER BY 1;
