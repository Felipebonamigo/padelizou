using Microsoft.EntityFrameworkCore;
using padelizou.Models;
using Padelizou.Models;

namespace Padelizou.Services;

// Manda pra Google Agenda as aulas que ficaram sem evento.
public static class SincronizacaoComOGoogle
{
    // Só aula futura e confirmada: encher a agenda do professor de eventos de três meses atrás
    // não ajuda ninguém, e cada um deles mandaria convite pro aluno.
    public static IQueryable<Aula> ForaDoGoogle(DbPadelContext context, DateTime agora) =>
        context.Aulas.Where(a => a.Status == PoliticaAula.Confirmada
                              && a.DataHora >= agora
                              && a.GoogleEventId == null);

    public static async Task<(int Enviadas, int Falharam)> EnviarAsync(DbPadelContext context,
        IGoogleCalendarService google, ILogger logger, IQueryable<Aula> quais, CancellationToken ct = default)
    {
        var pendentes = await quais
            .Include(a => a.Aluno)
            .Include(a => a.LocalAula)
            .OrderBy(a => a.DataHora)
            .ToListAsync(ct);

        var enviadas = 0;
        var falharam = 0;

        // Um evento por AULA, com todos os nomes — igual ao que nasce ao marcar a turma.
        foreach (var linhas in pendentes
            .GroupBy(a => (a.TurmaId, a.DataHora, Sozinha: a.TurmaId == null ? a.Id : 0)).Select(g => g.ToList()))
        {
            var aula = linhas[0];
            try
            {
                // O colega pode já estar lá: quem desmarcou uma semana tem a série um passo atrás.
                var daTurma = aula.TurmaId == null ? null : await context.Aulas
                    .Where(a => a.TurmaId == aula.TurmaId && a.DataHora == aula.DataHora
                             && a.Status == PoliticaAula.Confirmada && a.GoogleEventId != null)
                    .Select(a => a.GoogleEventId)
                    .FirstOrDefaultAsync(ct);

                var eventoId = daTurma ?? await google.CriarEventoAsync(AgendaDeTurma.ParaOGoogle(linhas));
                if (eventoId != null)
                {
                    foreach (var linha in linhas) linha.GoogleEventId = eventoId;
                    enviadas++;
                }
                else
                {
                    falharam++;
                }
            }
            catch (Exception ex)
            {
                falharam++;
                logger.LogWarning(ex, "Falha ao sincronizar a aula {AulaId} com a Google Agenda", aula.Id);
            }
        }

        if (enviadas > 0) await context.SaveChangesAsync(ct);

        return (enviadas, falharam);
    }

    // A semana nova que o renovador cria vai sozinha, quando a série já está lá. A que nunca esteve
    // continua fora: mandar por conta própria seria convidar aluno pra evento que ninguém pediu.
    // Devolve quantas foram.
    public static async Task<int> CompletarSeriesAsync(DbPadelContext context, IGoogleCalendarService google,
        ILogger logger, DateTime agora, CancellationToken ct = default) =>
        (await EnviarAsync(context, google, logger,
            SeriesQueJaEstaoLa(context, agora), ct)).Enviadas;

    public static IQueryable<Aula> SeriesQueJaEstaoLa(DbPadelContext context, DateTime agora) =>
        ForaDoGoogle(context, agora).Where(a => a.RecorrenciaId != null
            && context.Aulas.Any(o => o.RecorrenciaId == a.RecorrenciaId && o.GoogleEventId != null));
}
