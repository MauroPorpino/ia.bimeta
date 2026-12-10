using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace IaBimeta.Identity.Application;

/// <summary>
/// E071-18-01: o que a referência da identidade confirmada carrega, já verificado (assinatura e validade). O e-mail NUNCA vai em claro: só o hash do e-mail normalizado que o administrador identificou.
/// </summary>
public sealed record AssociationConfirmation(Guid TenantId, Guid ActorUserId, Guid OrganizationId, Guid UserId, byte[] EmailHash);

/// <summary>
/// E071-18-01: a REFERÊNCIA OPACA da identidade que o administrador identificou e confirmou. Sem estado no servidor (compatível com várias instâncias que compartilhem a chave): <c>versão | tenant | pessoa que identificou | organização de destino | pessoa identificada |
/// hash do e-mail normalizado | validade</c>, assinado com HMAC-SHA256. A associação usa o identificador da pessoa DA REFERÊNCIA (não resolve o e-mail de novo) e, sob a trava, exige que o e-mail atual dela ainda seja o confirmado: se a pessoa trocou de e-mail
/// ou outra assumiu o e-mail, a operação é recusada. A referência NÃO é autorização (toda a autorização é exigida de novo) e não revela nada além do que a localização já devolveu: é só uma assinatura opaca para quem não tem a chave.
/// </summary>
public sealed class AssociationReferenceProtector
{
    private const byte Version = 1;
    private const int PayloadLength = 1 + (16 * 4) + 32 + 8;
    private const int MacLength = 32;

    private readonly byte[] _key;
    private readonly TimeProvider _clock;
    private readonly TimeSpan _lifetime;

    public AssociationReferenceProtector(TimeProvider clock, IdentityOptions options)
    {
        _clock = clock;
        _lifetime = options.AssociationReferenceLifetime;
        if (_lifetime < TimeSpan.FromSeconds(5) || _lifetime > TimeSpan.FromHours(1))
        {
            throw new InvalidOperationException("Identity:AssociationReferenceLifetime deve ficar entre 5 segundos e 1 hora.");
        }

        if (string.IsNullOrWhiteSpace(options.AssociationReferenceKey))
        {
            _key = RandomNumberGenerator.GetBytes(32); // por processo: referências de OUTRA instância serão recusadas (nova identificação)
            return;
        }

        try
        {
            _key = Convert.FromBase64String(options.AssociationReferenceKey);
        }
        catch (FormatException)
        {
            throw new InvalidOperationException("Identity:AssociationReferenceKey deve ser base64.");
        }

        if (_key.Length < 32)
        {
            throw new InvalidOperationException("Identity:AssociationReferenceKey deve ter ao menos 32 bytes.");
        }
    }

    /// <summary>
    /// O hash CHAVEADO (HMAC com a chave do servidor) do e-mail JÁ normalizado (<c>User.NormalizeEmail</c>): quem decodifica a referência não consegue verificar palpites de e-mail sem a chave. O identificador da pessoa viaja na referência (é preciso para
    /// associar sem resolver o e-mail de novo) e só serve às rotas protegidas pela visibilidade e pela autorização ordinárias.
    /// </summary>
    public byte[] HashEmail(string normalizedEmail) => HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes("association-email:" + normalizedEmail));

    public string Issue(Guid tenantId, Guid actorUserId, Guid organizationId, Guid userId, string normalizedEmail)
    {
        var carga = new byte[PayloadLength];
        var i = 0;
        carga[i++] = Version;
        foreach (var guid in new[] { tenantId, actorUserId, organizationId, userId })
        {
            guid.TryWriteBytes(carga.AsSpan(i, 16));
            i += 16;
        }

        HashEmail(normalizedEmail).CopyTo(carga, i);
        i += 32;
        BinaryPrimitives.WriteInt64BigEndian(carga.AsSpan(i, 8), _clock.GetUtcNow().Add(_lifetime).ToUnixTimeSeconds());
        var mac = HMACSHA256.HashData(_key, carga);
        return Base64Url(carga) + "." + Base64Url(mac);
    }

    /// <summary>Abre a referência: assinatura e validade. Qualquer defeito (formato, assinatura, versão, vencida) devolve nulo, sem dizer qual.</summary>
    public AssociationConfirmation? TryOpen(string? reference)
    {
        if (string.IsNullOrEmpty(reference) || reference.Length > 512)
        {
            return null;
        }

        var partes = reference.Split('.');
        if (partes.Length != 2 || !TryFromBase64Url(partes[0], out var carga) || !TryFromBase64Url(partes[1], out var mac) || carga.Length != PayloadLength || mac.Length != MacLength)
        {
            return null;
        }

        if (!CryptographicOperations.FixedTimeEquals(HMACSHA256.HashData(_key, carga), mac) || carga[0] != Version)
        {
            return null;
        }

        var validade = BinaryPrimitives.ReadInt64BigEndian(carga.AsSpan(PayloadLength - 8, 8));
        if (_clock.GetUtcNow().ToUnixTimeSeconds() > validade)
        {
            return null;
        }

        return new AssociationConfirmation(
            new Guid(carga.AsSpan(1, 16)),
            new Guid(carga.AsSpan(17, 16)),
            new Guid(carga.AsSpan(33, 16)),
            new Guid(carga.AsSpan(49, 16)),
            carga.AsSpan(65, 32).ToArray());
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static bool TryFromBase64Url(string texto, out byte[] bytes)
    {
        var padrao = texto.Replace('-', '+').Replace('_', '/');
        padrao = padrao.PadRight(padrao.Length + ((4 - (padrao.Length % 4)) % 4), '=');
        try
        {
            bytes = Convert.FromBase64String(padrao);
            return true;
        }
        catch (FormatException)
        {
            bytes = Array.Empty<byte>();
            return false;
        }
    }
}
