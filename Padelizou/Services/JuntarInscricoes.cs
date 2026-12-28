using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Padelizou.Models;

namespace Padelizou.Services;

// O QUE ACONTECE COM O DINHEIRO QUANDO DUAS INSCRIÇÕES VIRAM UMA.
//
// Juntar apaga a inscrição sozinha e mantém a outra (ver Services/InscricaoRepetida). A linha
// some — mas o dinheiro que entrou por ela não pode sumir junto.
//
// 🗣️ Felipe, 19/08/2026: *"se ele já pagou, tem q se manter como pago"*. Sem isto, quem tinha
// pago a própria inscrição sozinha aparecia como DEVENDO depois de fechar dupla: entrava na
// lista de inadimplentes do organizador, levava lembrete de pagamento (ver
// Services/LembreteDeInscricaoNaoPaga) e seria cobrado de novo na quadra por um dinheiro que
// já estava na conta. O erro oposto — deixar de cobrar quem não pagou — custa uma conversa; o
// deste lado custa a confiança de quem pagou certo.
//
// ⚠️ MAS SÓ A PARTE DELE (Felipe, 26/12/2026: "mostrar 'falta R$ 125'"). Até ali, uma das duas paga
// fazia a dupla inteira nascer paga. O dinheiro segue contado pra quem pagou, pelo pagamento do app ou
// pela marca de quem organiza, e o que falta é do outro (Services/ContaDaDupla).
public static class JuntarInscricoes
{
    // O dinheiro antes de a dupla mudar: quem tinha acertado por fora, se estava quitada e por quanto.
    public sealed record DinheiroAntes(bool Pago, decimal Devido, IReadOnlyList<int> PorFora);

    public static async Task<DinheiroAntes> DinheiroDeAsync(DbPadelContext ctx, Torneio torneio, Dupla dupla)
    {
        var conta = await ContaDaDupla.DeAsync(ctx, torneio, dupla);
        var marcados = conta.Entradas.Where(e => !e.PeloApp).Select(e => e.JogadorId).ToList();

        // "Pago" que o dinheiro do app não cobre é a palavra de quem organiza. Ela vira marca de cada um
        // agora, porque depois que a dupla mudar não dá mais pra saber de quem era.
        bool peloAppCobre = conta.Entradas.Where(e => e.PeloApp).Sum(e => e.Valor) >= conta.Devido;
        return new DinheiroAntes(dupla.Pago, conta.Devido,
            dupla.Pago && !peloAppCobre ? QuemAcertouPorFora(dupla, conta).Union(marcados).ToList() : marcados);
    }

    // Quem não tem pagamento no app; se todos têm e ainda faltava, a palavra vale pelos dois.
    public static IReadOnlyList<int> QuemAcertouPorFora(Dupla dupla, ContaDaDupla conta)
    {
        var atuais = new[] { dupla.Jogador1Id, dupla.Jogador2Id ?? 0 }.Where(i => i > 0).ToList();
        var semApp = atuais.Where(i => !conta.Entradas.Any(e => e.PeloApp && e.JogadorId == i)).ToList();
        return semApp.Count > 0 ? semApp : atuais;
    }

    // Grava a marca de quem está na inscrição e ainda não a tinha. Vai no SaveChanges de quem chama.
    public static async Task MarcarAsync(DbPadelContext ctx, Dupla dupla, IEnumerable<int> jogadorIds)
    {
        var jaMarcados = await ctx.PagamentosManuaisDeJogador
            .Where(m => m.DuplaId == dupla.Id).Select(m => m.JogadorId).ToListAsync();
        foreach (var id in jogadorIds.Distinct().Except(jaMarcados)
                     .Where(i => i == dupla.Jogador1Id || i == dupla.Jogador2Id))
            ctx.PagamentosManuaisDeJogador.Add(new PagamentoManualDoJogador { Dupla = dupla, JogadorId = id });
    }

    // ANTES do SaveChanges que muda a dupla: leva as marcas e tira o "Pago" se ela ficou mais cara. Junto
    // de propósito: se algo falhar depois, ela aparece devendo o que a conta diz, e nunca quitada à toa.
    public static async Task LevarODinheiroAsync(DbPadelContext ctx, Torneio torneio, Dupla dupla,
        DinheiroAntes antes, IEnumerable<int> tambemAcertaram)
    {
        await MarcarAsync(ctx, dupla, antes.PorFora.Concat(tambemAcertaram));
        if (antes.Pago && PrecoDaInscricao.DaDupla(torneio, dupla) > antes.Devido) dupla.Pago = false;
    }

    // DEPOIS do SaveChanges (e de repontar as cobranças): a dupla está quitada? Devolve a frase pra tela.
    public static async Task<string> FecharAContaAsync(DbPadelContext ctx, Torneio torneio, Dupla dupla,
        IReadOnlyCollection<Dupla> asQueSairam)
    {
        var conta = await ContaDaDupla.DeAsync(ctx, torneio, dupla);
        if (!dupla.Pago)
        {
            dupla.Pago = conta.Quitada;
            // A data é a do dinheiro que completou a conta. Sem data gravada, não se inventa uma.
            dupla.PagoEm = !conta.Quitada ? null
                : new[] { dupla.PagoEm }.Concat(asQueSairam.Where(d => d.Pago).Select(d => d.PagoEm)).Max();
            await ctx.SaveChangesAsync();
        }

        if (!asQueSairam.Any(d => d.Pago)) return "";
        return dupla.Pago ? " Ela já estava paga, e a dupla continua como paga."
            : $" O que já estava pago continua valendo: falta {conta.Falta:C}.";
    }

    // Quem pagou fica com o preço que combinou, sem a taxa do impedimento, que é da dupla.
    public static decimal? PrecoCombinado(Torneio torneio, IEnumerable<Dupla> asQueSaem, int jogadorId, Func<Dupla, int> impedimentos) =>
        asQueSaem.FirstOrDefault(d => d.Pago && d.Jogador1Id == jogadorId) is { ValorInscricao: decimal valor } sozinha
            ? Math.Max(0m, valor - torneio.TaxaPorImpedimento * impedimentos(sozinha))
            : null;

    // O IMPEDIMENTO DA QUE SAI ENTRA NA QUE FICA — UM POR DUPLA.
    //
    // 🗣️ Felipe, 13/10/2026: *"deixe para a pessoa q colocou impedimento, salvo lá, o
    // impedimento q ela colocou"*, e *"lembrando que o impedimento é um por dupla"*. Até aqui o
    // turno sumia junto com a linha apagada: a pessoa marcava "Sábado de manhã", fechava dupla
    // e a dupla aparecia sem impedimento — o "não está ficando salvo" do Andrey no NATA.
    //
    // A régua (opção "a", escolhida por ele):
    //  - a que fica SEM impedimento herda o da que sai, com a autoria e com a taxa no valor —
    //    o mesmo número que a dupla teria se tivesse nascido com ele (é o `Aplicar` de sempre);
    //  - a que fica JÁ COM impedimento mantém o seu, e o dono da que saiu volta na lista de
    //    `FicaramDeFora` pra ser avisado — perder calado é o defeito que se está corrigindo;
    //  - turno que o torneio não tem (ver TurnosDoTorneio) não é herdado: seria cobrar taxa por
    //    uma janela que o sorteio ignora.
    //
    // Pura, como o LevarOPagamento: quem chama grava no mesmo SaveChanges e avisa depois.
    // ⚠️ Quem chama precisa rodar ISTO ANTES de recontar o valor da dupla (AoEntrarOParceiro) e
    // de perguntar se ela continua quitada: a taxa herdada faz parte do que ela deve.
    public sealed record ImpedimentoQueFicouDeFora(int JogadorId, TurnoDoImpedimento Turno);

    public sealed record ImpedimentoAoJuntar(bool Veio, IReadOnlyList<ImpedimentoQueFicouDeFora> FicaramDeFora);

    public static ImpedimentoAoJuntar LevarOImpedimento(Dupla queFica, IEnumerable<Dupla> queSaem, Torneio torneio)
    {
        var veio = false;
        var deFora = new List<ImpedimentoQueFicouDeFora>();

        // A mais antiga primeiro: entre duas sozinhas com turnos diferentes (raro, mas a junção
        // aceita mais de uma), quem chegou antes leva.
        foreach (var sai in queSaem.OrderBy(d => d.Id))
        {
            var turno = AlteracaoDeImpedimento.TurnoAtual(sai);
            if (turno == TurnoDoImpedimento.Nenhum || !TurnosDoTorneio.Tem(torneio, turno)) continue;

            var atual = AlteracaoDeImpedimento.TurnoAtual(queFica);
            if (atual == turno) continue;

            if (atual != TurnoDoImpedimento.Nenhum)
            {
                deFora.Add(new ImpedimentoQueFicouDeFora(sai.Jogador1Id, turno));
                continue;
            }

            // O `Aplicar` marca o turno e soma a taxa (nulo continua nulo); a autoria que ele
            // carimba é sobrescrita logo abaixo pela da inscrição de onde o turno veio.
            AlteracaoDeImpedimento.Aplicar(queFica, torneio, turno, 0, default);
            queFica.ImpedimentoAlteradoPorId = sai.ImpedimentoAlteradoPorId;
            queFica.ImpedimentoAlteradoEm = sai.ImpedimentoAlteradoEm;
            veio = true;
        }

        return new ImpedimentoAoJuntar(veio, deFora);
    }

    public const string TituloDoImpedimentoQueNaoEntrou = "Seu impedimento não entrou na dupla";

    public static string CorpoDoImpedimentoQueNaoEntrou(
        string torneio, TurnoDoImpedimento seu, TurnoDoImpedimento daDupla) =>
        $"{torneio}: cada dupla tem um impedimento só, e a sua ficou com "
        + $"\"{AlteracaoDeImpedimento.Rotulo(daDupla)}\". O seu \"{AlteracaoDeImpedimento.Rotulo(seu)}\" "
        + "não entrou — se precisar dele, combine com seu parceiro e troque na tela do torneio "
        + "(ou fale com o organizador).";

    // AS COBRANÇAS DE "PAGAR DEPOIS" PASSAM A APONTAR PRA INSCRIÇÃO QUE FICOU.
    //
    // Este tipo de cobrança guarda o alvo no JSON (`DadosPagamentoDeInscricao`) e é o único
    // cujo efeito é reversível dos dois lados: confirmar marca "pago", estornar volta pra "não
    // pago" (ver PagamentoInscricaoService). Apontando pra uma linha apagada, a confirmação
    // que chegasse depois cairia no log de erro — dinheiro na conta e ninguém marcado como
    // pago.
    //
    // ⚠️ O tipo "TorneioDupla" fica de fora DE PROPÓSITO, e não é esquecimento: lá o estorno
    // APAGA a inscrição apontada. Repontá-lo faria o estorno pedido por um derrubar do torneio
    // a dupla inteira — inclusive a outra pessoa, que não pediu nada e pode ter pago. Esses
    // seguem como hoje: o estorno automático não acha a linha e registra no log que a
    // devolução é à mão (ver ESTORNO.md).
    public static async Task ReapontarCobrancasDoPagarDepoisAsync(
        DbPadelContext context, int torneioId, IReadOnlyList<int> idsQueSairam, int idQueFicou)
    {
        if (idsQueSairam.Count == 0) return;

        // Filtra pelo torneio no banco (o JSON não é consultável em SQL) e faz o resto em
        // memória — são poucas linhas, a mesma abordagem do CobrancaPendenteDaInscricaoAsync.
        var candidatas = await context.Pagamentos
            .Where(p => p.Tipo == "TorneioPagarDepois" && p.TorneioId == torneioId)
            .ToListAsync();

        foreach (var pagamento in candidatas)
        {
            if (pagamento.ReferenciaId is int referencia && idsQueSairam.Contains(referencia))
                pagamento.ReferenciaId = idQueFicou;

            if (string.IsNullOrWhiteSpace(pagamento.DadosInscricao)) continue;

            DadosPagamentoDeInscricao? dados;
            try
            {
                dados = JsonSerializer.Deserialize<DadosPagamentoDeInscricao>(pagamento.DadosInscricao);
            }
            catch (JsonException)
            {
                // JSON quebrado não é problema desta rotina: quem lê pra valer já trata e
                // registra. Aqui, deixar como está é o que não piora nada.
                continue;
            }

            if (dados?.DuplaId is not int duplaId || !idsQueSairam.Contains(duplaId)) continue;

            pagamento.DadosInscricao = JsonSerializer.Serialize(dados with { DuplaId = idQueFicou });
        }
    }
}
