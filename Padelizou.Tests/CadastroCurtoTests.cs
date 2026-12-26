using System.Text.RegularExpressions;

namespace Padelizou.Tests;

// 🗣️ Felipe, 26/12/2026: "Pode fazer" — o cadastro mostra só o que é preciso pra criar a conta; o
// resto fica recolhido em "Completar depois".
public class CadastroCurtoTests
{
    private static (string Fora, string Dentro, string Tag) Partes()
    {
        var view = CssDoSite.SemComentarioDeView(CssDoSite.View("Auth", "Cadastro.cshtml"));
        var m = Regex.Match(view, @"(<details[^>]*id=""completarDepois""[^>]*>)(.*?)</details>", RegexOptions.Singleline);
        Assert.True(m.Success, "o cadastro não tem a parte recolhida");
        return (view.Remove(m.Index, m.Length), m.Groups[2].Value, m.Groups[1].Value);
    }

    [Theory]
    [InlineData("name=\"apelido\"")]
    [InlineData("name=\"cep\"")]
    [InlineData("name=\"enderecoPublico\"")]
    [InlineData("name=\"foto\"")]
    [InlineData("name=\"timeId\"")]
    [InlineData("name=\"nomeTime\"")]
    [InlineData("_PreferenciasFields")]
    public void Opcional_fica_recolhido(string campo)
    {
        var (fora, dentro, _) = Partes();
        Assert.Contains(campo, dentro);
        Assert.DoesNotContain(campo, fora);
    }

    [Theory]
    [InlineData("nome")]
    [InlineData("cpf")]
    [InlineData("sexo")]
    [InlineData("login")]
    [InlineData("email")]
    [InlineData("celular")]
    [InlineData("senha")]
    [InlineData("isProfessor")]
    public void O_que_cria_a_conta_continua_a_vista(string campo)
    {
        var (fora, dentro, _) = Partes();
        Assert.Contains($"name=\"{campo}\"", fora);
        Assert.DoesNotContain($"name=\"{campo}\"", dentro);
    }

    // Campo obrigatório dentro do recolhido trava o envio sem o navegador conseguir mostrar onde.
    [Fact]
    public void Nada_recolhido_e_obrigatorio() =>
        Assert.DoesNotMatch(@"<(input|select|textarea)[^>]*\srequired", Partes().Dentro);

    // Recusado por outro motivo, o que a pessoa já tinha escrito ali não pode sumir da vista.
    [Fact]
    public void Volta_aberto_quando_ja_tinha_algo_escrito() =>
        Assert.Matches(@"open=""@.*FormApelido.*FormCep", Partes().Tag.Replace("\n", " "));

    // O apelido saiu de baixo do nome: a recusa não pode mandar procurar "logo abaixo".
    [Fact]
    public void Recusa_do_nome_nao_aponta_pro_lugar_antigo_do_apelido() =>
        Assert.DoesNotContain("logo abaixo", Padelizou.Services.NomeDePessoa.Problema("Zeca", "O nome"));

    // 🗣️ Felipe, 26/12/2026: "trazer o WhatsApp pra baixo do celular". Continua desligado por padrão e
    // aparece uma vez só: repetido em "Completar depois", o desmarcado de lá confundiria.
    [Fact]
    public void WhatsApp_fica_logo_abaixo_do_celular_e_desligado()
    {
        var (fora, _, _) = Partes();
        int celular = fora.IndexOf("name=\"celular\""), zap = fora.IndexOf("name=\"notificarWhatsApp\""), senha = fora.IndexOf("name=\"senha\"");
        Assert.True(celular > 0 && celular < zap && zap < senha);
        Assert.Matches(@"<input[^>]*name=""notificarWhatsApp""[^>]*checked=""@\(ViewBag\.FormNotificarWhatsApp as bool\? == true\)""", fora);
        Assert.Contains("ViewData[\"WhatsAppNaTela\"] = true", fora + Partes().Dentro);
        Assert.Matches(@"(?s)WhatsAppNaTela.*name=""notificarWhatsApp""",
            CssDoSite.SemComentarioDeView(CssDoSite.View("Auth", "_PreferenciasFields.cshtml")));
    }
}
