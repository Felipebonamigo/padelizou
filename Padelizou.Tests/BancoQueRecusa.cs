using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using padelizou.Models;
using Padelizou.Models;

namespace Padelizou.Tests;

// O banco em memória não recusa nada: índice único e chave estrangeira só existem no Postgres.
// Isto faz o papel dele nos testes de corrida e de "um registro torto": quando a gravação tem o
// que `quando` procura, roda `antes` (é o rival gravando primeiro) e recusa como o Npgsql recusa.
public sealed class BancoQueRecusa(Func<DbContext, bool> quando, Func<Task>? antes = null, int vezes = int.MaxValue)
    : SaveChangesInterceptor
{
    public bool Ligado { get; set; } = true;
    public int Recusas { get; private set; }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData dados, InterceptionResult<int> resultado, CancellationToken ct = default)
    {
        if (!Ligado || Recusas >= vezes || !quando(dados.Context!)) return resultado;

        Recusas++;
        if (antes != null) await antes();
        throw new DbUpdateException("An error occurred while saving the entity changes.",
            new Exception("23505: duplicate key value violates unique constraint"));
    }

    // Dois contextos com o mesmo nome enxergam o mesmo banco: são as duas requisições.
    public static DbPadelContext Contexto(string banco, IInterceptor? interceptor = null)
    {
        var opcoes = new DbContextOptionsBuilder<DbPadelContext>().UseInMemoryDatabase(banco);
        if (interceptor != null) opcoes.AddInterceptors(interceptor);
        return new DbPadelContext(opcoes.Options);
    }
}
