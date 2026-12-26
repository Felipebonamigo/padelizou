using Npgsql;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

public class VelocidadeDoSiteTests
{
    [Fact]
    public void Conexao_do_banco_reaproveita_as_consultas_repetidas()
    {
        var conexao = new NpgsqlConnectionStringBuilder(ConexaoDoBanco.Ajustada("Host=x;Database=y"));

        Assert.Equal(200, conexao.MaxAutoPrepare);
        Assert.Equal(2, conexao.AutoPrepareMinUsages);
        Assert.Equal("x", conexao.Host);
    }

    // Sem teto, cada site abre até 100 conexões e o Postgres aceita 100 pra todos: no pico, páginas
    // davam erro ("too many clients") em vez de esperar um instante na fila.
    [Fact]
    public void Site_em_dia_de_pico_nao_toma_todas_as_conexoes_do_banco() =>
        Assert.Equal(40, new NpgsqlConnectionStringBuilder(ConexaoDoBanco.Ajustada("Host=x")).MaxPoolSize);

    [Fact]
    public void O_que_o_servidor_configurou_vence()
    {
        var conexao = new NpgsqlConnectionStringBuilder(
            ConexaoDoBanco.Ajustada("Host=x;MaxAutoPrepare=0;Maximum Pool Size=70"));

        Assert.Equal(0, conexao.MaxAutoPrepare);
        Assert.Equal(70, conexao.MaxPoolSize);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Sem_conexao_configurada_nao_inventa_uma(string? vazia) =>
        Assert.Equal(vazia, ConexaoDoBanco.Ajustada(vazia));

    // O `?v=` é a impressão digital do conteúdo: mudou o arquivo, mudou o endereço.
    [Theory]
    [InlineData("?v=abc", "public, max-age=31536000, immutable")]
    [InlineData("", null)]
    [InlineData("?outra=1", null)]
    public void Arquivo_com_versao_no_endereco_fica_guardado_no_aparelho(string query, string? esperado)
    {
        var http = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        http.Request.QueryString = new Microsoft.AspNetCore.Http.QueryString(query);

        CacheDosArquivos.Aplicar(http);

        Assert.Equal(esperado, http.Response.Headers.CacheControl.ToString() is { Length: > 0 } c ? c : null);
    }

    [Fact]
    public void O_site_usa_os_dois()
    {
        var programa = TestInfra.SemComentarios(File.ReadAllText(Path.Combine(CssDoSite.PastaWeb, "Program.cs")));

        Assert.Contains("ConexaoDoBanco.Ajustada(", programa);
        Assert.Contains("CacheDosArquivos.Aplicar(", programa);
    }
}
