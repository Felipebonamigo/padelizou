using System.Collections.Concurrent;
using Microsoft.Extensions.Logging.Abstractions;

namespace Padelizou.Services;

// Os serviços de fundo pegam a própria exceção e escrevem LogError, que só ia pro log do servidor. Este
// provedor escuta esses LogError e leva a exceção pro /Admin/Erros, com o aviso de sempre — num ponto só,
// em vez de repetir a chamada nos 24 serviços (e esquecê-la no próximo).
public sealed class ErroDosServicosDeFundo : ILoggerProvider
{
    // A varredura da chave passa a cada 3 minutos: quebrada, seriam 480 linhas iguais por dia.
    private static readonly TimeSpan Silencio = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _escopos;
    private readonly ConcurrentDictionary<(string, Type), DateTime> _registrados = new();

    public ErroDosServicosDeFundo(IServiceScopeFactory escopos) => _escopos = escopos;

    public Task UltimoRegistro { get; private set; } = Task.CompletedTask;

    public ILogger CreateLogger(string categoria) => categoria.EndsWith("BackgroundService", StringComparison.Ordinal)
        ? new Ouvinte(this, categoria[(categoria.LastIndexOf('.') + 1)..])
        : NullLogger.Instance;

    public void Dispose() { }

    private void Anotar(string servico, Exception ex)
    {
        var agora = DateTime.Now;
        var chave = (servico, ex.GetType());
        if (_registrados.TryGetValue(chave, out var ultimo) && agora - ultimo < Silencio) return;
        _registrados[chave] = agora;

        UltimoRegistro = Task.Run(async () =>
        {
            try
            {
                using var escopo = _escopos.CreateScope();
                await escopo.ServiceProvider.GetRequiredService<RegistroDeErros>()
                    .RegistrarAsync(ex, servico, "FUNDO", jogadorId: null);
            }
            catch
            {
                // Banco fora do ar: o erro original já está no log do servidor, e a próxima passada tenta de novo.
                _registrados.TryRemove(chave, out _);
            }
        });
    }

    private sealed class Ouvinte(ErroDosServicosDeFundo dono, string servico) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel nivel) => nivel >= LogLevel.Error;

        public void Log<TState>(LogLevel nivel, EventId id, TState state, Exception? ex,
            Func<TState, Exception?, string> formatar)
        {
            if (IsEnabled(nivel) && ex != null) dono.Anotar(servico, ex);
        }
    }
}
