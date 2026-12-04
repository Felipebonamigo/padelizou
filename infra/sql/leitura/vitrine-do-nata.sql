-- por quê: Felipe, 04/12/2026: "NATA II não está aparecendo para todos" — ver quais réguas da
-- vitrine (PermissaoDeOrganizador.ApareceNaVitrine / SeAnuncia) o torneio cumpre.
SELECT "Id", "Nome", "Status", "AprovadoEm" IS NOT NULL AS aprovado, "Oculto", "Restrito",
       "TimeExclusivoId", "DataInicio"
FROM "Torneio" WHERE "Nome" ILIKE '%nata%' ORDER BY "Id";
