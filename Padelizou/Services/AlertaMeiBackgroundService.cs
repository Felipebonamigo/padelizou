using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Padelizou.Models;

namespace Padelizou.Services;

// Vigia o faturamento anual da plataforma (soma das comissões confirmadas) contra o teto
// do MEI. Ao cruzar 70% e 90%, manda UM aviso pros administradores raiz — o registro em
// AlertaSistema garante que cada aviso sai uma vez só por ano.
public class AlertaMeiBackgroundService : BackgroundService
{
    private static readonly TimeSpan IntervaloTick = TimeSpan.FromHours(6);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AlertaMeiBackgroundService> _logger;

    public AlertaMeiBackgroundService(IServiceScopeFactory scopeFactory, IConfiguration configuration,
        ILogger<AlertaMeiBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(IntervaloTick);

        while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
        {
            await VerificarAsync(stoppingToken);
        }
    }

    private async Task VerificarAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<DbPadelContext>();
            var push = scope.ServiceProvider.GetRequiredService<IPushNotificationService>();
            var teto = _configuration.GetValue<decimal?>("Mei:TetoAnual") ?? 81000m;

            var avisados = await AvisarAsync(context, push, teto, DateTime.Now, stoppingToken);
            if (avisados > 0) _logger.LogInformation("Alerta de teto do MEI enviado pra {Qtd} admin(s).", avisados);
        }
        catch (Exception ex)
        {
            // Falhar aqui não pode derrubar o host — na próxima tick tenta de novo.
            _logger.LogError(ex, "Falha ao verificar o alerta de teto do MEI.");
        }
    }

    // Devolve quantos admins foram avisados; zero é o normal.
    public static async Task<int> AvisarAsync(DbPadelContext context, IPushNotificationService push,
        decimal teto, DateTime agora, CancellationToken stoppingToken = default)
    {
        var ano = agora.Year;
        var inicioAno = new DateTime(ano, 1, 1);

        var comissaoAno = await context.Pagamentos
            .Where(p => p.Status == "Confirmado" && p.ConfirmadoEm >= inicioAno)
            .SumAsync(p => (decimal?)p.Comissao, stoppingToken) ?? 0;

        var percentual = teto > 0 ? comissaoAno / teto * 100 : 0;

        // Do maior pro menor: se já passou de 90%, o aviso de 90 é o que importa.
        var (tipo, limite) = percentual >= 90 ? ("MEI90", 90) : percentual >= 70 ? ("MEI70", 70) : (null, 0);
        if (tipo == null) return 0;

        var jaAvisou = await context.AlertasSistema
            .AnyAsync(a => a.Tipo == tipo && a.Ano == ano, stoppingToken);
        if (jaAvisou) return 0;

        var admins = await context.Jogadores
            .Where(j => j.IsAdminRaiz)
            .ToListAsync(stoppingToken);

        // Pela fila de avisos, e não por e-mail direto: o alerta sai UMA vez por ano, e o e-mail falha
        // calado (cota do dia, provedor fora do ar). A caixa de avisos guarda; e-mail e push vão atrás.
        var ptBr = CultureInfo.GetCultureInfo("pt-BR");
        var corpo = $"O faturamento da plataforma em {ano} chegou a {comissaoAno.ToString("C", ptBr)} — {percentual:F0}% do teto anual do MEI ({teto.ToString("C", ptBr)}). "
            + (limite >= 90
                ? "Acima de 90%: hora de planejar a migração de MEI pra ME antes de estourar o limite."
                : "Acima de 70% — vale acompanhar de perto o ritmo dos próximos meses.");

        foreach (var admin in admins)
        {
            await push.EnviarParaJogadorAsync(admin.Id, $"Faturamento chegou a {limite}% do teto do MEI", corpo,
                "https://admin.padelizou.com.br/Admin/Metricas", AlcanceDoAviso.SoApp);
        }

        context.AlertasSistema.Add(new AlertaSistema { Tipo = tipo, Ano = ano });
        await context.SaveChangesAsync(stoppingToken);
        return admins.Count;
    }
}
