using IaBimeta.Identity.Application;
using IaBimeta.Identity.Domain;
using IaBimeta.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;

namespace IaBimeta.Identity.Presentation;

public static class IdentityEndpoints
{
    /// <summary>
    /// Nome da política de limite de taxa do login por origem. O host registra a política com este nome: sem ela a rota
    /// falha em vez de ficar sem limite.
    /// </summary>
    public const string LoginRateLimitPolicy = "identity-login";

    /// <summary>
    /// Rotas de autenticação, usuários e concessões. O login é a única rota anônima. As demais exigem o contexto
    /// confiável que o host cria a partir do token de sessão (<c>Authorization: Bearer ...</c>); sem ele respondem 401.
    /// Nenhuma rota aceita tenant em corpo, query string ou rota, e a organização da rota é validada contra as
    /// concessões do usuário: sem leitura sobre ela, 404; com leitura mas sem a permissão da ação, 403.
    /// </summary>
    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder app)
    {
        var autenticacao = app.MapGroup("/auth").AddEndpointFilter(TratarErrosDoIdentity);

        autenticacao.MapPost("/login", async (LoginRequest requisicao, AuthenticationService servico, HttpContext http, CancellationToken ct) =>
        {
            var resultado = await servico.LoginAsync(requisicao.Tenant, requisicao.Email, requisicao.Password, ct);

            // O token aparece só nesta resposta: nada de guardar em cache de proxy ou de navegador.
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new LoginResponse(resultado.Token, resultado.ExpiresAt));
        }).RequireRateLimiting(LoginRateLimitPolicy);

        autenticacao.MapPost("/logout", async (AuthenticationService servico, CancellationToken ct) =>
        {
            await servico.LogoutAsync(ct);
            return Results.NoContent();
        });

        // O usuário autenticado troca a PRÓPRIA senha (a atual é exigida). As outras sessões dele são revogadas; esta continua.
        autenticacao.MapPut("/me/password", async (ChangePasswordRequest requisicao, PasswordService servico, CancellationToken ct) =>
        {
            await servico.ChangeOwnPasswordAsync(requisicao.CurrentPassword, requisicao.NewPassword, ct);
            return Results.NoContent();
        });

        // Uso do token de redefinição emitido por um administrador: anônimo, com o mesmo limite de taxa do login; toda falha tem a mesma resposta.
        autenticacao.MapPost("/password-reset/redeem", async (RedeemPasswordResetRequest requisicao, PasswordService servico, HttpContext http, CancellationToken ct) =>
        {
            await servico.RedeemResetAsync(requisicao.Tenant, requisicao.Email, requisicao.Token, requisicao.NewPassword, ct);
            http.Response.Headers.CacheControl = "no-store";
            return Results.NoContent();
        }).RequireRateLimiting(LoginRateLimitPolicy);

        // H06-UI-02: as organizações em que o usuário tem ABRANGÊNCIA PARCIAL (vínculos com unidades ou setores), para a interface rotular "Minha abrangência" em vez de "Toda a organização". É informação de apresentação; o servidor continua sendo a autoridade.
        autenticacao.MapGet("/me", async (UserService servico, IRequestContextAccessor contextos, CancellationToken ct) =>
        {
            var atual = await servico.GetCurrentAsync(ct);
            var contexto = contextos.GetRequired();
            var parciais = atual.Grants
                .Where(g => g.OrganizationId is not null && !contexto.HasWholeOrganization(g.OrganizationId.Value))
                .Select(g => g.OrganizationId!.Value)
                .Distinct()
                .ToList();
            return Results.Ok(CurrentUserResponse.From(atual) with { RestrictedOrganizationIds = parciais });
        });

        autenticacao.MapPut("/me/locale", async (SetPreferredLocaleRequest requisicao, UserService servico, CancellationToken ct) =>
        {
            await servico.SetMyPreferredLocaleAsync(requisicao.Locale, ct);
            return Results.NoContent();
        });

        var usuarios = app.MapGroup("/organizations/{organizationId:guid}/users").AddEndpointFilter(TratarErrosDoIdentity);

        usuarios.MapPost("/", async (Guid organizationId, CreateUserRequest requisicao, UserService servico, CancellationToken ct) =>
        {
            if (!TryParseRole(requisicao.Role, out var papel))
            {
                return RoleInvalido();
            }

            var criado = await servico.CreateAsync(
                organizationId, requisicao.Email, requisicao.DisplayName, requisicao.Password, papel, requisicao.PreferredLocale, ct);
            return Results.Created($"/organizations/{organizationId}/users", UserResponse.From(criado));
        });

        // O administrador emite o token de redefinição de um usuário da organização. O token em claro vai SÓ nesta resposta.
        usuarios.MapPost("/{userId:guid}/password-reset", async (Guid organizationId, Guid userId, PasswordService servico, HttpContext http, CancellationToken ct) =>
        {
            var emitido = await servico.IssueResetAsync(organizationId, userId, ct);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new PasswordResetResponse(emitido.Token, emitido.ExpiresAt));
        });

        // O administrador revoga todas as sessões ativas de um usuário da organização (aparelho perdido, suspeita de vazamento).
        // H06-UI-09: revogar sessões exige confirmação explícita (motivo opcional).
        usuarios.MapPost("/{userId:guid}/sessions/revoke", async (Guid organizationId, Guid userId, SensitiveRequest? pedido, PasswordService servico, CancellationToken ct) =>
        {
            var motivo = SensitiveOperation.Require(pedido?.Confirmed ?? false, pedido?.Reason, SensitiveKind.Sessions, reasonRequired: false);
            var revogadas = await servico.RevokeUserSessionsAsync(organizationId, userId, ct, new SensitiveAudit("identity.user.sessions.revoke.confirmed", motivo));
            return Results.Ok(new RevokedSessionsResponse(revogadas));
        });

        usuarios.MapGet("/", async (Guid organizationId, UserService servico, CancellationToken ct) =>
        {
            var lista = await servico.ListAsync(organizationId, ct);
            return Results.Ok(lista.Select(UserAccessResponse.From));
        });

        // H06-UI-09: alterar o perfil exige confirmação e motivo.
        usuarios.MapPut("/{userId:guid}/role", async (Guid organizationId, Guid userId, GrantRoleRequest requisicao, UserService servico, CancellationToken ct) =>
        {
            if (!TryParseRole(requisicao.Role, out var papel))
            {
                return RoleInvalido();
            }

            var motivo = SensitiveOperation.Require(requisicao.Confirmed, requisicao.Reason, SensitiveKind.RoleChange, reasonRequired: true);
            var vinculos = requisicao.StructureLinks?.Select(l => l is null ? null : new StructureLinkRequest(l.BusinessUnitId, l.DepartmentId)).ToList(); // 07.1 B2: acrescentados na MESMA transação
            await servico.GrantRoleAsync(organizationId, userId, papel, ct, new SensitiveAudit("identity.user.role.change.confirmed", motivo), vinculos);
            return Results.NoContent();
        });

        // H06-UI-09: desvincular o usuário da organização exige confirmação e motivo.
        usuarios.MapDelete("/{userId:guid}/role", async (Guid organizationId, Guid userId, bool? confirmed, string? reason, UserService servico, CancellationToken ct) =>
        {
            var motivo = SensitiveOperation.Require(confirmed ?? false, reason, SensitiveKind.RoleRevoke, reasonRequired: true);
            await servico.RevokeRoleAsync(organizationId, userId, ct, new SensitiveAudit("identity.user.role.revoke.confirmed", motivo));
            return Results.NoContent();
        });

        // Administração de usuários do tenant: vagas, admissão, status, permissões individuais (Etapa 01).
        app.MapUserAdminEndpoints();

        // Administração das conexões de integração do Embedded (ADR 0039): só EmbedManage (escopo do tenant).
        app.MapEmbeddedAdminEndpoints();

        // O protocolo de federação do Embedded (/embed/v1): chamadas assinadas do servidor do ERP, troca do ticket no iframe e rotas da sessão embutida.
        app.MapEmbeddedFederationEndpoints();

        return app;
    }

    internal static IDictionary<string, object?> Code(string code) => new Dictionary<string, object?> { ["code"] = code };

    private static bool TryParseRole(string? texto, out Role papel) =>
        Enum.TryParse(texto, ignoreCase: true, out papel) && Enum.IsDefined(papel);

    internal static IResult RoleInvalidoResult() => RoleInvalido();

    private static IResult RoleInvalido() =>
        Results.Problem(title: "Dados inválidos", detail: "O papel deve ser User, Attendant, Manager ou OrganizationAdmin.", statusCode: StatusCodes.Status400BadRequest);

    internal static async ValueTask<object?> TratarErrosDoIdentity(EndpointFilterInvocationContext contexto, EndpointFilterDelegate proximo)
    {
        try
        {
            return await proximo(contexto);
        }
        catch (EmbeddedAuthenticationException)
        {
            // A mesma resposta para qualquer falha de assinatura, chave, nonce, ticket, verifier ou origem: nada revela o que falhou.
            return Results.Problem(title: "Autenticação do Embedded recusada", detail: "Autenticação do Embedded recusada.", statusCode: StatusCodes.Status401Unauthorized, extensions: Code("embedded-authentication-failed"));
        }
        catch (ExternalIdentityNotAllowedException)
        {
            return Results.Problem(title: "Acesso negado", detail: "O usuário externo não tem acesso por esta conexão.", statusCode: StatusCodes.Status403Forbidden, extensions: Code("external-identity-not-allowed"));
        }
        catch (ExternalIdentityTargetNotAllowedException ex)
        {
            return Results.Problem(title: "Vínculo recusado", detail: ex.Message, statusCode: StatusCodes.Status422UnprocessableEntity, extensions: Code("external-identity-target-not-allowed"));
        }
        catch (EmbeddedConflictException ex)
        {
            return Results.Problem(title: "Conflito", detail: ex.Message, statusCode: StatusCodes.Status409Conflict, extensions: Code("embedded-conflict"));
        }
        catch (EmbeddedRateLimitedException ex)
        {
            contexto.HttpContext.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(ex.RetryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return Results.Problem(title: "Limite excedido", detail: "Requisições demais para esta chave.", statusCode: StatusCodes.Status429TooManyRequests, extensions: Code("embedded-rate-limited"));
        }
        catch (EmbeddedBusyException)
        {
            // Contenção transitória do banco (deadlock, trava que passou do tempo, conexões esgotadas): nada foi gravado, o ERP pode repetir. Nunca 500.
            contexto.HttpContext.Response.Headers.RetryAfter = "1";
            return Results.Problem(title: "Ocupado", detail: "O serviço está ocupado. Tente novamente em instantes.", statusCode: StatusCodes.Status503ServiceUnavailable, extensions: Code("embedded-busy"));
        }
        catch (EmbeddedUnavailableException ex)
        {
            // Sem chave mestra configurada (ou segredo ilegível): falha fechada, sem repetir segredo nem texto cifrado.
            return Results.Problem(title: "Indisponível", detail: "O segredo das integrações não está disponível.", statusCode: StatusCodes.Status503ServiceUnavailable, extensions: Code(ex.Code));
        }
        catch (InvalidCredentialsException)
        {
            return Results.Problem(title: "Credenciais inválidas", detail: "Tenant, e-mail ou senha não conferem.", statusCode: StatusCodes.Status401Unauthorized);
        }
        catch (InvalidPasswordResetException)
        {
            // A mesma resposta para tenant, e-mail ou token inexistente, expirado, já usado ou revogado.
            return Results.Problem(title: "Redefinição recusada", detail: "O token de redefinição é inválido ou expirou.", statusCode: StatusCodes.Status400BadRequest);
        }
        catch (LoginThrottledException ex)
        {
            // A mesma resposta exista o e-mail ou não. O Retry-After diz quando tentar de novo.
            contexto.HttpContext.Response.Headers.RetryAfter = Math.Ceiling(ex.RetryAfter.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return Results.Problem(
                title: "Muitas tentativas",
                detail: "Muitas tentativas de login. Tente novamente mais tarde.",
                statusCode: StatusCodes.Status429TooManyRequests);
        }
        catch (Exception ex) when (ex is TenantContextRequiredException or AuthenticationRequiredException)
        {
            return Results.Problem(
                title: "Autenticação necessária",
                detail: "Esta operação exige um usuário autenticado.",
                statusCode: StatusCodes.Status401Unauthorized);
        }
        catch (AccessDeniedException)
        {
            return Results.Problem(title: "Acesso negado", detail: "Você não tem permissão para esta operação.", statusCode: StatusCodes.Status403Forbidden);
        }
        catch (UserLookupThrottledException ex)
        {
            contexto.HttpContext.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(ex.RetryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return Results.Problem(title: "Muitas consultas", detail: "Muitas consultas de pessoas. Tente novamente em instantes.", statusCode: StatusCodes.Status429TooManyRequests, extensions: Code("lookup-throttled"));
        }
        catch (AssociationConfirmationInvalidException ex)
        {
            return Results.Problem(title: "Identificação inválida", detail: ex.Message, statusCode: StatusCodes.Status409Conflict, extensions: Code("association-confirmation-invalid"));
        }
        catch (UserNotEligibleForAssociationException ex)
        {
            return Results.Problem(title: "Pessoa não elegível", detail: ex.Message, statusCode: StatusCodes.Status409Conflict, extensions: Code(ex.Code));
        }
        catch (IdentityResourceNotFoundException ex)
        {
            return Results.Problem(title: "Não encontrado", detail: ex.Message, statusCode: StatusCodes.Status404NotFound);
        }
        catch (StructureMappingConflictException ex)
        {
            return Results.Problem(title: "Conflito", detail: ex.Message, statusCode: StatusCodes.Status409Conflict, extensions: Code("structure-mapping-conflict"));
        }
        catch (IdentityValidationException ex)
        {
            return Results.Problem(title: "Dados inválidos", detail: ex.Message, statusCode: StatusCodes.Status400BadRequest);
        }
        catch (RegistrationDisabledException ex)
        {
            return Results.Problem(title: "Cadastro desabilitado", detail: ex.Message, statusCode: StatusCodes.Status409Conflict, extensions: Code("registration-disabled"));
        }
        catch (UserLimitReachedException ex)
        {
            return Results.Problem(
                title: "Limite de usuários atingido",
                detail: ex.Message,
                statusCode: StatusCodes.Status409Conflict,
                extensions: new Dictionary<string, object?> { ["code"] = "user-limit-reached", ["limit"] = ex.Limit, ["used"] = ex.Used });
        }
        catch (LastAdministratorException ex)
        {
            return Results.Problem(title: "Último administrador", detail: ex.Message, statusCode: StatusCodes.Status409Conflict, extensions: Code("last-administrator"));
        }
        catch (DuplicateUserEmailException ex)
        {
            return Results.Problem(title: "Conflito", detail: ex.Message, statusCode: StatusCodes.Status409Conflict);
        }
    }
}
