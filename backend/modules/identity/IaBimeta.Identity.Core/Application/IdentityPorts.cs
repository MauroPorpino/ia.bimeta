using IaBimeta.Identity.Domain;
using IaBimeta.SharedKernel;

namespace IaBimeta.Identity.Application;

/// <summary>Um usuário com a concessão que lhe dá acesso a uma organização.</summary>
public sealed record UserAccess(User User, UserOrganizationGrant Grant);

/// <summary>
/// Porta de persistência dos usuários. Opera sempre dentro do tenant do contexto da operação: um usuário de outro
/// tenant nunca é encontrado nem listado.
/// </summary>
public interface IUserRepository
{
    /// <summary>Grava o usuário e a primeira concessão juntos, ou nenhum dos dois.</summary>
    /// <exception cref="DuplicateUserEmailException">Já existe um usuário com este e-mail neste tenant.</exception>
    Task AddAsync(User user, UserOrganizationGrant initialGrant, CancellationToken cancellationToken);

    Task<User?> FindByIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>O usuário do tenant já rastreado para alteração, ou <c>null</c> se não existe no tenant.</summary>
    Task<User?> FindForUpdateAsync(Guid id, CancellationToken cancellationToken);

    Task<User?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>Porta de persistência das concessões, dentro do tenant do contexto da operação.</summary>
public interface IGrantRepository
{
    /// <summary>A concessão do usuário no escopo informado (organização, ou nulo para o tenant), já rastreada para alteração.</summary>
    Task<UserOrganizationGrant?> FindAsync(Guid userId, Guid? organizationId, CancellationToken cancellationToken);

    Task AddAsync(UserOrganizationGrant grant, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);

    Task RemoveAsync(UserOrganizationGrant grant, CancellationToken cancellationToken);

    Task<IReadOnlyList<UserOrganizationGrant>> ListByUserAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Os usuários com acesso à organização: concessões da própria organização e as de escopo do tenant.</summary>
    Task<IReadOnlyList<UserAccess>> ListAccessAsync(Guid organizationId, CancellationToken cancellationToken);
}

/// <summary>Porta de persistência das sessões, dentro do tenant do contexto da operação.</summary>
public interface ISessionRepository
{
    /// <summary>A sessão, já rastreada para alteração.</summary>
    Task<Session?> FindByIdAsync(Guid id, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Operações anteriores à existência de um contexto (autenticação): o login procura o usuário de um tenant e cria a
/// sessão, e a validação do token precisa achar a sessão para descobrir o tenant. Cada método opera só dentro do
/// tenant informado, ou do tenant da sessão encontrada, e nunca enumera outro tenant.
/// </summary>
public interface IAuthenticationStore
{
    Task<User?> FindUserByEmailAsync(TenantId tenantId, string normalizedEmail, CancellationToken cancellationToken);

    Task<User?> FindUserByIdAsync(TenantId tenantId, Guid userId, CancellationToken cancellationToken);

    /// <summary>Busca pelo hash do token (único e não enumerável). O tenant vem da própria sessão encontrada.</summary>
    Task<Session?> FindSessionByTokenHashAsync(byte[] tokenHash, CancellationToken cancellationToken);

    /// <summary>
    /// Grava a sessão SÓ se o usuário continua ATIVO, confirmando as duas coisas numa transação que trava a linha do usuário em modo compartilhado: a desativação (que atualiza a linha) e a gravação da sessão se serializam, então uma sessão
    /// nunca nasce depois da revogação feita pela desativação. E071-08-03: quando a sessão nasce de uma SENHA validada, <paramref name="expectedPasswordHash"/> é o hash contra o qual ela foi validada; sob a mesma trava, se a credencial
    /// já não é essa (redefinição, troca ou regravação concorrente), nada é gravado (<see cref="SessionAddOutcome.CredentialChanged"/>) e quem chama revalida. Nulo = sessão sem dependência de senha. Nunca grava nem registra o hash.
    /// </summary>
    Task<SessionAddOutcome> AddSessionAsync(Session session, string? expectedPasswordHash, CancellationToken cancellationToken);

    /// <summary>
    /// Regravação técnica do hash (parâmetros mais fortes): SÓ se o hash armazenado ainda é <paramref name="expectedCurrentHash"/>, o que foi validado. E071-08-03: um hash substituído por redefinição, troca ou outra regravação nunca é
    /// restaurado por uma validação obsoleta. Devolve <c>false</c> (nada gravado) quando a credencial mudou; a regravação é só uma otimização e não é repetida.
    /// </summary>
    Task<bool> UpdatePasswordHashAsync(TenantId tenantId, Guid userId, string expectedCurrentHash, string newHash, CancellationToken cancellationToken);

    Task<IReadOnlyList<UserOrganizationGrant>> ListGrantsAsync(TenantId tenantId, Guid userId, CancellationToken cancellationToken);

    /// <summary>Os ajustes individuais de permissão do usuário (restrições e concessões sobre o perfil), para o cálculo das permissões efetivas.</summary>
    Task<IReadOnlyList<UserPermissionOverride>> ListOverridesAsync(TenantId tenantId, Guid userId, CancellationToken cancellationToken);

    /// <summary>Ativa o usuário PENDENTE (primeiro acesso concluído). <c>false</c> se ele já não estava pendente.</summary>
    Task<bool> ActivatePendingUserAsync(TenantId tenantId, Guid userId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>A contagem de falhas do e-mail no tenant, ou <c>null</c> se não há falha registrada.</summary>
    Task<LoginThrottle?> FindLoginThrottleAsync(TenantId tenantId, string key, CancellationToken cancellationToken);

    /// <summary>
    /// Registra uma falha de senha de forma atômica (falhas simultâneas do mesmo e-mail se enfileiram). Devolve
    /// <c>true</c> se esta falha causou o bloqueio.
    /// </summary>
    Task<bool> RecordLoginFailureAsync(TenantId tenantId, string key, DateTimeOffset now, LoginThrottlePolicy policy, CancellationToken cancellationToken);

    /// <summary>Zera a contagem depois de um login bem-sucedido.</summary>
    Task ClearLoginThrottleAsync(TenantId tenantId, string key, CancellationToken cancellationToken);

    /// <summary>Revoga as sessões ATIVAS do usuário (menos <paramref name="exceptSessionId"/>, se informada). Devolve quantas revogou.</summary>
    Task<int> RevokeSessionsAsync(TenantId tenantId, Guid userId, Guid? exceptSessionId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Revoga TODAS as sessões ativas (interativas e embutidas) do tenant: a suspensão e a reativação da empresa (Etapa 02). Devolve quantas revogou.</summary>
    Task<int> RevokeAllSessionsAsync(TenantId tenantId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Revoga UMA sessão ativa, delimitada por tenant e identificador (predicado explícito, sem depender de RequestContext): usada pelo login anônimo que recusa a sessão que acabou de gravar (P2 da 2.ª revisão). Falso: não havia sessão ativa com esse par.</summary>
    Task<bool> RevokeSessionAsync(TenantId tenantId, Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Grava o token de redefinição e revoga, na mesma operação, os anteriores ainda não usados do mesmo usuário.</summary>
    Task AddPasswordResetTokenAsync(PasswordResetToken token, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Revoga os tokens de redefinição ainda não usados do usuário (por exemplo, depois de uma troca de senha).</summary>
    Task RevokePasswordResetTokensAsync(TenantId tenantId, Guid userId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Consome o token de forma ATÔMICA: só devolve <c>true</c> para quem o marcou como usado (não usado, não revogado, não expirado, do usuário informado). Duas tentativas simultâneas com o mesmo token têm no máximo um vencedor.
    /// </summary>
    Task<bool> TryConsumePasswordResetTokenAsync(TenantId tenantId, Guid userId, byte[] tokenHash, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// E071-06-04: troca a credencial do usuário numa ÚNICA transação local: (opcionalmente) consome o token de redefinição, grava o hash novo, revoga as sessões (menos a mantida), revoga os tokens ainda não usados, zera os bloqueios
    /// de tentativa e guarda o evento de sucesso na outbox de auditoria do Identity. Ou tudo confirma, ou nada: nenhuma credencial alterada sem a obrigação durável de auditoria, nenhum evento de sucesso para alteração desfeita, e as
    /// sessões antigas nunca sobrevivem à nova senha por uma interrupção no meio. Não toma a trava de admissão do tenant (não altera vagas nem autoridade); se já existe uma transação aberta (o chamador está sob a trava), apenas a
    /// reaproveita e quem a abriu a conclui. <see cref="CredentialChangeResult.Applied"/> falso = o token não pôde ser consumido: nada foi gravado.
    /// </summary>
    Task<CredentialChangeResult> ReplaceCredentialAsync(CredentialChange change, CancellationToken cancellationToken);
}

/// <summary>
/// O pedido de <see cref="IAuthenticationStore.ReplaceCredentialAsync"/>. <see cref="ConsumeResetTokenHash"/> nulo = troca pela própria senha (sem token). <see cref="Success"/> é o evento principal (nunca contém senha, hash ou token);
/// <see cref="SessionsRevoked"/> é o evento extra, guardado só se alguma sessão foi de fato revogada.
/// E071-08-03 (a validação fica VINCULADA à efetivação): as três condições abaixo são conferidas SOB a trava de linha do usuário, contra o estado persistido mais recente; qualquer divergência recusa a troca sem gravar nada.
/// <list type="bullet">
/// <item><see cref="ExpectedPasswordHash"/>: o hash contra o qual a senha atual foi validada (troca da própria senha). Nulo = a prova é o token de redefinição, consumido de forma condicional (não há senha validada).</item>
/// <item><see cref="ExpectedStatus"/>: a situação cadastral lida quando a operação foi autorizada (nulo = não confere).</item>
/// <item><see cref="RequireKeptSessionActive"/>: a sessão mantida (<see cref="KeepSessionId"/>), que autorizou a operação, não pode ter sido revogada depois.</item>
/// </list>
/// </summary>
public sealed record CredentialChange(
    TenantId TenantId,
    Guid UserId,
    Func<string> NewHash,
    byte[]? ConsumeResetTokenHash,
    Guid? KeepSessionId,
    IReadOnlyList<string> ClearThrottleKeys,
    DateTimeOffset Now,
    PendingAudit Success,
    PendingAudit? SessionsRevoked,
    string? ExpectedPasswordHash = null,
    UserStatus? ExpectedStatus = null,
    bool RequireKeptSessionActive = false)
{
    /// <summary>Nunca expõe <see cref="ExpectedPasswordHash"/> nem o hash novo (<c>NewHash</c> é um delegate): a representação padrão do record os imprimiria em qualquer log que formatasse o pedido.</summary>
    public override string ToString() => $"CredentialChange {{ TenantId = {TenantId.Value}, UserId = {UserId} }}";
}

/// <summary>Por que a troca de credencial não foi aplicada (nada foi gravado em nenhum caso).</summary>
public enum CredentialChangeFailure
{
    None = 0,

    /// <summary>O token de redefinição não pôde ser consumido (usado, revogado, expirado ou inexistente).</summary>
    TokenNotConsumable,

    /// <summary>O hash armazenado já não é o validado: a credencial foi substituída ou regravada por outra operação. Quem chama pode revalidar contra o estado novo.</summary>
    CredentialChanged,

    /// <summary>A situação cadastral do usuário mudou, ou a sessão que autorizou a operação foi revogada, depois da autorização.</summary>
    StateChanged,
}

/// <summary>O resultado: se foi aplicada, quantas sessões foram revogadas e, se não foi, o motivo.</summary>
public sealed record CredentialChangeResult(bool Applied, int SessionsRevoked, CredentialChangeFailure Failure = CredentialChangeFailure.None);

/// <summary>O resultado de <see cref="IAuthenticationStore.AddSessionAsync"/>.</summary>
public enum SessionAddOutcome
{
    Created = 0,

    /// <summary>O usuário não existe ou não está ativo: nada gravado.</summary>
    UserNotActive,

    /// <summary>A credencial validada foi substituída antes da gravação: nada gravado; quem chama revalida contra o estado novo.</summary>
    CredentialChanged,
}
