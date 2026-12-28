-- Faturas de "pagar depois" por situação e torneio (Services/FaturaAberta). Só contagem e soma, sem nome.
-- Serve pra comparar antes e depois da conferência de 15 minutos que cancela as que perderam o motivo.
select p."TorneioId" as torneio, p."Status" as situacao,
       (p."ExpiraEm" > now() - interval '30 days') as na_conferencia,
       count(*) as faturas, sum(p."Valor") as valor,
       count(*) filter (where d."Id" is null and p."DadosInscricao"::json->>'DuplaId' is not null) as sem_dupla,
       count(*) filter (where d."Pago") as dupla_paga
from "Pagamento" p
left join "Dupla" d on d."Id" = (p."DadosInscricao"::json->>'DuplaId')::int
where p."Tipo" = 'TorneioPagarDepois'
group by 1, 2, 3
order by 1, 2, 3;
