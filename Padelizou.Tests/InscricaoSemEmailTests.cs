using System.Text.RegularExpressions;
using Xunit;

namespace Padelizou.Tests;

// 🗣️ Felipe, 03/12/2026, depois do aviso de "e-mail perto do teto do dia": *"remove os emails de
// inscrição, deixa só de recusa de inscrição"*. Os avisos de inscrição continuam no app (e no
// WhatsApp, onde já iam); só o e-mail sai. A recusa ("Fulano disse que não vai jogar") fica com
// e-mail: é a única que pede ação de quem inscreveu e não pode passar batido.
public class InscricaoSemEmailTests
{
    private static string Raiz()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, ".github", "workflows"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException();
    }

    // As chamadas de aviso de um arquivo, cada uma com o texto inteiro até fechar o parêntese.
    private static List<string> Chamadas(string relativo)
    {
        var src = TestInfra.SemComentarios(File.ReadAllText(Path.Combine(Raiz(), relativo)));
        var saida = new List<string>();
        foreach (Match m in Regex.Matches(src, @"\b(EnviarParaJogadorAsync|EnviarParaJogadoresAsync|AvisarAsync)\("))
        {
            if (src.Substring(Math.Max(0, m.Index - 40), Math.Min(40, m.Index)).Contains("Task")) continue;
            int i = m.Index + m.Length, d = 1;
            while (d > 0 && i < src.Length) { d += src[i] == '(' ? 1 : src[i] == ')' ? -1 : 0; i++; }
            saida.Add(src[m.Index..i]);
        }
        return saida;
    }

    private static bool SemEmail(string chamada) => chamada.Contains("SemEmail");

    [Theory]
    [InlineData("Padelizou/Controllers/DuplasController.cs")]
    [InlineData("Padelizou/Controllers/TorneiosController.NaoPagos.cs")]
    [InlineData("Padelizou/Services/LembreteInscricaoNaoPagaBackgroundService.cs")]
    [InlineData("Padelizou/Services/PerguntaSobreNaoPagosBackgroundService.cs")]
    public void Todo_aviso_do_arquivo_de_inscricao_vai_sem_email(string arquivo)
    {
        var comEmail = Chamadas(arquivo).Where(c => !SemEmail(c)).ToList();
        Assert.True(comEmail.Count == 0, $"{arquivo}: ainda manda e-mail em\n{string.Join("\n", comEmail.Select(c => c[..Math.Min(120, c.Length)]))}");
    }

    [Fact]
    public void Nas_inscricoes_so_o_cancelamento_do_torneio_continua_com_email()
    {
        var comEmail = Chamadas("Padelizou/Controllers/TorneiosController.Inscricoes.cs")
            .Where(c => !SemEmail(c) && !c.StartsWith("EnviarParaJogadorAsync(jogadorId, titulo, corpo, url, alcance)", StringComparison.Ordinal))
            .ToList();
        Assert.Single(comEmail);
        Assert.Contains("Torneio cancelado", comEmail[0]);
    }

    [Theory]
    [InlineData("Padelizou/Services/PagamentoInscricaoService.cs", "Inscrição cancelada")]
    [InlineData("Padelizou/Services/PagamentoInscricaoService.cs", "Abriu vaga")]
    [InlineData("Padelizou/Services/PagamentoInscricaoService.cs", "Você entrou na lista de espera")]
    [InlineData("Padelizou/Controllers/TorneiosController.Chaves.cs", "A inscrição saiu do torneio")]
    public void Os_avisos_de_inscricao_dos_outros_arquivos_vao_sem_email(string arquivo, string trecho)
    {
        var chamada = Assert.Single(Chamadas(arquivo), c => c.Contains(trecho));
        Assert.True(SemEmail(chamada), $"{trecho} ainda manda e-mail");
    }

    [Fact]
    public void A_recusa_de_inscricao_continua_com_email()
    {
        var chamadas = Chamadas("Padelizou/Controllers/TorneiosController.RecusaDaInscricao.cs");
        Assert.NotEmpty(chamadas);
        Assert.All(chamadas, c => Assert.False(SemEmail(c)));
    }
}
