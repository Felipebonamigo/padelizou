using Npgsql;

namespace Padelizou.Services;

public static class ConexaoDoBanco
{
    // O que vier escrito na conexão do servidor vence.
    public static string? Ajustada(string? conexao)
    {
        if (string.IsNullOrEmpty(conexao)) return conexao;

        var partes = new NpgsqlConnectionStringBuilder(conexao);
        // ⚠️ Não é `ContainsKey`: no Npgsql ele responde "sim" pra toda opção que EXISTE, escrita ou não.
        var escrito = partes.ConnectionString;
        // O Postgres planejava do zero as mesmas consultas a cada página.
        if (!escrito.Contains("Max Auto Prepare=")) partes.MaxAutoPrepare = 200;
        if (!escrito.Contains("Auto Prepare Min Usages=")) partes.AutoPrepareMinUsages = 2;
        // O padrão é 100 por site, e o Postgres do servidor aceita 100 pra todos (produção, dev e backup):
        // no pico o excedente virava página de erro. Com 40, ele espera na fila.
        if (!escrito.Contains("Maximum Pool Size=")) partes.MaxPoolSize = 40;
        return partes.ConnectionString;
    }
}

public static class CacheDosArquivos
{
    // O `?v=` que o `asp-append-version` põe é a impressão digital do conteúdo: arquivo que muda, muda de
    // endereço. Sem isto o navegador reperguntava por cada CSS e JS em toda página.
    public static void Aplicar(HttpContext http)
    {
        if (http.Request.Query.ContainsKey("v"))
            http.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
    }
}
