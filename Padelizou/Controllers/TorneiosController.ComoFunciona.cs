using Microsoft.AspNetCore.Mvc;

namespace Padelizou.Controllers
{
    public partial class TorneiosController
    {
        // O passo a passo de um torneio. Pública e sem dado nenhum: quem ainda não tem conta é
        // justamente quem mais precisa dela.
        [HttpGet]
        public IActionResult ComoFunciona() => View();
    }
}
