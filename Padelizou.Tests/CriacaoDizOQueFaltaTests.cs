using Xunit;

namespace Padelizou.Tests;

// 🗣️ Felipe, 03/12/2026, com o print do WhatsApp do Lucas (NATA): *"configuro tudo, quando eu
// clico pra criar, nada acontece"* — era a Data de Início em branco. O navegador barrava o envio
// com o balão nativo lá em cima, longe do botão (e no Safari do iPhone, sem balão nenhum): pra
// quem clicou, "o botão fica inútil". O clique em Publicar agora diz, AO LADO DO BOTÃO, o que
// falta, marca o campo e rola até ele.
public class CriacaoDizOQueFaltaTests
{
    private static string Tela()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, ".github", "workflows"))) dir = dir.Parent;
        return TestInfra.SemComentarios(File.ReadAllText(Path.Combine(
            dir?.FullName ?? throw new DirectoryNotFoundException(), "Padelizou", "Views", "Torneios", "Create.cshtml")));
    }

    [Fact]
    public void Tem_o_aviso_do_que_falta_junto_do_botao_e_o_clique_confere_antes_de_enviar()
    {
        var t = Tela();
        int botao = t.IndexOf("id=\"pdzPublicar\"", StringComparison.Ordinal);
        int aviso = t.IndexOf("id=\"pdzFaltaPreencher\"", StringComparison.Ordinal);
        Assert.True(aviso > 0 && Math.Abs(aviso - botao) < 1500, "o aviso precisa morar junto do botão");
        Assert.Contains("botao.addEventListener('click'", t);
        Assert.Contains("form.checkValidity()", t);
    }
}
