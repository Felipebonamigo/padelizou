using Microsoft.EntityFrameworkCore;
using padelizou.Models;
using System;
using System.Collections.Generic;

namespace Padelizou.Models;

public partial class DbPadelContext : DbContext
{
    public DbPadelContext()
    {
    }

    public DbPadelContext(DbContextOptions<DbPadelContext> options)
        : base(options)
    {
    }

    public virtual DbSet<Categoria> Categorias { get; set; }

    public virtual DbSet<Dupla> Duplas { get; set; }

    // Quem foi POSTO numa inscrição por outra pessoa, e ainda pode recusar
    // (Models/InscritoPorOutro).
    public virtual DbSet<InscritoPorOutro> InscritosPorOutro { get; set; }

    // Por que cada vaga abriu — o histórico de quem saiu do torneio (Models/SaidaDoTorneio).
    public virtual DbSet<SaidaDoTorneio> SaidasDoTorneio { get; set; }

    // Cliques nos logos do rodapé — o que o patrocínio rende em visita
    // (Models/CliqueNoPatrocinador). Sem identidade, igual ao AcessoAoSite.
    public virtual DbSet<CliqueNoPatrocinador> CliquesNoPatrocinador { get; set; }

    public virtual DbSet<Jogador> Jogadores { get; set; }


    public virtual DbSet<Partida> Partidas { get; set; }

    public virtual DbSet<Torneio> Torneios { get; set; }
    public virtual DbSet<Aula> Aulas { get; set; }
    public virtual DbSet<CategoriaPadrao> CategoriasPadrao { get; set; }
    public virtual DbSet<TorneioOrganizador> TorneioOrganizadores { get; set; }
    public virtual DbSet<TorneioMarcador> TorneioMarcadores { get; set; }
    public virtual DbSet<SorteioDoTorneio> SorteiosDoTorneio { get; set; }
    public virtual DbSet<GanhadorDoSorteio> GanhadoresDoSorteio { get; set; }
    // O tamanho da camiseta de brinde, uma linha por (torneio, atleta). Ver Models/CamisetaDoAtleta.
    public virtual DbSet<CamisetaDoAtleta> CamisetasDosAtletas { get; set; }
    // Quem já chegou ao clube, uma linha por PESSOA por torneio (Models/PresencaNoTorneio).
    public virtual DbSet<PresencaNoJogo> Presencas { get; set; }
    public DbSet<Clube> Clubes { get; set; }
    public DbSet<Time> Times { get; set; }
    public DbSet<TimeAdministrador> TimeAdministradores { get; set; }
    // As sedes do time (pode ser mais de uma) e a janela de transferências. Ver os
    // comentários dos dois modelos.
    public DbSet<TimeSede> TimeSedes { get; set; }
    public DbSet<TransferenciaDeTime> TransferenciasDeTime { get; set; }
    public DbSet<LeadComercial> LeadsComerciais { get; set; }
    public DbSet<RepasseAoParceiro> RepassesAoParceiro { get; set; }
    public DbSet<SolicitacaoRegistroResultados> SolicitacoesRegistroResultados { get; set; }
    public DbSet<LocalAula> LocaisAula { get; set; }
    public DbSet<PacoteDeAulas> PacotesDeAulas { get; set; }
    public DbSet<PrecoDeTurma> PrecosDeTurma { get; set; }
    public DbSet<PrecoDeAluno> PrecosDeAluno { get; set; }
    public DbSet<CadastroDoAluno> CadastrosDeAlunos { get; set; }
    public DbSet<PagamentoManualDoJogador> PagamentosManuaisDeJogador { get; set; }
    public DbSet<FaturaDoAluno> FaturasDeAlunos { get; set; }
    public DbSet<HorarioDisponivel> HorariosDisponiveis { get; set; }
    public DbSet<Cidade> Cidades { get; set; }
    public DbSet<ProfessorCidade> ProfessorCidades { get; set; }
    public DbSet<ProfessorEsporte> ProfessorEsportes { get; set; }
    public DbSet<JogadorCategoria> JogadorCategorias { get; set; }
    public DbSet<JogadorClube> JogadorClubes { get; set; }
    public DbSet<JogadorDiaHorario> JogadorDiasHorarios { get; set; }
    public DbSet<AvisoJogo> AvisosJogo { get; set; }
    public DbSet<AvisoParceiro> AvisosParceiro { get; set; }
    public DbSet<CandidaturaParceiro> CandidaturasParceiro { get; set; }
    public DbSet<JogoSemanal> JogosSemanais { get; set; }
    public DbSet<GrupoPrivado> GruposPrivados { get; set; }
    public DbSet<JogadorGrupo> JogadoresGrupo { get; set; }
    public DbSet<SessaoGrupo> SessoesGrupo { get; set; }
    public DbSet<ConfirmacaoSessao> ConfirmacoesSessao { get; set; }
    public DbSet<MensalidadeGrupo> MensalidadesGrupo { get; set; }
    public DbSet<PalpitePartida> PalpitesPartida { get; set; }
    public DbSet<Quadra> Quadras { get; set; }
    // Qual quadra cada categoria prefere. Ver Models/QuadraDaCategoria.
    public DbSet<QuadraDaCategoria> QuadrasDaCategoria { get; set; }
    // O horário que o organizador reservou pra uma eliminatória que ainda não nasceu. Ver
    // Models/ReservaDeHorario.
    public DbSet<ReservaDeHorario> ReservasDeHorario { get; set; }

    // Os horários que o organizador combinou com cada dupla. Ver Models/HorarioDaDupla.
    public DbSet<HorarioDaDupla> HorariosDaDupla { get; set; }
    public DbSet<InscricaoAmericana> InscricoesAmericanas { get; set; }
    public DbSet<PushSubscriptionJogador> PushSubscriptionsJogador { get; set; }
    public DbSet<SeguidorDePartida> SeguidoresDePartida { get; set; }
    public DbSet<ClubeAdministrador> ClubeAdministradores { get; set; }
    public DbSet<AvisoRaqueteLivre> AvisosRaqueteLivre { get; set; }
    public DbSet<InscricaoRaqueteLivre> InscricoesRaqueteLivre { get; set; }
    public DbSet<JogoAula> JogosAula { get; set; }
    public DbSet<InscricaoJogoAula> InscricoesJogoAula { get; set; }
    public DbSet<SeguidorJogador> SeguidoresJogador { get; set; }
    public DbSet<SeguidorTorneio> SeguidoresTorneio { get; set; }
    public DbSet<QuadraClube> QuadrasClube { get; set; }
    public DbSet<HorarioMarcacaoDisponivel> HorariosMarcacaoDisponivel { get; set; }
    public DbSet<MarcacaoJogo> MarcacoesJogo { get; set; }

    // Bar do clube: cardápio, comandas e o caixa do dia.
    public DbSet<ProdutoBar> ProdutosBar { get; set; }
    public DbSet<Comanda> Comandas { get; set; }
    public DbSet<ItemComanda> ItensComanda { get; set; }
    public DbSet<CaixaDoDia> CaixasDoDia { get; set; }
    public DbSet<LancamentoFinanceiro> LancamentosFinanceiros { get; set; }
    public DbSet<MovimentoEstoque> MovimentosEstoque { get; set; }
    public DbSet<JogadorCidade> JogadorCidades { get; set; }
    public DbSet<Pagamento> Pagamentos { get; set; }
    public DbSet<Elogio> Elogios { get; set; }
    public DbSet<ComentarioPerfil> ComentariosPerfil { get; set; }
    public DbSet<CurtidaDoComentario> CurtidasDoComentario { get; set; }

    // As reações com emoji de cada jogo (o "tipo o Discord" do Felipe, 12/09/2026).
    public DbSet<ReacaoDaPartida> ReacoesDaPartida { get; set; }
    public DbSet<FeedbackSite> FeedbacksSite { get; set; }

    // A caixa de entrada de avisos do jogador (a tela "Notificações"). Ver AvisoDoJogador.
    public DbSet<AvisoDoJogador> AvisosDoJogador { get; set; }

    // Inscrições que o Ranking RS reprovou e que esperam a decisão do organizador.
    public DbSet<BloqueioDoRanking> BloqueiosDoRanking { get; set; }

    // Toda consulta ao Ranking, e não só as que barraram — inclusive as que nem chegaram a
    // ser feitas. É o que permite dizer quantas pessoas passaram pelo filtro sem chutar.
    public DbSet<ConsultaAoRankingRs> ConsultasAoRankingRs { get; set; }
    public DbSet<AvaliacaoProfessor> AvaliacoesProfessor { get; set; }
    public DbSet<AnotacaoAula> AnotacoesAula { get; set; }

    // Avaliação técnica do aluno: a régua do professor, as fichas e as notas.
    public DbSet<FundamentoDoProfessor> FundamentosDoProfessor { get; set; }
    public DbSet<AvaliacaoDeAluno> AvaliacoesDeAluno { get; set; }
    public DbSet<NotaDeFundamento> NotasDeFundamento { get; set; }
    public DbSet<AlertaSistema> AlertasSistema { get; set; }

    // Erros não tratados de produção — o que o /Admin/Erros lista. Ver Services/RegistroDeErros.
    public DbSet<ErroDoSistema> ErrosDoSistema { get; set; }

    // Chave/valor que o admin muda de dentro do app e que sobrevive ao restart.
    public DbSet<ConfiguracaoDoSistema> ConfiguracoesDoSistema { get; set; }

    // Despesas do Padelizou lançadas à mão pelo admin raiz (fatura do gateway, VPS...).
    // Tabela própria de propósito — ver o comentário do modelo.
    public DbSet<DespesaRegistrada> DespesasRegistradas { get; set; }

    // O acerto de contas com o Ranking RS, torneio a torneio. É fotografia, não cálculo — ver
    // o comentário do modelo.
    public DbSet<AcertoRankingRs> AcertosRankingRs { get; set; }

    // Padelímetro: o extrato de movimentos do nível (o número atual vive no Jogador).
    public DbSet<HistoricoDePadelimetro> HistoricosDePadelimetro { get; set; }

    // Desafios: o mural de duplas abertas na semana e os confrontos que saem dele.
    // Espec em DESAFIOS.md, na raiz do repo.
    public DbSet<AnuncioDeDesafio> AnunciosDeDesafio { get; set; }
    public DbSet<AnuncioDesafioCategoria> AnuncioDesafioCategorias { get; set; }
    public DbSet<AnuncioDesafioCidade> AnuncioDesafioCidades { get; set; }
    public DbSet<AnuncioDesafioClube> AnuncioDesafioClubes { get; set; }
    public DbSet<Desafio> Desafios { get; set; }
    // O cinturão de cada categoria: o dono de hoje é a linha com TerminouEm nulo, e as demais
    // são o histórico. Ver o comentário do modelo.
    public DbSet<ReinadoNoCinturao> ReinadosNoCinturao { get; set; }
    // O voto pro melhor jogador do torneio, um por pessoa. A apuração é contagem de linhas
    // daqui — nunca um contador numa coluna, que não dá pra auditar nem pra desfazer.
    public DbSet<VotoDeMvp> VotosDeMvp { get; set; }
    public DbSet<AvaliacaoDoTorneio> AvaliacoesDeTorneio { get; set; }
    public DbSet<ChamadoDoMural> ChamadosDoMural { get; set; }
    public DbSet<AcessoAoSite> AcessosAoSite { get; set; }
    public DbSet<GrupoDeCredenciados> GruposDeCredenciados { get; set; }
    public DbSet<AvaliadorDosCredenciados> AvaliadoresDosCredenciados { get; set; }
    public DbSet<Credenciado> Credenciados { get; set; }

    //    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    //#warning To protect potentially sensitive information in your connection string, you should move it out of source code. You can avoid scaffolding the connection string by using the Name= syntax to read it from configuration - see https://go.microsoft.com/fwlink/?linkid=2131148. For more guidance on storing connection strings, see https://go.microsoft.com/fwlink/?LinkId=723263.
    //        => optionsBuilder.UseSqlServer("Server=.\\SQLEXPRESS;Database=DB_PADEL;Trusted_Connection=True;TrustServerCertificate=True;");

    // ── O HORÁRIO DO SORTEIO SE CARIMBA SOZINHO, NO NASCIMENTO ──────────────────────────
    //
    // 🗣️ Felipe, depois do 2ª Etapa ER PADEL TOUR: *"temos que seguir a grade prevista, por que o
    // usuario se baseia [...] talvez devamos criar campos separados"*.
    //
    // ⚠️ AQUI, E NÃO EM CADA CAMINHO DE CRIAÇÃO — e isso é deliberado. Partida nasce em pelo menos
    // cinco lugares (o sorteio, as duas entradas do robô, o Americano, o desempate), e um carimbo
    // espalhado por cinco chamadas é um carimbo que a sexta vai esquecer. O que este campo promete
    // é "escrito UMA VEZ, no nascimento" — que é exatamente um assunto do ciclo de vida da
    // entidade, e o ciclo de vida mora aqui.
    //
    // ⚠️ SÓ EM QUEM ESTÁ NASCENDO (`Added`) E SÓ SE AINDA FOR NULO: jogo que já existe nunca tem o
    // carimbo reescrito, que é a propriedade inteira do campo. Um `HorarioPrevisto` que muda depois
    // é a operação do dia, e ela não mexe na promessa.
    //
    // ⚠️ E NASCER SEM HORA DEIXA O CARIMBO NULO, de propósito: torneio "por ordem de liberação"
    // cria jogo sem horário, e não há promessa nenhuma a guardar. Nulo = a tela se comporta como
    // antes desta mudança.
    private void CarimbarOHorarioDoSorteio()
    {
        foreach (var entrada in ChangeTracker.Entries<Partida>())
        {
            if (entrada.State != EntityState.Added) continue;
            if (entrada.Entity.HorarioDoSorteio != null) continue;

            entrada.Entity.HorarioDoSorteio = entrada.Entity.HorarioPrevisto;
        }
    }

    public override int SaveChanges()
    {
        CarimbarOHorarioDoSorteio();
        return base.SaveChanges();
    }

    public override Task<int> SaveChangesAsync(bool aceitarTodasAsMudancas, CancellationToken ct = default)
    {
        CarimbarOHorarioDoSorteio();
        return base.SaveChangesAsync(aceitarTodasAsMudancas, ct);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Jogador>()
    .HasOne(j => j.Time)
    .WithMany(t => t.Jogadores)
    .HasForeignKey(j => j.TimeId)
    .OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<Jogador>().ToTable("Jogador");

        // Dupla-time (categoria de times): o vínculo com o cadastro de Times é só pra
        // mostrar o escudo. SetNull — apagar um time do cadastro não pode apagar a
        // história de um torneio (a lição do Torneio.ClubeId em cascade já custou caro).
        modelBuilder.Entity<Dupla>()
            .HasOne(d => d.Time)
            .WithMany()
            .HasForeignKey(d => d.TimeId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<SolicitacaoRegistroResultados>(entity =>
        {
            // Cascade: sem o torneio, o pedido de equipe não quer dizer nada.
            entity.HasOne(e => e.Torneio)
                .WithMany()
                .HasForeignKey(e => e.TorneioId)
                .OnDelete(DeleteBehavior.Cascade);

            // SolicitadoPorId e RespondidaPorId são colunas simples, sem FK pra Jogador, de
            // propósito: já existe caminho de cascade demais saindo de Jogador, e aqui o que
            // importa é o registro histórico de quem pediu e quem respondeu — não vale
            // arriscar o pedido sumir junto com uma conta excluída pela LGPD.
            entity.Property(e => e.Status).HasMaxLength(30);
        });

        modelBuilder.Entity<TimeAdministrador>(entity =>
        {
            // Chave composta: uma pessoa administra um time uma vez só. É a trava de
            // duplicata no próprio banco, não só na tela.
            entity.HasKey(e => new { e.TimeId, e.JogadorId });

            // Cascade nos dois lados: sem o time, ou sem a pessoa, a linha não quer dizer
            // mais nada. Não repete o problema que fez o DonoId nascer sem FK — aqui os
            // caminhos partem de tabelas diferentes, e o PostgreSQL não tem a restrição de
            // múltiplos caminhos de cascade que o SQL Server tinha.
            entity.HasOne(e => e.Time)
                .WithMany(t => t.Administradores)
                .HasForeignKey(e => e.TimeId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Jogador)
                .WithMany()
                .HasForeignKey(e => e.JogadorId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TimeSede>(entity =>
        {
            // Chave composta: o mesmo clube não entra duas vezes como sede do mesmo time.
            entity.HasKey(e => new { e.TimeId, e.ClubeId });

            // Cascade pelo TIME: sem o time, o vínculo não quer dizer nada.
            entity.HasOne(e => e.Time)
                .WithMany(t => t.Sedes)
                .HasForeignKey(e => e.TimeId)
                .OnDelete(DeleteBehavior.Cascade);

            // Cascade pelo CLUBE também, e aqui é seguro: a sede é uma preferência de hoje,
            // não histórico. Apagar o clube tira a linha do endereço — não apaga jogo, nem
            // título, nem transferência nenhuma.
            entity.HasOne(e => e.Clube)
                .WithMany(c => c.TimesComSedeAqui)
                .HasForeignKey(e => e.ClubeId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TransferenciaDeTime>(entity =>
        {
            // A aba lista da mais recente pra mais antiga, e quase sempre filtrando por um
            // time. Sem estes índices a varredura é na tabela inteira, que só cresce.
            entity.HasIndex(e => e.Em);
            entity.HasIndex(e => new { e.TimeNovoId, e.Em });
            entity.HasIndex(e => new { e.TimeAnteriorId, e.Em });

            entity.HasOne(e => e.Jogador)
                .WithMany()
                .HasForeignKey(e => e.JogadorId)
                .OnDelete(DeleteBehavior.Cascade);

            // ⚠️ SetNull nos dois times, NÃO cascade: apagar um time do cadastro não pode
            // apagar a história de quem passou por ele — é a mesma lição de Dupla.TimeId. A
            // linha sobrevive com o lado apagado em branco, e a tela mostra "time removido"
            // em vez de perder a transferência inteira.
            entity.HasOne(e => e.TimeAnterior)
                .WithMany()
                .HasForeignKey(e => e.TimeAnteriorId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(e => e.TimeNovo)
                .WithMany()
                .HasForeignKey(e => e.TimeNovoId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<LeadComercial>(entity =>
        {
            entity.Property(e => e.Contato).HasMaxLength(Services.LeadsComerciais.TamanhoMaximoContato);
            entity.Property(e => e.Telefone).HasMaxLength(11);
            entity.Property(e => e.Tipo).HasMaxLength(20);
            entity.Property(e => e.Status).HasMaxLength(20);
            entity.Property(e => e.Observacao).HasMaxLength(Services.LeadsComerciais.TamanhoMaximoObservacao);
            entity.Property(e => e.MotivoPerda).HasMaxLength(Services.LeadsComerciais.TamanhoMaximoObservacao);

            // A pergunta que a tela faz em toda gravação é "quem já registrou esse telefone?".
            // Sem índice, cada registro varre a tabela inteira.
            //
            // ⚠️ NÃO é único, e isso é decisão, não esquecimento: o mesmo contato PODE ser
            // registrado de novo depois de vencer ou de ser perdido. Quem decide se o novo
            // registro vale é LeadsComerciais.QuemSegura, que sabe ler as datas — um índice
            // único recusaria a segunda tentativa até de quem tem direito a ela.
            entity.HasIndex(e => e.Telefone);

            // Restrict nos três: um lead é registro comercial, e sumir junto com a conta de
            // quem indicou apagaria a resposta de "quem trouxe esse cliente?" bem depois de a
            // comissão já ter sido paga. Se a conta precisar sair, o lead aparece primeiro.
            entity.HasOne(e => e.Parceiro)
                .WithMany()
                .HasForeignKey(e => e.ParceiroId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.Cliente)
                .WithMany()
                .HasForeignKey(e => e.ClienteId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<RepasseAoParceiro>(entity =>
        {
            entity.Property(e => e.Valor).HasPrecision(10, 2);
            entity.Property(e => e.Observacao).HasMaxLength(Services.LeadsComerciais.TamanhoMaximoObservacao);

            // A tela lê "os repasses deste parceiro" o tempo todo.
            entity.HasIndex(e => e.ParceiroId);

            // Restrict pela mesma razão do lead: repasse é registro de dinheiro que saiu, e
            // sumir junto com uma conta apagaria a prova de um pagamento já feito.
            entity.HasOne(e => e.Parceiro)
                .WithMany()
                .HasForeignKey(e => e.ParceiroId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<GrupoPrivado>(entity =>
        {
            // Restrict: não pode excluir um Clube/CategoriaPadrao que ainda esteja em uso por um
            // grupo (mesmo padrão de AvisoJogo — não são FKs de Jogador, então não entram no
            // conflito de múltiplos caminhos de cascade, mas ainda assim não fazem sentido cascatear).
            entity.HasOne(e => e.Clube)
                .WithMany()
                .HasForeignKey(e => e.ClubeId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.CategoriaPadrao)
                .WithMany()
                .HasForeignKey(e => e.CategoriaPadraoId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.Property(e => e.EnviarLembrete24h).HasDefaultValue(false);
        });
        modelBuilder.Entity<JogadorGrupo>(entity =>
        {
            entity.HasKey(e => new { e.JogadorId, e.GrupoId });

            entity.HasOne(e => e.GrupoPrivado)
                .WithMany()
                .HasForeignKey(e => e.GrupoId)
                .OnDelete(DeleteBehavior.Cascade);

            // Restrict aqui porque GrupoPrivado já faz cascade a partir de Jogador (Administrador) —
            // um segundo caminho direto de Jogador até JogadorGrupo causaria o mesmo conflito de
            // múltiplos caminhos de cascade já visto em JogoSemanal/CandidaturaParceiro/PalpitePartida.
            entity.HasOne(e => e.Jogador)
                .WithMany()
                .HasForeignKey(e => e.JogadorId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<TorneioOrganizador>()
        .HasKey(to => new { to.TorneioId, to.JogadorId });
        // Mesma chave do organizador: uma linha por (torneio, pessoa). Jogador em Restrict
        // pelo mesmo motivo das outras tabelas de vínculo — um segundo caminho de cascade a
        // partir de Jogador é o conflito já visto em JogoSemanal/CandidaturaParceiro.
        // A CAMISETA DE BRINDE, uma linha por (torneio, atleta): a PK composta segura "uma camiseta
        // por pessoa" sem C#. Jogador em Restrict, como nas outras tabelas de vínculo (segundo
        // caminho de cascade a partir de Jogador); Torneio em Cascade — a escolha não sobrevive
        // ao torneio.
        modelBuilder.Entity<CamisetaDoAtleta>(entity =>
        {
            entity.HasKey(c => new { c.TorneioId, c.JogadorId });
            entity.HasOne(c => c.Jogador)
                .WithMany()
                .HasForeignKey(c => c.JogadorId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(c => c.Torneio)
                .WithMany()
                .HasForeignKey(c => c.TorneioId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        // O SORTEIO DE BRINDES (Services/SorteioDeBrindes). Torneio em Cascade: o sorteio não
        // sobrevive ao torneio. Ganhador → Jogador em Restrict, a regra das tabelas de vínculo.
        modelBuilder.Entity<SorteioDoTorneio>(entity =>
        {
            entity.HasOne(s => s.Torneio)
                .WithMany()
                .HasForeignKey(s => s.TorneioId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(s => s.TorneioId);
        });
        modelBuilder.Entity<GanhadorDoSorteio>(entity =>
        {
            entity.HasKey(g => new { g.SorteioId, g.JogadorId });
            entity.HasOne(g => g.Sorteio)
                .WithMany(s => s.Ganhadores)
                .HasForeignKey(g => g.SorteioId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(g => g.Jogador)
                .WithMany()
                .HasForeignKey(g => g.JogadorId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<TorneioMarcador>(entity =>
        {
            entity.HasKey(tm => new { tm.TorneioId, tm.JogadorId });
            entity.HasOne(tm => tm.Jogador)
                .WithMany()
                .HasForeignKey(tm => tm.JogadorId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        // O CHECK-IN, uma linha por (torneio, pessoa). A PK composta é o que segura o clique
        // duplo no balcão — sem uma linha de C# pra isso. Jogador em Restrict pela mesma razão
        // das outras tabelas de vínculo: um segundo caminho de cascade a partir de Jogador é o
        // conflito já visto em JogoSemanal/CandidaturaParceiro. Torneio em Cascade porque a
        // presença não sobrevive ao torneio que a gerou.
        modelBuilder.Entity<PresencaNoJogo>(entity =>
        {
            entity.HasKey(p => new { p.PartidaId, p.JogadorId });
            entity.HasOne(p => p.Jogador)
                .WithMany()
                .HasForeignKey(p => p.JogadorId)
                .OnDelete(DeleteBehavior.Restrict);
            // ⚠️ Cascade: refazer a grade apaga partidas, e o check delas vai junto. Ver o
            // comentário do Models/PresencaNoJogo.
            entity.HasOne(p => p.Partida)
                .WithMany()
                .HasForeignKey(p => p.PartidaId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<Clube>(entity =>
        {
            // Restrict: apagar um Jogador não pode apagar o Clube que ele é dono — força
            // reatribuir o dono antes. Primeiro (e único) caminho de Jogador até Clube, sem
            // risco de conflito de múltiplos caminhos de cascade.
            entity.HasOne(e => e.Dono)
                .WithMany()
                .HasForeignKey(e => e.DonoId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ClubeAdministrador>(entity =>
        {
            entity.HasKey(e => new { e.ClubeId, e.JogadorId });

            entity.HasOne(e => e.Clube)
                .WithMany()
                .HasForeignKey(e => e.ClubeId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Jogador)
                .WithMany()
                .HasForeignKey(e => e.JogadorId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<AvisoRaqueteLivre>(entity =>
        {
            // Restrict: não é FK de Jogador, só não faz sentido cascatear (mesmo padrão de
            // AvisoJogo.Clube).
            entity.HasOne(e => e.Clube)
                .WithMany()
                .HasForeignKey(e => e.ClubeId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.Criador)
                .WithMany()
                .HasForeignKey(e => e.CriadorId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.Property(e => e.Preco).HasPrecision(18, 2);
        });
        modelBuilder.Entity<InscricaoRaqueteLivre>(entity =>
        {
            entity.HasKey(e => new { e.AvisoRaqueteLivreId, e.JogadorId });

            entity.HasOne(e => e.AvisoRaqueteLivre)
                .WithMany()
                .HasForeignKey(e => e.AvisoRaqueteLivreId)
                .OnDelete(DeleteBehavior.Cascade);

            // Restrict: Jogador já alcança essa tabela via Criador (Cascade) -> AvisoRaqueteLivre
            // (Cascade) -> InscricaoRaqueteLivre — um segundo caminho direto causaria o mesmo
            // conflito de múltiplos caminhos de cascade já visto em ConfirmacaoSessao/
            // JogadorGrupo/MensalidadeGrupo.
            entity.HasOne(e => e.Jogador)
                .WithMany()
                .HasForeignKey(e => e.JogadorId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<InscricaoAmericana>(entity =>
        {
            entity.HasOne(e => e.Categoria)
                .WithMany()
                .HasForeignKey(e => e.CategoriaId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Jogador)
                .WithMany()
                .HasForeignKey(e => e.JogadorId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<JogoAula>(entity =>
        {
            // LocalAula.ProfessorId já cascateia de Jogador — JogoAula tem 2 caminhos
            // candidatos (direto via Professor, indireto via LocalAula). Sigo o mesmo
            // precedente de Aula.cs: Professor cascateia, LocalAula/CategoriaPadrao restrict.
            entity.HasOne(e => e.Professor)
                .WithMany()
                .HasForeignKey(e => e.ProfessorId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.LocalAula)
                .WithMany()
                .HasForeignKey(e => e.LocalAulaId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.CategoriaPadrao)
                .WithMany()
                .HasForeignKey(e => e.CategoriaPadraoId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.Property(e => e.Preco).HasPrecision(18, 2);
        });
        modelBuilder.Entity<InscricaoJogoAula>(entity =>
        {
            entity.HasKey(e => new { e.JogoAulaId, e.JogadorId });

            entity.HasOne(e => e.JogoAula)
                .WithMany()
                .HasForeignKey(e => e.JogoAulaId)
                .OnDelete(DeleteBehavior.Cascade);

            // Restrict: JogoAula já cascateia de Jogador via Professor — segundo caminho
            // direto causaria o mesmo conflito de múltiplos caminhos de cascade.
            entity.HasOne(e => e.Jogador)
                .WithMany()
                .HasForeignKey(e => e.JogadorId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<SeguidorJogador>(entity =>
        {
            entity.HasKey(e => new { e.SeguidorId, e.SeguidoId });

            // Cascade: apagar minha conta remove minhas inscrições de "seguir".
            entity.HasOne(e => e.Seguidor)
                .WithMany()
                .HasForeignKey(e => e.SeguidorId)
                .OnDelete(DeleteBehavior.Cascade);

            // Restrict: primeira auto-referência intencionalmente cascateando em Jogador —
            // evita o mesmo conflito de múltiplos caminhos de cascade se Seguidor e Seguido
            // fossem os dois Cascade (Dupla.Jogador1/Jogador2 é legado com ClientSetNull,
            // não serve de precedente aqui).
            entity.HasOne(e => e.Seguido)
                .WithMany()
                .HasForeignKey(e => e.SeguidoId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<SeguidorTorneio>(entity =>
        {
            // A chave composta é o que impede seguir duas vezes: clicar de novo não pode
            // dobrar o aviso. Aqui isso pesa mais que no SeguidorJogador — um torneio grande
            // dispara um aviso POR INSCRIÇÃO, e a linha repetida dobraria a rajada inteira.
            entity.HasKey(e => new { e.TorneioId, e.JogadorId });

            // Cascade nos dois: torneio apagado e conta apagada devem levar junto o pedido de
            // ser avisado. São FKs pra tabelas DIFERENTES, então não existe aqui o conflito de
            // múltiplos caminhos que obrigou o SeguidorJogador a usar Restrict num dos lados.
            entity.HasOne(e => e.Torneio)
                .WithMany()
                .HasForeignKey(e => e.TorneioId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Jogador)
                .WithMany()
                .HasForeignKey(e => e.JogadorId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<Elogio>(entity =>
        {
            // UM elogio por pessoa: quem já elogiou alguém pode TROCAR a escolha, não somar
            // mais uma. Antes o índice incluía o Tipo, então uma pessoa só empilhava quantos
            // elogios quisesse no mesmo perfil e o contador virava "quem clica mais, pesa
            // mais" — a mesma razão pela qual AvaliacaoProfessor é uma por aluno.
            entity.HasIndex(e => new { e.DeJogadorId, e.ParaJogadorId }).IsUnique();

            // Mesmo raciocínio do SeguidorJogador: dois FKs pra Jogador, um Cascade e outro
            // Restrict, pra evitar o conflito de múltiplos caminhos de cascade.
            entity.HasOne(e => e.DeJogador)
                .WithMany()
                .HasForeignKey(e => e.DeJogadorId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.ParaJogador)
                .WithMany()
                .HasForeignKey(e => e.ParaJogadorId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<SeguidorDePartida>(entity =>
        {
            // Um jogador segue um jogo UMA vez — clicar de novo é o botão de "Seguindo" (o
            // toggle já esconde o "Seguir" nesse estado), mas um clique duplo ou duas abas não
            // podem virar duas linhas mandando o mesmo aviso duas vezes.
            entity.HasIndex(e => new { e.JogadorId, e.PartidaId }).IsUnique();

            // Só um FK aqui (diferente do Elogio): apagar o jogador ou a partida não deixa
            // rastro nenhum que precise sobreviver — a linha é só "quero o próximo tique".
            entity.HasOne(e => e.Jogador)
                .WithMany()
                .HasForeignKey(e => e.JogadorId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Partida)
                .WithMany()
                .HasForeignKey(e => e.PartidaId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<VotoDeMvp>(entity =>
        {
            // UM VOTO POR PESSOA POR TORNEIO, garantido pelo BANCO.
            //
            // ⚠️ A checagem em C# ("já votou?") não basta e não é redundância: dois POSTs
            // simultâneos — o clique duplo no celular lento é o caso comum — passam os dois
            // pela consulta antes de qualquer um gravar, e a pessoa vota duas vezes sem
            // trapacear de propósito. Aqui a segunda gravação simplesmente não acontece.
            //
            // Mesma régua do Elogio: quem já votou pode TROCAR a escolha (o serviço atualiza a
            // linha), nunca somar outra.
            //
            // ⚠️ DESDE 13/10/2026 A TRAVA É POR CÉDULA (`Naipe`): um voto no MVP Feminino e um no
            // Masculino, cada um trocável, nunca dois no mesmo. Na cédula única o naipe é vazio
            // pra todo mundo e a regra continua exatamente a de antes.
            entity.HasIndex(v => new { v.TorneioId, v.VotanteId, v.Naipe }).IsUnique();
            entity.Property(v => v.Naipe).HasMaxLength(10).HasDefaultValue("");

            // Torneio apagado leva os votos junto: a votação não existe fora dele.
            entity.HasOne(v => v.Torneio)
                .WithMany()
                .HasForeignKey(v => v.TorneioId)
                .OnDelete(DeleteBehavior.Cascade);

            // ⚠️ Os DOIS lados de Jogador em Restrict, e não um Cascade como no Elogio: aqui já
            // existe um caminho de cascade pelo Torneio, e um segundo por Jogador criaria os
            // "múltiplos caminhos" que o Postgres recusa. Restrict é a resposta certa de
            // qualquer forma — apagar conta é bloqueado pelo banco desde sempre (ver
            // Jogador.ExcluidoEm: a exclusão raspa os dados, não remove a linha).
            entity.HasOne(v => v.Votante)
                .WithMany()
                .HasForeignKey(v => v.VotanteId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(v => v.Candidato)
                .WithMany()
                .HasForeignKey(v => v.CandidatoId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ChamadoDoMural>(entity =>
        {
            // UM CHAMADO POR PESSOA POR INSCRIÇÃO — o anti-spam mora no banco, como o voto
            // de MVP: dois cliques simultâneos passam os dois pela checagem em C#.
            entity.HasIndex(c => new { c.DuplaId, c.CandidatoId }).IsUnique();

            // A dupla saiu (desistiu, virou completa e foi apagada): os chamados morrem junto.
            entity.HasOne(c => c.Dupla)
                .WithMany()
                .HasForeignKey(c => c.DuplaId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(c => c.Candidato)
                .WithMany()
                .HasForeignKey(c => c.CandidatoId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AvaliacaoDoTorneio>(entity =>
        {
            // UMA RESPOSTA POR PESSOA POR TORNEIO — o mesmo arranjo do voto de MVP logo acima,
            // e pelo mesmo motivo: o clique duplo no celular passa duas vezes pela checagem em
            // C# antes de qualquer gravação. O banco segura a segunda.
            entity.HasIndex(a => new { a.TorneioId, a.JogadorId }).IsUnique();

            // O mesmo número da régua de tela e da checagem do serviço
            // (EnqueteDoTorneio.TamanhoMaximoDoComentario). O Postgres não trunca `varchar` —
            // ele RECUSA —, então o texto colado de um WhatsApp comprido derrubaria o POST em
            // 500 se só a tela segurasse (a lição do LimitesDeTexto).
            entity.Property(a => a.ComentarioClube).HasMaxLength(600);
            entity.Property(a => a.ComentarioOrganizacao).HasMaxLength(600);

            entity.HasOne(a => a.Torneio)
                .WithMany()
                .HasForeignKey(a => a.TorneioId)
                .OnDelete(DeleteBehavior.Cascade);

            // Restrict, não Cascade: o cascade já desce pelo Torneio, e um segundo caminho por
            // Jogador criaria os "múltiplos caminhos" que o Postgres recusa.
            entity.HasOne(a => a.Jogador)
                .WithMany()
                .HasForeignKey(a => a.JogadorId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<FeedbackSite>(entity =>
        {
            // A origem é opcional e o vínculo é FRACO de propósito: apagar um torneio não pode
            // levar junto o que a pessoa achou do Padelizou — o texto continua valendo, só
            // deixa de ter de onde veio. Por isso SetNull, e não Cascade.
            entity.HasOne(f => f.Torneio)
                .WithMany()
                .HasForeignKey(f => f.TorneioId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<ConfiguracaoDoSistema>(entity =>
        {
            // A chave É a identidade da linha: duas linhas pra mesma chave fariam a leitura
            // depender de qual vem primeiro, e o valor "certo" mudaria sem ninguém mexer.
            entity.HasIndex(c => c.Chave).IsUnique();
            entity.Property(c => c.Chave).HasMaxLength(80);
            entity.Property(c => c.Valor).HasMaxLength(400);
        });
        modelBuilder.Entity<ErroDoSistema>(entity =>
        {
            // A janela de silêncio pergunta "quando foi o último AVISO deste erro?" — e essa
            // consulta roda dentro do tratamento de um erro, onde lentidão dobraria o estrago.
            entity.HasIndex(e => new { e.Tipo, e.Caminho, e.AvisoEnviado, e.QuandoEm });
            // A listagem do admin e a limpeza dos antigos varrem por data.
            entity.HasIndex(e => e.QuandoEm);
        });
        modelBuilder.Entity<HistoricoDePadelimetro>(entity =>
        {
            // O extrato de um jogador se consulta inteiro e em ordem — é o gráfico do perfil.
            entity.HasIndex(h => new { h.JogadorId, h.CriadoEm });

            // UMA linha de campanha por (categoria, jogador) — garantido pelo BANCO.
            // O guard do AplicarCampanhaAsync é check-then-act: duas finalizações
            // simultâneas da mesma final (clique + fila offline em paralelo) leem "sem
            // linhas" as duas e aplicariam em dobro. Com o índice, a segunda estoura no
            // SaveChanges e cai no try/catch do gancho — e o replay segue funcionando,
            // porque ele também só cria uma linha por jogador por categoria.
            entity.HasIndex(h => new { h.CategoriaId, h.JogadorId })
                .IsUnique()
                .HasFilter("\"CategoriaId\" IS NOT NULL");

            // Jogador Restrict (a linha de Jogador nunca é apagada de verdade — LGPD raspa
            // os dados e mantém a linha); a partida Cascade: sumiu o jogo, sai a linha do
            // extrato, e o replay reacerta o total.
            entity.HasOne(h => h.Jogador)
                .WithMany()
                .HasForeignKey(h => h.JogadorId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(h => h.Partida)
                .WithMany()
                .HasForeignKey(h => h.PartidaId)
                .OnDelete(DeleteBehavior.Cascade);

            // A linha de CAMPANHA aponta pra categoria. ClientCascade, e não Cascade: a
            // categoria já cascateia pra Partida, que cascateia pra cá — um segundo caminho
            // de cascade no banco é o que motores como o SQL Server recusam. No cliente dá no mesmo (a
            // categoria só é removível sem inscritos, logo sem campanha), e o replay
            // reacerta qualquer sobra.
            entity.HasOne(h => h.Categoria)
                .WithMany()
                .HasForeignKey(h => h.CategoriaId)
                .OnDelete(DeleteBehavior.ClientCascade);
        });
        modelBuilder.Entity<AnotacaoAula>(entity =>
        {
            // Apagar a aula leva as anotações junto (são sobre ela); o autor fica Restrict —
            // mesmo raciocínio do Elogio: dois caminhos de cascade pra Jogador conflitam.
            entity.HasOne(a => a.Aula)
                .WithMany()
                .HasForeignKey(a => a.AulaId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(a => a.Autor)
                .WithMany()
                .HasForeignKey(a => a.AutorId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<FundamentoDoProfessor>(entity =>
        {
            // A régua é lida inteira e em ordem toda vez que o professor abre uma ficha.
            entity.HasIndex(f => new { f.ProfessorId, f.Modulo, f.Ordem });

            entity.HasOne(f => f.Professor)
                .WithMany()
                .HasForeignKey(f => f.ProfessorId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<AvaliacaoDeAluno>(entity =>
        {
            // As duas consultas que existem: "as fichas deste aluno comigo" (professor) e
            // "as fichas que me liberaram" (aluno).
            entity.HasIndex(a => new { a.ProfessorId, a.AlunoId, a.CriadoEm });
            entity.HasIndex(a => new { a.AlunoId, a.VisivelParaAluno });

            // Mesmo raciocínio do Elogio e da AvaliacaoProfessor: dois FKs pra Jogador, só um
            // pode ser Cascade, senão dá conflito de múltiplos caminhos.
            entity.HasOne(a => a.Professor)
                .WithMany()
                .HasForeignKey(a => a.ProfessorId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(a => a.Aluno)
                .WithMany()
                .HasForeignKey(a => a.AlunoId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<NotaDeFundamento>(entity =>
        {
            // Uma nota por fundamento em cada ficha — a segunda seria duas verdades sobre o
            // mesmo golpe no mesmo dia, e a evolução não saberia qual ler.
            entity.HasIndex(n => new { n.AvaliacaoDeAlunoId, n.FundamentoDoProfessorId }).IsUnique();

            entity.HasOne(n => n.Avaliacao)
                .WithMany(a => a.Notas)
                .HasForeignKey(n => n.AvaliacaoDeAlunoId)
                .OnDelete(DeleteBehavior.Cascade);

            // Restrict no fundamento: tirar um item da régua NÃO pode apagar a nota que o
            // aluno já levou. Por isso remover desativa (Ativo=false) em vez de excluir.
            entity.HasOne(n => n.Fundamento)
                .WithMany()
                .HasForeignKey(n => n.FundamentoDoProfessorId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<AvaliacaoProfessor>(entity =>
        {
            // Um aluno tem UMA avaliação por professor — reavaliar edita a mesma linha,
            // senão a média viraria "quem escreve mais, pesa mais".
            entity.HasIndex(e => new { e.AlunoId, e.ProfessorId }).IsUnique();

            // Mesmo raciocínio do Elogio: dois FKs pra Jogador, um Cascade e outro
            // Restrict, pra evitar conflito de múltiplos caminhos de cascade.
            entity.HasOne(e => e.Aluno)
                .WithMany()
                .HasForeignKey(e => e.AlunoId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Professor)
                .WithMany()
                .HasForeignKey(e => e.ProfessorId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ComentarioPerfil>(entity =>
        {
            // UM comentário por pessoa em cada perfil — comentar de novo EDITA o mesmo texto.
            // Mesma regra do Elogio: sem isso, um perfil vira mural de quem escreve mais.
            entity.HasIndex(e => new { e.AutorId, e.PerfilId }).IsUnique();

            // Mesmo raciocínio do Elogio/SeguidorJogador: dois FKs pra Jogador, um Cascade e
            // outro Restrict, pra evitar o conflito de múltiplos caminhos de cascade.
            entity.HasOne(e => e.Autor)
                .WithMany()
                .HasForeignKey(e => e.AutorId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Perfil)
                .WithMany()
                .HasForeignKey(e => e.PerfilId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<CurtidaDoComentario>(entity =>
        {
            // UMA curtida por pessoa em cada comentário — mesma régua do Elogio.
            entity.HasIndex(e => new { e.ComentarioId, e.JogadorId }).IsUnique();

            // ⚠️ OS DOIS EM CASCADE, e não é o conflito do Elogio/ComentarioPerfil (que é
            // sobre DUAS FKs da MESMA entidade indo pro MESMO Jogador). Aqui as FKs vão pra
            // tabelas DIFERENTES (ComentarioPerfil e Jogador) e convergem em
            // CurtidaDoComentario por caminhos independentes — a mesma forma de
            // BloqueioDoRanking, e o Postgres lida com caminho múltiplo de cascade sem
            // reclamar (o conflito é coisa do SQL Server). Apagar o comentário apaga as
            // curtidas dele; apagar a conta de quem curtiu apaga as curtidas que ela deu.
            entity.HasOne(e => e.Comentario)
                .WithMany(c => c.Curtidas)
                .HasForeignKey(e => e.ComentarioId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Jogador)
                .WithMany()
                .HasForeignKey(e => e.JogadorId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<BloqueioDoRanking>(entity =>
        {
            // UMA linha por pessoa em cada categoria. Tentar de novo ATUALIZA a mesma linha em
            // vez de somar outra — foi exatamente assim que a tabela de Elogios cresceu debaixo
            // da consulta em produção, e aqui seria pior: a fila do organizador encheria de
            // repetições da mesma pessoa e ele decidiria a mesma coisa cinco vezes.
            entity.HasIndex(e => new { e.CategoriaId, e.Cpf }).IsUnique();

            // Os dois em Cascade de propósito. O caminho Torneio → Categoria → Bloqueio já
            // existe, então um Restrict no TorneioId travaria a exclusão do torneio; e o
            // Postgres lida com caminho múltiplo de cascade sem reclamar (o conflito é coisa
            // do SQL Server).
            entity.HasOne(e => e.Torneio)
                .WithMany()
                .HasForeignKey(e => e.TorneioId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Categoria)
                .WithMany()
                .HasForeignKey(e => e.CategoriaId)
                .OnDelete(DeleteBehavior.Cascade);

            // Quem decidiu pode apagar a própria conta depois (LGPD, ver Services/ExclusaoDeConta).
            // A decisão continua valendo — o que se perde é só o nome de quem a tomou.
            entity.HasOne(e => e.DecididoPor)
                .WithMany()
                .HasForeignKey(e => e.DecididoPorId)
                .OnDelete(DeleteBehavior.SetNull);
        });
        modelBuilder.Entity<ConsultaAoRankingRs>(entity =>
        {
            // UMA linha por pessoa em cada categoria, igual ao BloqueioDoRanking: quem tenta
            // se inscrever cinco vezes é uma pessoa consultada, não cinco.
            entity.HasIndex(e => new { e.CategoriaId, e.Cpf }).IsUnique();

            // A tela lê "as consultas deste torneio" o tempo todo — sem isto, todo carregamento
            // do relatório varre a tabela inteira.
            entity.HasIndex(e => e.TorneioId);

            // Cascade nos dois pelo mesmo motivo do BloqueioDoRanking: o caminho
            // Torneio → Categoria → Consulta já existe, e Restrict aqui travaria a exclusão
            // do torneio. O Postgres aceita caminho múltiplo de cascade sem reclamar.
            entity.HasOne(e => e.Torneio)
                .WithMany()
                .HasForeignKey(e => e.TorneioId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Categoria)
                .WithMany()
                .HasForeignKey(e => e.CategoriaId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<Clube>(entity =>
        {
            entity.HasOne(e => e.Cidade)
                .WithMany()
                .HasForeignKey(e => e.CidadeId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<QuadraClube>(entity =>
        {
            entity.HasOne(e => e.Clube)
                .WithMany()
                .HasForeignKey(e => e.ClubeId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // ---- Bar do clube ----
        //
        // Os campos *PorId (AbertaPorId, LancadoPorId, CanceladoPorId...) NÃO têm navegação e
        // por isso não viram chave estrangeira: são carimbo de auditoria, e nenhum deles pode
        // impedir que uma conta seja excluída depois (LGPD). Mesmo precedente de
        // ComentarioPerfil.DenunciadoPorId.
        modelBuilder.Entity<ProdutoBar>(entity =>
        {
            entity.HasOne(e => e.Clube)
                .WithMany()
                .HasForeignKey(e => e.ClubeId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(e => new { e.ClubeId, e.Ativo });
        });

        modelBuilder.Entity<Comanda>(entity =>
        {
            entity.HasOne(e => e.Clube)
                .WithMany()
                .HasForeignKey(e => e.ClubeId)
                .OnDelete(DeleteBehavior.Cascade);

            // SetNull, não Cascade: sumir com a conta do jogador não pode levar junto a venda
            // do bar — o dinheiro entrou e o dono precisa continuar vendo isso no caixa. O
            // NomeCliente fica, e é por isso que ele é sempre preenchido mesmo quando veio de
            // um cadastro. (Precedente doloroso: o TRUNCATE CASCADE que apagou conta real.)
            entity.HasOne(e => e.Jogador)
                .WithMany()
                .HasForeignKey(e => e.JogadorId)
                .OnDelete(DeleteBehavior.SetNull);

            // Mesma razão: cancelar/apagar uma reserva não apaga o consumo do bar dela.
            entity.HasOne(e => e.MarcacaoJogo)
                .WithMany()
                .HasForeignKey(e => e.MarcacaoJogoId)
                .OnDelete(DeleteBehavior.SetNull);

            // Duas "comanda 7" no mesmo dia e no mesmo clube é confusão na hora de cobrar.
            // Com dois tablets no balcão isso acontece de verdade — o índice transforma a
            // corrida num erro que dá pra tratar (tenta o próximo número) em vez de num
            // número repetido que ninguém percebe.
            entity.HasIndex(e => new { e.ClubeId, e.DiaReferencia, e.Numero }).IsUnique();

            // A busca do balcão é sempre "as comandas abertas deste clube".
            entity.HasIndex(e => new { e.ClubeId, e.Status });
        });

        modelBuilder.Entity<ItemComanda>(entity =>
        {
            entity.HasOne(e => e.Comanda)
                .WithMany(c => c.Itens)
                .HasForeignKey(e => e.ComandaId)
                .OnDelete(DeleteBehavior.Cascade);

            // Restrict: produto que já foi vendido não pode ser apagado por baixo da comanda.
            // A tela nem oferece apagar — oferece INATIVAR, que é o certo (ProdutoBar.Ativo).
            entity.HasOne(e => e.ProdutoBar)
                .WithMany()
                .HasForeignKey(e => e.ProdutoBarId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CaixaDoDia>(entity =>
        {
            entity.HasOne(e => e.Clube)
                .WithMany()
                .HasForeignKey(e => e.ClubeId)
                .OnDelete(DeleteBehavior.Cascade);

            // Um caixa por clube por dia — abrir o segundo é sempre engano.
            entity.HasIndex(e => new { e.ClubeId, e.Dia }).IsUnique();
        });

        modelBuilder.Entity<MovimentoEstoque>(entity =>
        {
            // Cascade: apagar o produto (coisa que a tela não oferece — ela INATIVA) levaria
            // junto o histórico dele, que só faz sentido junto.
            entity.HasOne(e => e.ProdutoBar)
                .WithMany()
                .HasForeignKey(e => e.ProdutoBarId)
                .OnDelete(DeleteBehavior.Cascade);

            // O saldo é sempre "todos os movimentos deste produto".
            entity.HasIndex(e => new { e.ProdutoBarId, e.CriadoEm });

            // Cancelar um item da comanda procura a baixa dele por aqui pra devolver a
            // unidade ao estoque.
            entity.HasIndex(e => e.ItemComandaId);
        });

        modelBuilder.Entity<LancamentoFinanceiro>(entity =>
        {
            entity.HasOne(e => e.Clube)
                .WithMany()
                .HasForeignKey(e => e.ClubeId)
                .OnDelete(DeleteBehavior.Cascade);

            // A tela abre sempre no que está em aberto, ordenado por vencimento.
            entity.HasIndex(e => new { e.ClubeId, e.QuitadoEm, e.Vencimento });
        });
        modelBuilder.Entity<HorarioMarcacaoDisponivel>(entity =>
        {
            // Restrict em Clube: Clube alcançaria essa tabela por 2 caminhos (direto via
            // ClubeId, indireto via QuadraClube) — mesmo conflito de múltiplos caminhos de
            // cascade já visto com Jogador como raiz, aqui com Clube. QuadraClube cascateia
            // (primeiro/único caminho por ali), mesmo precedente de HorarioDisponivel
            // (ProfessorId Restrict, LocalAulaId Cascade).
            entity.HasOne(e => e.Clube)
                .WithMany()
                .HasForeignKey(e => e.ClubeId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.QuadraClube)
                .WithMany()
                .HasForeignKey(e => e.QuadraClubeId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<MarcacaoJogo>(entity =>
        {
            // Mesmo motivo do bloco acima: Restrict em Clube, Cascade em QuadraClube.
            entity.HasOne(e => e.Clube)
                .WithMany()
                .HasForeignKey(e => e.ClubeId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.QuadraClube)
                .WithMany()
                .HasForeignKey(e => e.QuadraClubeId)
                .OnDelete(DeleteBehavior.Cascade);

            // Cascade: único caminho a partir de Jogador (Clube.DonoId é Restrict, não
            // cascateia a partir de Jogador) — apagar a conta remove as marcações da pessoa.
            entity.HasOne(e => e.Jogador)
                .WithMany()
                .HasForeignKey(e => e.JogadorId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<JogadorCidade>(entity =>
        {
            entity.HasKey(e => new { e.JogadorId, e.CidadeId });

            entity.HasOne(e => e.Jogador)
                .WithMany(j => j.JogadorCidades)
                .HasForeignKey(e => e.JogadorId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Cidade)
                .WithMany()
                .HasForeignKey(e => e.CidadeId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<Categoria>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PK__Categori__3214EC079FE58FF8");

            entity.Property(e => e.Codigo)
                .HasMaxLength(50)
                .IsUnicode(false);
            entity.Property(e => e.Nome)
                .HasMaxLength(50)
                .IsUnicode(false);

            entity.HasOne(d => d.Torneio).WithMany(p => p.Categorias)
                .HasForeignKey(d => d.TorneioId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__Categoria__Torne__5165187F");

            // Treta (TRETA.md): ligações da DTN. SetNull: apagar o módulo ou o par não
            // pode travar nem levar junto a categoria que só apontava pra eles.
            entity.HasOne(d => d.CategoriaDeOrigem).WithMany()
                .HasForeignKey(d => d.CategoriaDeOrigemId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(d => d.ParDaFinalissima).WithMany()
                .HasForeignKey(d => d.ParDaFinalissimaId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(d => d.TrofeuDtnJogador).WithMany()
                .HasForeignKey(d => d.TrofeuDtnJogadorId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        // A quadra preferida de cada categoria. Chave composta: a linha É o par, e um Id
        // próprio só daria margem a gravar a mesma escolha duas vezes.
        //
        // Cascade nas duas pontas de propósito, e aqui isso é seguro: são dois caminhos até o
        // Torneio (por Categoria e por Quadra), o que o SQL Server recusaria — mas o banco é
        // Postgres, que resolve os dois. E é o comportamento certo: preferência não tem vida
        // própria. Quadra apagada na edição (o organizador baixou de 5 pra 3) leva junto as
        // escolhas que apontavam pra ela, senão a grade tentaria mandar jogo pra uma quadra
        // que não existe mais.
        // A reserva de horário de um jogo previsto (Models/ReservaDeHorario). A chave é a tripla
        // com que a prévia numera o jogo; reservar de novo o mesmo jogo é atualizar, nunca uma
        // segunda linha. Cascade: apagar a categoria leva as reservas dela — não há jogo pra
        // esperar por elas.
        modelBuilder.Entity<ReservaDeHorario>(entity =>
        {
            entity.HasKey(e => new { e.CategoriaId, e.Fase, e.Numero });

            entity.HasOne(e => e.Categoria)
                .WithMany()
                .HasForeignKey(e => e.CategoriaId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<QuadraDaCategoria>(entity =>
        {
            entity.HasKey(e => new { e.CategoriaId, e.QuadraId });

            entity.HasOne(e => e.Categoria)
                .WithMany()
                .HasForeignKey(e => e.CategoriaId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Quadra)
                .WithMany()
                .HasForeignKey(e => e.QuadraId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Dupla>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PK__Dupla__3214EC07E192F96C");

            entity.ToTable("Dupla");

            entity.Property(e => e.Codigo)
                .HasMaxLength(50)
                .IsUnicode(false);

            entity.HasOne(d => d.Categoria).WithMany(p => p.Duplas)
                .HasForeignKey(d => d.CategoriaId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__Dupla__Categoria__571DF1D5");

            entity.HasOne(d => d.Jogador1).WithMany(p => p.DuplaJogador1s)
                .HasForeignKey(d => d.Jogador1Id)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__Dupla__Jogador1I__5812160E");

            entity.HasOne(d => d.Jogador2).WithMany(p => p.DuplaJogador2s)
                .HasForeignKey(d => d.Jogador2Id)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__Dupla__Jogador2I__59063A47");
        });

        // ── POR QUE ESSA VAGA ABRIU (25/09/2026) ─────────────────────────────────────────
        modelBuilder.Entity<SaidaDoTorneio>(entity =>
        {
            // ⚠️ CASCADE no TORNEIO, e só nele. Torneio apagado leva o histórico junto (ele não
            // significa nada sem o torneio), mas nem a categoria nem os jogadores levam: a
            // categoria pode ser apagada no meio da vida do torneio, e Jogador já tem caminho de
            // cascade demais — ver o comentário do modelo e o do InscritoPorOutro.
            entity.HasOne(e => e.Torneio)
                .WithMany()
                .HasForeignKey(e => e.TorneioId)
                .OnDelete(DeleteBehavior.Cascade);

            // A tela do organizador abre por torneio, do mais recente pro mais antigo.
            entity.HasIndex(e => new { e.TorneioId, e.SaiuEm });
        });

        // ── "VOCÊ FOI INSCRITO POR ALGUÉM" (16/09/2026) ──────────────────────────────────
        modelBuilder.Entity<InscritoPorOutro>(entity =>
        {
            // Uma pergunta por pessoa por inscrição. A chave composta é a regra (ver o
            // comentário do modelo), e é ela que segura o POST repetido.
            entity.HasKey(e => new { e.DuplaId, e.JogadorId });

            // ⚠️ CASCADE na Dupla: a pergunta não sobrevive à inscrição que a gerou. Sem isto,
            // remover a inscrição (desistência dos dois, organizador tirando a dupla, faxina
            // de não pagos) deixaria linha órfã apontando pro que não existe — e o dia em que
            // um id fosse reusado, a faixa voltaria na inscrição errada.
            entity.HasOne(e => e.Dupla)
                .WithMany()
                .HasForeignKey(e => e.DuplaId)
                .OnDelete(DeleteBehavior.Cascade);

            // Restrict no Jogador, como nas outras tabelas de vínculo daqui: um segundo
            // caminho de cascade a partir de Jogador é o conflito já visto em
            // JogoSemanal/CandidaturaParceiro. Conta excluída pela LGPD é ANONIMIZADA, nunca
            // apagada (Services/ExclusaoDeConta), então isto não trava ninguém.
            entity.HasOne(e => e.Jogador)
                .WithMany()
                .HasForeignKey(e => e.JogadorId)
                .OnDelete(DeleteBehavior.Restrict);

            // A faixa da tela do torneio pergunta "o que existe PRA MIM?" — leitura por
            // jogador, que a PK (começando por DuplaId) não serve.
            entity.HasIndex(e => e.JogadorId);
        });

        modelBuilder.Entity<Jogador>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PK__Jogador__3214EC07E9B77CE2");

            entity.ToTable("Jogador");

            entity.HasIndex(e => e.Cpf, "UQ__Jogador__C1F897318C6002EF").IsUnique();

            entity.HasIndex(e => e.AgendaFeedToken).IsUnique();

            entity.HasIndex(e => e.Login).IsUnique();

            entity.Property(e => e.Codigo)
                .HasMaxLength(50)
                .IsUnicode(false);
            entity.Property(e => e.Cpf)
                .HasMaxLength(11)
                .IsUnicode(false)
                .HasColumnName("CPF");
            entity.Property(e => e.Login)
                .HasMaxLength(30)
                .IsUnicode(false);
            entity.Property(e => e.Nome)
                .HasMaxLength(100)
                .IsUnicode(false);
            entity.Property(e => e.AceitaConvitesJogo).HasDefaultValue(true);
        });

        modelBuilder.Entity<Partida>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PK__Partida__3214EC0755DC2078");

            entity.Property(e => e.Codigo)
                .HasMaxLength(50)
                .IsUnicode(false);
            // ⚠️ SEM `HasDefaultValue(0)` NAS COLUNAS DE PLACAR (13/09/2026). As quatro são
            // NULÁVEIS e o robô não escreve placar ao criar a partida — com o DEFAULT, o jogo
            // nascia 0 x 0 no Postgres e a chave mostrava placar de jogo que não começou
            // (🗣️ Felipe: *"Aqui esta aparecendo placar que ainda não comecou"*).
            //
            // `null` já era o "sem placar" do resto do sistema: `DesfazerDoJogo` zera pra null,
            // `QuemVenceu.MotivoParaNaoFinalizar` e o `PadelimetroService` testam contra null.
            // Com o DEFAULT, aquele guarda do QuemVenceu nascia morto — `0 != null`.
            //
            // ⚠️ A suíte NÃO pega a volta disto por comportamento: o EF InMemory ignora
            // `HasDefaultValue`. Quem segura é `PlacarNaoNasceZeradoTests`, na anotação.

            // ⚠️ DUAS PARTIDAS NÃO PODEM SER A MESMA "Semifinal 2" — e quem impede é o BANCO,
            // não um `if` em C# (degrau 4 da escada do CLAUDE.md). Dois encerramentos quase
            // simultâneos, ou o organizador reabrindo e refinalizando o mesmo jogo, chamam o
            // robô duas vezes; antes o guarda era um contador lido antes do INSERT, que é
            // exatamente a forma que uma corrida atravessa.
            //
            // ⚠️ NULO NÃO CONFLITA NO POSTGRES, e é isso que deixa o índice conviver com o
            // acervo: todo jogo criado antes de 13/09/2026 tem `NumeroNaFase` nulo, e vários
            // nulos na mesma fase são permitidos.
            entity.HasIndex(e => new { e.CategoriaId, e.Fase, e.NumeroNaFase })
                .IsUnique()
                .HasDatabaseName("IX_Partida_Categoria_Fase_Numero");

            entity.HasOne(d => d.Categoria).WithMany(p => p.Partidas)
                .HasForeignKey(d => d.CategoriaId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__Partida__Categor__5FB337D6");

            entity.HasOne(d => d.Dupla1).WithMany(p => p.PartidasDupla1)
                .HasForeignKey(d => d.Dupla1Id)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__Partida__Dupla1I__60A75C0F");

            entity.HasOne(d => d.Dupla2).WithMany(p => p.PartidasDupla2)
                .HasForeignKey(d => d.Dupla2Id)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__Partida__Dupla2I__619B8048");
        });

        modelBuilder.Entity<Torneio>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PK__Torneio__3214EC072B430D79");

            entity.ToTable("Torneio");

            entity.HasIndex(e => e.Codigo, "UQ__Torneio__06370DAC1187A52A").IsUnique();

            entity.Property(e => e.Codigo)
                .HasMaxLength(50)
                .IsUnicode(false);
            entity.Property(e => e.Nome)
                .HasMaxLength(150)
                .IsUnicode(false);

            // A raiz da série de edições (Services/DuplicacaoDeTorneio). SetNull, não Cascade:
            // apagar o torneio original não pode levar as edições seguintes junto — elas só
            // perdem o vínculo e viram torneios soltos, que é o que sempre foram por dentro.
            entity.HasOne<Torneio>()
                .WithMany()
                .HasForeignKey(e => e.TorneioOrigemId)
                .OnDelete(DeleteBehavior.SetNull);

            // O time que TRANCA a inscrição (ver Torneio.TimeExclusivoId).
            //
            // ⚠️ Restrict, e NÃO SetNull como os outros dois vínculos com Time (Jogador.TimeId e
            // Dupla.TimeId). Lá o time é enfeite — some o escudo e a vida segue. Aqui ele é a
            // TRAVA: apagar o time com SetNull destrancaria a inscrição de um torneio fechado
            // sem uma linha de aviso, e a próxima pessoa de fora entraria normalmente. O
            // AdminController.ExcluirTime confere isto antes e explica; o Restrict é a rede
            // embaixo, pra nenhum caminho novo repetir o buraco calado.
            entity.HasOne(e => e.TimeExclusivo)
                .WithMany()
                .HasForeignKey(e => e.TimeExclusivoId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Aula>(entity =>
        {
            entity.Property(e => e.Preco).HasPrecision(18, 2);
            entity.HasIndex(e => e.TokenConfirmacao).IsUnique();
            entity.Property(e => e.NomeAlunoAvulso).HasMaxLength(100);
            entity.Property(e => e.TelefoneAlunoAvulso).HasMaxLength(20);
            entity.Property(e => e.Esporte).HasMaxLength(20);

            entity.HasOne(a => a.LocalAula)
                .WithMany()
                .HasForeignKey(a => a.LocalAulaId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(a => a.Aluno)
                .WithMany(p => p.AulasRecebidas)
                .HasForeignKey(a => a.AlunoId)
                .IsRequired(false)
                .HasConstraintName("FK__Aula__AlunoId__114A936A");

            // A aula que esta repõe (ver Services/Reposicao). Restrict de propósito: apagar a
            // aula original com uma reposição já marcada deixaria na agenda uma aula de R$ 0
            // sem explicação nenhuma. O banco recusa, e o professor apaga a reposição antes.
            entity.HasOne(a => a.RecuperaAula)
                .WithMany()
                .HasForeignKey(a => a.RecuperaAulaId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<LocalAula>(entity =>
        {
            entity.Property(e => e.PrecoPadrao).HasPrecision(18, 2);
            entity.Property(e => e.CustoPorAula).HasPrecision(18, 2);

            entity.HasOne(l => l.Professor)
                .WithMany()
                .HasForeignKey(l => l.ProfessorId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PrecoDeAluno>(entity =>
        {
            entity.Property(e => e.Preco).HasPrecision(18, 2);
            entity.Property(e => e.NomeAvulso).HasMaxLength(100);
            entity.Property(e => e.Observacao).HasMaxLength(200);

            // Cascade pelo professor: o acordo é dele e não sobrevive à conta dele. O aluno
            // é Restrict porque são dois caminhos até Jogador — o mesmo conflito de sempre —
            // e porque apagar a conta do aluno não deve apagar o que o professor combinou.
            entity.HasOne(e => e.Professor)
                .WithMany()
                .HasForeignKey(e => e.ProfessorId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Aluno)
                .WithMany()
                .HasForeignKey(e => e.AlunoId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);

            // Um professor procura o preço pelos alunos dele o tempo todo (abrir o painel,
            // abrir a tela de marcar aula).
            entity.HasIndex(e => e.ProfessorId);
        });

        // Ver Models/PagamentoManualDoJogador: a PK composta segura o clique duplo, e a marca
        // morre junto com a inscrição. Sem FK pro Jogador de propósito — a marca é da inscrição,
        // e a conta apagada (LGPD) não pode travar a exclusão.
        // Ver Models/HorarioDaDupla. Morre com a inscrição; AUTO-INCLUÍDA porque quem a lê
        // (JanelasDeImpedimento.Da, ConcentracaoDeJogos.Da) recebe a Dupla pronta, de uma dúzia de
        // consultas diferentes — e Include esquecido aqui é restrição que some calada.
        modelBuilder.Entity<HorarioDaDupla>(entity =>
        {
            entity.HasOne(e => e.Dupla)
                .WithMany(d => d.HorariosDoOrganizador)
                .HasForeignKey(e => e.DuplaId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => e.DuplaId);
        });
        modelBuilder.Entity<Dupla>().Navigation(d => d.HorariosDoOrganizador).AutoInclude();

        // O JOGO SEMPRE TRAZ A CATEGORIA (01/12/2026): a categoria pode ter regra própria de games
        // (Categoria.GamesGruposProprio...), e o FormatoDaPartida.De(torneio, partida) a lê do jogo.
        // Sem isto, um jogo lido sem Include cairia calado no formato do torneio — a Mesa deixaria
        // marcar até 9 numa categoria de 4. São ~25 chamadores; um Include esquecido em qualquer um
        // seria esse defeito. (CategoriaComRegraPropriaTests.Jogo_lido_do_banco_traz_a_categoria_sozinho)
        modelBuilder.Entity<Partida>().Navigation(p => p.Categoria).AutoInclude();

        modelBuilder.Entity<PagamentoManualDoJogador>(entity =>
        {
            entity.HasKey(e => new { e.DuplaId, e.JogadorId });
            entity.HasOne(e => e.Dupla)
                .WithMany()
                .HasForeignKey(e => e.DuplaId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CadastroDoAluno>(entity =>
        {
            entity.Property(e => e.NomeAvulso).HasMaxLength(100);
            entity.Property(e => e.Celular).HasMaxLength(20);
            entity.Property(e => e.ResponsavelNome).HasMaxLength(120);
            entity.Property(e => e.ResponsavelCelular).HasMaxLength(20);
            entity.Property(e => e.ResponsavelCpf).HasMaxLength(11);
            entity.Property(e => e.Observacao).HasMaxLength(500);

            // Mesma régua de PrecoDeAluno, e pelos mesmos motivos: a ficha é do PROFESSOR e
            // não sobrevive à conta dele; o aluno é Restrict porque são dois caminhos até
            // Jogador, e apagar a conta do aluno não deve levar junto o que o professor
            // anotou (inclusive quem paga por ele).
            entity.HasOne(e => e.Professor)
                .WithMany()
                .HasForeignKey(e => e.ProfessorId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Aluno)
                .WithMany()
                .HasForeignKey(e => e.AlunoId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);

            // O professor lê as fichas dele inteiras toda vez que abre o painel ou marca aula.
            entity.HasIndex(e => e.ProfessorId);

            // Achar a pessoa pelo número que o professor tem na mão — é o cadastro rápido.
            entity.HasIndex(e => e.Celular);
        });

        modelBuilder.Entity<FaturaDoAluno>(entity =>
        {
            entity.Property(e => e.Valor).HasPrecision(18, 2);
            entity.Property(e => e.NomeAvulso).HasMaxLength(100);
            entity.Property(e => e.PagadorNome).HasMaxLength(120);
            entity.Property(e => e.PagadorCelular).HasMaxLength(20);
            entity.Property(e => e.PagadorCpf).HasMaxLength(11);
            entity.Property(e => e.Status).HasMaxLength(20);

            entity.HasOne(e => e.Professor)
                .WithMany()
                .HasForeignKey(e => e.ProfessorId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Aluno)
                .WithMany()
                .HasForeignKey(e => e.AlunoId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);

            // A cobrança no gateway, quando existe. Restrict: apagar um pagamento não pode
            // deixar a conta do mês dizendo que foi cobrada por algo que não existe mais.
            entity.HasOne(e => e.Pagamento)
                .WithMany()
                .HasForeignKey(e => e.PagamentoId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);

            // O professor abre a tela do mês inteira de uma vez, e a competência é sempre
            // parte da pergunta ("o que eu fechei em abril?").
            entity.HasIndex(e => new { e.ProfessorId, e.Ano, e.Mes });
        });

        modelBuilder.Entity<PacoteDeAulas>(entity =>
        {
            entity.Property(e => e.Preco).HasPrecision(18, 2);

            // Cascade: pacote não existe sem o local. Apagado o local, a oferta some junto —
            // as aulas que ela gerou ficam, com o preço que já tinham.
            entity.HasOne(p => p.LocalAula)
                .WithMany(l => l.Pacotes)
                .HasForeignKey(p => p.LocalAulaId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PrecoDeTurma>(entity =>
        {
            entity.Property(e => e.Preco).HasPrecision(18, 2);

            // Cascade pelo mesmo motivo do pacote: o preço não existe sem o local. Apagado o
            // local, a tabela some junto — as aulas que ela precificou ficam, com o valor que
            // já tinham gravado em Aula.Preco.
            entity.HasOne(p => p.LocalAula)
                .WithMany(l => l.PrecosDeTurma)
                .HasForeignKey(p => p.LocalAulaId)
                .OnDelete(DeleteBehavior.Cascade);

            // Um preço por tamanho, por local. Sem isto, salvar a tela duas vezes deixaria
            // duas linhas dizendo quanto custa o trio — e a leitura escolheria uma delas sem
            // critério nenhum (ver PrecoDaAula.PorTamanho).
            entity.HasIndex(e => new { e.LocalAulaId, e.QuantidadeAlunos }).IsUnique();
        });

        modelBuilder.Entity<HorarioDisponivel>(entity =>
        {
            // Restrict aqui porque LocalAula já faz cascade a partir de Jogador — dois caminhos de
            // cascade até a mesma tabela não são permitidos pelo SQL Server.
            entity.HasOne(h => h.Professor)
                .WithMany()
                .HasForeignKey(h => h.ProfessorId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(h => h.LocalAula)
                .WithMany(l => l.Horarios)
                .HasForeignKey(h => h.LocalAulaId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<JogadorCategoria>(entity =>
        {
            entity.HasKey(e => new { e.JogadorId, e.CategoriaPadraoId });

            entity.HasOne(e => e.Jogador)
                .WithMany(j => j.JogadorCategorias)
                .HasForeignKey(e => e.JogadorId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.CategoriaPadrao)
                .WithMany()
                .HasForeignKey(e => e.CategoriaPadraoId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<JogadorClube>(entity =>
        {
            entity.HasKey(e => new { e.JogadorId, e.ClubeId });

            entity.HasOne(e => e.Jogador)
                .WithMany(j => j.JogadorClubes)
                .HasForeignKey(e => e.JogadorId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Clube)
                .WithMany()
                .HasForeignKey(e => e.ClubeId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // ---- Desafios (espec em DESAFIOS.md) ----
        //
        // As três tabelas de escolha do anúncio morrem COM ele (Cascade): categoria, cidade e
        // clube escolhidos não têm vida própria fora do anúncio que os guardou.
        //
        // ⚠️ Já o resto é Restrict de propósito. `Desafio` aponta pra QUATRO jogadores, e deixar
        // os quatro em cascade daria quatro caminhos de exclusão pra mesma linha — além de
        // fazer o apagar de uma conta levar junto o resultado de um jogo que o adversário
        // jogou. Exclusão de conta aqui é `ExcluidoEm` (soft delete), não DELETE.
        modelBuilder.Entity<AnuncioDeDesafio>(entity =>
        {
            entity.HasOne(e => e.Jogador1)
                .WithMany()
                .HasForeignKey(e => e.Jogador1Id)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.Jogador2)
                .WithMany()
                .HasForeignKey(e => e.Jogador2Id)
                .OnDelete(DeleteBehavior.Restrict);

            // O mural filtra por "publicado e ainda dentro da semana" em toda visita.
            entity.HasIndex(e => new { e.Status, e.ValeAte });
        });

        modelBuilder.Entity<AnuncioDesafioCategoria>(entity =>
        {
            entity.HasKey(e => new { e.AnuncioDeDesafioId, e.CategoriaPadraoId });

            entity.HasOne(e => e.Anuncio)
                .WithMany(a => a.Categorias)
                .HasForeignKey(e => e.AnuncioDeDesafioId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.CategoriaPadrao)
                .WithMany()
                .HasForeignKey(e => e.CategoriaPadraoId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AnuncioDesafioCidade>(entity =>
        {
            entity.HasKey(e => new { e.AnuncioDeDesafioId, e.CidadeId });

            entity.HasOne(e => e.Anuncio)
                .WithMany(a => a.Cidades)
                .HasForeignKey(e => e.AnuncioDeDesafioId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Cidade)
                .WithMany()
                .HasForeignKey(e => e.CidadeId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AnuncioDesafioClube>(entity =>
        {
            entity.HasKey(e => new { e.AnuncioDeDesafioId, e.ClubeId });

            entity.HasOne(e => e.Anuncio)
                .WithMany(a => a.Clubes)
                .HasForeignKey(e => e.AnuncioDeDesafioId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Clube)
                .WithMany()
                .HasForeignKey(e => e.ClubeId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Desafio>(entity =>
        {
            // SetNull, nunca Cascade: o anúncio vence no domingo e o jogo pode ser na terça.
            // Apagar o anúncio levando junto o desafio aceito seria desmarcar um compromisso
            // de quatro pessoas sem ninguém pedir — a lição das 8 inscrições que sumiram.
            entity.HasOne(e => e.Anuncio)
                .WithMany()
                .HasForeignKey(e => e.AnuncioDeDesafioId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(e => e.DesafianteJogador1).WithMany()
                .HasForeignKey(e => e.DesafianteJogador1Id).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.DesafianteJogador2).WithMany()
                .HasForeignKey(e => e.DesafianteJogador2Id).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.DesafiadoJogador1).WithMany()
                .HasForeignKey(e => e.DesafiadoJogador1Id).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.DesafiadoJogador2).WithMany()
                .HasForeignKey(e => e.DesafiadoJogador2Id).OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.CategoriaPadrao).WithMany()
                .HasForeignKey(e => e.CategoriaPadraoId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Clube).WithMany()
                .HasForeignKey(e => e.ClubeId).OnDelete(DeleteBehavior.Restrict);

            // "Meus desafios" pergunta por status e data em toda visita.
            entity.HasIndex(e => new { e.Status, e.DataHora });
        });

        modelBuilder.Entity<ReinadoNoCinturao>(entity =>
        {
            // Restrict pelo mesmo motivo do Desafio: apagar uma conta não pode levar junto o
            // reinado que o ADVERSÁRIO conquistou tomando o cinturão dela.
            entity.HasOne(e => e.CategoriaPadrao).WithMany()
                .HasForeignKey(e => e.CategoriaPadraoId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Jogador1).WithMany()
                .HasForeignKey(e => e.Jogador1Id).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Jogador2).WithMany()
                .HasForeignKey(e => e.Jogador2Id).OnDelete(DeleteBehavior.Restrict);

            // "Quem tem o cinturão desta categoria?" é a pergunta de toda tela do módulo.
            entity.HasIndex(e => new { e.CategoriaPadraoId, e.TerminouEm });
        });

        modelBuilder.Entity<ProfessorCidade>(entity =>
        {
            entity.HasKey(e => new { e.ProfessorId, e.CidadeId });

            entity.HasOne(e => e.Professor)
                .WithMany()
                .HasForeignKey(e => e.ProfessorId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Cidade)
                .WithMany()
                .HasForeignKey(e => e.CidadeId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ProfessorEsporte>(entity =>
        {
            entity.HasKey(e => new { e.ProfessorId, e.Esporte });
            entity.Property(e => e.Esporte).HasMaxLength(20);

            entity.HasOne(e => e.Professor)
                .WithMany()
                .HasForeignKey(e => e.ProfessorId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<JogadorDiaHorario>(entity =>
        {
            entity.HasKey(e => new { e.JogadorId, e.DiaSemana, e.Periodo });

            entity.HasOne(e => e.Jogador)
                .WithMany(j => j.JogadorDiasHorarios)
                .HasForeignKey(e => e.JogadorId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AvisoJogo>(entity =>
        {
            entity.HasOne(e => e.Criador)
                .WithMany()
                .HasForeignKey(e => e.CriadorId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Clube)
                .WithMany()
                .HasForeignKey(e => e.ClubeId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.CategoriaPadrao)
                .WithMany()
                .HasForeignKey(e => e.CategoriaPadraoId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AvisoParceiro>(entity =>
        {
            entity.HasOne(e => e.Criador)
                .WithMany()
                .HasForeignKey(e => e.CriadorId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CandidaturaParceiro>(entity =>
        {
            entity.HasOne(e => e.AvisoParceiro)
                .WithMany(a => a.Candidaturas)
                .HasForeignKey(e => e.AvisoParceiroId)
                .OnDelete(DeleteBehavior.Cascade);

            // Restrict aqui porque AvisoParceiro já faz cascade a partir de Jogador (Criador) —
            // um segundo caminho direto de Jogador até CandidaturaParceiro causaria o mesmo
            // conflito de múltiplos caminhos de cascade que já vimos em HorarioDisponivel.
            entity.HasOne(e => e.Candidato)
                .WithMany()
                .HasForeignKey(e => e.CandidatoId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<JogoSemanal>(entity =>
        {
            entity.HasOne(e => e.Grupo)
                .WithMany()
                .HasForeignKey(e => e.GrupoId)
                .OnDelete(DeleteBehavior.Cascade);

            // Restrict nos 5 FKs de Jogador: GrupoPrivado já faz cascade a partir de Jogador
            // (Administrador), então um caminho direto Jogador -> JogoSemanal causaria o mesmo
            // conflito de múltiplos caminhos de cascade já visto antes.
            // Clube some do catálogo? O jogo continua no ranking do grupo, só perde o local.
            entity.HasOne(e => e.Clube)
                .WithMany()
                .HasForeignKey(e => e.ClubeId)
                .OnDelete(DeleteBehavior.SetNull);

            // ⚠️ RESTRICT CONTINUA, mesmo com as quatro FKs anuláveis desde 20/08/2026 (a vaga
            // do convidado sem nome). NÃO trocar por SetNull "já que agora dá": apagar um
            // Jogador viraria em "Convidado" todos os jogos dele, retroativamente — reescrever o
            // passado em silêncio. Quem sai da base é anonimizado, não deletado (ExclusaoDeConta).
            entity.HasOne(e => e.Dupla1Jogador1).WithMany().HasForeignKey(e => e.Dupla1Jogador1Id).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Dupla1Jogador2).WithMany().HasForeignKey(e => e.Dupla1Jogador2Id).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Dupla2Jogador1).WithMany().HasForeignKey(e => e.Dupla2Jogador1Id).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Dupla2Jogador2).WithMany().HasForeignKey(e => e.Dupla2Jogador2Id).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.RegistradoPor).WithMany().HasForeignKey(e => e.RegistradoPorId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SessaoGrupo>(entity =>
        {
            entity.HasIndex(e => new { e.GrupoId, e.DataHora }).IsUnique();

            entity.HasOne(e => e.Grupo)
                .WithMany()
                .HasForeignKey(e => e.GrupoId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ConfirmacaoSessao>(entity =>
        {
            entity.HasKey(e => new { e.SessaoId, e.JogadorId });

            entity.HasOne(e => e.Sessao)
                .WithMany(s => s.Confirmacoes)
                .HasForeignKey(e => e.SessaoId)
                .OnDelete(DeleteBehavior.Cascade);

            // Restrict: Jogador -> GrupoPrivado (Administrador) -> SessaoGrupo -> ConfirmacaoSessao já
            // cascateia por esse caminho; um segundo caminho direto de Jogador causaria o mesmo
            // conflito de múltiplos caminhos de cascade já visto em JogoSemanal/JogadorGrupo.
            entity.HasOne(e => e.Jogador)
                .WithMany()
                .HasForeignKey(e => e.JogadorId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<MensalidadeGrupo>(entity =>
        {
            entity.HasKey(e => new { e.GrupoId, e.JogadorId, e.Ano, e.Mes });

            entity.HasOne(e => e.Grupo)
                .WithMany()
                .HasForeignKey(e => e.GrupoId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Jogador)
                .WithMany()
                .HasForeignKey(e => e.JogadorId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PalpitePartida>(entity =>
        {
            entity.HasIndex(e => new { e.PartidaId, e.JogadorId }).IsUnique();

            entity.HasOne(e => e.Partida)
                .WithMany()
                .HasForeignKey(e => e.PartidaId);

            // Restrict em Jogador e DuplaEscolhida: Partida já cascadeia até Categoria/Torneio, e
            // Dupla também chega no mesmo Torneio por outro caminho — deixar as 3 FKs cascateando
            // ao mesmo tempo dispara o erro de "multiple cascade paths" do SQL Server (mesma regra
            // já usada em JogoSemanal/CandidaturaParceiro acima).
            entity.HasOne(e => e.Jogador)
                .WithMany()
                .HasForeignKey(e => e.JogadorId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.DuplaEscolhida)
                .WithMany()
                .HasForeignKey(e => e.DuplaEscolhidaId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // ── AS REAÇÕES DO JOGO (12/09/2026) ──────────────────────────────────────────────
        modelBuilder.Entity<ReacaoDaPartida>(entity =>
        {
            // ⚠️ A CHAVE COMPOSTA É A REGRA, não um índice de enfeite: "uma reação por pessoa
            // por emoji" mora aqui, e não num `if` de C# que o clique duplo escapa (é o degrau
            // 4 da escada do CLAUDE.md — a mesma forma da PK de TorneioMarcador).
            entity.HasKey(e => new { e.PartidaId, e.JogadorId, e.Emoji });

            // O teto da coluna vem da peneira (Services/EmojiDeReacao.TamanhoMaximo): a
            // sequência mais longa que existe de verdade é a bandeira de subdivisão, com 14
            // unidades UTF-16. Sem limite, a chave primária aceitaria texto de qualquer tamanho.
            entity.Property(e => e.Emoji).HasMaxLength(Padelizou.Services.EmojiDeReacao.TamanhoMaximo);

            // Ler as reações de uma lista de 97 jogos é UMA consulta por PartidaId — e a chave
            // composta já começa por ele, então o índice da PK é o que serve essa leitura.
            // Este aqui é o outro lado: apagar a conta de quem reagiu.
            entity.HasIndex(e => e.JogadorId);

            // ⚠️ OS DOIS EM CASCADE, como CurtidaDoComentario: as FKs vão pra tabelas
            // DIFERENTES (Partida e Jogador) e se encontram aqui por caminhos independentes, e
            // o Postgres lida com caminho múltiplo de cascade sem reclamar (o conflito de
            // "multiple cascade paths" que obrigou o Restrict do PalpitePartida é do SQL
            // Server). Regerar a chave apaga partidas — e apagar a partida tem que levar as
            // reações dela, senão sobra linha órfã apontando pro que não existe.
            entity.HasOne(e => e.Partida)
                .WithMany()
                .HasForeignKey(e => e.PartidaId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Jogador)
                .WithMany()
                .HasForeignKey(e => e.JogadorId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PushSubscriptionJogador>(entity =>
        {
            entity.HasIndex(e => e.Endpoint).IsUnique();

            entity.HasOne(e => e.Jogador)
                .WithMany()
                .HasForeignKey(e => e.JogadorId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Toda leitura das Métricas filtra por "Quando >= hoje" — sem índice, a tabela cresce
        // (é registro de tráfego, sem limpeza) e cada visita à tela de Métricas passa a varrer
        // linha por linha pra achar o corte do dia.
        // CREDENCIADOS (CREDENCIADOS.md). Os índices únicos são a trava do clique duplo:
        // nomear duas vezes, ou pedir duas vezes, não vira duas linhas.
        modelBuilder.Entity<GrupoDeCredenciados>(entity =>
        {
            entity.Property(e => e.Nome).HasMaxLength(120);
            entity.HasOne(e => e.CategoriaPadrao).WithMany()
                .HasForeignKey(e => e.CategoriaPadraoId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<AvaliadorDosCredenciados>(entity =>
        {
            entity.HasKey(e => new { e.GrupoId, e.JogadorId });
            entity.HasOne(e => e.Grupo).WithMany()
                .HasForeignKey(e => e.GrupoId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Jogador).WithMany()
                .HasForeignKey(e => e.JogadorId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Credenciado>(entity =>
        {
            entity.HasIndex(e => new { e.GrupoId, e.JogadorId }).IsUnique();
            entity.Property(e => e.Situacao).HasMaxLength(20);
            entity.Property(e => e.Motivo).HasMaxLength(300);
            entity.HasOne(e => e.Grupo).WithMany()
                .HasForeignKey(e => e.GrupoId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Jogador).WithMany()
                .HasForeignKey(e => e.JogadorId).OnDelete(DeleteBehavior.Cascade);
            // Quem decidiu sai do sistema: a decisão fica, sem o nome.
            entity.HasOne(e => e.DecididoPor).WithMany()
                .HasForeignKey(e => e.DecididoPorId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<AcessoAoSite>(entity =>
        {
            entity.HasIndex(e => e.Quando);
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
