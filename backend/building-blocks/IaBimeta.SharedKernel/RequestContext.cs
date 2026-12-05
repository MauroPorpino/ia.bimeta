namespace IaBimeta.SharedKernel;

/// <summary>
/// Contexto confiável da operação em curso (BOUNDARIES.md, TEN-1). É imutável e só os hosts o criam
/// (construtor interno com <c>InternalsVisibleTo</c> para Api e Worker), sempre a partir de fonte autenticada
/// e confiável. Nunca vem de corpo, query string ou saída de modelo de IA.
/// </summary>
public sealed class RequestContext
{
    internal RequestContext(TenantId tenantId, string origin)
        : this(tenantId, origin, null)
    {
    }

    internal RequestContext(TenantId tenantId, string origin, ActorPrincipal? principal)
    {
        ArgumentNullException.ThrowIfNull(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(origin);

        TenantId = tenantId;
        Origin = origin;
        Principal = principal;
    }

    public TenantId TenantId { get; }

    /// <summary>Fonte confiável que criou o contexto (por exemplo, "session" ou "development-header"). Serve a auditoria e diagnóstico.</summary>
    public string Origin { get; }

    /// <summary>O usuário autenticado e suas permissões, quando a fonte é uma sessão. Nulo em contexto de sistema.</summary>
    public ActorPrincipal? Principal { get; }

    /// <summary>Contexto sem usuário (desenvolvimento, seed, jobs): as permissões de usuário não se aplicam (<see cref="AccessPolicy"/>).</summary>
    public bool IsSystem => Principal is null;

    /// <summary>
    /// E06-03: o MESMO contexto com a autoridade REDUZIDA à interseção entre a que a requisição trouxe e a que está PERSISTIDA agora (permissões efetivas e vínculos estruturais, relidos dentro da trava de quem muda autoridade).
    /// Só reduz, nunca amplia: uma permissão sobrevive se as duas fontes a dão (a de tenant de um lado e a de organização do outro resulta na de organização); numa organização com vínculos de um lado só vale o lado restrito; com
    /// vínculos dos dois, só o que cabe nos dois (interseção vazia nega tudo na organização, nunca vira "organização inteira"). O limite Embedded da sessão é mantido. Contexto de sistema não muda.
    /// </summary>
    public RequestContext NarrowTo(IEnumerable<PermissionGrant> persistedGrants, IEnumerable<StructureLink> persistedLinks)
    {
        ArgumentNullException.ThrowIfNull(persistedGrants);
        ArgumentNullException.ThrowIfNull(persistedLinks);
        if (Principal is null)
        {
            return this;
        }

        var persistidas = persistedGrants.ToList();
        var concessoes = new List<PermissionGrant>();
        foreach (var original in Principal.Grants)
        {
            foreach (var atual in persistidas.Where(p => p.Permission == original.Permission))
            {
                PermissionGrant? resultado = original.OrganizationId is null ? atual : atual.OrganizationId is null || atual.OrganizationId == original.OrganizationId ? original : null;
                if (resultado is { } r && !concessoes.Any(c => c.Permission == r.Permission && c.OrganizationId == r.OrganizationId))
                {
                    concessoes.Add(r);
                }
            }
        }

        var originais = Principal.StructureLinks;
        var atuais = persistedLinks.ToList();
        var vinculos = new List<StructureLink>();
        foreach (var organizacao in originais.Select(l => l.OrganizationId).Concat(atuais.Select(l => l.OrganizationId)).Distinct())
        {
            var deOrigem = originais.Where(l => l.OrganizationId == organizacao).ToList();
            var dePersistido = atuais.Where(l => l.OrganizationId == organizacao).ToList();
            if (deOrigem.Count == 0 || dePersistido.Count == 0)
            {
                vinculos.AddRange(deOrigem.Count > 0 ? deOrigem : dePersistido); // um lado sem vínculo é "organização inteira": a interseção é o lado restrito
                continue;
            }

            var comuns = deOrigem.Where(l => StructureScope.IsWithin(l, dePersistido)).Concat(dePersistido.Where(l => StructureScope.IsWithin(l, deOrigem))).Distinct().ToList();
            vinculos.AddRange(comuns.Count > 0 ? comuns : [new StructureLink(organizacao, Guid.Empty, null)]); // vazio nunca vira "organização inteira": o vínculo sentinela não casa com nada
        }

        return new RequestContext(TenantId, Origin, new ActorPrincipal(Principal.UserId, Principal.SessionId, concessoes, Principal.Embedded, vinculos));
    }
}
