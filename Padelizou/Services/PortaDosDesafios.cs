namespace Padelizou.Services;

// Quem pode abrir os Desafios — uma régua, um lugar.
//
// Existe como serviço, e não como um `if` copiado em cada ação, porque a resposta é a mesma
// pro menu, pro mural, pro anúncio e pra cada POST. Duas cópias de uma regra de permissão
// divergem no dia em que só uma delas é atualizada — e aí o módulo "invisível" aparece por
// uma porta que ninguém lembrou de fechar.
//
// ⚠️ Esconder o link do menu é CORTESIA. A trava de verdade é o `PodeUsarAsync` repetido em
// toda ação do controller: sem ele, /Desafios continuaria respondendo pra quem digitasse o
// endereço na barra.
//
// ⚠️ E aqui NÃO há a divisão ver × editar do resto do sistema. Isto não é um perfil de
// permissão: é uma chave de liga/desliga do módulo inteiro. Desde 09/12/2026, a pedido do
// Felipe ("ocultar a parte de desafios do sistema"), desligado é desligado pra TODO MUNDO —
// admin incluído. Antes, desligado era "em construção" e os dois admins entravam; o pedido
// foi esconder o módulo, e um admin vendo a aba seria a porta que ficou aberta.
// Os varredores (FechamentoDeDesafios, VigiaDoCinturao, ResumoSemanal) leem a mesma flag.
public class PortaDosDesafios
{
    private readonly DesafiosSettings _settings;

    public PortaDosDesafios(Microsoft.Extensions.Options.IOptions<DesafiosSettings> settings)
    {
        _settings = settings.Value;
    }

    // Desligado. Com a régua de 09/12 ninguém entra assim, então as faixas de "em construção"
    // das telas (Desafios/Index, Ranking, aba do hub) não aparecem mais — ficam pro dia em que
    // voltar a existir uma fase de teste só com admin.
    public bool EmConstrucao => !_settings.Habilitado;

    public Task<bool> PodeUsarAsync(int? usuarioId) =>
        Task.FromResult(usuarioId != null && _settings.Habilitado);

    // Mesma pergunta, com o nome do que a tela faz com a resposta.
    public Task<bool> MostrarNoMenuAsync(int? usuarioId) => PodeUsarAsync(usuarioId);
}
