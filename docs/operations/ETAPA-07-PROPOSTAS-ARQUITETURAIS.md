# Etapa 07 — Propostas arquiteturais (PROPOSTAS, nenhuma aceita)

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


**Data:** 06/12/2026 (Prompt 02 do proprietário). **Natureza:** planejamento. **Nada aqui é decisão aprovada, ADR aceito, código ou migration.** As propostas abaixo são **RT** (recomendação técnica) e dependem de ratificação expressa. Complementa [ETAPA-07-USUARIOS-LICENCIAMENTO-ATENDIMENTO.md](ETAPA-07-USUARIOS-LICENCIAMENTO-ATENDIMENTO.md) (decisões empresariais, divergências D-01 a D-12, plano).

**Revisão 2 (06/12/2026) — ajustes após a auditoria independente 01 (Codex; HEAD auditado `f11f314`; achados E07-01 a E07-09).** Revisão **exclusivamente documental**: ajusta as propostas; **não corrige código, não cria ADR e não promove nada a decisão aceita**. Nos achados que descrevem **defeito do código atual** (E07-01 e E07-02), o defeito **continua pendente de correção de código e de testes**: corrigir o texto não o resolve. Matriz dos achados: **§19**. Seções novas ou reescritas: §2.1 (lacuna), §3.3, §4.6, §4.8, §5.4 a §5.9, §6.2, §6.4 (ordem de travas), §6.8, §7.1, §8.1, §9 (F7, F11 a F14), §12, §13.4, §14, §16, §17, §18, §19. **Regra de leitura:** onde esta revisão e o texto anterior divergirem, vale esta revisão.

**Revisão 3 (06/12/2026) — consolidação após a auditoria independente 01 e as oito aprovações do proprietário (DE-E07-G01 a G08; Prompt 03).** Também **exclusivamente documental**. Registra as decisões (registro integral em [ETAPA-07-USUARIOS-LICENCIAMENTO-ATENDIMENTO.md](ETAPA-07-USUARIOS-LICENCIAMENTO-ATENDIMENTO.md) §20), acrescenta o **bloqueio comercial preventivo (§5.10)** e fecha a matriz dos achados (§20), a preparação da 07.1 (§21) e as pendências por subetapa (§22). **Diretriz arquitetural ratificada pelo proprietário não equivale à aprovação técnica definitiva do detalhamento**, que aguarda a reauditoria do Codex; **nenhum ADR foi promovido a Aceito**; **nenhum achado foi declarado resolvido**; E07-01 e E07-02 seguem sendo defeitos do código atual. Onde a revisão 3 e as anteriores divergirem, vale a revisão 3.

**Revisão 4 (06/12/2026) — registro da Auditoria 02 e planejamento da 07.1 (Prompt 04).** Também **exclusivamente documental**. Registra os dois pareceres da segunda auditoria independente do Codex e os seis novos achados (**R02-01 a R02-06**, §23), corrige a matriz de travas e a descrição das modalidades Embedded (R02-05 e R02-06) e remete o plano detalhado da 07.1 ao documento [ETAPA-07-1-PLANO-DETALHADO.md](ETAPA-07-1-PLANO-DETALHADO.md). **Os G01 a G08 são preservados**; a localização do gate composto fica **pendente para a 07.2B**; **nenhum ADR foi promovido, nenhum achado foi encerrado e a implementação continua não autorizada.** Onde a revisão 4 e as anteriores divergirem, vale a revisão 4.

**Método e limites.** Levantamento **somente por leitura estática** do código do worktree `feature/v1-embedded` (HEAD `f11f314`) em 06/12/2026. **Nada foi executado, compilado ou testado.** O que não foi lido está na seção 3.3. Números de ADR não foram atribuídos: serão reservados na ratificação.

**Consolidação por responsabilidade (3 propostas de ADR, em vez de 6):**

| Proposta | Responsabilidade | Cobre | Subetapas |
|---|---|---|---|
| **PA** | Domínio comercial: fronteira, persistência e atomicidade com vagas | D-01, D-05 | 07.2A, 07.2B (e planejamento prévio à 07.1) |
| **PB** | Bloqueio operacional do tenant por causas independentes | D-02 | 07.2B (migração antes) |
| **PC** | Atendimento: distribuição, equipes, capacidade, presença e recuperação em lote | D-06, D-07, D-08, C10 | 07.3 a 07.5 |

Anexos (sem ADR próprio): terminologia (§1), parâmetros operacionais (§10), ambientes (§11), fórmulas de SLA (§12).

---

## 1. Terminologia (D-04) — quatro conceitos distintos

| Conceito | Significado | Onde vive | Nome proposto na interface | Contrato técnico |
|---|---|---|---|---|
| **Situação cadastral** | Usuário ativo, inativo, pendente; e "cadastro habilitado" do tenant (ADR 0042 §3) | Identity | "Ativo/Inativo/Pendente"; "Cadastro de usuários habilitado" | **Sem alteração** (`RegistrationEnabled`, status do usuário) |
| **Atendimento humano** | Usuário **habilitado para atendimento** (C01) | ContactCenter (proposto, §6.5) | "Habilitado para atendimento" | Novo, aditivo |
| **Supervisão operacional** | Permissões `QueueSupervise` e as adicionais de D01, **restritas às filas e à abrangência** | Identity (permissões) + ContactCenter (participação como supervisor) | "Supervisor da fila" | Sem alteração; novas permissões só aditivas |
| **Disponibilidade operacional** | Disponível, Em pausa, Indisponível, Desconectado; "capacidade atingida" e "fora do horário" são **calculadas** | ContactCenter (`agent_presences`) | idem C06 | `Status` 1/2/3 preservados (3 = Indisponível na interface); **Desconectado = valor novo 4** |

Regra: nenhuma interface ou rota usa "habilitação" sem qualificar qual das duas.

---

## 2. Localização dos componentes existentes (evidência)

Caminhos relativos a `backend/`. Fonte: leitura estática (subagente) e conferência dos pontos críticos.

| Tema | Componente | Local |
|---|---|---|
| Porta do gate de tenant | `ITenantOperationGate`, `TenantOperationState(IsOperational, OperationalSince)`; dependência **opcional** dos módulos, **falha fechada** | `building-blocks/IaBimeta.SharedKernel/TenantOperationGate.cs:9,18-21` |
| Implementação | só `TenantStatus.Active` é operacional; sem cache; `OperationalSince = ReactivatedAt` | `modules/tenancy/.../Application/TenantOperationGate.cs:20-27` |
| Estado | `Active=1, Suspended=2, Provisioning=3`; `tenants.status`, `suspended_at`, `reactivated_at`; `tenant_status_changes` (motivo 5–500, operador, instante; `LegalRecord`) | `Tenant.cs:56-82,209-262`; `TenantConfiguration.cs:20-54`; `RetentionInventory.cs:90` |
| Escrita | `POST /platform/companies/{slug}/suspend` e `/reactivate`; suspende → revoga todas as sessões → audita | `host/IaBimeta.Api/Platform/PlatformEndpoints.cs:92-96`; `PlatformCompanyService.cs:260-282` |
| Caminho legado | `Tenant.Suspend()`/`Reactivate()` **sem motivo e sem `reactivated_at`** — só testes o chamam (conferir) | `TenantRegistrationService.cs:47-70`; testes de API |
| Trava de vagas | `identity.user-admission|{tenant}` (`pg_advisory_xact_lock`), reentrante, falha fechada | `SharedKernel/UserAdmissionLock.cs:10-14`; `UserAdminStore.cs:40-67` |
| Política de vagas | `identity.tenant_user_policies` (`MaxUsers` nulo = ilimitado; `RegistrationEnabled`; sem linha = legado) | `TenantUserPolicy.cs`; migration `20261125134415` |
| Guarda de admissão | `RequireIngressAsync` / `RequireSeatForReactivationAsync` / `RequireSeatAsync`; ocupação contada **na hora, sob a trava** (sem contador) | `UserAdmissionGuard.cs`; `UserAdminStore.cs:71-87` |
| Alterar limite hoje | `PlatformCompanyService.SetLimitAsync` → `TenantUserPolicyService.ChangeAsync` → `SetPolicyAsync` (mesma trava) | `PlatformCompanyService.cs:223-252` |
| Trava estrutural | `tenancy.structure|{tenant}`: exclusiva (administração) e **compartilhada** (Conversations, ContactCenter) | `SharedKernel/StructureLock.cs:11` |
| Trava de localização | `conversations.session-location|{tenant}|{sessão}`, ordem fixa: estrutural compartilhada → localização | `SharedKernel/SessionLocationLock.cs:7-11` |
| Trava de sessão | `SELECT … FOR UPDATE` em `service_sessions` (`LockSessionAsync`) | `ConversationStore.cs:326-333` |
| Trava de item | `cc-item:{item}`: `pg_try_advisory_lock` **de sessão**, até 50×50 ms; fence token por sequence | `QueueItemRepository.cs:58-153` |
| Trava de capacidade | `cc-capacity:{fila}:{usuário}` (xact); conta `Assigned` + operações pendentes `Assign`/`TransferQueue` **na hora** | `QueueItemRepository.cs:177-209` |
| claim-next | laço otimista: lista 10 `Waiting` (prioridade DESC, entrada, id; **sem lock**), `ClaimItemAsync` por candidato; conflitos passam ao próximo | `QueueItemService.cs:388-441`, `QueueItemRepository.cs:170-175` |
| **Unicidade de item aberto por sessão** | **Índice único** `ux_queue_items_active_session` em `(tenant_id, session_id)` com `status <> 3`; **vale entre filas** (o índice não tem `queue_id`) | `QueueItemConfigurations.cs:119`; migration `20261028185413` `:132-138` |
| Um responsável por item | CHECK `ck_queue_items_assigned` ((status=2) = (assigned_user_id is not null)); `version` como token de concorrência | `QueueItemConfigurations.cs:13-67` |
| Idempotência | PK `(tenant_id, operation_id)` em `queue_operations`; índice único por operação em `queue_item_history` | `QueueItemConfigurations.cs:158-241` |
| Transição ao Conversations | `HandlingExecutor` → `IConversationGateway.TransitionAsync`; comando com `ExpectedStateVersion`, `TransitionId`, `FenceToken`, `Precondition`, `IntentStartedAt`; recusa estrutural = cancelamento definitivo | `HandlingExecutor.cs:321-408`; `HandlingContracts.cs:243-252,283` |
| Recuperação de falhas | `ContactCenterReconciliationService` a cada 30 s: `ReconcilePendingAsync` (idade mínima 30 s, lote 50, 100 tenants) | `Worker/BackgroundServices.cs:148-192`; `QueueItemService.cs:1053-1100` |
| Presença | `agent_presences(tenant,user,status 1/2/3,version,updated_at)`; **sem expiração e sem heartbeat**; só influencia a contagem de disponíveis do roteador | `RoutingConfigurations.cs:83-101`; `AgentPresenceService.cs` |
| Participação | `queue_memberships(tenant,queue,user,role 1/2)`; **equipe = conjunto de membros da fila**; não existe entidade de equipe | `ContactCenterConfigurations.cs:60-80` |
| Atenção da sessão | `RaiseSessionAttention` marca e publica `SessionAttentionRaisedV1`; **o ContactCenter não tem consumidor** (só 4 handlers) | `ServiceSession.cs:450-464`; `ConversationEventHandlers.cs:65-137` |
| Worker | `BackgroundService`s com `PeriodicTimer`, escopo de sistema por tenant; outbox com lease/fence; Agents com `FOR UPDATE SKIP LOCKED`; **sem líder único**; **não existe despachante de itens `Waiting`** | `Worker/WorkerHost.cs:63-218` |

### 2.1. Consumidores do mecanismo de suspensão (inventário completo para D-02)

| Grupo | Consumidor | Como consulta | Efeito hoje |
|---|---|---|---|
| **Identity (status direto, não o gate)** | Login (`AuthenticationService:72`); sessão a cada requisição (`SessionAuthenticator:56-67`, recusa sessão criada antes de `ReactivatedAt`); troca de ticket Embedded (`EmbeddedExchangeService:75`); HMAC de integração (`IntegrationRequestAuthenticator:73`); reset de senha (`PasswordService:219`); Platform (`PlatformCompanyService:202`, `:116-118`) | `TenantStatus.Active` | Suspenso = login inválido, 401, sem chamada de integração |
| **Identity (gate)** | `TenantStillValidAsync` (`AuthenticationService:131-185`) | gate | Revalida antes e depois de gravar a sessão |
| **Agents** | `TurnScheduler:236-240`; `TurnRunner:144-154` | gate | Não nasce turno; turno existente reenfileira 1 min sem gastar tentativa ou cancela se anterior à reativação |
| **Worker** | `AgentsServices:77,164`; `FlowServices:110` | gate por tenant | Pula tenant suspenso (cache em memória 1 min) |
| **AiGateway** | `AiGatewayService:71,111`; `AiProviderAdminService:401` | gate | Falha `tenant-suspended` sem tocar provedor, credencial ou ledger |
| **Workflows** | `FlowRouter:63,139`; `FlowRuntime:140-202`; `WorkflowsEventHandlers:21,78,130` | gate | Defer ou cancelamento (instância anterior à reativação) |
| **Channels** | `OutboundSender:138-357` | gate | `Defer(2 min)` antes de gravar intenção; pedido anterior à reativação falha de forma definitiva e visível; ponto de admissão |
| **Knowledge** | `KnowledgeInfrastructureExtensions:65`; `SemanticIndexer:50-60` | porta própria sobre o gate | Adia sem gastar tentativa |
| **Não consultam o gate de tenant** | **ContactCenter** e **Conversations** (usam só `IStructureOperationGate`); **Capabilities** (idem); Receiver/webhook e Inbox (**intencional**: recepção preservada) | — | Proteção **indireta**: sessões revogadas, login bloqueado, Worker sem IA nem envio |
| **Lacuna a registrar** | O defeito está no **ponto de efetivação**, não só no reconciliador: `ContactCenterReconciler` (`BackgroundServices.cs:12-57`), `ReconcilePendingAsync` e a transição aplicada pelo Conversations (`HandlingService`, `StructureAllowsAsync`) consultam **apenas** o gate **estrutural**, nunca o de tenant. Com o tenant suspenso, qualquer chamador que alcance o ponto (reconciliador, retomada de projeção, futuro despachante) pode aplicar **novo efeito**, e uma operação criada antes da reativação não é distinguida por corte de tenant. **Leitura de código; não testado; defeito pendente de correção de código e de testes** | — | D-13 (§3.2); correção proposta em §5.8 |

---

## 3. Evidências, alcance e lacunas desta rodada

### 3.1. Fatos novos que mudam o plano
- **D-12 resolvida na leitura:** o item aberto é **único por sessão em todo o tenant** (`ux_queue_items_active_session`), o que sustenta C03 ("uma única fila operacional atual por sessão"). A prova é a configuração EF e a migration; **ainda sem teste executado nesta rodada**.
- **Presença não expira:** a tolerância de desconexão (C06) exige **heartbeat novo** (`last_seen_at`). Hoje quem não informa vale `Offline`.
- **Não existe despachante:** o Worker nunca atribui itens `Waiting`.
- **`SessionAttentionRaised` sem consumidor:** o ADR 0007 §12 diz que o ContactCenter cria o item de atenção; isso **não está implementado**. Afeta C10 (sinalizar atendimentos de desconectados) e o `OnChattyBurst = Alert`.
- **Suspensão sem causa tipificada:** só `Suspended` + motivo textual.

### 3.2. Divergências novas
| Id | Divergência | Encaminhamento |
|---|---|---|
| **D-13** | ContactCenter (inclusive o reconciliador) e Conversations não consultam o gate de tenant no **ponto de efetivação**; um despachante novo **deve** consultá-lo | Consultar o gate **no ponto de efetivação** (§5.8) e na admissão da Capability (§5.9), além do despachante (PC); a pergunta sobre o reconciliador (PI-11) fica subsumida. **Defeito atual pendente de correção de código e de testes; não corrigir sem aprovação** |
| **D-14** | `Tenant.Suspend()`/`Reactivate()` legados não gravam `reactivated_at` nem histórico | Na PB, removê-los ou fazê-los passar pelo mecanismo de causas |
| **D-15** | Contrato e limite estão em módulos diferentes (**contextos EF separados**); "mesma transação" exige mecanismo de transação compartilhada **que não encontrei no código** | Ver PA §4.2: é o motivo da recomendação por Identity |
| **D-16** | 014.15 exige que, na suspensão comercial, **usuários especificamente autorizados** ainda acessem a área comercial, mas hoje suspensão = login inválido + sessões revogadas | PB §5.4: "sessão restrita" quando só há causa comercial |

### 3.3. Não verificado
Execução de qualquer teste ou build; frontend; `TenancyDbContextModelSnapshot`; corpo de `UserAdminStore.ChangePolicyAsync`; qual método do `UserAdmissionGuard` cada serviço chama; `EmbeddedExchangeService` além de trechos; filtros globais em `Program.cs`/`ApiHost.cs`; se `PendingWorkSource` filtra tenants suspensos; se `Agents` chama `RaiseSessionAttention`; comportamento de lock sob carga real; existência de mecanismo de transação compartilhada entre `DbContext`s (busca não encontrou). **Acrescentado na revisão 2 (E07-07), todos por leitura estática:** se o Tenancy toma `UserAdmissionLock` (o comentário da classe afirma; a busca **não** encontrou uso no Tenancy); se `BeginAndDriveAsync` conclui a trava de capacidade **antes** de `DriveAsync` (a leitura sugere que sim); se há chamada do Tenancy ao Identity sob a trava estrutural (não encontrada); como o **operador da plataforma** é relido hoje sob a trava (§4.8); quais caminhos de `QueueAccess` e `AuditedAccess` dependem só de **vínculo** (§5.4, §6.8). **Afirmações sobre navegadores (throttling de temporizadores) são conhecimento geral, não verificadas aqui.**

---

## 4. PROPOSTA PA — Domínio comercial, persistência e atomicidade (D-01 e D-05)

### 4.1. D-01 — Emenda ao ADR 0042 §3 (autocontratação)

**Regra proposta.** O ADR 0042 §3 continua valendo: **o tenant nunca altera diretamente o limite de usuários**. A emenda cria **uma única exceção estreita**: o limite só muda por uma **operação comercial autorizada** (`Contratar`, `Programar redução`, `Cancelar`, `Converter`), executada:
1. pela BImeta (permissão comercial da plataforma, 014.12); **ou**
2. por **responsável comercial autorizado do tenant** (permissão "gerenciar licenciamento", 014.11), **somente se** a política da BImeta para aquele tenant habilitar a autocontratação (014.7), o tenant estiver **regularizado** (014.14) e o teto/aprovação da política forem respeitados.

Consequências:
- **Não existe rota genérica "alterar limite" para o tenant.** Existe a operação comercial, cujo efeito sobre o limite é **derivado do contrato**, nunca informado como número solto.
- O teste que enumera as rotas do tenant (nenhuma altera o limite) passa a ter **lista permitida explícita de uma rota comercial**, com asserção de que ela exige a permissão e a política. O teste continua **negativo**: qualquer outra rota nova que mude o limite reprova.
- `SetLimitAsync` da plataforma (limite manual) **deixa de ser aceito para tenants com contrato ativo** (409 com orientação); permanece para legados sem contrato (014.14), preservando "sem linha = ilimitado".

### 4.2. D-05 — Alternativas para a localização do domínio comercial

| Alt. | Descrição | Atomicidade com o limite | Fronteiras (BOUNDARIES §10, ADR 0005) | Custo | Riscos |
|---|---|---|---|---|---|
| **A** | **Estender o Identity** (tabelas `license_*` no esquema `identity`, pastas e namespaces próprios `Licensing` dentro do Core/Infrastructure) | **Trivial**: mesmo `DbContext`, mesma transação, mesma trava `UserAdmissionLock` | Sem módulo novo nem aresta nova; **dilui a coesão do Identity** (permissões, usuários, agora contratos) | Menor | Identity cresce; extração futura exige migração de tabelas |
| **B** | **Novo módulo `Licensing`** (Contracts/Core/Infrastructure, esquema e `DbContext` próprios) | Exige que o Licensing escreva `identity.tenant_user_policies` na **mesma transação**. **Não encontrei mecanismo de transação compartilhada entre contextos** (D-15). Teria de ser criado (porta de escopo transacional do host) | Coesão ideal; **aresta Licensing→Identity e Licensing→Tenancy + ADR + teste de arquitetura**; Identity **não** depende do Licensing | Maior; **novo mecanismo transacional** | Mecanismo transacional novo é, em si, risco de "caminho paralelo"; falha parcial se mal feito |
| **C** | **Tenancy** | Mesmo problema da B (limite está no Identity) | Tenancy é cadastro da empresa; não é dono de permissões nem vagas | Médio | Mistura responsabilidades; sem ganho de atomicidade |
| **D** | Licensing separado com **consistência eventual** (contrato grava e evento aplica o limite) | **Viola 014.7** ("mesma operação transacional") | Limpa | Médio | Janela em que contrato e limite divergem; **rejeitada** |

**Recomendação (RT):** **A**, com a **disciplina de extração**: pasta/namespace `Licensing` isolados dentro do Identity, portas próprias (`ILicensingStore`), sem referência cruzada com tipos de usuário além do que a operação exige, nomes de tabela `license_*`. Justificativa: a exigência mais dura do negócio (contrato + limite + admissão atômicos) é satisfeita **sem inventar mecanismo**, e o ADR 0042 já fixou que o limite vive no Identity sob a trava. **Critério objetivo para reavaliar e extrair para B:** (i) existir mecanismo de transação compartilhada **já aprovado** por outro motivo, ou (ii) o domínio comercial ultrapassar a Etapa 07 com ciclos de vida independentes (Etapa 12). **APROVADA em 06/12/2026 (DE-E07-G01; PI-12 encerrada): alternativa A**, com separação lógica (entidades, serviços, namespaces), coordenador e vagas existentes, atomicidade e revalidação da autoridade, e **sem módulo `Licensing` nesta etapa**. A alternativa B só será reconsiderada por necessidade concreta demonstrada. A aprovação é de **diretriz**: o detalhamento aguarda a reauditoria e **nenhum ADR foi aceito**.

O administrador comercial (rotas) fica no **host/Platform**, como hoje; as permissões comerciais entram no catálogo de permissões do Identity (014.12), sem perfil fixo (PI-07).

> **09/12/2026 — DE-E07-H01:** a PA foi **ratificada exclusivamente no escopo da 07.2A**, com nove garantias (sem efeito sobre limites, sem contrato automático para legados, sem mecanismos paralelos, operações com efeito reservadas à 07.2B). Não é aprovação técnica definitiva de ADR. O subconjunto da PA usado na 07.2A e as divergências de detalhe (DV-2A-01 a 09) estão em [ETAPA-07-2A-PLANO-DETALHADO.md](ETAPA-07-2A-PLANO-DETALHADO.md) §4, §12 e §20.

### 4.3. Modelo mínimo proposto (aditivo; nomes ilustrativos)

| Tabela | Conteúdo | Notas |
|---|---|---|
| `license_price_tables`, `license_price_table_versions`, `license_price_bands` | tabela, versão **imutável após uso**, faixas sem lacuna/sobreposição | 014.4, 014.5. **Nenhum valor no código** |
| `license_contracts` | um por tenant em vigor; quantidade, tabela+versão, condição especial, vigência, estado, `row_version` | 014.1 |
| `license_contract_history` | **somente inclusão**; cada mudança (e correção) é novo registro, com data de referência, responsável, motivo, aceitação | 014.10 |
| `license_scheduled_changes` | reduções/cancelamentos programados; `effective_at`, estado (Programada, Efetivada, Cancelada, Bloqueada), chave de idempotência | 014.8, 014.16 |
| `license_trials` | experimentação: prazo, quantidade, prorrogações | 014.9 |
| `license_special_conditions` | percentual, valor fixo ou mensalidade negociada; **no máximo uma ativa** (índice único parcial) | 014.6 |
| `license_operations` | idempotência: `operation_id` único por tenant + resultado | espelha `queue_operations` |
| `license_commercial_state` | situação comercial do tenant: Legado sem contrato, Experimentação, Contratado, Gratuidade autorizada (categoria), Vencido, Cancelado | 014.14, §11 |

Valores monetários: `numeric` com escala definida e regra de arredondamento **única e testada** (a definir; cenários 8 e 18 do plano).

### 4.4. Atomicidade — operação comercial (modelo de transação único)

Toda operação que altera contrato, limite ou alteração programada executa, **em uma só transação do Identity**:

1. `RunExclusiveAsync` → `pg_advisory_xact_lock(identity.user-admission|tenant)` (a **mesma** trava; reentrante).
2. Revalida a **autoridade sob a trava** (BL-58): permissão efetiva, política de autocontratação, regularização.
3. Lê o contrato e confere `row_version` e a identidade da simulação aceita (`simulation_id`, `contract_version`): divergência → 409, nada gravado.
4. Confere conflito com alterações programadas (014.13); sem resolução expressa → 409.
5. Calcula o efeito (nova quantidade, mensalidade) a partir da **versão de tabela do contrato**.
6. Grava `license_contracts` + `license_contract_history` (+ `license_scheduled_changes` se for o caso).
7. Atualiza `identity.tenant_user_policies.MaxUsers` **no mesmo `DbContext`** (não existe "segundo contador": o limite operacional é derivado do contrato).
8. Grava a **auditoria obrigatória no outbox transacional do Identity** (`identity.audit_outbox`), **na mesma transação**; a entrega ao Audit continua assíncrona pelo `IdentityAuditDeliveryService` (padrão existente; resolve a família BL-60 para estas operações).
9. `COMMIT`. Qualquer falha em 1–8 = `ROLLBACK` integral: contrato, limite, histórico e auditoria andam juntos.

**Invariantes:** (I1) para tenant com contrato ativo, `MaxUsers = quantidade contratada vigente`; (I2) legado sem contrato mantém o limite atual; (I3) **ocupação nunca cai por efeito comercial**; (I4) existe um único mecanismo de vagas (`UserAdmissionGuard`).

### 4.5. Alterações programadas e efetivação

- **Programar** (redução, cancelamento): grava `license_scheduled_changes` e o **teto futuro**; a partir daí o `UserAdmissionGuard` considera `min(limite vigente, teto futuro)` para **admissão e reativação** (014.8). Mudança aditiva no guarda, lida sob a mesma trava.
- **Efetivar:** `LicensingScheduler` (novo `BackgroundService` no Worker, padrão `IdentityAuditDeliveryService`/`ContactCenterReconciliationService`: `PeriodicTimer`, escopo de sistema por tenant). Para cada alteração vencida: toma a **mesma trava**, relê a alteração (`Programada`? ainda vigente?), **revalida a ocupação**, aplica o §4.4 e marca `Efetivada`. Idempotente pela chave da alteração; reexecução encontra `Efetivada` e não faz nada. Várias instâncias: a trava por tenant serializa; o estado relido sob a trava impede dupla efetivação.
- **Ocupação acima do alvo na efetivação (DECIDIDO em 06/12/2026, DE-E07-G05; PI-09 encerrada, alternativa A):** a alteração **não é efetivada**, passa a `Bloqueada`, gera alerta comercial e permanece até a ocupação cair ou ser cancelada. Alternativa: efetivar mesmo assim (compatível com ADR 0043 §4, que permite limite abaixo do uso e só barra ingressos), mas contraria "respeitar ocupação" (014.8). **Decisão G05:** bloquear a efetivação; **preservar contrato e limite vigentes**; registrar a ocorrência; **notificar o responsável**; exigir **regularização expressa e auditável**; **nunca** desativar usuários nem remarcar silenciosamente; o teto futuro continua limitando admissões e reativações.
- **Cancelamento:** ao efetivar, abre a **causa comercial** de bloqueio (PB) na reconciliação; **não** exclui dados nem usuários.

### 4.6. Travas das operações de vagas e contrato

A **matriz por fase real** (caminhos existentes e acrescentados, conexão e transação, ordem, liberação e chamadas a outros contextos com trava mantida) está na **§8.1**; ela **substitui** a tabela anterior desta seção, que afirmava que a ordem "estrutural compartilhada → admissão" já era adquirida pelo coordenador atual: **nenhum caminho lido toma as duas travas** (ver §8.1.C). Regras para os caminhos novos:

1. **Operações comerciais** (contrato, limite, efetivação, cancelamento, conversão, experimentação) tomam **apenas** `identity.user-admission|{tenant}` pelo coordenador **existente** (`RunExclusiveAsync`), seguida da linha do contrato/alteração (`FOR UPDATE` ou `row_version`, redundante com a trava, que protege contra caminho que a esqueça).
2. **Nenhuma chamada a outro contexto (Tenancy) enquanto a trava é mantida:** o efeito no Tenancy é feito **depois do commit**, a partir da obrigação durável (§5.5).
3. **Cadastro local com vínculos (07.1):** o Identity **não** toma `StructureLock` hoje; a estrutura é validada por **leitura** pelos contratos do Tenancy, sob a trava de admissão. A 07.1 **não acrescenta** `StructureLock` ao Identity e **prova por teste** que nenhum caminho toma admissão e estrutural em ordem invertida (§8.1.C).

### 4.7. Cenários concorrentes (a provar com PostgreSQL real)

| # | Cenário | Resultado esperado | Garantia |
|---|---|---|---|
| C1 | Admissão × ampliação | Serializadas; admissão vê o limite antes ou depois, nunca meio-termo | trava 1 |
| C2 | Dois cliques na mesma ampliação | Uma aplicação; a repetição devolve o resultado (idempotência) | `license_operations` |
| C3 | Duas ampliações com simulações diferentes | A segunda falha por `row_version`/simulação defasada (409) | passo 3 |
| C4 | Reativação de usuário × efetivação da redução | Serializadas; reativação respeita o teto futuro | trava 1 + guarda |
| C5 | Cancelar redução × efetivá-la (Worker) | Um vence; o outro encontra o estado e não age | estado relido sob a trava |
| C6 | Duas instâncias do Worker efetivando a mesma alteração | Uma efetiva | trava 1 + estado |
| C7 | Ampliação × cancelamento programado conflitante | Exige resolução expressa; atômica | 014.13 |
| C8 | Perda de permissão entre a leitura e a trava | Operação recusada | BL-58 |
| C9 | Falha após gravar contrato, antes do limite | Nada gravado | transação única |
| C10 | `SetLimit` manual × contrato ativo | 409 | §4.1 |

### 4.8. Requisitos adicionais da PA e fundação da 07.1 (revisão 2)

**Mantém-se a alternativa A (domínio comercial dentro do Identity) como recomendação técnica a ser aprovada pelo responsável (PI-12).** Requisitos que a PA passa a explicitar:

1. **Unidade transacional.** Contrato, limite, histórico, alterações programadas, **obrigação de auditoria** e **obrigação de aplicação do bloqueio** (§5.5) são gravados na **mesma transação** do Identity; falha em qualquer passo = nada gravado.
2. **Coordenador único.** Reutiliza `IUserAdminStore.RunExclusiveAsync` (`UserAdmissionLock`, reentrante, falha fechada, R4-08). **Não** se cria segundo coordenador nem segunda chave.
3. **Autoridade original revalidada sob a trava**, inclusive a do **operador da plataforma**: (a) operação por usuário do tenant ⇒ `RefreshAuthorityAsync` (padrão existente, E06-03), permissão "gerenciar licenciamento", política de autocontratação e regularização, **relidas** sob a trava; (b) operação pela BImeta ⇒ reler o **operador** persistido (ativo, permissão comercial vigente, sessão de plataforma não revogada); permissão revogada ou operador desativado entre a leitura e a trava ⇒ recusa. **Como o operador é relido hoje não foi verificado** (§3.3): a 07.2B começa por esse levantamento.
4. **Aceitação vinculada aos termos efetivamente simulados.** O registro de aceitação grava `simulation_id`, `contract_row_version`, versão da tabela de preços, o conjunto simulado (quantidade, condição, acréscimo proporcional, nova mensalidade) e quem aceitou. Sob a trava, a operação **recalcula** e só aplica se o resultado for **idêntico** ao simulado; divergência (contrato mudou, tabela mudou, condição mudou) ⇒ 409 sem gravar. A simulação tem validade curta e configurável.
5. **Coordenação com admissão e reativação de usuários.** Mesma trava; admissão e reativação leem `min(limite vigente, teto futuro)` **sob a trava**; uma ampliação confirmada é vista pela admissão seguinte; nenhuma leitura de limite fora da trava.
6. **Tenants legados preservados.** Sem linha de contrato = legado; **nenhuma migration cria contrato ou altera limite**; `SetLimitAsync` da plataforma continua só para legado (014.14).
7. **Autocontratação sem autorização genérica para alterar o limite.** Rota comercial única; a operação recebe **a quantidade contratada e a simulação aceita**, **nunca "novo limite"**; o limite é **derivado** internamente; a permissão "gerenciar licenciamento" **não** concede `SetLimitAsync`. O teste que enumera as rotas do tenant exige **conjunto não vazio**, lista permitida de **uma** rota comercial e reprova qualquer outra que altere o limite.

**Fundação da 07.1 (a fechar no plano detalhado, antes de codificar):**
- **Atomicidade:** cadastro, concessões, vínculos restritivos e **auditoria** em **uma** transação sob `RunExclusiveAsync`; auditoria no `audit_outbox` da mesma transação (hoje há caminhos com gravação direta depois do commit: BL-60); falha injetada em cada passo deixa **nada** gravado.
- **Autoridade anterior e resultante:** a autoridade do administrador é **relida sob a trava**; o **acesso resultante** do usuário-alvo (concessões + vínculos finais) é comparado com essa autoridade; nenhuma operação concede além dela. O vínculo restritivo nasce **na mesma transação** da concessão: some a "janela com a organização inteira" (BL-38).
- **Vagas:** a admissão consome vaga sob a mesma trava e a mesma operação.
- **Último administrador:** revalidado sob a trava em toda operação que remova, desative ou restrinja; a revogação local **não** pode deixar o tenant sem administrador.
- **Revogação local sem desativação global indevida:** revogar concessão ou vínculo numa organização **não** altera a situação cadastral do usuário nem o que ele tem em outras organizações; desativação ou alteração global exige autoridade sobre **todos** os vínculos relevantes (A03). **A verificar na 07.1:** que a revogação local não derruba sessões nem permissões de outras organizações (as permissões efetivas são recalculadas por requisição).
- **Ordem de travas:** §8.1 (sem acrescentar `StructureLock` ao Identity).

---

## 5. PROPOSTA PB — Bloqueio operacional por causas independentes (D-02)

### 5.1. Princípio
**Preservar um único mecanismo central de bloqueio** (`tenants.status` + `ITenantOperationGate`, com seus 20+ consumidores e cortes temporais) e **acrescentar causas por baixo dele**. Nenhum consumidor muda de contrato: `Suspended` passa a significar **"existe ao menos uma causa aberta"**.

### 5.2. Modelo proposto
Tabela nova `tenancy.tenant_blocks` (aditiva):

| Coluna | Observação |
|---|---|
| `id`, `tenant_id` | — |
| `cause` | **Comercial**, **Administrativa**, **Segurança** (extensível por ADR) |
| `reason` | motivo (mesmas regras do `tenant_status_changes`); para Comercial, código predefinido (vencimento da experimentação, cancelamento, inadimplência futura) |
| `opened_at`, `opened_by` | autor: operador, `system:licensing`… |
| `closed_at`, `closed_by` | nulos enquanto aberta |
| índice único parcial `(tenant_id, cause) WHERE closed_at IS NULL` | **uma causa aberta por tipo** |

`tenant_status_changes` **permanece** (registro legal) e passa a registrar também a causa.

### 5.3. Transições (uma transação no Tenancy, sob `SELECT … FOR UPDATE` na linha do tenant)
- **Abrir causa X:** insere o bloqueio; se `status = Active`, passa a `Suspended`, grava `suspended_at`; revogação de sessões conforme §5.4.
- **Fechar causa X:** fecha **apenas** o bloqueio X. **Se ainda restar outra causa aberta, o status permanece `Suspended` e `reactivated_at` NÃO muda.** Se não restar nenhuma: `Active`, `suspended_at = null`, **`reactivated_at = agora`** — o corte temporal (ADR 0043 §9) continua sendo **o instante em que o tenant volta a operar**.
- **Regularização comercial nunca elimina outra suspensão:** só fecha a causa Comercial (014.15). A porta pública para fechar é por causa, e o serviço comercial **não tem permissão para fechar Administrativa nem Segurança**.
- A suspensão do tenant da plataforma continua proibida.

### 5.4. Sessão comercial restrita (D-16; E07-04)

**Princípio.** A restrição é **persistente, revalidada a cada requisição e por lista permitida** (rota **e** verbo). **Filtrar permissões não basta:** parte do acesso a filas e atendimentos nasce de **vínculo** (participação ou supervisão de fila, responsabilidade pelo atendimento), não de permissão do catálogo; por isso o bloqueio é por rota, antes de qualquer serviço de domínio.

**Quando existe.** Somente com a causa **Comercial** aberta **e nenhuma Administrativa ou de Segurança** aberta, para usuário **com permissão comercial** (014.11/014.15). **Qualquer** causa Administrativa ou de Segurança aberta ⇒ **nenhum acesso**, restrito ou não (como hoje: login recusado, 401 em sessão existente, sessões revogadas).

**Mecanismo (proposto).**
1. **Marca persistente:** coluna aditiva `sessions.restriction` (`None` | `CommercialOnly`), gravada na criação, só quando a regra acima vale no **estado persistido e confirmado** das causas lido na criação. A marca nunca é inferida do token nem enviada pelo cliente.
2. **Revalidação por requisição** (`SessionAuthenticator`, que hoje exige `TenantStatus.Active`): lê as **causas abertas persistidas** (contrato aditivo do Tenancy) **mais a causa comercial efetiva derivada do Identity (§5.10)**; falha fechada. Nenhuma causa ⇒ sessão normal (continua valendo `CreatedAt ≥ reativação`); **só Comercial** ⇒ vale **apenas** a sessão `CommercialOnly`; Administrativa ou Segurança ⇒ 401.
3. **Sessões e tokens anteriores:** ao abrir a causa Comercial, as sessões **sem** a marca são revogadas (como hoje); **independentemente da revogação**, a regra 2 rejeita **toda sessão sem a marca** enquanto houver causa aberta. A revogação em lote é otimização; **a garantia é a verificação por requisição** (cobre revogação parcial e login iniciado antes da suspensão, P1-05).
4. **`RequestContext` restrito:** a sessão `CommercialOnly` produz contexto com `IsRestricted = true` e permissões efetivas **limitadas ao conjunto comercial**; os caminhos que autorizam por **vínculo** (participação ou supervisão de fila, responsável pelo atendimento, sessão de cliente concedida) **consultam `IsRestricted` e negam** (defesa em profundidade; **não substitui** a lista permitida).
5. **Lista permitida explícita (negar por padrão):** conjunto fechado de rotas e verbos — identidade da própria sessão, encerrar a própria sessão, "Meu licenciamento" (consulta e, com a permissão de gerenciar e a política, a operação comercial permitida, como contratar ou regularizar). **Toda rota nova nasce negada** em sessão restrita; incluí-la na lista exige decisão registrada. Um **teste de arquitetura** enumera **todos** os endpoints do host e exige classificação explícita (permitido × negado em sessão restrita); a regra negativa **não passa com conjunto vazio** (BOUNDARIES §8).

**Como cada via autorizável é bloqueada** (a provar por teste na 07.2B):

| Via | Bloqueio |
|---|---|
| Participação ou supervisão de fila | A lista permitida nega as rotas de atendimento antes do serviço; `IsRestricted` nega no `QueueAccess` e no `AuditedAccess` mesmo que a rota vaze |
| Responsabilidade pelo atendimento | Idem: o vínculo de responsável **não** é consultado em sessão restrita |
| API direta com a sessão restrita | A lista permitida vale para **qualquer** cliente HTTP; o token restrito não abre rota fora da lista |
| HMAC de integração e troca de ticket Embedded | **Recusados** com qualquer causa aberta (hoje: status ≠ Ativo); **nunca** há sessão `CommercialOnly` Embedded (`SessionKind.Embedded` ⇒ sem acesso sob causa aberta) |
| Tokens operacionais anteriores | Item 3: rejeitados por requisição enquanto houver causa aberta |
| Usuário sem permissão comercial | Como hoje: credenciais inválidas |
| Causa Administrativa ou de Segurança aberta depois | A revalidação por requisição derruba também a sessão restrita; ao abrir essas causas, **todas** as sessões (inclusive restritas) são revogadas |

O gate devolve, **além** de `IsOperational` e `OperationalSince`, as **causas abertas** (campo aditivo; consumidores que o ignoram continuam corretos). **Código atual:** nada disso existe; suspensão = nenhum acesso, que é seguro. Este desenho **só amplia acesso** e por isso exige a prova negativa acima **antes** de ser ativado; sem ela, a causa comercial pode operar com "nenhum acesso" (como hoje) e o acesso comercial restrito fica desligado.

### 5.5. Situação comercial → Tenancy: ordenação, idempotência e obrigação durável (E07-03)

Licensing (no Identity) e Tenancy usam contextos distintos: **não há escrita atômica entre os dois** (D-15). O contrato entre eles precisa garantir **ordem**, que **idempotência não garante**: um comando antigo, repetido ou atrasado, não pode sobrescrever um estado posterior.

**Revisão comercial monotônica.** `license_commercial_state.revision` (inteiro de 64 bits) é incrementada em **toda mudança do estado comercial relevante ao bloqueio** (experimentação vencida, cancelamento efetivado, regularização, prorrogação, contratação), **na mesma transação** e sob a trava de admissão; só incrementa dentro da trava (relida sob ela), nunca decresce, nunca é reutilizada.

**Comando ao Tenancy (idempotente e ordenado):** `ApplyCommercialBlockState(tenantId, revision, desiredOpen, reasonCode)`. O Tenancy guarda, por tenant, `last_applied_commercial_revision` (tabela aditiva, atualizada na **mesma transação** do bloqueio, sob `SELECT … FOR UPDATE` na linha do tenant) e decide:

| Entrada | Resultado |
|---|---|
| `revision` **maior** que a última aplicada | Aplica (abre ou fecha **só** a causa Comercial) e grava a revisão |
| `revision` **igual** e mesmo `desiredOpen` | `AlreadyApplied`: repetição idempotente, nada muda |
| `revision` **igual** e `desiredOpen` diferente | **Violação de integridade:** recusa e alerta (duas decisões não podem ter o mesmo número) |
| `revision` **menor** | **`Stale`:** rejeitado sem efeito (p. ex. "abrir" entregue depois de um "fechar" mais novo) |

O comando **nunca** toca causa Administrativa ou de Segurança; o status continua derivado de "existe causa aberta" (§5.3).

**Obrigação durável de aplicação.** Na transação comercial grava-se também uma **obrigação** (`license_block_obligations`: tenant, revisão, `desiredOpen`, estado `Pendente`/`Aplicada`/`Substituída`, tentativas, último erro **sem dados sensíveis**). Só **depois do commit** tenta-se a chamada ao Tenancy (**nunca com a trava mantida**, §8.1). Falha (Tenancy indisponível, processo caiu) deixa a obrigação `Pendente`; o `LicensingScheduler` a reentrega **até o Tenancy confirmar** (`Aplicada`, ou `Stale`/`Substituída` por revisão maior). Vale a **revisão mais recente**: entregá-la diretamente é correto, porque a regra é "maior ou igual".

**Atraso: nenhuma garantia de 30 segundos.** O intervalo do agendador (RT: 30 s) é só a **frequência de reentrega em operação normal**. Durante indisponibilidade do Tenancy, do Worker ou do banco, o atraso é **ilimitado e não prometido**. Garante-se: (i) **a obrigação não se perde** (persistida com a mudança comercial); (ii) **a ordem** (revisão); (iii) **a visibilidade:** a sonda do comando `status` informa a **idade da obrigação pendente mais antiga** (limiar de alerta configurável, não garantia). **Efeito do atraso (revisão 3, G06):** o atraso na aplicação do comando **não** deixa o tenant operar: o **bloqueio comercial preventivo (§5.10)** impede novas operações enquanto a obrigação vigente existir; a regularização só libera depois da confirmação do Tenancy (informada na interface como "em aplicação").

**Regularização nunca elimina outra causa:** a operação comercial só fecha a causa Comercial (§5.3).

### 5.6. Migração dos tenants hoje suspensos e rollback seguro (E07-08)

**Premissa.** `tenants.status` (com `suspended_at`, `reactivated_at` e `tenant_status_changes`) continua sendo **o que o gate lê**. A migração **nunca** reativa e **nunca** apaga causa ou histórico.

1. **Migration aditiva:** cria `tenancy.tenant_blocks` e a tabela da revisão comercial (§5.5) **sem** alterar `tenants`, `tenant_status_changes` ou qualquer coluna existente; sem `DROP`, sem `UPDATE` de status.
2. **Relatório prévio (somente leitura)** por tenant `Suspended`: `suspended_at`, último motivo, quantidade de registros em `tenant_status_changes`; o proprietário confere **antes** do preenchimento.
3. **Preservação das suspensões e do histórico:** cada tenant `Suspended` recebe **um** bloqueio **Administrativa** aberto, com `opened_at = suspended_at` e motivo copiado do último registro; **nunca** se infere Comercial ou Segurança; `tenant_status_changes` permanece intacto.
4. **Controle dos escritores antigos no corte final.** Até o corte, o código antigo pode suspender ou reativar **sem** passar pelas causas. Duas fases: (i) **preparação** — tabelas criadas e preenchidas, **código antigo ainda manda**, código novo **não** instalado; (ii) **corte** — API e Worker antigos são **parados**; o preenchimento é **reexecutado de forma idempotente**; as invariantes são verificadas; **só então** o código novo inicia. **Nenhum escritor antigo roda depois do corte.** Se parar não for possível, o código novo **recusa iniciar** enquanto a invariante (a) falhar (falha fechada) e o `status` acusa a divergência.
5. **Reconciliação de Active e Suspended (idempotente, por tenant, sob a linha do tenant), nos dois sentidos:** `Suspended` **sem** bloqueio aberto ⇒ cria a Administrativa (como em 3); `Active` **com** bloqueio aberto ⇒ **não** reativa nem fecha nada automaticamente: é **divergência a decidir por pessoa** (não se infere qual lado está certo), relatada pelo `status`, e **bloqueia o corte**.
6. **Invariantes verificadas antes da ativação** (consulta no `status` e em teste): (a) `Suspended` ⇔ existe bloqueio aberto; (b) nenhum `Active` com bloqueio aberto; (c) no máximo um aberto por (tenant, causa); (d) contagem de `Suspended` antes = depois; (e) nenhum `reactivated_at` alterado; (f) `tenant_status_changes` intacto (contagem e conteúdo). **Falha em qualquer uma impede a ativação.**
7. **Recuperação após preenchimento parcial:** o preenchimento é **idempotente** (índice único parcial por (tenant, causa) aberto; "insere se não existe"), roda por tenant em transação própria e é **reexecutável** até as invariantes fecharem; interrupção no meio deixa o estado consistente com o código antigo (**nada foi reativado**).
8. **Rollback.** *Antes* de o código novo abrir ou fechar qualquer causa: o código antigo volta a funcionar, pois `status` nunca foi tocado; as tabelas aditivas podem permanecer ou sair por migration reversa **revisada**. *Depois* do uso do código novo: **não se descarta `tenant_blocks`** — ele guarda **causas e histórico** que o código antigo não conhece (tenant com causa Comercial **e** Administrativa voltaria a parecer "uma suspensão só" e poderia ser reativado por inteiro). O rollback é então **para a frente**: manter as tabelas, **colapsar de forma conservadora** (`Suspended` enquanto houver qualquer causa) e manter o código novo ao menos como leitura/gate até a correção; ou restaurar o backup anterior à ativação **sabendo** que as causas e o histórico posteriores a ele se perdem (decisão do proprietário, com a lista de tenants afetados). **"Descartar `tenant_blocks`" não é rollback seguro.**
9. **Caminho legado `Suspend()`/`Reactivate()` (D-14):** removido ou roteado pelas causas **antes** do corte; testes que o usam são ajustados de forma deliberada.

### 5.7. Preservação das regras anteriores
- **Operações pendentes:** inalteradas (Defer do Sender, retry sem gastar tentativa, cancelamento de turno/instância anterior à reativação). O outbox continua sem conhecer suspensão.
- **Cortes temporais:** `OperationalSince = ReactivatedAt` com o mesmo significado; **fechar uma causa não zera o corte enquanto houver outra**. **A ressalva temporal do ADR 0044 (§16.3, item 5, "Tempo") permanece:** os cortes comparam o relógio da aplicação (instante capturado na seção exclusiva) com o instante de criação medido por outra instância; **nada nesta proposta a resolve**, nem comparar horários no banco a resolveria.
- **Recuperação:** `RequestResend` e o resto permanecem manuais. **DE-E06-019 a 023 não são tocadas**; o bloqueio estrutural continua independente (`IStructureOperationGate`).
- **Recepção:** webhook e Inbox seguem recebendo.
- **D-13:** o ponto de efetivação do Conversations e a admissão da Capability passam a consultar o gate de tenant (§5.8, §5.9); o reconciliador deixa de ser tratado como caso isolado (PI-11 fica **subsumida** em §5.8; resta PI-14).

### 5.8. Efetivação de atendimento sob suspensão do tenant (E07-01; D-13)

**Defeito atual (leitura de código; não testado).** O ContactCenter e o Conversations não consultam `ITenantOperationGate`. A transição que efetiva uma atribuição, transferência ou devolução (`HandlingService`, via `HandlingExecutor.DriveAsync`) lê só o gate **estrutural**. Com o tenant suspenso, o reconciliador (`ReconcilePendingAsync`) e a retomada de projeção continuam levando operações pendentes **até o efeito**, e uma operação criada **antes** da reativação não é distinguida por nenhum corte de tenant. **Pendente de correção de código e de testes; esta proposta não o corrige.**

**Consultar o gate só no início do Worker não resolve:** a operação pode estar pendente por minutos ou ter nascido antes da suspensão; o que importa é o **instante do efeito**. O contrato é definido **no ponto que efetiva**.

**Distinções obrigatórias:**

| Conceito | O que é | Sob suspensão |
|---|---|---|
| **Intenção persistida** | Operação pendente gravada no ContactCenter (`queue_operations` + item com operação pendente): registra o **pedido**, não o efeito | Pode existir; **não é efeito nem admissão** |
| **Efeito aplicado** | Transição **confirmada no Conversations** (modo, responsável ou unidade; resultado `Applied`) | **Novo efeito é recusado** (regra abaixo) |
| **Reconhecimento idempotente** | Repetição de transição **já aplicada** (`AlreadyApplied`, recibo original; sem novo efeito) | **Permitido:** não produz efeito; recusá-lo deixaria o ContactCenter sem prova do que o Conversations confirmou |
| **Operação ainda não admitida** | Nenhum efeito confirmado por ela no Conversations (só a intenção) | **Recusada ou adiada** no ponto de efetivação |
| **Operação anteriormente admitida** | Já teve efeito confirmado (inclusive unidade aplicada, `unidadeConfirmada`) | O que o Conversations confirmou **permanece**; só a **conclusão** prossegue |
| **Conclusão de projeção local** | Alinhar o item do ContactCenter ao que o Conversations **já confirmou** (`CompleteFromReceiptAsync`, `ResyncAsync`) | **Prossegue:** não aplica efeito novo; parar deixaria o item divergente da autoridade. **Proibido** gravar por esta via qualquer efeito que o Conversations não tenha confirmado |

**Regra proposta no ponto de efetivação** (Conversations, dentro da transação do efeito, depois da trava da sessão e junto da leitura do gate estrutural): ler o estado **persistido e confirmado** do tenant (**falha fechada**; sem gate configurado em produção = recusa, provado por teste de composição) e:
- **não operacional** ⇒ efeito **não aplicado**; resultado aditivo `TenantNotOperational`; a intenção **permanece pendente**, sem gastar tentativa (como o `Defer` do Sender), e só é retomada **depois** da reativação **se nascida depois do corte**;
- operação com `IntentStartedAt < OperationalSince` (nasceu **antes** da última reativação) ⇒ **cancelamento definitivo**, histórico e origem preservados, nenhum efeito (mesma natureza da recusa estrutural R4-01);
- `AlreadyApplied` e conclusão de projeção ⇒ **sem consulta bloqueante**.

**Ordenação contra a suspensão concorrente (DECIDIDO em 06/12/2026, DE-E07-G02; PI-14 encerrada: Alt. 1).** O gate de tenant vive em **outro contexto**: ler o estado confirmado antes do commit deixa a janela residual **já aceita e ratificada** para os pontos de admissão do Sender e das Capabilities (ADR 0043, P1-04 e "Regras ratificadas"). Alternativas:
- **Alt. 1 (APROVADA, G02):** leitura confirmada como ponto de admissão, com a janela residual declarada, **igual** à regra ratificada. Sem trava nova.
- **Alt. 2:** trava de operação do tenant (compartilhada pelos efeitos transacionais curtos; exclusiva em suspender e reativar), eliminando a janela para os efeitos **transacionais**. Exige ADR, altera o Tenancy, entra na §8.1 (N6) como **primeira** trava desses caminhos e **nunca** pode ficar mantida durante chamada externa. Pode ser **reconsiderada** se testes ou auditorias demonstrarem que a Alt. 1 não preserva garantias essenciais.

**Garantias aprovadas (G02):** (1) verificar o tenant imediatamente antes da admissão definitiva de cada operação; (2) falha fechada se a situação não puder ser confirmada; (3) preservar a conclusão das operações externas legitimamente admitidas antes da suspensão; (4) nenhuma retomada automática de operações antigas após a reativação; (5) correção obrigatória de E07-01 e E07-02; (6) **janela residual documentada**; (7) validação futura com testes de concorrência em PostgreSQL real.

**Janela residual (G02).** Entre a leitura confirmada do gate e o efeito, uma suspensão concorrente pode ser confirmada. **Não há duração máxima comprovada** e não se afirma que seja de poucos milissegundos; ela **não se confunde** com o atraso de propagação de uma suspensão comercial entre módulos, tratado no §5.10. Comparar relógios ou timestamps **não** resolve a ordem de confirmação das transações (ressalva do ADR 0044 mantida).

**Despachante (PC).** Consultar o gate **antes de criar a intenção** reduz ruído, mas **a segurança é o ponto de efetivação acima**. Itens antigos: §6.2.

**Testes futuros (PostgreSQL real, banco descartável):** suspensão com intenção pendente + reconciliação ⇒ nenhum `Applied`; reconhecimento idempotente e projeção sob suspensão concluem; intenção anterior à reativação ⇒ cancelada, sem efeito; intenção posterior ⇒ efetiva; reativação **sem** o Worker ter rodado durante a suspensão; sem gate ⇒ recusa; efeito parcial já confirmado (unidade) preservado.
**Subetapa e gate:** correção **obrigatória antes de ativar a suspensão comercial automática (07.2B)** e antes do despachante (07.4); **não bloqueia a 07.1**.

### 5.9. Admissão de Capabilities sob suspensão do tenant (E07-02)

**Defeito atual (leitura de código; não testado).** `CapabilityExecutionService` consulta só o gate **estrutural**: na entrada (`RunInvocationAsync`, "structure-inactive") e no **ponto final de admissão** (`RefuseByStructureAsync`, imediatamente antes de `InvokeAsync` do conector). Não há consulta ao `ITenantOperationGate`. Uma execução iniciada com o tenant operando pode chamar o sistema externo depois da suspensão, e uma execução criada antes da reativação não é distinguida por corte de tenant. **Pendente de correção de código e de testes.**

**A admissão anterior do turno não admite a Capability posterior.** O `TurnRunner` verifica o tenant ao reivindicar o turno; a Capability é chamada depois, possivelmente após esperas (parâmetros, segredo, conector, confirmação). **Cada Capability é admitida por si**, no seu ponto final.

**Regra proposta.** No **mesmo ponto final** que já existe (depois de toda a preparação que pode esperar e **imediatamente antes** de invocar o conector, sem espera de banco ou de rede entre as duas), ler o estado **persistido e confirmado** do tenant:
- não operacional, ou leitura impossível ⇒ **falha fechada:** desfecho gravado com **zero tentativas**, código distinto (p. ex. `tenant-suspended`), sem chamar o conector;
- `execucao.CreatedAt < OperationalSince` ⇒ `tenant-reactivated-stale`, zero tentativas (não ganha validade nova por ser retomada ou confirmada depois; a operação **pendente de confirmação nunca é "já admitida"**);
- a consulta da entrada é só otimização; **o ponto final é a garantia**.

**Preservado:** (i) falha fechada; (ii) chamadas **anteriormente admitidas concluem** (a suspensão não cancela chamada de rede em curso, limite declarado no ADR 0043); (iii) **resultado incerto (`Unknown`) nunca é reenviado automaticamente**; (iv) **nenhuma trava mantida durante a chamada externa**; a janela entre a leitura final e a invocação é a **residual já aceita** (ADR 0043).

**Testes futuros:** suspensão entre a preparação e o ponto final ⇒ zero chamadas ao conector e zero tentativas; execução criada antes da reativação e retomada depois ⇒ recusada; confirmação tardia de operação pendente após suspensão e reativação ⇒ recusada; gate indisponível ⇒ recusa; chamada admitida antes da suspensão conclui; resultado incerto não reenvia.
**Subetapa e gate:** correção **obrigatória antes de ativar a suspensão comercial automática (07.2B)**; independente da 07.1.


### 5.10. Bloqueio comercial preventivo (DE-E07-G06; achado E07-03) — revisão 3

**Requisito aprovado.** Uma obrigação vigente de suspensão comercial **impede novas operações mesmo quando a atualização definitiva do estado operacional ainda está pendente**; a indisponibilidade temporária do Tenancy ou da reconciliação **não** pode deixar o tenant operar só porque o comando não foi aplicado. Reaproveitar mecanismos; **sem transação distribuída, trava nova ou infraestrutura adicional**.

**Por que o §5.5 não basta.** Revisão monotônica, rejeição de `Stale` e obrigação durável garantem **ordem** e **recuperação** do comando, mas **enquanto o comando não é aplicado nada impede o tenant de operar**. É preciso uma **barreira que não dependa da entrega do comando**.

**Fontes de verdade.**

| Informação | Fonte autoritativa | Observação |
|---|---|---|
| Contrato, vigências, experimentação, cancelamento programado (causa **Comercial**) | **Identity** (`license_*`) | Só o Identity decide se a causa comercial está efetiva |
| Causas Administrativa e de Segurança; `status`; `reactivated_at`; histórico legal | **Tenancy** | Inalterado |
| Situação operacional **efetiva** | **Derivada**, nunca armazenada em dois lugares: `Tenancy operacional ∧ ¬Comercial efetiva` | O Tenancy continua sendo materialização e rastro da causa comercial, não a barreira |

#### Alternativas avaliadas

| Critério | **A. Gate efetivo composto** (recomendada) | B. Só comando eventual com revisão | C. Tenancy lê o Identity (tabela ou aresta nova) | D. Projeção local no Tenancy por evento | E. Cada consumidor consulta o Identity | F. Transação compartilhada ou trava de operação |
|---|---|---|---|---|---|---|
| **Ideia** | O Identity materializa, **na transação comercial**, a data a partir da qual a causa comercial está efetiva; o **host compõe** `ITenantOperationGate` = Tenancy ∧ ¬Comercial efetiva | Aplicar a causa no Tenancy depois do commit (§5.5) | O gate do Tenancy consulta o Identity | O Tenancy guarda cópia atualizada por evento (Inbox) | Cada um dos ~20 pontos consulta também o Identity | Escrever contrato e causa na mesma transação, ou serializar por trava |
| **Fonte de verdade** | Identity (comercial) + Tenancy (demais); derivação no gate | Duas, com atraso | Identity | Cópia no Tenancy (atrasada) | Identity + Tenancy | Duas, atômicas |
| **Responsabilidade** | Identity: estado e contrato de consulta; Tenancy: causas e status; **host: composição sem regra de negócio** (padrão COM-7 do BOUNDARIES) | Identity entrega; Tenancy aplica | Tenancy passa a conhecer comercial | Tenancy guarda cópia | Cada módulo conhece o comercial | Novo coordenador transacional |
| **Dependências** | `Identity.Contracts` ganha consulta aditiva; host referencia os dois `Contracts` | Nenhuma nova | **Aresta Tenancy→Identity (ciclo com Identity→Tenancy)** ou acesso a tabela alheia: **proibido** | Inbox + evento novo | Cada módulo referencia o Identity: arestas novas | Mecanismo inexistente (D-15) ou trava nova |
| **BOUNDARIES** | Compatível, com **ajuste menor a aprovar** (adaptador do host nos moldes da COM-7); sem aresta de módulo | Compatível | **Viola** (acesso a tabela de outro módulo / ciclo) | Compatível | **Viola** o princípio de menor acoplamento | Contraria G02/G06 |
| **Ponto de efetivação** | **A própria consulta ao gate**, no ponto de admissão de cada consumidor (já definido) | A aplicação do comando | A consulta ao gate | A entrega do evento | Cada consumidor | O commit |
| **Indisponibilidade parcial** | Tenancy ou Identity ilegíveis ⇒ **falha fechada**; Worker parado **não** afeta a barreira | **Tenant opera** até o comando (reprova G06) | Igual a A | **Tenant opera** até o evento | Igual a A | Depende do mecanismo |
| **Desempenho** | +1 leitura por chave primária por chamada ao gate (a leitura do Tenancy já existe); **a medir** | Nenhum | +1 leitura | Nenhum | +1 leitura × ~20 pontos | Contenção |
| **Risco de inconsistência** | Baixo: derivação pura de dados confirmados; assimetria bloquear-já/liberar-devagar | **Alto** (brecha) | Baixo | **Alto** (brecha) | Médio (ponto esquecido) | Médio |
| **Recuperação** | Nada a recuperar na barreira; o comando ao Tenancy segue por obrigação durável | Reentrega | — | Reentrega | — | — |
| **Alteração arquitetural adicional** | **Sim, pequena e a confirmar:** composição no host (ajuste menor do BOUNDARIES, ADR da PB). Sem trava, sem infraestrutura, sem aresta de módulo | Não | Sim, proibida | Sim (evento e cópia) | Sim (muitas) | Sim (rejeitada por G02/G06) |

**Recomendação: A** — a mais simples que preserva as garantias aprovadas: **uma** consulta nova (Identity) e **um** decorador no host; **nenhum consumidor muda**, porque todos já passam pelo gate e já aplicam seus cortes. B e D deixam a brecha; C e E ferem as fronteiras ou espalham a mudança; F contraria G02 e G06. **Nada foi adotado unilateralmente:** a composição no host é uma necessidade **declarada** e depende de aprovação (ajuste menor do BOUNDARIES e registro no ADR da PB).

#### Desenho da alternativa A

1. **Dados no Identity**, mantidos pelas operações comerciais **na mesma transação** que altera contrato, limite e obrigação de auditoria, sob `UserAdmissionLock` (G01): em `license_commercial_state`, além de `revision`: **`block_from`** (instante a partir do qual a causa comercial está efetiva: fim da experimentação, cancelamento efetivo, ou o instante de uma suspensão comercial imediata; nulo = nenhum bloqueio previsto) e **`operational_since`** (corte comercial: instante da última regularização que removeu um bloqueio efetivo). **O gate não depende do agendador** para nenhum dos dois.
2. **Regra de efetividade (pura):** `Comercial efetiva ⇔ existe linha ∧ block_from ≠ nulo ∧ block_from ≤ now()` (`now()` do PostgreSQL, na mesma consulta). Vencimento e cancelamento programado passam a valer **sem Worker, sem comando e sem Tenancy**. Prorrogar ou contratar antes do vencimento move `block_from` sob a trava.
3. **Contrato de consulta** (`Identity.Contracts`, aditivo): `GetCommercialOperationState(tenantId)` → `Legacy` | `Known(BlockedNow, OperationalSince, Revision)`. **Só a ausência de linha (`Legacy`) é permissiva.** Qualquer erro de leitura **sobe** e o gate falha fechado.
4. **Composição no host** (adaptador sem regra de negócio, no molde da COM-7; mesma composição no Worker): `IsOperational = Tenancy.IsOperational ∧ ¬BlockedNow`; `OperationalSince = max(Tenancy.OperationalSince, Comercial.OperationalSince)`; causas abertas efetivas = causas do Tenancy ∪ {Comercial, se `BlockedNow`}.
5. **Assimetria deliberada:** **bloquear é imediato** (efeito do commit comercial ou do relógio); **liberar é conservador**. A regularização atualiza o Identity (`BlockedNow = false`, `operational_since = instante`), mas, se o Tenancy já tiver a causa Comercial aberta, o composto **continua bloqueado até o Tenancy confirmar o fechamento** (§5.5). Se o Tenancy nunca chegou a abrir a causa, libera na hora. O atraso nunca faz o tenant operar; só pode mantê-lo bloqueado, informado na interface como "em aplicação".
6. **Corte:** o `operational_since` comercial entra no `max`, de modo que operações nascidas durante o bloqueio efetivo (**mesmo que o Tenancy nunca tenha suspendido**) **não são retomadas automaticamente**. O instante é capturado **dentro da seção exclusiva, antes do commit**, como no padrão do ADR 0044 (§16.3, item 5): **a ressalva temporal permanece e não é resolvida** por esta solução.
7. **Autenticação (Identity):** login, sessão, HMAC, troca Embedded e reset de senha, que hoje leem `TenantStatus` direto, passam a usar as **causas efetivas** (§5.4). Sem isso a interface continuaria aberta enquanto o gate bloqueia. A mudança fica **dentro do Identity**.
8. **O que o Tenancy continua fazendo:** a obrigação durável e o `LicensingScheduler` aplicam a causa Comercial (revogação de sessões, status unificado, histórico legal), com revisão monotônica e `Stale` (§5.5). Seu papel passa a ser **materialização e rastro**, **não a barreira**.
9. **Cache:** os pontos que hoje leem o gate com cache de 1 minuto (Worker; §2.1) **somam** a obsolescência do cache; os **pontos de admissão final** (Sender, Capability, efetivação de atendimento) **não devem usar cache**. **A confirmar na implementação.**
10. **Relação com G02:** permanece a **janela residual de concorrência** (commit comercial concorrente com a leitura imediatamente anterior à admissão), **sem duração máxima comprovada**. Ela é **diferente** do atraso de propagação entre módulos, que a alternativa A **elimina como brecha**; não se afirma que seja de milissegundos.

#### Cenários exigidos

| # | Cenário | Tratamento | Efeito sobre operação nova | Recuperação |
|---|---|---|---|---|
| 1 | Vencimento de experimentação com **Tenancy indisponível** | `BlockedNow` vem do Identity (`block_from ≤ now()`); a falha do Tenancy já é **falha fechada** | Bloqueada | Ao voltar, o comando é aplicado por revisão |
| 2 | Cancelamento efetivado com **Worker parado** | `block_from` do cancelamento já passou; **não depende do agendador** | Bloqueada | Ao voltar, o agendador materializa `Efetivada` e a causa, idempotentes |
| 3 | Suspensão comercial confirmada **durante a preparação** de uma operação | O ponto de admissão lê o gate composto imediatamente antes de admitir (G02) | Recusada se o commit já era visível; **janela residual de G02** se concorrente | Operação recusada fica pendente ou é cancelada pelas regras do §5.8 |
| 4 | **Falha após o commit comercial e antes** da aplicação do bloqueio operacional | O commit comercial **é** o ato preventivo; a obrigação fica `Pendente` | Bloqueada desde o commit | Reentrega até confirmar |
| 5 | **Regularização antiga entregue depois** de suspensão mais recente | `revision` menor ⇒ `Stale` no Tenancy; o composto é derivado do Identity e **não obedece a comando atrasado** | Continua bloqueada | Nenhuma ação: comando descartado |
| 6 | Regularização comercial com causa **Administrativa ou de Segurança** vigente | Comercial deixa de ser efetiva, mas o **Tenancy continua não operacional** | Bloqueada | Só o fechamento das outras causas libera |
| 7 | **Reinicialização de várias instâncias** | Barreira sem estado em memória; obrigação e agendador idempotentes por revisão sob a trava | Bloqueada durante e depois | Qualquer instância retoma; a trava serializa |
| 8 | **Impossível consultar** a informação comercial | Erro de leitura ≠ `Legacy`: o gate **falha fechado** | Bloqueada | Volta quando a leitura voltar |
| 9 | **Tenant legado sem contrato formal** | Sem linha ⇒ `Legacy` ⇒ permissivo; nenhuma migration cria linha (014.14) | Inalterada | — |
| 10 | **Reativação sem retomada** do que nasceu antes do corte | `OperationalSince = max(Tenancy, comercial)`; os consumidores já comparam com a criação da operação | Operações anteriores ao corte não retomam | Só a recuperação expressa de G03 |

**Pendências desta solução (para a reauditoria):** confirmar no código que cada ponto de admissão final lê o gate **sem cache**; medir o custo da leitura adicional; decidir o ajuste menor do BOUNDARIES; provar com PostgreSQL real e concorrência controlada os cenários 1 a 10 e a janela residual.

**Revisão 4:** a Auditoria 02 (R02-01 a R02-03, §23) exige, **antes de qualquer implementação**, protocolo de leitura coerente entre Identity e Tenancy, classificação explícita do legado (a ausência de linha **não** basta; cenário 9 fica corrigido por R02-02) e semântica temporal do instante de decisão. Este desenho permanece **proposta**; a localização do gate composto é decidida na **07.2B**.
---

## 6. PROPOSTA PC — Distribuição, equipes, capacidade, presença e recuperação (D-06, D-07, D-08, C10)

### 6.1. Autoridade e papéis
- **Conversations** continua autoridade do estado e do modo (IA/humano): toda atribuição vira `TransitionHandlingMode` com `StateVersion`, `TransitionId`, fence e precondição — **o caminho que já existe**.
- **ContactCenter** administra filas, elegibilidade, capacidade e políticas, e **solicita** transições. **IA nunca seleciona atendentes** (C05).
- **Nenhum caminho paralelo:** o despachante automático chama o **mesmo** `ClaimItem`/`Assign` interno, com idempotência por `queue_operations`.

### 6.2. Evolução do `claim-next`: mantido e complementado

O claim por demanda **continua** (livre escolha e fila manual). Acrescenta-se o **`DistributionDispatcher`** (novo `BackgroundService` do Worker, mesmo padrão do `ContactCenterReconciliationService`), ativo só em filas com método **Round Robin** ou **Menor carga** (padrão de novas filas = menor carga; existentes preservadas).

**Elegibilidade do item (revisão 2, E07-05).** Um item `Waiting` só entra na distribuição **automática** se a **origem do pedido** for posterior aos cortes aplicáveis. **Origem do pedido** = `entered_at` do item (instante da solicitação de atendimento humano ou da movimentação para a fila), **nunca** o instante em que o despachante cria a intenção.

`elegível ⇔ entered_at ≥ max(OperationalSince do tenant, OperationalSince estrutural do contexto da sessão)` (corte ausente não restringe)

- A intenção gravada pelo despachante leva **`IntentStartedAt = origem do pedido`** (não `agora`), para que o ponto de efetivação (§5.8) e o gate estrutural do Conversations apliquem **o mesmo corte** e recusem o que nasceu antes dele. **Um item antigo não ganha validade nova por receber uma intenção com horário novo.**
- **Item anterior ao corte** permanece `Waiting`, **visível e atribuível manualmente** por quem tem autoridade (claim, atribuição de supervisor), **fora** da distribuição automática. O despachante o **ignora** e não o reprocessa depois da reativação (DE-E06-019 a 023 preservadas).
- **Recuperação autorizada é explícita, auditável e preserva a origem:** ação de pessoa autorizada (individual ou em lote, §7) que registra em `queue_item_history` a **reabilitação para distribuição** (`recovery_operation_id`, autor, motivo, instante) e grava `eligible_from = agora`; passa a valer `max(entered_at, eligible_from) ≥ cortes`. `entered_at` **não é reescrito** (a origem e o tempo de espera ficam preservados para SLA e histórico). **Para contexto estrutural inativo ou reativado não há via nova:** vale o que a Etapa 06 fixa (manual). **Aprovada em 06/12/2026 (DE-E07-G03; PI-15 encerrada: alternativa B):** recuperação **individual ou em lote**, **só por ação expressa e autorizada**, com revalidação de permissões, abrangência e condições operacionais, preservação do contexto efetivo, do histórico e da origem temporal, confirmação, auditoria e proteção contra concorrência e duplicidade. A reativação **não** recupera atendimentos antigos, e a recuperação **não autoriza** reenvio de mensagens antigas, respostas antigas da IA, retomada de workflows interrompidos, reexecução de consultas ou operações externas anteriores, nem renovação silenciosa de comandos obsoletos. A reabilitação via `eligible_from` vale para o corte **de tenant**.
- **Funciona com o Worker parado durante toda a suspensão e a reativação:** a regra usa **estado persistido** (`entered_at`, `reactivated_at` do Tenancy, corte estrutural), não observação do Worker. Na primeira varredura depois de voltar, todo item com `entered_at` anterior à última reativação já é inelegível; não existe "janela de acordar tudo".
- **Item que apareça durante a suspensão** (se algum caminho o criar; **a confirmar na 07.4**): vale a mesma regra (origem anterior à reativação ⇒ inelegível).

**Ciclo por tenant e fila (sem estado em memória):**
1. Pula o tenant se `ITenantOperationGate` não for operacional (otimização; **a garantia está no ponto de efetivação**, §5.8).
2. Lê itens `Waiting` automáticos e **elegíveis**, ordem **prioridade DESC, entrada, id** (o índice `(tenant,queue,status,priority DESC,entered_at)` já existe).
3. Para cada item: confere `IStructureOperationGate` (contexto inativo ⇒ **pula**; o item permanece pendente).
4. Calcula os atendentes elegíveis e escolhe pelo método (§6.4).
5. Efetiva por `AssignInternal` com `operation_id` determinístico `dist:{item_id}:{item_version}` e `IntentStartedAt` = origem do pedido (ou `eligible_from`): repetição devolve o recibo gravado.
6. Conflito (item mudou, capacidade, horário, presença) ⇒ próximo candidato; nada a desfazer.

**Quando roda:** varredura periódica (RT: 5 s, configurável) **mais** disparo imediato "melhor esforço" no mesmo processo após eventos. A varredura é a **rede de segurança**; sem broker, cache distribuído ou infraestrutura nova.

**Várias instâncias.** A correção **não depende** de haver um só despachante. Uma trava `pg_try_advisory_lock(cc-dispatch:{tenant}:{fila})` opcional reduz disputa (só otimização). Se duas instâncias selecionarem o mesmo item, vale a efetivação.

**Testes futuros:** item que entrou antes da suspensão, Worker parado até depois da reativação ⇒ não distribuído; item posterior ⇒ distribuído; reabilitação explícita registra a origem e só então distribui; dois despachantes; contexto estrutural inativo ou reativado ⇒ continua manual.

### 6.3. Como se impede duplicidade, excesso e obsolescência

| Risco | Barreira (já existente, salvo indicação) |
|---|---|
| Item atribuído duas vezes | `version` (token de concorrência), CHECK `ck_queue_items_assigned`, `queue_operations` PK, `ux_queue_items_active_session`, `cc-item` + fence token, `StateVersion` no Conversations |
| Duas filas com o mesmo atendimento aberto | índice único por (tenant, sessão) |
| Excesso de capacidade | **trava por usuário** + contagem na hora (§6.4); **substitui** a atual por (fila, usuário) |
| Operação obsoleta (item mudou, sessão voltou à IA, encerrou) | `Precondition` + `ExpectedStateVersion`; resultados `HandlingChanged`/`SessionClosed`/`StaleState` já tratados |
| Atribuição após reativação do contexto | recusa estrutural = cancelamento definitivo (já existe) |
| Falha entre seleção e efetivação | seleção sem estado ⇒ nada a recuperar; falha **depois** de gravar a intenção = intenção pendente, concluída ou cancelada pelo reconciliador (30 s) |
| Atribuição idêntica repetida | `operation_id` determinístico ⇒ recibo |

### 6.4. Capacidade e distribuição — sem contadores independentes

**Fonte única da verdade:** `queue_items` (itens `Assigned` com `assigned_user_id`) **mais** operações pendentes `Assign`/`TransferQueue`. **Nunca** coluna "carga atual".

- **Capacidade efetiva do usuário** = capacidade individual, senão padrão do tenant (**5**). **Limite por fila** opcional (individual, por fila). **Global** compartilhado entre filas, organizações, canais e dispositivos.
- **Elegível** ⇔ `ocupação_total < capacidade_global` **e** (se existir) `ocupação_na_fila < limite_da_fila`.
- **Trava:** `cc-capacity-user:{tenant}:{usuário}` (advisory xact), **uma por usuário**, no lugar de uma por (fila, usuário). Sob ela: contar → decidir → gravar. Como todas as filas do usuário passam pela mesma trava, o **limite global não pode ser ultrapassado** por filas concorrentes.
- **Ordem de travas:** ver a matriz por fase real (§8.1). Esta proposta **não** impõe ordem global única nem refatora os caminhos existentes. A trava de capacidade do usuário é uma **transação curta que termina antes** de a execução do item (`cc-item`, trava de sessão de banco) começar (**a confirmar por teste na 07.4**); ao tocar **dois usuários** (transferência entre atendentes), as travas de capacidade são tomadas em **ordem crescente do identificador**. As **reservas duráveis curtas** (intenção gravada sob a trava de capacidade) são preservadas.
- **Menor carga (método padrão):** ordem por `ocupação_total / capacidade_global` crescente.
- **Desempate circular:** ordem por **última atribuição na fila crescente** (menor `max(assigned_at)` primeiro; nunca atribuído = primeiro), **derivada dos dados**. **Não há ponteiro circular** a manter e a divergir.
- **Round Robin puro:** a mesma ordem por última atribuição, sem o critério de ocupação (elegibilidade e capacidade continuam obrigatórias).
- **Supervisor não ignora informalmente** limites (C07): a atribuição por supervisor passa a **respeitar** a capacidade; o excedente exige **alteração formal** da capacidade por autoridade administrativa. (Hoje `AssignAsync` ignora `MaxItemsPerAgent` — **decisão empresarial já aprovada (C07)**; resta uma **mudança de comportamento do código**, PI-10 reclassificada, a executar na 07.4 com comunicação e auditoria.)
- **Reduzir capacidade** preserva existentes e bloqueia novos (naturalmente, pela contagem).
- **Pendências sem atendente não contam.**

### 6.5. Equipes, participação e atendentes (D-07)

**Modelo proposto (ContactCenter, aditivo; sem nova aresta):**

| Tabela | Conteúdo |
|---|---|
| `cc_attendants` | `(tenant, user)`: habilitado (C01), capacidade individual opcional, jornada individual opcional. **Sem licença adicional.** Padrão: perfil Atendente habilitado na criação (evento do Identity já na matriz ContactCenter→Identity) |
| `cc_teams` | equipe: nome, abrangência (Exclusiva de contexto / Organizacional / Compartilhada / Global, C04), ativa |
| `cc_team_members`, `cc_team_supervisors` | participação em equipe |
| `cc_queue_teams` | equipes de cada fila |
| `cc_scope_entries` | contextos autorizados quando a abrangência é "compartilhada seletivamente" (reaproveita a lógica de `department_coverages` da Etapa 06) |
| `queue_memberships` | **permanece**: vínculo **direto** atendente→fila |

**Participação efetiva = união** de vínculo direto e vínculo por equipe, calculada **por consulta** (`SELECT DISTINCT user_id`), **sem tabela materializada** que possa divergir. A mesma pessoa por dois caminhos conta **uma vez**; desativar a equipe retira só a contribuição indireta e **preserva os vínculos diretos válidos** (C04).

**Elegibilidade efetiva** (todas, no momento da atribuição): usuário ativo ∧ habilitado para atendimento ∧ participação efetiva ∧ **autorização efetiva** do Identity (permissão + vínculos restritivos + abrangência da Etapa 06, via a porta existente) ∧ contexto operacional (`IStructureOperationGate`) ∧ presença Disponível e conectada ∧ dentro do horário ∧ capacidade. **Participação não amplia permissões**; quem perde autorização deixa de ser elegível na hora, sem esperar sincronização (consulta ao vivo).

**Concorrência de configuração:** alterações de equipe e de participação usam `version` otimista da fila/equipe; **não** há trava nova. O despachante lê o estado ao vivo a cada decisão.

**Setor sem unidade (BL-33/D-11):** pré-requisito de C03/C04; tratado no início da 07.3.

### 6.6. Presença, tolerância e confirmação (C06)
- **Heartbeat:** nova coluna aditiva `agent_presences.last_seen_at` e rota leve de heartbeat (**RT:** a cada 20 s). **Presença compartilhada** entre as sessões do usuário no tenant: uma linha por (tenant, usuário) — já é o modelo atual.
- **Estado efetivo (calculado):** `Disponível` com `last_seen_at` mais antigo que a tolerância = **Desconectado**. Não elegível.
- **Desconexão definitiva:** o Worker persiste `Desconectado` (valor novo 4, `version++`) após a tolerância; **voltar a Disponível exige confirmação** (ação explícita). Interrupção breve (dentro da tolerância) não muda o estado.
- **Pausa com motivo:** coluna aditiva `pause_reason` (Intervalo, Almoço, Reunião, Treinamento, Outros). Texto livre **não** (dados pessoais e variabilidade).
- **Sem redistribuição automática por desconexão** (parâmetro recomendado): itens ficam atribuídos e são **sinalizados** (§7).
- Pausa/Indisponível/Desconectado **não** encerram atendimentos (C10).

### 6.7. `RaiseSessionAttention` e sinalização
O evento existe sem consumidor. Proposta: o ContactCenter passa a **consumir** `SessionAttentionRaised` para marcar o item (sinal visível na fila, sem transferência automática — `OnChattyBurst = Alert`, ADR 0007). Aditivo; a sinalização de "atendimento de usuário desconectado há X" é **consulta calculada** (§7), não evento.

### 6.8. Autorização em filas compartilhadas: pelo contexto efetivo do recurso (E07-06)

**Estado atual (leitura de código; sem vazamento demonstrado).** O `QueueAccess` decide pela **organização da fila** (`fila.OrganizationId`) mais o papel de participação. Enquanto cada fila e as sessões nela pertencerem à mesma organização, **não há divergência demonstrada**. Ela só pode surgir com abrangência **compartilhada** ou **global** (C04), quando a organização **responsável** pela fila difere do contexto de uma sessão. **É risco de projeto da 07.3, não vazamento comprovado no modelo atual.**

**Princípio proposto.** A autorização de **cada recurso** (sessão, mensagem, anexo, item) é decidida pelo seu **contexto efetivo** (organização, unidade e setor da **localização atual da sessão**, relida sob a trava de localização quando houver efeito), **separadamente** da organização responsável pela fila. Acesso efetivo = tenant ∧ **permissão no contexto efetivo do recurso** ∧ vínculos restritivos (Etapa 06) ∧, quando a operação o exige, participação na fila. **Participação em equipe ou fila é requisito adicional, nunca fonte de autoridade empresarial** e não amplia permissões.

| Superfície | Regra |
|---|---|
| **Listagens e metadados** (itens, contagens, nome do cliente) | Cada item é filtrado pelo contexto efetivo da **sessão**; item fora da abrangência do consultante **não aparece**, nem nos totais |
| **Conteúdo e anexos** | Exige leitura **no contexto efetivo da sessão**, mesmo para quem enxerga a fila; supervisão da fila não abre conteúdo de contexto fora da abrangência |
| **Atribuições e transferências** | Origem **e** destino avaliados pelo contexto efetivo; o atendente de destino precisa estar autorizado **no contexto da sessão**, não só participar da fila |
| **Operações por recibo** (consulta de resultado, repetição) | O recibo só é devolvido a quem teria autoridade sobre o item **no momento da consulta**; recibo não é credencial |
| **Recuperação e agregações** (lote, painel, SLA) | Filtro pelo contexto do ciclo ou do item (§12.7); o lote reavalia a autoridade **por item** (§7.1) |
| **Embedded** (E02) | **Modalidades distintas (R02-06, revisão 4):** **FullAttendant** opera atendimento conforme as permissões do teto Embedded (inclui `QueueRead`), só na organização da conexão e com as demais restrições vigentes; **CustomerOnly** tem acesso restrito aos clientes autorizados e ao subconjunto de operações permitido (hoje, lista de permissões vazia até a autorização por cliente da E2). A abrangência compartilhada **não** amplia nenhuma das duas. *Verificar na 07.3 contra `SessionAuthenticator` e ADR 0039 a 0041; nenhuma capacidade legítima existente é retirada.* |

**Prova na 07.3 (a produzir; não feita):** fila compartilhada entre duas organizações com usuários de cada uma; participação sem permissão no contexto ⇒ negada; testes de listagem, conteúdo, anexo, atribuição, transferência, recibo e agregação.

---

## 7. Recuperação operacional e redistribuição em lote (C10; preserva DE-E06-019 a 023)

### 7.1. Regras não negociáveis
1. **Nenhuma exceção ao bloqueio estrutural:** transferência, resposta, encerramento ou prioridade **não** partem de contexto empresarial inativo (origem verificada na efetivação, como hoje, R4-01). Itens nesse contexto aparecem como **bloqueados** e **seguem manuais**; a reativação **não reprocessa**.
2. Itens de tenant suspenso: **bloqueados** (gate de tenant).
3. A autoridade do solicitante é **reavaliada por item**, no momento de processar (não só ao confirmar o lote).
4. **Origem preservada (E07-05):** a recuperação em lote **não reescreve** `entered_at`, não usa o horário da intenção como origem e respeita a elegibilidade pela origem do pedido (§6.2); a reabilitação é ação explícita e auditável **por item**.

### 7.2. Fluxo
1. **Prévia** (somente leitura): lista os itens candidatos (usuário desativado, desconectado/indisponível prolongado, fila desativada) com `item_version`, atendente atual, destino proposto, e **classificação prévia** (apto, bloqueado e por quê). Gera `preview_token` com hash do conjunto.
2. **Confirmação:** o solicitante confirma com o token; o sistema cria `cc_recovery_batches` e `cc_recovery_batch_items` (um por item, estado inicial `Pendente`) e registra auditoria.
3. **Processamento** pelo Worker (ou síncrono em lotes pequenos), **item a item, uma transação por item** (não tudo-ou-nada).

### 7.3. Resultado por item (nunca agrupar falha com bloqueio)

| Estado | Significado | Reprocessa sozinho? |
|---|---|---|
| **Concluído** | efetivado ou já efetivado | n/a |
| **Bloqueado** | recusa de regra: contexto inativo (`StructureNotOperational`), tenant suspenso, destino sem capacidade/elegibilidade, falta de autoridade | **Não**; relatado, exige nova ação humana |
| **Ignorado por alteração concorrente** | `item_version`/responsável/`StateVersion` mudou desde a prévia, ou sessão encerrada/voltou à IA | **Não**; é correto não agir |
| **Falha** | erro transitório ou resultado ambíguo | Reprocessável por **retomada**, com limite de tentativas; ambíguo **nunca** reenviado cegamente (reconciliação) |

### 7.4. Idempotência e retomada
- `operation_id` por item = `batch:{batch_id}:{item_id}`, gravado em `queue_operations`: repetir devolve o resultado já registrado; `queue_item_history` tem índice único por operação.
- **Retomar** o lote reprocessa **apenas** `Pendente` e `Falha` com tentativas restantes; processo interrompido no meio retoma sem duplicar (cada item tem estado próprio).
- Operações pendentes de itens do lote seguem o **reconciliador** existente.
- Sem lote "para sempre": prazo de expiração do `preview_token` e do lote ativo (RT: 24 h).

---

## 8. Matriz de dependências entre módulos

Base: `docs/architecture/module-dependencies.json` v0.3 (levantamento): Identity→{Tenancy, Audit}; ContactCenter→{Conversations, Identity, Tenancy, Audit}; Agents→ContactCenter só `RequestHandoff`; sem módulo "Platform" (vive no host).

| Proposta | Arestas necessárias | Aresta nova? |
|---|---|---|
| **PA** (Alt. A) | Identity→Tenancy (abrir/fechar bloqueio), Identity→Audit | **Nenhuma** (existem). Se Alt. B: **Licensing→Identity, →Tenancy, →Audit** (nova, ADR + teste) |
| **PB** | Identity→Tenancy (contrato `OpenTenantBlock`/`CloseTenantBlock`, **novo comando no Contracts**, mesma aresta); gate no SharedKernel (campo aditivo) | **Nenhuma** |
| **PC** | ContactCenter→Identity (autorização efetiva, evento de usuário), →Tenancy (gate estrutural, abrangência), →Conversations (transições), →Audit | **Nenhuma**. Agents→ContactCenter continua só `RequestHandoff` |

Efeitos de contratos aditivos: `ITenantOperationGate` ganha as causas abertas; `AgentPresence` ganha `Desconectado`; nenhuma assinatura existente é removida.

### 8.1. Matriz de travas por fase real (E07-07)

**Princípio.** A parte A descreve o que o código **faz hoje** (leitura estática; nada executado); a parte B, o que as propostas **acrescentam**. **Não se propõe refatoração geral** para impor uma ordem única. Todas as travas são do **mesmo banco** (guarda do banco compartilhado, ADR 0044) e, salvo indicação, **de transação** (liberadas no commit ou no rollback).

**A. Caminhos existentes**

| # | Caminho (módulo: operação) | Conexão e transação | Ordem das travas | Liberação | Chamada a outro contexto com trava mantida |
|---|---|---|---|---|---|
| 1 | Identity: admissão, concessões, vínculos, mudança de limite, JIT, redefinição (`UserAdminStore.RunExclusiveAsync`, `UserService`, `UserStructureLinkService`) | Transação do `IdentityDbContext`; reentrante (R4-08); falha fechada | **só** `UserAdmissionLock` (advisory, exclusiva) | commit ou rollback | **Sim, só leitura:** `ValidateTargetAsync` lê a estrutura pelos contratos `IBusinessUnitDirectory`/`IStructureDirectory` (consulta direta ao banco do Tenancy, outra conexão, sem trava estrutural; cache não encontrado) **sob** a trava de admissão. Há **janela** entre essa leitura e o commit do Identity em que o Tenancy pode confirmar mudança; não se afirma defeito (plano da 07.1 §6.2) |
| 2 | Identity/Embedded: `SetIdentityStatusAsync`, `TryProvisionFederatedUserAsync` | Transação do Identity | `UserAdmissionLock` → linha do vínculo (`FOR UPDATE`) | commit ou rollback | Não identificada |
| 3 | Tenancy: estrutura (criar, atualizar, desativar, restaurar, abrangência) (`StructureStore.RunExclusiveAsync`) | Transação do `TenancyDbContext` | **Só** `StructureLock` **exclusiva** (`pg_advisory_xact_lock`); reentrante e falha fechada. **Não há chaves por entidade:** removidas pela solução definitiva do ADR 0044 §20.2 (a restauração registra o `txid` por gatilho; o julgamento é do gate) | commit ou rollback | Não chama o Identity (não encontrado). O Identity não participa da `StructureLock`: vê a estrutura só por leitura por contrato, **sem** coordenação com a trava (R02-05, revisão 4) |
| 4 | Conversations: transição, resposta oficial, reenvio e transferência (`HandlingService`) | Transação do `ConversationsDbContext` | linha da sessão (`FOR UPDATE`) → `StructureLock` **compartilhada** (transição, resposta oficial, reenvio e transferência) → `SessionLocationLock` **exclusiva apenas na transferência**. Transições comuns **não** tomam `SessionLocationLock`. Em `ContactLinkService` e na gravação sob estrutura do ContactCenter (linha 7) ela é **compartilhada** | commit ou rollback | **Sim, só leitura:** gate estrutural do Tenancy (outra conexão) lido **sob** as travas (R02-05, revisão 4) |
| 5 | ContactCenter: intenção sob capacidade (`SaveWithinCapacityAsync`) | Transação curta do `ContactCenterDbContext` | `cc-capacity:{fila}:{usuário}` (xact) | commit ou rollback; termina **antes** da execução (**a confirmar** em `BeginAndDriveAsync`) | Não |
| 6 | ContactCenter: execução da operação (`HandlingExecutor.DriveAsync`) | Conexão dedicada, **aberta enquanto durar** a trava | `cc-item:{item}` (**de sessão de banco**, `pg_try_advisory_lock`, 50×50 ms) → depois o caminho 4 | explícita (dispose) ou ao fechar a conexão | **Sim:** chama o Conversations (caminho 4) **com a trava do item mantida** |
| 7 | ContactCenter: gravação sob estrutura (`SaveUnderStructureAsync`) | Transação do `ContactCenterDbContext` | `StructureLock` **compartilhada** → `SessionLocationLock` **compartilhada** | commit ou rollback | **Sim, só leitura:** o callback `structureAllows` lê o gate estrutural (outra conexão) sob as travas |
| 8 | Receiver/Inbox: carimbo de recepção | Transação do Inbox | **Nenhuma trava.** O Receiver captura, sem trava nem espera, o *snapshot* transacional do PostgreSQL (`pg_current_snapshot()`, consulta curta antes da transação do Inbox) e o grava como `ReceiptSnapshot` no payload, com o instante da aplicação como reserva | commit ou rollback | Não chama outro módulo. O **julgamento** (`pg_visible_in_snapshot` contra `reactivated_txid`) é do Tenancy, via gate, depois (ADR 0044 §20.2) (R02-05, revisão 4) |

**B. Caminhos acrescentados pelas propostas**

| # | Caminho | Conexão e transação | Ordem proposta | Liberação | Chamada a outro contexto com trava mantida |
|---|---|---|---|---|---|
| N1 | Operação comercial e efetivação programada (PA) | Transação do Identity | `UserAdmissionLock` (coordenador **existente**) → linha do contrato (`FOR UPDATE`) | commit | **Não.** O Tenancy é chamado **depois do commit**, pela obrigação durável (§5.5) |
| N2 | Cadastro local transacional (07.1) | Transação do Identity | `UserAdmissionLock` (como o caminho 1). **Não se acrescenta** `StructureLock`: a estrutura é validada por **leitura** (como hoje) e o vínculo restritivo só **reduz** acesso | commit | Leitura do Tenancy sob a trava (como o caminho 1) |
| N3 | Abrir ou fechar causa de bloqueio (PB) | Transação do Tenancy | linha do tenant (`FOR UPDATE`) | commit | Não; a revogação de sessões do Identity ocorre **depois** do commit, por obrigação idempotente |
| N4 | Capacidade por usuário (PC) | Transação curta do ContactCenter | `cc-capacity-user:{tenant}:{usuário}`; **dois usuários ⇒ ordem crescente de identificador** | commit; **termina antes** da execução (como o caminho 5) | Não |
| N5 | Despachante e lote (PC) | Como os caminhos 5 e 6 | **Reutiliza** 5 e 6 sem acrescentar travas; `cc-dispatch` é só `try`, opcional | — | Como o caminho 6 |
| N6 | Alt. 2 do §5.8 (trava de operação do tenant), **se aprovada** | — | **Primeira** dos caminhos transacionais curtos que a usarem; **nunca** com chamada externa | commit | Não |

**C. O que está demonstrado e o que não está**
- **Matriz corrigida na revisão 4 (R02-05):** linhas 1, 3, 4 e 8 reescritas após conferência direta no código (o Receiver só captura *snapshot*; sem chaves por entidade na restauração; `SessionLocationLock` exclusiva só na transferência). Nenhuma refatoração e **nenhum deadlock demonstrado**.
- **Inversão documental demonstrada (corrigida):** a versão anterior afirmava que "estrutural → admissão" já era adquirida pelo coordenador atual e propunha a cadeia "estrutural → capacidade → item → sessão". **Nenhum** caminho lido toma as duas travas (o Identity não toma `StructureLock`; o Tenancy não toma `UserAdmissionLock`), e a ordem real do item é **item (sessão de banco) → sessão → estrutural → localização**, com a capacidade **fora** dela. O comentário de `UserAdmissionLock` diz que o Tenancy a usa; a busca estática **não** encontrou esse uso (divergência documental a conferir).
- **Deadlock ainda não comprovado:** **não** foi encontrado ciclo de espera entre as travas atuais. Pontos que **merecem prova** (não se afirma defeito): (i) o caminho 6 mantém a trava do item enquanto espera as travas do caminho 4; (ii) o caminho 1 mantém a admissão enquanto lê o Tenancy; (iii) o caminho 3 espera commits curtos do Receiver. Passa a haver ciclo **possível** se algum caminho tomar admissão e estrutural em ordens opostas. **Exigência para a 07.1:** nenhum caminho novo toma as duas, ou toma **estrutural compartilhada → admissão**, e um **teste prova que nenhum caminho faz o inverso**.
- **Reservas duráveis curtas preservadas:** a intenção gravada sob a trava de capacidade (caminho 5) continua sendo a reserva; nenhuma proposta a substitui por contador.

---

## 9. Cenários de falha e recuperação

| # | Falha | Efeito | Recuperação |
|---|---|---|---|
| F1 | Queda do Worker entre selecionar e efetivar | Nada gravado | Próxima varredura |
| F2 | Queda depois de gravar a intenção, antes da transição | Item com operação pendente | Reconciliador (30 s) conclui ou cancela; `operation_id` evita duplicar |
| F3 | Queda no meio de um lote | Itens em estados distintos | Retomada processa `Pendente`/`Falha` |
| F4 | Duas instâncias do despachante no mesmo item | Uma efetiva; outra recebe conflito | Próximo candidato; sem ação extra |
| F5 | Atendente desconecta com itens atribuídos | Estado calculado = Desconectado; itens permanecem | Sinal (alerta 15 min) e ação autorizada; **sem redistribuição automática** |
| F6 | Contexto desativado com itens na fila | Pendentes bloqueados | Reativação manual do contexto; **sem reprocessamento**; recuperação por ação humana nos termos da Etapa 06 |
| F7 | Falha ao aplicar a causa comercial depois da mudança comercial | Aplicação do comando **atrasada**: o tenant **não** opera (bloqueio preventivo, §5.10); regularização **não aplicada**: o tenant segue bloqueado, informado como "em aplicação" | Obrigação durável `Pendente` reentregue pelo agendador **até confirmação**; ordem por revisão (§5.5); **sem prazo garantido**; a sonda do `status` acusa a idade da pendência mais antiga |
| F8 | Falha na efetivação da redução | Alteração `Programada` ou `Bloqueada` | Reexecução idempotente; sem desativar usuários |
| F9 | Migração: tenant suspenso sem bloqueio | Invariante (a) falha | Diagnóstico acusa; preenchimento idempotente repete; **nunca reativa** |
| F10 | Resultado ambíguo de efeito externo | — | Nunca reenviado automaticamente (regra do CLAUDE.md); reconciliação |
| F11 | Relógio das instâncias | Corte de reativação comparado entre relógios de instâncias diferentes | **Ressalva do ADR 0044 (§16.3, item 5) mantida e não resolvida aqui:** os cortes de reativação usam o relógio da aplicação (premissa: relógios sincronizados, uma VM, ADR 0033); a ordem de **commit** vem de travas e `row_version`, **não de relógio**. Só no **domínio comercial novo** (efetivação de alteração programada) o instante de decisão é lido do banco (`now()`) **sob a trava**; isso **não** altera a ressalva dos cortes de reativação |
| F12 | Comando comercial atrasado chega depois de um mais novo | "Abrir" antigo entregue depois de "fechar" posterior | `revision` menor ⇒ `Stale`, sem efeito (§5.5) |
| F13 | Worker parado durante toda a suspensão e a reativação | Itens e intenções antigos ao voltar | Elegibilidade pela origem do pedido e cortes persistidos (§6.2, §5.8): nada antigo é distribuído nem efetivado |
| F14 | Corte final da migração com escritor antigo ainda ativo | Suspensão feita sem causa | Invariante (a) falha ⇒ novo código **não inicia**; reconciliação idempotente; divergência `Active` com causa aberta decidida por pessoa (§5.6) |

---

## 10. Parâmetros operacionais — avaliação e alternativas

| Parâmetro | Recomendação do proprietário | Avaliação | Alternativa fundamentada |
|---|---|---|---|
| Capacidade padrão | 5 (aprovada em C07) | Adequada; configurável por tenant | — |
| Distribuição padrão | Menor ocupação proporcional | Adequada; **depende da capacidade global** por usuário | — |
| Desempate | Circular | Adequado, implementado como **última atribuição** (§6.4) | — |
| Horário da fila | 24 h | Adequado | — |
| Prioridade padrão | Normal | Adequada | — |
| SLA | Opcional, desabilitado | Adequado | — |
| **Tolerância de desconexão** | 60 s (**nova**, não aprovada) | **Pode gerar falsos desconectados**: navegadores costumam limitar temporizadores de abas em segundo plano (conhecimento geral, **não verificado** aqui); com heartbeat de 20 s, 60 s tolera ~2 perdas | **Padrão 120 s**, mínimo configurável 30 s, máximo definido; ajustar após homologação com medição real. Manter 60 s é viável se o heartbeat vier de conexão persistente |
| **Alerta de indisponibilidade prolongada** | 15 min (**novo**) | Razoável como **sinal**, já que não há redistribuição automática | Configurável por fila, com padrão 15 min; limite inferior para evitar ruído |
| Motivos de pausa | Intervalo, almoço, reunião, treinamento, outros | Adequado; "outros" **sem texto livre** (privacidade e padronização) | Nota opcional curta só se o proprietário pedir |
| Disponibilidade por confirmação | Sim | Adequada (C06) | — |
| Sem redistribuição por desconexão | Sim | Adequado; exige sinalização para não "esconder" itens | — |
| Espera excessiva (C08) | **não informado** | **PI-03 continua**: limiar por fila e prioridade, sugerido sem valor | Tornar configurável, sem padrão numérico |
| Precedência de capacidade | não informado | Proposta: **menor entre** capacidade global do usuário e (se existir) limite da fila; o limite da fila nunca amplia a global | Decisão do proprietário (PI-03) |

Nenhum preço comercial é proposto. Nenhuma exclusão automática nova após cancelamento: valem as retenções vigentes ([RETENCAO-DE-DADOS.md](RETENCAO-DE-DADOS.md)); **PI-04** (retenção após encerramento) segue com definição própria, **sem** novo expurgo.

---

## 11. Tenants de demonstração, treinamento e sandbox (014.14; PI-08)

**Proposta.** **Não** acrescentar tipo de ambiente ao Tenancy (`TenantKind` é só `Commercial`/`Platform`). A classificação entra na **situação comercial** do Licensing (PA), como **gratuidade autorizada com categoria explícita** (Demonstração, Treinamento, Sandbox, Desenvolvimento), concedida **só** por permissão comercial da BImeta, com motivo, vigência opcional e auditoria.

Garantias:
- **Nunca por inferência de nome, slug ou domínio.** O código não lê o nome.
- **Sem exceção de segurança ou de acesso:** mesmas permissões, trava, gate e isolamento; a categoria só afeta **a exigência de contrato**.
- Existentes (inclusive `demo-ia`) **não mudam sozinhos**: continuam "Legado sem contrato" até regularização individual (014.14).
- Alternativa descartada: atributo de ambiente no Tenancy (exige emenda do contrato público de Tenancy e tende a ser lido como "modo de teste" por outros módulos).

---

## 12. Indicadores e SLA — fórmulas propostas (RT, **não aprovadas**; revisão 2, E07-09)

> **Pertence à 07.6** e **não bloqueia** as subetapas 07.1 a 07.5. O significado empresarial de **T1** e as fórmulas continuam **propostas pendentes de aprovação** (PI-02, PI-13).

### 12.1. Convenções

- **Ciclo de atendimento humano** `C = (tenant, sessão, n)`: nasce na **solicitação de atendimento humano** (`T0`) e termina no **encerramento** (`T3`). Reabertura ou nova solicitação cria o ciclo `n+1`. Agregar sempre sobre **ciclos**, nunca por junção com participações, equipes ou vínculos.
- **Instantes** em UTC (`timestamptz`); horário operacional no **fuso do contexto operacional da fila**.
- **Eventos:** `T0` = `queue_items.entered_at` do ciclo; `T2` = primeira atribuição; `T3` = encerramento; **`T1` = primeira resposta humana**, cujo **significado empresarial é proposta pendente** (PI-13). Recomendação: **T1 = instante em que a resposta humana foi REGISTRADA no Conversations** (fato sob controle do produto, que não depende do provedor). Aceitação pelo canal, entrega e falha são **fatos separados** (12.2); nenhum substitui T1 sem decisão do proprietário.
- **Não contam** como primeira resposta: IA, mensagens automáticas, modelos enviados pelo sistema, notas internas. `T1` é **dado novo a gravar** (hoje não há coluna nem registro no histórico).

### 12.2. Registro, aceitação, entrega e falha: fatos distintos

Para a resposta que define T1 (e para cada mensagem humana de saída) o produto distingue, **sem fundir**:

| Fato | Significado | Fonte |
|---|---|---|
| **Registro** | A mensagem humana foi aceita pelo Conversations (há `MessageSeq`) | Conversations (`RegisterHumanReply`) |
| **Aceitação pelo canal** | O provedor aceitou o envio | Channels (Sender) |
| **Entrega** | Confirmação de entrega ou leitura pelo provedor | Channels (evento do provedor), **quando existir** |
| **Falha ou resultado incerto** | Falha definitiva ou `SendUnknown` | Channels |

O **cumprimento do prazo** usa **T1 (registro)** por padrão, com **contagens auxiliares separadas** de respostas **aceitas**, **entregues** e **com falha ou incertas**. **Nunca** se soma uma falha a "cumprido" nem a "violado": resposta registrada **dentro do prazo** e com **falha definitiva** de envio aparece como **cumprida no registro e com falha de entrega** (sinal de recuperação, C10). **Resultado incerto** fica em categoria própria até a reconciliação (nunca reenviado automaticamente). Tomar aceitação ou entrega como T1 é **alternativa** que depende de decisão do proprietário e de dado confiável do provedor; **não adotada por padrão**.

### 12.3. Primeira resposta × resolução: duas metas independentes

**O ciclo permanecer aberto não torna violada uma meta de primeira resposta já cumprida.** A regra "aberto com prazo vencido ⇒ violado" vale **por meta**, não pelo ciclo.

| Meta | Avaliada em | Estados |
|---|---|---|
| **Primeira resposta** (`deadline_fr = T0 + meta`, horas corridas ou operacionais) | `T1`, quando existe; senão o instante de avaliação | **Cumprida** (`T1 ≤ deadline_fr`); **Violada** (`T1 > deadline_fr`, ou sem T1 e `agora > deadline_fr`); **Em andamento** (sem T1 e `agora ≤ deadline_fr`). **Decidida (cumprida ou violada), não muda mais** |
| **Resolução** (`deadline_res = T0 + meta`, opcional) | `T3`, quando existe; senão o instante de avaliação | **Cumprida** (`T3 ≤ deadline_res`); **Violada** (`T3 > deadline_res`, ou aberto com `agora > deadline_res`); **Em andamento** |

Caso corrigido: resposta humana em 3 min com meta de 5 min e ciclo aberto há 2 h com meta de resolução de 4 h ⇒ **primeira resposta cumprida; resolução em andamento**. Na versão anterior, "ciclo aberto com prazo vencido = violado" o classificava como violado.

### 12.4. Coorte de medição (sem recontagem entre períodos)

- Cada meta de cada ciclo tem **um único instante de decisão**: `T1` (primeira resposta), `T3` (resolução) ou, sem eles, o instante em que o prazo **venceu** (`deadline`). A **coorte do período P** = metas **decididas em P** por esse instante. Uma meta é contada **uma vez**, no período em que foi decidida; mudar de estado depois (p. ex. o ciclo seguir aberto) **não** a recontabiliza.
- **Em andamento** não entra em período algum: aparece como **idade corrente** (indicador instantâneo, não de coorte).
- **Volumes** usam `T0`; **tempos** usam o instante de decisão da respectiva medida. Totais de medidas diferentes **não se somam** sem rótulo.
- Reabertura: novo ciclo, nova coorte. Transferência não reinicia nem pausa o relógio.

### 12.5. Definições dos indicadores

| Indicador | Fórmula | Denominador | Observações |
|---|---|---|---|
| **Primeira resposta humana (tempo)** | `T1 − T0` | Ciclos com `T1` decidida em P | Sem T1 ⇒ "pendente de resposta" (idade corrente) |
| **Espera** | por passagem: `atribuição − entrada na fila` | Passagens atribuídas em P | Transferência gera nova passagem; não reinicia o ciclo |
| **Atendimento (tempo)** | `T3 − T2` | Ciclos encerrados em P | |
| **Resolução total** | `T3 − T0` | Ciclos encerrados em P | Soma as passagens |
| **Taxa de transferência** | ciclos com ≥ 1 transferência ÷ ciclos atendidos por humano | Ciclos com `T2` em P | IA→humano não é transferência humana |
| **Ocupação** | `atribuídos ÷ capacidade global efetiva` (instantânea) | Atendentes disponíveis | Pendências sem atendente não entram |
| **Pendentes** | ciclos `Waiting` agora; idade = `agora − T0` | — | Um item aberto por sessão (índice) |
| **Precisam de recuperação** | itens de usuário inativo ou desativado, ou desconectado além do alerta; **respostas com falha de envio** | — | Calculado, não persistido |
| **SLA de primeira resposta** | cumpridas ÷ (cumpridas + violadas) | Metas de primeira resposta **decididas em P** com SLA aplicável | Sem SLA e em andamento ficam fora |
| **SLA de resolução** | idem, para a meta de resolução | Metas de resolução decididas em P | Independente da primeira resposta |

### 12.6. Regras de política

- **Política** versionada e imutável após uso, por (fila, prioridade): meta de primeira resposta e, opcionalmente, de resolução; modo horas corridas ou horário operacional. **Desabilitado por padrão.**
- **Prazo congelado no início do ciclo** (`policy_id/versão`, `deadline_fr`, `deadline_res` em `T0`): política posterior não altera ciclos existentes (**recomendação A**; recalcular a cada mudança de prioridade é mais flexível e muito mais difícil de auditar).
- **Horário operacional:** o relógio só corre nas janelas e fora de `queue_closures`, no fuso da fila; horário de verão conta pelo instante UTC real; janela alterada depois não muda o `deadline` já calculado.
- **Transferência** segue a política do ciclo; **reabertura** abre ciclo novo; **humano→IA→humano** com novo pedido = novo ciclo.

### 12.7. Agregação sem duplicidade e isolamento

- Fato único: uma linha por **meta de ciclo** (`cc_cycles` + decisões), com `queue_id`, contexto (organização, unidade, setor) e prioridade **no momento do ciclo**.
- Filtro de escopo **na linha**: tenant ∧ contexto ∈ abrangência efetiva do consultante (**contexto efetivo do recurso**, §6.8) ∧ fila ∈ filas supervisionadas. **Sem junção a membros ou equipes** ⇒ sem fan-out. Por atendente: o **responsável do ciclo**.
- Totais do tenant inteiro só com permissão do nível do tenant; contextos fora da abrangência não aparecem nem nos totais.
- Persistência (07.6): colunas ou tabela aditivas para `T1` (e os fatos aceitação, entrega e falha), `policy_id`, `deadline_fr`, `deadline_res` e `decided_at` por meta. O histórico atual **não basta** para `T1`.

**Estas fórmulas não são decisões aprovadas.** PI-02 e PI-13 continuam abertas até aprovação expressa.

---

## 13. Planejamento revisado das subetapas

### 13.1. Sequência refinada

| Subetapa | Conteúdo | Propostas de ADR |
|---|---|---|
| **07.0 (planejamento, já)** | Ratificar PA, PB e PC; fixar a fronteira comercial **antes** de codificar a 07.1 | PA, PB (decisão) |
| **07.1** | Gestão de usuários (A01–A03; BL-38, 58, 60, 61 aplicáveis) | PA §4.6 (ordem de travas) |
| **07.2A** | Estrutura comercial: tabelas, versões, contratos, condições, histórico, simulação (014.1–014.6, 014.10, 014.17 simulado) | PA |
| **07.2B** | Operações comerciais: ampliação, redução, cancelamento, experimentação, autocontratação, programadas, causa comercial (014.7–014.9, 014.11–014.16) | PA, PB |
| **07.3** | Estrutura de atendimento: habilitação, equipes, filas, abrangência (C01–C04; BL-33/34/47/48) | PC |
| **07.4** | Distribuição operacional: despachante, capacidade, presença, horários (C05–C07) | PC |
| **07.5** | Transferências e recuperação (C08–C10; BL-32/35) | PC §7 |
| **07.6** | Supervisão, indicadores, SLA (D01–D03) | §12 |
| **07.7** | Validação integrada, E01/E02, homologação | — |

### 13.2. Critérios objetivos de **entrada** e **saída**

| Subetapa | Entrada (todos obrigatórios) | Saída |
|---|---|---|
| **07.1** | Autorização expressa; **definições arquiteturais do §13.4(1)** aprovadas (PA ao menos quanto ao local, Alt. A, e à ordem de travas da §8.1; fundação da 07.1 da §4.8) e **critérios do §19.3** cumpridos; plano detalhado aprovado (contratos, matriz de permissões, UX, testes — exigência do CLAUDE.md para o assistente interno vale por analogia e é boa prática aqui); ambiente de teste PostgreSQL 5433 com **banco descartável** | Cenários 1–3 e 10 com PostgreSQL real verdes; **0 P0/P1**; ADR 0042/0044 sem regressão; auditoria alta + reauditoria; homologação de usuários aprovada |
| **07.2A** | 07.1 encerrada; PA ratificada; **formato monetário e arredondamento aprovados**; **sem valores reais no código** (PI-06 só como fixture sintética) | Aritmética (marginal, proporcional) provada; faixas sem lacuna; versões imutáveis; legados intactos; nenhuma rota de tenant altera limite |
| **07.2B** | 07.2A encerrada; **PB ratificada**; migração de suspensos **ensaiada em banco descartável** com relatório de invariantes; D-01 emenda ratificada; PI-09 (ocupação acima do alvo) decidida; **correções de código E07-01, E07-02 e E07-03 (e E07-04, se o acesso restrito for ativado) feitas e testadas, e migração E07-08 ensaiada (§13.4(2))** | C1–C10 (§4.7) verdes; suspensão com causas independentes (cenário 9); migração com 0 reativações; auditoria alta + reauditoria |
| **07.3** | 07.1 encerrada (07.2 não é pré-requisito); PC ratificada (ao menos modelo de equipes e abrangência); BL-33 (setor sem unidade) planejado; **E07-06 (autorização pelo contexto efetivo, §6.8) incluída no plano** | Isolamento e abrangência provados; sem duplicidade direta×indireta; D-04 refletida na interface; auditoria direcionada |
| **07.4** | 07.3 encerrada; PC §6 ratificada; **PI-03 decidida** (tolerância, precedência); **E07-01 corrigida e PI-14 decidida**; **E07-05 incluída**; mudança de comportamento do supervisor comunicada (C07 já aprovada; PI-10 reclassificada) | Cenários 11–12 verdes com **várias instâncias do Worker**; nenhuma atribuição acima de capacidade; heartbeat/tolerância medidos; auditoria alta + reauditoria |
| **07.5** | 07.4 encerrada; PC §7 ratificada; D-03 confirmada | Lote idempotente e retomável (cenário 14); bloqueios estruturais **sem exceção**; auditoria alta |
| **07.6** | 07.4 e 07.5 encerradas; **PI-02 decidida** (fórmulas aprovadas); `T1` definido (PI-13; §12.2) | Isolamento e ausência de duplicidade (cenário 15); fórmulas reproduzidas por teste com dados sintéticos; auditoria direcionada |
| **07.7** | 07.1–07.6 encerradas | Validação completa em **rodada única**, E2E Standalone/Embedded sem sessão/licença duplicada, BL-63 e roteiro de homologação executados |

### 13.3. Auditorias independentes intermediárias (proporcionais ao risco)

| Ponto | Escopo | Gravidade potencial | Forma |
|---|---|---|---|
| Fim da 07.1 | Elevação de privilégio, janela com a organização inteira, trava, BL-58 | Alta | Auditoria completa + reauditoria direcionada |
| **Fim da 07.2A** | **Modelo e aritmética** (ainda sem efeito sobre vagas) | Média | **Direcionada** (cobrança e imutabilidade) |
| Fim da 07.2B | Atomicidade contrato×limite×admissão, suspensão por causas, migração | **Crítica** | Completa + reauditoria |
| Fim da 07.3 | Isolamento e abrangência | Média | Direcionada |
| Fim da 07.4 | Concorrência de distribuição e capacidade em várias instâncias | **Crítica** | Completa + reauditoria |
| Fim da 07.5 | Efeitos colaterais, lote, bloqueios estruturais | Alta | Completa |
| Fim da 07.6 | Isolamento de agregações; correção das medidas | Média | Direcionada |
| 07.7 | Versão estabilizada | — | **Validação completa única** (METODOLOGIA §10) |

Entre as auditorias, apenas **testes automatizados de regressão** e autoavaliação; **sem nova auditoria completa por correção isolada**.

### 13.4. Exigências separadas por natureza (revisão 2)

**(1) Definições arquiteturais necessárias antes da 07.1** (decisão ou ratificação; sem código): (a) PA, alternativa A (ou B), e o contrato de revalidação da autoridade (§4.8); (b) matriz de travas por fase real (§8.1) com a exigência de que nenhum caminho novo tome admissão e estrutural fora da ordem (§8.1.C); (c) o desenho do cadastro local atômico (§4.8, "fundação da 07.1"). **Não dependem de:** SLA, preços reais, PB, PC, nem das correções de código E07-01 e E07-02.

**(2) Correções de código obrigatórias antes de cada subetapa afetada** (**todas pendentes; corrigir o texto não as resolve**):

| Correção | Antes de |
|---|---|
| E07-01: gate de tenant e corte no ponto de efetivação do Conversations (§5.8) | **ativar a suspensão comercial automática (07.2B)** e o despachante (07.4) |
| E07-02: gate de tenant e corte no ponto final de admissão da Capability (§5.9) | **ativar a suspensão comercial automática (07.2B)** |
| E07-03: revisão monotônica e obrigação durável Identity→Tenancy (§5.5) | 07.2B |
| E07-04: sessão restrita (marca, revalidação, lista permitida, §5.4) | 07.2B, só se o acesso comercial restrito for ativado |
| E07-08: migração com controle de escritores e invariantes (§5.6) | 07.2B (migração antes do código novo) |
| E07-06: autorização pelo contexto efetivo (§6.8) | 07.3 |
| E07-05: elegibilidade pela origem do pedido (§6.2) | 07.4 |
| E07-09: primeira resposta × resolução, coorte (§12) | 07.6 |

**(3) Decisões empresariais ainda necessárias** (sem reabrir as aprovadas, p. ex. a capacidade respeitada pelo supervisor, C07): PI-02 e PI-13 **só para a 07.6**; PI-06 (valores reais) **só para o uso comercial real**, com fixture sintética até lá; PI-03, PI-04, PI-07, PI-08.

**(4) Podem aguardar:** PI-02, PI-13, PI-06 (valores reais), PI-04, PI-08, PI-03 (até a 07.4), PI-15 (reabilitação) e PI-14 (até a 07.2B). **Não é exigido** resolver SLA nem aprovar preços reais para iniciar a 07.1.

---

## 14. Backlog — reconciliação (revisão 2; **nenhum item encerrado ou reclassificado por alteração documental**)

Cada item permanece **aberto** até haver código, teste e auditoria. A última coluna é o critério **proposto** de encerramento.

| Item | Tratamento proposto | Subetapa | Encerra quando |
|---|---|---|---|
| BL-32 | Recuperação de sessões sem turno e de entrada pendente | 07.5 | Componente com teste de retomada, sem exceção às DE-E06-019 a 023 |
| BL-33 | Setor sem unidade e propriedade do setor compartilhado (07.3); modelo de distribuição (07.4) | 07.3, 07.4 | Setor sem unidade tratado nos módulos de atendimento com teste de isolamento; distribuição provada com várias instâncias |
| BL-34 | Restrição por vínculo nos módulos de atendimento tocados; **o restante segue módulo a módulo** | 07.3 | Autorização pelo contexto efetivo provada nos módulos tocados (§6.8) |
| BL-35 | Turno já admitido em contexto bloqueado: cancelar. **A ressalva operacional P2 registrada no ADR 0044 §12 permanece** | 07.5 | Cancelamento do turno no contexto bloqueado, com teste; a ressalva não se dispensa por texto |
| BL-38 | Cadastro local transacional com vínculos | 07.1 | Cadastro, concessões, vínculos e auditoria atômicos, provados com falha injetada |
| BL-47 | Situação por organização atendida na tela de setores | 07.3 | Tela e teste |
| BL-48 | `coverage` permanente tratado como suspensão; reprocessamento ocioso | 07.3 ou 07.5 | Modelo de abrangência revisado, com teste |
| BL-58 | Revalidar a autoridade **sob a trava** (padrão obrigatório também nas operações comerciais e do operador da plataforma, §4.8) | 07.1 (e 07.2B) | Teste de perda de autoridade entre a leitura e a trava |
| BL-60 | Auditoria direta posterior ao commit ⇒ **outbox transacional** nas operações tocadas; as comerciais já nascem no outbox | 07.1 (usuários tocados), 07.2B | Falha injetada deixa operação e auditoria juntas ou nenhuma |
| BL-61 | Identity/frontend (07.1): tela de auditoria de usuários (`descricaoDoMotivo`); teste do UI-08 no nível do `App`; listas de códigos de motivo geradas a partir do contrato. Workflows/Channels/frontend (07.3): nomes de canal nas ativações de fluxo | 07.1 e 07.3 | Itens entregues por subetapa |
| BL-63 | Verificação operacional do Worker (`status`): **item do roteiro de homologação**; reforçada pelo `DistributionDispatcher` e pelo `LicensingScheduler` | 07.7 (e por subetapa que acrescente serviço) | Roteiro executado |
| **BL-28** | **Condição anterior à exposição pública**; **não** é puxado para subetapa alguma; mais crítico com as permissões comerciais | — (antes da exposição pública) | 2FA da plataforma implementado e provado |
| BL-25, BL-43/44, BL-50 a BL-57, BL-59, BL-62 | Sem relação direta ou sem alteração; **nenhum** é puxado | — | — |

---

## 15. Critérios de aceitação e testes (acréscimos desta rodada)

- **Regra negativa não pode passar com conjunto vazio** (BOUNDARIES §8): o teste de rotas do tenant e os de arquitetura devem provar que o conjunto inspecionado não é vazio.
- **PostgreSQL real, banco descartável**, sem tocar o banco de demonstração; fixtures sintéticas.
- **Concorrência:** testes com **múltiplos processos/instâncias** do despachante e do agendador (não só tarefas no mesmo processo).
- **Aceite da PB:** (a) fechar a causa comercial com Administrativa aberta mantém `Suspended` e `reactivated_at`; (b) migração: contagem de suspensos idêntica; (c) nenhum consumidor da §2.1 muda de comportamento com uma única causa; (d) sessão restrita só vê o conjunto comercial.
- **Aceite da PC:** nunca duas atribuições do mesmo item; nunca ocupação > capacidade global sob concorrência; despachante ignora tenant suspenso e contexto inativo; lote com os quatro resultados distintos e retomada sem duplicidade.
- **Aceite da PA:** C1–C10 (§4.7); contrato, limite, histórico e auditoria atômicos (falha injetada em cada passo deixa **nada** gravado).
- **Aceite da revisão 2 (a provar na subetapa indicada em §19.1):** suspensão não admite novo efeito de atendimento nem chamada de Capability (E07-01/02); comando comercial obsoleto é rejeitado (`Stale`) e a repetição é idempotente (E07-03); toda rota fora da lista permitida é negada em sessão restrita, com enumeração não vazia (E07-04); item anterior ao corte não é distribuído, mesmo com o Worker parado (E07-05); migração com invariantes (a) a (f) e rollback sem descartar causas (E07-08); primeira resposta cumprida nunca vira violada por o ciclo seguir aberto (E07-09).
- **Auditoria obrigatória:** toda operação comercial e de lote grava no outbox transacional na mesma transação; **nenhum valor comercial, senha ou token** em logs, auditoria ou documentos.

---

## 16. Pendências empresariais efetivamente restantes

Respondidas e **não** reperguntadas: classe das aprovações (PI-05); parâmetros listados no §10 como recomendação aceitável; regras de equipes, capacidade e distribuição (C02–C07).

| Id | Pendência real | Observação |
|---|---|---|
| PI-01 | DE-E07-001 a 013 originais | Não recuperadas |
| PI-02 | **Aprovação das fórmulas de SLA** (§12) | Só propostas |
| PI-03 | **Decidir** tolerância (60 s × 120 s), alerta, limiar de espera excessiva, precedência de capacidade, nomes de permissões de supervisão | Valores de tolerância e alerta são **novas recomendações** |
| PI-04 | Retenção após o encerramento contratual | Sem novo expurgo; definição própria |
| PI-06 | Valores e políticas comerciais reais | Nenhum preço proposto |
| PI-07 | Quem é o "responsável comercial autorizado do tenant"; catálogo de permissões | Sem perfil fixo |
| PI-08 | Marcação de ambientes | Proposta em §11 (não aprovada) |
| **PI-09 (novo) — ENCERRADA em 06/12/2026 (G05)** | Efetivação de redução com ocupação acima do alvo: **bloquear** (recomendado) ou efetivar | §4.5 |
| **PI-10 (novo; reclassificado na rev. 2)** | O supervisor **respeitar a capacidade** é **decisão empresarial já aprovada** (C07: "supervisor não ignora informalmente os limites"); **não é reaberta**. O que resta é uma **mudança de comportamento do código** (hoje `AssignAsync` ignora `MaxItemsPerAgent`), a executar na 07.4 com comunicação e auditoria | §6.4 |
| **PI-11 (novo; subsumida na rev. 2)** | D-13: o reconciliador do ContactCenter consulta o gate de tenant? **Subsumida** por §5.8 (o gate é consultado no **ponto de efetivação**, qualquer que seja o chamador); resta **PI-14** | §5.8 |
| **PI-12 (novo) — ENCERRADA em 06/12/2026 (G01: alternativa A)** | Alternativa PA: **A (Identity)** ou **B (Licensing + mecanismo transacional)** | §4.2, §4.8 |
| **PI-13 (novo; ampliada na rev. 2)** | Fonte e **significado empresarial de `T1`** (registro × aceitação pelo canal × entrega), e tratamento da resposta registrada com falha de envio | §12.1, §12.2 |
| **PI-14 (novo, rev. 2) — ENCERRADA em 06/12/2026 (G02: Alt. 1)** | Ordenação do gate de tenant no ponto de efetivação: **Alt. 1** (leitura confirmada, janela residual aceita; recomendada) ou **Alt. 2** (trava de operação do tenant) | §5.8 |
| **PI-15 (novo, rev. 2) — ENCERRADA em 06/12/2026 (G03: alternativa B)** | Reabilitação explícita de itens anteriores ao corte **de tenant** (`eligible_from`, auditoria, origem preservada) | §6.2 |

---

## 17. Riscos classificados por severidade potencial

| Sev. | Risco | Mitigação proposta |
|---|---|---|
| **Crítica** | **Reativação inadvertida** de tenants suspensos na migração (PB) | §5.6: aditiva, `status` intocado, escritores antigos parados no corte, invariantes, ensaio em banco descartável, rollback **sem descartar causas** |
| **Crítica** | **Atribuição duplicada/excedente** sob concorrência multi-instância (PC) | §6.3–6.4; testes multiprocesso; trava por usuário |
| **Crítica** | **Divergência contrato×limite** (PA) | Transação única + trava única + invariantes; Alt. D rejeitada |
| Alta | Regularização comercial removendo suspensão administrativa/segurança | Causas independentes; serviço comercial sem permissão sobre as outras |
| Alta | Furar bloqueio estrutural em recuperação/lote | §7.1; mesma efetivação que já recusa; testes negativos |
| Alta | Elevação de privilégio no cadastro local (07.1) | BL-58; revalidação sob a trava; transação única |
| Alta | Suspensão comercial deixando ContactCenter concluir operações (D-13) | Gate de tenant no ponto de efetivação (§5.8); PI-14 |
| Média | Falsos "desconectados" por temporizadores de abas em segundo plano | Tolerância 120 s; medir na homologação |
| Média | Mudança de comportamento do supervisor (limite de capacidade) | C07 já aprovada (PI-10 reclassificada); comunicação e auditoria |
| Média | Atraso **sem limite garantido** na aplicação do comando ao Tenancy (a barreira **não** depende dele) | Bloqueio comercial preventivo (§5.10), revisão monotônica, obrigação durável, sonda da idade da pendência (§5.5); **nenhum prazo é prometido** |
| Média | Agregações com dupla contagem ou vazamento | §12.4: agregação sobre ciclos, sem junções de participação |
| Média | Crescimento do Identity (Alt. A) | Pastas e portas isoladas; critério de extração |
| Baixa | Arredondamento monetário divergente | Regra única, testada, aprovada antes da 07.2A |
| Baixa | Carga do heartbeat | 1 atualização por 20 s por atendente; revisar com medição |
| **Alta** | **Defeito atual (não só proposto):** efetivação de atendimento (E07-01) e chamada de Capability (E07-02) com o tenant suspenso, sem gate de tenant no ponto final | §5.8 e §5.9; **pendente de correção de código e testes**, obrigatória antes da 07.2B |
| Alta | Comando comercial obsoleto sobrescrevendo estado posterior (E07-03) | Revisão monotônica, `Stale`, obrigação durável (§5.5) |
| Alta | Sessão comercial restrita alcançando recurso operacional por vínculo, API ou token anterior (E07-04) | Marca persistente, revalidação por requisição, lista permitida com teste de enumeração (§5.4); sem a prova, o acesso restrito fica desligado |
| Alta | Item antigo distribuído após a reativação com intenção de horário novo (E07-05) | Elegibilidade pela origem do pedido e cortes persistidos (§6.2) |
| Média | Autorização de fila compartilhada pela organização da fila (E07-06; **risco de projeto**, sem vazamento demonstrado) | Contexto efetivo do recurso (§6.8); prova na 07.3 |
| Média | Deadlock por inversão de travas (E07-07; **não comprovado**) | Matriz por fase real (§8.1); teste de ausência de ordem invertida na 07.1 |
| Média | Primeira resposta cumprida classificada como violada; recontagem entre períodos (E07-09) | Metas independentes e coorte pelo instante de decisão (§12.3, §12.4) |

---

## 18. Restrições desta rodada

Não foram: alterado código-fonte ou teste; executada migration; alterados dados; feitas chamadas reais a provedores, WhatsApp ou ERPs; feito commit, push, merge, rebase, reset; alterada a branch principal; publicado algo externamente; **promovida qualquer proposta a ADR aceito**. Na **revisão 2** (06/12/2026), além disso: não foram executados testes, build, migration nem operação de banco; **os defeitos E07-01 e E07-02 do código atual continuam pendentes** de correção de código e de testes. **Aguarda a reauditoria pontual do Codex e a autorização expressa do proprietário.** **Revisão 3 (Prompt 03):** também sem código, teste, build, migration, banco, stage, commit ou push; **nenhum ADR promovido a Aceito; nenhum achado declarado resolvido; a 07.1 não foi iniciada.**

---

## 19. Resposta à auditoria independente 01 (Codex; HEAD auditado `f11f314`) — revisão 2

**Natureza.** Ajuste documental. **Uma correção documental não significa defeito de código resolvido.** Nada aqui é ADR aceito.

### 19.1. Matriz E07-01 a E07-09

| Achado | Ajuste documental | Seção | Pendência de código | Teste futuro necessário | Subetapa e gate |
|---|---|---|---|---|---|
| **E07-01** efetivação sob suspensão | Contrato no **ponto de efetivação**; distingue intenção, efeito, reconhecimento idempotente, não admitida × admitida e projeção; corte `IntentStartedAt < OperationalSince`; Alt. 1 × 2 (PI-14) | §5.8, §2.1, §5.7 | **Sim, pendente:** o Conversations e o ContactCenter não consultam o gate de tenant | Suspensão com intenção pendente; `AlreadyApplied` e projeção sob suspensão; intenção anterior à reativação; Worker parado; sem gate | Antes de ativar a suspensão comercial automática (**07.2B**) e do despachante (**07.4**) |
| **E07-02** admissão de Capabilities | Verificação persistida do tenant e do corte no **ponto final** (antes do conector); admissão do turno não vale para a Capability posterior; preserva falha fechada, conclusão das admitidas, sem reenvio de incerto, sem trava na chamada externa | §5.9 | **Sim, pendente:** `CapabilityExecutionService` só consulta o gate estrutural | Suspensão entre preparação e ponto final; criada antes da reativação; confirmação tardia; gate indisponível | Antes da **07.2B** |
| **E07-03** ordenação comercial | `revision` monotônica; `Stale`, `AlreadyApplied`, conflito de igualdade; obrigação durável; **sem promessa de 30 s**; só a causa Comercial | §5.5, §4.8 | Não existe ainda (proposta) | Comando antigo após novo; repetição; indisponibilidade do Tenancy; preservação das outras causas | **07.2B** |
| **E07-04** sessão restrita | Marca persistente, revalidação por requisição, lista permitida (rota e verbo), `IsRestricted` em vínculos, tabela de vias (fila, responsável, API, tokens, Embedded) | §5.4 | Não existe ainda; hoje suspensão = nenhum acesso (seguro) | Enumeração de **todos** os endpoints (conjunto não vazio); token anterior; Embedded; causa Administrativa/Segurança | **07.2B**, só se o acesso restrito for ativado |
| **E07-05** item antigo após reativação | Elegibilidade pela **origem do pedido** e cortes persistidos; `IntentStartedAt` = origem; reabilitação explícita e auditável (`eligible_from`); funciona com Worker parado | §6.2, §7.1, §9 (F13) | Não existe ainda (despachante é novo) | Item anterior à suspensão com Worker parado; reabilitação; contexto estrutural manual | **07.4** (PI-15) |
| **E07-06** filas compartilhadas | Autorização pelo **contexto efetivo do recurso**; tabela por superfície (listagens, conteúdo e anexos, atribuições, recibos, agregações, Embedded); **sem afirmar vazamento atual** | §6.8, §12.7 | Verificar `QueueAccess` e `AuditedAccess` na 07.3 | Fila compartilhada entre organizações; participação sem permissão no contexto | **07.3** |
| **E07-07** ordem de travas | Matriz por **fase real** (existentes e acrescentados): conexão, transação, ordem, liberação, chamadas com trava; **inversão documental demonstrada × deadlock não comprovado**; sem refatoração geral; usuários em ordem de id | §8.1, §4.6, §6.4 | Nenhuma correção; um ponto a provar (item mantido durante chamada ao Conversations) | Nenhum caminho toma admissão e estrutural em ordem invertida; capacidade termina antes do item | **07.1** (exigência) e **07.4** |
| **E07-08** migração e rollback | Aditiva; preserva suspensões e histórico; escritores antigos parados no corte; reconciliação Active × Suspended; invariantes (a) a (f); recuperação parcial; rollback **sem descartar causas** | §5.6, §9 (F14) | Não existe ainda | Relatório prévio; invariantes; preenchimento parcial reexecutado; rollback pós-uso | **07.2B** (antes do código novo) |
| **E07-09** indicadores e SLA | Primeira resposta × resolução como **metas independentes**; coorte pelo instante de decisão; registro × aceitação × entrega × falha; fórmulas e T1 **continuam propostas** | §12 | Não existe ainda (T1 é dado novo) | Resposta no prazo com ciclo aberto; coorte sem recontagem; falha de envio | **07.6** (não bloqueia as anteriores) |

### 19.2. Decisões que dependem do proprietário

**Decididas em 06/12/2026 e retiradas desta lista:** PI-09, PI-12, PI-14 e PI-15 (PB e PC ratificadas quanto às garantias arquiteturais: G07 e G08). **Permanecem:** PI-02 e PI-13 (fórmulas e T1, só para a 07.6); PI-03, PI-04, PI-06 (valores reais), PI-07, PI-08; ratificação de PB (causas) e PC (distribuição). **Não reabertas:** as decisões empresariais aprovadas (p. ex. C07, supervisor respeitando a capacidade).

### 19.3. Critérios objetivos para liberar a implementação da 07.1

Todos obrigatórios; nenhum é cumprido por este documento:
1. **Autorização expressa do proprietário** para iniciar a 07.1.
2. **Reauditoria pontual do Codex** dos achados E07-01 a E07-09, sem P0 nem P1 sobre as propostas.
3. **PA, alternativa A, aprovada (G01, 06/12/2026)**, com coordenador único; **não** cria ADR aceito.
4. **Diretriz G04 aprovada**; a §8.1 é a base e a **demonstração** de que a 07.1 não introduz ordem invertida entre admissão e estrutural consta do plano (§21).
5. **Plano detalhado da 07.1 aprovado:** contratos, matriz de permissões, UX e testes (§4.8, "fundação da 07.1"), com BL-38, BL-58, BL-60 e BL-61 (parte da 07.1) como escopo.
6. **Branch e worktree** definidos para a 07.1 (branch por funcionalidade) e **banco descartável** PostgreSQL 5433 designado; **linha de base de testes** da versão de partida registrada.
7. **Confirmação** de que a 07.1 **não** depende de SLA, preços reais, PB, PC nem das correções E07-01 e E07-02.
8. **Critérios de saída da 07.1** aceitos (§13.2).

---

## 20. Matriz de rastreabilidade dos achados da Auditoria 01 (revisão 3)

**Leitura.** A severidade é a **original do Codex**, preservada. "Evidência" = inspeção estática do Codex e conferência estática desta sessão; **nenhum teste de reprodução foi executado** e **nenhum achado está resolvido tecnicamente**: a documentação foi adequada e o proprietário ratificou diretrizes, o que **não** equivale a correção. O relatório da Auditoria 01 **não está disponível localmente**; a classificação vem do Prompt 03.

| Achado | Sev. original | Evidência | Decisão relacionada | Adequação documental | Pendência de implementação | Teste futuro | Subetapa de destino | Condição impeditiva |
|---|---|---|---|---|---|---|---|---|
| **E07-01** efetivação sob suspensão | **P1, defeito existente** | `HandlingService.StructureAllowsAsync` consulta só `_structureGate`; `HandlingExecutor.DriveAsync` → `TransitionAsync`; `ReconcilePendingAsync`; nenhuma referência a `ITenantOperationGate` em `.cs` de Conversations e ContactCenter | G02, G06 | §5.8, §5.10 | **Corrigir o código** | Concorrência com PostgreSQL real: intenção pendente × suspensão; Worker parado | Antes da **07.2B** e da distribuição automática (**07.4**) | **Sem a correção e o teste, não ativar suspensão comercial automática nem o despachante** |
| **E07-02** admissão de Capabilities | **P1, defeito existente** | `CapabilityExecutionService.RefuseByStructureAsync` imediatamente antes de `InvokeAsync`; sem `ITenantOperationGate` no módulo | G02 | §5.9 | **Corrigir o código** | Suspensão entre preparação e conector; criada antes da reativação | Antes da **07.2B** | Idem |
| **E07-03** ordenação e bloqueio comercial | **P1, risco arquitetural** | D-15 (contextos separados); comando eventual não impede a operação enquanto pendente | G01, G06, G07 | §5.5, §5.10 | Revisão, obrigação durável, estado comercial e gate composto | Cenários 1 a 10 do §5.10 | **07.2B** | Sem barreira preventiva e ordenação, não ativar a suspensão comercial |
| **E07-04** sessão restrita | **P1, risco arquitetural** | `SessionAuthenticator` exige `TenantStatus.Active`; acesso a filas por vínculo | G07 | §5.4 | Marca persistente, revalidação, lista permitida | Enumeração de todos os endpoints (não vazia); token anterior; Embedded | **07.2B** | Sem a prova negativa, o acesso restrito **não** é ativado |
| **E07-05** itens antigos após reativação | **P1, risco arquitetural** | O despachante **não existe** (sem consumidor de itens `Waiting`) | G03, G08 | §6.2 | Elegibilidade pela origem; reabilitação expressa | Worker parado durante suspensão e reativação | **07.4** (e 07.5 para o lote) | Sem a regra, não ativar a distribuição automática |
| **E07-06** filas compartilhadas | **P1, risco arquitetural** | `QueueAccess` decide pela organização da fila; **sem vazamento demonstrado** | G08 | §6.8 | Autorização pelo contexto efetivo | Fila compartilhada entre organizações | **07.3** | Sem a prova, não liberar abrangência compartilhada |
| **E07-07** ordem das travas | **P2, divergência** | Matriz §8.1 (caminhos lidos); nenhuma ordem global existente | G04 | §8.1, §4.6, §6.4 | Nenhuma correção; **demonstração** na 07.1 | Ausência de ordem invertida entre admissão e estrutural | **07.1** (admissão, concessões, vínculos, último administrador) e 07.4 | Plano da 07.1 deve incluir a demonstração |
| **E07-08** migração e rollback | **P2** | ADR 0043 (compatibilidade); suspensão só `Suspended` + motivo | G07 | §5.6 | Migração aditiva com invariantes | Relatório prévio; preenchimento parcial; rollback pós-uso | **07.2B** | Sem ensaio em banco descartável, não aplicar |
| **E07-09** indicadores e SLA | **P2** | Regra anterior "aberto + prazo vencido = violado" | — (PI-02, PI-13 abertas) | §12 | Dado novo `T1`, coorte | Resposta no prazo com ciclo aberto | **07.6** | PI-02 e PI-13 decididas antes da 07.6; não bloqueia as anteriores |

---

## 21. Preparação da subetapa 07.1 (revisão 3)

**Conclusão documental:** pela leitura estática, a 07.1 **pode ser planejada, implementada e validada independentemente** de E07-01, E07-02, PB e PC. **Isto não foi provado por execução** e não é presumido: cada condição abaixo precisa ser confirmada no plano detalhado.

| Condição | Evidência | Situação |
|---|---|---|
| Fronteira comercial dentro do Identity | G01 (aprovada); a 07.1 **não cria** tabela, coluna ou tipo comercial | Atendida como diretriz |
| Coordenador transacional único | `UserAdminStore.RunExclusiveAsync` + `UserAdmissionLock`; a 07.1 reutiliza e a PA reutilizará | Atendida |
| Autoridade anterior e resultante | `RefreshAuthorityAsync`, `RequireGrantReachAsync` e afins (padrão E06-03); §4.8 | A detalhar no plano |
| Cadastro, concessões e vínculos na mesma transação | Hoje separados (BL-38); §4.8 | A implementar na 07.1 |
| Ausência de janela de acesso ampliado | O vínculo restritivo nasce com a concessão | A provar com falha injetada |
| Último administrador | Revalidado sob a trava (existente); estender ao cadastro local | A provar |
| Revogação local sem desativação global indevida | A03; §4.8 | A provar |
| Compatibilidade com as futuras operações comerciais | Mesma trava, mesmo `RefreshAuthorityAsync`, mesmo `audit_outbox` | Atendida como diretriz |
| Ordem das travas (G04) | §8.1: Identity só toma admissão; lê o Tenancy sob a trava; nenhum caminho toma admissão e estrutural | **Demonstrar** que a 07.1 não introduz ordem invertida |
| Escopo preservado | BL-38, BL-58, BL-60 e a parcela da 07.1 do BL-61 (§14) | Atendida |

**Dependências examinadas.** E07-01 e E07-02 afetam Conversations, ContactCenter e Capabilities; a 07.1 só toca Identity (e lê a estrutura do Tenancy). PB altera `SessionAuthenticator`, o gate e o Tenancy; a 07.1 **não** os altera. PC é posterior. **Nenhuma dependência impeditiva foi encontrada.**

**Condições para a independência permanecer verdadeira** (se alguma for quebrada, passa a haver dependência a demonstrar): a 07.1 **não** acrescenta `StructureLock` ao Identity; **não** altera o gate nem a autenticação de sessão; **não** introduz chamada a outro contexto sob a trava além da leitura que já existe; **não** cria entidade comercial.

**Impedimentos de natureza processual** (não técnica) para iniciar: reauditoria do Codex; aprovação do plano detalhado (contratos, permissões, experiência do usuário, testes, ambiente descartável, critérios de entrada e saída); definição de branch, worktree e linha de base de testes; autorização expressa. **Nada da 07.1 foi elaborado ou executado.**

---

## 22. Pendências destinadas às subetapas posteriores (revisão 3)

| Pendência | Antes de |
|---|---|
| Precisão monetária e arredondamento | **07.2A** |
| Retenção após o cancelamento (PI-04); classificação comercial dos ambientes (PI-08) | **07.2B** |
| Disponibilidade, tolerâncias, alertas e demais parâmetros (PI-03) | **07.4** |
| Fórmulas de indicadores e SLA e significado definitivo de `T1` (PI-02, PI-13) | **07.6** |
| Valores e tabelas comerciais reais (PI-06) | **Lançamento comercial** |
| Quem é o responsável comercial do tenant (PI-07) | **07.2B** |

Dados sintéticos e exemplos permanecem **ER, não aprovados comercialmente**. **Nenhum mecanismo novo de exclusão ou expurgo** é criado sem decisão expressa.

---

## 23. Auditoria 02 — pareceres, novos achados e destinos (revisão 4)

**Fonte e limite.** O relatório da Auditoria 02 (Codex, 06/12/2026) **não está disponível localmente**; os pareceres e os seis achados vêm do **Prompt 04** do proprietário. A classificação e as severidades abaixo são as **originais do Codex**, preservadas. **Inspeção estática**; nada foi executado.

### 23.1. Pareceres (distintos; não se confundem)

| Parecer | Conclusão | Efeito |
|---|---|---|
| **A — Adequação arquitetural geral** | **DESFAVORÁVEL** | Os problemas remanescentes são tratados **nas subetapas correspondentes**; **não** haverá terceira auditoria arquitetural geral agora |
| **B — Liberação da preparação da 07.1** | **FAVORÁVEL COM RESSALVAS NÃO IMPEDITIVAS** | Autoriza **somente o planejamento detalhado** da 07.1; a implementação **não** está autorizada |

Aprovações do proprietário (Prompt 04): preservar G01 a G08; não realizar terceira auditoria geral; registrar os seis achados e seus gates; tratar os remanescentes nas subetapas; **postergar para a 07.2B** a decisão definitiva sobre a localização do gate composto; autorizar exclusivamente o planejamento da 07.1. **A preferência preliminar do ChatGPT pela composição na Application do Identity não constitui aprovação arquitetural.**

### 23.2. Os seis novos achados

| Id | Sev. | Achado | Destino | Gate | Situação |
|---|---|---|---|---|---|
| **R02-01** | **P1** | Leituras **intercaladas** de Identity e Tenancy podem combinar estados permissivos que nunca coexistiram (ex.: Tenancy ativo lido; suspensão administrativa confirmada; comercial regularizado e lido liberado ⇒ autoriza indevidamente). **Não** é a janela residual aprovada em G02 | **07.2B** | Protocolo de leitura **coerente** (revisões, vigência, comandos em trânsito, regularização anterior à materialização) definido e provado antes de ativar o bloqueio comercial | **Aberto.** O §5.10 **não** o resolve: lê duas fontes sem garantia de coerência |
| **R02-02** | **P1** | A **ausência de registro comercial** não pode, isoladamente, resultar em autorização. Distinguir: legado **comprovado**; gerenciado com estado **válido**; estado obrigatório **ausente ou inconsistente** (este **falha fechado**) | **07.2B** | Classificação explícita do legado (marca persistente, não inferida de ausência) antes da PB | **Aberto.** Corrige o cenário 9 do §5.10 e a regra "só a ausência de linha é permissiva" |
| **R02-03** | **P1** | `now()` do PostgreSQL é o **início da transação**, inclusive enquanto aguarda trava. Definir o **instante de decisão após a aquisição da trava** e a semântica das verificações finais. **Não** confundir com a ressalva de ordenação do ADR 0044 | **07.2B** | Semântica temporal definida (relógio da instrução × transação) e testada | **Aberto.** `block_from ≤ now()` do §5.10 deve ser reespecificado |
| **R02-04** | **P1** | A expressão `max(entered_at, eligible_from) ≥ cortes` pode permitir que a **recuperação comercial neutralize um corte estrutural**. Separar a avaliação das causas e dos cortes; preservar a origem; recuperação só por autorização específica; **nunca** reabilitar automaticamente mensagens, respostas, fluxos, integrações ou comandos antigos | **07.4 e 07.5** | **Impeditivo** da distribuição e da recuperação que dependam da garantia | **Aberto** |
| **R02-05** | **P2** | Matriz de travas desatualizada (Receiver, chaves por entidade da restauração, generalização de `SessionLocationLock`) | Preparação da 07.1 | — | **Corrigido na documentação** (§8.1, linhas 1, 3, 4 e 8; verificado no código). **Sem refatoração; sem deadlock demonstrado** |
| **R02-06** | **P2** | Modalidades Embedded descritas incorretamente (restrições de `CustomerOnly` generalizadas a toda sessão Embedded) | **07.3** | Texto fiel às modalidades; nenhuma capacidade retirada | **Texto corrigido** (§6.8, linha Embedded); verificação contra o código fica para a 07.3 |

**Reclassificação documental do §5.10 (sem alterar G06):** o desenho da alternativa A permanece **proposta**; os achados R02-01 a R02-03 exigem que seu protocolo de leitura, a classificação do legado e a semântica temporal sejam **definidos antes de qualquer implementação**, o que a 07.2B faz.

### 23.3. Gate composto: decisão pendente para a 07.2B

| Alternativa | Autor | Situação |
|---|---|---|
| Composição **no host** (decorador de `ITenantOperationGate`) | Claude Code (§5.10) | Proposta; exige ajuste menor do BOUNDARIES |
| Composição **na Application do Identity**, usando a aresta Identity→Tenancy **já permitida**, com o host só no registro | Codex | Proposta; sem aresta nova (a conferir) |

**Não** se altera o `BOUNDARIES.md`, **não** se implementa o gate composto e **não** se introduzem travas ou dependências nesta rodada. A decisão definitiva fica para a **07.2B**, junto de R02-01 a R02-03.

### 23.4. Autocontratação
DE-E07-014.7 e 014.8 **preservadas**. O Codex confirmou que **não** é necessária nova decisão empresarial sobre ampliação e redução contratual. A **emenda técnica ao ADR 0042 §3** deve ser formalizada **antes das funcionalidades comerciais**; não é pré-requisito da 07.1.

### 23.5. Gates das subetapas posteriores (preservados)

| Achado | Severidade | Situação preservada |
|---|---|---|
| E07-01, E07-02 | P1 | **Defeitos existentes no código**, por inspeção estática; correção obrigatória antes da 07.2B |
| E07-03 | P1 | **Insuficientemente especificado** (agravado por R02-01 a R02-03) |
| E07-04 | P1 | Exige implementação e **testes negativos** |
| E07-05 | P1 | Exige elegibilidade e recuperação (agravado por R02-04) |
| E07-06 | P1 | Exige autorização pelo contexto efetivo do recurso |
| E07-07 | P2 | Exige matriz fiel de travas (corrigida em parte, R02-05) e **comprovação de concorrência** |
| E07-08 | P2 | Exige ensaio de migração e controle dos escritores antigos |
| E07-09 | P2 | Exige fórmulas e testes de SLA |

**Nenhum achado é encerrado por ter sido destinado a subetapa futura.** Os §20 a §22 permanecem como matriz, com as ressalvas acima.
