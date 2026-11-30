// A TRAVA DO WORKFLOW "Banco" (.github/workflows/banco.yml), conferida no Node.
//
//     node Padelizou.Tests/js/conferir-trava-do-banco.js
//
// ⚠️ O `dotnet test` NÃO enxerga este arquivo — quem roda é o CI, no passo que varre
// `Padelizou.Tests/js/conferir-*.js`.
//
// 🗣️ Felipe, 30/11/2026: "eu quero que você possa fazer tudo sem mim" — escolheu leitura e
// escrita no banco. O repositório é PÚBLICO: o log do Actions é visível pra qualquer um. A trava
// (infra/sql/trava.js) só deixa rodar script commitado em infra/sql/leitura|escrita, com nome
// fechado, e recusa script que toque em dado pessoal sensível.
const assert = require('assert');
const path = require('path');
const { motivoParaRecusar } = require(path.join(__dirname, '..', '..', 'infra', 'sql', 'trava.js'));

let falhas = 0;
function caso(nome, fn) {
  try { fn(); console.log('ok   ' + nome); }
  catch (e) { falhas++; console.log('FALHOU ' + nome + '\n     ' + e.message); }
}

const bom = 'SELECT c."Id", c."Nome" FROM "Categoria" c WHERE c."DuplasNoDtnPorGrupo" > 0;';

caso('leitura com nome fechado passa', () =>
  assert.strictEqual(motivoParaRecusar('leitura/opcoes-do-treta-fora-do-treta.sql', bom), null));
caso('escrita com nome fechado passa', () =>
  assert.strictEqual(motivoParaRecusar('escrita/2026-11-30-limpar-dtn.sql', 'UPDATE "Categoria" SET "QuantidadeGrupos" = NULL WHERE "Id" = 1;'), null));
caso('caminho fora das duas pastas é recusado', () =>
  assert.ok(motivoParaRecusar('../../etc/passwd', bom)));
caso('caminho com subida de pasta é recusado', () =>
  assert.ok(motivoParaRecusar('leitura/../escrita/x.sql', bom)));
caso('nome com espaço ou maiúscula é recusado', () =>
  assert.ok(motivoParaRecusar('leitura/Minha Consulta.sql', bom)));
for (const coluna of ['Cpf', 'PagadorCpf', 'Email', 'Telefone', 'Celular', 'SenhaHash', 'TokenRecuperacao', 'Chave', 'ChaveAcesso', 'ChavePixOrganizador', 'AsaasCustomerId', 'Endereco', 'Cep', 'Auth']) {
  caso(`script que cita ${coluna} é recusado`, () =>
    assert.ok(motivoParaRecusar('leitura/x.sql', `SELECT "${coluna}" FROM "Jogador";`)));
}
caso('colunas da chave do torneio passam (PapelDaChave, ChaveDireta)', () =>
  assert.strictEqual(motivoParaRecusar('leitura/x.sql', 'SELECT "PapelDaChave", "ChaveDireta", "CabecaDeChave" FROM "Categoria";'), null));
caso('SELECT * é recusado (puxaria coluna sensível sem nomear)', () =>
  assert.ok(motivoParaRecusar('leitura/x.sql', 'SELECT * FROM "Jogador";')));
caso('t.* também é recusado', () =>
  assert.ok(motivoParaRecusar('leitura/x.sql', 'SELECT j.* FROM "Jogador" j;')));
caso('escrita não pode mexer no esquema', () =>
  assert.ok(motivoParaRecusar('escrita/x.sql', 'DROP TABLE "Categoria";')));
caso('leitura não pode escrever', () =>
  assert.ok(motivoParaRecusar('leitura/x.sql', 'UPDATE "Categoria" SET "QuantidadeGrupos" = 2;')));
caso('script vazio é recusado', () =>
  assert.ok(motivoParaRecusar('leitura/x.sql', '  \n')));

if (falhas) { console.log(`\n${falhas} caso(s) falharam`); process.exit(1); }
console.log('\ntrava do banco: tudo certo');
