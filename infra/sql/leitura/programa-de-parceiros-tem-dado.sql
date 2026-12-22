-- por quê: Felipe, 22/12/2026 — "não existe mais isso de parceiro, pode remover". Antes de apagar
-- tabela, quanto dado o programa de parceiro COMERCIAL tem (leads, repasses, quem é parceiro).
-- Só contagem: nada de nome, contato ou valor individual.
SELECT 'LeadsComerciais' AS tabela, COUNT(*) AS linhas FROM "LeadsComerciais"
UNION ALL SELECT 'RepassesAoParceiro', COUNT(*) FROM "RepassesAoParceiro"
UNION ALL SELECT 'Jogador parceiro comercial', COUNT(*) FROM "Jogador" WHERE "IsParceiroComercial";
