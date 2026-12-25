using Microsoft.EntityFrameworkCore;
using Padelizou.Models;

namespace Padelizou.Services;

// CORRIGIR UM RESULTADO DEPOIS QUE A CHAVE JÁ ANDOU (25/12/2026).
//
// Quem corrige — o lápis e o W.O. lançado depois — tira uma foto de QUEM PASSA antes de mexer no placar
// e a entrega aqui depois de gravar. A foto muda conforme o jogo:
//  • grupo: a ordem inteira do grupo, que muda até com o vencedor igual (o saldo decide);
//  • mata-mata: quem venceu e quem perdeu. No DTN quem segue é quem perde, e a troca é a mesma;
//  • Americano: quem lidera, ou quem passa ao grupo final — lá a conta é a soma de games.
//
// No grupo e no mata-mata a troca é NO LUGAR: sai quem ocupava a vaga, entra quem passou a ocupar, no
// mesmo jogo, com a hora e a quadra dele. Apagar e criar outro mudava o horário que a dupla já tinha
// visto. Se algum dos jogos já começou, nenhum é mexido, e a tela manda conferir à mão.
public partial class RoboDoChaveamento
{
    // `Avisar`: nada foi mexido, e alguém precisa olhar.
    public record Acerto(string Recado, bool Avisar = false);

    private static readonly Func<Partida, bool> JaComecou = AprovacaoDeChaves.JaSaiuDoPapel.Compile();

    public async Task<List<int>> QuemPassaAsync(Partida jogo)
    {
        if (FasesTorneio.EhFaseDeGrupos(jogo.Fase)) return await OrdemDoGrupoAsync(jogo);
        if (FaseDoAmericano.EhDoAmericano(jogo.Fase)) return await QuemPassaNoAmericanoAsync(jogo);

        return jogo.VencedorId is not int venceu ? new List<int>()
            : new List<int> { venceu, venceu == jogo.Dupla1Id ? jogo.Dupla2Id : jogo.Dupla1Id };
    }

    // Nulo = nada do que veio depois dependia desta mudança.
    public async Task<Acerto?> AcertarAChaveAsync(Partida jogo, IReadOnlyList<int> passavam)
    {
        var passam = await QuemPassaAsync(jogo);

        if (FaseDoAmericano.EhDoAmericano(jogo.Fase) || jogo.Fase == TabelaDoAmericano.FaseDesempate)
            return passavam.SequenceEqual(passam) ? null : await RefazerOAmericanoAsync(jogo);

        // Fase que não é da corrente (DesfazerDoJogo.OrdemDaFase) não gerou jogo nenhum.
        int ordem = DesfazerDoJogo.OrdemDaFase(jogo.Fase);
        if (ordem < 0) return null;

        // Quem sai → quem entra na mesma vaga.
        var entra = passavam.Zip(passam).Where(v => v.First != v.Second).ToDictionary(v => v.First, v => v.Second);
        var categoria = await _context.Categorias
            .Include(c => c.GruposTorneio).ThenInclude(g => g.Duplas)
            .FirstAsync(c => c.Id == jogo.CategoriaId);
        var daChave = ReservasDeHorario.PorNumeroNaFase(
            (await _context.Partidas.Where(p => p.CategoriaId == jogo.CategoriaId).ToListAsync())
                .Where(p => DesfazerDoJogo.OrdemDaFase(p.Fase) > ordem));

        var novos = daChave
            .Select(p => (Jogo: p, Lado1: entra.GetValueOrDefault(p.Dupla1Id, p.Dupla1Id), Lado2: entra.GetValueOrDefault(p.Dupla2Id, p.Dupla2Id)))
            .ToList();

        // A folga pela campanha compara os grupos entre si: muda até sem ninguém trocar de colocação.
        if (FasesTorneio.EhFaseDeGrupos(jogo.Fase) && AberturaPelaCampanha.Ligada(categoria)
            && daChave.Count > 0 && !daChave.Any(JaComecou))
        {
            var confrontos = (await PrimeiraFaseAsync(categoria, await JogosDeGrupoAsync(categoria.Id))).Confrontos;
            if (confrontos.Count == daChave.Count)
                novos = daChave.Zip(confrontos, (p, c) => (p, c.Dupla1Id, c.Dupla2Id)).ToList();
        }
        novos.RemoveAll(n => n.Jogo.Dupla1Id == n.Lado1 && n.Jogo.Dupla2Id == n.Lado2);

        var (copias, doDtn) = FasesTorneio.EhFaseDeGrupos(jogo.Fase)
            ? await CopiasDoDtnAsync(categoria.Id, entra)
            : (new List<(Dupla, Dupla)>(), new List<Partida>());

        var mexidos = novos.Select(n => n.Jogo).Concat(doDtn).ToList();
        if (mexidos.Count == 0) return null;
        if (mexidos.FirstOrDefault(JaComecou) is { } emJogo)
            return new Acerto($"Mudou quem passa, mas o jogo {emJogo.Codigo} ({emJogo.Fase}) já começou e a chave "
                + "não foi mexida: confira o mata-mata à mão.", Avisar: true);

        foreach (var (p, lado1, lado2) in novos) (p.Dupla1Id, p.Dupla2Id) = (lado1, lado2);
        foreach (var (copia, quem) in copias)
            (copia.Jogador1Id, copia.Jogador2Id, copia.LadoJogador1) = (quem.Jogador1Id, quem.Jogador2Id, quem.LadoJogador1);

        // Quem entrou ainda não foi chamado, e o palpite apontava pra dupla que saiu.
        foreach (var p in mexidos) p.AvisoProximoEnviadoEm = null;
        var ids = mexidos.Select(p => p.Id).ToList();
        _context.PalpitesPartida.RemoveRange(await _context.PalpitesPartida.Where(p => ids.Contains(p.PartidaId)).ToListAsync());
        await _context.SaveChangesAsync();

        var jogos = await _context.Partidas.AsNoTracking()
            .Include(p => p.Dupla1).ThenInclude(d => d.Jogador1).Include(p => p.Dupla1).ThenInclude(d => d.Jogador2)
            .Include(p => p.Dupla2).ThenInclude(d => d.Jogador1).Include(p => p.Dupla2).ThenInclude(d => d.Jogador2)
            .Where(p => ids.Contains(p.Id)).OrderBy(p => p.Id).ToListAsync();
        return new Acerto("Mudou quem passa, e o mata-mata foi acertado na mesma hora e quadra: "
            + string.Join(" · ", jogos.Select(p => $"{p.Fase}, {p.Dupla1.NomeDeExibicao} × {p.Dupla2.NomeDeExibicao}"))
            + ". Ninguém foi avisado da troca — avise as duplas.");
    }

    private async Task<List<int>> OrdemDoGrupoAsync(Partida jogo)
    {
        var duplas = await _context.Duplas.Where(d => d.CategoriaId == jogo.CategoriaId && d.Grupo != null).ToListAsync();
        var grupo = duplas.FirstOrDefault(d => d.Id == jogo.Dupla1Id)?.Grupo;
        var doGrupo = duplas.Where(d => d.Grupo == grupo).ToList();
        var jogos = await JogosDeGrupoAsync(jogo.CategoriaId);

        var pontos = await ClassificacaoDeGrupos.PontosSePrecisarAsync(doGrupo, jogos, _estatisticas.ObterPontosPorJogadorAsync);
        return ClassificacaoDeGrupos.Ordenar(doGrupo, jogos, pontos).Select(l => l.Dupla.Id).ToList();
    }

    private Task<List<Partida>> JogosDeGrupoAsync(int categoriaId) => _context.Partidas
        .Where(p => p.CategoriaId == categoriaId && p.Status == "Finalizada"
                 && (p.Fase == "Fase de Grupos" || p.Fase.StartsWith("Grupo ")))
        .ToListAsync();

    // Treta: o DTN joga com CÓPIAS das duplas do módulo (RoboDoChaveamento.Dtn). Troca-se quem está na
    // cópia, e os jogos dela ficam como estão.
    private async Task<(List<(Dupla Copia, Dupla Quem)> Copias, List<Partida> Jogos)> CopiasDoDtnAsync(
        int moduloId, Dictionary<int, int> entra)
    {
        var todas = await _context.Duplas
            .Where(d => d.Categoria.CategoriaDeOrigemId == moduloId && d.Categoria.PapelDaChave == ChaveDtn.Dtn)
            .ToListAsync();
        if (todas.Count == 0 || entra.Count == 0) return (new(), new());

        var doModulo = await _context.Duplas.Where(d => d.CategoriaId == moduloId).ToDictionaryAsync(d => d.Id);
        var copias = (from copia in todas
                      from troca in entra
                      let sai = doModulo[troca.Key]
                      where (sai.Jogador1Id, sai.Jogador2Id) == (copia.Jogador1Id, copia.Jogador2Id)
                      select (copia, doModulo[troca.Value])).ToList();

        var ids = copias.Select(c => c.copia.Id).ToList();
        return (copias, await _context.Partidas
            .Where(p => ids.Contains(p.Dupla1Id) || ids.Contains(p.Dupla2Id)).ToListAsync());
    }

    // ── O AMERICANO, onde o título sai da TABELA ──────────────────────────────────────────

    private async Task<List<int>> QuemPassaNoAmericanoAsync(Partida jogo)
    {
        var categoria = await _context.Categorias.Include(c => c.Torneio).FirstAsync(c => c.Id == jogo.CategoriaId);
        var jogos = (await JogosDoAmericanoAsync(jogo.CategoriaId)).Where(p => p.Status == "Finalizada").ToList();

        if (categoria.Torneio.Formato == "AmericanoDuplas")
        {
            var duplas = TabelaDoAmericanoDeDuplas.Montar(jogos);
            return duplas.Where(l => l.TotalGames == duplas[0].TotalGames).Select(l => l.Dupla.Id).Order().ToList();
        }

        if (categoria.GruposAmericano > 1 && !FaseDoAmericano.EhDoGrupoFinal(jogo.Fase))
            return TabelaDoAmericano.Montar(jogos.Where(p => FaseDoAmericano.EhDoGrupo(p.Fase, FaseDoAmericano.GrupoDe(jogo.Fase))))
                .Take(categoria.PassamPorGrupo).Select(l => l.Jogador.Id).Order().ToList();

        var pessoas = TabelaDoAmericano.Montar(TabelaDoAmericano.QueDecidem(jogos));
        return pessoas.Where(l => l.TotalGames == pessoas[0].TotalGames).Select(l => l.Jogador.Id).Order().ToList();
    }

    private Task<List<Partida>> JogosDoAmericanoAsync(int categoriaId) => _context.Partidas
        .Include(p => p.Dupla1).ThenInclude(d => d.Jogador1)
        .Include(p => p.Dupla1).ThenInclude(d => d.Jogador2)
        .Include(p => p.Dupla2).ThenInclude(d => d.Jogador1)
        .Include(p => p.Dupla2).ThenInclude(d => d.Jogador2)
        .Where(p => p.CategoriaId == categoriaId && p.Fase.StartsWith("Americano"))
        .ToListAsync();

    // Sai o que veio desta soma — grupo final, desempate, título —, e o encerramento, que roda logo
    // depois, decide de novo pelo caminho de sempre.
    private async Task<Acerto?> RefazerOAmericanoAsync(Partida jogo)
    {
        var vieramDepois = DesfazerDoJogo.GeradosDepois(jogo,
            await _context.Partidas.Where(p => p.CategoriaId == jogo.CategoriaId).ToListAsync());
        if (vieramDepois.FirstOrDefault(JaComecou) is { } emJogo)
            return new Acerto($"A soma de games mudou quem passa, mas o jogo {emJogo.Codigo} ({emJogo.Fase}) já começou "
                + "e nada foi refeito: confira a classificação e o título à mão.", Avisar: true);

        if (!await TirarOTituloDaTabelaAsync(jogo) && vieramDepois.Count == 0) return null;

        _context.Partidas.RemoveRange(vieramDepois);
        await _context.SaveChangesAsync();
        return new Acerto("A soma de games mudou quem passa, e o que vinha depois foi refeito: confira a classificação e o título.");
    }

    // O título que saiu da tabela (Americano, desempate, todos contra todos) deixa de valer junto com o
    // resultado que o deu, e o torneio volta a estar em andamento. No Americano individual o carimbo é uma
    // linha sem parceiro criada só pra isso (CoroarNoAmericanoAsync), e ela some; nos outros a dupla é a
    // inscrição, e volta a "Grupos" — a coluna não aceita nulo. Quem chama é que grava.
    public async Task<bool> TirarOTituloDaTabelaAsync(Partida jogo)
    {
        var categoria = await _context.Categorias.Include(c => c.Torneio).FirstAsync(c => c.Id == jogo.CategoriaId);
        if (!FaseDoAmericano.EhDoAmericano(jogo.Fase) && jogo.Fase != TabelaDoAmericano.FaseDesempate
            && !categoria.TodosContraTodos) return false;

        var campeas = await _context.Duplas
            .Where(d => d.CategoriaId == categoria.Id && d.UltimaFase == CampeoesDoTorneio.FaseDeCampeao).ToListAsync();
        foreach (var campea in campeas)
        {
            if (categoria.Torneio.Formato == FormatoDoTorneio.Americano && campea.Jogador2Id == null) _context.Duplas.Remove(campea);
            else campea.UltimaFase = "Grupos";
        }

        bool tinhaAcabado = categoria.Torneio.Status == "Finalizado";
        if (tinhaAcabado) categoria.Torneio.Status = "Fase de Grupos";
        return campeas.Count > 0 || tinhaAcabado;
    }
}
