using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using Padelizou.Controllers;
using Padelizou.Models;

namespace Padelizou.Tests;

// O FORMULÁRIO DE CRIAR TORNEIO E A AÇÃO QUE O RECEBE FALAM DOS MESMOS CAMPOS (25/12/2026).
//
// A lista do que `Create` lê era implícita: o que houvesse no Torneio. Agora ela está escrita em
// TorneiosController.CamposDaCriacao, e este arquivo a mantém igual à tela nos dois sentidos —
// campo novo no formulário que não entre na lista chegaria vazio, calado, e o organizador
// descobriria no sábado; campo na lista que a tela não pergunta é resposta que ninguém deu.
public class CamposDoFormularioDeTorneioTests
{
    private static MethodInfo Criar => typeof(TorneiosController).GetMethods()
        .Single(m => m.Name == nameof(TorneiosController.Create)
                     && m.GetCustomAttribute<HttpPostAttribute>() != null);

    private static ParameterInfo TorneioDoFormulario => Criar.GetParameters().Single(p => p.ParameterType == typeof(Torneio));

    private static HashSet<string> Lidos => (TorneioDoFormulario.GetCustomAttribute<BindAttribute>()?.Include ?? [])
        .ToHashSet();

    [Fact]
    public void A_criacao_le_exatamente_os_campos_que_a_tela_pergunta()
    {
        var doTorneio = typeof(Torneio).GetProperties().Where(p => p.CanWrite).Select(p => p.Name).ToHashSet();

        var tela = TestInfra.SemComentarios(File.ReadAllText(Path.Combine(PastaDoProjeto(), "Views", "Torneios", "Create.cshtml")));
        var inicio = tela.IndexOf("id=\"pdzFormCriacao\"", StringComparison.Ordinal);
        Assert.True(inicio > 0, "O formulário de criação mudou de id — este teste precisa achar ele.");
        var formulario = tela[inicio..tela.IndexOf("</form>", inicio, StringComparison.Ordinal)];

        // `asp-for`, `name` escrito à mão, e os tempos por fase, que saem de um laço com nameof.
        var naTela = Regex.Matches(formulario, @"\b(?:asp-for|name)=""(\w+)""|nameof\((?:\w+\.)*Torneio\.(\w+)\)")
            .Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value)
            .Where(doTorneio.Contains)
            .ToHashSet();

        Assert.True(naTela.Count > 50, $"Só achei {naTela.Count} campos na tela — o formulário parou de ser lido.");
        Assert.Equal(naTela.OrderBy(n => n), Lidos.OrderBy(n => n));
    }

    // O mesmo pela porta de verdade: o formulário chega com TODO campo simples do torneio
    // preenchido, e só os da tela passam.
    [Fact]
    public async Task Campo_que_a_tela_nao_pergunta_fica_como_nasceu()
    {
        var simples = typeof(Torneio).GetProperties()
            .Where(p => p.CanWrite && ValorDeTeste(p.PropertyType) != null)
            .ToList();
        var torneio = await LerDoFormularioAsync(simples.ToDictionary(p => p.Name, p => ValorDeTeste(p.PropertyType)!));

        var recemCriado = new Torneio();
        var intrusos = simples
            .Where(p => !Lidos.Contains(p.Name) && !Equals(p.GetValue(torneio), p.GetValue(recemCriado)))
            .Select(p => p.Name).ToList();

        Assert.True(intrusos.Count == 0, "A criação leu campo que a tela não pergunta: " + string.Join(", ", intrusos));
        Assert.Equal("7", torneio.Nome);   // e o que a tela pergunta continua chegando
    }

    // O gate: a PRÓXIMA ação que receber um registro do banco inteiro também tem que dizer o que lê.
    [Fact]
    public void Acao_que_recebe_registro_do_banco_diz_quais_campos_le()
    {
        using var ctx = TestInfra.NovoContexto();
        var registros = ctx.Model.GetEntityTypes().Select(e => e.ClrType).ToHashSet();

        var parametros = typeof(TorneiosController).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(ControllerBase).IsAssignableFrom(t))
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(m => !m.IsSpecialName && m.GetCustomAttribute<NonActionAttribute>() == null)
            .SelectMany(m => m.GetParameters())
            .Where(p => p.GetCustomAttribute<FromServicesAttribute>() == null)
            .ToList();

        var comRegistro = parametros.Where(p => LevaARegistro(p.ParameterType, registros, [])).ToList();
        Assert.Contains(comRegistro, p => p.Member.Name == nameof(TorneiosController.Create));   // o canário

        var semLista = comRegistro
            .Where(p => p.GetCustomAttribute<BindAttribute>()?.Include is not { Length: > 0 } lidos
                // Lista que inclui uma navegação devolve o problema pela porta de dentro.
                || lidos.Any(n => p.ParameterType.GetProperty(n) is { } campo && LevaARegistro(campo.PropertyType, registros, [])))
            .Select(p => $"{p.Member.DeclaringType?.Name}.{p.Member.Name}({p.Name})")
            .ToList();

        Assert.True(semLista.Count == 0,
            "Ação que recebe um registro do banco sem [Bind] com a lista de campos simples:\n  "
            + string.Join("\n  ", semLista));
    }

    private static bool LevaARegistro(Type tipo, HashSet<Type> registros, HashSet<Type> vistos)
    {
        if (registros.Contains(tipo)) return true;
        if (tipo.IsArray) return LevaARegistro(tipo.GetElementType()!, registros, vistos);
        if (tipo.IsGenericType && tipo.GetGenericArguments().Any(a => LevaARegistro(a, registros, vistos))) return true;
        if (tipo.Assembly != typeof(Torneio).Assembly || tipo.IsEnum || !vistos.Add(tipo)) return false;

        return tipo.GetProperties().Any(p => p.CanWrite && LevaARegistro(p.PropertyType, registros, vistos));
    }

    private static string? ValorDeTeste(Type tipo) => (Nullable.GetUnderlyingType(tipo) ?? tipo) switch
    {
        var t when t == typeof(string) || t == typeof(int) || t == typeof(decimal) => "7",
        var t when t == typeof(bool) => "true",
        var t when t == typeof(DateTime) => "2031-02-03",
        var t when t == typeof(TimeSpan) => "03:04",
        _ => null,
    };

    private static async Task<Torneio> LerDoFormularioAsync(Dictionary<string, string> campos)
    {
        var servicos = new ServiceCollection();
        servicos.AddLogging();
        servicos.AddMvcCore();
        await using var provedor = servicos.BuildServiceProvider();

        var acao = new ControllerActionDescriptor { MethodInfo = Criar, ControllerTypeInfo = typeof(TorneiosController).GetTypeInfo() };
        var contexto = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { RequestServices = provedor },
            RouteData = new RouteData(),
            ActionDescriptor = acao,
        };

        var parametro = TorneioDoFormulario;
        var metadados = ((ModelMetadataProvider)provedor.GetRequiredService<IModelMetadataProvider>()).GetMetadataForParameter(parametro);
        var origem = BindingInfo.GetBindingInfo(parametro.GetCustomAttributes(), metadados);
        var leitor = provedor.GetRequiredService<IModelBinderFactory>().CreateBinder(new ModelBinderFactoryContext
        {
            BindingInfo = origem, Metadata = metadados, CacheToken = parametro,
        });
        var formulario = new FormValueProvider(BindingSource.Form,
            new FormCollection(campos.ToDictionary(c => c.Key, c => new StringValues(c.Value))), CultureInfo.InvariantCulture);

        var lido = await provedor.GetRequiredService<ParameterBinder>().BindModelAsync(contexto, leitor, formulario,
            new ControllerParameterDescriptor { Name = parametro.Name!, ParameterInfo = parametro, ParameterType = parametro.ParameterType, BindingInfo = origem },
            metadados, value: null, container: null);

        return Assert.IsType<Torneio>(lido.Model);
    }

    private static string PastaDoProjeto()
    {
        var pasta = new DirectoryInfo(AppContext.BaseDirectory);
        while (pasta != null && !Directory.Exists(Path.Combine(pasta.FullName, "Padelizou", "Views"))) pasta = pasta.Parent;
        return Path.Combine(pasta?.FullName ?? throw new DirectoryNotFoundException("Padelizou/Views"), "Padelizou");
    }
}
