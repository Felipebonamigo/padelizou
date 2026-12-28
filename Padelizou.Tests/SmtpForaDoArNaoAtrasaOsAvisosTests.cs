using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Padelizou.Models;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// O PROVEDOR DE E-MAIL FORA DO AR NÃO PODE SEGURAR O CELULAR DE NINGUÉM.
//
// 25/12/2026. A fila de avisos entrega UM por vez, e em cada um o e-mail saía ANTES do push. O
// MailKit espera 2 minutos por um servidor mudo: com o SMTP fora do ar num sábado de torneio,
// "seu jogo é o próximo" de cem pessoas levaria mais de três horas pra chegar, sem erro nenhum.
public class SmtpForaDoArNaoAtrasaOsAvisosTests
{
    [Fact]
    public async Task Servidor_de_email_mudo_nao_prende_quem_chamou()
    {
        // Aceita a conexão e nunca responde: é o que um provedor travado faz.
        using var mudo = new TcpListener(IPAddress.Loopback, 0);
        mudo.Start();

        var servico = new EmailService(
            Options.Create(new EmailSettings
            {
                SmtpHost = "127.0.0.1", SmtpPort = ((IPEndPoint)mudo.LocalEndpoint).Port,
                RemetenteEmail = "nao-responda@exemplo.com", RemetenteNome = "Padelizou", RemetenteSenhaApp = "x",
                TempoLimiteSegundos = 1,
            }),
            new VolumeDoEmail(), PorteiroDeTeste.Saida(), NullLogger<EmailService>.Instance);

        await servico.EnviarAsync("fulano@exemplo.com", "Fulano", "Seu jogo é o próximo", "<p>oi</p>")
            .WaitAsync(TimeSpan.FromSeconds(6));
    }

    [Fact]
    public async Task O_push_sai_antes_do_email()
    {
        using var ctx = TestInfra.NovoContexto();
        ctx.Jogadores.Add(new Jogador
        {
            Id = 7, Nome = "Fulano", Cpf = "77788899907", Login = "fulano7",
            Email = "fulano7@exemplo.com", NotificarEmail = true,
        });
        // Endereço que o envio recusa na hora, sem rede: a tentativa fica no log.
        ctx.Set<PushSubscriptionJogador>().Add(new PushSubscriptionJogador
            { JogadorId = 7, Endpoint = "sem-endereco", P256dh = "x", Auth = "x" });
        await ctx.SaveChangesAsync();

        var log = new LogQueGuarda();
        bool? pushJaTinhaSaido = null;
        var email = Substitute.For<IEmailService>();
        email.WhenForAnyArgs(e => e.EnviarAsync(default!, default!, default!, default!))
            .Do(_ => pushJaTinhaSaido = log.Linhas.Any(l => l.Contains("push")));

        var servico = new PushNotificationService(ctx,
            Options.Create(new VapidSettings
            {
                Subject = "mailto:teste@padelizou.com.br", PublicKey = "publica", PrivateKey = "privada",
            }),
            Substitute.For<IWhatsAppService>(), new FilaDeWhatsApp(NullLogger<FilaDeWhatsApp>.Instance),
            new FilaDeAvisos(NullLogger<FilaDeAvisos>.Instance), email,
            Options.Create(new SiteSettings { Url = "https://padelizou.com.br" }),
            PorteiroDeTeste.Saida(), new SilencioDeAvisos(), log);

        await servico.EntregarAgoraAsync(new AvisoPendente(7, "Seu jogo é o próximo", "Quadra 2", "/x", AlcanceDoAviso.SoApp));

        Assert.True(pushJaTinhaSaido);
    }

    private sealed class LogQueGuarda : ILogger<PushNotificationService>
    {
        public List<string> Linhas { get; } = new();
        public IDisposable? BeginScope<TState>(TState estado) where TState : notnull => null;
        public bool IsEnabled(LogLevel nivel) => true;
        public void Log<TState>(LogLevel nivel, EventId id, TState estado, Exception? erro,
            Func<TState, Exception?, string> formatar) => Linhas.Add(formatar(estado, erro));
    }
}
