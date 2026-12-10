using Microsoft.EntityFrameworkCore;
using Padelizou.Models;

namespace Padelizou.Services;

// A régua dos CREDENCIADOS (CREDENCIADOS.md): quem avalia, e quem conta como credenciado.
//
// Mora num lugar só porque é régua de autorização. Os dois buracos de 26/07 nasceram de
// checagem copiada num controller e esquecida no outro; a inscrição (entrega 1c) vai perguntar
// a mesma coisa que o painel pergunta hoje, e tem que ouvir a mesma resposta.
public static class Credenciamento
{
    // Admin avalia em todo grupo (Felipe: "eu tenho o poder do avaliador também").
    public static bool PodeAvaliar(bool ehAdminDoSistema, bool ehAvaliadorDoGrupo) =>
        ehAdminDoSistema || ehAvaliadorDoGrupo;

    public static async Task<bool> EhAvaliadorAsync(DbPadelContext ctx, int jogadorId, int grupoId)
    {
        var admin = await ctx.Jogadores.AsNoTracking().FirstOrDefaultAsync(j => j.Id == jogadorId);
        if (PoderesNoSistema.PodeEditarTudo(admin)) return true;

        return await ctx.AvaliadoresDosCredenciados
            .AnyAsync(a => a.GrupoId == grupoId && a.JogadorId == jogadorId);
    }

    // Só `Aprovado` conta. Pendente ainda não é; recusado e removido já não são.
    public static Task<bool> EstaCredenciadoAsync(DbPadelContext ctx, int jogadorId, int grupoId) =>
        ctx.Credenciados.AnyAsync(c => c.GrupoId == grupoId && c.JogadorId == jogadorId
            && c.Situacao == SituacaoDoCredenciado.Aprovado);

    // Motivo pra não aceitar o pedido, ou null. Recusado e removido podem pedir de novo:
    // a decisão é do avaliador, e um "nunca mais" seria decisão que ninguém tomou.
    public static string? ProblemaParaPedir(string? situacaoAtual) => situacaoAtual switch
    {
        SituacaoDoCredenciado.Pendente => "Seu pedido já está com o avaliador.",
        SituacaoDoCredenciado.Aprovado => "Você já é credenciado.",
        _ => null,
    };

    // O grupo serve pra esse sexo? Casa pelo NOME da categoria do grupo, como o resto do
    // projeto (SexoDoJogador): "2ª Masculina" não serve pra quem marcou feminino. Sexo não
    // informado ou categoria sem sexo no nome → serve; quem decide é o avaliador.
    public static bool ServeParaOSexo(string? nomeDaCategoria, string? sexo)
    {
        var n = (nomeDaCategoria ?? "").ToLowerInvariant();
        bool masc = n.Contains("masculin"), fem = n.Contains("feminin");
        if (sexo == SexoDoJogador.Masculino && fem && !masc) return false;
        if (sexo == SexoDoJogador.Feminino && masc && !fem) return false;
        return true;
    }
}
