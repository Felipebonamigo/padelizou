# Banco por workflow (`.github/workflows/banco.yml`)

🗣️ Felipe, 30/11/2026: *"eu quero que você possa fazer tudo sem mim"* — escolheu leitura **e** escrita.
O Claude roda SQL em `dev`/`prod` sem SSH próprio: commita o script aqui e dispara o workflow
**Banco** (GitHub Actions → Banco → Run workflow), que usa a mesma chave SSH do Deploy.

| Pasta | De onde roda | Como roda |
|---|---|---|
| `leitura/` | qualquer branch | transação **só leitura** (`default_transaction_read_only`) |
| `escrita/` | só do `main` (PR + CI) | `pg_dump` do banco inteiro antes (`/var/backups/padelizou-deploy/sql-antes-de-*`, guarda 10), depois **transação única** — erro no meio desfaz tudo |

⚠️ **O repositório é público, e o log do Actions também.** A trava (`trava.js`, conferida por
`Padelizou.Tests/js/conferir-trava-do-banco.js`) recusa: nome fora de `leitura|escrita/<minúsculas-e-hífen>.sql`,
coluna de dado sensível (CPF, e-mail, telefone, celular, senha, token, Asaas, Pix, endereço, CEP…),
`*`, e mudança de esquema (esquema é migration). Nome de jogador e de torneio pode: já é público no site.

**Escrita é exceção, não caminho.** Corrigir dado de produção na mão é o que o projeto evita: defeito
vira teste e código. O script de escrita existe pro conserto pontual de dado que o código não
alcança — e ganha nome com data (`escrita/2026-11-30-....sql`) e um `-- por quê` no topo.

Voltar uma escrita: `gunzip -c <cópia> | sudo -u postgres psql <banco>` num banco novo, e copiar
de lá o que precisar (não por cima do banco no ar).
