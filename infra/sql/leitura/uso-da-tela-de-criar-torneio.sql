-- Quantos torneios fogem do padrão em cada opção da tela de criar. Só contagem, sem nome de ninguém.
-- É o estado de HOJE: o que o organizador mudou depois de criar entra junto.
with t as (
  select t."ContagemDeGames", t."DataFim", t."DataInicio", t."FormaPagamento", t."Formato", t."FormatoUnico", t."GamesFaseGrupos", t."HoraFimDoDia", t."HoraInicioDiasSeguintes", t."HoraInicioDoDia", t."ImagemCapa", t."LimiteDuplasTotal", t."Oculto", t."PagamentoObrigatorioNaInscricao", t."PalpitometroEm", t."PermiteImpedimentos", t."PermiteMultiplasCategorias", t."PrazoPagamento", t."PrecoSegundaInscricao", t."PrevisaoChaveamento", t."PrevisaoEncerramentoInscricoes", t."QuemMarcaPlacar", t."RecadoAosInscritos", t."Restrito", t."SemHorarioPrevisto", t."SetsFaseGrupos", t."SetsSoDaFinal", t."TaxaPorImpedimento", t."TempoFinalMinutos", t."TempoMataMataMinutos", t."TempoPrevistoPartidaMinutos", t."TempoSemifinalMinutos", t."TimeExclusivoId", t."UsaCheckIn", t."UsaVotacaoDeMvp", t."ValidarPeloRankingRs",
         (select count(*) from "TorneioOrganizador" o where o."TorneioId" = t."Id") as orgs,
         (select count(distinct q."ClubeId") from "Quadra" q where q."TorneioId" = t."Id") as clubes,
         (select count(*) from "Categoria" c where c."TorneioId" = t."Id" and c."LimiteDuplas" is not null) as com_vagas,
         (select count(*) from "Categoria" c where c."TorneioId" = t."Id" and c."DeTimes") as de_times
  from "Torneio" t where t."TorneioOrigemId" is null
)
select o.opcao, count(*) filter (where o.usa) as usam, count(*) as de_quantos,
       count(*) filter (where o.usa and t."DataInicio" > now() - interval '6 months') as usam_6_meses,
       count(*) filter (where t."DataInicio" > now() - interval '6 months') as de_6_meses
from t cross join lateral (values
  ('formato americano', t."Formato" <> 'Padrao'),
  ('capa', t."ImagemCapa" is not null),
  ('data de fim', t."DataFim" is not null),
  ('com hora marcada', not t."SemHorarioPrevisto"),
  ('duracao diferente de 50', t."TempoPrevistoPartidaMinutos" <> 50),
  ('duracao por fase', t."TempoMataMataMinutos" + t."TempoSemifinalMinutos" + t."TempoFinalMinutos" > 0),
  ('horario do dia fora do padrao', t."HoraInicioDoDia" <> '18:00' or t."HoraInicioDiasSeguintes" <> '08:00' or t."HoraFimDoDia" not in ('23:50', '23:00')),
  ('limite de duplas no torneio', t."LimiteDuplasTotal" is not null),
  ('vagas por categoria', t.com_vagas > 0),
  ('previsao fim das inscricoes', t."PrevisaoEncerramentoInscricoes" is not null),
  ('previsao das chaves', t."PrevisaoChaveamento" is not null),
  ('recado', t."RecadoAosInscritos" is not null),
  ('recebe por fora', t."FormaPagamento" = 'Externo'),
  ('pagar depois', not t."PagamentoObrigatorioNaInscricao"),
  ('prazo pra pagar', t."PrazoPagamento" is not null),
  ('mais de um clube', t.clubes > 1),
  ('check-in', t."UsaCheckIn"),
  ('sem mvp', not t."UsaVotacaoDeMvp"),
  ('palpitometro diferente', t."PalpitometroEm" <> 'Todas'),
  ('placar por jogador', t."QuemMarcaPlacar" <> 'Organizacao'),
  ('impedimentos', t."PermiteImpedimentos"),
  ('taxa por impedimento', t."TaxaPorImpedimento" > 0),
  ('restrito', t."Restrito"),
  ('so de um time', t."TimeExclusivoId" is not null),
  ('oculto', t."Oculto"),
  ('uma categoria so por pessoa', not t."PermiteMultiplasCategorias"),
  ('preco da segunda', t."PrecoSegundaInscricao" is not null),
  ('trava do ranking rs', t."ValidarPeloRankingRs"),
  ('formato por fase', not t."FormatoUnico"),
  ('soma de games', t."ContagemDeGames" <> 'Ate'),
  ('grupos diferente de 1 set de 9', t."SetsFaseGrupos" <> 1 or t."GamesFaseGrupos" <> 9),
  ('final com regra propria', t."SetsSoDaFinal" > 0),
  ('mais de um organizador', t.orgs > 1),
  ('categoria de times', t.de_times > 0)
) as o(opcao, usa)
group by o.opcao order by 2 desc;
