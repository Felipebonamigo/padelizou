// A TRAVA DO WORKFLOW "Banco" (.github/workflows/banco.yml). Roda no runner antes do SSH:
//
//     node infra/sql/trava.js leitura/x.sql   → sai 0 e não imprime nada, ou sai 1 com o motivo
//
// ⚠️ O REPOSITÓRIO É PÚBLICO, e o log do Actions também: o que o psql imprime, qualquer um lê.
// Por isso o script não pode citar coluna de dado pessoal sensível nem usar `*` (que puxaria
// essas colunas sem nomear). Nome de jogador e de torneio pode — já é público no site.
// Conferido por Padelizou.Tests/js/conferir-trava-do-banco.js.
const fs = require('fs');
const path = require('path');

// Pedaços de nome de coluna sensível (Cpf, PagadorCpf, Email, Celular, SenhaHash, TokenRecuperacao,
// ChaveAcesso, ChavePixOrganizador, Asaas*, Endereco, Cep...). Comparado por identificador, não
// por texto solto: "PapelDaChave" e "ChaveDireta" são colunas da chave do torneio e passam.
const CONTEM = ['cpf', 'email', 'telefone', 'celular', 'whatsapp', 'senha', 'password', 'token',
  'chaveacesso', 'chavepix', 'pix', 'asaas', 'endereco', 'nascimento', 'cartao', 'p256dh', 'secret'];
const EXATOS = ['chave', 'auth', 'cep', 'hash'];
function sensivelEm(sql) {
  const ids = sql.toLowerCase().match(/[a-z_][a-z0-9_]*/g) || [];
  return ids.find(id => EXATOS.includes(id) || CONTEM.some(c => id.includes(c)));
}
const ESQUEMA = /\b(drop|alter|truncate|create|grant|revoke|copy|vacuum)\b/i;
const ESCRITA = /\b(insert|update|delete|merge)\b/i;

function motivoParaRecusar(caminho, texto) {
  const m = /^(leitura|escrita)\/[a-z0-9][a-z0-9-]*\.sql$/.exec(caminho || '');
  if (!m) return 'O script tem que ser leitura/<nome>.sql ou escrita/<nome>.sql (minúsculas, números e hífen).';
  const sql = (texto || '').replace(/--[^\n]*/g, ' ');
  if (!sql.trim()) return 'Script vazio.';
  const sensivel = sensivelEm(sql);
  if (sensivel) return `O script cita "${sensivel}" — dado sensível não sai no log público.`;
  if (/(^|[\s,(.])\*/.test(sql.replace(/count\(\s*\*\s*\)/gi, ''))) return 'Sem "*": nomeie as colunas (o log é público).';
  if (ESQUEMA.test(sql)) return 'Esquema muda por migration, não por aqui.';
  if (m[1] === 'leitura' && ESCRITA.test(sql)) return 'Script de leitura não escreve — ponha em escrita/.';
  return null;
}

module.exports = { motivoParaRecusar };

if (require.main === module) {
  const caminho = process.argv[2];
  const arquivo = path.join(__dirname, caminho || '');
  let texto = '';
  try { texto = fs.readFileSync(arquivo, 'utf8'); } catch { console.log(`ERRO: não achei infra/sql/${caminho}`); process.exit(1); }
  const motivo = motivoParaRecusar(caminho, texto);
  if (motivo) { console.log('ERRO: ' + motivo); process.exit(1); }
}
