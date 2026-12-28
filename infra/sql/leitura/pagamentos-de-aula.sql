-- Aula em grupo paga e conta do mês cobrada pelo app. Só contagem, sem nome nem valor de ninguém.
-- `na_fila_ja_paga`: quem pagou com a turma cheia, antes de a turma cheia deixar de cobrar (parte 5).
select p."Tipo" as tipo, p."Status" as situacao, count(*) as pagamentos,
       count(*) filter (where i."EmListaDeEspera") as na_fila_ja_paga
from "Pagamento" p
left join "InscricaoJogoAula" i on i."JogoAulaId" = p."JogoAulaId" and i."JogadorId" = p."JogadorId"
where p."Tipo" in ('Aula', 'FaturaDeAula')
group by 1, 2
order by 1, 2;

select "Status" as situacao, count(*) as aulas_em_grupo, count(*) filter (where "Preco" > 0) as com_preco,
       count(*) filter (where "LimiteVagas" is not null) as com_limite
from "JogoAula" group by 1 order by 1;

select "Status" as situacao, count(*) as contas_do_mes, count(*) filter (where "PagamentoId" is not null) as com_cobranca
from "FaturaDoAluno" group by 1 order by 1;
