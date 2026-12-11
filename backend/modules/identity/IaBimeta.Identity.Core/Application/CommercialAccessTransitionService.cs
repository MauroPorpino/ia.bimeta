using IaBimeta.Audit.Contracts;
using IaBimeta.Audit.Contracts.Commands;
using IaBimeta.Identity.Application.Licensing;
using IaBimeta.Identity.Domain;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Contracts;
using IaBimeta.Tenancy.Contracts.Queries;

namespace IaBimeta.Identity.Application;

/// <summary>Um operador no relatório da transição: o que o papel daria, o que a transição restringe e o que vale agora (permissões comerciais apenas).</summary>
public sealed record CommercialAccessRow(
    Guid UserId, string Email, string DisplayName, string Status, string? Role, IReadOnlyList<string> FromRole, IReadOnlyList<string> TransitionDenied, IReadOnlyList<string> ManualDenied, IReadOnlyList<string> Effective);

/// <summary><c>RemovedRestrictions</c>: pendências encerradas com a linha removida (a permissão passa a valer pelo papel). <c>PreservedIndividualRestrictions</c> (R2): pendências encerradas mantendo a restrição individual.</summary>
public sealed record CommercialAccessApproval(bool Applied, IReadOnlyList<CommercialAccessRow> Selected, IReadOnlyList<string> RemovedRestrictions, IReadOnlyList<string> PreservedIndividualRestrictions);

/// <summary>
/// DE-E07-H22 — a transição das permissões comerciais para operadores EXISTENTES (plano §25.1). Comando operacional do host, em contexto de SISTEMA do tenant técnico (como o <c>platform-init</c>):
/// <list type="bullet">
/// <item><b>Relatório prévio</b> (<see cref="ReportAsync"/>): só leitura; cada operador, o papel, as permissões comerciais que o papel daria, as restringidas pela transição e as efetivas.</item>
/// <item><b>Aprovação expressa</b> (<see cref="ApproveAsync"/>) de uma relação de operadores (e-mails) ou grupos (papéis): sem confirmação, só mostra o que faria; com confirmação, SOB A TRAVA EXCLUSIVA de autoridade da plataforma, remove
/// encerra SOMENTE as pendências comerciais dos operadores da relação (sem restrição individual, a linha sai; com restrição individual, ela é PRESERVADA — R2, Prompt 09) e guarda um evento de auditoria por operador na outbox do Identity, na mesma transação.</item>
/// </list>
/// Por que comando e não tela: a regra de não elevação impede que um administrador existente — também restrito — aprove outro; a aprovação inicial é ato do proprietário.
/// </summary>
public sealed class CommercialAccessTransitionService
{
    private readonly IUserAdminStore _store;
    private readonly IRequestContextAccessor _context;
    private readonly ITenantDirectory _tenants;
    private readonly TimeProvider _clock;

    public CommercialAccessTransitionService(IUserAdminStore store, IRequestContextAccessor context, ITenantDirectory tenants, TimeProvider clock)
    {
        _store = store;
        _context = context;
        _tenants = tenants;
        _clock = clock;
    }

    public async Task<IReadOnlyList<CommercialAccessRow>> ReportAsync(CancellationToken cancellationToken = default)
    {
        await RequireSystemPlatformAsync(cancellationToken);
        return (await _store.ListTenantScopeUsersAsync(_clock.GetUtcNow(), cancellationToken)).Where(IsOperator).Select(ToRow).OrderBy(r => r.Email, StringComparer.Ordinal).ToList();
    }

    public async Task<CommercialAccessApproval> ApproveAsync(IReadOnlyCollection<string> emails, IReadOnlyCollection<Role> roles, bool confirm, CancellationToken cancellationToken = default)
    {
        await RequireSystemPlatformAsync(cancellationToken);
        var normalizados = emails.Select(e => User.NormalizeEmail(e) ?? throw new IdentityValidationException($"E-mail inválido: {e}")).ToHashSet(StringComparer.Ordinal);
        if (normalizados.Count == 0 && roles.Count == 0)
        {
            throw new IdentityValidationException("Informe a relação de operadores (--operator e-mail) ou de grupos (--role papel) aprovada.");
        }

        if (roles.Any(r => !r.IsPlatform()))
        {
            throw new IdentityValidationException("Só papéis de plataforma podem ser aprovados como grupo.");
        }

        var contexto = _context.GetRequired();
        return await _store.RunExclusiveAsync(async ct =>
        {
            var agora = _clock.GetUtcNow();
            var operadores = (await _store.ListTenantScopeUsersAsync(agora, ct)).Where(IsOperator).ToList();
            var desconhecidos = normalizados.Where(e => !operadores.Any(o => string.Equals(o.User.Email, e, StringComparison.Ordinal))).ToList();
            if (desconhecidos.Count > 0)
            {
                throw new IdentityValidationException($"Não são operadores da plataforma: {string.Join(", ", desconhecidos)}. Nada foi aplicado.");
            }

            var selecionados = operadores
                .Where(o => normalizados.Contains(o.User.Email) || o.Grants.Any(g => g.OrganizationId is null && roles.Contains(g.Role)))
                .ToList();
            var removidas = new List<string>();
            var preservadas = new List<string>();
            foreach (var operador in selecionados)
            {
                var transicao = operador.Overrides.Where(IsTransitionRestriction).ToList();
                if (!confirm || transicao.Count == 0)
                {
                    removidas.AddRange(transicao.Where(o => !o.IsIndividualRestriction()).Select(o => $"{operador.User.Email}:{o.Permission}"));
                    preservadas.AddRange(transicao.Where(o => o.IsIndividualRestriction()).Select(o => $"{operador.User.Email}:{o.Permission}"));
                    continue;
                }

                foreach (var restricao in transicao)
                {
                    var atual = await _store.FindOverrideAsync(operador.User.Id, null, restricao.Permission, ct);
                    if (atual is not null && IsTransitionRestriction(atual))
                    {
                        (atual.IsIndividualRestriction() ? preservadas : removidas).Add($"{operador.User.Email}:{restricao.Permission}");
                        await _store.ResolveCommercialApprovalAsync(atual, ct); // R2: sem restrição individual remove; com ela, só encerra a pendência (a restrição é preservada)
                    }
                }

                await _store.AddPendingAuditAsync(
                    PendingAudit.Create(contexto.TenantId, new AuditEntry(CommercialAuditOperations.AccessApprove, "user", operador.User.Id.ToString(), AuditOutcome.Success), null, contexto.Origin, agora), ct);
            }

            var depois = confirm ? (await _store.ListTenantScopeUsersAsync(agora, ct)).Where(o => selecionados.Any(s => s.User.Id == o.User.Id)).ToList() : selecionados;
            return new CommercialAccessApproval(confirm, depois.Select(ToRow).ToList(), removidas, preservadas);
        }, cancellationToken);
    }

    private async Task RequireSystemPlatformAsync(CancellationToken cancellationToken)
    {
        var contexto = _context.GetRequired();
        if (!contexto.IsSystem || await _tenants.FindByIdAsync(contexto.TenantId, cancellationToken) is not { Kind: TenantKind.Platform })
        {
            throw new AccessDeniedException(Permission.PlatformPermissionManage);
        }
    }

    private static bool IsOperator(UserDetail d) => d.Grants.Any(g => g.OrganizationId is null && g.Role.IsPlatform());

    /// <summary>
    /// A APROVAÇÃO COMERCIAL PENDENTE (marca explícita gravada pelas migrations da transição; R2, Prompt 09). Só a aprovação expressa (<see cref="ApproveAsync"/>) a encerra: sem restrição individual a linha sai; com
    /// restrição individual (autor) a linha fica e só a pendência acaba. A administração de operadores pode registrar ou retirar a restrição individual de uma permissão pendente, mas nunca a torna efetiva.
    /// </summary>
    public static bool IsTransitionRestriction(UserPermissionOverride o) => o.IsCommercialApprovalPending();

    private static CommercialAccessRow ToRow(UserDetail d)
    {
        var papel = d.Grants.FirstOrDefault(g => g.OrganizationId is null)?.Role;
        var doPapel = d.Grants.Where(g => g.OrganizationId is null).SelectMany(g => RolePermissions.Expand(g.Role, null)).Select(p => p.Permission).Where(PlatformPermissions.Commercial.Contains).Distinct().ToList();
        var efetivas = EffectivePermissions.Compute(d.Grants, d.Overrides).Select(g => g.Permission).Where(PlatformPermissions.Commercial.Contains).Distinct().ToList();
        var daTransicao = d.Overrides.Where(IsTransitionRestriction).Select(o => o.Permission.ToString()).ToList();
        var manuais = d.Overrides.Where(o => o.Effect == OverrideEffect.Deny && o.CreatedByUserId is not null && PlatformPermissions.Commercial.Contains(o.Permission)).Select(o => o.Permission.ToString()).ToList();
        return new CommercialAccessRow(d.User.Id, d.User.Email, d.User.DisplayName, d.DisplayStatus, papel?.ToString(), doPapel.Select(p => p.ToString()).ToList(), daTransicao, manuais, efetivas.Select(p => p.ToString()).ToList());
    }
}
