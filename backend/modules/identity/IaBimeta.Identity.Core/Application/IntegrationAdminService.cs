using IaBimeta.Audit.Contracts;
using IaBimeta.Audit.Contracts.Commands;
using IaBimeta.Identity.Contracts.Queries;
using IaBimeta.Identity.Domain;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Contracts.Queries;

namespace IaBimeta.Identity.Application;

/// <summary>
/// Administração das conexões de integração do Embedded (ADR 0039): conexões, chaves, vínculos de identidade externa e revogação de sessões embutidas. Só quem tem <see cref="Permission.EmbedManage"/> (concessão
/// de escopo do tenant) administra; o tenant vem do contexto confiável. Toda mudança é auditada SEM segredo, sem ticket e sem token. O segredo de uma chave aparece uma única vez, na criação.
/// </summary>
public sealed class IntegrationAdminService
{
    private readonly IEmbeddedStore _store;
    private readonly IAuthenticationStore _auth;
    private readonly IOrganizationDirectory _organizations;
    private readonly IIntegrationSecretProtector _protector;
    private readonly IdentityOptions _options;
    private readonly IRequestContextAccessor _context;
    private readonly TimeProvider _clock;
    private readonly IAuditWriter _audit;
    private readonly UserAdmissionGuard _guard;
    private readonly UserAdminService _admin;

    public IntegrationAdminService(
        IEmbeddedStore store,
        IAuthenticationStore auth,
        IOrganizationDirectory organizations,
        IIntegrationSecretProtector protector,
        IdentityOptions options,
        IRequestContextAccessor context,
        TimeProvider clock,
        IAuditWriter audit,
        UserAdmissionGuard guard,
        UserAdminService admin)
    {
        _admin = admin;
        _store = store;
        _auth = auth;
        _organizations = organizations;
        _protector = protector;
        _options = options;
        _context = context;
        _clock = clock;
        _audit = audit;
        _guard = guard;
    }

    public async Task<ConnectionView> CreateConnectionAsync(
        Guid organizationId, string? name, EmbeddedMode mode, ProvisioningMode provisioning, IEnumerable<string>? allowedOrigins, bool allowStartConversation, CancellationToken cancellationToken = default)
    {
        var contexto = await RequireAdminAsync("identity.embed.connection.create", "organization", organizationId.ToString(), cancellationToken);
        if (!await _organizations.ExistsAsync(organizationId, cancellationToken))
        {
            throw new IdentityResourceNotFoundException("Organização");
        }

        var conexao = IntegrationConnection.Create(contexto.TenantId, organizationId, name, mode, provisioning, allowedOrigins, allowStartConversation, _clock.GetUtcNow(), contexto.Principal?.UserId);
        // E071-08-01: a autoridade é relida SOB a trava de admissão do tenant, no ponto efetivo da escrita (a verificação de cima é só recusa rápida).
        await _store.AddConnectionAsync(conexao, Pending(contexto, "identity.embed.connection.create", "integration_connection", conexao.Id.ToString()), AutorizarNaAdmissao(contexto, "identity.embed.connection.create", "organization", organizationId.ToString()), cancellationToken);
        return ConnectionView.From(conexao);
    }

    public async Task<IReadOnlyList<ConnectionView>> ListConnectionsAsync(CancellationToken cancellationToken = default)
    {
        var contexto = await RequireAdminAsync("identity.embed.connection.list", "integration_connection", null, cancellationToken);
        return (await _store.ListConnectionsAsync(contexto.TenantId, cancellationToken)).Select(ConnectionView.From).ToList();
    }

    public async Task<ConnectionView> GetConnectionAsync(Guid connectionId, CancellationToken cancellationToken = default)
    {
        var contexto = await RequireAdminAsync("identity.embed.connection.get", "integration_connection", connectionId.ToString(), cancellationToken);
        return ConnectionView.From(await LoadAsync(contexto.TenantId, connectionId, forUpdate: false, cancellationToken));
    }

    public async Task<ConnectionView> UpdateConnectionAsync(
        Guid connectionId, string? name, EmbeddedMode mode, ProvisioningMode provisioning, IEnumerable<string>? allowedOrigins, bool allowStartConversation, CancellationToken cancellationToken = default)
    {
        var contexto = await RequireAdminAsync("identity.embed.connection.update", "integration_connection", connectionId.ToString(), cancellationToken);
        var conexao = await LoadAsync(contexto.TenantId, connectionId, forUpdate: true, cancellationToken);
        conexao.UpdateSettings(name, mode, provisioning, allowedOrigins, allowStartConversation, _clock.GetUtcNow());
        await _store.SaveChangesAsync(contexto.TenantId, Pending(contexto, "identity.embed.connection.update", "integration_connection", conexao.Id.ToString()), AutorizarNaAdmissao(contexto, "identity.embed.connection.update", "integration_connection", connectionId.ToString()), cancellationToken);
        return ConnectionView.From(conexao);
    }

    /// <summary>Desativar a conexão revoga também as sessões embutidas dela (e as chaves deixam de autenticar na hora).</summary>
    public async Task<ConnectionView> SetConnectionStatusAsync(Guid connectionId, ConnectionStatus status, CancellationToken cancellationToken = default)
    {
        var operacao = status == ConnectionStatus.Active ? "identity.embed.connection.enable" : "identity.embed.connection.disable";
        var contexto = await RequireAdminAsync(operacao, "integration_connection", connectionId.ToString(), cancellationToken);
        var conexao = await LoadAsync(contexto.TenantId, connectionId, forUpdate: true, cancellationToken);
        var agora = _clock.GetUtcNow();
        conexao.SetStatus(status, agora);

        // O estado novo, a marca de revogação (só ao desativar) e a entrada de auditoria confirmam JUNTOS (a entrada é gravada mesmo sem mudança: a ação foi pedida e atendida). O que segue é só a limpeza física das
        // sessões e tickets, idempotente e repetível: a segurança já está na marca, que a reativação não desfaz.
        var marca = status == ConnectionStatus.Disabled ? agora : (DateTimeOffset?)null;
        await _store.SaveConnectionStatusAsync(contexto.TenantId, connectionId, Pending(contexto, operacao, "integration_connection", conexao.Id.ToString()), marca, AutorizarNaAdmissao(contexto, operacao, "integration_connection", connectionId.ToString()), cancellationToken);

        if (status == ConnectionStatus.Disabled)
        {
            await _store.RevokeEmbeddedSessionsAsync(contexto.TenantId, connectionId, null, null, agora, cancellationToken);
        }

        return ConnectionView.From(conexao);
    }

    /// <summary>Cria uma chave. O segredo é devolvido aqui, uma única vez.</summary>
    /// <exception cref="EmbeddedConflictException">A conexão já tem o número máximo de chaves ativas.</exception>
    public Task<CreatedKeyView> CreateKeyAsync(Guid connectionId, CancellationToken cancellationToken = default) =>
        AddKeyAsync(connectionId, rotate: false, grace: null, cancellationToken);

    /// <summary>
    /// Rotação: cria a chave nova e programa o fim das antigas utilizáveis (carência padrão de 24 h, no máximo 7 dias), para o ERP trocar sem parada.
    /// </summary>
    public Task<CreatedKeyView> RotateKeyAsync(Guid connectionId, TimeSpan? grace, CancellationToken cancellationToken = default) =>
        AddKeyAsync(connectionId, rotate: true, grace, cancellationToken);

    public async Task<IReadOnlyList<KeyView>> ListKeysAsync(Guid connectionId, CancellationToken cancellationToken = default)
    {
        var contexto = await RequireAdminAsync("identity.embed.key.list", "integration_connection", connectionId.ToString(), cancellationToken);
        _ = await LoadAsync(contexto.TenantId, connectionId, forUpdate: false, cancellationToken);
        return (await _store.ListKeysAsync(contexto.TenantId, connectionId, cancellationToken)).Select(KeyView.From).ToList();
    }

    public async Task RevokeKeyAsync(Guid connectionId, string? keyId, CancellationToken cancellationToken = default)
    {
        var contexto = await RequireAdminAsync("identity.embed.key.revoke", "integration_connection", connectionId.ToString(), cancellationToken);
        _ = await LoadAsync(contexto.TenantId, connectionId, forUpdate: false, cancellationToken);
        if (!IntegrationKey.TryParsePublicId(keyId, out var id)
            || !await _store.RevokeKeyAsync(contexto.TenantId, connectionId, id, Pending(contexto, "identity.embed.key.revoke", "integration_key", id.ToString("N")), _clock.GetUtcNow(), AutorizarNaAdmissao(contexto, "identity.embed.key.revoke", "integration_connection", connectionId.ToString()), cancellationToken))
        {
            throw new IdentityResourceNotFoundException("Chave");
        }
    }

    /// <summary>
    /// Mapeia, explicitamente, um usuário do ERP a um usuário interno EXISTENTE. Nunca por coincidência de e-mail: o administrador indica o usuário. Conta administrativa, sem acesso à organização da conexão ou federada
    /// é recusada.
    /// </summary>
    /// <exception cref="ExternalIdentityTargetNotAllowedException">O alvo não pode ser vinculado.</exception>
    /// <exception cref="EmbeddedConflictException">O usuário externo ou o interno já têm vínculo nesta conexão.</exception>
    public async Task<ExternalIdentityView> MapIdentityAsync(Guid connectionId, string? externalUserId, Guid userId, CancellationToken cancellationToken = default)
    {
        var contexto = await RequireAdminAsync("identity.embed.identity.map", "integration_connection", connectionId.ToString(), cancellationToken);
        var conexao = await LoadAsync(contexto.TenantId, connectionId, forUpdate: false, cancellationToken);

        var externo = ExternalIdentity.NormalizeExternalUserId(externalUserId);
        // A elegibilidade do alvo é conferida aqui (recusa rápida) e RELIDA sob a trava de admissão, junto da autoridade (a desativação, a concessão e a federação do usuário também tomam essa trava): nenhum vínculo nasce de um alvo que deixou de ser elegível.
        async Task ValidarAlvoAsync(CancellationToken ct)
        {
            var usuario = await _auth.FindUserByIdAsync(contexto.TenantId, userId, ct) ?? throw new IdentityResourceNotFoundException("Usuário");
            if (usuario.AuthMode == UserAuthMode.Federated)
            {
                await DenyAsync("identity.embed.identity.map", userId, ct);
                throw new ExternalIdentityTargetNotAllowedException("Usuário federado só é vinculado pela própria criação.");
            }

            if (usuario.Status != UserStatus.Active)
            {
                await DenyAsync("identity.embed.identity.map", userId, ct);
                throw new ExternalIdentityTargetNotAllowedException("Só um usuário ativo pode ser vinculado.");
            }

            var concessoes = await _auth.ListGrantsAsync(contexto.TenantId, userId, ct);
            if (!EmbeddedSessionPolicy.IsEligible(concessoes, conexao.OrganizationId, out var motivo))
            {
                await DenyAsync("identity.embed.identity.map", userId, ct);
                throw new ExternalIdentityTargetNotAllowedException(motivo);
            }
        }

        await ValidarAlvoAsync(cancellationToken);
        var autorizar = AutorizarNaAdmissao(contexto, "identity.embed.identity.map", "integration_connection", connectionId.ToString());
        async Task AutorizarEReverAlvoAsync(CancellationToken ct)
        {
            await autorizar(ct);
            await ValidarAlvoAsync(ct);
        }

        var vinculo = ExternalIdentity.Create(contexto.TenantId, connectionId, externo, userId, IdentitySource.Mapped, _clock.GetUtcNow(), contexto.Principal?.UserId);
        if (!await _store.TryAddIdentityAsync(vinculo, Pending(contexto, "identity.embed.identity.map", "external_identity", vinculo.Id.ToString()), AutorizarEReverAlvoAsync, cancellationToken))
        {
            throw new EmbeddedConflictException("Este usuário externo ou este usuário interno já tem vínculo nesta conexão.");
        }

        return ExternalIdentityView.From(vinculo);
    }

    public async Task<IReadOnlyList<ExternalIdentityView>> ListIdentitiesAsync(Guid connectionId, CancellationToken cancellationToken = default)
    {
        var contexto = await RequireAdminAsync("identity.embed.identity.list", "integration_connection", connectionId.ToString(), cancellationToken);
        _ = await LoadAsync(contexto.TenantId, connectionId, forUpdate: false, cancellationToken);
        return (await _store.ListIdentitiesAsync(contexto.TenantId, connectionId, cancellationToken)).Select(ExternalIdentityView.From).ToList();
    }

    /// <summary>Ativa ou desativa o vínculo. Desativar revoga as sessões embutidas desse usuário externo.</summary>
    public async Task SetIdentityStatusAsync(Guid connectionId, Guid identityId, ExternalIdentityStatus status, CancellationToken cancellationToken = default)
    {
        var contexto = await RequireAdminAsync("identity.embed.identity.status", "integration_connection", connectionId.ToString(), cancellationToken);
        _ = await LoadAsync(contexto.TenantId, connectionId, forUpdate: false, cancellationToken);
        var vinculo = await _store.FindIdentityByIdAsync(contexto.TenantId, connectionId, identityId, cancellationToken) ?? throw new IdentityResourceNotFoundException("Vínculo");

        // Ao desativar: estado, marca de revogação e auditoria confirmam juntos; depois só a limpeza física (repetível).
        var agora = _clock.GetUtcNow();
        // Reativar o vínculo de um usuário federado ATIVO devolve a vaga que ele ocupa: confere o limite sob a trava de admissão (reativar quem já foi admitido não é ingresso novo, então não exige o cadastro habilitado).
        // A decisão de exigir vaga é do STORE, sob a trava e com o estado relido dentro da transação (a leitura de antes da transação não decide nada): aqui só se informa a verificação a fazer se a transição aumentar o uso.
        // Reativar quem já foi admitido não é ingresso novo, então não exige o cadastro habilitado (só vaga).
        Func<CancellationToken, Task>? admitir = status == ExternalIdentityStatus.Active ? ct => _guard.RequireSeatForReactivationAsync(contexto.TenantId, agora, ct) : null;

        await _store.SetIdentityStatusAsync(contexto.TenantId, connectionId, identityId, status, Pending(contexto, "identity.embed.identity.status", "external_identity", identityId.ToString()), agora, admitir, AutorizarNaAdmissao(contexto, "identity.embed.identity.status", "integration_connection", connectionId.ToString()), cancellationToken);
        if (status == ExternalIdentityStatus.Disabled)
        {
            await _store.RevokeEmbeddedSessionsAsync(contexto.TenantId, connectionId, vinculo.ExternalUserId, null, agora, cancellationToken);
        }
    }

    /// <summary>Revoga as sessões embutidas ativas da conexão (de um usuário externo, se informado). Devolve quantas revogou.</summary>
    public async Task<int> RevokeSessionsAsync(Guid connectionId, string? externalUserId, CancellationToken cancellationToken = default)
    {
        var contexto = await RequireAdminAsync("identity.embed.session.revoke", "integration_connection", connectionId.ToString(), cancellationToken);
        _ = await LoadAsync(contexto.TenantId, connectionId, forUpdate: false, cancellationToken);
        var externo = string.IsNullOrWhiteSpace(externalUserId) ? null : ExternalIdentity.NormalizeExternalUserId(externalUserId);
        return await _store.RevokeEmbeddedSessionsAsAdminAsync(contexto.TenantId, connectionId, externo, Pending(contexto, "identity.embed.session.revoke", "integration_connection", connectionId.ToString()), _clock.GetUtcNow(), AutorizarNaAdmissao(contexto, "identity.embed.session.revoke", "integration_connection", connectionId.ToString()), cancellationToken);
    }

    private async Task<CreatedKeyView> AddKeyAsync(Guid connectionId, bool rotate, TimeSpan? grace, CancellationToken cancellationToken)
    {
        var operacao = rotate ? "identity.embed.key.rotate" : "identity.embed.key.create";
        var contexto = await RequireAdminAsync(operacao, "integration_connection", connectionId.ToString(), cancellationToken);
        _ = await LoadAsync(contexto.TenantId, connectionId, forUpdate: false, cancellationToken);

        if (!_protector.IsConfigured)
        {
            throw new EmbeddedUnavailableException("secrets-unavailable");
        }

        var agora = _clock.GetUtcNow();
        DateTimeOffset? fimDasAntigas = null;
        if (rotate)
        {
            var carencia = grace ?? _options.IntegrationKeyRotationGrace;
            if (carencia <= TimeSpan.Zero || carencia > TimeSpan.FromDays(7))
            {
                throw new IdentityValidationException("A carência da rotação deve ser positiva e de no máximo 7 dias.");
            }

            fimDasAntigas = agora + carencia;
        }

        var (id, segredo) = IntegrationKey.GenerateIdentifiers();
        var protegido = _protector.Protect(segredo, new IntegrationSecretBinding(contexto.TenantId, connectionId, id));
        var chave = IntegrationKey.Create(contexto.TenantId, connectionId, id, protegido.MasterKeyId, protegido.Ciphertext, agora, contexto.Principal?.UserId);
        // A chave, o vencimento programado das antigas e a entrada de auditoria confirmam na MESMA transação; o segredo só sai daqui depois do commit e a trilha nunca falha depois dele.
        // E071-06-02: a chave é uma CREDENCIAL, então a autoridade é decidida no ponto efetivo da admissão: o store toma a trava de admissão do tenant (a mesma de toda alteração de autoridade) ANTES da trava da conexão e, sob ela,
        // chama este delegado, que relê a autoridade persistida do responsável (cruzada com a da requisição: a interseção) e exige EmbedManage de novo. A verificação de cima fica como recusa rápida; esta é a que vale. Se negar, nada é gravado.
        // Uma retirada de EmbedManage que confirmou antes desta admissão impede a emissão; a que vier depois espera esta transação (a chave admitida vale; chaves já emitidas não são revogadas por isto).
        Task Autorizar(CancellationToken ct) => AuthorizeKeyIssueAsync(contexto, operacao, connectionId, ct);
        if (!await _store.TryAddKeyAsync(chave, fimDasAntigas, Pending(contexto, operacao, "integration_key", id.ToString("N")), agora, Autorizar, cancellationToken))
        {
            throw new EmbeddedConflictException($"A conexão já tem {IntegrationKey.MaxActivePerConnection} chaves ativas: revogue uma antes.");
        }

        return new CreatedKeyView(chave.PublicId, segredo, agora, fimDasAntigas);
    }

    /// <summary>Chamado pelo store SOB a trava de admissão do tenant: relê a autoridade persistida de quem emite (usuário ausente ou inativo, ou sem EmbedManage agora, é negado e a negação é auditada).</summary>
    private Task AuthorizeKeyIssueAsync(RequestContext contexto, string operacao, Guid connectionId, CancellationToken cancellationToken) =>
        AuthorizeAdminWriteAsync(contexto, operacao, "integration_connection", connectionId.ToString(), cancellationToken);

    /// <summary>
    /// E071-08-01: o delegado de autorização de TODA escrita administrativa do Embedded. É chamado pelo store SOB a trava de admissão do tenant (a mesma de toda alteração de autoridade), ANTES de tocar qualquer recurso (ordem:
    /// admissão do tenant, depois o recurso), na mesma transação da escrita: relê a autoridade persistida do responsável, cruza com a da requisição (a interseção) e exige EmbedManage de novo. A verificação feita antes de esperar as travas
    /// ficou só como recusa rápida; esta é a que vale. Usuário ausente ou inativo, ou sem EmbedManage agora, é negado e a negação é auditada; nada é gravado.
    /// </summary>
    private async Task AuthorizeAdminWriteAsync(RequestContext contexto, string operacao, string resourceType, string? resourceId, CancellationToken cancellationToken)
    {
        var atual = await _admin.RefreshAuthorityAsync(contexto, cancellationToken);
        await AuditedAccess.RequireAsync(_audit, atual, Permission.EmbedManage, null, operacao, resourceType, resourceId, cancellationToken);
    }

    private Func<CancellationToken, Task> AutorizarNaAdmissao(RequestContext contexto, string operacao, string resourceType, string? resourceId) =>
        ct => AuthorizeAdminWriteAsync(contexto, operacao, resourceType, resourceId, ct);

    private async Task<IntegrationConnection> LoadAsync(TenantId tenantId, Guid connectionId, bool forUpdate, CancellationToken cancellationToken) =>
        await _store.FindConnectionAsync(tenantId, connectionId, forUpdate, cancellationToken) ?? throw new IdentityResourceNotFoundException("Conexão");

    private async Task<RequestContext> RequireAdminAsync(string operation, string resourceType, string? resourceId, CancellationToken cancellationToken)
    {
        var contexto = _context.GetRequired();
        await AuditedAccess.RequireAsync(_audit, contexto, Permission.EmbedManage, null, operation, resourceType, resourceId, cancellationToken);
        return contexto;
    }

    /// <summary>A entrada de auditoria do SUCESSO guardada na transação do efeito (outbox): ator e origem do contexto do administrador, instante da operação.</summary>
    private PendingAudit Pending(RequestContext contexto, string operation, string resourceType, string resourceId) =>
        PendingAudit.Create(contexto.TenantId, new AuditEntry(operation, resourceType, resourceId, AuditOutcome.Success), contexto.Principal?.UserId, contexto.Origin, _clock.GetUtcNow());

    private Task DenyAsync(string operation, Guid userId, CancellationToken cancellationToken) =>
        _audit.WriteAsync(new AuditEntry(operation, "user", userId.ToString(), AuditOutcome.Denied), cancellationToken);
}
