using Padelizou.Models;
using Padelizou.Services;

namespace Padelizou.Tests;

// O AVISO "OS CONFRONTOS AINDA PODEM MUDAR" SÓ ONDE ELES PODEM MESMO MUDAR.
//
// 🗣️ Felipe, 02/12/2026, sobre a prévia de 5 grupos do torneio de 05/12: *"é muito importante que
// o chaveamento não mude depois de gerado"*. A prévia dizia, em TODA categoria, que "entre os
// segundos colocados, quem passa e de que lado da chave cai depende da campanha de cada dupla —
// por isso os confrontos ainda podem mudar". Mas desde 12/09/2026 o sorteio grava o cruzamento
// por colocação (CruzamentoDoMataMata.Padrao): com ele gravado, nada depende de campanha, e o
// aviso dizia ao jogador o contrário do que o sistema faz.
//
// Depende de campanha só a categoria SEM cruzamento gravado (o motor monta a abertura na hora,
// pela campanha) e a que ligou a folga pros melhores 1ºs (AberturaPelaCampanha).
public class AvisoDaPreviaSoQuandoDependeDaCampanhaTests
{
    [Fact]
    public void Com_o_cruzamento_gravado_os_confrontos_sao_fixos()
    {
        var categoria = new Categoria { CruzamentoDoMataMata = "2D×2E|2B×2C;bye:1A,1B,1C,1D,1E,2A" };
        Assert.False(CruzamentoDoMataMata.ConfrontosDependemDaCampanha(categoria));
    }

    [Fact]
    public void Com_a_folga_pros_melhores_1os_os_confrontos_dependem_da_campanha()
    {
        var categoria = new Categoria { CruzamentoDoMataMata = AberturaPelaCampanha.Marca };
        Assert.True(CruzamentoDoMataMata.ConfrontosDependemDaCampanha(categoria));
    }

    [Fact]
    public void Sem_cruzamento_gravado_os_confrontos_dependem_da_campanha()
    {
        Assert.True(CruzamentoDoMataMata.ConfrontosDependemDaCampanha(new Categoria()));
    }

    // A tela pergunta à regra — e não mostra mais o aviso incondicional.
    [Fact]
    public void A_previa_so_avisa_quando_a_regra_diz_que_depende()
    {
        var fonte = TestInfra.SemComentarios(File.ReadAllText(
            Path.Combine(PastaDoProjeto(), "Views", "Torneios", "Details.cshtml")));

        int aviso = fonte.IndexOf("campanha de cada dupla", StringComparison.Ordinal);
        Assert.True(aviso > 0, "O aviso sumiu da prévia.");

        // O `if` que guarda o aviso fica logo antes dele, no mesmo bloco da prévia.
        var antes = fonte[Math.Max(0, aviso - 600)..aviso];
        Assert.Contains("ConfrontosDependemDaCampanha(categoria)", antes);
    }

    private static string PastaDoProjeto()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var alvo = Path.Combine(dir.FullName, "Padelizou", "Views");
            if (Directory.Exists(alvo)) return Path.Combine(dir.FullName, "Padelizou");
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Não achei a pasta do projeto Padelizou.");
    }
}
