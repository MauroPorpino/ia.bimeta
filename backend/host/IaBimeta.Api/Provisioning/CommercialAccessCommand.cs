using IaBimeta.Api.Operations;
using IaBimeta.Identity.Application;
using IaBimeta.Identity.Domain;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Contracts;
using IaBimeta.Tenancy.Contracts.Queries;

namespace IaBimeta.Api.Provisioning;

/// <summary>
/// O comando <c>commercial-access</c> do host (Etapa 07.2A, DE-E07-H22): a transição das permissões comerciais para operadores EXISTENTES.
/// <list type="bullet">
/// <item><c>commercial-access report</c>: relatório prévio, só leitura (operador, papel, permissões comerciais do papel, restringidas pela transição, efetivas).</item>
/// <item><c>commercial-access approve (--operator &lt;e-mail&gt;)… (--role &lt;papel&gt;)… [--confirm]</c>: aprovação EXPRESSA de uma relação de operadores ou grupos. Sem <c>--confirm</c> só mostra o que faria; com ele, remove as
/// restrições da transição dos operadores da relação, sob a trava exclusiva de autoridade da plataforma, com um evento de auditoria por operador.</item>
/// </list>
/// Contexto de SISTEMA do tenant técnico (como o <c>platform-init</c>). Não cria o tenant técnico. Sai com 0 (ok) ou 2 (uso inválido ou recusado).
/// </summary>
internal static class CommercialAccessCommand
{
    public const string Verb = "commercial-access";

    internal const string Usage = "Uso: commercial-access report | commercial-access approve (--operator <e-mail>)... (--role PlatformAdministrator|PlatformCommercial|PlatformViewer)... [--confirm]";

    private const string Origin = "operator-cli";

    public static async Task<int> RunAsync(string[] args, TextWriter output)
    {
        await using var app = ApiHost.Build(Array.Empty<string>(), builder => OperationsLogging.Quiet(builder.Logging));
        return await ExecuteAsync(app.Services, args, output);
    }

    internal static async Task<int> ExecuteAsync(IServiceProvider root, string[] args, TextWriter output, CancellationToken cancellationToken = default)
    {
        if (args.Length == 0 || args[0] is not ("report" or "approve"))
        {
            await output.WriteLineAsync(Usage);
            return 2;
        }

        var emails = new List<string>();
        var papeis = new List<Role>();
        var confirmar = false;
        for (var i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--operator" when i + 1 < args.Length && args[0] == "approve":
                    emails.Add(args[++i]);
                    break;
                case "--role" when i + 1 < args.Length && args[0] == "approve":
                    if (!Enum.TryParse<Role>(args[++i], ignoreCase: false, out var papel) || !papel.IsPlatform())
                    {
                        await output.WriteLineAsync($"Papel inválido: {args[i]}");
                        return 2;
                    }

                    papeis.Add(papel);
                    break;
                case "--confirm" when args[0] == "approve":
                    confirmar = true;
                    break;
                default:
                    await output.WriteLineAsync($"Argumento desconhecido: {args[i]}");
                    await output.WriteLineAsync(Usage);
                    return 2;
            }
        }

        await using var escopo = root.CreateAsyncScope();
        var sp = escopo.ServiceProvider;
        var plataforma = await sp.GetRequiredService<ITenantDirectory>().FindBySlugAsync(PlatformTenant.Slug, cancellationToken);
        if (plataforma is not { Kind: TenantKind.Platform })
        {
            await output.WriteLineAsync("O tenant técnico da plataforma não existe neste ambiente (nada a fazer).");
            return 2;
        }

        sp.GetRequiredService<RequestContextHolder>().Set(new RequestContext(plataforma.TenantId, Origin));
        var servico = sp.GetRequiredService<CommercialAccessTransitionService>();
        try
        {
            if (args[0] == "report")
            {
                var linhas = await servico.ReportAsync(cancellationToken);
                await output.WriteLineAsync($"Relatório prévio das permissões comerciais (DE-E07-H22) — {linhas.Count} operador(es):");
                foreach (var l in linhas)
                {
                    await WriteRowAsync(output, l);
                }

                await output.WriteLineAsync("Nada foi alterado. Para aprovar: commercial-access approve --operator <e-mail> ... --confirm");
                return 0;
            }

            var resultado = await servico.ApproveAsync(emails, papeis, confirmar, cancellationToken);
            await output.WriteLineAsync(resultado.Applied
                ? $"APROVAÇÃO APLICADA: {resultado.RemovedRestrictions.Count} restrição(ões) da transição removida(s) de {resultado.Selected.Count} operador(es); {resultado.PreservedIndividualRestrictions.Count} restrição(ões) individual(is) preservada(s); um evento de auditoria por operador."
                : $"SIMULAÇÃO (sem --confirm, nada alterado): seriam removidas {resultado.RemovedRestrictions.Count} restrição(ões) de {resultado.Selected.Count} operador(es) e preservadas {resultado.PreservedIndividualRestrictions.Count} restrição(ões) individual(is).");
            foreach (var l in resultado.Selected)
            {
                await WriteRowAsync(output, l);
            }

            return 0;
        }
        catch (IdentityValidationException ex)
        {
            await output.WriteLineAsync(ex.Message);
            return 2;
        }
    }

    private static Task WriteRowAsync(TextWriter output, CommercialAccessRow l) =>
        output.WriteLineAsync(
            $"  {l.Email} | {l.Role} | {l.Status} | do papel: [{string.Join(", ", l.FromRole)}] | restritas pela transição: [{string.Join(", ", l.TransitionDenied)}] | restrições individuais: [{string.Join(", ", l.ManualDenied)}] | efetivas: [{string.Join(", ", l.Effective)}]");
}
