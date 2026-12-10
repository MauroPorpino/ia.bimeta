namespace IaBimeta.Identity.Application;

/// <summary>
/// Login recusado. A mensagem é a mesma para tenant inexistente, usuário inexistente e senha errada, para não
/// revelar o que existe.
/// </summary>
public sealed class InvalidCredentialsException : Exception
{
    public InvalidCredentialsException()
        : base("Credenciais inválidas.")
    {
    }
}

/// <summary>
/// Muitas senhas erradas para este e-mail: o login está bloqueado por um tempo, e a senha nem é verificada. A resposta
/// é a mesma exista o e-mail ou não, para não revelar o que existe.
/// </summary>
public sealed class LoginThrottledException : Exception
{
    public LoginThrottledException(TimeSpan retryAfter)
        : base("Muitas tentativas de login. Tente novamente mais tarde.")
    {
        RetryAfter = retryAfter < TimeSpan.Zero ? TimeSpan.Zero : retryAfter;
    }

    public TimeSpan RetryAfter { get; }
}

public sealed class DuplicateUserEmailException : Exception
{
    public DuplicateUserEmailException()
        : base("Já existe um usuário com este e-mail neste tenant.")
    {
    }
}

/// <summary>
/// DE-E07-A04: a pessoa existe, mas não pode ser associada por este caminho: já tem acesso à organização de destino (<c>association-already-member</c>) ou não está ativa (<c>association-not-eligible</c>; a situação exata não é revelada).
/// A associação nunca reativa, readmite nem renova token.
/// </summary>
public sealed class UserNotEligibleForAssociationException : Exception
{
    public UserNotEligibleForAssociationException(string code)
        : base(code == AlreadyMemberCode ? "Esta pessoa já tem acesso a esta organização." : "Esta pessoa não pode ser associada por este caminho.")
    {
        Code = code;
    }

    public const string AlreadyMemberCode = "association-already-member";
    public const string NotEligibleCode = "association-not-eligible";

    public string Code { get; }
}

/// <summary>
/// E071-18-01: a identificação confirmada não vale mais (referência ausente, adulterada, vencida, de outro contexto ou cuja pessoa mudou de e-mail). Uma única resposta para qualquer defeito, sem dizer qual: o administrador identifica e confirma de novo.
/// </summary>
public sealed class AssociationConfirmationInvalidException : Exception
{
    public AssociationConfirmationInvalidException()
        : base("A identificação da pessoa não vale mais. Consulte o e-mail de novo e confirme.")
    {
    }
}

/// <summary>
/// O recurso não existe no tenant ou o usuário não pode nem enxergá-lo. As duas situações são indistinguíveis de
/// propósito, para não revelar a existência do recurso (TEN-2).
/// </summary>
public sealed class IdentityResourceNotFoundException : Exception
{
    public IdentityResourceNotFoundException(string resource)
        : base($"{resource} não encontrado.")
    {
    }
}

/// <summary>
/// A redefinição de senha foi recusada. A mensagem é a mesma para tenant inexistente, usuário inexistente, token errado, expirado, já usado ou revogado, para não revelar o que existe.
/// </summary>
public sealed class InvalidPasswordResetException : Exception
{
    public InvalidPasswordResetException()
        : base("O token de redefinição é inválido ou expirou.")
    {
    }
}
