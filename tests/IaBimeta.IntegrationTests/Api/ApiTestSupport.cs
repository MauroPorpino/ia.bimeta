using System.Net;
using System.Net.Http.Json;

namespace IaBimeta.IntegrationTests.Api;

internal sealed class RelogioManual : TimeProvider
{
    private DateTimeOffset _agora = DateTimeOffset.UtcNow;

    public override DateTimeOffset GetUtcNow() => _agora;

    public void Avancar(TimeSpan intervalo) => _agora += intervalo;
}

internal sealed record LoginDto(string Token, DateTimeOffset ExpiresAt);

internal sealed record OrganizacaoDto(Guid Id, string Name, DateTimeOffset CreatedAt);

internal sealed record UnidadeDto(Guid Id, Guid OrganizationId, string Name, string Kind, DateTimeOffset CreatedAt);

internal sealed record SetorDto(Guid Id, Guid BusinessUnitId, string Name, DateTimeOffset CreatedAt);

internal sealed record UsuarioDto(Guid Id, string Email, string DisplayName, DateTimeOffset CreatedAt);

internal sealed record AcessoDto(Guid UserId, string Email, string DisplayName, string Role, bool TenantWide);

internal sealed record ConcessaoDto(Guid? OrganizationId, string Role);

internal sealed record EuDto(Guid Id, string Email, string DisplayName, List<ConcessaoDto> Grants);

internal sealed record EventoDto(Guid Id, DateTimeOffset OccurredAt, Guid? ActorUserId, string ActorOrigin, string Operation, string ResourceType, string? ResourceId, string Outcome);

internal static class ApiTestSupport
{
    public static async Task<string> LoginAsync(this ApiServer api, UsuarioCriado usuario)
    {
        using var resposta = await api.Client.PostAsJsonAsync("/auth/login", new { tenant = usuario.TenantSlug, email = usuario.Email, password = usuario.Senha });
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        return (await resposta.Content.ReadFromJsonAsync<LoginDto>())!.Token;
    }

    // H06-UI-09: as operações administrativas sensíveis de usuário exigem confirmação (e motivo) no corpo ou na consulta. Os testes de AUTORIZAÇÃO e de comportamento anteriores a essa decisão as completam automaticamente aqui, para continuarem provando o que sempre
    // provaram; os testes que provam a própria exigência chamam EnviarSemConfirmacaoAsync (ou desligam a completação) e enviam o pedido exatamente como escrito.
    private static readonly AsyncLocal<bool> SemCompletar = new();

    public static IDisposable SemConfirmacaoAutomatica()
    {
        SemCompletar.Value = true;
        return new Escopo(() => SemCompletar.Value = false);
    }

    private sealed class Escopo(Action aoFinal) : IDisposable
    {
        public void Dispose() => aoFinal();
    }

    private static (string Caminho, object? Corpo) CompletarOperacaoSensivel(HttpMethod metodo, string caminho, object? corpo)
    {
        if (SemCompletar.Value)
        {
            return (caminho, corpo);
        }

        var p = caminho.Split('?')[0];
        var deleteSensivel = metodo == HttpMethod.Delete && (System.Text.RegularExpressions.Regex.IsMatch(p, @"/users/[^/]+/structure-links/[^/]+$") || p.EndsWith("/role", StringComparison.Ordinal) || p.EndsWith("/permissions", StringComparison.Ordinal));
        if (deleteSensivel && !caminho.Contains("confirmed=", StringComparison.Ordinal))
        {
            caminho += (caminho.Contains('?') ? "&" : "?") + "confirmed=true&reason=outro";
        }

        var corpoSensivel = (metodo == HttpMethod.Post && (p.EndsWith("/deactivate", StringComparison.Ordinal) || p.EndsWith("/sessions/revoke", StringComparison.Ordinal) || p.EndsWith("/permissions/reset", StringComparison.Ordinal)))
            || (metodo == HttpMethod.Put && (p.EndsWith("/role", StringComparison.Ordinal) || p.EndsWith("/permissions", StringComparison.Ordinal)));
        if (corpoSensivel)
        {
            var no = corpo is null ? new System.Text.Json.Nodes.JsonObject() : System.Text.Json.JsonSerializer.SerializeToNode(corpo) as System.Text.Json.Nodes.JsonObject;
            if (no is not null && !no.ContainsKey("confirmed"))
            {
                no["confirmed"] = true;
                no["reason"] = "outro";
                corpo = no;
            }
        }

        return (caminho, corpo);
    }

    public static async Task<HttpResponseMessage> EnviarAsync(this ApiServer api, string? token, HttpMethod metodo, string caminho, object? corpo = null)
    {
        (caminho, corpo) = CompletarOperacaoSensivel(metodo, caminho, corpo);
        using var requisicao = api.RequisicaoDe(token, metodo, caminho, corpo is null ? null : JsonContent.Create(corpo));
        return await api.Client.SendAsync(requisicao);
    }

    public static async Task<HttpStatusCode> StatusAsync(this ApiServer api, string? token, HttpMethod metodo, string caminho, object? corpo = null)
    {
        using var resposta = await api.EnviarAsync(token, metodo, caminho, corpo);
        return resposta.StatusCode;
    }

    public static async Task<T> LerAsync<T>(this ApiServer api, string? token, string caminho)
    {
        using var resposta = await api.EnviarAsync(token, HttpMethod.Get, caminho);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        return (await resposta.Content.ReadFromJsonAsync<T>())!;
    }

    public static async Task<T> CriarAsync<T>(this ApiServer api, string? token, string caminho, object corpo)
    {
        using var resposta = await api.EnviarAsync(token, HttpMethod.Post, caminho, corpo);
        Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
        return (await resposta.Content.ReadFromJsonAsync<T>())!;
    }
}
