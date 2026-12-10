using IaBimeta.Identity.Application;
using IaBimeta.Identity.Domain;
using IaBimeta.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace IaBimeta.Identity.Infrastructure;

/// <summary>
/// Operações anteriores à existência de um contexto (autenticação). É a única parte do módulo que contorna o filtro
/// global, e o faz de forma estreita: toda leitura leva o predicado explícito do tenant informado (ou busca a sessão
/// pelo hash único e não enumerável), e toda gravação roda dentro do escopo de tenant da autenticação, que o
/// <c>SaveChanges</c> continua verificando. Nunca lista nem alcança dados de outro tenant.
/// </summary>
internal sealed class AuthenticationStore : IAuthenticationStore
{
    private readonly IdentityDbContext _db;

    public AuthenticationStore(IdentityDbContext db)
    {
        _db = db;
    }

    public Task<User?> FindUserByEmailAsync(TenantId tenantId, string normalizedEmail, CancellationToken cancellationToken) =>
        _db.Users.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(u => u.TenantId == tenantId && u.Email == normalizedEmail, cancellationToken);

    public Task<User?> FindUserByIdAsync(TenantId tenantId, Guid userId, CancellationToken cancellationToken) =>
        _db.Users.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(u => u.TenantId == tenantId && u.Id == userId, cancellationToken);

    public Task<Session?> FindSessionByTokenHashAsync(byte[] tokenHash, CancellationToken cancellationToken) =>
        _db.Sessions.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.TokenHash == tokenHash, cancellationToken);

    public async Task<SessionAddOutcome> AddSessionAsync(Session session, string? expectedPasswordHash, CancellationToken cancellationToken)
    {
        using var escopo = _db.UseAuthenticationTenant(session.TenantId);
        var propria = _db.Database.CurrentTransaction is null;
        await using var transacao = propria ? await _db.Database.BeginTransactionAsync(cancellationToken) : null;

        // Trava a linha do usuário em modo COMPARTILHADO e confere que ele continua ativo, na mesma transação que grava a sessão: a desativação (que atualiza a linha e revoga as sessões existentes) espera esta confirmação ou a antecede,
        // nunca se intercala. Sem isso, um login concorrente inseria a sessão DEPOIS da revogação e ela voltava a valer na reativação. Uma conexão só (sem segunda conexão dentro da transação).
        // E071-08-03: a mesma leitura sob a trava devolve o hash VIGENTE (a linha esperou a confirmação de uma redefinição concorrente, que conflita com FOR SHARE, e vem na versão mais recente). Se não é o hash contra o qual a senha foi
        // validada, a validação é obsoleta e a sessão NÃO é gravada. A redefinição que chegar depois da confirmação desta sessão a revoga (ela trava e revoga as sessões do usuário).
        var vigente = await _db.Database
            .SqlQuery<string>($"SELECT password_hash AS \"Value\" FROM identity.users WHERE tenant_id = {session.TenantId.Value} AND id = {session.UserId} AND status = 'Active' FOR SHARE")
            .ToListAsync(cancellationToken);
        if (vigente.Count == 0)
        {
            return SessionAddOutcome.UserNotActive;
        }

        if (expectedPasswordHash is not null && !string.Equals(vigente[0], expectedPasswordHash, StringComparison.Ordinal))
        {
            return SessionAddOutcome.CredentialChanged;
        }

        _db.Sessions.Add(session);
        await _db.SaveChangesAsync(cancellationToken);
        if (transacao is not null)
        {
            await transacao.CommitAsync(cancellationToken);
        }

        return SessionAddOutcome.Created;
    }

    public async Task<bool> UpdatePasswordHashAsync(TenantId tenantId, Guid userId, string expectedCurrentHash, string newHash, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(newHash);

        // E071-08-03: UPDATE condicional (o predicado do hash é reavaliado contra a versão mais recente da linha depois de esperar uma transação concorrente que a tenha alterado): um hash substituído por redefinição, troca ou outra
        // regravação não é restaurado. Sem leitura-e-gravação por rastreamento (que sobrescrevia cegamente).
        return await _db.Users.IgnoreQueryFilters()
            .Where(u => u.TenantId == tenantId && u.Id == userId && u.PasswordHash == expectedCurrentHash)
            .ExecuteUpdateAsync(set => set.SetProperty(u => u.PasswordHash, newHash), cancellationToken) == 1;
    }

    public async Task<IReadOnlyList<UserOrganizationGrant>> ListGrantsAsync(TenantId tenantId, Guid userId, CancellationToken cancellationToken) =>
        await _db.Grants.IgnoreQueryFilters().AsNoTracking()
            .Where(g => g.TenantId == tenantId && g.UserId == userId)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<UserPermissionOverride>> ListOverridesAsync(TenantId tenantId, Guid userId, CancellationToken cancellationToken) =>
        await _db.PermissionOverrides.IgnoreQueryFilters().AsNoTracking()
            .Where(o => o.TenantId == tenantId && o.UserId == userId)
            .ToListAsync(cancellationToken);

    public async Task<bool> ActivatePendingUserAsync(TenantId tenantId, Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await _db.Users.IgnoreQueryFilters()
            .Where(u => u.TenantId == tenantId && u.Id == userId && u.Status == UserStatus.Pending)
            .ExecuteUpdateAsync(set => set.SetProperty(u => u.Status, UserStatus.Active).SetProperty(u => u.StatusChangedAt, now).SetProperty(u => u.IsInitialAdministrator, false), cancellationToken) == 1;

    public Task<LoginThrottle?> FindLoginThrottleAsync(TenantId tenantId, string key, CancellationToken cancellationToken) =>
        _db.LoginThrottles.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(t => t.TenantId == tenantId && t.Key == key, cancellationToken);

    public async Task<bool> RecordLoginFailureAsync(TenantId tenantId, string key, DateTimeOffset now, LoginThrottlePolicy policy, CancellationToken cancellationToken)
    {
        using var escopo = _db.UseAuthenticationTenant(tenantId);
        await using var transacao = await _db.Database.BeginTransactionAsync(cancellationToken);

        // Garante a linha E a trava na MESMA instrução (E1-R): com DO NOTHING a linha era vista, a limpeza do vencedor da redefinição a apagava e o SELECT ... FOR UPDATE seguinte não achava nada. O DO UPDATE trava a linha existente (ou cria a nova) de forma atômica: falhas simultâneas do mesmo e-mail se enfileiram, e nenhuma contagem se perde.
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $@"INSERT INTO identity.login_throttles (tenant_id, throttle_key, failed_count, window_started_at, locked_until)
               VALUES ({tenantId.Value}, {key}, 0, {now}, NULL)
               ON CONFLICT (tenant_id, throttle_key) DO UPDATE SET throttle_key = EXCLUDED.throttle_key",
            cancellationToken);
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM identity.login_throttles WHERE tenant_id = {tenantId.Value} AND throttle_key = {key} FOR UPDATE",
            cancellationToken);

        var contagem = await _db.LoginThrottles.IgnoreQueryFilters()
            .SingleAsync(t => t.TenantId == tenantId && t.Key == key, cancellationToken);
        var bloqueou = contagem.RegisterFailure(now, policy);

        await _db.SaveChangesAsync(cancellationToken);
        await transacao.CommitAsync(cancellationToken);
        return bloqueou;
    }

    public async Task ClearLoginThrottleAsync(TenantId tenantId, string key, CancellationToken cancellationToken)
    {
        await _db.LoginThrottles.IgnoreQueryFilters()
            .Where(t => t.TenantId == tenantId && t.Key == key)
            .ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<int> RevokeSessionsAsync(TenantId tenantId, Guid userId, Guid? exceptSessionId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Só as sessões ATIVAS do usuário NESTE tenant (predicado explícito): as já revogadas ou expiradas ficam como estão.
        return await _db.Sessions.IgnoreQueryFilters()
            .Where(s => s.TenantId == tenantId && s.UserId == userId && s.RevokedAt == null && s.ExpiresAt > now && (exceptSessionId == null || s.Id != exceptSessionId))
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.RevokedAt, now), cancellationToken);
    }

    public async Task<bool> RevokeSessionAsync(TenantId tenantId, Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        using var escopo = _db.UseAuthenticationTenant(tenantId);

        // Só ESTA sessão e só NESTE tenant (predicado explícito): o login é anônimo e não há RequestContext, então o repositório de sessões comum (filtro global por tenant) não enxerga a linha.
        return await _db.Sessions.IgnoreQueryFilters()
            .Where(s => s.TenantId == tenantId && s.Id == sessionId && s.RevokedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.RevokedAt, now), cancellationToken) == 1;
    }

    public async Task<int> RevokeAllSessionsAsync(TenantId tenantId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        return await _db.Sessions.IgnoreQueryFilters()
            .Where(s => s.TenantId == tenantId && s.RevokedAt == null && s.ExpiresAt > now)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.RevokedAt, now), cancellationToken);
    }

    public async Task AddPasswordResetTokenAsync(PasswordResetToken token, DateTimeOffset now, CancellationToken cancellationToken)
    {
        using var escopo = _db.UseAuthenticationTenant(token.TenantId);
        // Dentro da trava de admissão já existe uma transação: só a reaproveita (quem a abriu a conclui).
        var propria = _db.Database.CurrentTransaction is null;
        await using var transacao = propria ? await _db.Database.BeginTransactionAsync(cancellationToken) : null;

        await RevokeUnusedAsync(token.TenantId, token.UserId, now, cancellationToken);
        _db.PasswordResetTokens.Add(token);
        await _db.SaveChangesAsync(cancellationToken);
        if (transacao is not null)
        {
            await transacao.CommitAsync(cancellationToken);
        }
    }

    public Task RevokePasswordResetTokensAsync(TenantId tenantId, Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        RevokeUnusedAsync(tenantId, userId, now, cancellationToken);

    public async Task<bool> TryConsumePasswordResetTokenAsync(TenantId tenantId, Guid userId, byte[] tokenHash, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Atômico: o UPDATE condicional tem no máximo um vencedor (UsedAt é a marca de uso; RevokedAt e ExpiresAt fecham o resto).
        var alteradas = await _db.PasswordResetTokens.IgnoreQueryFilters()
            .Where(t => t.TenantId == tenantId && t.UserId == userId && t.TokenHash == tokenHash && t.UsedAt == null && t.RevokedAt == null && t.ExpiresAt > now)
            .ExecuteUpdateAsync(set => set.SetProperty(t => t.UsedAt, now), cancellationToken);
        return alteradas == 1;
    }

    public async Task<CredentialChangeResult> ReplaceCredentialAsync(CredentialChange change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);

        // E071-06-04: UMA transação local (sem a trava de admissão do tenant: nada aqui muda vagas nem autoridade). Dentro da trava de admissão já existe uma transação: só a reaproveita (quem a abriu a conclui ou desfaz).
        // Um único escopo de tenant da autenticação para a transação inteira (os métodos públicos que abrem o próprio escopo não são chamados daqui: o escopo interno, ao terminar, apagaria o do chamador).
        using var escopo = _db.UseAuthenticationTenant(change.TenantId);
        var propria = _db.Database.CurrentTransaction is null;
        await using var transacao = propria ? await _db.Database.BeginTransactionAsync(cancellationToken) : null;

        User? usuario = null;
        try
        {
            // ORDEM CANÔNICA DE TRAVAS (E071-06-04, revisão): usuário, sessões, tokens, a mesma de DeactivateAsync/CancelAdmission/PlatformOperator (a linha de users primeiro, depois as sessões e então os tokens). Sem isso, as
            // atualizações de sessões e tokens vinham ANTES do UPDATE da linha do usuário e fechavam ciclo (40P01) com uma desativação concorrente. As travas de linha são explícitas e tomadas ANTES de qualquer escrita; NO KEY UPDATE é o modo
            // do UPDATE de coluna comum (não conflita com a trava de FK de quem só insere token). Não toma a trava de admissão do tenant.
            await _db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT 1 FROM identity.users WHERE tenant_id = {change.TenantId.Value} AND id = {change.UserId} FOR NO KEY UPDATE",
                cancellationToken);
            var sessoesVivas = await _db.Database.SqlQuery<Guid>(
                $"SELECT id AS \"Value\" FROM identity.sessions WHERE tenant_id = {change.TenantId.Value} AND user_id = {change.UserId} AND revoked_at IS NULL ORDER BY id FOR UPDATE")
                .ToListAsync(cancellationToken);
            await _db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT id FROM identity.password_reset_tokens WHERE tenant_id = {change.TenantId.Value} AND user_id = {change.UserId} AND used_at IS NULL AND revoked_at IS NULL ORDER BY id FOR UPDATE",
                cancellationToken);

            // E071-08-03: com a linha do usuário TRAVADA, a validação feita antes da trava (senha atual, situação cadastral, sessão que autorizou a operação) é CONFERIDA contra o estado persistido mais recente. Projeção sem rastreamento (nunca a
            // instância do mapa de identidade, que pode ser anterior à trava). A redefinição concorrente que confirmou antes de esta trava ser concedida deixa o hash e as sessões diferentes dos validados: a troca é recusada sem gravar nada
            // (a transação própria é desfeita ao sair) e quem chama decide revalidar. O PBKDF2 da senha atual continua FORA da seção crítica: aqui só há comparação de texto.
            var atual = await _db.Users.IgnoreQueryFilters().AsNoTracking()
                .Where(u => u.TenantId == change.TenantId && u.Id == change.UserId)
                .Select(u => new { u.PasswordHash, u.Status })
                .FirstOrDefaultAsync(cancellationToken)
                ?? throw new InvalidOperationException("Usuário da troca de credencial não encontrado."); // falha fechado: nunca consome o token nem grava evento sem o usuário
            if ((change.ExpectedStatus is { } esperada && atual.Status != esperada)
                || (change.RequireKeptSessionActive && change.KeepSessionId is { } mantida && !sessoesVivas.Contains(mantida)))
            {
                return new CredentialChangeResult(false, 0, CredentialChangeFailure.StateChanged);
            }

            if (change.ExpectedPasswordHash is { } validado && !string.Equals(atual.PasswordHash, validado, StringComparison.Ordinal))
            {
                return new CredentialChangeResult(false, 0, CredentialChangeFailure.CredentialChanged);
            }

            // O consumo condicional do token vem logo depois das travas e das conferências: se perde (usado, revogado, expirado), nada foi escrito e a transação própria é desfeita ao sair.
            if (change.ConsumeResetTokenHash is { } hash
                && !await TryConsumePasswordResetTokenAsync(change.TenantId, change.UserId, hash, change.Now, cancellationToken))
            {
                return new CredentialChangeResult(false, 0, CredentialChangeFailure.TokenNotConsumable);
            }

            usuario = await _db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.TenantId == change.TenantId && u.Id == change.UserId, cancellationToken)
                ?? throw new InvalidOperationException("Usuário da troca de credencial não encontrado.");

            usuario.ReplacePasswordHash(change.NewHash()); // o PBKDF2 só roda DEPOIS do consumo do token (token errado nunca paga o custo)
            var revogadas = await RevokeSessionsAsync(change.TenantId, change.UserId, change.KeepSessionId, change.Now, cancellationToken);
            await RevokeUnusedAsync(change.TenantId, change.UserId, change.Now, cancellationToken);
            foreach (var chave in change.ClearThrottleKeys)
            {
                await ClearLoginThrottleAsync(change.TenantId, chave, cancellationToken);
            }

            _db.AuditOutbox.Add(change.Success);
            if (revogadas > 0 && change.SessionsRevoked is not null)
            {
                _db.AuditOutbox.Add(change.SessionsRevoked);
            }

            await _db.SaveChangesAsync(cancellationToken);
            if (transacao is not null)
            {
                await transacao.CommitAsync(cancellationToken);
            }

            return new CredentialChangeResult(true, revogadas);
        }
        catch
        {
            // Depois de uma gravação desfeita NADA do que ela adicionou pode continuar rastreado: o próximo SaveChanges do mesmo contexto não pode persistir um sucesso (ou o hash) de uma troca que NÃO aconteceu.
            DetachIfTracked(change.Success);
            if (change.SessionsRevoked is not null)
            {
                DetachIfTracked(change.SessionsRevoked);
            }

            if (usuario is not null)
            {
                DetachIfTracked(usuario);
            }

            throw;
        }
    }

    private void DetachIfTracked(object entidade)
    {
        var entrada = _db.Entry(entidade);
        if (entrada.State != EntityState.Detached)
        {
            entrada.State = EntityState.Detached;
        }
    }

    private async Task RevokeUnusedAsync(TenantId tenantId, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await _db.PasswordResetTokens.IgnoreQueryFilters()
            .Where(t => t.TenantId == tenantId && t.UserId == userId && t.UsedAt == null && t.RevokedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(t => t.RevokedAt, now), cancellationToken);
    }
}
