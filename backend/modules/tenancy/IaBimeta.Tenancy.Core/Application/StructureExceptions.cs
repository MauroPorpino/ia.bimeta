namespace IaBimeta.Tenancy.Application;

public sealed class DuplicateBusinessUnitNameException : Exception
{
    public DuplicateBusinessUnitNameException(string name)
        : base($"Já existe uma unidade chamada '{name}' nesta organização.")
    {
    }
}

public sealed class HeadquartersAlreadyExistsException : Exception
{
    public HeadquartersAlreadyExistsException()
        : base("Esta organização já tem uma matriz.")
    {
    }
}

public sealed class DuplicateDepartmentNameException : Exception
{
    public DuplicateDepartmentNameException(string name)
        : base($"Já existe um setor com este nome nesta unidade (ou, se o setor é direto na organização, nesta organização): '{name}'.")
    {
    }
}

public sealed class TenancyResourceNotFoundException : Exception
{
    public TenancyResourceNotFoundException(string resource)
        : base($"{resource} não encontrada.")
    {
    }
}

/// <summary>Regra de negócio da estrutura violada (409): última organização ativa, subordinado de estrutura inativa etc.</summary>
public sealed class StructureRuleException : Exception
{
    public StructureRuleException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}
