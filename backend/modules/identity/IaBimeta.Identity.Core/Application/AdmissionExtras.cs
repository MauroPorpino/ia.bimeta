using IaBimeta.Identity.Domain;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Contracts.Queries;

namespace IaBimeta.Identity.Application;

/// <summary>
/// 07.1 B2: um vínculo pedido junto da admissão ou da concessão de perfil. A organização é SEMPRE a da rota (nunca vem do corpo). Unidade e setor seguem a mesma regra do vínculo avulso: pelo menos um dos dois.
/// </summary>
public sealed record StructureLinkRequest(Guid? BusinessUnitId, Guid? DepartmentId);

/// <summary>07.1 B2: um ajuste individual pedido na admissão, no escopo da organização da rota. O motivo é um CÓDIGO predefinido (<see cref="SensitiveKind.Permission"/>), como no ajuste avulso.</summary>
public sealed record AdmissionOverrideRequest(Permission Permission, OverrideEffect Effect, string? Reason);

/// <summary>
/// 07.1 B2: o que a admissão (ou a concessão de perfil) pode levar além do perfil, para ser gravado na MESMA transação. Semântica dos campos opcionais:
/// <list type="bullet">
/// <item>omitido, nulo ou vazio: nada (comportamento anterior; sem vínculo a abrangência é a organização inteira, o que só quem a tem inteira concede);</item>
/// <item>elemento nulo, vínculo sem unidade e sem setor ou com identificador vazio: recusado (400);</item>
/// <item>vínculo repetido: um só (idempotente, como o vínculo avulso); ajuste repetido com o mesmo efeito: um só; ajuste da mesma permissão com efeitos opostos: recusado (400);</item>
/// <item>ajustes exigem <see cref="Confirmed"/> e um motivo válido por ajuste (as mesmas regras do ajuste avulso).</item>
/// </list>
/// </summary>
public sealed record AdmissionExtras(IReadOnlyList<StructureLinkRequest?>? StructureLinks = null, IReadOnlyList<AdmissionOverrideRequest?>? PermissionOverrides = null, bool Confirmed = false)
{
    /// <summary>O teto de itens por pedido (proteção contra pedido gigante).</summary>
    public const int MaxItems = 50;

    internal static AdmissionPlan Normalize(AdmissionExtras? extras)
    {
        var vinculos = new List<StructureLinkRequest>();
        foreach (var item in extras?.StructureLinks ?? Array.Empty<StructureLinkRequest?>())
        {
            if (item is null)
            {
                throw new IdentityValidationException("Vínculo inválido: informe a unidade ou o setor.");
            }

            if (item.BusinessUnitId == Guid.Empty || item.DepartmentId == Guid.Empty || (item.BusinessUnitId is null && item.DepartmentId is null))
            {
                throw new IdentityValidationException("Cada vínculo precisa de uma unidade ou de um setor válidos (o vínculo com a organização inteira é a própria concessão do perfil).");
            }

            if (!vinculos.Contains(item))
            {
                vinculos.Add(item);
            }
        }

        var ajustes = new List<PlannedOverride>();
        foreach (var item in extras?.PermissionOverrides ?? Array.Empty<AdmissionOverrideRequest?>())
        {
            if (item is null || !Enum.IsDefined(item.Permission) || !Enum.IsDefined(item.Effect))
            {
                throw new IdentityValidationException("Ajuste individual inválido: informe uma permissão e um efeito (Grant ou Deny) válidos.");
            }

            var motivo = SensitiveOperation.Require(extras!.Confirmed, item.Reason, SensitiveKind.Permission, reasonRequired: true)!;
            var existente = ajustes.FindIndex(a => a.Permission == item.Permission);
            if (existente >= 0)
            {
                if (ajustes[existente].Effect != item.Effect)
                {
                    throw new IdentityValidationException("A mesma permissão foi enviada com efeitos opostos (concessão e restrição).");
                }

                continue;
            }

            ajustes.Add(new PlannedOverride(item.Permission, item.Effect, motivo));
        }

        if (vinculos.Count > MaxItems || ajustes.Count > MaxItems)
        {
            throw new IdentityValidationException($"Informe no máximo {MaxItems} vínculos e {MaxItems} ajustes por pedido.");
        }

        return new AdmissionPlan(vinculos, ajustes);
    }
}

internal sealed record PlannedOverride(Permission Permission, OverrideEffect Effect, string Reason);

/// <summary>O pedido já normalizado: sem duplicados, sem nulos, com os motivos validados.</summary>
internal sealed record AdmissionPlan(IReadOnlyList<StructureLinkRequest> Links, IReadOnlyList<PlannedOverride> Overrides);

/// <summary>A unidade e o setor existem, são do tenant e pertencem (ou servem) à organização: a mesma regra do vínculo avulso, usada também pela admissão e pela concessão de perfil.</summary>
internal static class StructureTargets
{
    public static async Task ValidateAsync(IBusinessUnitDirectory units, IStructureDirectory structure, Guid organizationId, Guid? businessUnitId, Guid? departmentId, CancellationToken cancellationToken)
    {
        if (businessUnitId is { } unidade && await units.FindOrganizationIdAsync(unidade, cancellationToken) != organizationId)
        {
            throw new IdentityValidationException("A unidade informada não existe ou não pertence à organização.");
        }

        if (departmentId is { } setor)
        {
            var posicao = await structure.FindDepartmentAsync(setor, cancellationToken) ?? throw new IdentityValidationException("O setor informado não existe.");
            var valido = posicao.OrganizationId == organizationId
                ? businessUnitId is null || posicao.BusinessUnitId == businessUnitId
                : await structure.DepartmentServesAsync(setor, organizationId, businessUnitId, cancellationToken); // setor compartilhado: só se ele de fato atende esta organização
            if (!valido)
            {
                throw new IdentityValidationException("O setor informado não pertence à organização (nem a atende).");
            }
        }
    }
}
