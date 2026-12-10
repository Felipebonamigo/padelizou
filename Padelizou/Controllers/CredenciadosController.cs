using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using Padelizou.Services;
using Padelizou.ViewModels;

namespace Padelizou.Controllers;

// CREDENCIADOS (CREDENCIADOS.md, entrega 1a): o pedido do jogador, o painel do avaliador e a
// gestão de grupos e avaliadores, que é só do admin.
//
// ⚠️ Toda ação que grava passa por `Credenciamento.EhAvaliadorAsync` (ou pelo admin, nas de
// gestão). É a régua única: a inscrição (entrega 1c) vai perguntar a mesma coisa.
[Authorize]
public class CredenciadosController : Controller
{
    private readonly DbPadelContext _context;
    private readonly IPushNotificationService _push;

    public CredenciadosController(DbPadelContext context, IPushNotificationService push)
    {
        _context = context;
        _push = push;
    }

    // ── O painel ──────────────────────────────────────────────────────────────────────────

    [HttpGet]
    public async Task<IActionResult> Painel(int? grupoId)
    {
        var meuId = MeuId();
        if (meuId == null) return Forbid();

        bool admin = await SouAdminAsync(meuId.Value);

        // Admin vê todos os grupos; avaliador, só os dele.
        var grupos = admin
            ? await _context.GruposDeCredenciados.OrderBy(g => g.Nome).ToListAsync()
            : await _context.AvaliadoresDosCredenciados
                .Where(a => a.JogadorId == meuId)
                .Select(a => a.Grupo).OrderBy(g => g.Nome).ToListAsync();

        if (!admin && grupos.Count == 0) return Forbid();

        var grupo = grupoId is int gid ? grupos.FirstOrDefault(g => g.Id == gid) : grupos.FirstOrDefault();
        if (grupoId != null && grupo == null) return Forbid();

        var vm = new PainelDosCredenciadosVM { Grupos = grupos, Grupo = grupo, EhAdmin = admin };

        if (admin)
        {
            vm.CategoriasPadrao = (await _context.CategoriasPadrao.Where(c => c.Ativa)
                    .OrderBy(c => c.Nome).Select(c => new { c.Id, c.Nome }).ToListAsync())
                .Select(c => (c.Id, c.Nome)).ToList();
        }

        if (grupo != null)
        {
            var linhas = await _context.Credenciados
                .Where(c => c.GrupoId == grupo.Id
                    && (c.Situacao == SituacaoDoCredenciado.Pendente || c.Situacao == SituacaoDoCredenciado.Aprovado))
                .Select(c => new
                {
                    c.JogadorId, c.Jogador.Nome, c.Jogador.Apelido, c.Jogador.FotoPerfil,
                    c.Situacao, c.PedidoEm, c.DecididoEm, c.Motivo,
                })
                .ToListAsync();

            vm.Pendentes = linhas.Where(l => l.Situacao == SituacaoDoCredenciado.Pendente)
                .OrderBy(l => l.PedidoEm)
                .Select(l => new LinhaDeCredenciado(l.JogadorId, NomeBonito.ComApelido(l.Nome, l.Apelido), l.FotoPerfil, l.PedidoEm, l.Motivo))
                .ToList();
            vm.Credenciados = linhas.Where(l => l.Situacao == SituacaoDoCredenciado.Aprovado)
                .OrderBy(l => l.Nome)
                .Select(l => new LinhaDeCredenciado(l.JogadorId, NomeBonito.ComApelido(l.Nome, l.Apelido), l.FotoPerfil, l.DecididoEm ?? l.PedidoEm, null))
                .ToList();

            vm.Avaliadores = (await _context.AvaliadoresDosCredenciados
                    .Where(a => a.GrupoId == grupo.Id)
                    .Select(a => new { a.JogadorId, a.Jogador.Nome, a.Jogador.Apelido, a.Jogador.FotoPerfil, a.NomeadoEm })
                    .ToListAsync())
                .OrderBy(a => a.Nome)
                .Select(a => new LinhaDeCredenciado(a.JogadorId, NomeBonito.ComApelido(a.Nome, a.Apelido), a.FotoPerfil, a.NomeadoEm, null))
                .ToList();
        }

        return View(vm);
    }

    // ── O jogador pede ────────────────────────────────────────────────────────────────────

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Pedir(int grupoId)
    {
        var meuId = MeuId();
        if (meuId == null) return Forbid();

        var grupo = await _context.GruposDeCredenciados.FindAsync(grupoId);
        if (grupo == null || !grupo.Ativo)
        {
            TempData["Erro"] = "Este credenciamento não está aceitando pedidos.";
            return RedirectToAction("Perfil", "Auth");
        }

        var linha = await _context.Credenciados
            .FirstOrDefaultAsync(c => c.GrupoId == grupoId && c.JogadorId == meuId);

        var problema = Credenciamento.ProblemaParaPedir(linha?.Situacao);
        if (problema != null)
        {
            TempData["Erro"] = problema;
            return RedirectToAction("Perfil", "Auth");
        }

        if (linha == null)
        {
            linha = new Credenciado { GrupoId = grupoId, JogadorId = meuId.Value };
            _context.Credenciados.Add(linha);
        }
        linha.Situacao = SituacaoDoCredenciado.Pendente;
        linha.PedidoEm = DateTime.Now;
        linha.DecididoPorId = null;
        linha.DecididoEm = null;
        linha.Motivo = null;

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Clique duplo: o índice único (GrupoId, JogadorId) recusou a segunda linha. O
            // primeiro pedido entrou, que é o que a pessoa queria.
            TempData["Sucesso"] = "Pedido enviado ao avaliador.";
            return RedirectToAction("Perfil", "Auth");
        }

        var quem = await _context.Jogadores.Where(j => j.Id == meuId).Select(j => new { j.Nome, j.Apelido }).FirstAsync();
        var avaliadores = await _context.AvaliadoresDosCredenciados
            .Where(a => a.GrupoId == grupoId).Select(a => a.JogadorId).ToListAsync();
        var url = Url.Action(nameof(Painel), new { grupoId });
        foreach (var avaliadorId in avaliadores)
        {
            await _push.EnviarParaJogadorAsync(avaliadorId, "Pedido de credenciamento",
                $"{NomeBonito.ComApelido(quem.Nome, quem.Apelido)} pediu para entrar em {grupo.Nome}.", url);
        }

        TempData["Sucesso"] = "Pedido enviado ao avaliador. Você recebe um aviso quando ele decidir.";
        return RedirectToAction("Perfil", "Auth");
    }

    // ── O avaliador decide ────────────────────────────────────────────────────────────────

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Aceitar(int grupoId, int jogadorId)
    {
        var meuId = MeuId();
        if (meuId == null || !await Credenciamento.EhAvaliadorAsync(_context, meuId.Value, grupoId)) return Forbid();

        var linha = await _context.Credenciados
            .FirstOrDefaultAsync(c => c.GrupoId == grupoId && c.JogadorId == jogadorId);
        if (linha?.Situacao != SituacaoDoCredenciado.Pendente)
        {
            TempData["Erro"] = "Esse pedido não está mais esperando decisão.";
            return RedirectToAction(nameof(Painel), new { grupoId });
        }

        Decidir(linha, SituacaoDoCredenciado.Aprovado, meuId.Value, null);
        await _context.SaveChangesAsync();
        await AvisarJogadorAsync(linha, aprovado: true);

        TempData["Sucesso"] = "Credenciamento aprovado.";
        return RedirectToAction(nameof(Painel), new { grupoId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Recusar(int grupoId, int jogadorId, string? motivo)
    {
        var meuId = MeuId();
        if (meuId == null || !await Credenciamento.EhAvaliadorAsync(_context, meuId.Value, grupoId)) return Forbid();

        var linha = await _context.Credenciados
            .FirstOrDefaultAsync(c => c.GrupoId == grupoId && c.JogadorId == jogadorId);
        if (linha?.Situacao != SituacaoDoCredenciado.Pendente)
        {
            TempData["Erro"] = "Esse pedido não está mais esperando decisão.";
            return RedirectToAction(nameof(Painel), new { grupoId });
        }

        Decidir(linha, SituacaoDoCredenciado.Recusado, meuId.Value, motivo);
        await _context.SaveChangesAsync();
        await AvisarJogadorAsync(linha, aprovado: false);

        TempData["Sucesso"] = "Pedido recusado.";
        return RedirectToAction(nameof(Painel), new { grupoId });
    }

    // Adicionar direto, sem pedido (decisão 3: "os 2 caminhos"). Quem foi recusado ou
    // removido antes volta pela mesma linha — o índice único não deixa nascer outra.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Adicionar(int grupoId, int jogadorId)
    {
        var meuId = MeuId();
        if (meuId == null || !await Credenciamento.EhAvaliadorAsync(_context, meuId.Value, grupoId)) return Forbid();

        if (!await _context.Jogadores.AnyAsync(j => j.Id == jogadorId))
        {
            TempData["Erro"] = "Jogador não encontrado.";
            return RedirectToAction(nameof(Painel), new { grupoId });
        }

        var linha = await _context.Credenciados
            .FirstOrDefaultAsync(c => c.GrupoId == grupoId && c.JogadorId == jogadorId);
        if (linha?.Situacao == SituacaoDoCredenciado.Aprovado)
        {
            TempData["Erro"] = "Esse jogador já é credenciado.";
            return RedirectToAction(nameof(Painel), new { grupoId });
        }

        if (linha == null)
        {
            linha = new Credenciado { GrupoId = grupoId, JogadorId = jogadorId, PedidoEm = DateTime.Now };
            _context.Credenciados.Add(linha);
        }
        Decidir(linha, SituacaoDoCredenciado.Aprovado, meuId.Value, null);
        await _context.SaveChangesAsync();
        await AvisarJogadorAsync(linha, aprovado: true);

        TempData["Sucesso"] = "Jogador credenciado.";
        return RedirectToAction(nameof(Painel), new { grupoId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Remover(int grupoId, int jogadorId, string? motivo)
    {
        var meuId = MeuId();
        if (meuId == null || !await Credenciamento.EhAvaliadorAsync(_context, meuId.Value, grupoId)) return Forbid();

        var linha = await _context.Credenciados
            .FirstOrDefaultAsync(c => c.GrupoId == grupoId && c.JogadorId == jogadorId);
        if (linha?.Situacao != SituacaoDoCredenciado.Aprovado)
        {
            TempData["Erro"] = "Esse jogador não é credenciado.";
            return RedirectToAction(nameof(Painel), new { grupoId });
        }

        // Inscrição já feita continua valendo (CREDENCIADOS.md): a checagem é só na hora de
        // inscrever. Por isso aqui não se mexe em dupla nenhuma.
        Decidir(linha, SituacaoDoCredenciado.Removido, meuId.Value, motivo);
        await _context.SaveChangesAsync();

        TempData["Sucesso"] = "Credenciamento removido.";
        return RedirectToAction(nameof(Painel), new { grupoId });
    }

    // ── Grupos e avaliadores: só o admin ──────────────────────────────────────────────────

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CriarGrupo(string nome, int? categoriaPadraoId)
    {
        var meuId = MeuId();
        if (meuId == null || !await SouAdminAsync(meuId.Value)) return Forbid();

        if (string.IsNullOrWhiteSpace(nome))
        {
            TempData["Erro"] = "Dê um nome ao grupo.";
            return RedirectToAction(nameof(Painel));
        }

        var grupo = new GrupoDeCredenciados { Nome = nome.Trim(), CategoriaPadraoId = categoriaPadraoId };
        _context.GruposDeCredenciados.Add(grupo);
        await _context.SaveChangesAsync();

        TempData["Sucesso"] = $"Grupo \"{grupo.Nome}\" criado. Agora nomeie os avaliadores.";
        return RedirectToAction(nameof(Painel), new { grupoId = grupo.Id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> NomearAvaliador(int grupoId, int jogadorId)
    {
        var meuId = MeuId();
        if (meuId == null || !await SouAdminAsync(meuId.Value)) return Forbid();

        if (!await _context.GruposDeCredenciados.AnyAsync(g => g.Id == grupoId)
            || !await _context.Jogadores.AnyAsync(j => j.Id == jogadorId))
            return NotFound();

        if (await _context.AvaliadoresDosCredenciados.AnyAsync(a => a.GrupoId == grupoId && a.JogadorId == jogadorId))
        {
            TempData["Erro"] = "Essa pessoa já avalia este grupo.";
            return RedirectToAction(nameof(Painel), new { grupoId });
        }

        _context.AvaliadoresDosCredenciados.Add(new AvaliadorDosCredenciados
        {
            GrupoId = grupoId, JogadorId = jogadorId, NomeadoPorId = meuId, NomeadoEm = DateTime.Now,
        });
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Clique duplo: a chave composta já segurou. Quem queria nomear, nomeou.
        }

        TempData["Sucesso"] = "Avaliador nomeado.";
        return RedirectToAction(nameof(Painel), new { grupoId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TirarAvaliador(int grupoId, int jogadorId)
    {
        var meuId = MeuId();
        if (meuId == null || !await SouAdminAsync(meuId.Value)) return Forbid();

        var linha = await _context.AvaliadoresDosCredenciados
            .FirstOrDefaultAsync(a => a.GrupoId == grupoId && a.JogadorId == jogadorId);
        if (linha != null)
        {
            _context.AvaliadoresDosCredenciados.Remove(linha);
            await _context.SaveChangesAsync();
        }

        TempData["Sucesso"] = "Avaliador removido.";
        return RedirectToAction(nameof(Painel), new { grupoId });
    }

    // ── Apoio ─────────────────────────────────────────────────────────────────────────────

    private static void Decidir(Credenciado linha, string situacao, int quem, string? motivo)
    {
        linha.Situacao = situacao;
        linha.DecididoPorId = quem;
        linha.DecididoEm = DateTime.Now;
        linha.Motivo = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim();
    }

    private async Task AvisarJogadorAsync(Credenciado linha, bool aprovado)
    {
        var grupo = await _context.GruposDeCredenciados.AsNoTracking()
            .Where(g => g.Id == linha.GrupoId).Select(g => g.Nome).FirstAsync();
        var corpo = aprovado
            ? $"Você agora faz parte de {grupo}."
            : $"Seu pedido para {grupo} não foi aceito." + (linha.Motivo != null ? $" Motivo: {linha.Motivo}" : "");
        await _push.EnviarParaJogadorAsync(linha.JogadorId,
            aprovado ? "Credenciamento aprovado" : "Credenciamento recusado", corpo, Url.Action("Perfil", "Auth"));
    }

    private int? MeuId()
    {
        var valor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(valor, out var id) ? id : null;
    }

    private async Task<bool> SouAdminAsync(int jogadorId) =>
        PoderesNoSistema.PodeEditarTudo(await _context.Jogadores.AsNoTracking().FirstOrDefaultAsync(j => j.Id == jogadorId));
}
