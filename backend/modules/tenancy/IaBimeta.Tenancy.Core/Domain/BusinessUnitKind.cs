namespace IaBimeta.Tenancy.Domain;

/// <summary>Tipo da unidade (classificação opcional, decisão 03). Os valores 1 e 2 são os originais (não mudam). <c>Unspecified</c> = sem classificação.</summary>
public enum BusinessUnitKind
{
    Unspecified = 0,
    Headquarters = 1,
    Branch = 2,
    Store = 3,
    Office = 4,
    DistributionCenter = 5,
    Factory = 6,
    Other = 7,
}
