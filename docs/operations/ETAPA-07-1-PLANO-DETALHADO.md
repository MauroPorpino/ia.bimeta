# Etapa 07, subetapa 07.1 — Plano detalhado: Gestão de Usuários e Administração Descentralizada

> ## SITUAÇÃO VIGENTE (09/12/2026, Prompt 24) — leia isto primeiro
>
> - **Onde estamos:** **Etapa 07.1 ENCERRADA em 09/12/2026** (B1, B2, B3 e DE-E07-A04), com aprovação expressa do proprietário e **commit definitivo** na branch `feature/v1-embedded` (sem push, sem merge). **Próxima etapa: 07.2 (07.2A, estrutura comercial), aguardando planejamento e autorização de início — não iniciada.** 07.3 a 07.7 não iniciadas.
> - **Como foi encerrada:** auditorias independentes aprovadas (reauditoria do Prompt 20 **FAVORÁVEL COM RESSALVAS NÃO IMPEDITIVAS**; E071-18-01/02 aprovados; E071-18-03 → BL-64); validação automatizada (Prompt 21); homologação assistida (Prompt 22); achados de interface **HOM-071-01 a 04 corrigidos** só no frontend (Prompt 23); **homologação funcional aprovada pelo proprietário** (Prompt 24). Registro: [PLANO §31](ETAPA-07-1-PLANO-DETALHADO.md).
> - **Resultados consolidados:** **7.416 aprovados** (unitários .NET 3.862; arquitetura 110; integração 2.745; frontend 699), **2 falhas intermitentes do BL-25** (não resolvidas) e **15 ignorados do BL-44**. Os resultados .NET são da versão anterior aos ajustes finais, que foram exclusivamente de frontend; o backend validado foi preservado.
> - **Decisões consolidadas (09/12/2026):** **Alternativa A** (o provisionamento pelo operador da plataforma fica fora da regra "só pessoa ativa" da associação organizacional); a **referência de associação é assinada (HMAC-SHA256), não cifrada**; com várias instâncias, a **mesma** `Identity:AssociationReferenceKey` deve ser configurada de forma **segura e compartilhada**; **BL-64** é condição de reavaliação antes da implantação multi-instância e da exposição pública.
> - **Backlog:** **encerrados** BL-38 (com DE-E06-017), BL-58, BL-63 e as parcelas da 07.1 do BL-60 e do BL-61. **Abertos:** BL-25, BL-28, BL-44, BL-64, BL-65, partes remanescentes do BL-60 e do BL-61, E07-01 a E07-09, R02-01 a R02-06 e G01 a G08 com seus gates; ressalvas não impeditivas preservadas (PLANO §29.5).
> - **Para iniciar a 07.2A (PROPOSTAS §13.2):** ratificar a **PA**; aprovar **formato monetário e arredondamento**; plano detalhado aprovado; sem valores reais no código (PI-06 como fixture sintética). A 07.2B exige ainda a **PB**, as correções **E07-01 a E07-03** e o ensaio **E07-08**. Resumo para o planejamento: [PLANO §31.4](ETAPA-07-1-PLANO-DETALHADO.md).
> - **Manifestos:** de referência `manifesto-etapa07-1-ajustes-interface.txt` (1.685 arquivos, preservado); o final do encerramento está em `C:\Projetos\ferramentas\homologacao-etapa07-1\`.
> - **O que abaixo é histórico:** as seções posteriores a este bloco preservam o registro cronológico e as decisões; em caso de divergência, **prevalece este bloco**.


**Data:** 06/12/2026 (Prompt 04 do proprietário). **Natureza:** planejamento. **Nada aqui é código, teste, migration, ADR aceito ou autorização de implementação.** A implementação da 07.1 **permanece NÃO AUTORIZADA** até a análise do ChatGPT e a autorização expressa do proprietário.

**Método e limites.** Inspeção **exclusivamente estática** do worktree `feature/v1-embedded` (HEAD `f11f314`), em 06/12/2026, feita por esta sessão e por dois subagentes de leitura; **nada foi compilado, executado ou testado**. Linhas citadas são do HEAD `f11f314` e podem deslocar-se. Itens marcados *não verificado* não foram lidos. O relatório da Auditoria 02 **não está disponível localmente**: os pareceres e os seis achados vêm do Prompt 04 (ver [PROPOSTAS §23](ETAPA-07-PROPOSTAS-ARQUITETURAIS.md)). Decisões empresariais e G01 a G08 **não são alteradas** ([ETAPA-07 §20](ETAPA-07-USUARIOS-LICENCIAMENTO-ATENDIMENTO.md)); este documento **não as duplica**.

Siglas: **UAS** = `UserAdminService.cs`; **Core**, **Infra**, **Pres** = projetos `IaBimeta.Identity.{Core,Infrastructure,Presentation}` (todos em `backend/modules/identity/`).

---

## 1. Escopo da 07.1 (o que entra, o que não entra)

| Item | Parte atendida na 07.1 | Parte que **não** é atendida |
|---|---|---|
| **DE-E07-A01** cadastro simplificado | Nome, e-mail, perfil; organização automática se única; unidade/setor opcionais; avançado opcional; permissões iniciais pelo perfil limitadas à autoridade de quem cadastra | Convite por e-mail (não existe envio de e-mail; o token continua entregue pelo administrador) |
| **DE-E07-A02** perfis e permissões | Modelo híbrido (já existente), perfis por organização (já existente), matriz inventariada, eventual ajuste de padrão **só após decisão** (§4, D07.1-1) | Perfis personalizados; permissões da gestão comercial, das filas e da distribuição automática |
| **DE-E07-A03** administração descentralizada | Cadastro e concessão por administrador restrito dentro da própria abrangência, em operação única; revogação local; desativação/alteração global só com autoridade sobre todos os vínculos | — |
| **DE-E06-017** administração descentralizada transacional | Atomicidade cadastro + concessões + restrições + vínculos + obrigação de auditoria | — |
| **BL-38** | Eliminar a limitação provisória **somente depois** de demonstrados os testes do §10 | Não é encerrado nesta rodada |
| **BL-58** | Revalidar autoridade e alvo **sob a trava** em `RevokeUserSessionsAsync` | Demais fluxos de revogação (sem alteração) |
| **BL-60** | Operações de **usuário** do Identity: eventos de sucesso pela `audit_outbox` na mesma transação | Auditoria de Tenancy, Channels, Capabilities e demais módulos; negações (`Denied`) continuam diretas |
| **BL-61** (parcela) | Interface de usuários: tela de auditoria de usuários (consumindo `/audit-events` e `descricaoDoMotivo`), lista de motivos sem espelho manual, teste do fluxo no nível da tela | Nomes de canal nas ativações de fluxo (07.3); teste UI-08 no nível do `App` só se tocar usuários (a confirmar) |

**Fora do escopo, não ampliado:** licenciamento e valores comerciais (07.2A/B), sessão restrita comercial (07.2B), filas, equipes e distribuição (07.3/07.4), indicadores (07.6), voz, SDK Embedded.

---

## 2. Levantamento dos componentes existentes (evidência estática)

| Componente | Localização | Comportamento atual | Requisito | Reaproveitável? | Lacuna | Alteração proposta |
|---|---|---|---|---|---|---|
| Admissão (cadastro) | UAS:111-135 `AdmitAsync`; `Pres/UserAdminEndpoints.cs:138-149` `POST /organizations/{orgId}/users/admissions`; `Core/Domain/User.cs` (`CreatePending`) | Usuário pendente (credencial inutilizável) + concessão do perfil + token de primeiro acesso, tudo em `RunExclusiveAsync`. Entrada: e-mail, nome, perfil, idioma | A01 | **Sim** (ponto de partida) | Não cria vínculos nem ajustes na mesma operação; evento direto pós-commit | Estender **aditivamente** com vínculos (e ajustes) opcionais na mesma transação; eventos pela outbox |
| Criação legada com senha | UAS:141-166; `POST /organizations/{orgId}/users` (`CreateUserRequest.Password`) | Segundo caminho de cadastro, "por compatibilidade", senha em claro no corpo | A01 (um caminho simples) | Avaliar | Duas portas de cadastro; mesma lacuna de vínculos | **Não remover** nesta rodada; submeter às mesmas garantias; descontinuação = decisão D07.1-3 |
| Primeiro acesso, convite, redefinição | UAS:169-260; `Core/Application/PasswordService.cs:143-166, 214-315`; `UserAdminEndpoints.cs:60-84` | Token de uso único, 24 h (primeiro acesso) e 30 min (redefinição), em claro só na resposta (`no-store`); sem e-mail | A01 | **Sim** | `IssueResetAsync` não roda sob a trava (`PasswordService:143-166`) | Manter; examinar `IssueResetAsync` na revalidação do BL-58 (candidato, **sem ampliar** o escopo sem aprovação) |
| Perfis e permissões padrão | `Core/Application/RolePermissions.cs`; `Core/Domain/PermissionCatalog.cs`; `GET /users/permission-catalog` | Lista explícita por perfil (matriz §4); escopo de organização por `Expand`; permissões "só tenant" apenas na concessão de tenant | A02 | **Sim** | Matriz só em código; Supervisor tem `ConversationManage` (ver §4, D07.1-1) | Nenhuma até a decisão D07.1-1 |
| Ajustes individuais | `Core/Domain/UserPermissionOverride.cs`; `EffectivePermissions.cs:20-85`; UAS:418-547 | Efetivas = perfil + `Grant` − `Deny` no mesmo escopo; **restrição prevalece**; `Deny` de tenant vale em todos; exige `UserPermissionManage`, posse da permissão concedida e concessão no escopo; confirmação e motivo | A02 | **Sim** | Aceita só após o cadastro | Permitir os mesmos ajustes **opcionalmente na admissão**, validados pelas mesmas regras, na mesma transação |
| Vínculos organizacionais (concessões) | `Core/Domain/UserOrganizationGrant.cs`; UAS:352-410 `SetRoleAsync`/`RevokeRoleAsync`; `PUT/DELETE /organizations/{orgId}/users/{id}/role` | Um perfil por usuário e escopo; revogar apaga os ajustes do escopo; concessão de tenant só por bootstrap | A02, A03 | **Sim** | Conceder perfil a usuário **existente** também não leva vínculos na mesma operação (mesma janela do BL-38); efeito da revogação sobre os vínculos da organização **não verificado** | `GrantRoleRequest` ganha vínculos opcionais (aditivo); verificar e testar o destino dos vínculos ao revogar |
| Vínculos de unidade/setor | `Core/Domain/UserStructureLink.cs:41-56`; `UserStructureLinkService.cs:255-334`; rotas `/users/{id}/structure-links`; `AccessPolicy.cs:91-102` | O vínculo **restringe** (interseção); sem vínculo vale a organização inteira; `AddAsync` exige concessão prévia, valida unidade/setor pelos contratos do Tenancy, é idempotente; remover o **último** amplia: exige motivo e quem tenha a organização inteira | A02, A03 | **Sim** | Operação separada da concessão (janela do BL-38); evento de auditoria **antes** do commit (`:286`, `:331`) | Versão transacional única com a concessão; auditoria pela outbox |
| Autoridade administrativa | UAS:636-654 `RefreshAuthorityAsync`; 573-587; 602-614 `Covers`/`HoldsInAllScopes`; 617-628 `RevalidateAdmissionAuthorityAsync`; 660-677 `RequireGrantReachAsync`; 682-704 `RequireRoleAssignableAsync` | `RefreshAuthorityAsync` relê o responsável sob a trava (ativo, permissões efetivas, vínculos); autoridade = interseção da requisição com a atual; `RequireAdministrable` exige permissão em todos os escopos do alvo e cobertura das permissões dele; `RequireGrantReach` bloqueia o restrito que concederia a organização inteira | A03 | **Sim — núcleo da 07.1** | `RequireAdministrable` chama `Refresh` fora da trava quando o chamador não a abriu (UAS:576) | Nenhum mecanismo novo: reutilizar; toda operação nova revalida **dentro** da seção exclusiva |
| Autopromoção | UAS:579-584; `UserStructureLinkService.cs:267` | Ninguém administra a si mesmo por rota que passe por `RequireAdministrable`; teto de cobertura | A03 | **Sim** | — | Teste negativo em **cada** rota nova |
| Último administrador | UAS:22, 707-733; `LastAdministratorException` → 409 `last-administrator` | Dentro da trava, depois da mudança; conta só administradores com escopo de **tenant** e as três permissões essenciais; desfaz tudo se não sobrar nenhum | A03 | **Sim** | Administrador de organização não conta (consistente com o desenho) | Reaplicar em toda operação nova que remova, desative ou restrinja |
| Vagas e limite | `UserAdmissionGuard.cs:22-57`; `Infra/UserAdminStore.cs:40-87`; `SharedKernel/UserAdmissionLock.cs`; `SetLimitAsync` em `host/IaBimeta.Api/Platform/PlatformCompanyService.cs:223-241` | `pg_advisory_xact_lock` por tenant; reentrante só se a transação já detém a trava; vaga usada = ativos + pendentes com token vivo; admissão exige cadastro habilitado e vaga; reativação exige vaga; tenant só consulta (`GET /users/usage`) | A03 | **Sim, sem mudança** | — | Conceder perfil a usuário **existente** não deve consumir vaga: **provar por teste** (não verificado se `SetRole` evita o guard) |
| Revogação de sessões | `PasswordService.cs:325-350`; `POST /organizations/{orgId}/users/{userId}/sessions/revoke` | Autorização conferida **antes** da seção exclusiva; sob a trava só `RevokeSessionsAsync` e a confirmação | BL-58 | **Parcial** | **BL-58 confirmado:** sem `RefreshAuthorityAsync` nem releitura do alvo sob a trava; depende da organização na rota | Mover a verificação para dentro de `RunExclusiveAsync`, com releitura do responsável e do alvo |
| Auditoria | `AuditWriter` (módulo Audit, separado); `IUserAdminStore.AddPendingAuditAsync` (`Infra/UserAdminStore.cs:26-38`); `IdentityAuditOutbox.cs`; Worker | A outbox exige transação aberta sob a trava (senão `InvalidOperationException`); entrega idempotente pelo Worker; hoje só confirmações e Embedded a usam | BL-60 | **Sim** | Cerca de 15 eventos de sucesso gravados **depois** do commit; dois eventos de vínculo gravados **antes** do commit (podem existir para operação desfeita) | Call sites de usuário passam à outbox; `Denied` permanece direto |
| Interface | `frontend/src/components/{Configuracoes,UsuariosConfig,NovoUsuario,UsuarioDetalhe,PermissoesDoUsuario,UsoDeUsuarios,TokenEmitido,estrutura/VinculosDoUsuario}.tsx`; `usuarios.ts`; `api/client.ts`; `motivos.ts` | Lista com filtros e painel de vagas; diálogo "Cadastrar usuário" (nome, e-mail, organização, perfil, prévia das permissões); detalhe com dados, situação, vínculos e perfil, permissões e vínculos de estrutura | A01, BL-61 | **Sim** | `NovoUsuario` não oferece unidade/setor nem ajustes; não há tela de auditoria de usuários; motivos espelhados à mão (`SensitiveOperation.cs:27-35` × `motivos.ts`) | Ver §8 |
| Standalone × Embedded | `SessionAuthenticator.cs:155-167`; `EmbeddedViews.cs:51-90`; `EmbeddedTicketService.cs:146`; `Infra/EmbeddedStore.cs:344-372` | Embedded: usuário federado (JIT, perfil Atendente na organização da conexão, uma vaga só com vínculo externo ativo); **sessão embutida nunca administra usuários** (o teto exclui `UserRead` e `UserManage`); conta com `OrganizationAdmin`/tenant é inelegível | E02 | **Sim, sem mudança** | — | Teste de regressão: a 07.1 não altera o teto nem o JIT |

**Limitação provisória do BL-38 (cadeia verificada):** `AdmitAsync` (UAS:116) → `RequireRoleAssignableAsync` (UAS:682-704) → linha 693 chama `RequireGrantReachAsync(..., targetUserId: null)`; se o responsável tem algum vínculo na organização (`!HasWholeOrganization`, `AccessPolicy.cs:98-102`), a admissão é negada com auditoria `Denied` e 403; a mesma checagem repete-se sob a trava em `RevalidateAdmissionAuthorityAsync` (UAS:617-628). Motivo: a concessão e o vínculo são duas operações; no intervalo o novo usuário teria a organização inteira. **Ressalva sobre a prova atual:** o teste `RatificacoesDaEtapa06ApiTests.cs:281` envia `{ name, email }` (sem `role` e com campo diferente de `displayName`) e afirma só `NotEqual(Created)`; **passaria também por 400**, sem provar que a negação vem do alcance de concessão. Deve ser **fortalecido antes** de ser usado como proteção (§10).

---

## 3. Cadastro simplificado (planejamento)

**Entrada mínima:** nome, e-mail, perfil. Os quatro perfis permanecem (Administrador = `OrganizationAdmin`, Supervisor = `Manager`, Atendente = `Attendant`, Usuário = `User`).

1. **Organização.** Uma única organização autorizada ao cadastrante → selecionada automaticamente; várias → seleção de abrangência (a interface já filtra "só onde há `UserManage`").
2. **Permissões iniciais:** as do perfil (`RolePermissions`), **limitadas** à autoridade efetiva do cadastrante: `RequireRoleAssignableAsync` já exige que ele detenha todas as permissões do perfil no escopo (e `UserPermissionManage` para Administrador e Supervisor). A configuração simplificada **nunca** concede acima desse limite.
3. **Unidade e setor: opcionais** para quem tem a organização inteira. **Obrigatórios, dentro da própria abrangência, para o cadastrante restrito** (ver §5, regra R1): é o que impede a configuração simples de ampliar acesso.
4. **Avançado (durante ou após):** vínculos e ajustes individuais podem ser enviados **na própria admissão** (mesma transação) ou depois pelas rotas existentes. Padrão da tela: seção "Avançado" recolhida.
5. **Primeiro acesso:** inalterado (token de uso único entregue pelo administrador).

**Diretriz preservada:** *Simples por padrão, avançado quando necessário.*

---

## 4. Perfis e permissões — matriz (comportamento existente × requisito)

Fonte: `Core/Application/RolePermissions.cs`. "Escopo tenant" = apenas na concessão de tenant (`TenantOnly`).

| Permissão | Admin | Superv. | Atend. | Usuário | Observação |
|---|---|---|---|---|---|
| OrganizationRead, StructureRead | ✔ | ✔ | ✔ | ✔ | |
| StructureManage | ✔ | ✔ | — | — | |
| StructureStatusManage | ✔ | — | — | — | |
| UserRead | ✔ | ✔ | — | — | |
| UserManage, UserStatusManage, UserPermissionManage | ✔ | — | — | — | Supervisor não administra usuários por padrão |
| ConversationRead, ConversationManage | ✔ | **✔** | ✔ | — | **Divergência com o requisito** (ver abaixo) |
| ChannelRead | ✔ | ✔ | ✔ | — | |
| ChannelManage | ✔ | — | — | — | |
| QueueRead | ✔ | ✔ | ✔ | — | |
| QueueSupervise | ✔ | ✔ | — | — | |
| QueueManage | ✔ | — | — | — | |
| ConsentManage | ✔ | ✔ | — | — | |
| IntegrationRead / WorkflowRead / WorkflowTest | ✔ | ✔ | — | — | |
| IntegrationManage, Test, Execute, ExecuteWrite; WorkflowManage, Publish | ✔ | — | — | — | |
| Só tenant: OrganizationCreate, AuditRead, TenantSettingsManage, EmbedManage, AiSettings*/AiCredentialManage/AiConnectivityTest/AiGenerationTest | ✔ | — | — | — | Perfis de plataforma só no tenant técnico |

**Pontos de decisão sobre permissões:**
- **Requisito:** "Não conceder automaticamente permissões operacionais de atendimento ao Supervisor." **Código atual:** o Supervisor recebe `ConversationRead` **e** `ConversationManage` (operar atendimentos). **É uma divergência real.** Alterar o padrão afetaria **supervisores já existentes** (as permissões são calculadas pelo perfil em tempo de execução) e exige análise de impacto e **ADR/emenda ao ADR 0042** antes de qualquer código. **Nada será alterado sem decisão (D07.1-1).** Opções para decisão: **(A)** manter o padrão atual (nenhuma alteração; o requisito é lido como "o Supervisor não ganha, *além do que já tem*, permissões operacionais novas"); **(B)** remover `ConversationManage` do padrão do Supervisor, com análise de impacto, comunicação e eventual concessão individual para quem precisa. **A 07.1 não depende da escolha para os demais blocos.**
- Perfis personalizados: **não** nesta etapa. Perfis distintos por organização: **já suportado** (uma concessão por usuário e escopo).
- Teste de reflexo: um teste de arquitetura/regressão que **congele** a matriz padrão atual (conjunto não vazio) para que mudança involuntária falhe.
- Permissões de gestão comercial, de filas e de distribuição **não** são antecipadas.

---

## 5. Administração descentralizada — regras e casos

**Regras (garantias da 07.1).**
- **R1 — Alcance do cadastro.** O cadastrante restrito (com vínculos na organização) só cadastra se **enviar vínculos** que estejam **todos** dentro da sua própria abrangência; sem vínculos a operação é negada (comportamento atual preservado). O acesso **resultante** (concessão + vínculos finais) deve estar contido na autoridade **resultante** do cadastrante, relida sob a trava.
- **R2 — Sem estado intermediário.** Usuário, concessão, ajustes, vínculos, token e obrigação de auditoria são gravados na **mesma transação**; falha em qualquer passo deixa **nada** gravado. O vínculo restritivo nasce com a concessão.
- **R3 — Sem aprovação superior** quando a autoridade é suficiente; **sem concessão acima da autoridade**; **sem autopromoção**; **sem ampliação de abrangência**.
- **R4 — Revogação local preserva os demais acessos válidos** e não altera situação cadastral global.
- **R5 — Alteração global** (dados pessoais, desativação) só por quem tem autoridade sobre **todos** os vínculos relevantes (`HoldsInAllScopes`/cobertura já existentes).
- **R6 — Último administrador utilizável** revalidado sob a trava em toda operação que remova, desative ou restrinja.
- **R7 — Vagas** centralizadas no tenant, consumidas sob a mesma trava; **associar usuário existente a outra organização do mesmo tenant não consome vaga** (provar por teste).
- **R8 — Histórico preservado** (nenhuma exclusão; remoção de vínculo mantém trilha de auditoria).

**Tratamento dos 12 casos.**

| # | Caso | Tratamento planejado | Estado hoje |
|---|---|---|---|
| 1 | Novo usuário por administrador **de organização** (organização inteira) | Admissão com vínculos opcionais; perfil limitado à autoridade | Existente (sem vínculos na operação) |
| 2 | Novo usuário por administrador **restrito a unidade** | Admissão **com vínculos obrigatórios**, todos dentro da unidade (R1), em uma transação | **Negado hoje** (BL-38) |
| 3 | Idem **restrito a setor** | Idem, dentro do setor (setor compartilhado só se a abrangência do responsável o cobre) | **Negado hoje** |
| 4 | Usuário **existente** precisa de acesso a **outra organização** | `PUT .../role` com vínculos opcionais na mesma transação; **sem nova vaga** | Parcial: vínculo é segunda chamada |
| 5 | Perfis **distintos** em organizações distintas | Já suportado (concessão por escopo); testar | Existente |
| 6 | Revogação em **uma** organização | `DELETE .../role` apaga concessão e ajustes do escopo; **verificar e testar** o destino dos vínculos dessa organização (não deixar vínculo órfão que restrinja concessão futura) e que as demais organizações e a situação cadastral ficam intactas | **Vínculos: não verificado** |
| 7 | **Remoção do último vínculo restritivo** | Mantém-se: amplia o acesso; exige motivo e autoridade sobre a organização inteira; auditoria própria | Existente (testado) |
| 8 | Dados pessoais de usuário com **múltiplos vínculos** | Só com autoridade sobre todos (R5); caso contrário 403 | Existente (confirmar por teste) |
| 9 | **Desativação global** | Idem R5 + motivo + último administrador | Existente |
| 10 | **Autopromoção** | Negada em todas as rotas novas e existentes; auditoria `Denied` | Existente |
| 11 | **Esgotamento das vagas** | 409 `user-limit-reached` sob a trava; nada gravado | Existente |
| 12 | **Alteração concorrente da autoridade** do cadastrante | `RefreshAuthorityAsync` sob a trava; autoridade = interseção; perda de autoridade entre a requisição e a trava ⇒ negação | Existente; **provar** para as rotas novas |

---

## 6. Concorrência e integridade transacional (principal exigência)

### 6.1. Mecanismos preservados
`UserAdmissionLock` (`pg_advisory_xact_lock` por tenant, na transação do Identity) e `IUserAdminStore.RunExclusiveAsync` (reentrante só se a transação já detém a trava; **falha fechada** caso contrário, R4-08); `RefreshAuthorityAsync` (revalidação da autoridade **original** sob a trava); comparação do acesso **resultante** com a autoridade resultante; `UserAdmissionGuard` (vagas, mesma trava); `EnsureAdministratorRemainsAsync` (último administrador, sob a trava, desfaz tudo); `audit_outbox` na mesma transação (obrigação durável); revogação de sessões (`RevokeSessionsAsync`) dentro da mesma seção. **Nenhum coordenador paralelo e nenhuma trava nova.**

### 6.2. Interação com a proteção estrutural do Tenancy (verificada)
- O Identity **não toma `StructureLock`** (nenhuma ocorrência em `modules/identity`); o Tenancy **não referencia `UserAdmissionLock`** (usos: Identity `UserAdminStore.cs:54`, `EmbeddedStore.cs:305,349`; definição no SharedKernel; o comentário do tipo está desatualizado). O Tenancy não chama o Identity.
- O Identity lê a estrutura **sob a trava de admissão**, por contrato (`IBusinessUnitDirectory.FindOrganizationIdAsync`, `IStructureDirectory.FindDepartmentAsync`, `DepartmentServesAsync`), em **outra conexão**, sem trava estrutural; não foi encontrado cache nos diretórios (corpo não lido por inteiro).
- **Janela existente (sem afirmar defeito):** (1) o Identity lê estrutura válida; (2) o Tenancy confirma, sob `StructureLock` exclusiva e em outra transação, desativação ou alteração de abrangência; (3) o Identity grava e confirma. **Nada coordena as duas partes entre 1 e 3.** A ausência de `StructureLock` no Identity **não** é, isoladamente, prova de segurança: a segurança depende de (a) o vínculo só **reduzir** acesso e (b) a estrutura ser **julgada novamente no consumo**.
- **Pendência de demonstração (impeditiva para liberar a parte de vínculos):** *não verificado* como o gate/`AccessPolicy` trata (i) concessão em organização **desativada depois** do cadastro, (ii) vínculo para unidade/setor desativado depois, (iii) setor compartilhado cuja abrangência deixou de cobrir a organização. O plano exige **testes que demonstrem** que, nesses três casos, o acesso efetivo **não é ampliado** (falha fechada) — com barreira determinística entre os passos 1 e 3.
- **Se a demonstração falhar:** alternativas (não adotadas): **(a)** reavaliar no consumo (se não houver); **(b)** tomar `StructureLock` **compartilhada** no Identity, **antes** da `UserAdmissionLock` (ordem a provar contra todas as demais), o que cria aresta de espera Identity→Tenancy e exige **ADR**; **(c)** tarefa de reconciliação. Impacto de (b): contenção com mudanças estruturais, nova ordem global e risco de ciclo. **Decisão só se os testes exigirem; nenhuma trava será introduzida preventivamente.**

### 6.3. Cenários examinados

| Cenário | Efeito pretendido | Prova planejada |
|---|---|---|
| Inativação de organização durante cadastro | Cadastro confirma; acesso efetivo ao consumir é negado pelo gate estrutural; nada ampliado | Barreira entre leitura e commit (§10, TC-03) |
| Inativação de unidade/setor durante concessão | Vínculo aponta para estrutura inativa ⇒ acesso nulo naquele vínculo; jamais a organização inteira | TC-03 |
| Alteração de abrangência de setor compartilhado | Vínculo existente não amplia; consumo julga | TC-03 |
| Revogação concorrente da autoridade de quem administra | Releitura sob a trava ⇒ negação auditada; o que já foi confirmado antes permanece | TC-04 |
| Remoção concorrente de vínculos restritivos | Serializada pela trava; ordem determinística; invariante R1 nos dois sentidos | TC-05 |
| Cadastros simultâneos disputando a última vaga | Exatamente um sucede; outro 409 | TC-06 |
| Alterações simultâneas dos últimos administradores | Serializadas; a que deixaria zero é desfeita | TC-07 |
| Revogação de sessões durante alteração de autoridade | Releitura sob a trava (BL-58); sessões revogadas na mesma seção | TC-08 |
| Falha entre persistência e auditoria | Mesma transação: ou ambos ou nenhum; entrega pelo Worker idempotente | TC-09 |

### 6.4. Matriz de travas por operação da 07.1 (alvo; hoje + planejado)

Todas rodam na **conexão e transação do `IdentityDbContext`**, sob **`UserAdmissionLock`** (única trava), liberada no commit/rollback. Leitura do Tenancy: **outra conexão**, sem trava.

| Operação | Ordem de aquisição | Revalidação (sob a trava) | Ponto de efetivação | Conflito | Falha |
|---|---|---|---|---|---|
| Admissão + vínculos + ajustes (nova versão) | `UserAdmissionLock` | `RefreshAuthorityAsync`; `RequireRoleAssignable`; R1; guard de vagas; unicidade de e-mail | commit único (usuário, concessão, ajustes, vínculos, token, `audit_outbox`) | 409 vagas/e-mail; 403 autoridade; serialização por tenant | rollback total; nada gravado |
| Conceder perfil a existente + vínculos | idem | autoridade; alvo ainda administrável; R1; sem guard de vaga (provar) | commit único | 403/409 | rollback total |
| Adicionar vínculo | idem | autoridade; estrutura (leitura); idempotência | commit | idempotente | rollback |
| Remover vínculo (inclui o último) | idem | autoridade; organização inteira se for o último; motivo | commit | 403 | rollback |
| Ajustes individuais | idem | autoridade; posse da permissão; escopo | commit | 403/422 | rollback |
| Desativar/reativar | idem | R5; último administrador (desativar); vaga (reativar) | commit | 409 | rollback total |
| Alterar dados pessoais | idem | R5 | commit | 403 | rollback |
| Revogar sessões (BL-58) | idem | **nova:** `RefreshAuthorityAsync`, releitura do alvo e `RequireAdministrable` sob a trava | commit (sessões + obrigação) | 403/404 | rollback total |

**Ordem global:** não se afirma sequência global (G04). Para a 07.1: **nenhum caminho novo toma `UserAdmissionLock` e `StructureLock` juntas**; o teste de arquitetura/concorrência deve provar que **nenhum** caminho do Identity toma `StructureLock` e **nenhum** do Tenancy toma `UserAdmissionLock`. A matriz global corrigida (R02-05) está em [PROPOSTAS §8.1](ETAPA-07-PROPOSTAS-ARQUITETURAIS.md).

### 6.5. Auditoria (BL-60) — tratamento
Eventos de **sucesso** das operações de usuário passam à `audit_outbox` na transação (lista no §2, linha Auditoria). Regras: (1) **preservar os nomes** de operação existentes para não quebrar leitores e testes (confirmar na implementação se o `.confirmed` atual vira redundante; **não** remover sem teste e sem decisão de compatibilidade); (2) **`Denied` permanece direto** (a transação seria desfeita pela exceção); (3) os dois eventos de vínculo gravados **antes** do commit passam à outbox (hoje podem existir para operação desfeita); (4) sem texto livre no evento direto; (5) o Worker já entrega com repetição e idempotência por `Id`.

---

## 7. Contratos de API previstos (evolução aditiva)

Nenhuma rota é removida ou renomeada. Permissões continuam checadas nos serviços; erros pelo `TratarErrosDoIdentity`.

| Operação | Método e rota | Mudança | Entrada nova (opcional) | Validações | Erros | Idempotência |
|---|---|---|---|---|---|---|
| Admissão | `POST /organizations/{orgId}/users/admissions` (existente) | **Aditiva** | `structureLinks[]` (`businessUnitId`/`departmentId`), `permissionOverrides[]` (`permission`, `effect`, `reason`) | R1; ajustes pelas regras de `SetOverride`; perfil limitado à autoridade | 400, 403 (`UserPermissionManage` / alcance), 409 (`user-limit-reached`, e-mail duplicado), 422 estrutura inválida | E-mail único; reenvio com mesmo e-mail ⇒ 409 (sem segundo usuário) |
| Conceder perfil | `PUT /organizations/{orgId}/users/{id}/role` | **Aditiva** | `structureLinks[]` | R1; confirmação e motivo (já existentes) | 400/403/404/409 | Repetível (mesmo resultado) |
| Vínculos | `POST/DELETE /users/{id}/structure-links` | Sem mudança de contrato | — | Inalteradas | Inalterados | Já idempotente |
| Revogar sessões | `POST .../sessions/revoke` | Sem mudança de contrato (BL-58 é interno) | — | Autoridade sob a trava | 403/404 | Repetível |
| Consulta de auditoria (BL-61) | `GET /audit-events` (existente, módulo Audit) | Uso pela interface; filtros existentes | — | `AuditRead` | 403 | n/a |
| Catálogo | `GET /users/permission-catalog` | Opcional: expor `defaultsByRole` já existente | — | — | — | n/a |

**Compatibilidade:** os campos novos são opcionais; clientes atuais continuam funcionando (admissão sem vínculos por quem tem a organização inteira). **Não criar rotas redundantes.** Impactos em integrações: Embedded **não** usa a administração de usuários (teto exclui `UserRead`/`UserManage`); JIT inalterado. **Standalone, FullAttendant e CustomerOnly preservados.** A rota legada `POST /organizations/{orgId}/users` permanece (D07.1-3).

---

## 8. Interface (esboços textuais; sem implementar)

**Reaproveita:** `UsuariosConfig`, `NovoUsuario`, `UsuarioDetalhe`, `PermissoesDoUsuario`, `VinculosDoUsuario`, `UsoDeUsuarios`, `TokenEmitido`, helpers `usuarios.ts`, `motivos.ts`.

**Conceitos distintos na tela (nunca misturados):** *situação cadastral* (ativo, pendente, inativo) ≠ *permissões efetivas* ≠ *abrangência empresarial* (organização, unidade, setor) ≠ *ocupação de licenças* (painel de vagas). **Nada** aqui trata de disponibilidade operacional de atendentes.

```
Lista de usuários  [Cadastrar usuário]            Vagas: 12 de 20 usadas (8 livres)
 filtros: busca · perfil · organização · situação
 | Nome | E-mail | Perfil | Abrangência | Situação | Personalizado |

Cadastrar usuário (1 organização autorizada → campo oculto, preenchido)
 Nome [____]  E-mail [____]  Perfil (o) Atendente ( ) Supervisor ...   → prévia das permissões do perfil
 ▸ Avançado (recolhido)  Unidades/setores [ ]  Permissões individuais [ ]
   (cadastrante restrito: unidades/setores já exibidos, obrigatórios, só os da sua abrangência)
 [Cadastrar]  → "Primeiro acesso" mostra o token uma vez (TokenEmitido)

Detalhe do usuário: Dados · Situação e acesso · Perfis por organização · Permissões · Abrangência
 Revogar acesso nesta organização (confirmação + motivo) ≠ Desativar usuário (global, só com autoridade total)
 Remover último vínculo: aviso "amplia o acesso à organização inteira" + motivo
 Auditoria do usuário (BL-61): lista de eventos com descrição do motivo
```

Configuração mínima (empresa pequena): uma organização, sem vínculos, perfil por padrão. Empresa maior: várias organizações/unidades/setores, vínculos e ajustes. Estados de erro: 403 (mensagem de autoridade), 409 vagas/e-mail/último administrador (mensagens existentes H06-UI), 422 estrutura inválida. **Convite e primeiro acesso:** sem e-mail; o token é exibido uma vez.

---

## 9. Tratamento individual do backlog (nenhum item encerrado nesta rodada)

| Item | Estado | Plano | Prova de saída | Fica para depois |
|---|---|---|---|---|
| **BL-38** | Limitação provisória válida | Admissão e concessão com vínculos na mesma transação (R1, R2) | TC-01..07 aprovados **e** teste de limitação fortalecido (corpo válido, 403 esperado) antes de qualquer alteração | — |
| **BL-58** | Confirmado por inspeção | Verificação sob a trava com releitura do responsável e do alvo | TC-08 | `IssueResetAsync` (`PasswordService:143-166`, sem trava): **candidato**, só entra com aprovação |
| **BL-60** | Confirmado (≈15 eventos pós-commit; 2 pré-commit) | Outbox nos call sites de usuário (§6.5) | TC-09 (falha injetada) | Auditoria de outros módulos |
| **BL-61** | Parcial | Tela de auditoria de usuários, lista de motivos única, teste de tela | Testes de frontend | Canais nas ativações de fluxo (07.3); teste UI-08 no nível do `App` (a confirmar) |

---

## 10. Plano de testes (futuro; nada executado)

**Princípios:** preferir **barreiras determinísticas** (retenção de transação `pg_advisory_xact_lock` por conexão auxiliar; *test doubles* com pausa nos contratos `IStructureDirectory`/`IBusinessUnitDirectory`; `TaskCompletionSource`) a atrasos; **PostgreSQL real descartável**; dados sintéticos; testes **direcionados** durante o desenvolvimento e **uma** validação completa sobre a versão estabilizada (METODOLOGIA §10).

| Id | Cenário | Tipo | Falha se… (mutação que o teste detecta) |
|---|---|---|---|
| TC-01 | Cadastro por restrito à unidade (e por restrito a setor) com vínculos dentro da abrangência | Integração API | Admissão não cria vínculos na mesma transação |
| TC-02 | Mesmo cadastro com vínculo **fora** da abrangência; sem vínculos; com organização inteira | Negativo | Remover `RequireGrantReach`/R1 libera acesso excedente |
| TC-03 | Estrutura alterada entre a leitura e o commit (organização, unidade, setor compartilhado) | Concorrência (barreira) | Acesso efetivo ampliado ou vínculo perdido |
| TC-04 | Autoridade do cadastrante revogada entre a requisição e a trava | Concorrência | Remover `RefreshAuthorityAsync` sob a trava |
| TC-05 | Remoção concorrente de vínculos restritivos e adição | Concorrência | Estado intermediário permissivo |
| TC-06 | Duas admissões disputando a última vaga | Concorrência | Remover a trava ⇒ ocupação acima do limite |
| TC-07 | Dois administradores se rebaixando/desativando simultaneamente | Concorrência | Perda do último administrador |
| TC-08 | Revogar sessões com autoridade perdida sob a trava (BL-58) | Concorrência/negativo | Verificação fora da trava |
| TC-09 | Falha injetada após cada passo (usuário, concessão, vínculo, token, outbox) | Atomicidade | Estado parcial ou evento perdido |
| TC-10 | Autopromoção em **cada** rota (existente e nova) | Negativo | Rota sem `RequireAdministrable` |
| TC-11 | Revogar acesso em uma organização preserva as demais e a situação cadastral; destino dos vínculos | Integração | Revogação local afeta contexto indevido |
| TC-12 | Usuário existente recebe perfil em outra organização sem consumir vaga | Integração | Concessão consome vaga |
| TC-13 | Isolamento multi-tenant: tenant B não vê/altera usuários de A, nem pelas rotas novas | Isolamento | Consulta sem `TenantId` |
| TC-14 | Auditoria: cada operação de sucesso produz **exatamente um** evento na outbox; `Denied` direto; sem evento para operação desfeita | Auditoria | Evento pós-commit/pré-commit residual |
| TC-15 | Matriz de permissões padrão congelada (conjunto **não vazio**) | Regressão/arquitetura | Mudança involuntária de padrão |
| TC-16 | Enumeração das rotas de usuário: toda rota que cria/concede exige autoridade sob a trava; lista não vazia | Arquitetura | Rota nova sem proteção |
| TC-17 | Nenhum caminho do Identity toma `StructureLock`; nenhum do Tenancy toma `UserAdmissionLock` | Arquitetura | Ordem de travas invertida (G04) |
| TC-18 | Teste de limitação do BL-38 **fortalecido** (corpo válido, 403 com causa) | Regressão | Passar por 400 (falso verde) |
| TC-19 | Embedded: teto e JIT inalterados; sessão embutida não administra usuários; FullAttendant e CustomerOnly como hoje | Compatibilidade | Regressão do Embedded |
| TC-20 | Frontend: cadastro simplificado (organização única automática; várias; restrito com vínculos obrigatórios), Avançado, lista, vagas, tela de auditoria | Frontend | UI oferece o que o backend nega |
| HF-01..05 | Homologação funcional pelo proprietário (§13) | Funcional | — |

Cada teste crítico deve ser **capaz de falhar** removendo a proteção (verificação por mutação manual documentada na implementação). **Sem execução indiscriminada** da suíte completa.

---

## 11. Ambiente de desenvolvimento e homologação

Banco **descartável** (PostgreSQL 5433, esquema novo por execução; **sem** tocar o banco de teste compartilhado nem o de demonstração); dados e credenciais **sintéticos**; seeds: empresa pequena (1 organização, 3 usuários), média (2 organizações, 6 usuários, vínculos) e grande (3 organizações, unidades, setores compartilhados, administradores restritos de unidade e de setor). Ambientes de demonstração existentes (`demo-usuarios`) **preservados**. Migrations: **a 07.1 prevê nenhuma migration obrigatória** (nenhuma coluna nova é necessária pelo desenho atual); se a verificação de vínculos órfãos (TC-11) exigir correção de dados, será migration **aditiva** própria, com ensaio, backup e rollback. Backup do banco descartável antes de qualquer aplicação. Nenhum provedor pago, WhatsApp real ou ERP externo.

---

## 12. Sequência de implementação proposta (3 blocos; não iniciada)

| Bloco | Objetivo | Dependências | Componentes | Alterações | Testes | Riscos | Conclusão |
|---|---|---|---|---|---|---|---|
| **B1 — Fundação de segurança** | BL-58, BL-60 (call sites de usuário), fortalecer o teste do BL-38, congelar a matriz | Plano aprovado; branch e linha de base | `PasswordService`, `UserAdminService`, `UserStructureLinkService`, testes | Revalidar sob a trava; outbox; sem mudar contratos | TC-08, 09, 14, 15, 17, 18 | Duplicação de eventos `.confirmed`; compatibilidade de leitores | Testes direcionados verdes; regressão sem diferenças |
| **B2 — Administração descentralizada transacional** | BL-38: admissão e concessão com vínculos (e ajustes) em uma transação; R1 a R8 | B1; demonstração da janela estrutural (TC-03) | `UserAdminService`, `UserStructureLinkService`, `Pres` (DTOs aditivos) | Contratos aditivos (§7) | TC-01..07, 10..13, 16 | Janela estrutural (§6.2); vínculos órfãos | Todos os TC do bloco verdes; limitação do BL-38 removida **só então** |
| **B3 — Interface e consolidação** | Cadastro simplificado, Avançado, auditoria de usuários (BL-61), documentação | B2 | `NovoUsuario`, `UsuarioDetalhe`, `VinculosDoUsuario`, nova tela de auditoria, `motivos.ts` | Telas e testes de frontend | TC-19, 20; validação completa **uma vez** | Divergência UI × backend | Auditoria independente consolidada; homologação |

**Auditoria técnica independente consolidada:** **após o B2** (antes do B3), porque concentra o risco de concorrência e autorização. Segurança, integridade e reaproveitamento **antes** da interface. Os blocos **não** são subetapas independentes.

---

## 13. Critérios de entrada e saída

**Entrada para futura implementação:** plano analisado pelo ChatGPT; decisões pertinentes aprovadas (D07.1-1 e D07.1-2 resolvidas ou explicitamente adiadas para os blocos que dependem delas); segurança da coordenação suficientemente demonstrada **no planejamento** (§6); independência das subetapas posteriores confirmada (§15); ambiente descartável definido (§11); branch e linha de base confirmadas; **autorização expressa do proprietário**.

**Saída da 07.1:** requisitos implementados; backlog tratado **com evidência**; testes direcionados aprovados; validação consolidada da versão estabilizada; auditoria independente sem P0/P1 impeditivos relacionados à subetapa; homologação funcional aprovada pelo proprietário; documentação atualizada; commit **somente** mediante autorização expressa. Os P1 das subetapas posteriores permanecem registrados com gates próprios; **encerrar a 07.1 não encerra a Etapa 07 nem autoriza produção.**

**Homologação funcional (proprietário):** HF-01 cadastro simplificado em empresa pequena; HF-02 cadastro por administrador restrito a unidade; HF-03 mesmo por setor; HF-04 acesso de usuário existente a outra organização sem nova vaga (**complemento de 08/12/2026, DE-E07-A04:** inclui a associação por **administrador autorizado apenas na organização de destino**, localizando a pessoa pelo **e-mail completo**); HF-05 revogação local, remoção do último vínculo, esgotamento de vagas, autopromoção negada e trilha de auditoria.

---

## 14. Pré-condições processuais antes de codificar

1. Fortalecer **primeiro** o teste do BL-38 (TC-18) para que a limitação preventiva seja realmente provada.
2. Demonstrar a janela estrutural (§6.2; TC-03) **antes** de liberar vínculos transacionais.
3. Definir branch/worktree e linha de base de testes.

---

## 15. Independência da 07.1 em relação às subetapas posteriores (releitura)

A 07.1 continua **planejável e implementável sem** E07-01/02, PB, PC e o gate composto: **não** acrescenta `StructureLock` ao Identity, **não** altera o gate nem a autenticação de sessão, **não** cria entidade comercial e **não** mantém trava durante chamada a outro contexto além da **leitura** já existente. Esta releitura é **estática**. A localização do gate composto (host × Application do Identity) fica para a **07.2B** ([PROPOSTAS §23.3](ETAPA-07-PROPOSTAS-ARQUITETURAIS.md)); **nada** do plano depende dela.

---

## 16. Decisões adicionais realmente necessárias

| Id | Decisão | Quando | Observação |
|---|---|---|---|
| **D07.1-1** | Supervisor mantém `ConversationManage` (A) ou perde (B)? | Antes do bloco que altere padrões (opcional); **não bloqueia B1/B2** | Alterar exige ADR/emenda ao 0042 e análise de impacto |
| **D07.1-2** | Aceitar o plano de 3 blocos e a auditoria consolidada após o B2 | Antes da implementação | Procedimental |
| **D07.1-3** | Futuro do cadastro legado com senha (manter ou descontinuar) | Pode ser adiada | Sem remoção nesta rodada |

Nenhuma decisão **empresarial** nova é necessária para a 07.1. A emenda técnica ao ADR 0042 §3 (autocontratação; DE-E07-014.7 e 014.8 preservadas) é **anterior às funcionalidades comerciais**, não à 07.1.

---

## 17. Riscos e limitações

- Inspeção **estática**; nenhum comportamento foi executado. Os itens *não verificados* (§2, §6.2) são pré-condições de teste, não afirmações.
- Janela estrutural Identity×Tenancy (§6.2): depende de demonstração; pode exigir ADR se falhar.
- Compatibilidade de auditoria (`.confirmed` × evento principal) e de leitores existentes.
- Vínculos órfãos após revogação local (não verificado).
- Mudança de padrão de permissões (D07.1-1) afeta usuários existentes.
- O teste do BL-38 atual pode estar produzindo falso verde.
- Auditoria 02 não disponível localmente; os seis achados vêm do prompt.

---

## 18. Decisões aprovadas em 06/12/2026 e implementação dos blocos B1 e B2 (Prompt 05)

**Evidência.** Aprovação expressa do proprietário, em 06/12/2026, após a análise integral deste plano pelo ChatGPT (Prompt 05). **Autorizados somente B1 e B2.** **B3 não está autorizado.** Onde este plano divergir das decisões abaixo, **prevalecem as decisões**. A implementação é **entregue para auditoria independente**; **nada é declarado encerrado ou homologado**.

| Id | Decisão | Regras e restrições | Dependências |
|---|---|---|---|
| **D07.1-1** | **Alternativa B.** O Supervisor tem, por padrão, permissões de supervisão **sem** `ConversationManage` | Emenda ao ADR 0042 (06/12/2026) antes da alteração; operações de atendimento por concessão individual expressa; sem outro usuário, perfil ou licença; concessões e restrições individuais preservadas; transição controlada com inventário somente de leitura; **sem aplicação em produção nem nos ambientes de demonstração preservados** | ADR 0042; §4 deste plano |
| **D07.1-2** | **Alternativa A.** Sequência: B1, B2, análise do ChatGPT, auditoria independente do Codex, correções e eventual reauditoria, **B3 mediante autorização**, reauditoria dos impactos do B3, validação completa, homologação, commit mediante autorização | Este prompt autoriza **só B1 e B2** | §12 |
| **D07.1-3** | **Alternativa B.** Descontinuação **progressiva** do cadastro legado com senha: o primeiro acesso é o procedimento padrão | Preservar senhas e cadastros existentes, a API legada (compatibilidade temporária), token de uso único e validade limitada, definição da senha pelo próprio usuário e proteções contra exposição; **sem** recadastramento obrigatório, **sem** e-mail automático, **sem remover** a API legada; a API legada **não contorna** as novas garantias e **pode preservar a limitação preventiva** para administradores restritos; a descontinuação **na interface** é do B3 | §2, §7 |

Os resultados da implementação, dos testes e da revisão interna estão registrados no relatório da entrega e nas seções de situação dos documentos oficiais; **este plano não é reescrito** para refletir o resultado.


---

## 19. Implementação dos blocos B1 e B2 (Prompt 05, 06/12/2026) — registro para auditoria

**Situação:** implementado no working tree (sem stage, commit, push ou publicação), **entregue para auditoria; nada declarado encerrado**. BL-38, BL-58 e BL-60 **não** são marcados como encerrados; B3, 07.2A/B e o gate comercial composto **não** foram iniciados. Os testes abaixo foram **executados nesta sessão por subagentes** (relatórios próprios) e **reexecutados em parte pelo orquestrador** (ver "Conferência"); as provas por mutação vêm dos relatórios dos subagentes.

### 19.1 B1 — fundação de segurança

| Item | Resultado |
|---|---|
| **BL-38 (teste)** | O teste antigo enviava `{name,email}` sem `role`, caía em 400 (perfil inválido) e `NotEqual(Created)` passava (**falso-verde**). TC-18 usa corpo válido, controle com administrador da organização inteira (201), restrito = 403 com problema "Acesso negado", fotografia SQL idêntica antes/depois e exatamente 1 `Denied` com `ResourceType` "user". Executado primeiro contra o código ainda atual (2/2 aprovados); mutação M4 (remover `RequireGrantReachAsync`) o reprova |
| **BL-58** | `RevokeUserSessionsAsync` decide **sob `RunExclusiveAsync`** com `RefreshAuthorityAsync`; revogação continua **global por usuário** (a sessão não tem organização). TC-08 com barreira determinística; mutação M1 reprova 3 de 4 testes |
| **Achado novo (severidade recomendada: alta)** | `PasswordService.IssueResetAsync` **não** rodava sob a trava: responsável que perdesse a autoridade em paralelo ainda emitia o token (tomada de conta do alvo). Corrigido sob a trava (token e evento na mesma transação); caminho do operador também; mutação M2 reprova 2 testes |
| **BL-60** | 22 operações de sucesso de usuário passam pela `identity.audit_outbox` na **mesma transação** (`StoreSuccessAsync`); `Denied` segue direto; nomes de evento preservados. **Não migradas (justificadas):** `SetMyPreferredLocaleAsync`, `ChangeOwnPasswordAsync`, `RedeemResetAsync` (sucesso anônimo), além de `AuthenticationService`, `PlatformOperatorService`, `StructureMappingService`. Efeito operacional: **sem o Worker no ar o evento fica retido na outbox**. Provas: Worker real em hospedeiro e como processo do SO |
| **TC-17 (ordem das travas)** | Teste arquitetural: Identity usa só `UserAdmissionLock`, Tenancy só `StructureLock`; mutação M6 reprova |

### 19.2 B2 — administração descentralizada transacional

- **Contratos (aditivos, nenhuma rota removida):** `POST /organizations/{org}/users/admissions` aceita `structureLinks`, `permissionOverrides`, `confirmed`; `PUT .../role` aceita `structureLinks`. **Semântica:** omitido = null = vazio = nada (comportamento anterior; sem vínculo = organização inteira, concedível só a quem a tem inteira); elemento nulo/vazio, Guid vazio, mais de 50 itens, estrutura inexistente ou de outra organização/tenant = **400** (o plano dizia 422; mantido 400, como o vínculo avulso) e **nada gravado**; duplicado = um; `PUT role` **acrescenta** vínculos (idempotente). Ajustes exigem `confirmed=true`, motivo válido e cobertura pela autoridade do responsável.
- **Transação única** (admissão: trava → releitura da autoridade → plano de ajustes → vagas → leitura do Tenancy → usuário+concessão → vínculos → ajustes → token → outbox → commit). Falha injetada em 5 pontos da admissão e 3 do `PUT role` não deixa nada gravado.
- **Defeito demonstrado e corrigido (R5):** administrador restrito à unidade U1 atualizava, desativava, emitia redefinição/primeiro acesso e revogava sessões de usuários de U2 ou da organização inteira. Agora as operações globais exigem `structureReach` (alvo com vínculos na organização, todos dentro dos do responsável). Isso **fecha a lacuna** deixada pelo B1 (BL-58 ignorava vínculos do alvo).
- **Local × global e órfãos:** `DELETE .../role` exige alcance, preserva outras organizações e situação cadastral, remove vínculos órfãos da organização (salvo se há concessão de tenant, onde o vínculo continua restringindo).
- **Vagas e último administrador:** `PUT role` em outra organização não consome vaga; limite esgotado = 409 sem gravação; 2 admissões disputando a última vaga = 1; 2 desativações simultâneas do último administrador = 1 sucesso.
- **Identity × Tenancy (PostgreSQL real, barreiras, `pg_locks`):** com a leitura do Tenancy feita e o Identity retendo `UserAdmissionLock`, a `StructureLock` está 0 concedida/0 esperando; unidade, organização ou setor alterados entre a leitura e o commit **não** causam espera nem deadlock; o vínculo nasce e o gate bloqueia no consumo; reativação estrutural devolve acesso **só** à unidade do vínculo. **Janela residual demonstrada, severidade baixa:** vínculo para estrutura inativa é aceito (também no vínculo avulso); efeito prático nulo, revertido na reativação. Endurecer = decisão do proprietário. Nenhuma trava nova.
- **API legada:** cadastro legado com senha, admissão sem vínculos, `PUT role` sem vínculos e demais rotas citadas recusam o restrito (403, nada gravado); autopromoção (TC-10): 16 rotas, todas 403.
- **TC-16 (arquitetura):** todo método público de escrita dos 4 serviços usa `RunExclusiveAsync` + releitura da autoridade; método novo sem classificação falha; 18 rotas de escrita enumeradas.

### 19.3 D07.1-1 — Supervisor

`ConversationManage` removido do padrão `Manager` (uma linha em `RolePermissions.cs`; **ninguém ganhou permissão**; ajustes individuais preservados). Manager: 13 → 12 permissões. Inventário por rota: `ConversationManage` é exigido em `HandlingService`, `ContactLinkService`, `CustomerLinkService` e `QueueItemService` (entrar em fila); leitura e supervisão de fila ficam em `ConversationRead`, `QueueSupervise` e `QueueRead` — granularidade suficiente. Embedded: teto de 6 do FullAttendant usa o papel Atendente; Supervisor = 5. **Seis cenários provados** (lê; sem concessão não opera; Atendente e Administrador seguem operando; com Grant expresso opera; Deny preservado; nada concedido às escondidas).

**Impacto a decidir pelo proprietário:** como o papel Atendente contém `ConversationManage` e a regra é "quem administra só alcança quem tem o que ele tem", um Supervisor com `UserManage` delegado **perde a capacidade de cadastrar/gerir Atendentes** sem a concessão individual. **Transição:** inventário somente-leitura (consulta abaixo, validada no banco de teste, **não executada em banco existente**); decidir por usuário; conceder pela rota de ajustes antes do deploy; reverter = restaurar a linha.

```sql
SELECT u.tenant_id, u.id AS user_id, u.email, u.display_name, u.status, g.organization_id,
 EXISTS (SELECT 1 FROM identity.user_permission_overrides o WHERE o.tenant_id=g.tenant_id AND o.user_id=g.user_id AND o.organization_id IS NOT DISTINCT FROM g.organization_id AND o.permission='ConversationManage' AND o.effect='Grant') AS ja_tem_concessao_individual,
 EXISTS (SELECT 1 FROM identity.user_permission_overrides o WHERE o.tenant_id=g.tenant_id AND o.user_id=g.user_id AND o.organization_id IS NOT DISTINCT FROM g.organization_id AND o.permission='ConversationManage' AND o.effect='Deny') AS tem_restricao_individual,
 (SELECT count(*) FROM identity.sessions s WHERE s.tenant_id=g.tenant_id AND s.user_id=g.user_id AND s.revoked_at IS NULL AND s.expires_at>now()) AS sessoes_ativas,
 (SELECT count(*) FROM audit.audit_events a WHERE a.tenant_id=g.tenant_id AND a.actor_user_id=g.user_id AND a.outcome=1 AND a.operation LIKE 'contact-center.item.%' AND a.occurred_at>now()-interval '90 days') AS operacoes_de_atendimento_90d
FROM identity.user_organization_grants g JOIN identity.users u ON u.tenant_id=g.tenant_id AND u.id=g.user_id
WHERE g.role='Manager' AND u.status IN ('Active','Pending')
ORDER BY u.tenant_id, u.email, g.organization_id;
```

### 19.4 Testes e conferência

- **Subagentes (cópia do worktree, layout normal):** build `--no-incremental` 0 avisos/0 erros; Identity.Tests 401; ArchitectureTests 101; integração direcionada B1 508 e B2 240; Namespace Api (B1) 486; suíte ampla do B2 1465 + 3 falhas por efeito do D07.1-1, corrigidas e reexecutadas. 19 mutações temporárias (6 no B1, 13 no B2), restauração conferida por hash.
- **Orquestrador (worktree, 07/12/2026):** build 0 avisos/0 erros; Identity.Tests 401/401; ArchitectureTests 101/101; integração direcionada (B2, B1 sem o teste do Worker como processo, Ratificações, SupervisaoDeFilas) 97/97. **Não reexecutadas:** mutações, suíte ampla, teste do Worker como processo (exige layout normal; o `IaBimeta.Api.exe` PID 30236 trava as DLLs do worktree, não foi tocado).
- **Preexistentes:** `SenderIaDesativadaDuranteOEnvioTests` (2 timeouts, idênticos no HEAD limpo). **Anomalia não reproduzida:** testhost em laço de CPU em `EnvioDeMidiaTests` em 2 execuções do B1; passou isolada e na execução completa (não provada inocente).
- **Sem migration, sem NuGet novo, sem dependência nova entre módulos, sem alteração de banco existente.**

### 19.5 Riscos e pendências

Impacto do D07.1-1 em supervisores com `UserManage` delegado (decisão do proprietário); vínculo para estrutura inativa aceito (baixa); eventos do B1 dependem do Worker; `ChangeOwnPassword`/`RedeemReset`/locale fora da outbox; `IntegrationAdminService` (Embedded) não analisado quanto à releitura da autoridade; TC04c sem mutação própria; B3 (UI, BL-61) e a auditoria independente (Codex) pendentes.


---

## 20. Auditoria independente B1/B2 (Prompt 06) e autorização das correções (Prompt 07, 07/12/2026)

**Fonte.** O relatório integral da auditoria do Prompt 06 **não está disponível localmente nesta sessão**; os achados abaixo vêm do texto do Prompt 07 (classificação e localizações do Codex, preservadas). **Resultado:** P0 = 0, **P1 = 2**, **P2 = 2**, P3 = 0. Pareceres: **B1 DESFAVORÁVEL; B2 DESFAVORÁVEL; aptidão para iniciar B3 DESFAVORÁVEL**. O Codex confirmou a correspondência integral do manifesto `manifesto-etapa07-b1b2.txt` (1656 arquivos). Correção do inventário anterior: foram **8 arquivos novos** (1 de código e 7 de testes), e não 9.

| Achado | Sev. | Tema | Origem (Codex) | Tratamento autorizado |
|---|---|---|---|---|
| **E071-06-01** | **P1** | Contorno da autorização ao acrescentar vínculo restritivo (`UserStructureLinkService.AddAsync`, `SetRoleAsync`, `RequireGrantReachAsync`): a abrangência **anterior** do alvo não é avaliada | B2 | Correção obrigatória e impeditiva, em conjunto com E071-06-03 |
| **E071-06-02** | **P1** | Chave Embedded emitida ou rotacionada após perda concorrente de `EmbedManage` (`IntegrationAdminService.AddKeyAsync`, `RequireAdminAsync`, `EmbeddedStore.TryAddKeyCoreAsync`) | B1 | Correção obrigatória e impeditiva |
| **E071-06-03** | **P2** | Administração local excessivamente restritiva (`RevokeRoleAsync`, `RequireAdministrableAsync`, `HoldsInAllScopes`); TC-12 não prova a primeira associação | B2 | Correção obrigatória antes do B3, sem reclassificar |
| **E071-06-04** | **P2** | Hash da senha persistido antes do evento direto de auditoria (`ChangeOwnPasswordAsync`, `UpdatePasswordHashAsync`) | B1 | Corrigir se proporcional; senão backlog de segurança, obrigatório antes da produção |

O ChatGPT concordou com os quatro achados. **Autorização** do proprietário (07/12/2026) para **uma única rodada consolidada** de correções, sem B3, sem nova rodada apenas documental, sem rediscutir decisões empresariais.

### D07.1-4 — Limites da autoridade administrativa do Supervisor

**Aprovada expressamente pelo proprietário em 07/12/2026 (Alternativa A); evidência: Prompt 07.** Ninguém concede permissões que não possui. `UserManage` delegado **não** implica concessão automática de `ConversationManage`. Um Supervisor pode ficar impedido de cadastrar ou administrar perfis para os quais não possua as permissões exigidas pelo mecanismo vigente; **essa consequência foi expressamente aceita**. Permissões adicionais dependem de concessão expressa e autoridade suficiente. **Não** criar mecanismo paralelo de delegação administrativa; a separação futura entre autoridade administrativa e operacional depende de necessidade empresarial comprovada e nova aprovação. **`ConversationManage` não é devolvido ao Supervisor.** Esta decisão resolve o "impacto a decidir" do §19.3.


---

## 21. Correção consolidada dos achados da auditoria B1/B2 (Prompt 07, 07/12/2026) — registro para reauditoria

**Situação:** os quatro achados foram **corrigidos pelo implementador e aguardam reauditoria independente**. Nada foi declarado resolvido ou encerrado; BL-38, BL-58 e BL-60 seguem abertos; B3 não foi iniciado; sem stage, commit, push ou publicação. A correção foi feita por subagentes de implementação, com testes e mutações executados em cópia do worktree; o orquestrador **reexecutou** build, Identity, Arquitetura e a integração direcionada no worktree real (ver §21.6).

### 21.1 E071-06-01 (P1) e E071-06-03 (P2) — solução conjunta

- **Reprodução antes da correção:** 14 dos 25 testes novos falharam contra o código original (`No exception was thrown` no contorno; `AccessDenied 'UserManage' é necessária` na administração local).
- **Causa:** `RequireAdministrableAsync` avaliava só o estado **resultante**; quem era restrito a U1 acrescentava o primeiro vínculo a um alvo com a organização inteira (o alvo passava a "caber" na abrangência) e depois o administrava globalmente (o mesmo via `PUT role` com vínculos). `HoldsInAllScopes`/`Covers` exigiam autoridade sobre **todos** os escopos do alvo mesmo em operação que altera uma só organização.
- **Correção** (`UserAdminService.cs`, `UserStructureLinkService.cs`): `RequireAdministrableAsync(..., localOrganizationId)`. **Modo local** exige a permissão na organização, `CoversInOrganization` (permissões efetivas do alvo na organização e as de escopo do tenant) e `HasPreviousReachInOrganizationAsync` (**abrangência anterior**: quem tem a organização inteira não é limitado; alvo sem acesso à organização = primeira concessão legítima; alvo com acesso precisa ter vínculos nela, todos dentro dos do responsável; sem vínculo = organização inteira, recusa ao restrito, DE-E06-015). O resultado continua conferido por `RequireGrantReachAsync` e `RequireWithinOwnStructureAsync`. **Modo global** preserva `HoldsInAllScopes` + `Covers` + `structureReach`.
- **Matriz.** *Local:* `SetRole`, `RevokeRole` (organização), `SetOverride`/`RemoveOverride` (organização), `ResetOverrides` (escopo = organização), `Add`/`Remove` de vínculo. *Global:* dados pessoais, desativar/reativar, redefinição administrativa, token de primeiro acesso, cancelar admissão, readmitir, revogar sessões, ajuste de escopo do tenant, reset de todos os escopos. Um teste arquitetural fixa a classificação (locais com `localOrganizationId:` e sem `structureReach: true`; globais sem `localOrganizationId`).
- **TC-12 corrigido:** novo teste demonstra a **primeira associação** (usuário sem concessão em B, em A e C; o responsável administra A e B, nunca C; sem consumir vaga).
- **Regra registrada:** um administrador restrito a U1 não adiciona nem remove vínculo, nem altera perfil, de quem tem vínculos fora da sua abrangência (ex.: U1 e U2). É mais estrito que a implementação anterior em `AddAsync`/`RemoveAsync` e coerente com C04 e DE-E07-A03 (revisão interna); quem tem a organização inteira faz a operação.
- **Mutações (cópia, restauração por hash):** M1 anterior sempre verdadeiro (10 falhas), M2 resultante sem propostos (6), M3 modo local desligado (15), M4 global sem `HoldsInAllScopes`/`Covers` (6), M5 sem permissões de tenant (3), M6 sem `localOrganizationId` em `RevokeRole` (1), M7 idem em `RemoveAsync` (2), M8 sem `g.OrganizationId is null` (1), M9 recorte do teste arquitetural (1).

### 21.2 E071-06-02 (P1) — chave Embedded

- **Ordem real das travas (inspeção):** canônica pré-existente no `EmbeddedStore`: linha da conexão → chave → vínculo externo → tickets → sessões; `UserAdmissionLock` tomada por `RunExclusiveAsync` e, no `EmbeddedStore`, por `SetIdentityStatusAsync` e `TryProvisionFederatedUserAsync`, **sempre como primeira trava** da transação.
- **Reprodução:** com barreira na linha da conexão e retirada oficial de `EmbedManage` por outro administrador, a chave saía depois (`chaves 1 -> 2`); 6 de 8 testes falharam no código antigo.
- **Correção:** `IEmbeddedStore.TryAddKeyAsync` recebe um delegado `authorize`; `TryAddKeyCoreAsync`: transação → `UserAdmissionLock` do tenant → `authorize` (`RefreshAuthorityAsync` + `EmbedManage`) → `FOR UPDATE` da conexão → chaves/outbox → commit. **Ponto de efetivação** = commit dessa única transação/conexão. Ordem nova: admissão, conexão, chave (sem inversão: teste arquitetural). Cobre criação e rotação (único caminho que cria/rotaciona credencial). A verificação anterior à espera permanece como recusa rápida.
- **Semântica:** revogação confirmada **antes** da admissão efetiva impede emissão e rotação; operação já admitida (que detém a admissão) termina e a revogação espera e vem depois; chaves já emitidas **não** são revogadas automaticamente e sua validade não muda.
- **Evidência (PostgreSQL real):** recusa 403 sem chave nova, validades anteriores iguais, sem segredo no corpo, sem evento de sucesso, 1 `Denied`; controle positivo 201 com evento na outbox; limite de 2 chaves preservado; conexão retida: mesmo backend detém a admissão e espera a conexão, sem deadlock; sondas `pg_locks`/`pg_stat_activity`. **Mutações:** M0 código antigo (6/8 falham), M1 sem releitura (2), M2 sem trava de admissão (6/8).
- **Pendência registrada (P3, confirmada pela revisão interna):** `MapIdentityAsync`, `UpdateConnectionAsync`, `SetConnectionStatusAsync`, `SetIdentityStatusAsync` e `StructureMappingService` checam `EmbedManage` uma vez, sem releitura sob a trava; **não emitem credencial** e não há espera por trava antes da checagem. O mesmo padrão do delegado `authorize` serve; não corrigido nesta rodada.

### 21.3 E071-06-04 (P2) — auditoria da troca da própria senha

**Corrigido** (proporcional): `IAuthenticationStore.ReplaceCredentialAsync` grava, **numa transação local** (sem `UserAdmissionLock` no autoatendimento; reaproveita a transação ambiente se sob a trava): consumo condicional do token (resgate), hash, revogação de sessões (exceto a atual na troca), revogação de tokens, zerar bloqueios e evento(s) na outbox. Falha → rollback e nenhum evento. `ChangeOwnPasswordAsync` e o ramo ativo de `RedeemResetAsync` a usam; no primeiro acesso tudo ocorre dentro da transação da trava (a perda da corrida desfaz inclusive o consumo do token). `UsedAt` segue sendo evidência do resgate; a entrega do evento é garantida pela linha da outbox na mesma transação. Sem senha, hash ou token na outbox.

**Achados da revisão interna corrigidos:** (A1) risco de deadlock — a troca travava sessões antes da linha do usuário e `Deactivate` fazia o inverso; agora `ReplaceCredentialAsync` toma, antes de qualquer escrita, a linha do usuário (`FOR NO KEY UPDATE`), as sessões e os tokens ativos, na ordem canônica **usuário → sessões → tokens**; teste determinístico com 3 sessões e desativação concorrente (sem 40P01/5xx); mutação MA1 reprova. (A2) regressão de timing — o hash (PBKDF2) era calculado antes do consumo do token; agora é calculado **depois** do consumo (`NewHash` é `Func<string>`); token errado, usuário inexistente ou inativo nunca calculam o hash; teste por contagem e por tempo; mutação MA2 reprova. A correção do A1/A2 **não** foi submetida a nova revisão independente.

### 21.4 Revisão técnica interna (efetivamente realizada por dois subagentes de leitura, que não substituem a reauditoria do Codex)

- **Revisor 1 (autorização de usuários):** inspecionou `UserAdminService` inteiro, `UserStructureLinkService`, `AdmissionExtras`, `RolePermissions`, `PasswordService` (emissão/revogação), endpoints e os testes B2 de abrangência. **0 P1, 0 P2**; tentou contornar o E071-06-01 sem sucesso. Três P3 de teste (sem negativo de `RemoveAsync`; causa da recusa não isolada no caso de tenant; varredura textual sujeita a falso negativo), **todos corrigidos**. Limitações: não executou integração nem arquitetura; não leu linha a linha `FundacaoDeSegurancaB1Tests` e `AdmissaoComVinculosTests`.
- **Revisor 2 (credenciais, concorrência e auditoria):** inspecionou `IntegrationAdminService`, `EmbeddedStore` inteiro, `AuthenticationStore`, `PasswordService`, `UserAdminStore`, outbox e os testes críticos. **E071-06-02: sem achado** (sem inversão nem ciclo). **E071-06-04: 2 P2** (A1, A2), **corrigidos**; P3: lacunas de teste (perda da corrida do primeiro acesso, `AddKey` negado por usuário inativo — corrigidas; "usuário ausente" não testado por FKs), barreiras que contam esperas globais de advisory no banco de teste (falso positivo possível se outra suíte rodar em paralelo), e a pendência P3 do Embedded acima. Limitação: apenas leitura, **sem executar build nem testes**.

### 21.5 Ressalvas dos testes anteriores

- **`SenderIaDesativadaDuranteOEnvioTests`:** as 2 falhas (espera de 30 s por `Failed`) aparecem nos logs do HEAD limpo e em execuções posteriores; sustenta "não é regressão do B1/B2", **não sustenta a causa**. Mantida como preexistente reportada.
- **`EnvioDeMidiaTests` (CPU):** nenhum registro de CPU nos logs; uma execução isolada passou 11/11 (1 min 22). **Não** se afirma que a anomalia foi resolvida nem que existiu; segue sem causa.
- **Worker/BL-63:** o Worker compilado inicia como processo e processa/recupera em ambiente descartável (`RecuperacaoDoAmbienteTests` 4/4 isolados); uma falha de temporização na rodada grande passou isolada. **Não prova** o processamento do ambiente de demonstração (exige o comando `status` lá, que não foi tocado): **BL-63 permanece aberto**.
- **TC-04c:** sem mutação própria, conforme a auditoria.

### 21.6 Testes

- **Subagentes (cópia, executados):** build `--no-incremental` 0/0; Identity 402; Arquitetura 105; integração direcionada A: 96 (B2, Abrangência, B2Api, Ratificações) e 221 na regressão anterior; B: 440/440 (Embedded, B1 sem Worker-processo, SenhaESessoes, Authorization, Credencial atômica).
- **Orquestrador (worktree real, 07/12/2026):** build `--no-incremental` 0 avisos/0 erros; Identity.Tests 402/402; ArchitectureTests 105/105; integração direcionada (B2/Abrangência/B2Api, ChaveEmbedded, CredencialAtomica, Ratificações, SenhaESessoes, FundacaoB1 sem Worker-processo, IsolamentoPorVinculo, Authorization) **185/185**. **Não reexecutadas:** as mutações, o teste do Worker como processo, a suíte completa (reservada à versão estabilizada após o B3).
- **Sem migration, sem NuGet novo, sem dependência nova entre módulos, sem trava nova, sem alteração de banco existente.**

### 21.7 Riscos remanescentes

Correção A1/A2 sem segunda revisão independente; pendência P3 de escritas administrativas do Embedded sem releitura sob a trava; barreiras de teste sensíveis a execução paralela no mesmo `iabimeta_test`; caso "inteira" da remoção de vínculo não aplicável (sem vínculo para remover); BL-63 aberto; eventos do Identity dependem do Worker; B3, BL-61 e a reauditoria do Codex pendentes.


---

## 22. Reauditoria (Prompt 08) e segunda rodada de correções (Prompt 09, 07/12/2026) — registro para reauditoria

**Fonte.** O relatório integral da reauditoria do Prompt 08 **não está disponível localmente nesta sessão**; os achados vêm do texto do Prompt 09 (classificação e localizações do Codex preservadas). **Resultado:** P0 = 0, **P1 = 3**, **P2 = 1**, **P3 = 1**; B1 **DESFAVORÁVEL**, B2 **DESFAVORÁVEL**, aptidão para o B3 **DESFAVORÁVEL**. **Situação dos achados anteriores:** **E071-06-02 resolvido**; **E071-06-04 resolvido**; E071-06-01 e E071-06-03 **parcialmente resolvidos** (completados pelos E071-08-02 e E071-08-03 abaixo). O ChatGPT concordou com os cinco novos achados. **Autorização** do proprietário (07/12/2026): correção obrigatória dos três P1, correção proporcional do P2, fortalecimento das barreiras (P3), revisão sistemática das três famílias, revisão interna e conferência das correções dela decorrentes. **B3 não autorizado.**

| Achado | Sev. | Tema | Família | Situação após esta rodada |
|---|---|---|---|---|
| **E071-08-01** | **P1** | Escritas administrativas Embedded (`MapIdentityAsync`, `UpdateConnectionAsync`, `SetConnectionStatusAsync`, `SetIdentityStatusAsync`) com `EmbedManage` já revogado | A | Corrigido pelo implementador — aguarda reauditoria |
| **E071-08-02** | **P1** | Remover restrição organizacional (ou revogar perfil que apaga ajustes) restaura permissão de tenant que o responsável não possui | B | Corrigido pelo implementador — aguarda reauditoria |
| **E071-08-03** | **P1** | Validação de senha obsoleta (troca da própria senha, login, rehash) sobrescreve credencial redefinida ou cria sessão | C | Corrigido pelo implementador — aguarda reauditoria |
| **E071-08-04** | **P2** | Mapeamentos estruturais (`CreateAsync`, `ChangeCodeAsync`, `SetActiveAsync`) com autoridade antiga | A | Corrigido pelo implementador (severidade P2 preservada) — aguarda reauditoria |
| **E071-08-05** | **P3** | Barreiras de concorrência dos testes contavam esperas de outras conexões | todas | Corrigido nos testes críticos — aguarda reauditoria |

Abordagem: três famílias (autoridade administrativa concorrente; permissões efetivas e efeitos indiretos; consistência de credenciais e sessões), cada uma com inventário, reprodução, correção reaproveitável, testes, revisão e documentação. Inventários completos em `C:\Projetos\ferramentas\evidencias\etapa07-1-prompt09\familia{A,B,C}-inventario.md`.

### 22.1 Família A — E071-08-01 (P1) e E071-08-04 (P2)

- **Reprodução:** 39 dos 40 testes novos falharam no código anterior (12 das 13 operações concluíam a alteração depois da retirada oficial de `EmbedManage`; `ReativarIdentidade` já tomava a admissão, mas sem reler a autoridade).
- **Causa:** a permissão era verificada uma vez no contexto inicial; depois a operação esperava travas e gravava sem reler a autoridade.
- **Correção:** o padrão aprovado na emissão de chave (E071-06-02) foi estendido a **todas** as escritas administrativas Embedded e aos três métodos de mapeamento: transação → `UserAdmissionLock` → delegado `authorize` (`RefreshAuthorityAsync` + `EmbedManage`) → recurso → commit. `MapIdentityAsync` também **relê a elegibilidade do alvo** sob a trava (somente leitura). O mapeamento estrutural usa só a admissão do próprio Identity, **sem trava nova entre Identity e Tenancy**.
- **Matriz das operações Embedded** (rota → método do store; todas protegidas): `POST /embedded/connections` (`AddConnectionAsync`), `PUT /{id}` (`SaveChangesAsync`), `disable`/`enable` (`SaveConnectionStatusAsync`), `keys` e `keys/rotate` (`TryAddKeyAsync`, já corrigida), `keys/{id}/revoke` (`RevokeKeyAsync`), `PUT identities` (`TryAddIdentityAsync`), `identities/{id}/disable|enable` (`SetIdentityStatusAsync`, admissão agora sempre primeira trava), `sessions/revoke` (`RevokeEmbeddedSessionsAsAdminAsync`), `structure-mappings` (`GravarAsync`). Fora do escopo por construção: `/embed/v1/*` (autenticados por chave HMAC ou ticket, não por usuário), incluindo a revogação de sessões assinada pelo ERP, que mantém a porta antiga; e a limpeza física pós-commit.
- **Ordem das travas e efetivação:** admissão do tenant → recurso (conexão, chave, vínculo). Ponto de efetivação = commit da transação única aberta pelo store (`BeginAsync` com `lock_timeout`; estouro vira 503). JIT e emissão já tomavam a admissão primeiro; nenhum caminho toma recurso antes dela (teste arquitetural com controle positivo).
- **Semântica:** retirada confirmada **antes** da admissão efetiva recusa a operação (403); operação já admitida conclui e a retirada espera e vem depois. Chaves e identidades anteriores, validade das chaves e marcas de revogação preservadas.
- **Testes:** 40 novos (13 operações × recusa, controle positivo e serialização) + 8 de retirada por remoção da concessão ou desativação do usuário + 2 de releitura da elegibilidade; barreira por PID; mutações por família, antes da admissão, depois do recurso, sem releitura do alvo e "contexto desatualizado".
- **Pendências registradas (P3), sem correção:** a auditoria de sucesso dos mapeamentos ainda é **direta, pós-commit** (não vai pela outbox); janelas residuais cross-módulo e pré-existentes (alvo do Tenancy e situação da conexão lidos antes da transação, sem trava — corrigir exigiria trava no Tenancy, vedada sem avaliação); a negação de autoridade chama o Audit enquanto a trava de admissão está aberta (curto, só no caminho de negação).

### 22.2 Família B — E071-08-02 (P1)

- **Reprodução:** com os serviços oficiais, alvo com `Deny` organizacional de `ConversationManage` e concessão de tenant posterior (o cálculo oficial descarta a concessão de tenant inteira): 10 de 27 testes falharam (os 5 caminhos — remover a restrição, revogar o perfil, trocar `Deny` por `Grant`, restaurar escopo, restaurar todos — não eram recusados).
- **Causa:** `EffectivePermissions.Compute` descarta a concessão de tenant quando qualquer organização restringe a permissão; remover essa restrição faz a permissão reaparecer no tenant, que cobre inclusive organizações futuras. As conferências antigas olhavam tipo e rota, não o efeito por escopo.
- **Correção:** `EffectivePermissions.Gained(anterior, resultante)` sobre o `Compute` **oficial** (sem segundo interpretador) e `RequireResultantAuthorityAsync` (único ponto) em `UserAdminService`: roda depois das escritas, **dentro da trava e da transação**, grava o pendente (`SaveChanges`), relê o alvo (`GetDetailAsync`, sem rastreamento) e exige do responsável, com a autoridade relida sob a trava, cobertura de **toda permissão ganha**, tenant incluído. Cobertura: organização coberta por tenant da mesma permissão; tenant só por tenant; a soma das organizações existentes **não** cobre o tenant. Aplicada em `AdmitAsync`, `CreateWithPasswordAsync`, `SetRoleAsync`, `RevokeRoleAsync`, `SetOverrideAsync`, `RemoveOverrideAsync` e `ResetOverridesAsync`. A recusa é auditada (`Denied` direto) e desfaz a transação.
- **Verificação do DbContext:** antes da correção não existia cálculo do estado resultante. O estado enxergado inclui as alterações pendentes porque a conferência as descarrega antes de reler; a ausência do flush reprova testes.
- **Matriz local × global pelo efeito:** alteração local sem efeito externo (perda, troca de perfil, vínculos) = autoridade local; primeira concessão (ganho só em organização) = cobertura da organização; restrição legítima (só perde) = permitida; **restauração de permissão de tenant** = cobertura de **tenant**. Com outra restrição de organização ainda presente a primeira remoção é local; com restrição de tenant combinada a remoção da organização é permitida.
- **Testes:** 28 (os cinco caminhos recusados com fotografia SQL igual, sem evento de sucesso, com `Denied` auditado; controles positivos com administrador do tenant e com responsável que possui a permissão global; várias restrições, tenant e organização combinadas, concessão explícita, administração local legítima preservando B, organização futura, sequências, primeira associação sem consumir vaga, último administrador, autopromoção, concorrência) + 5 unitários de `Gained` + testes de `Admit`/`CreateWithPassword`/Grant de tenant por responsável local. Mutações: sem a conferência (10 falhas), sem os ajustes (6), sem o flush (2–3), cobertura de tenant por "tem em alguma organização" (10), sem `Denied` (7), sem conferência no `Admit`/`Create` (2).
- **Preservado:** E071-06-01 e E071-06-03 (administração local legítima), D07.1-4, prevalência de `Deny`, vagas, último administrador, `AuditRead` só no tenant.

### 22.3 Família C — E071-08-03 (P1)

- **Reprodução:** 9 de 12 testes novos falharam no código anterior (troca sobrescrevia a credencial redefinida; o login devolvia token `ibs_` baseado na senha antiga; o rehash pisava no hash substituído; o resgate de usuário ativo trocava a senha de quem fora desativado depois da leitura).
- **Causa:** a senha era validada antes da trava e a persistência não conferia se a credencial validada continuava vigente.
- **Correção (sem coluna e sem migration; sem `UserAdmissionLock` no login/troca):** a validação fica **vinculada** à efetivação por comparação condicional do hash validado, sob a trava de linha do usuário. `AddSessionAsync` lê `password_hash` sob `FOR SHARE` e só grava a sessão se o hash corresponde (**hash esperado obrigatório**, sem valor padrão); `ReplaceCredentialAsync` confere hash, situação e sessão mantida sob as travas na ordem **usuário → sessões → tokens** (sem reintroduzir o deadlock) antes de consumir o token; `UpdatePasswordHashAsync` é `UPDATE ... WHERE password_hash = esperado`. Login e troca revalidam no máximo 3 vezes, com o PBKDF2 **fora** da seção crítica; a revalidação reprovada equivale a chegar depois da redefinição. `CredentialChange.ToString` não expõe hash. Negações `Denied` no login (usuário não ativo; contenção esgotada, sem contar falha de senha) e na troca (contenção esgotada).
- **Mudança de comportamento:** uma troca cuja sessão foi revogada concorrentemente responde `AuthenticationRequired` (401), equivalente a chegar depois da revogação.
- **Matriz de credenciais e sessões** (depois): login — hash esperado no `FOR SHARE`; troca — hash, situação e sessão mantida sob `FOR NO KEY UPDATE`; rehash — `UPDATE` condicional, sem repetição; resgate ativo e primeiro acesso — consumo condicional do token mais situação esperada; redefinição administrativa — revoga sessões e tokens (sessões novas, criadas com a credencial vigente, permanecem). Sessões federadas **não** passam por `AddSessionAsync` e não passam a depender de senha.
- **Testes:** 12 de credencial obsoleta (troca × redefinição, troca × troca, login × redefinição com uso efetivo do token, rehash × redefinição, ordem inversa com barreira por PID, resgate × desativação, dois resgates simultâneos), esgotamento das 3 revalidações com contagem de falha de login, situação isolada na troca, federado sem sessão por senha; mutações por caminho.
- **Limite pré-existente registrado (baixo):** a troca concorrente do **e-mail de login** não é coberta pela comparação do hash. O PBKDF2 do resgate continua dentro da seção crítica (já era assim; exige token válido).

### 22.4 E071-08-05 — barreiras de concorrência

`BarreirasDeConcorrencia.cs` (espera identificada por PID do backend bloqueado por `pg_blocking_pids`) e `BarreiraDaAdmissaoPorPid.cs` (PID do dono da trava de admissão achado em `pg_locks` pela chave da trava). Migrados: `ChaveEmbeddedAutoridadeNaAdmissao`, `CredencialAtomicaComAuditoriaDuravel`, `AdministracaoDescentralizadaB2*`, `FundacaoDeSegurancaB1Tests` e `RatificacoesDaEtapa06ApiTests`. O predicado antigo permanece em um único teste de contraste que **demonstra** que uma espera de outra conexão não satisfaz a barreira nova. **Condição de execução:** o banco de teste deve estar exclusivo (documentado no helper). Os testes de outros módulos que usem contagem global não foram varridos.

### 22.5 Revisão técnica interna (três revisores de leitura, que **não substituem** a reauditoria do Codex)

- **Revisor A (autoridade administrativa concorrente; Embedded e mapeamentos):** inventário completo das rotas de escrita, ordem de travas, delegado `authorize` na mesma transação, fronteira Identity/Tenancy. **0 P1, 0 P2**; P3: `MapIdentity` sem releitura do alvo (corrigido), auditoria de sucesso dos mapeamentos direta (registrada), janelas cross-módulo (registradas), mutação de "contexto desatualizado" e testes de retirada por remoção da concessão e desativação (feitos).
- **Revisor B (permissões efetivas):** todos os caminhos de mutação, `Gained`, flush, `ConcederDiretoAsync` (não mascara caminho real). **0 P1, 0 P2**; P3: `Denied` sem asserção (corrigido), barreira global ainda em uso (migrada), teste do flush do `Reassign` (feito), testes de `Admit`/`CreateWithPassword`/Grant de tenant (feitos), teste arquitetural por texto (endurecido).
- **Revisor C (credenciais e sessões):** validação ligada à efetivação, ordem de travas, laço de revalidação, vazamento, atomicidade. **0 P1, 0 P2**; P3: e-mail concorrente (registrado), PBKDF2 dentro da seção crítica no resgate (registrado), ausência de `Denied` em esgotamento/`UserNotActive` (feito), ordem inversa com PID, esgotamento e situação isolada na troca (feitos); nits: hash esperado obrigatório (feito) e `ToString` do `CredentialChange` (feito).
- **Limitações das revisões:** análise estática, sem build nem testes; leitura parcial de alguns arquivos de teste (declarada por cada revisor); não leram `PlatformOperatorService` a fundo.
- **Conferência direcionada (leitura) das alterações de produção posteriores à revisão** (hash esperado obrigatório, `ToString`, `Denied` novos, `MapIdentity` com releitura): **0 P1, 0 P2**; P3/nits: o login responde 500 em vez de 401 se a auditoria `Denied` falhar num ramo de corrida; a correção do `MapIdentity` pressupõe que toda alteração de usuário tome a admissão (confirmada por testes arquiteturais não lidos pelo revisor); a barreira por PID depende do texto da consulta. Limitação: não executou build nem testes e não pôde provar por diff a ausência de mudança em `UserAdminService` depois da revisão (apenas conferiu o hash `d4c0db98…`).

### 22.6 Testes (separação por executor)

- **Orquestrador, no worktree real, 07/12/2026 (executado diretamente):** `dotnet build backend/IaBimeta.slnx --no-incremental`: 0 avisos, 0 erros; `Identity.Tests` 418/418; `ArchitectureTests` 109/109 (layout normal); integração direcionada **750/750** (Embedded inteiro, EstruturaCorrecoes e EstruturaEmpresarial, `AdministracaoDescentralizadaB2*`, Credencial*, Barreiras, SenhaESessoes, Ratificações, CorrecoesFinais, Authorization, UserAdmission, IdentityIsolation, UsuariosApi, SupervisaoDeFilas, FundacaoB1 sem o Worker como processo, LoginThrottle, AtomicidadeDaAuditoria, IsolamentoPorVinculo), log em `evidencias\etapa07-1-prompt09\orquestrador-integracao-final2.log`. Numa rodada anterior (antes dos ajustes de teste) houve 2 falhas: o teste do Worker como processo (caminho, pasta de saída externa) e `EmbeddedHardeningApiTests.O_exchange_recusa_corpo_acima_do_teto` (reset de conexão, intermitente: aprovou 3 de 3 isolado e na rodada final).
- **Subagentes (relatados):** builds 0/0 nas cópias; mutações com restauração por hash: família A (mA..mH e as de revisão), família B (M0..M3 e R1..R3), família C (M1..M6 e as de revisão). Logs e hashes em `evidencias\etapa07-1-prompt09\`.
- **Ajuste de teste legado (orquestrador):** `EstruturaCorrecoesApiTests` (2 testes) fazia o administrador **restrito** acrescentar o primeiro vínculo a um alvo sem vínculos (organização inteira) — exatamente o contorno do E071-06-01; o setup passou a ser feito pelo administrador da organização inteira, sem alterar nenhuma asserção de segurança.
- **Não executados:** o teste do Worker como processo (**BL-63 aberto**), a suíte completa (reservada à versão estabilizada após o B3), o frontend. **Sem migration, sem NuGet novo, sem dependência nova entre módulos, sem trava nova de tenant, sem alteração de banco existente.**

### 22.7 Ressalvas operacionais preservadas

`SenderIaDesativadaDuranteOEnvioTests`: timeouts reportados em registros, procedência de checkout limpo **não comprovada integralmente**; causa não resolvida. `EnvioDeMidiaTests` (CPU): sem registro de CPU, execução posterior aprovada **não** resolve a anomalia. **BL-63 permanece aberto** (o Worker compilado inicia e recupera em ambiente descartável, mas isso não prova o processamento do ambiente de demonstração). Nenhuma dessas pendências é impeditiva do B3 por si só.

### 22.8 Riscos e pendências remanescentes

Auditoria de sucesso dos mapeamentos estruturais direta pós-commit; janelas cross-módulo no mapeamento (Tenancy e conexão); troca concorrente do e-mail de login fora da comparação do hash; PBKDF2 do resgate na seção crítica; barreiras que ainda usem contagem global fora dos arquivos migrados; testes de concorrência sensíveis a execução paralela no mesmo banco; B3, BL-61 e a reauditoria do Codex pendentes. **Nenhum P0 ou P1 conhecido ficou sem tratamento**, o que **não** significa ausência de riscos.


---

## 23. Terceira auditoria (Prompt 10) e correção pontual do E071-10-01 (Prompt 11, 08/12/2026) — registro para reauditoria

**Fonte.** O relatório integral da auditoria do Prompt 10 **não está disponível localmente nesta sessão**; os fatos vêm do texto do Prompt 11. **Resultado:** P0 = 0; **P1 residual = 1 (E071-10-01)**; os cinco achados do Prompt 08 (**E071-08-01 a E071-08-05**) **resolvidos**; **E071-06-02, E071-06-03 e E071-06-04 resolvidos**; **E071-06-01 parcialmente resolvido** (a parte restante é o E071-10-01). Pareceres de B1, B2 e aptidão para o B3 **desfavoráveis exclusivamente pelo E071-10-01**. O ChatGPT concordou e o proprietário autorizou em **08/12/2026**: correção pontual, verificação dos demais consumidores do mecanismo, reprodução e testes direcionados, revisão interna específica e atualização documental. **B3 não autorizado.**

### 23.1 E071-10-01 (P1) — alcance estrutural global incompleto

- **Causa confirmada (por leitura e por execução):** `HasStructureReachAsync` (`UserAdminService.cs`) percorria só as concessões do alvo com `OrganizationId` não nulo. Uma concessão de **tenant** alcança todas as organizações, mas elas não entravam na comparação estrutural; um administrador restrito por vínculo à unidade U1 da organização B era tratado como autorizado numa operação **global** sobre alvo cuja abrangência excedia a dele (viola DE-E07-A03, DE-E06-017).
- **Reprodução antes da correção (serviços oficiais, PostgreSQL real):** com os 18 testes novos, **10 falharam** (`No exception was thrown`: a operação era permitida) e 8 passaram (controles). Falharam as seis operações globais (atualizar dados, desativar, reativar, redefinir senha, revogar sessões, ajuste de tenant), o alvo com vínculos próprios em B, a concessão redundante sem vínculo, o setor/unidade e as múltiplas organizações. Log: `evidencias\etapa07-1-prompt11\fase2-reproducao-falhando.log`.
- **Solução (um único lugar, sem trava, sem migration, sem segundo interpretador):** `HasStructureReachAsync` calcula as organizações alcançadas como a **união, sem duplicar**, de (a) as organizações das concessões organizacionais do alvo e (b) **se o alvo tem alguma concessão de tenant**, as organizações em que o **responsável** tem vínculos restritivos (`contexto.Principal.StructureLinks`, já relido da persistência por `RefreshAuthorityAsync`). Em cada organização vale a regra anterior: responsável com a organização inteira → alcança; senão o alvo precisa ter vínculos ali e todos dentro dos do responsável (sem vínculo = organização inteira, que um restrito não alcança). **Por que a correção mínima sugerida pelo Codex bastava:** se o responsável tem a organização inteira ela não precisa entrar no conjunto; um responsável sem concessão de tenant já falha em `HoldsInAllScopes` para alvo de tenant; organização futura em que o responsável é restrito entra automaticamente; os vínculos próprios do alvo (que limitam o alcance dele) são os reais; a concessão organizacional redundante não altera a decisão.
- **Ajuste complementar no mecanismo comum:** o parâmetro `structureReach` foi **removido** de `RequireAdministrableAsync`; **toda operação global aplica o alcance estrutural**, em vez de depender de cada chamador pedir. Isso fechou uma lacuna do mesmo tipo achada no inventário: `SetOverrideAsync`, `RemoveOverrideAsync` e `ResetOverridesAsync` quando o escopo é o **tenant** ou "todos os escopos" chamavam o helper global sem o alcance. **Mudança de comportamento (decisão consciente, coerente com DE-E07-A03):** um administrador de tenant restrito por vínculos deixa de ajustar permissões de tenant de quem tem organização inteira ou unidades fora da sua abrangência. O alvo com concessão de tenant totalmente suprimida por ajustes ainda conta como alcançando todas as organizações (erra para o lado de negar).

### 23.2 Consumidores do mecanismo (inventário em `evidencias\etapa07-1-prompt11\inventario-consumidores.md`)

| Consumidor | Cenário se aplica? | Proteção após a correção | Teste |
|---|---|---|---|
| Atualizar dados, desativar, reativar (`UpdateProfileAsync`, `DeactivateAsync`, `ReactivateAsync`) | sim | helper global com alcance (conjunto completo) | Theory dedicada |
| Redefinição administrativa (`PasswordService.IssueResetAsync`) | sim | idem | Theory + 4 testes (recusa, sem token retornado, sem credencial de redefinição persistida, sem evento de sucesso, `Denied` auditado) |
| Revogação global de sessões (`RevokeUserSessionsAsync`) | sim | idem | Theory dedicada |
| Ajuste de escopo de tenant (`SetOverride`/`RemoveOverride`/`ResetOverrides`) | sim (lacuna do mesmo tipo) | alcance sempre aplicado | Theory "ajuste-de-tenant" (Set) + Theory de Remove e Reset |
| Readmitir, primeiro acesso, cancelar token, cancelar admissão | sim | idem | cobertura compartilhada do helper (sem teste dedicado: a admissão cria concessão organizacional) |
| Operações locais (perfil, ajustes e vínculos de **uma** organização) | não (regra própria, E071-06-01/03) | inalteradas | suíte existente |
| `UserStructureLinkService` (~l.83) | sem lacuna própria (modo local + `HasPreviousReachInOrganizationAsync`, que já considera tenant) | — | — |
| `PasswordService` (~l.204) e `IdentityEndpoints` (~l.93) | só dependem do helper | — | — |
| `PlatformOperatorService` | helper privado próprio, fora do escopo | — | — |

### 23.3 Testes

- **Novos (`AdministracaoDescentralizadaB2AlcanceDeTenantTests.cs`, parte da classe parcial `AdministracaoDescentralizadaB2Tests`; filtro `E071_10_01`): 20 casos**, PostgreSQL real, serviços oficiais: recusa para alvo só de tenant (responsável restrito a U1 de B) nas seis operações com fotografia SQL idêntica, sessões vivas, nenhum token de redefinição novo, sem evento de sucesso e `Denied` auditado; alvo com vínculos próprios em B (recusa se algum vínculo está fora; permitido se todos dentro, com token e `Success`); setor e unidade; várias organizações; concessão organizacional redundante (mesma decisão com e sem); controles positivos (administrador de tenant sem restrição faz as operações; administração **local** do restrito em B preservada); Remove e Reset de ajuste de tenant (recusa com fotografia igual e `Denied`; controle positivo).
- **Teste arquitetural ajustado:** deixou de procurar `structureReach: true` nos chamadores; agora exige que a operação global chame o helper sem `localOrganizationId`, que o helper aplique `HasStructureReachAsync` incondicionalmente e que o parâmetro não exista.
- **Mutações (cópia, restauração por hash):** sem a inclusão das organizações do responsável → 10 dos 18 originais falham (os mesmos 10 do estado anterior); sem o alcance estrutural → 11 falham; `RemoveOverride` e `Reset` revertidos ao escopo local (equivalente: `Guid.Empty`) → o caso correspondente falha. Hash do `UserAdminService.cs` definitivo `50ac4ba0665a784e…` restaurado e conferido; hashes em `evidencias\etapa07-1-prompt11\mutacoes-hashes.txt`.
- **Executado diretamente pelo orquestrador (worktree real, 08/12/2026):** manifesto de entrada conferido (1668 arquivos, correspondência integral); `dotnet build backend/IaBimeta.slnx --no-incremental`: 0 avisos, 0 erros; `Identity.Tests` 418/418; `ArchitectureTests` 109/109; integração direcionada (B2*, Ratificações, CorrecoesFinais, UsuariosApi, SenhaESessoes, Authorization, UserAdmission, IsolamentoPorVinculo, EstruturaCorrecoes, Credencial*, FundacaoB1 sem o Worker como processo, Embedded inteiro, SupervisaoDeFilas): **718 aprovados e 1 falha**, a intermitente `EmbeddedHardeningApiTests.O_exchange_recusa_corpo_acima_do_teto` (reset de conexão; falhou em 2 das 3 rodadas grandes de integração do dia 07–08/12 e aprovou 3 de 3 com a classe inteira isolada, 58 testes; sem relação com autoridade administrativa — registrada como intermitente, não resolvida); `E071_10_01`: **20/20**. **Relatados pelos subagentes:** a reprodução, as mutações e a regressão direcionada (285 e 163 aprovados). **Não executados:** a suíte completa e as 1277 da rodada anterior (por pedido), o teste do Worker como processo (BL-63 aberto), o frontend. **Sem migration, sem NuGet novo, sem dependência nova entre módulos, sem trava nova, sem alteração de banco existente.**

### 23.4 Revisão técnica interna específica (leitura, por subagente que **não** implementou; **não** é auditoria independente)

Escopo: `diff` contra o backup anterior de `UserAdminService.cs`, `PasswordService.cs` e do teste arquitetural; trechos de `RequireAdministrableAsync`, `HasStructureReachAsync`, `HasPreviousReachInOrganizationAsync`, `CoversInOrganization`, `HoldsInAllScopes`, `LoadVisibleAsync`, `AccessPolicy`/`RequestContext`; o arquivo de testes novo inteiro; o inventário e os logs. **0 P1, 0 P2.** Achados: **P3-1** (conservadorismo de Remove/Reset de ajuste de tenant sobre quem tem organização inteira — decisão consciente, registrada acima); **P3-2** (só `SetOverride` tinha teste comportamental de escopo de tenant — **corrigido** com Remove e Reset + mutação); nit: asserção textual do teste arquitetural aceita comentário ou chamada morta num ponto anterior à rodada (não regressão). **Limitações:** análise estática, sem build nem testes; a reprodução e as mutações vêm dos logs do implementador. O P3-2 corrigido é só teste (produção inalterada, hash conferido).

### 23.5 Situação do E071-10-01 e do backlog

**E071-10-01: CORRIGIDO PELO IMPLEMENTADOR — AGUARDA REAUDITORIA** (nenhuma resolução independente declarada). BL-38, BL-58, BL-60, BL-61 e BL-63 **não encerrados**; ressalvas não impeditivas preservadas e **não tratadas** nesta rodada (e-mail de login concorrente, auditoria direta dos mapeamentos, PBKDF2 no resgate, barreiras globais em outros módulos, `Denied` com falha de auditoria produzindo 500, janelas Identity×Tenancy, Sender, mídia, BL-63). **Riscos:** regra mais estrita para ajustes de tenant por administrador restrito; cobertura só compartilhada para readmitir, primeiro acesso, cancelar token e cancelar admissão; teste intermitente do Embedded; B3, BL-61 e a reauditoria do Codex pendentes. **Nenhum P0/P1 conhecido ficou sem tratamento**, o que **não** significa ausência de riscos.


---

## 24. Quarta auditoria (Prompt 12) e correção do E071-12-01 (Prompt 13, 08/12/2026) — registro para reauditoria

**Fonte.** O relatório integral da auditoria do Prompt 12 **não está disponível localmente nesta sessão**; os fatos vêm do texto do Prompt 13. **Pareceres:** B1 **favorável com ressalvas não impeditivas**; B2 **desfavorável**; aptidão para o B3 **desfavorável**. **Achados:** E071-06-02, 03 e 04, **E071-08-01 a 05** e **E071-10-01 resolvidos pelo Codex**; E071-06-01 parcialmente resolvido; **novo P1 E071-12-01**. O ChatGPT concordou; o proprietário autorizou em **08/12/2026** a correção, a verificação dos sete consumidores, a validação conjunta de permissões e abrangência, os testes, a revisão interna e a atualização documental. **B3 não autorizado.** O Codex não atribuiu o achado à implementação do Prompt 11: é lacuna residual do mecanismo de avaliação do estado resultante.

### 24.1 E071-12-01 (P1) — ganhos de permissão sem comparação da abrangência estrutural

- **Causa (por leitura e por execução):** `RequireResultantAuthorityAsync` verificava cada ganho (`EffectivePermissions.Gained`) apenas com `contexto.IsAllowed(permissão, organização)` — **posse nominal** —, sem comparar a **abrangência estrutural** do responsável com o alcance do ganho. Uma remoção de ajuste aparentemente local podia restaurar uma permissão de tenant suprimida por um `Deny` organizacional; o responsável tinha a permissão nominalmente no tenant, mas estava restrito a uma unidade de outra organização.
- **Cenário reproduzido (serviços oficiais, PostgreSQL real):** R com `ConversationManage` no tenant, organização A inteira e restrito à unidade U1 da organização B; T com concessão de tenant e concessão em A, sem restrição em B, com `Deny` de `ConversationManage` em A suprimindo a de tenant; R remove o `Deny`. **Antes da correção: dos 13 testes selecionados por `E071_12_01`, 5 falharam** (`No exception was thrown`): remover o `Deny`, revogar o perfil que remove ajustes, trocar `Deny` por `Grant`, restaurar o escopo e o caso do alvo com vínculo em B fora da abrangência. `restaurar-todos` já era recusado por ser operação global (E071-10-01) e funciona como controle de regressão. Log: `evidencias\etapa07-1-prompt13\reproducao-falhando.log`.
- **Correção (um ponto, `UserAdminService.cs`; sem trava, sem migration, sem segundo interpretador):** em `RequireResultantAuthorityAsync`, depois do flush, da releitura do estado resultante e da posse nominal, **se há ganho** exige-se também o **alcance estrutural sobre o estado resultante do alvo**: ganho de **tenant** → `HasStructureReachAsync` (regra do E071-10-01: organizações das concessões do alvo ∪ organizações com restrição do responsável); ganho **só de organização** → `HasStructureReachInAsync` nas organizações afetadas. `HasStructureReachAsync` foi dividido em `HasStructureReachInAsync(contexto, alvo, organizacoes)`, reaproveitado sem regra nova. A recusa mantém o `Denied` direto pelo mecanismo existente e a exceção dentro da transação (**rollback integral**).
- **Por que basta:** o ganho de organização O só nasce em O, e a regra por O equivale à de `RequireGrantReachAsync`/`HasPreviousReachInOrganizationAsync` sobre o resultado, sem endurecer; o ganho de tenant é o único caso novo e recebe a regra de qualquer operação global; sem ganho nada muda (as verificações anteriores permanecem; não se substituiu a avaliação anterior pela resultante nem permissões por estrutura).

### 24.2 Matriz de garantias

| Efeito da operação | Garantia aplicada |
|---|---|
| Ganho organizacional direto ou indireto | posse nominal + alcance estrutural nas organizações afetadas |
| Ganho de tenant direto ou indireto | posse nominal de tenant + alcance estrutural completo (organizações do alvo ∪ organizações restritas do responsável) |
| Remoção de restrição | `Gained` avalia o acesso efetivamente restaurado |
| Substituição de perfil | ganhos avaliados; demais efeitos pelas verificações anteriores |
| Revogação de perfil com limpeza de ajustes | efeito indireto capturado por `Gained` |
| Operação exclusivamente local sem ganho | administração local preservada (E071-06-03) |
| Operação sem ganho | verificações anteriores e resultantes preservadas |

### 24.3 Os sete consumidores (inventário em `evidencias\etapa07-1-prompt13\inventario-consumidores.md`)

Confirmados no código (chamadas a `RequireResultantAuthorityAsync`): `AdmitAsync` (l.143), `CreateWithPasswordAsync` (l.178), `SetRoleAsync` (l.398), `RevokeRoleAsync` (l.444), `SetOverrideAsync` (l.512), `RemoveOverrideAsync` (l.543), `ResetOverridesAsync` (l.585). **Todos passam pelo mecanismo comum; nenhum precisou de alteração e nenhum o contorna.** A limpeza automática de ajustes só ocorre em `RevokeRoleAsync` e seu efeito indireto entra em `Gained`. Fora do `UserAdminService` o único escritor de concessão ou ajuste é o `PlatformOperatorService` (tenant técnico), fora do escopo. A ampliação exclusivamente estrutural (sem ganho nominal) continua coberta pelas regras de vínculos de `UserStructureLinkService` (alcance anterior e resultante).

### 24.4 Testes

- **Novos:** `AdministracaoDescentralizadaB2GanhosEstruturaisTests.cs` (parte da classe parcial `AdministracaoDescentralizadaB2Tests`; filtro por método `E071_12_01`): **13 testes** — os cinco caminhos de recusa com fotografia SQL idêntica, ajuste preservado, permissões efetivas resultantes sem restauração, sessão do alvo viva, ausência de `Success` e `Denied` auditado; controles positivos (restrito a U1 com A inteira removendo `Deny` **sem** ganho global; irrestrito; alvo com vínculo em B dentro da abrangência; outro `Deny` vigente impedindo o ganho global; operação só em A sem autoridade sobre B; primeira associação sem nova licença).
- **Teste arquitetural reforçado (pós-revisão, só teste):** passa a exigir que `RequireResultantAuthorityAsync` contenha `HasStructureReachAsync` e `HasStructureReachInAsync`.
- **Mutações (cópia, restauração por hash):** M1b sem a verificação estrutural dos ganhos → 5 de 44 falham (os quatro caminhos do cenário e o caso do vínculo do alvo); M2b sem a verificação nominal → 10 de 44 falham (todos `E071_08_02`); M3 alcance global aplicado a ganho local → 1 de 44 falha (administração local sem autoridade sobre B). As versões iniciais de M1 e M2 não compilaram (aviso tratado como erro) e foram descartadas.
- **Executado diretamente pelo orquestrador (worktree real, 08/12/2026):** manifesto de entrada conferido (1669 arquivos; hash inicial de `UserAdminService.cs` `50ac4ba0…`); build `--no-incremental` 0 avisos/0 erros; `Identity.Tests` 418/418; `ArchitectureTests` 109/109 (inclusive após o reforço); integração direcionada **289 selecionados, 289 aprovados** (filtros `E071_12_01`, `E071_10_01`, `E071_08_02`, `AdministracaoDescentralizadaB2`, Ratificações, CorrecoesFinais, UsuariosApi, UserAdmission, IsolamentoPorVinculo, EstruturaCorrecoes, SenhaESessoes, Authorization, FundacaoB1 sem o Worker como processo; log `evidenciasetapa07-1-prompt13orquestrador-integracao.log`) e `E071_12_01` **13 selecionados, 13 aprovados** (a contagem de seleção de cada execução foi conferida: uma execução sem testes selecionados não é evidência). **Relatados pelo implementador:** reprodução, mutações e regressão direcionada (284 aprovados de 284). **Não executados:** suíte completa e as rodadas anteriores (por pedido), o teste do Worker como processo (BL-63 aberto), o frontend. **Sem migration, sem NuGet, sem dependência nova entre módulos, sem trava nova, sem alteração de banco existente.**

### 24.5 Revisão técnica interna (leitura, por subagente que **não** implementou; **não** é auditoria independente)

Escopo: `diff` contra o backup de `UserAdminService.cs` (único arquivo de produção que difere; testes existentes idênticos, nenhuma asserção removida ou afrouxada), `RequireResultantAuthorityAsync`, `HasStructureReachAsync`/`HasStructureReachInAsync`, os sete consumidores, `EffectivePermissions`, `UserStructureLinkService`, `PlatformOperatorService` (só quanto a escritores), o teste novo e o arquitetural. **0 P1, 0 P2**; tentou contornar por ganhos diretos e indiretos, tenant e organização, remoção de restrição, limpeza de ajustes, substituição de perfil, sequências (inclusive o preparo em três passos do Codex), ampliação só estrutural, concessões redundantes e autoridade original × atual, sem sucesso. **P3/nits:** (1) `restaurar-todos` na Theory principal não exercita a correção (é controle de regressão, recusado pelo gate global); (2) o ramo "ganho só de organização" de `HasStructureReachInAsync` é defesa em profundidade redundante com `RequireGrantReachAsync` (nenhuma mutação o exercita pela negação); (3) o teste arquitetural não fixava a chamada nova (**corrigido**, só teste); (4) cobertura só de `ConversationManage` (a regra é genérica, `Gained`/`Compute` independem da permissão; não parametrizado); o resumo XML do helper ainda descreve só a posse nominal (comentário de produção **não alterado** para preservar a versão revisada). **Limitações:** análise estática, sem build nem testes; mutações e contagens vêm dos logs do implementador.

### 24.6 Situação do E071-12-01 e do backlog

**E071-12-01: CORRIGIDO PELO IMPLEMENTADOR — AGUARDA REAUDITORIA** (nenhuma resolução independente declarada; o B2 não é apresentado como aprovado nem o B3 como autorizado). BL-38, BL-58, BL-60, BL-61 e BL-63 **não encerrados**; ressalvas não impeditivas preservadas e não tratadas (e-mail de login concorrente, auditoria direta dos mapeamentos, PBKDF2 no resgate, barreiras globais em outros módulos, `Denied` com falha de auditoria produzindo 500, janelas Identity×Tenancy, Sender, mídia, BL-63; teste intermitente do Embedded com causa não resolvida). **Riscos:** regra testada só com `ConversationManage`; ramo organizacional redundante sem negação própria; B3, BL-61 e a reauditoria do Codex pendentes. **Nenhum P0/P1 conhecido ficou sem tratamento**, o que **não** significa ausência de riscos.


---

## 25. Quinta auditoria (Prompt 14) e implementação consolidada do B3 (Prompt 15, 08/12/2026) — registro para auditoria

**Fonte.** O relatório integral da auditoria do Prompt 14 **não está disponível localmente**; os fatos vêm do texto do Prompt 15. **Pareceres (5.ª auditoria independente):** B1 e B2 **favoráveis com ressalvas não impeditivas**; aptidão técnica para o B3 **favorável com ressalvas**; P0 = 0, P1 = 0; resolvidos pelo Codex E071-06-01 a 04, E071-08-01 a 05, E071-10-01 e E071-12-01 (11 achados). Integridade: manifesto de 1670 arquivos conferido integralmente antes de qualquer alteração; hash de `UserAdminService.cs` `05bf15b4…` igual ao auditado. O ChatGPT concordou; em 08/12/2026 o proprietário aprovou tecnicamente B1/B2 e **autorizou a implementação consolidada do B3** (sem homologação, sem commit, sem publicação).

### 25.1 O que foi implementado (somente frontend)

| Área | Implementação |
|---|---|
| Cadastro simplificado | `NovoUsuario` reescrito: nome, e-mail e perfil (quatro perfis aprovados, com descrição e prévia informativa vinda do catálogo do servidor; sem segunda matriz de permissões) |
| Organização | única autorizada = selecionada sozinha (sem seletor); várias = escolha obrigatória só entre as autorizadas; nenhuma = orientação e sem cadastro; troca de organização descarta vínculos, ajustes e respostas de outra organização |
| Unidades/setores | `SeletorDeVinculos` (novo): opções vêm do servidor; abrangência parcial (`restrictedOrganizationIds`) = **obrigatório e visível fora de Avançado**, envio bloqueado sem vínculo; abrangência integral = opcional dentro de "Avançado" (recolhido); setor direto na organização não exige unidade; pré-seleção só quando há uma única opção inequívoca (removível) |
| Avançado | vínculos e ajustes individuais (permissão, efeito, motivo predefinido); aviso de que restrição prevalece sobre concessão; só permissões que não são exclusivas de tenant; exige autorização de permissões |
| Admissão transacional | UMA requisição `POST /organizations/{orgId}/users/admissions` com `structureLinks`, `permissionOverrides` e `confirmed`; nenhuma chamada posterior de vínculo (BL-38) |
| Falha ambígua e duplicidade | clique duplo = uma chamada; falha de rede/proxy/5xx≠503 não repete nem afirma desfecho e bloqueia novo envio até conferir a lista |
| Primeiro acesso | padrão; `TokenEmitido` reaproveitado (token só em memória, uma vez); cadastro legado com senha não existe no fluxo da interface (API legada preservada) |
| Associação | em `UsuarioDetalhe`, `PUT .../role` com `structureLinks` na mesma operação; vínculo obrigatório para administrador restrito; opcional em "Avançado"; mesma pessoa, uma vaga |
| Lista | coluna Abrangência (organizações); perfis distintos por organização sem perfil global inventado |
| Auditoria | `AuditoriaDeUsuarios` (nova): só montada com `AuditRead` de tenant; sem a permissão a rota não é chamada; janela dos 200 eventos mais recentes (filtro por operação no cliente, pois o filtro do servidor é exato); aviso de entrega assíncrona; rótulos com a confirmação (`.confirmed`) identificada |
| Painel de vagas | já existente (`UsoDeUsuarios`) e conferido por teste: ocupação oficial do servidor, ilimitado, cadastro desabilitado |

**Arquivos de frontend:** `usuarios.ts`, `api/client.ts`, `api/types.ts`, `components/NovoUsuario.tsx`, `components/UsuarioDetalhe.tsx`, `components/UsuariosConfig.tsx`, `components/UsuariosConfig.test.tsx` (adaptado: select→radio, escopo da asserção; nenhuma asserção de segurança enfraquecida), novos `components/estrutura/SeletorDeVinculos.tsx`, `components/AuditoriaDeUsuarios.tsx`, `components/UsuariosB3.test.tsx`. **Backend de produção: nenhum arquivo alterado** (o resumo XML desatualizado de `RequireResultantAuthorityAsync` **não** foi alinhado, para manter o hash auditado).

### 25.2 Lacunas de contrato (registradas; backend não alterado; dependem de decisão do proprietário)

1. **Motivo na auditoria:** `AuditEventView` guarda `Reason`, mas o DTO HTTP `AuditEventResponse` (`AuditEndpoints.cs`) **não o devolve**; a coluna Motivo mostra "—" (confirmado no navegador contra o backend real). Solução aditiva proporcional proposta: acrescentar `Reason` opcional ao DTO e testes de contrato; exige autorização e nova auditoria.
2. **Catálogo de motivos duplicado (BL-61, parcela):** `motivos.ts` replica as listas do `SensitiveOperation`. Fonte única exige endpoint aditivo de leitura do catálogo de motivos; não feito. **BL-61 não encerrado.**
3. **Associação de usuário de outra organização:** a pesquisa usa `GET /users`, já limitado pela autorização do servidor; um usuário que o administrador não enxerga não pode ser localizado (sem nova rota de pesquisa, por desenho).
4. **Lista e abrangência:** a lista não traz unidades e setores; aparecem no detalhe.

### 25.3 Testes

- **Novos:** `UsuariosB3.test.tsx` — 22 testes de comportamento de tela (API simulada via `fetch`): organização única/várias/nenhuma; perfis e prévia; vínculo obrigatório fora de Avançado com bloqueio; envio único com `structureLinks` e nenhuma chamada posterior de vínculo; pré-seleção inequívoca; ajustes com motivo e `confirmed`; clique duplo; falha de comunicação sem repetição; recusas (vagas, autoridade, conflito) sem token; lista com perfis distintos por organização; associação via `PUT .../role` com `structureLinks`; token só em memória; auditoria com e sem `AuditRead`, sem `reason`, lista vazia, 403; painel de vagas (oficial, ilimitado, desabilitado); rótulos da auditoria. **Eles não provam autorização efetiva do backend.**
- **Executado diretamente pelo agente principal (worktree real, 08/12/2026):** `tsc --noEmit` sem erros; `vite build` (saída em pasta temporária) ok; **frontend completo 656/656 (46 arquivos)**; `ArchitectureTests` 109/109. **Não executados:** suíte .NET completa, testes de integração (nenhum contrato de backend mudou), teste do Worker como processo (BL-63).

### 25.4 Verificação no navegador com backend real (subagente; relatado, não executado diretamente)

Instância PostgreSQL descartável própria (o papel do projeto não tem CREATEDB; nenhum banco existente foi acessado), cópia do worktree, tenant sintético com duas organizações, unidades, setor direto, administrador de tenant, administrador local restrito a uma unidade e administrador só da filial; Api, Worker (outbox) e Vite próprios, depois encerrados e descartados. Capturas em `evidencias\etapa07-1-prompt15\capturas` (34 JPG, sem token nem senha). **Exercitado:** cadastro simples (seletor com 2 organizações; organização única automática); cadastro por administrador restrito (vínculo obrigatório, 1 POST com `structureLinks` e ajuste, nenhuma chamada posterior); ajuste individual com motivo; associação via `PUT .../role`; remover último vínculo (aviso de ampliação; o servidor recusou o administrador local com 403 — comportamento seguro); revogar sessões; desativar/reativar; auditoria (visível só ao administrador de tenant; a rota não é chamada pelo administrador local; eventos chegaram pela outbox em segundos; coluna Motivo "—"); primeiro acesso por token e login. **Achados e tratamento:** (a) vínculos desatualizados após associar — **corrigido** (`VinculosDoUsuario` recarrega); (b) rótulos de operação crus e registros `.confirmed` duplicados na auditoria — **corrigido** (rótulos e "(confirmação)"); (c) lista mostra `Organização 01a2…` para organizações que o administrador não lê (comportamento anterior ao B3, não alterado); (d) motivo da associação vem da lista de perfil ("mudança de função"), semanticamente estranho — não alterado; (e) layout em 800 px (rádios quebram, rolagem horizontal com Avançado aberto) — não corrigido. **Não exercitado:** reativar admissão expirada, cancelar admissão, substituir token. As correções (a) e (b) foram feitas **depois** da verificação e cobertas por teste unitário/suíte, **sem nova passagem no navegador**.

### 25.5 Revisão técnica interna (leitura, subagente que **não** implementou; **não** é auditoria independente)

Achados tratados: P2 estado do seletor ao trocar de organização (corrigido com `key`); P2 `novaOrganizacao` obsoleto após associar (corrigido); P2 janela de 200 eventos apresentada como "nenhum evento" (texto corrigido); P2 testes frouxos de associação, auditoria sem `reason` e token (reforçados); P3 seletor opcional fora de Avançado na associação (recolhido); rótulos de acessibilidade do seletor e legenda da tabela (corrigidos). **Não tratados:** P3 confirmação de "Alterar perfil" não lista os vínculos; P3 recarga manual do seletor se uma das listas falhar; P3 "Atualizar" sem indicador; nome do usuário relacionado só resolve para a página atual da lista; `role="alert"` inicial do seletor obrigatório; nits de `aria-describedby`. **Limitação:** revisão estática, sem rodar testes; mudanças posteriores à revisão foram só as correções acima, **sem nova revisão**.

### 25.6 Roteiro da futura homologação funcional da 07.1 (não executada)

HF-01 a HF-05 do §13 preservados. Cenários sintéticos, em ambiente separado e reversível, sem credenciais nos documentos: **pequena** (uma organização: cadastro simplificado, perfis padrão, unidades e setores opcionais, primeiro acesso); **média** (várias organizações: perfis diferentes por organização, vínculos, personalizações, associação de usuário existente sem nova vaga); **grande** (várias organizações, unidades e setores compartilhados, administrador de tenant e administradores locais restritos, revogações locais, operações globais autorizadas e recusadas, auditoria com `AuditRead`, painel de vagas).

### 25.7 Situação e backlog

**B3: IMPLEMENTADO — AGUARDA AUDITORIA INDEPENDENTE** (nenhuma aprovação independente nem homologação declaradas; 07.1 não encerrada). BL-38, BL-58, BL-60, BL-61 (parcial: consulta de auditoria feita; catálogo único de motivos e motivo na auditoria pendentes), BL-63 **não encerrados**; ressalvas não impeditivas preservadas e não tratadas; teste intermitente do Embedded sem causa resolvida e não selecionado. **Riscos:** lacunas de contrato acima; verificação no navegador feita por subagente e anterior a duas correções; layout em telas estreitas; auditoria limitada à janela de 200 eventos.


---

## 26. Complementação final do B3 (Prompt 16, 08/12/2026) — registro para auditoria

**Fonte e autorização.** O ChatGPT analisou criticamente o relatório do Prompt 15 e identificou complementações antes da auditoria independente do B3. O proprietário autorizou expressamente em 08/12/2026: (1) exposição segura dos motivos na API existente de auditoria; (2) catálogo oficial de motivos por contrato aditivo; (3) eliminação da duplicidade manual pertinente entre frontend e backend; (4) adequações pontuais de usabilidade e responsividade; (5) verificação dos fluxos ainda não exercitados; (6) conferência das alterações posteriores à revisão interna; (7) testes direcionados e atualização documental. Pareceres favoráveis com ressalvas de B1/B2 preservados; nenhum mecanismo auditado foi reaberto. O manifesto de entrada (1673 arquivos) foi conferido integralmente antes de qualquer alteração.

### 26.1 Lacunas tratadas e contratos adotados (backend, aditivo; sem tabela, migration, trava ou módulo novo)

| Lacuna | Solução |
|---|---|
| `GET /audit-events` não devolvia o motivo | A resposta ganhou **campos aditivos** `reasonStatus` (`None` \| `Recognized` \| `Unavailable`), `reasonCode` e `reasonDescription`. O **valor bruto de `Reason` nunca sai**: só o código de um motivo oficial reconhecido **para aquela operação** (comparação ordinal exata) e a descrição oficial dele. Sem motivo = `None`; qualquer outro valor (texto livre histórico, código de outra operação, operação desconhecida, diferença de caixa) = `Unavailable`, **sem revelar o conteúdo**. Sem lista de palavras proibidas: é lista permitida fechada. Registros históricos não são alterados. |
| Catálogo de motivos duplicado | **Fonte única no `SensitiveOperation`** (códigos, descrições e associação motivo↔operação). Nova rota **`GET /users/sensitive-reasons`** (`Cache-Control: no-store`) devolve só metadados fixos (6 operações, códigos e descrições). `motivos.ts` do frontend **não mantém mais lista**. |
| Autorização do catálogo | `UserAdminService.GetSensitiveReasonCatalog()`: exige autenticação e autoridade em **alguma** operação sensível (`UserManage`, `UserStatusManage` ou `UserPermissionManage`, em qualquer escopo). **Não exige `AuditRead`**; **consultar não autoriza executar**; o backend continua recusando motivo inválido ou de outra operação. Perfil sem autoridade recebe 403; sem sessão, 401. |
| Política de exibição entre módulos | Interface `IAuditReasonDisclosure` em `Audit.Contracts`; implementação `SensitiveReasonDisclosure` no Identity (sobre o catálogo oficial), registrada na DI do Identity. A aresta Identity→Audit já existia em `module-dependencies.json`; **nenhuma aresta nova**; o Audit não passou a depender do Identity. Sem Identity registrado, tudo vira `Unavailable` (seguro). |

**Arquivos de produção do backend alterados nesta rodada (delta em relação à versão auditada de B1/B2 e à do Prompt 15):** `audit/IaBimeta.Audit.Contracts/IAuditReasonDisclosure.cs` (novo), `audit/IaBimeta.Audit.Presentation/AuditEndpoints.cs`, `identity/IaBimeta.Identity.Core/Application/SensitiveOperation.cs`, `identity/IaBimeta.Identity.Core/Application/SensitiveReasonDisclosure.cs` (novo), `identity/IaBimeta.Identity.Core/Application/UserAdminService.cs` (**somente** o método novo `GetSensitiveReasonCatalog`; hash agora diferente do auditado `05bf15b4…`; nenhuma linha dos mecanismos auditados foi tocada), `identity/IaBimeta.Identity.Presentation/UserAdminEndpoints.cs` e `IdentityDtos.cs`, `identity/IaBimeta.Identity.Infrastructure/IdentityInfrastructureExtensions.cs` (um registro de DI). **Não alterados:** autorização administrativa, permissões efetivas, abrangência estrutural, credenciais, sessões, admissão transacional, licenciamento, Embedded, persistência/outbox/entrega da auditoria.

### 26.2 Frontend

`MotivosOficiais.tsx` (provedor/hook do catálogo; falha = indisponível, com recarga; resposta antiga nunca sobrescreve a nova); `Dialogo.tsx` (`catalogoIndisponivel` **bloqueia** a confirmação que exige motivo); `NovoUsuario`, `UsuarioDetalhe`, `VinculosDoUsuario` usam o catálogo do servidor (sem lista de reserva; revogar sessões, de motivo **opcional** no backend, segue possível sem o campo); `AuditoriaDeUsuarios` distingue **motivo reconhecido** (descrição oficial), **sem motivo registrado** e **motivo não disponível para exibição**, e nunca renderiza `reason` bruto; **confirmação de associação** lista organização, perfil, unidades/setores e a semântica aditiva/restritiva (o rótulo de exibição dos vínculos nunca é enviado ao servidor); nome neutro "Outra organização" e "Usuário não listado" no lugar de fragmentos de identificador; responsividade (ver 26.5).

**Associação — operação e catálogo reais.** `PUT /organizations/{org}/users/{id}/role` executa `GrantRoleAsync` com `SensitiveKind.RoleChange` (registro `identity.user.role.change.confirmed`; motivos: mudança de função, reorganização da equipe, correção de cadastro, outro). O backend usa a mesma operação para associar e para trocar perfil; **não foi criada operação nem motivo novo**. O título "Associar à organização" descreve a ação; "Mudança de função" é pouco natural para uma associação (limitação do catálogo oficial, **sem decisão empresarial nova**): fica registrada para decisão do proprietário. Os vínculos são **aditivos** (`AddLinksAsync`; confirmado no código).

### 26.3 Localização de usuário existente para associação (DE-E07-A03 / HF-04)

Distinção verificada por teste de integração: (1) **usuário que o administrador pode consultar** (o administrador do tenant, ou quem tem `UserRead` na organização do usuário e `UserManage` na destino): é localizado em `GET /users` e associado; (2) **usuário que o administrador não pode consultar** (por exemplo, administrador só da organização 2 e usuário só da 1): não aparece na busca (total 0) e `GET /users/{id}` responde 404; (3) **usuário de outro tenant**: 404 mesmo para o administrador do tenant. Nenhuma rota nova de busca e nenhuma ampliação de visibilidade foram criadas. **Impacto:** o cenário HF-04 é viável pelo administrador do tenant ou por quem tenha as duas autoridades; um administrador local que só administra a organização de destino **não** descobre o usuário. Se esse cenário for desejado, exige decisão empresarial e autorização específica (**não** autorizado neste prompt).

### 26.4 Testes

- **Backend, PostgreSQL real, API real (executados diretamente por mim):** `MotivosDeAuditoriaEDeCatalogoApiTests` — **20 testes** (11 cenários + 9 casos da Theory que percorre as 9 operações de confirmação): catálogo igual ao oficial (códigos, descrições, ordem; mesma fonte da recusa), só metadados (sem e-mail/tenant), administrador local consulta o catálogo **sem `AuditRead`** e segue sem auditoria, 401 sem sessão e 403 sem autoridade, consultar não autoriza executar (403/404 fora da autoridade), motivo inventado ou de outra operação recusado (400), motivo oficial reconhecido (`Recognized` + descrição), evento sem motivo (`None`), **conteúdo histórico sensível sintético não vaza** (segredo, caixa diferente, código de outra operação, operação desconhecida; `DoesNotContain` no corpo cru), `AuditRead` exigido, isolamento entre tenants, filtros e limite mantidos, conjunto exato de chaves do contrato, localização de usuário sem descoberta. **Regressão dirigida:** 275/275 (UsuariosApi, AuthorizationApi, SenhaESessoes, AdministracaoDescentralizadaB2, CorrecoesFinais, Ratificações, IsolamentoPorVinculo, EstruturaCorrecoes, UserAdmission e a classe nova, na versão anterior à Theory); `ArchitectureTests` 109/109; `Identity.Tests` 418/418; `Audit.Tests` 33/33; build da solução `--no-incremental` 0 avisos/0 erros (artefatos fora do worktree: o `IaBimeta.Worker`/`Api` preexistentes travam as DLLs do worktree e não foram encerrados). **Mutações (restauração conferida por hash):** reconhecer qualquer motivo → 1 falha; catálogo sem autorização → 1 falha. (Incidente: após restaurar o arquivo, o MSBuild reutilizou a DLL mutada por causa do carimbo de data; detectado porque um teste falhou, corrigido atualizando o carimbo e reexecutado — 11/11 e depois 20/20.)
- **Frontend (API simulada por `fetch`; não provam autorização do backend):** **668/668** (46 arquivos): `motivos.test.tsx` reescrito (catálogo carregado, indisponível, recarga, corpo inválido, bloqueio sem catálogo), `UsuariosB3.test.tsx` ampliado (catálogo indisponível no cadastro e no detalhe; motivos do servidor; confirmação de associação com vínculos; abrangência atualizada após associar; troca de organização e resposta atrasada; estados da auditoria; rótulos), `VinculosDoUsuario.test.tsx`; `tsc --noEmit` e `vite build` ok. Os seis testes antigos adaptados no Prompt 15 mantêm as asserções comportamentais e de segurança (revisão: o diff do `UsuariosConfig.test.tsx` desta rodada é só o import e a rota do catálogo).

### 26.5 Verificações no navegador (subagentes; relatadas) e responsividade

Backend real, Worker e PostgreSQL 17 descartável **próprio** em cada rodada (executáveis `postgresql-17.11` que já existiam; nada instalado; nenhuma configuração global, serviço ou banco existente alterados; instâncias, pastas, cópias do worktree, junctions e arquivos com senha descartados; processos preexistentes — `IaBimeta.Api` 30236, `IaBimeta.Worker` 33212, Vite 5173, PostgreSQL 5432/5433 — intocados).
- **Versão final (rodada com backend novo):** catálogo oficial chegou ao administrador local (200) sem `AuditRead` (auditoria oculta, rota não chamada); catálogo indisponível bloqueou desativar e retirar vínculo sem enviar requisição; auditoria mostrou descrição oficial, "Sem motivo registrado", "(confirmação)" e, para um registro histórico sintético inserido **só no banco descartável**, "Motivo não disponível para exibição" **sem o texto no corpo da resposta**; associação com confirmação detalhada, 1 `PUT` com `structureLinks` e nenhum `POST` de vínculo, abrangência atualizada na hora; cadastro simples/único/restrito (1 `POST` com `structureLinks`); troca de organização sem sobras; **E1 token substituído, E2 cancelar admissão, E3 emitir token para admissão expirada (prazo envelhecido só no banco descartável) e readmitir (só para Cancelado), E4 revogar sessões com e sem motivo, E5 primeiro acesso e login** — todos passaram. As correções do Prompt 15 (vínculos após associação; rótulos da auditoria) foram **reverificadas na versão final**.
- **Observações sem ação:** a lista do administrador local mostra usuários de abrangência mais ampla (regra de visibilidade da listagem, anterior ao B3); o catálogo é pedido duas vezes em desenvolvimento (React StrictMode); a ordem "(confirmação)" antes do evento principal quando caem no mesmo segundo; o perfil padrão do bloco de associação é Atendente.
- **Responsividade:** dois ciclos de verificação com backend real acharam e corrigiram: abas quebrando linha, `.topo-usuario` quebrando linha (a página inteira transbordava 33 px em 390), parágrafos e e-mails longos do diálogo, rádio de perfil na mesma linha do texto, selo "Pendente" sem quebra, lista de usuários e auditoria em **cartões** com rótulo por célula (lista até 820 px; auditoria até 480 px). **A última rodada de CSS (e-mail longo em item flexível, cartões até 820 px e rádio nowrap) foi medida num harness estático com o `styles.css` real e DOM sintético equivalente — não com o backend real:** 390 px (página 390/390, lista 340/340, auditoria 366/366, diálogo 373/373, Sair visível, rádios na linha do texto), 800 px (800/800, 750/750, 776/776, selo numa linha) e 1440 px (tabela, abas em uma linha, sem rolagem). Capturas em `evidencias\etapa07-1-prompt16\capturas`; **limite:** o harness não prova o DOM real das telas nesses últimos ajustes; recomenda-se conferência visual na homologação.

### 26.6 Revisão técnica interna e conferência final (leitura, subagente que não implementou; não é auditoria independente)

Sem P1. Segurança da projeção, mapa operação→tipo (completo contra todas as emissões `SensitiveAudit`), autorização do catálogo (`is not { Count: 0 }` correto), fronteira de módulos, ausência de lista de motivos em produção no frontend e bloqueio em todos os pontos de motivo obrigatório: **sem achado**. **P2 tratados:** testes do mapa (Theory das 9 operações) e do bloqueio por catálogo no detalhe e na desvinculação (teste novo). **P3/nit tratados:** asserção 403/404 e comentário de `api/types.ts`. **Não tratados:** catálogo válido sem uma operação deixa o botão desabilitado sem mensagem; `setErro(null)` na troca de organização durante envio (anterior); fixture de teste do catálogo é cópia manual (a correspondência com o backend é provada pelo teste de integração, não por comparação direta); `UserStatusManage` vê motivos de operações que não executa (metadado estático). **Alterações posteriores à revisão:** só testes, um comentário e o CSS de responsividade (que **não** passou por nova revisão de leitura; foi medido no navegador). **Código de produção do backend não mudou depois da revisão.**

### 26.7 Situação e backlog

**B3 COMPLEMENTADO — AGUARDA AUDITORIA INDEPENDENTE** (sem aprovação independente, sem homologação; 07.1 não encerrada). **BL-61 — parcelas atendidas:** consulta de auditoria de usuários com motivo seguro; fonte única do catálogo de motivos do B3. **Pendentes (outras subetapas/rodadas):** paginação e indicadores da auditoria, resolução de nomes históricos, descoberta ampliada de usuários (não autorizada), demais parcelas do BL-61. BL-38, BL-58, BL-60, BL-61, BL-63 **não encerrados**; ressalvas não impeditivas e itens do §18 do Prompt 16 preservados e não tratados; teste intermitente do Embedded sem causa resolvida e não selecionado. **Riscos:** CSS final medido em harness; verificações no navegador por subagentes; `UserAdminService.cs` tem hash diferente do auditado (apenas método novo).


---

## 27. Associação descentralizada de usuários existentes — DE-E07-A04 (Prompt 17, 08/12/2026) — registro para auditoria

**Autorização e decisão.** O ChatGPT apresentou ao proprietário as alternativas A (preservar a restrição), B (localização por **e-mail completo**, só para associar) e C (solicitação e aceite pelo usuário). O proprietário aprovou **expressamente a B em 08/12/2026** e autorizou a implementação. Registrada **antes de implementar** como **DE-E07-A04** (sem conflito de identificador; campos da DG-003 em [ETAPA-07 §3](ETAPA-07-USUARIOS-LICENCIAMENTO-ATENDIMENTO.md)), complementando DE-E07-A03 e DE-E06-017; HF-04 complementado (§13). O manifesto de entrada (1678 arquivos) foi conferido integralmente. B3 segue aguardando auditoria independente.

### 27.1 Solução adotada

| Pergunta | Resposta |
|---|---|
| Como localiza | `POST /organizations/{org}/users/lookup` (corpo `{ "email" }`; **POST para o e-mail nunca ir à URL nem a log de acesso**; `Cache-Control: no-store`). Exige sessão, tenant do **contexto**, organização de destino visível e `UserManage` **nessa organização**, com a autoridade **persistida relida**. E-mail **completo** pela normalização oficial (`User.NormalizeEmail`): prefixo, parte local ou "@domínio" são recusados (400) antes de qualquer consulta; só igualdade exata no tenant. |
| O que devolve | **Mínimo:** `{ outcome, displayName? }`. `outcome`: **NotFound** (cadastro novo), **Eligible** (ativa, sem concessão no destino, não é o próprio responsável; com o nome), **AlreadyMember** (já tem acesso ao **destino**, onde o responsável já administra) e **NotEligible** (**uma** resposta para inativa, pendente de primeiro acesso, expirada, cancelada ou o próprio responsável: **a situação exata nunca é revelada**). Nada de id, outras organizações, perfis, permissões, vínculos, histórico, sessões, credenciais ou tokens. A **existência** da pessoa no tenant é a divulgação limitada **expressamente autorizada** por esta decisão; não é consulta geral. |
| Como associa | `POST /organizations/{org}/users/associations` (e-mail, perfil, `confirmed`, motivo do catálogo `RoleChange`, `structureLinks` aditivos). **Reaproveita o `SetRoleAsync`** (concessão transacional existente) com um parâmetro **`firstAssociation`** que **só** a associação por e-mail liga; ele troca **apenas** a carga da pessoa: em vez da visibilidade da consulta ordinária, `LoadForFirstAssociationAsync` exige pessoa **do tenant, ATIVA e sem concessão no destino**. **Todas** as demais verificações valem igual, de novo e sob a trava: autoridade original e persistida, autoridade local e `CoversInOrganization`, abrangência anterior e resultante, perfil atribuível (perfis altos exigem `UserPermissionManage`), restrições individuais, ganhos diretos e indiretos (`RequireResultantAuthorityAsync`), proibição de autopromoção, último administrador, atomicidade e auditoria na mesma transação. **A localização não é autorização antecipada.** |
| Distinções | (1) localizar só para associar; (2) associar a um contexto específico; (3) consultar os dados da pessoa — **inalterado**: `GET /users`, o detalhe e o `PUT .../role` por **id** continuam 404 para pessoa invisível (teste); (4) operações globais — **inalteradas** (a pessoa associada continua sem poder ser desativada pelo administrador local). |
| Situações cadastrais | Só a pessoa **ativa**. Pendente, expirada, cancelada e inativa: **NotEligible** (409 `association-not-eligible` na associação); a associação **não** reativa, readmite, renova token, nem altera situação, dados globais, credenciais ou sessões. **Ambiguidade registrada:** se o proprietário quiser permitir associar pessoa **pendente de primeiro acesso** (que já ocupa vaga), é decisão nova — **não** inventada aqui. Já membro do destino: 409 `association-already-member` (o papel não é trocado por este caminho). |
| Licenciamento | A associação não toca vaga. **Provado**: com limite cheio (0 vagas livres) a associação conclui e `seatsUsed` não muda; o cadastro de pessoa **nova** nessas condições é recusado por vagas esgotadas (navegador real). A localização não escreve nada, portanto não contorna limite. |
| Abuso | `UserLookupRateLimiter` (padrão do `IntegrationRateLimiter`, **sem infraestrutura nova**): janela fixa **em memória, por instância**, partição = **tenant + pessoa autenticada** (nada do que o chamador envia escolhe a partição), **toda tentativa conta** (inclusive as que não acham ninguém) e a associação por e-mail divide o mesmo orçamento; padrão 20 por minuto (`Identity:LookupPermitsPerActor`/`LookupRateWindow`); 429 com `Retry-After` e código `lookup-throttled`. **Limites conhecidos:** não é distribuído, reinicia com o processo e **cada conta com `UserManage` tem o seu orçamento** (sem limite por tenant); o 429 não gera evento de auditoria. |
| Auditoria | `identity.user.lookup` (Success; **recurso = id da pessoa achada ou nulo; nunca o e-mail**; Denied sem autoridade) e a associação: `identity.grant.set` + **`identity.user.associate.confirmed`** na mesma transação (mapeado ao catálogo `RoleChange`; a projeção segura de motivos do Prompt 16 vale). `AuditRead` segue de tenant; a interface rotula ambas. |
| Embedded | As rotas novas **não** entram na lista fechada do Embedded (`EmbeddedRoutePolicy`): ficam 403 por padrão. |

**Alterações em arquivos de produção já auditados (B1/B2) nesta rodada — distinguindo comportamento de acréscimo:** `UserAdminService.cs` — **acréscimos isolados** (`LookupForAssociationAsync`, `AssociateByEmailAsync`, `ConsumeLookupBudget`, `ClassifyForAssociationAsync`, `LoadForFirstAssociationAsync`, campo e parâmetro opcional do limitador) e **uma alteração comportamental mínima e controlada**: `SetRoleAsync` ganhou o parâmetro opcional `firstAssociation` (padrão `false`; nenhuma rota existente o liga) e `RequireAdministrableAsync` ganhou o parâmetro opcional correspondente, que só altera **qual carga** é usada (visibilidade ordinária × primeira associação). Com o padrão, o comportamento é **idêntico** ao auditado (275/275 e 304/304 de regressão). **Não** alterados: o corpo das verificações de autorização, abrangência, permissões efetivas, credenciais, sessões, admissão, licenciamento, Embedded e a persistência/entrega da auditoria. Demais arquivos de produção: `IdentityOptions.cs`, `IdentityExceptions.cs`, `UserAdminViews.cs`, `SensitiveOperation.cs` (um mapeamento), `UserLookupRateLimiter.cs` (novo), `UserAdminEndpoints.cs`, `IdentityEndpoints.cs` (429/409), `IdentityDtos.cs`, `IdentityInfrastructureExtensions.cs` (um registro de DI). **Sem migration, tabela, trava, módulo ou dependência nova** (aresta Identity→Audit já existia).

### 27.2 Interface

`NovoUsuario` (reescrito): **e-mail completo primeiro** (foco automático; travado durante a verificação e a edição invalida qualquer resposta em voo); o servidor decide: **NotFound** → cadastro simplificado existente (nome e perfil; vínculos obrigatórios para restrito; Avançado recolhido; admissão transacional inalterada); **Eligible** → `AssociarPessoa` (perfil, vínculos aditivos — obrigatórios para restrito —, motivo do catálogo, confirmação, resumo com pessoa, organização, perfil, **motivo**, vínculos, "não consome nova vaga" e "acessos anteriores e situação não mudam"); **AlreadyMember**/**NotEligible** → mensagem clara, sem cadastro nem associação. Troca de organização ou de e-mail descarta o resultado; resposta atrasada é descartada; clique duplo envia uma só; falha ambígua não repete nem afirma desfecho; catálogo de motivos indisponível bloqueia; 429, 403, 404, 409 e 400 com mensagens próprias. A lista ordinária **não** é consultada nem ampliada. Componentes novos: `AssociarPessoa.tsx`, `PerfisDoCadastro.tsx` (extraído, reaproveitado). Responsividade: lista de usuários em cartões até **1100 px** (medida em 1024 px: a coluna "Personalizado" ficava cortada).

### 27.3 Testes

- **Backend (PostgreSQL real, API real; executados por mim):** `AssociacaoDescentralizadaApiTests` — **15 testes**: resposta mínima e consulta ordinária inalterada; só e-mail completo (400 para parcial/prefixo/domínio; NotFound para "parecido" e para outro tenant; normalização de caixa e espaços); 401/403/404 por autoridade e organização; não elegíveis (inativo, pendente, cancelada, já membro, o próprio responsável e autopromoção do administrador de tenant) **sem mudar nada**; administrador **só do destino** associa, preserva o acesso anterior, mesma pessoa, **sem vaga nova com limite cheio**, e **continua sem poder desativá-la globalmente**; administrador de tenant associa e a credencial/sessão da pessoa segue; confirmação e motivo (400 sem confirmação, sem motivo, texto livre, motivo de outra operação, perfil inválido); autoridade perdida entre localizar e associar → recusa; **perfil acima da autoridade recusado**; **pessoa com poder de tenant maior recusada**; administrador restrito exige vínculos próprios (sem vínculo e vínculo de outra unidade → 403 sem concessão parcial; com a própria unidade, vínculo aditivo e só o pedido); associações concorrentes → 1 concessão; limite 429 com `Retry-After` incluindo consultas que não acham ninguém e orçamento próprio por pessoa; auditoria sem e-mail e com motivo reconhecido; `PUT role` por id continua 404. **Regressão dirigida: 304/304** (Usuários, Autorização, Senha e sessões, Motivos, B2 inteiro incl. TC16 e TC10, Correções finais, Ratificações, Isolamento por vínculo, Estrutura, Admissão, Autoridade revalidada; medida antes dos 2 testes adicionados pela revisão; a classe nova, depois, 15/15). `ArchitectureTests` **110/110** (classificação dos métodos novos e **teste novo**: o sinalizador só é ligado por `AssociateByEmailAsync`, a carga exige ativa e sem concessão, o corpo de `SetRoleAsync` mantém todas as verificações, nenhum outro arquivo do módulo o usa). `Identity.Tests` 418/418. Build da solução `--no-incremental` 0 avisos/0 erros (artefatos fora do worktree). **Mutações (restauração conferida por hash):** sem checagem de ativo → 1 falha; sem o limite de consultas → 1 falha; visibilidade relaxada em todos os caminhos → 4 falhas.
- **Frontend (API simulada; não provam autorização do backend; executados por mim):** **685/685** (46 arquivos), `tsc` e `vite build` ok: e-mail completo no corpo e nunca na URL; associação (corpo exato, sem admissão, aviso, seleção na lista); restrito (vínculos obrigatórios, sem rótulo no envio); já membro e não elegível; 429/403/404/400; indisponibilidade; recusa na associação; clique duplo e falha ambígua; catálogo indisponível; **resposta atrasada descartada na troca de organização**; **e-mail travado e resposta em voo nunca vale para outro e-mail**; foco inicial; resumo com motivo; trocar e-mail; lista ordinária sem busca por e-mail. Os fluxos antigos de cadastro foram adaptados ao e-mail primeiro **sem enfraquecer asserções**.

### 27.4 Navegador, backend real, PostgreSQL descartável próprio (subagente; relatado)

Cópia **fresca** do código, compilada na hora (sem reuso de DLL), Api em Development ligada à instância descartável (provado antes: `/health`, login do tenant só existente nela, conexões só na porta própria), endpoint novo confirmado no executável. **HF-04 exercitado:** administrador **só da Filial** (não enxerga a pessoa da Matriz na lista) localizou pelo e-mail completo e associou; **1** `POST /associations`, **nenhuma** admissão, e-mail só no corpo, sem `GET /users` para achar a pessoa; a pessoa ficou com **dois acessos** (mesma pessoa, ativa, mesma senha) e **`seatsUsed`/`available` inalterados com o limite cheio** (cadastro de pessoa **nova** nas mesmas condições recusado por vagas esgotadas); e-mail parcial/inexistente/pendente/inativo/já membro/o próprio tratados como descrito; administrador **restrito**: unidade 2 não oferecida, vínculo obrigatório, só a unidade 1 gravada; auditoria com os dois rótulos (sem e-mail no evento) visível só com `AuditRead`; limite 429 com mensagem amigável; troca de organização e **resposta em voo atrasada descartada** sem sobras. **Responsividade na aplicação real:** 390 px sem estouro, cartões na lista e na auditoria, diálogo 373/373, rádios na linha, Sair visível; 800 px cartões; 1440 px tabela sem rolagem; **1024 px: a coluna "Personalizado" ficava cortada** (corrigido depois com o ponto de corte em 1100 px — **sem nova passagem no navegador**). Capturas em `evidencias\etapa07-1-prompt17\capturas` (24 arquivos, sem token/senha). **Limites:** larguras emuladas pelo painel (não monitor real de 1440), vários passos acelerados por script no navegador, o texto do `Retry-After` não foi conferido na tela. **Observações sem ação:** 404 de estrutura de organização fora do escopo ao abrir o detalhe de pessoa com acesso a outra organização (política 404×403 existente, ruído de console); o evento de localização grava o **id** da pessoa achada (mesmo pendente/inativa; só quem tem `AuditRead` o vê; sem PII); a navegação quebra em 4 linhas em 390 px.

### 27.5 Revisão técnica interna (leitura, subagente que **não** implementou; **não** é auditoria independente)

**Sem P1**; não construiu ampliação indevida de autoridade pelo caminho `firstAssociation`. **P2 (frontend) tratado:** editar o e-mail durante a verificação poderia mostrar o nome de uma pessoa e confirmar outra — o campo agora trava durante a verificação, a edição invalida a resposta em voo e há teste. **P3 reservados (não tratados, por escopo):** o e-mail é resolvido para id **fora da trava** e a carga por id não reconfere o e-mail — janela de milissegundos que só ocorre com **troca concorrente de e-mail**, ressalva **já registrada e preservada no backlog**; limitador por instância e sem limite por tenant; `LookupPermitsPerActor ≤ 0` bloqueia tudo (sem validação); o 429 e o 400 não geram evento; `Eligible` para pessoa que depois recebe 403 por ter mais poder (a localização não decide autoridade — provado por teste); fixture. **Testes acrescentados pela revisão:** perfil acima da autoridade e pessoa de tenant. **Alterações posteriores à revisão:** só o travamento do campo de e-mail, o foco inicial, o motivo no resumo, o ponto de corte do CSS e testes; **a mudança de código de produção do backend não ocorreu depois da revisão.** O CSS e o travamento **não** passaram por nova revisão de leitura.

### 27.6 Situação e backlog

**DE-E07-A04 IMPLEMENTADA — B3 AGUARDA AUDITORIA INDEPENDENTE** (sem aprovação independente, sem homologação; 07.1 não encerrada). A decisão **não** autoriza descoberta geral de usuários inacessíveis (preservado). BL-38, BL-58, BL-60, BL-61 e BL-63 **não encerrados**; todas as ressalvas não impeditivas e os itens do §20 do Prompt 17 preservados e **não tratados** (inclusive a concorrência de alteração do e-mail, que também afeta a janela descrita em 27.5); BL-28, E07-01 a E07-09, R02-01 a R02-06 e G01 a G08 preservados. **Riscos:** limitador em memória por instância; verificação no navegador por subagente, em larguras emuladas e antes de duas correções finais (travamento do e-mail e CSS 1100 px); `UserAdminService.cs` difere do auditado por acréscimos e pelo parâmetro opcional descrito.


---

## 28. Auditoria consolidada do B3 (Prompt 18) e correções pontuais (Prompt 19, 09/12/2026) — registro para reauditoria

**Fonte e autorização.** O relatório integral da auditoria do Prompt 18 **não está disponível localmente nesta sessão**; os fatos vêm do texto do Prompt 19. Achados: **E071-18-01 (P1)** — correspondência entre a identidade confirmada e a identidade efetivamente associada; **E071-18-02 (P2)** — aplicação incompleta da regra de associação exclusiva de usuários ativos; **E071-18-03 (P3)** — limitação de consultas por instância (permanece no backlog, **BL-64**). O ChatGPT analisou criticamente; em **09/12/2026** o proprietário **autorizou a correção de E071-18-01 e E071-18-02** e **ratificou** que **somente usuários ativos podem receber uma primeira associação a outra organização** — **regra já aprovada (DE-E07-A04, DE-E07-A03, DE-E06-017); nenhuma decisão empresarial nova foi criada**. As aprovações de B1 e B2 permanecem válidas no escopo auditado. O manifesto de entrada (1682 arquivos) foi conferido integralmente.

### 28.1 E071-18-01 (P1) — CORRIGIDO PELO IMPLEMENTADOR — AGUARDA REAUDITORIA INDEPENDENTE

- **Causa.** A associação resolvia o e-mail para o identificador da pessoa **fora da trava** e a carga por identificador **não reconferia o e-mail**: se a pessoa A trocasse de e-mail e outra assumisse o e-mail confirmado entre a localização e a associação, ou se o e-mail fosse resolvido para uma pessoa diferente da mostrada, a associação poderia recair sobre quem **não** foi identificada e confirmada.
- **Solução (proporcional, sem estado novo, sem migration).** A localização devolve, só para pessoa **elegível**, uma **referência opaca assinada** (`AssociationReferenceProtector`: `versão | tenant | quem identificou | organização de destino | pessoa | hash chaveado do e-mail normalizado | validade`, HMAC-SHA256, comparação em tempo constante, validade padrão 10 min, `TimeProvider`). A associação **apresenta só a referência** (o e-mail não é reenviado nem resolvido de novo): depois da autorização (`UserManage` no destino, autoridade relida) e do orçamento do limitador, a referência é aberta e **vinculada** ao contexto (tenant, quem identificou, destino); a pessoa é **a da referência**; e, **sob a trava**, `LoadForFirstAssociationAsync` exige que o e-mail **atual** da pessoa ainda seja o confirmado (hash chaveado). Qualquer defeito — ausente, adulterada, vencida, de outro contexto, e-mail trocado — gera **uma única recusa**, `409 association-confirmation-invalid`, **sem dizer qual**, com **Denied auditado** (fora da transação desfeita). **A referência não é autorização**: `SetRoleAsync` continua exigindo todas as verificações de antes; ela só substitui o carregador da pessoa. **Divulgação:** *(precisão acrescentada em 09/12/2026, Prompt 21, sem alterar código: a referência é **assinada, não cifrada** — "opaca" significa apenas que não pode ser forjada nem alterada sem a chave; quem decodificar o base64 lê tenant, identificadores, organização, validade e o hash chaveado do e-mail; nunca o e-mail em claro; ver §29.4)* o identificador da pessoa viaja nela (necessário para associar sem resolver o e-mail de novo); o hash do e-mail é **chaveado** (não SHA-256 puro). Só serve a rotas protegidas pela visibilidade e autorização ordinárias.
- **Várias instâncias.** Compatível **se compartilharem a mesma chave** (`Identity:AssociationReferenceKey`, base64, ≥ 32 bytes; configuração do ambiente, nunca arquivo versionado). Sem chave configurada, cada processo usa uma chave aleatória própria: **a associação por outra instância é recusada com orientação para nova identificação (falha segura, nunca associação errada)** — provado por teste, mas **intermitente atrás de balanceador**; **configurar a chave compartilhada é requisito de implantação com mais de uma instância**. Chave inválida/curta ou validade fora de 5 s a 1 h **derrubam a subida** (`ValidateAssociationReference`), não a primeira associação.
- **Contrato (alterado):** `POST /organizations/{org}/users/lookup` → `{ outcome, displayName?, reference? }`; `POST /organizations/{org}/users/associations` → corpo `{ reference, role, confirmed, reason, structureLinks? }` (o campo `email` foi **removido**; o contrato antigo deixou de associar: 409). Mensagem da interface (sem dado pessoal): "A identificação da pessoa não vale mais. Consulte o e-mail de novo e confirme."; a interface volta à consulta do e-mail, descarta a referência antiga e nunca a reenvia.

### 28.2 E071-18-02 (P2) — CORRIGIDO PELO IMPLEMENTADOR — AGUARDA REAUDITORIA INDEPENDENTE

- **Causa.** A regra "só pessoa ativa" estava na carga do caminho por e-mail; o `PUT /organizations/{org}/users/{id}/role` (por identificador) concedia a **primeira** concessão a pessoa pendente, inativa, cancelada ou expirada que o administrador via.
- **Solução.** A regra passou ao **`SetRoleAsync`**, dentro da trava e antes de gravar, **só na primeira concessão** (`existente is null`): pessoa não ativa → `409 association-not-eligible`; nada é reativado, readmitido, renovado ou alterado. Vale para **todo** contrato que chega ao `SetRoleAsync` (por e-mail, por identificador, serviço). **Distinções preservadas e provadas:** manutenção de concessão existente (inclusive de pessoa inativa) segue permitida; admissão inicial (cria pessoa pendente **com** a primeira concessão), reativação, cancelamento e readmissão **não passam por esta regra** e seguem como antes. "Expirado" **não** é valor de `UserStatus` (é pendente com token vencido): é rejeitado como pendente. **Interface:** a ação "Vincular a outra organização" só é oferecida a pessoa **ativa**, com a explicação "Só pessoas ativas podem ser associadas a outra organização"; a interface **não** é o controle (o backend valida).
- **Outras vias que criam concessão (inventário da revisão):** admissão/readmissão e JIT do Embedded (processos distintos: pessoa nova/ingresso) e administrador inicial/provisionamento (sistema) ficam **fora** da regra. **Ponto em aberto (registrado, não alterado):** `PlatformOperatorService.SetRoleAsync` (operador da plataforma, exige `PlatformPermissionManage`) concede a primeira concessão **de tenant** a usuário existente sem conferir a situação; é outro contrato e **não** é "primeira associação a outra organização" — **decisão pendente do proprietário** se a regra deve valer ali. *(Resolvida em 09/12/2026: **Alternativa A ratificada** — o contrato do operador permanece fora da regra; ver §29.4.)*

### 28.3 E071-18-03 (P3) — NO BACKLOG (BL-64)

Limite de consultas **em memória, por instância**, partição tenant+pessoa; cada conta com `UserManage` tem o seu orçamento; reinicia com o processo; sem limite por tenant nem distribuído; o 429 não gera evento. **Reavaliar o limite agregado antes da implantação com várias instâncias e junto dos critérios de exposição pública (BL-28)**. O limitador atual **não foi alterado**.

### 28.4 Testes (executados diretamente por mim; PostgreSQL real onde indicado; dados sintéticos)

| Conjunto | Filtro | Selecionados | Aprovados | Reprovados | Ignorados |
|---|---|---|---|---|---|
| Integração dirigida (PostgreSQL real, API real) | UsuariosApi, AuthorizationApi, SenhaESessoes, MotivosDeAuditoria, **AssociacaoDescentralizada**, AdministracaoDescentralizadaB2, CorrecoesFinais, Ratificacoes, IsolamentoPorVinculo, EstruturaCorrecoes, UserAdmission, AutoridadeAdministrativaRevalidada | 314 | 314 | 0 | 0 |
| Arquitetura (log final preservado) | projeto inteiro | 110 | 110 | 0 | 0 |
| Identity.Tests (unidade) | projeto inteiro | 435 | 435 | 0 | 0 |
| Audit.Tests | projeto inteiro | 33 | 33 | 0 | 0 |
| Frontend (API simulada; não provam autorização do backend) | suíte inteira (46 arquivos) | 692 | 692 | 0 | 0 |

`tsc --noEmit` e `vite build` ok; build da solução `--no-incremental` **0 avisos/0 erros**. **Novos:** `AssociacaoDescentralizadaApiTests` (23: identidade confirmada × associada; referência só para elegível, opaca, sem e-mail nem identificador em texto; ausente/vazia/lixo/carga adulterada/assinatura adulterada/de outra pessoa que identificou/de outra organização/contrato antigo → recusa sem gravar; **vencida** → recusa e nova identificação funciona; **troca de e-mail com a pessoa B assumindo o e-mail → nem A nem B são associadas e a recusa fica auditada**; replay → 409 já membro sem duplicar; **duas instâncias com chave igual aceitam e com chave diferente recusam com segurança**; **regra do ativo por identificador** para inativa, pendente e cancelada sem alterar situação, concessões nem vagas; ativa continua; **manutenção, admissão inicial, reativação, cancelamento e readmissão preservadas**), `AssociationReferenceProtectorTests` (17 unidades: ida e volta, malformadas, adulteração, truncamento, vencimento por relógio controlado, chave compartilhada × diferente × sem chave, hash chaveado ≠ SHA-256 puro, chave e validade inválidas, validação da subida), teste de arquitetura (a confirmação só é informada pela associação por referência; a carga confere o hash do e-mail; a regra do ativo está em `SetRoleAsync` antes de gravar; nenhum outro arquivo informa a confirmação), frontend (referência — nunca o e-mail — no corpo; confirmação invalidada volta ao e-mail com a mensagem e a nova referência é a enviada; ação "Vincular" só para ativa e explicação para inativa/pendente/cancelada/expirada). **Mutações (restauração por hash):** sem conferir o e-mail confirmado, sem a regra do ativo na concessão e sem vincular a referência a quem identificou → 1 falha cada. **Não executados:** suíte completa e teste do Worker como processo (BL-63).

### 28.5 Navegador, backend real, PostgreSQL descartável próprio (subagente; relatado)

Cópia fresca compilada na hora; Api em Development ligada à instância descartável (provado: `/health`, login, conexões só na porta própria; o executável devolve `reference`). **V1** associação com `reference` (sem e-mail), 200, dois acessos, `seatsUsed` inalterado; **V2** identificação invalidada pela interface: e-mail trocado e assumido depois do painel aberto → 409, volta ao e-mail com a mensagem exata, **nada associado a nenhuma das duas pessoas**, nova consulta acha a pessoa certa; referência adulterada, ausente, lixo e de outra organização → 409; **V3** pendente/inativo/cancelado sem a ação e com explicação; `PUT role` → 409 `association-not-eligible`, nada muda; ativa → 204; **V4** manutenção de concessão de inativa 204, reativação 204, admissão inicial 201, cancelar/readmitir ok; **V5** responsividade final 1440/1024/800/390 sem estouro. **Observações (tratadas ou registradas):** concordância de gênero na explicação (corrigida depois: "inativa", "cancelada"); com detalhe aberto em 1440 px a tabela fica espremida; **não exercitados:** situação Expirado e referência vencida pelo prazo de 10 min (esta última provada por teste de integração e unitário); as correções posteriores à verificação (hash chaveado, Denied sob a trava, validação na subida, concordância) foram cobertas por testes e **não** reverificadas no navegador. Capturas em `evidencias\etapa07-1-prompt19\capturas` (14 arquivos, sem token nem senha).

### 28.6 Revisão técnica interna (leitura, subagente que **não** implementou; **não** é auditoria independente)

**Sem P1 nem P2**: a referência impede associar pessoa diferente da confirmada; a ordem autorização → orçamento → referência → trava está correta; a referência não substitui autorização; a regra do ativo está na posição certa; vias de criação de concessão classificadas. **P3 tratados:** hash do e-mail era SHA-256 puro (agora **chaveado**) e o identificador viaja na referência (documentado); recusa sob a trava não auditada (agora **Denied auditado**); configuração só falhava na primeira requisição (agora **valida na subida**); lacunas de teste (unidades do protetor, Denied, instâncias). **Reservados:** base64 não canônico aceito (inofensivo: o MAC cobre os bytes); orçamento consumido na localização e na associação (coerente); **`PlatformOperatorService.SetRoleAsync`** sem a regra (decisão pendente, acima); falta teste de **outro tenant** isolado (a comparação existe no código; o teste de ator diferente a cobre indiretamente) e de corrida entre a troca e a associação (a garantia vem da conferência sob a trava). **Limitações:** análise estática; os testes B2 que usam `SetRoleAsync` diretamente passaram sem alteração (314/314). **Alterações posteriores à revisão:** só os P3 acima, os testes e a concordância de texto, **conferidos por novos testes**; sem nova revisão de leitura.

### 28.7 Alterações em arquivos de produção (comportamentais × acréscimos)

**Acréscimos isolados:** `AssociationReferenceProtector.cs` (novo), `AssociationConfirmationInvalidException`, `ValidateAssociationReference`, opções `AssociationReferenceKey`/`AssociationReferenceLifetime`, DI do protetor, campo `Reference` nas respostas. **Alterações comportamentais controladas em `UserAdminService.cs`:** (1) a associação passa a usar a referência (contrato alterado: `email` removido); (2) `SetRoleAsync`: o parâmetro opcional `firstAssociation` virou `confirmation` (mesma função: só a associação por referência o informa) e **ganhou a regra do ativo na primeira concessão** — **mudança de comportamento para o `PUT .../role` por identificador** (pessoa não ativa sem concessão na organização passa de 204 para 409), exigida pela correção e pela ratificação. **Não** alterados: o restante das verificações de autorização, abrangência, permissões efetivas, credenciais, sessões, admissão, licenciamento, Embedded, persistência/entrega da auditoria; **sem migration, tabela, trava ou módulo novo**.

### 28.8 Situação e backlog

**E071-18-01 e E071-18-02: CORRIGIDOS PELO IMPLEMENTADOR — AGUARDAM REAUDITORIA INDEPENDENTE** (Prompt 20). O B3 **não** é declarado aprovado independentemente; a 07.1 segue aberta. BL-38, BL-58, BL-60, BL-61 e BL-63 **não encerrados**; **BL-64** (E071-18-03) novo; ressalvas não impeditivas e gates das subetapas futuras preservados. **Riscos:** configuração obrigatória da chave com várias instâncias; limitador por instância; as correções finais (hash chaveado, Denied, validação na subida, texto) não foram reverificadas no navegador; decisão pendente sobre o contrato do operador da plataforma. *(Atualização de 09/12/2026: E071-18-01 e E071-18-02 **aprovados independentemente** no Prompt 20; operador da plataforma: Alternativa A ratificada; ver §29.)*


---

## 29. Reauditoria do Prompt 20, validação automatizada completa e preparação da homologação (Prompt 21, 09/12/2026)

**Autorização.** Em 09/12/2026 o proprietário autorizou a validação automatizada completa da 07.1 e a preparação do ambiente e do roteiro de homologação funcional, **sem ampliar o escopo**. Nenhum código, teste, contrato, migration ou configuração do produto foi alterado nesta rodada; só documentação e artefatos fora do repositório.

### 29.1 Integridade inicial

Worktree `C:\Projetos\ferramentas\worktrees\ia.bimeta-embedded`, branch `feature/v1-embedded`, HEAD `f11f314`, 71 modificados, 39 não rastreados, stage vazio. Manifesto auditado `manifesto-etapa07-b3-associacao-correcoes.txt` **recalculado integralmente e idêntico** (1.684 arquivos, SHA-256 `c2d3a3c78cd2592e93887389ea74aeb6d0b5965f4cf0e7f324fa1d9ca75489c7`).

### 29.2 Validação automatizada completa (executada diretamente; PostgreSQL real `iabimeta_test`; dados sintéticos)

Script `C:\Projetos\ferramentas\homologacao-etapa07-1\validacao-completa\rodar.ps1` (derivado do `rodar.ps1` da validação definitiva da Etapa 06): **um** build da solução; unitários e arquitetura com `--no-build`, 4 projetos simultâneos (sem banco), em paralelo ao frontend; **integração sozinha** depois (sem carga paralela, por causa da sensibilidade a carga já registrada). Logs e TRX preservados na mesma pasta.

| Conjunto | Aprovados | Reprovados | Ignorados | Tempo |
|---|---|---|---|---|
| Build da solução .NET | 0 avisos, 0 erros | — | — | 1 min 09 s |
| Unitários (17 projetos) | 3.862 | 0 | 0 | 55 s (parede, paralelo) |
| Arquitetura | 110 | 0 | 0 | (incluído acima) |
| Integração (PostgreSQL real) | 2.745 | **2** | 15 | 50 min 18 s |
| Frontend `tsc --noEmit` | ok | — | — | 4 s |
| Frontend build de produção (`tsc` + `vite build`) | ok (aviso de tamanho de chunk, preexistente) | — | — | 6 s |
| Frontend vitest (46 arquivos) | 692 | 0 | 0 | 1 min 03 s |
| **Total (sem sobreposição)** | **7.409** | **2** | **15** | parede total 52 min 45 s |

Unitários por projeto: Anthropic 94, Ollama 106, OpenAI 98, WhatsApp 419, Agents 908, AiGateway 197, Audit 33, Capabilities 305, Channels 162, ContactCenter 172, Conversations 532, **Identity 435**, Knowledge 24, Messaging 44, SharedKernel 112, Tenancy 161, Workflows 60.

**Reprovações (2) — BL-25, intermitência preexistente, não regressão:** `EmbeddedHardeningApiTests.O_exchange_recusa_corpo_acima_do_teto_com_ou_sem_content_length_sem_virar_500` (`/embed/v1/exchange`, `semContentLength` False e True). **Pela primeira vez a exceção foi preservada** (TRX): `HttpRequestException` → `IOException` → `SocketException` "Foi forçado o cancelamento de uma conexão existente pelo host remoto", no `SendAsync` do cliente (linha 454) — o servidor (Kestrel em loopback) encerrou a conexão enquanto o cliente ainda enviava ~200 KB; **não houve resposta HTTP 500**. Isso é compatível com a hipótese registrada no BL-25 (recusa precoce do corpo × leitura da resposta), agora com evidência, mas a **causa raiz não está demonstrada**. Diagnóstico proporcional: a classe inteira foi reexecutada **isoladamente 3 vezes: 58/58 nas três** (`diagnostico-BL25\`). Ocorrências registradas: 19/11 e 30/11 (integração completa das ratificações da Etapa 06) e agora. Classificação: **intermitência de teste/transporte preexistente**; a rota é do Identity/Embedded e a falha ocorre na leitura do corpo antes de qualquer regra de negócio. **Não declarada resolvida; nenhum teste alterado.**

**Ignorados (15), identificados individualmente — BL-44, mesmos da Etapa 06:**
- 12 de `Knowledge.PgvectorStoreTests` (exigem PostgreSQL com pgvector: `IABIMETA_TEST_PGVECTOR_CONNECTION`; pendentes para a VM): `Migration_cria_a_extensao_e_a_tabela`, `Ciclo_completo_sincroniza_reserva_grava_e_busca_por_cosseno`, `Sync_remove_o_que_saiu_da_publicacao`, `Sync_repetido_reaproveita_vetor_e_so_recoloca_o_texto_alterado`, `Troca_de_modelo_recoloca_na_fila_e_o_modelo_antigo_nao_e_buscado`, `Gravar_vetor_de_texto_que_mudou_e_rejeitado`, `Adiar_libera_a_reserva_sem_gastar_tentativa_e_o_texto_volta_depois_do_adiamento`, `Falha_com_nova_tentativa_adia_e_sem_nova_tentativa_fica_falha`, `Duas_reservas_simultaneas_nunca_pegam_o_mesmo_texto`, `Busca_nunca_atravessa_tenants`, `Busca_filtra_idioma_e_elegibilidade_de_resposta_automatica`, `Restricao_do_banco_recusa_pronto_sem_vetor`.
- 3 de `Knowledge.QualidadeSemanticaOllamaTests` (exigem servidor Ollama real): `O_modelo_devolve_vetores_normalizados_na_dimensao_1024_e_de_forma_repetivel`, `Precisao_no_limiar_padrao_tem_zero_falsos_positivos_e_o_relatorio_recomenda_o_limiar`, `A_latencia_da_consulta_em_CPU_fica_dentro_do_orcamento_da_resposta_direta`.

**Comparação com a validação definitiva da Etapa 06 (05/12/2026), pelos logs originais** (`homologacao-etapa06-auto\validacao-definitiva`): unitários 3.798 → 3.862 (**+64**, todos no Identity: 371 → 435); arquitetura 92 → 110 (+18); integração 2.440 → 2.745 aprovados (+305), ignorados 15 → 15; frontend 634 → 692 (+58). Demais projetos idênticos. **Imprecisão documental encontrada:** o total registrado para a Etapa 06 (**7.004**, com "unitários 3.838") não confere com a soma dos próprios logs por projeto (**3.798** unitários; total **6.964**); a diferença de 40 está só no somatório textual — os logs e o resultado (0 reprovados) não mudam. O número histórico é preservado nos documentos com esta nota. Diferença das 2 reprovações: a definitiva da Etapa 06 não teve a ocorrência do BL-25; a integração completa de 30/11 teve.

**Classificação: APROVADA COM RESSALVAS NÃO IMPEDITIVAS** (única ressalva nova de execução: recorrência do BL-25; ressalvas conhecidas preservadas).

### 29.3 Ambiente de homologação (isolado e descartável; preparado, **não homologado**)

Pasta `C:\Projetos\ferramentas\homologacao-etapa07-1\ambiente\` (fora do repositório): cluster PostgreSQL 17 **próprio** (`pgdata`, porta 5434, só 127.0.0.1, senha gerada em `segredos\`), banco `iabimeta_homolog071`; Api em http://localhost:5255 e Worker com os **binários da validação** (copiados, sem recompilar); frontend = **build de produção** servido pelo `vite preview` em **http://localhost:5273** (configuração própria, sem alterar o `vite.config.ts`); `Identity:AssociationReferenceKey` configurada por variável de ambiente (como exige a implantação multi-instância). Scripts `Preparar-`, `Iniciar-`, `Parar-` (só os PIDs deste ambiente; `-SoWorker`), `Status-Ambiente.ps1` e `Carregar-Empresas.ps1`. **Provas:** Api e Worker com conexões **somente** na 5434 (nenhuma na 5433); comando `status --api-url` da versão validada: banco `iabimeta_homolog071`, 8 módulos em dia, Api 200, **Worker ativo** (última atividade há 0 s), outboxes sem eventos parados; `identity.audit_outbox` vazia após a carga (eventos entregues pelo Worker). **Não tocados:** PostgreSQL 5432/5433, `iabimeta_dev`/`iabimeta_test` (este só pelos testes, como sempre), ambientes de demonstração (5155/5173), user-secrets e worktree. Empresas fictícias: `hf-pequena` (1 organização, 3 vagas livres), `hf-media` (2 organizações; ativa, pendente e inativa; **vagas cheias**), `hf-grande` (3 organizações, unidades, setores, setor compartilhado, administradores restritos a unidade e a setor). O passo "IA do tenant" do `provision` foi recusado (modelo fora do catálogo dos user-secrets), **esperado e inofensivo**: sem IA e sem chave nenhuma chamada externa é possível. Verificação de fumaça no navegador (Bruno, `hf-media`): login, painel "Sem vagas disponíveis", diálogo "Cadastrar usuário" por e-mail — cancelado sem gravar. Roteiro: [HOMOLOGACAO-FUNCIONAL-ETAPA-07-1.md](HOMOLOGACAO-FUNCIONAL-ETAPA-07-1.md) (HF-01 a HF-05 complementados, ~30 min).

### 29.4 Decisões e ressalvas consolidadas (09/12/2026)

| Item | Registro |
|---|---|
| E071-18-01 e E071-18-02 | **Aprovados independentemente** na reauditoria do Prompt 20 |
| Parecer do Prompt 20 | **FAVORÁVEL COM RESSALVAS NÃO IMPEDITIVAS**; B1, B2 e B3 tecnicamente aprovados no escopo das auditorias realizadas |
| Operador da plataforma | **Alternativa A ratificada pelo proprietário:** `PlatformOperatorService.SetRoleAsync` permanece como está, **fora** da regra "só pessoa ativa" |
| Associação × provisionamento | **Associação organizacional** = primeira concessão de pessoa existente a **outra organização do mesmo tenant**, por administrador do tenant/organização (`SetRoleAsync`; exige pessoa **ativa**, confirmação, motivo, autoridade sob a trava, sem nova vaga). **Provisionamento pelo operador** = ato da **plataforma BImeta** sobre a empresa (`PlatformPermissionManage`; concessão de tenant, administrador inicial, ingresso), outro contrato, outra trilha; não é associação e não herda a regra |
| Referência de associação | **Assinada (HMAC-SHA256), não cifrada.** Integridade e autenticidade sem a chave; **sem confidencialidade** do conteúdo (identificadores, validade, hash chaveado do e-mail); nunca o e-mail em claro; não é autorização. A palavra "opaca" nos registros anteriores e no comentário do código significa só "não forjável"; o código **não** foi alterado |
| Chave entre instâncias | Com mais de uma instância, a **mesma** `Identity:AssociationReferenceKey` deve ser distribuída de forma **segura** (cofre/variável de ambiente, nunca arquivo versionado) e **compartilhada**; sem ela, a associação por outra instância é recusada (falha segura) |
| BL-64 | **Condição de reavaliação anterior à implantação multi-instância e à exposição pública** (junto do BL-28) |

### 29.5 Ressalvas preservadas

Sender, mídia, Embedded (incluindo **BL-25**), Worker, pgvector e Ollama (BL-44); e-mail de login concorrente; auditoria direta dos mapeamentos; PBKDF2 no resgate; barreiras globais em outros módulos; `Denied` com falha de auditoria produzindo 500; janelas Identity×Tenancy; associação de pessoa pendente e rótulo "Mudança de função" (decisões não tomadas); descoberta geral de usuários proibida; E07-01 a E07-09, R02-01 a R02-06 e G01 a G08 com seus gates.

### 29.6 Backlog — proposta de tratamento (**nenhum item encerrado nesta rodada**)

| Item | Critério de fechamento (§9/§10) | Evidência | Proposta |
|---|---|---|---|
| **BL-38** | TC-01..07 e TC-18 aprovados; limitação provisória removida só depois | B2 aprovado independentemente (Prompts 14/20); `AdministracaoDescentralizadaB2*` e `AssociacaoDescentralizadaApiTests` na suíte completa sem falha | **Encerrar**, após a homologação HF-02/HF-03 |
| **BL-58** | TC-08 (revogação de sessões revalidada sob a trava) | B1 aprovado; testes na suíte completa sem falha | **Encerrar** |
| **BL-60** | TC-09/TC-14 para as operações de **usuário** do Identity | B1 aprovado; `AtomicidadeDaAuditoriaDeConfirmacaoTests`, `CredencialAtomicaComAuditoriaDuravelTests` sem falha; entrega pelo Worker observada no ambiente | **Encerrar a parcela da 07.1**; manter aberta a parcela de outros módulos e dos `Denied` diretos |
| **BL-61** (parcela 07.1) | Tela de auditoria de usuários com motivo seguro; catálogo único de motivos; teste de tela | B3 aprovado; frontend 692/692; `MotivosDeAuditoriaEDeCatalogoApiTests` sem falha | **Encerrar a parcela da 07.1**; manter: nomes de canal nas ativações (07.3), UI-08 no `App`, paginação/indicadores da auditoria |
| **BL-63** | Confirmar o processamento efetivo do Worker com `status` | `status` (09/12): Worker **ativo**, última atividade 0 s; `identity.audit_outbox` esvaziada | **Encerrar** após o passo H do roteiro (Worker parado → pendente; religado → entregue) |
| **BL-64** | — | — | **Manter aberto** (condição do §29.4) |

### 29.7 Integridade final

Arquivos de **código e testes** idênticos à versão auditada (comparação do manifesto final com o de 1.684 arquivos restrita a `backend/`, `frontend/`, `tests/` e `tools/`: **nenhuma diferença**). Diferenças **exclusivamente documentais**: os 7 documentos com o bloco de situação vigente, este plano (§28 com duas notas de precisão e esta §29), `HISTORICO-DECISOES.md`, `REGRAS-DE-NEGOCIO.md`, `EMBEDDED-BACKLOG.md`, `CLAUDE.md` e o novo `HOMOLOGACAO-FUNCIONAL-ETAPA-07-1.md`. Manifesto final em `C:\Projetos\ferramentas\homologacao-etapa07-1\manifesto-etapa07-1-validacao-homologacao.txt` (identificação no `.info.txt` ao lado). Sem stage, commit, push ou merge.

## 30. Homologação assistida (Prompt 22) e ajustes finais de interface (Prompt 23, 09/12/2026)

**Autorização.** Em 09/12/2026 o proprietário autorizou expressamente os ajustes pontuais de interface identificados na homologação assistida, **só no frontend, nos testes de frontend e na documentação**, sem ampliar o escopo da 07.1. Backend, contratos, migrations, endpoints e testes .NET **não foram alterados**; a suíte de integração .NET **não foi repetida** (backend inalterado).

### 30.1 Homologação assistida (Prompt 22) — resumo

Executada pelo implementador no ambiente isolado do §29.3 (dados sintéticos), com 48 capturas sem credenciais: cadastro e primeiro acesso, administração descentralizada por unidade e por setor, associação, vagas, perfis/permissões/abrangência, situação cadastral, revogação de sessões, desativação/reativação, auditoria e motivos, responsividade (1440/1024/800/390 px, navegador emulado) e entrega de eventos pelo Worker. **Nenhum bloqueio funcional ou de segurança**; quatro ressalvas de interface (P3): HOM-071-01 a 03 e a coluna "Personalizado" (aqui HOM-071-04). Registro: `C:\Projetos\ferramentas\homologacao-etapa07-1\homologacao-assistida\RESULTADO-HOMOLOGACAO-ASSISTIDA-07-1.md`. **A avaliação do implementador não é a aprovação funcional do proprietário.**

### 30.2 Ajustes (Prompt 23)

| Ajuste | Causa | Correção (frontend) | Prova |
|---|---|---|---|
| **HOM-071-01** — pré-seleção de vínculos | O seletor deduzia a pré-seleção pelas listas de estrutura ("uma unidade e nenhum setor direto" → a unidade). Para quem é restrito a um **setor**, o servidor devolve também a unidade-mãe, e a **unidade inteira** era pré-selecionada (403 genérico no envio) | A pré-seleção passa a vir **só** dos vínculos oficiais de quem opera (`GET /users/{id}/structure-links`, leitura existente): com **um** vínculo na organização, ainda ativo nas listas, ele é copiado como está (unidade **e** setor); sem a leitura ou com mais de um, nada é pré-selecionado e o envio continua bloqueado. Aplica-se ao cadastro, à associação e ao vínculo a outra organização | 3 testes (`UsuariosB3.test.tsx`); navegador: Otavio (setor Coleta) recebe "Unidade Filial Centro · Setor Coleta" e o cadastro é aceito (201) |
| **HOM-071-02** — descrição na auditoria | `identity.user.permission.reset.confirmed` (e `identity.user.role.revoke.confirmed`, mesma família) não tinham rótulo no mapa existente | Rótulos acrescentados ao mapa `ROTULO_DA_OPERACAO_DE_USUARIO`: "Permissões restauradas ao perfil (confirmação)" e "Acesso à organização revogado (confirmação)" | Teste do rótulo; navegador: restauração da Beatriz aparece com a descrição e o motivo "Redução de acesso" |
| **HOM-071-03** — coluna Abrangência | O contrato da lista não traz unidades nem setores; a coluna mostrava só o nome da organização, lido como abrangência integral | A lista lê os vínculos de cada usuário da página pela rota existente e mostra: "Empresa inteira"; "Org (organização inteira)" só com a leitura feita e a organização legível; "Org: 1 unidade" / "Org: 1 setor"; "Org: N vínculos (x unidades, y setores)"; e "Org (abrangência no detalhe)" quando a informação está **indisponível** (carregando, falha ou organização sem `UserRead` para quem consulta — o servidor filtra os vínculos por essas organizações) | 5 testes; navegador nos três papéis (administrador geral, restrita a unidade/setor, administrador de outra organização) |
| **HOM-071-04** — coluna Personalizado | O servidor já calcula `customized` (existência de ajuste individual) corretamente; a interface **não relia a lista** depois de conceder/retirar/remover permissão (só depois de restaurar) | A lista é relida após cada ajuste individual; a indicação continua sendo o dado do servidor (sem cálculo paralelo) | Teste que falha com o código anterior e passa com o novo; navegador: "Não" → "Sim" logo após o 204, e "Sim" → "Não" após restaurar |

**Arquivos alterados (7, só frontend):** `components/estrutura/SeletorDeVinculos.tsx`, `components/NovoUsuario.tsx`, `components/AssociarPessoa.tsx`, `components/UsuarioDetalhe.tsx`, `components/UsuariosConfig.tsx`, `usuarios.ts` e `components/UsuariosB3.test.tsx` (1 teste reescrito para a nova regra de pré-seleção, 2 testes atualizados para os novos textos/rotas e 7 testes novos). Backup prévio em `C:\Projetos\ferramentas\backups\ia.bimeta\pre-prompt23-20261209`.

### 30.3 Validação proporcional

| Verificação | Resultado |
|---|---|
| `tsc --noEmit` | ok |
| Build de produção (`tsc` + `vite build`) | ok (aviso de tamanho de chunk, preexistente) |
| Testes direcionados (`UsuariosB3`, `UsuariosConfig`, `estrutura`) | aprovados |
| Suíte de frontend completa (regressão; 46 arquivos) | **699/699** (eram 692; +7 novos) |
| Navegador (Edge headless no ambiente de homologação, novo build) | os quatro pontos conferidos; 390 px sem rolagem horizontal; capturas `P23-*.jpg` |
| Suíte .NET | **não repetida** (backend inalterado; ver §30.5) |

### 30.4 Limitações remanescentes

- A coluna "Abrangência" faz **uma leitura por usuário da página** (até 20); nomes de unidades e setores continuam no detalhe. Proposta futura: resumo de vínculos no contrato da lista (**BL-65**), sem alteração do backend nesta etapa.
- A ficha ainda **oferece ações que o servidor recusa** ao administrador local (o servidor bloqueia corretamente): melhoria registrada no **BL-65**, sem duplicar no frontend as regras de autorização.
- A pré-seleção do HOM-071-01 depende da leitura dos próprios vínculos; se ela falhar, nada é pré-selecionado (comportamento seguro, exige escolha manual).
- Editar nome/e-mail no detalhe também não relê a lista (comportamento anterior, fora do escopo deste ajuste).
- Responsividade conferida em navegador emulado; a conferência visual em monitor real é do proprietário.

### 30.5 Integridade e backlog

Arquivos de **backend e testes .NET** idênticos à versão auditada (comparação do manifesto final com o de 1.685 arquivos: diferenças só em `frontend/src` e em documentos). **Propostas de encerramento mantidas** (decisão do proprietário; nada encerrado): BL-38, BL-58, BL-63 e as parcelas da 07.1 do BL-60 e do BL-61 (a ressalva de rótulo do BL-61 foi tratada pelo HOM-071-02). **Novo BL-65.** BL-25, BL-28, BL-44 e BL-64 preservados, com as demais ressalvas do §29.5. A 07.1 **continua formalmente aberta** até a homologação funcional do proprietário e a autorização expressa do commit.

## 31. Encerramento definitivo da Etapa 07.1 (Prompt 24, 09/12/2026)

**Aprovação expressa do proprietário (09/12/2026):** homologação funcional da 07.1, considerando as evidências apresentadas e as ressalvas não impeditivas; encerramento formal da 07.1; consolidação da documentação; commit definitivo na branch `feature/v1-embedded`. **Não autorizados:** push, merge, publicação em produção e implementação da 07.2.

### 31.1 Registro do encerramento

| Item | Situação |
|---|---|
| B1 — fundação de segurança (revalidação da autoridade sob a trava, auditoria de usuário pela outbox na mesma transação, credencial atômica) | **Concluído** |
| B2 — administração descentralizada (admissão e concessão com vínculos na mesma transação, abrangência por unidade e setor, ganhos estruturais) | **Concluído** |
| B3 — interface (cadastro simplificado, ficha, permissões individuais com motivo, catálogo oficial de motivos, auditoria de usuários) e DE-E07-A04 (associação por e-mail completo, referência assinada) | **Concluído** |
| Auditorias independentes | Aprovadas; reauditoria do Prompt 20 **FAVORÁVEL COM RESSALVAS NÃO IMPEDITIVAS** (E071-18-01 e E071-18-02 aprovados; E071-18-03 → BL-64) |
| Validação automatizada | Prompt 21 (§29.2) e frontend do Prompt 23 (§30.3) |
| Homologação assistida | Prompt 22 (§30.1), sem bloqueio funcional ou de segurança |
| Achados de interface HOM-071-01 a 04 | **Corrigidos** no Prompt 23 (§30.2), só frontend |
| Aprovação do proprietário | **Expressa, 09/12/2026** |
| **Etapa 07.1** | **ENCERRADA em 09/12/2026** |

### 31.2 Resultados consolidados (sem nova execução)

| Conjunto | Aprovados | Origem |
|---|---|---|
| Unitários .NET (17 projetos) | 3.862 | Prompt 21 |
| Arquitetura | 110 | Prompt 21 |
| Integração (PostgreSQL real) | 2.745 (+ 2 reprovações intermitentes do **BL-25**, + 15 ignorados do **BL-44**) | Prompt 21 |
| Frontend (vitest, 46 arquivos) | 699 | Prompt 23 |
| **Total consolidado** | **7.416 aprovados**, 2 intermitentes (BL-25), 15 ignorados (BL-44) | — |

Os resultados .NET correspondem à versão **anterior** aos ajustes finais, que foram **exclusivamente de frontend**; o backend e os testes .NET estão **idênticos** à versão validada (manifestos do §29.7 e do §30.5). As duas falhas do BL-25 **não estão resolvidas** (causa raiz não demonstrada).

### 31.3 Backlog

**Encerrados:** BL-38 (com DE-E06-017), BL-58, BL-63; **parcelas da 07.1** do BL-60 e do BL-61. **Preservados abertos:** BL-25, BL-28, BL-44, BL-64, BL-65; partes remanescentes do BL-60 (outros módulos, `Denied` diretos, operações não migradas justificadas no §19) e do BL-61 (nomes de canal nas ativações, 07.3; UI-08 no `App`; paginação e indicadores da auditoria); E07-01 a E07-09, R02-01 a R02-06, G01 a G08 e as demais condições das etapas futuras. Ressalvas não impeditivas do §29.5 preservadas.

### 31.4 Resumo de continuidade para o planejamento da 07.2

**Funcionalidades já implementadas (07.1):** cadastro simplificado com vaga e token de primeiro acesso; associação de pessoa existente por e-mail completo, sem nova vaga; administração descentralizada por organização, unidade e setor, com vínculos gravados na mesma transação; perfis e permissões individuais com motivo e confirmação; situação cadastral, desativação/reativação e revogação de sessões; auditoria de usuários com motivo seguro, pela outbox entregue pelo Worker; limite contratado de usuários (`tenant-users --max`) aplicado na admissão; interface responsiva em Configurações → Usuários.

**Decisões empresariais aprovadas que orientam a 07.2:** licenciamento progressivo cumulativo por faixas (DE-E07-014; mecanismo DE-E07-014.1 a 014.17 registrado em 06/12/2026: preço marginal, tabelas versionadas e imutáveis, reajustes simulados e confirmados, uma condição especial por vez); gestão comercial completa antecipada da Etapa 12 para a 07 (financeiro segue na 12); diretrizes G01 a G08 ratificadas (inclui G05: redução com ocupação acima do novo limite é **bloqueada**, preservando contrato e limite); Alternativa A do operador da plataforma.

**Dependências (entrada, PROPOSTAS §13.2):**
- **07.2A:** 07.1 encerrada (**cumprido**); **PA ratificada**; **formato monetário e arredondamento aprovados**; sem valores reais no código (PI-06 só como fixture sintética).
- **07.2B:** 07.2A encerrada; **PB ratificada**; migração de suspensos ensaiada em banco descartável; emenda D-01 ratificada; correções **E07-01, E07-02 e E07-03** (e E07-04, se houver acesso comercial restrito) feitas e testadas; migração **E07-08** ensaiada.
- A **07.3** depende só da 07.1 (07.2 não é pré-requisito) e da ratificação da PC.

**Pendências técnicas relevantes:** E07-01 a E07-04 e E07-08 (antes da 07.2B); R02-01 a R02-03 (protocolo de leitura Identity×Tenancy, classificação do legado); BL-25; BL-64 antes de várias instâncias e da exposição pública; BL-28 antes da exposição pública.

**Decisões ainda necessárias:** ratificar **PA** (fronteira e persistência comercial, atomicidade com vagas) e, para a 07.2B, **PB** (bloqueio operacional por causas independentes); aprovar o **formato monetário e o arredondamento**; PI-06 (valores reais) só para uso comercial real; PI-14 até a 07.2B; associar pessoa **pendente** de primeiro acesso e rótulo "Mudança de função" na associação (pendentes da 07.1, não impeditivos).

**Próximos passos recomendados:** (1) ratificar PA e aprovar formato monetário/arredondamento; (2) plano detalhado da 07.2A (contratos, persistência, matriz de permissões, testes de aritmética com fixtures sintéticas) para aprovação; (3) planejar em paralelo as correções E07-01 a E07-03 e o ensaio E07-08, gates da 07.2B; (4) só então autorizar o início da 07.2A. **A 07.2 não foi iniciada.**

### 31.5 Integridade e commit

Integridade inicial conferida: manifesto recalculado **idêntico** a `manifesto-etapa07-1-ajustes-interface.txt` (1.685 arquivos, SHA-256 `1ad20b66…8e6b`). Commit definitivo na `feature/v1-embedded` com o código, os testes e a documentação da Etapa 07.1 e da consolidação documental da Etapa 07; manifesto final e hash do commit no relatório de entrega e em `C:\Projetos\ferramentas\homologacao-etapa07-1\`.
