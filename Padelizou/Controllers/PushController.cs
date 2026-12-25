using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Padelizou.Models;
using Padelizou.Services;

namespace Padelizou.Controllers;

public record SubscriptionDto(string Endpoint, string P256dh, string Auth);

[Authorize]
[Route("Push")]
public class PushController : Controller
{
    private readonly DbPadelContext _context;
    private readonly VapidSettings _vapidSettings;

    public PushController(DbPadelContext context, IOptions<VapidSettings> vapidOptions)
    {
        _context = context;
        _vapidSettings = vapidOptions.Value;
    }

    [HttpGet("PublicKey")]
    public IActionResult PublicKey() => Ok(new { publicKey = _vapidSettings.PublicKey });

    // O endereço vem do serviço de aviso do NAVEGADOR, sempre https e com nome na internet — e é
    // pra lá que o servidor manda cada aviso. Sem lista de quais servem: cada navegador tem o seu.
    private static bool EhEnderecoDeAviso(string? endpoint) =>
        Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.HostNameType == UriHostNameType.Dns
        && uri.Host.Contains('.');

    [HttpPost("Subscribe")]
    public async Task<IActionResult> Subscribe([FromBody] SubscriptionDto dto)
    {
        if (!EhEnderecoDeAviso(dto.Endpoint)) return BadRequest();

        var jogadorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        var existente = await _context.PushSubscriptionsJogador
            .FirstOrDefaultAsync(s => s.Endpoint == dto.Endpoint);

        if (existente != null)
        {
            existente.JogadorId = jogadorId;
            existente.P256dh = dto.P256dh;
            existente.Auth = dto.Auth;
        }
        else
        {
            _context.PushSubscriptionsJogador.Add(new PushSubscriptionJogador
            {
                JogadorId = jogadorId,
                Endpoint = dto.Endpoint,
                P256dh = dto.P256dh,
                Auth = dto.Auth,
            });
        }

        await _context.SaveChangesAsync();
        return Ok();
    }

    [HttpPost("Unsubscribe")]
    public async Task<IActionResult> Unsubscribe([FromBody] SubscriptionDto dto)
    {
        var jogadorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var subscription = await _context.PushSubscriptionsJogador
            .FirstOrDefaultAsync(s => s.Endpoint == dto.Endpoint && s.JogadorId == jogadorId);

        if (subscription != null)
        {
            _context.PushSubscriptionsJogador.Remove(subscription);
            await _context.SaveChangesAsync();
        }

        return Ok();
    }
}
