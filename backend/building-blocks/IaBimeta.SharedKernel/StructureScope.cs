using System.Linq.Expressions;

namespace IaBimeta.SharedKernel;

/// <summary>
/// A abrangência estrutural RESTRITA de um usuário (Etapa 06): os vínculos com unidade e setor, por organização. Existe só quando o usuário tem vínculos (<see cref="Of"/> devolve nulo para contexto de sistema e para
/// quem não tem vínculo algum). Numa organização em que o usuário não tem vínculo, vale a organização inteira; numa em que tem, só o que algum vínculo cobre. A MESMA regra decide um recurso (<see cref="Allows"/>) e filtra
/// uma consulta no banco (<see cref="Apply{T}"/>), antes da paginação, para que cursores e páginas nunca tragam nem escondam linhas por filtro posterior.
/// </summary>
public sealed class StructureScope
{
    private readonly IReadOnlyList<StructureLink> _links;

    private StructureScope(IReadOnlyList<StructureLink> links) => _links = links;

    public static StructureScope? Of(RequestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var vinculos = context.Principal?.StructureLinks;
        return vinculos is null || vinculos.Count == 0 ? null : new StructureScope(vinculos);
    }

    public bool Allows(Guid organizationId, Guid? businessUnitId, Guid? departmentId)
    {
        var naOrganizacao = false;
        foreach (var vinculo in _links)
        {
            if (vinculo.OrganizationId != organizationId)
            {
                continue;
            }

            naOrganizacao = true;
            if (Covers(vinculo, businessUnitId, departmentId))
            {
                return true;
            }
        }

        return !naOrganizacao;
    }

    /// <summary>A unidade só entra na comparação quando o vínculo a tem, e o setor idem; um vínculo com os dois exige os dois (a unidade é o contexto do setor, não uma abrangência a mais).</summary>
    private static bool Covers(StructureLink vinculo, Guid? businessUnitId, Guid? departmentId) =>
        (vinculo.BusinessUnitId is not null || vinculo.DepartmentId is not null)
        && (vinculo.BusinessUnitId is null || vinculo.BusinessUnitId == businessUnitId)
        && (vinculo.DepartmentId is null || vinculo.DepartmentId == departmentId);

    /// <summary>O vínculo cabe inteiro num conjunto de vínculos da MESMA organização? (cada campo do vínculo funciona como o recurso, na mesma regra de <see cref="Allows"/>).</summary>
    public static bool IsWithin(StructureLink link, IEnumerable<StructureLink> scope) =>
        scope.Any(s => s.OrganizationId == link.OrganizationId && Covers(s, link.BusinessUnitId, link.DepartmentId));

    /// <summary>Aplica a abrangência à consulta (traduzível pelo EF): linhas de organizações sem vínculo passam; as demais só se algum vínculo as cobre.</summary>
    public IQueryable<T> Apply<T>(IQueryable<T> source, Expression<Func<T, Guid>> organization, Expression<Func<T, Guid?>> businessUnit, Expression<Func<T, Guid?>> department)
    {
        ArgumentNullException.ThrowIfNull(source);
        var x = Expression.Parameter(typeof(T), "x");
        var org = Replace(organization.Body, organization.Parameters[0], x);
        var unidade = Replace(businessUnit.Body, businessUnit.Parameters[0], x);
        var setor = Replace(department.Body, department.Parameters[0], x);

        Expression? semVinculo = null;
        foreach (var organizacao in _links.Select(l => l.OrganizationId).Distinct())
        {
            var diferente = Expression.NotEqual(org, Expression.Constant(organizacao));
            semVinculo = semVinculo is null ? diferente : Expression.AndAlso(semVinculo, diferente);
        }

        Expression? coberto = null;
        foreach (var vinculo in _links.Where(l => l.BusinessUnitId is not null || l.DepartmentId is not null))
        {
            Expression termo = Expression.Equal(org, Expression.Constant(vinculo.OrganizationId));
            if (vinculo.BusinessUnitId is { } u)
            {
                termo = Expression.AndAlso(termo, Expression.Equal(unidade, Expression.Constant(u, typeof(Guid?))));
            }

            if (vinculo.DepartmentId is { } d)
            {
                termo = Expression.AndAlso(termo, Expression.Equal(setor, Expression.Constant(d, typeof(Guid?))));
            }

            coberto = coberto is null ? termo : Expression.OrElse(coberto, termo);
        }

        Expression corpo = semVinculo is null ? coberto ?? Expression.Constant(false) : coberto is null ? semVinculo : Expression.OrElse(semVinculo, coberto);
        return source.Where(Expression.Lambda<Func<T, bool>>(corpo, x));
    }

    private static Expression Replace(Expression body, ParameterExpression from, ParameterExpression to) => new Replacer(from, to).Visit(body);

    private sealed class Replacer(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }
}
