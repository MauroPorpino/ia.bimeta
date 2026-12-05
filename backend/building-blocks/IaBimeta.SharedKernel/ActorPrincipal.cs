namespace IaBimeta.SharedKernel;

/// <summary>
/// O usuário autenticado de uma operação e suas permissões efetivas, carregadas do Identity ao validar a sessão.
/// Só tem efeito dentro de um <see cref="RequestContext"/>, que os hosts criam (TEN-1).
/// </summary>
public sealed class ActorPrincipal
{
    public ActorPrincipal(Guid userId, Guid sessionId, IEnumerable<PermissionGrant> grants, EmbeddedScope? embedded = null, IEnumerable<StructureLink>? structureLinks = null)
    {
        ArgumentNullException.ThrowIfNull(grants);

        UserId = userId;
        SessionId = sessionId;
        Grants = grants.ToList();
        Embedded = embedded;
        StructureLinks = structureLinks?.ToList() ?? [];
    }

    /// <summary>
    /// Vínculos do usuário com unidades e setores (Etapa 06). RESTRINGEM o acesso operacional dentro de uma organização (interseção com as permissões): numa organização onde o usuário tem vínculos, só as unidades
    /// e setores vinculados (e os descendentes) estão ao alcance; sem vínculo na organização, vale a organização inteira. Nunca ampliam permissão. Consulte <see cref="AccessPolicy.IsWithinStructureLinks"/>.
    /// </summary>
    public IReadOnlyList<StructureLink> StructureLinks { get; }

    /// <summary>
    /// Presente só na sessão embutida (ADR 0039): o limite DURO de organização da conexão e o modo. Tudo o que não é permissão por concessão (participação em fila, responsável pela conversa, recibo de operação)
    /// também precisa respeitá-lo; quem decide acesso por outra via consulta <see cref="AccessPolicy.IsOutsideEmbeddedScope"/>.
    /// </summary>
    public EmbeddedScope? Embedded { get; }

    public Guid UserId { get; }

    public Guid SessionId { get; }

    public IReadOnlyList<PermissionGrant> Grants { get; }
}

/// <summary>Um vínculo do usuário com uma unidade (<c>BusinessUnitId</c>) e/ou um setor (<c>DepartmentId</c>) de uma organização. Pelo menos um dos dois está presente.</summary>
public sealed record StructureLink(Guid OrganizationId, Guid? BusinessUnitId, Guid? DepartmentId);

/// <summary>O limite de uma sessão embutida: a organização da conexão e se o modo é só do cliente em foco (<c>CustomerOnly</c>), sem acesso à fila geral.</summary>
public sealed record EmbeddedScope(Guid OrganizationId, bool CustomerOnly);
