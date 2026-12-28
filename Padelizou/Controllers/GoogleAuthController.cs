using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Padelizou.Services;
using System.Security.Claims;
using System.Security.Cryptography;

namespace padelizou.Controllers
{
    [Authorize]
    public class GoogleAuthController : Controller
    {
        // A volta do Google só vale pra quem saiu daqui: a ida leva uma marca sorteada, guardada
        // neste navegador, e a volta tem que trazer a mesma — uma vez só.
        private const string MarcaDaIda = "GoogleAgendaIda";

        private readonly IGoogleCalendarService _googleCalendarService;

        public GoogleAuthController(IGoogleCalendarService googleCalendarService)
        {
            _googleCalendarService = googleCalendarService;
        }

        [HttpGet]
        public IActionResult Conectar()
        {
            var marca = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            TempData[MarcaDaIda] = marca;
            return Redirect(_googleCalendarService.GetAuthorizationUrl(marca));
        }

        [HttpGet]
        public async Task<IActionResult> Callback(string? code, string? state, string? error)
        {
            var professorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var marca = TempData[MarcaDaIda] as string;
            TempData.Remove(MarcaDaIda);

            if (error != null || string.IsNullOrEmpty(code) || marca == null || state != marca)
            {
                TempData["Erro"] = "Não foi possível conectar sua Google Agenda. Tente novamente.";
                return RedirectToAction("MinhaAgenda", "Aulas");
            }

            await _googleCalendarService.ExchangeCodeAsync(professorId, code);

            TempData["Sucesso"] = "Google Agenda conectada com sucesso!";
            return RedirectToAction("MinhaAgenda", "Aulas");
        }
    }
}
