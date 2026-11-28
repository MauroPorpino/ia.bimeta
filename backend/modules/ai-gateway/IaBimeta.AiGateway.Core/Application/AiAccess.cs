using IaBimeta.SharedKernel;

namespace IaBimeta.AiGateway.Application;

/// <summary>
/// A autorização das operações de IA do tenant (Etapa 05): vale SÓ a permissão ESPECÍFICA da operação (consultar, gerir o padrão e o estado geral, gerir credenciais, testar conectividade, testar geração). Todas são de escopo
/// do TENANT e só o administrador do tenant as recebe por padrão. A permissão genérica <see cref="Permission.TenantSettingsManage"/> NÃO as substitui: se valesse, uma restrição individual explícita a uma permissão
/// específica seria neutralizada por ela. A interface só decide o que mostrar: esta verificação é a que vale. O contexto de SISTEMA (provisionamento, desenvolvimento) continua autorizado, como em todo o produto.
/// </summary>
public static class AiAccess
{
    public static bool IsAllowed(RequestContext context, Permission specific) => context.IsAllowed(specific);

    /// <exception cref="AccessDeniedException">A permissão específica não existe no contexto.</exception>
    public static void Require(RequestContext context, Permission specific) => context.Require(specific);
}

/// <summary>O identificador de recurso da auditoria de IA: <c>provedor:modelo</c> (ou <c>provedor:credencial</c>), só com os caracteres que a trilha aceita e no máximo 100. Nunca traz segredo.</summary>
public static class AiAudit
{
    public static string Id(string providerId, string second)
    {
        static string Clean(string s) => new(s.Select(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or ':' or '-' ? c : '_').ToArray());
        var id = $"{Clean(providerId)}:{Clean(second)}";
        return id.Length <= 100 ? id : id[..100];
    }
}
