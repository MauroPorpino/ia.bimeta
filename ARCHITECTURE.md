# ia.bimeta — ARCHITECTURE.md

> **Status:** Documento-base para implementação e discussão.  
> **Versão:** 0.7 (atualização de 30/11/2026, seção 0; base: 0.6, preparação do repositório; consolida decisões discutidas até 26/10/2026, incluindo o Assistente interno de IA, o roadmap de voz, o monólito modular com fronteiras de módulo (ADR 0005 e `docs/architecture/BOUNDARIES.md`), o processamento assíncrono de mensagens em Receiver, Processing e Sender (ADR 0006) e o ciclo de vida de mensagens e turnos de IA (ADR 0007 e `docs/architecture/CONVERSATION-LIFECYCLE.md`)).  
> **Natureza:** Decisões confirmadas estão indicadas como **Decidido**; alternativas técnicas como **Proposta a validar**.  
> **Escopo:** Plataforma ia.bimeta independente. LabNet e BImeta são sistemas externos integráveis, não módulos internos.
> **Atualização de 30/11/2026 (DG-001, reorganização documental):** a seção **0** abaixo descreve a arquitetura **efetivamente adotada** até a Etapa 06 e **prevalece** sobre as seções 3, 4, 10, 11 e 13 onde divergirem. As demais seções permanecem como registro das decisões originais (v0.6, 26/10/2026), preservadas por rastreabilidade. Documentos oficiais e índice: `docs/PROJETO-MESTRE.md`. Estado vigente: `docs/STATUS-PROJETO.md`.

## 0. Arquitetura efetivamente adotada (atualização de 30/11/2026)

**Fontes normativas, sem duplicar:** `docs/architecture/BOUNDARIES.md` (módulos, camadas, matriz de dependências em `module-dependencies.json`, verificada por testes), `docs/architecture/CONVERSATION-LIFECYCLE.md` (turnos de IA) e os ADRs 0001 a 0044 em `docs/adr/`. Esta seção resume o que está **no código** (inspeção da estrutura de projetos em 30/11/2026; o comportamento fino está nos ADRs).

| Tema | Arquitetura adotada | Referência |
|---|---|---|
| **Modularização** | Monólito modular .NET 10; `backend/host` (Api, Worker), `backend/building-blocks` (SharedKernel, Messaging), `backend/modules/<modulo>` com projetos `Contracts`, `Core` (Domain + Application), `Infrastructure` e `Presentation`, e `backend/adapters` (WhatsApp, OpenAI, Anthropic, Ollama) | ADR 0005; BOUNDARIES.md |
| **Módulos existentes** | `tenancy`, `identity`, `audit`, `conversations`, `contact-center`, `channels`, `agents`, `ai-gateway`, `knowledge`, `capabilities`, `workflows` | BOUNDARIES.md §1 |
| **Fronteiras** | Módulos só se comunicam por `Contracts`; aresta nova exige ADR; sem acesso a tabelas de outro módulo; cada módulo tem esquema, `DbContext` e migrations próprios | ADR 0005 |
| **Persistência** | PostgreSQL (17 em desenvolvimento, porta 5433), um banco com esquemas por módulo; `pgvector` opcional para o Knowledge híbrido (desligado por padrão) | ADR 0001, 0034 |
| **Multi-tenancy** | `TenantId` em tudo; filtro global por tenant (`ITenantOwned`), chaves compostas `(tenant_id, id)`; tenant e permissões só pelo `RequestContext` criado no host | ADR 0005; ADR 0042 |
| **Estrutura empresarial** | Tenant → Organização → Unidade (opcional) → Setor (opcional, direto na organização); abrangência de setor por tabela; vínculos de usuário que **restringem**; estado operacional efetivo por `IStructureOperationGate` (fail-closed; setor compartilhado: a inativação da organização responsável bloqueia só o contexto dela, ADR 0044 §13; com a responsável inativa, só o nível do tenant administra e reativa o setor, ADR 0044 §14 e §14.2; resposta humana e novo envio são recusados no Conversations, sob a trava estrutural compartilhada, quando o contexto do atendimento está inativo, ADR 0044 §14.1); estrutura de atendimento **independente**; a abrangência vale para TODOS os contextos, inclusive o da organização responsável (`Department.ServesContext`), com corte por contexto (`department_service_epochs`) contra execução tardia; toda operação NOVA de atendimento é decidida no ponto de efetivação do Conversations (sessão → estrutura compartilhada → gate; ADR 0044 §15); o banco é único e compartilhado para Tenancy, Identity e Conversations (`SharedDatabaseGuard` com prova pela trava consultiva) | ADR 0044; REGRAS-DE-NEGOCIO.md §5 |
| **Identidade e autorização** | Autorização aplicada no backend a cada requisição (`AccessPolicy`, `ActorPrincipal` com vínculos); permissões híbridas (perfil + ajustes individuais); sessões revalidadas por requisição; ambiente da plataforma BImeta separado (tenant técnico) | ADR 0042, 0043, 0044 |
| **Licenciamento comercial preparatório (Etapa 07.2A)** | Subdomínio `Licensing` **dentro do Identity** (sem módulo nem aresta nova): tabelas de preços versionadas e imutáveis após publicação, contratos só "Em preparação" ou "Descartado", condições especiais em meses inteiros sem sobreposição, histórico somente acréscimo, simulações sem gravação; **nenhum efeito operacional** (limites, vagas, sessões e situação dos tenants seguem o ADR 0042). Escritas comerciais sob a trava consultiva COMPARTILHADA da autoridade da plataforma (a mesma chave que as mudanças de autoridade de operador tomam em modo exclusivo), com releitura de operador, permissões e sessão; auditoria `platform.commercial.*` na outbox do Identity; permissões comerciais por padrão só para operadores novos, com aprovação expressa para os existentes (marca de pendência explícita) | ADR 0045 |
| **Embedded** | Federação por ticket de uso único, sessões `ibe_` restritas ao contexto autenticado, vínculo cliente-contato, consentimento | ADR 0039, 0040, 0041 |
| **API e Worker** | `IaBimeta.Api` (HTTP) e `IaBimeta.Worker` (relays, executores, reconciliações); partida protegida por `SharedDatabaseGuard`, que exige Tenancy, Identity e Conversations no **mesmo banco** (premissa das travas consultivas) | ADR 0006; ADR 0044 §12 |
| **Estrutura empresarial: bloqueio operacional (Etapa 06; DE-E06-008, 019, 020, 022, 023)** | Toda operação humana ordinária que ALTERA um atendimento (assumir, atribuir, liberar, devolver à IA, transferir, encerrar, responder, reenviar, **alterar prioridade**, **vincular ou desvincular cliente manualmente**) é recusada em contexto inativo ou fora da abrangência, no ponto de efetivação: IStructureOperationGate lido sob a trava consultiva por tenant em modo compartilhado (a alteração de estrutura a toma em modo exclusivo), recusa 409 StructureNotOperational, sem intenção pendente nem reprocessamento. Cortes por contexto (department_service_epochs) tornam obsoleta a operação criada antes da restauração da abrangência. Exceções: recepção de mensagens, consultas, consentimento e opt-out, revogação de acesso, vínculo assinado do servidor do ERP | ADR 0044 §14 a §16 |
| **Inbox e Outbox** | Receiver valida assinatura, resolve canal e tenant, deduplica, grava no Inbox durável e responde 200; relays de saída por outbox transacional; `Sender` com gates | ADR 0006, 0011, 0018 a 0021 |
| **Processamento de conversas** | Conversations é a autoridade do estado e do modo IA/humano; turnos de IA com `StateVersion`, época do turno e resposta defasada sempre rejeitada | ADR 0007; CONVERSATION-LIFECYCLE.md |
| **Concorrência e idempotência** | Travas consultivas por sessão e por tenant (vagas e último administrador; estrutura x transferência), `StateVersion`, idempotência ou reconciliação em efeitos externos; resultado ambíguo nunca reenviado | ADR 0006, 0007, 0042, 0044 |
| **Agents e provedores de IA** | `agents` (turnos, FAQ direto, lacunas) e `ai-gateway` (OpenAI, Anthropic, Ollama; BYOK, credenciais cifradas, controle geral de ativação por tenant) | ADR 0017, 0029, 0030; Etapas 03 a 05 |
| **Knowledge** | Conhecimento aprovado e versionado; FAQ por igualdade normalizada e aliases; índice semântico híbrido opcional (Ollama + pgvector) | ADR 0029, 0030, 0034 |
| **Integrações** | `capabilities`: conector REST governado, proteção contra SSRF, operações tipadas; LLM não executa operação diretamente; resposta externa é conteúdo não confiável | ADR 0035, 0036 |
| **Workflows** | Chatbot Visual: grafo versionado, interpretador determinístico, efeitos duráveis, roteamento convivendo com o Agents (desligado por padrão) | ADR 0037, 0038 |
| **Segurança** | Segredos cifrados; mídia privada com cota, verificação (ClamAV) e cifra em repouso; senhas por hash, sessões revogáveis; retenção técnica; auditoria só de inclusão; 2FA de operadores da plataforma **pendente** (BL-28) | ADR 0025, 0031, 0032, 0043 |
| **Observabilidade** | Logs estruturados com correlação, sondas de saúde, comando `status`, expurgo e backup agendados | ADR 0026; `docs/operations/OPERACAO-E-SUPERVISAO.md` |
| **Frontend** | React/TypeScript (interface do atendente, administração de usuários, plataforma, provedores de IA, estrutura empresarial, conhecimento) | `frontend/README.md` |
| **Infraestrutura** | Desenvolvimento local no Windows; piloto em VM Linux com Docker Compose, proxy HTTPS e ClamAV, **nunca executado com Docker neste ambiente** (a prova é o `aceitacao.sh` na VM) | ADR 0033; `docs/operations/IMPLANTACAO-LINUX.md` |
| **Escalabilidade** | Compatível com múltiplas instâncias do Api e do Worker (travas e relays em banco); broker, limitador distribuído e escalonador avançado só com teste que os justifique | ADR 0006; BOUNDARIES.md §12 |

**Limites desta seção:** é um resumo derivado da estrutura de projetos e dos ADRs; não substitui a leitura do ADR da decisão. Itens da seção 13 abaixo continuam como estavam e **precisam de revisão pelo responsável** (várias já foram decididas nos ADRs 0006 a 0044).

> **Atualização de 06/12/2026 (Etapa 07, documental; nada implementado):** o planejamento preliminar da Etapa 07 ([ETAPA-07-USUARIOS-LICENCIAMENTO-ATENDIMENTO.md](docs/operations/ETAPA-07-USUARIOS-LICENCIAMENTO-ATENDIMENTO.md)) levanta **propostas de arquitetura NÃO aprovadas** que exigirão ADR: (a) onde persistir contratos e tabelas comerciais, com ampliação e limite na mesma transação (RT: estender o Identity, mesma trava `UserAdmissionLock`; módulo `Licensing` só se necessário; aresta nova exige ADR); (b) suspensão comercial com causas independentes de bloqueio, sobre a porta `ITenantOperationGate`; (c) distribuição automática de atendimentos (hoje o ContactCenter é por demanda, `claim-next`) e entidades de equipe e capacidade; (d) autocontratação do tenant, que emenda o ADR 0042 §3. **Nenhuma delas altera a arquitetura vigente descrita nesta seção.** **Revisão 3 (06/12/2026):** oito diretrizes foram aprovadas ou ratificadas pelo proprietário (DE-E07-G01 a G08; [ETAPA-07 §20](docs/operations/ETAPA-07-USUARIOS-LICENCIAMENTO-ATENDIMENTO.md)): domínio comercial dentro do Identity, verificação do tenant no ponto de admissão com o gate existente e sem trava nova, bloqueio comercial preventivo, causas independentes e recuperação expressa. **Sem ADR aceito e sem implementação;** E07-01 e E07-02 são defeitos existentes do código, ainda pendentes.

## 1. Visão do produto

ia.bimeta é uma plataforma SaaS omnichannel, multi-tenant, de atendimento a clientes por agentes de IA, fluxos determinísticos e operadores humanos. Deve operar com ou sem ERP, integrar sistemas diversos por APIs e admitir vários setores econômicos.

O primeiro caso de referência é um laboratório que utiliza o **LabNet**, mas a arquitetura não pode conter dependências de domínio laboratorial no núcleo genérico.

**Decidido:** substituir integralmente, após testes e homologação, a gestão de conversas, chatbot e interface de atendimento humano hoje existentes no módulo WhatsApp do LabNet. O LabNet continua como sistema de gestão laboratorial e fonte oficial de seus dados transacionais.

## 2. Princípios e limites

1. **Independência de ERP:** integrações são adaptadores, não dependências do núcleo.
2. **Isolamento multi-tenant:** dados, contexto, arquivos, credenciais e operações isolados por tenant; isolamento adicional por organização/unidade e permissões.
3. **IA não é fonte oficial de dados transacionais:** consulta endpoints antes de confirmar preços, cobertura, agenda, cadastro ou criação de registros.
4. **Workflow determinístico:** LLM interpreta e sugere; o sistema controla estados, autorização, validação, confirmação e execução.
5. **Intervenção humana reversível:** a IA pode transferir, o humano pode assumir, e o fluxo pode voltar à IA no ponto correto.
6. **Omnichannel real:** sessões podem associar canais distintos após verificação de identidade e autorização.
7. **Observabilidade e auditoria:** rastrear eventos, decisões, chamadas a modelos, ações e custos estimados, sem registrar segredos ou dados sensíveis desnecessários.
8. **Implantação gradual:** primeiro ambiente local no Windows/VS Code; posteriormente homologação Linux e produção isolada.
9. **Fronteiras de módulo verificáveis:** módulos, camadas e dependências ficam definidos em `docs/architecture/BOUNDARIES.md` e são verificados por testes automatizados de arquitetura.

## 3. Hierarquia de organizações e autorização

Modelo lógico:

```text
Tenant
 ├── Organization (empresa jurídica)
 │    ├── BusinessUnit (matriz, filial, unidade operacional)
 │    │    └── Department
 │    │         └── ServiceQueue
 │    └── equipes/filas compartilhadas autorizadas
 └── canais, agentes, políticas e credenciais, conforme escopo
```

- **Decidido:** considerar matriz, filiais, várias empresas jurídicas, unidades e setores.
- `TenantId`, `OrganizationId` e, quando aplicável, `BusinessUnitId` acompanham entidades e eventos.
- Um operador pode atender várias unidades se possuir concessões explícitas (`UserOrganizationGrant`, `QueueMembership`).
- Fila compartilhada não implica acesso irrestrito aos dados.
- `RoutingPolicy` considera canal, intenção, unidade, região, horário, feriados, fuso, especialidade, prioridade, disponibilidade e carga.
- Um número WhatsApp pode atender uma ou mais unidades, exigindo identificação do destino organizacional.
- Transferências entre organizações/unidades exigem revalidação de autorização.
- **Proposta a validar:** PostgreSQL com Row-Level Security como defesa em profundidade; autorização na aplicação continua obrigatória.

## 4. Componentes do núcleo

| Componente | Responsabilidade |
|---|---|
| Channel Gateway / Channel Registry | Recepção, autenticação, normalização e roteamento de eventos por canal |
| Conversation Engine | Ciclo de vida de atendimentos, mensagens, anexos, histórico e operadores |
| **Conversation Context Manager** | Contexto por atendimento para cada chamada ao LLM; resumos, dados confirmados, correlação e concorrência |
| Workflow Engine | Estados, regras, perguntas, condições, subfluxos, aprovações e retomada |
| AI Agent Runtime | Planeja respostas e usa ferramentas autorizadas, sob regras do workflow |
| AI Provider Gateway | Abstração de OpenAI, Anthropic e outros, BYOK, limites, erros e métricas |
| Knowledge Engine | Conhecimento aprovado, busca, versões, revisão e escopo |
| Capability Execution Engine | Contratos de integração, permissões, validações, idempotência, chamadas e auditoria |
| Routing / Escalation Engine | Filas, distribuição, horários, plantão e transferência humana |
| Voice Gateway | Telefonia, áudio, transcrição/síntese e interrupções, conforme capacidades reais do canal |
| Central de Atendimento | Interface web de operadores, filas, histórico, anexos, IA assistiva e supervisão |
| **Employee AI Workspace** | Assistente IA interno para colaboradores autorizados do tenant, na mesma aplicação web da Central de Atendimento, com sessões privadas (`EmployeeAssistantSession`) separadas dos atendimentos a clientes; reutiliza AI Agent Runtime, AI Provider Gateway, Knowledge Engine e Capability Execution Engine (ver seção 15) |
| Workers | Webhooks, filas, sincronização, tarefas assíncronas, reprocessamento e reconciliação |

A divisão em módulos, a matriz de dependências e o mapeamento de cada componente para um módulo estão em `docs/architecture/BOUNDARIES.md` (ADR 0005); esta seção não os duplica.

### 4.1 Isolamento do contexto: exemplo Mauro e Pedro

- Atendimento `#1001` (Mauro): pergunta sobre exame A.
- Atendimento `#1002` (Pedro): pergunta sobre exame B.
- Mauro pergunta depois: “Preciso ficar em jejum para esse exame?”
- O **Conversation Context Manager** recupera **apenas** mensagens e estado autorizados de `#1001`, inclusive assunto atual “exame A”, consulta informação de preparo aprovada/oficial e envia contexto específico ao provedor de IA.
- O retorno é correlacionado à requisição original e enviado apenas ao canal autorizado de Mauro; o histórico de Pedro nunca integra o contexto.

**Regra:** nenhuma “conversa global” compartilhada entre clientes. O provedor recebe requisições isoladas. O estado oficial reside no ia.bimeta, não depende da memória persistente de um provedor.

Identificadores sugeridos:
- `TenantId`
- `OrganizationId`
- `ServiceSessionId` (atendimento lógico, potencialmente multicanal)
- `ConversationId` (conversa de um canal)
- `MessageId`, `ProviderEventId`, `AiRequestId`, `CorrelationId`
- `WorkflowInstanceId`, `Version`

Cada chamada à IA recebe apenas instruções, resumo, mensagens recentes relevantes, dados estruturados confirmados, referências documentais e ferramentas permitidas. Resumos não substituem fatos estruturados. Implementar deduplicação de webhooks, ordenação/controle de concorrência por sessão, idempotência, cancelamento, prevenção de resposta obsoleta e checagem do destino antes do envio.

**Decidido (ADR 0007):** o ciclo de vida das mensagens e dos turnos de IA (agrupamento de mensagens próximas em um turno, interrupção, cancelamento, concorrência e cercas de resposta) está especificado em `docs/architecture/CONVERSATION-LIFECYCLE.md`. O Conversation Engine é a autoridade: rejeita sempre a resposta defasada no MVP, mantém um só turno logicamente ativo por atendimento e distingue a cobertura lógica da resposta da entrega feita pelo Channels.

### 4.2 Central de atendimento e transição IA ↔ humano

**Decidido:** central própria no ia.bimeta, com filas, atendentes, histórico, anexos, supervisão e permissões.

Modos:
1. IA autônoma em ações permitidas;
2. humano assistido por IA;
3. IA supervisionada, com aprovações pontuais.

Ao escalar, registrar motivo, resumo, pendências e estado do fluxo; encaminhar à fila apropriada. O operador pode resolver a pendência e devolver à IA sem reiniciar o atendimento. O modo de atendimento e o responsável atual são estado do Conversation Engine; o ContactCenter decide atribuição e política e solicita as transições (`docs/architecture/BOUNDARIES.md` §6).

### 4.3 Canais e voz

Canais previstos: WhatsApp (Meta Cloud API), Instagram Direct, Messenger, Telegram, web chat, aplicativos, email e telefonia/voz — **sujeitos às APIs, políticas e elegibilidade de cada fornecedor**.

`ServiceSession` pode relacionar uma ligação telefônica e documentos recebidos por WhatsApp. Exigir verificação de identidade e consentimento apropriado; nunca associar pessoas somente por semelhança de números.

Voz em tempo real envolve streaming, STT/TTS ou speech-to-speech, latência, interrupção e handoff. **Não presumir disponibilidade da WhatsApp Business Calling API ou de streaming sem validação técnica e comercial atualizada.**

**Roadmap:** voz e telefonia (Voice Gateway, `VoiceCall`) serão implementadas **após a primeira versão comercial** (ver seção 11, etapa 11). A continuidade entre canais de texto não está adiada.

### 4.4 Processamento assíncrono de mensagens

**Decidido (ADR 0006):** recebimento, processamento e envio de mensagens são separados logicamente, sem microsserviços. Um **Receiver** na `IaBimeta.Api` valida a autenticidade, identifica canal e tenant por projeção local do Channels, deduplica e grava em um **Inbox durável** antes de responder HTTP 200. **Processing Workers** (`IaBimeta.Worker`) processam os eventos pelos módulos (Conversation Engine, AI Agent Runtime, ContactCenter e Capability Execution Engine). **Sender Workers** consomem a fila de envio respeitando os limites do provedor.

As filas ficam inicialmente no PostgreSQL, com leases, retentativas, idempotência e tratamento de falhas permanentes, e os contratos permitem introduzir um broker depois, sem alterar os módulos de negócio. O processamento é sequencial por `ServiceSessionId` e paralelo entre sessões. Efeitos externos exigem idempotência comprovada ou reconciliação, e um resultado ambíguo nunca é reenviado automaticamente. Detalhes em `docs/architecture/BOUNDARIES.md` §12.

## 5. BYOK — modelo de IA contratado pelo tenant

**Decidido:** padrão inicial é **Bring Your Own Key**. O tenant contrata e paga diretamente o consumo de APIs de IA. A BImeta cobra seus serviços SaaS e de implantação/suporte.

- Chaves armazenadas em cofre de segredos/armazenamento criptografado, nunca em frontend, Git, logs ou respostas HTTP.
- Configurar provedor e modelo por tenant, organização e tipo de tarefa, quando autorizado.
- Registrar tokens, chamadas, latência, áudio e custo estimado para observabilidade, mesmo sem faturamento de tokens pela BImeta.
- Definir limites, fallback autorizado e comportamento quando a chave ou a cota falhar.
- Manter possibilidade arquitetural futura de serviço de IA gerenciado, **não assumido para o MVP**.
- Assinaturas de aplicativos de chat não equivalem necessariamente a acesso faturável de API.

## 6. Knowledge Engine: conhecimento ≠ dado operacional

**Decidido:** Knowledge Engine próprio, com conteúdo versionado, origem, escopo, validade, aprovação e busca. Não replicar indiscriminadamente bancos de ERPs.

**Conhecimento apropriado:** FAQ, procedimentos, orientações aprovadas, políticas, manuais, sinônimos validados e material de treinamento.

**Fonte oficial externa:** paciente, preço atual, convênio/plano aceito, cobertura, agenda, código ativo de exame, orçamento, requisição, agendamento e resultado laboratorial no LabNet.

Arquitetura híbrida:
1. Buscar conhecimento empresarial aprovado para compreender e orientar.
2. Consultar endpoints oficiais para fatos operacionais atuais.
3. Usar sincronização seletiva somente para índices derivados úteis (por exemplo, catálogo de exames/sinônimos), com versão, origem, invalidação e reconciliação.
4. Antes de operação transacional, revalidar no sistema de origem.
5. Se origem indisponível, registrar solicitação pendente; não afirmar que operação foi concluída.

Alimentação:
- cadastro manual;
- documentos e manuais;
- endpoints/índices seletivos;
- sugestões a partir de dúvidas e correções humanas.

**Decidido:** aprendizado supervisionado. Sugestões de conteúdo passam por revisão humana, especialmente em assuntos clínicos, preparo de exames e convênios. Proibir publicação automática de conteúdo crítico.

**Proposta a validar:** PostgreSQL + `pgvector` para busca semântica, combinada com busca textual, respeitando escopo e autorização.

## 7. Integrações — caso de referência LabNet

O LabNet é um **sistema externo**, acessado por um conector que implementa contratos do Capability Execution Engine.

Casos de uso:
- identificar paciente e consultar/atualizar cadastro com autorização;
- receber carteirinha e identificar convênio/plano com confirmação;
- interpretar pedido médico, inclusive manuscrito, e resolver ambiguidade com revisão especializada;
- correlacionar exames com catálogo oficial do LabNet;
- consultar preços e criar orçamento;
- consultar disponibilidade de coleta domiciliar;
- confirmar com paciente, criar requisição e agendamento;
- escalar para humano quando necessário.

Nunca inventar código de exame, cobertura, preço, disponibilidade ou interpretação ambígua. Registros só são considerados criados após confirmação do LabNet. Ações com efeito colateral exigem validação, autorização, idempotência e trilha de auditoria.

## 8. Diretrizes técnicas iniciais

**Escolhas já discutidas:**
- Editor: **VS Code exclusivamente**, com Claude Code como agente principal de implementação.
- Desenvolvimento inicial: **Windows local**, sem necessidade de servidor Linux ou Docker neste momento.
- Backend: C# / ASP.NET Core (.NET moderno; **.NET 10 proposto**).
- Frontend: React + TypeScript.
- Banco: PostgreSQL (**proposta**, incluindo RLS e `pgvector`).
- Arquitetura de implantação: **Decidido (ADR 0005):** monólito modular em .NET 10, com Clean Architecture e Ports & Adapters dentro de cada módulo (projetos Contracts, Core, Infrastructure e Presentation, criados só quando necessários), workers e interfaces bem delimitadas; sem microserviços prematuros. Detalhes em `docs/architecture/BOUNDARIES.md`.
- Git desde o primeiro commit.
- Linux como alvo futuro de homologação e produção, com ambientes separados.

**Pendente de validação técnica antes da instalação:** suporte de versões de SDK, Node.js, extensões e PostgreSQL ao Windows 10 Pro 22H2; verificar requisitos oficiais e alternativas. Não presumir compatibilidade. Windows 10 está fora do suporte regular e requer avaliação de segurança.

**Proposta a validar:** Redis, broker/filas e object storage conforme demanda real; não exigir todos no primeiro dia. Para desenvolvimento local, minimizar consumo de RAM e disco. **Decidido (ADR 0006):** as filas iniciais ficam no PostgreSQL 17; um broker (por exemplo RabbitMQ) só entra com necessidade demonstrada por medição, sem alterar os módulos de negócio.

## 9. Segurança e LGPD

- Autorização por tenant, organização, unidade, setor, fila, operador e ferramenta.
- Identidade e autorização do cliente antes de expor dados pessoais ou resultados.
- Princípio do menor privilégio; logs sem segredos ou conteúdo clínico desnecessário.
- Dados médicos são sensíveis: retenção, consentimentos/bases legais, exclusão, auditoria e contratos com provedores devem ser analisados.
- Proteção de webhooks (assinaturas), rate limiting, TLS, rotação de segredos, prevenção de prompt injection e controles contra exfiltração.
- Conteúdo de mensagens, PDFs e resultados de ferramentas é **dado não confiável**, não instrução privilegiada.
- Acesso de agentes de programação restrito a ambientes de desenvolvimento; sem credenciais reais de produção.

## 10. Modelo de entidades inicial (conceitual)

`Tenant`, `Organization`, `BusinessUnit`, `Department`, `User`, `UserOrganizationGrant`, `ServiceQueue`, `QueueMembership`, `RoutingPolicy`, `SchedulePolicy`, `Channel`, `ChannelAccount`, `Contact`, `ServiceSession`, `Conversation`, `Message`, `Attachment`, `VoiceCall`, `EmployeeAssistantSession`, `WorkflowDefinition`, `WorkflowVersion`, `WorkflowInstance`, `WorkflowState`, `AgentDefinition`, `AiProviderCredentialReference`, `AiRequest`, `KnowledgeSource`, `KnowledgeItem`, `KnowledgeRevision`, `KnowledgeApproval`, `IntegrationDefinition`, `Capability`, `CapabilityExecution`, `AuditEvent`.

`EmployeeAssistantSession` pertence a um colaborador (`User`) e é uma entidade **distinta** de `ServiceSession` e `Conversation`: tem contexto, histórico e retenção próprios, e **não** se vincula automaticamente a atendimentos de clientes. O modelo de mensagens e do histórico do assistente interno será detalhado depois (ver pendências da seção 15).

**Não gerar o esquema completo sem aprovação dos contratos e invariantes.** Avaliar chaves compostas por tenant, constraints, índices, versionamento e política de retenção antes das migrations.

## 11. Desenvolvimento em etapas (proposta a validar)

> **Histórico (30/11/2026):** esta lista é a proposta original de outubro/2026. O planejamento **oficial e vigente** é o de **13 etapas** em `docs/architecture/ROADMAP-ETAPAS.md`, com a numeração diferente (a "etapa 5" desta lista, por exemplo, não é a Etapa 05 do roadmap). Em caso de divergência, vale o roadmap. A lista abaixo foi preservada para rastreabilidade.

1. Preparação do repositório, SDKs, build, testes e execução mínima.
2. Identidade, tenant/organização/unidade, autorização e auditoria.
3. Conversation Engine + Context Manager com testes de isolamento Mauro/Pedro.
4. Central de atendimento, filas, roteamento e handoff IA/humano.
5. WhatsApp e webhooks com testes seguros.
6. AI Provider Gateway BYOK, agente e conhecimento aprovado, em duas partes (faseamento aprovado pelo decisor em 03/11/2026; formalizado no ADR 0017, aceito em 03/11/2026): **6a (MVP, em paralelo à etapa 5)**, com AiGateway e Agents mínimos para o atendimento inicial por IA (OpenAI e Anthropic, BYOK, instruções e FAQ publicados por tenant); e **6b**, com o Knowledge Engine e os agentes ampliados, depois do MVP.
7. Workflow Engine e Capability Execution Engine.
8. Conector LabNet, documentos, orçamento e agendamento com homologação.
9. Employee AI Workspace (Assistente IA interno), inicialmente somente leitura, com catálogo inicial de capacidades LabNet homologadas (seção 15).
10. Homologação Linux e implantação de produção em infraestrutura separada.
11. Voz (Voice Gateway) e associação de ligações telefônicas a sessões multicanal, **após a primeira versão comercial** e após validação de APIs/custos.

Cada etapa cria apenas os módulos e projetos indicados na coluna Etapa de `docs/architecture/BOUNDARIES.md` §1. O `IaBimeta.Worker` e o bloco `IaBimeta.Messaging` nascem na etapa 4, com o primeiro processamento assíncrono durável (§12.12 do mesmo documento).

**MVP:** escopo mínimo operacional a aprovar. Não confundir roadmap completo com escopo contratado do MVP. **Decidido (26/10/2026):** o Assistente interno de IA (Employee AI Workspace), inicialmente somente leitura, **integra** o MVP. A **voz não integra** o MVP nem a primeira versão comercial; será implementada **após** a primeira versão comercial, cujas prioridades são WhatsApp, IA e atendimento humano. As abstrações de voz (Voice Gateway, `VoiceCall`) permanecem na arquitetura, e os critérios de entrada da voz (APIs, custos e elegibilidade) serão definidos antes do início dessa etapa. A continuidade entre canais de texto (sessão multicanal) **não está adiada**: pode ser implementada conforme as necessidades do MVP, com verificação de identidade e isolamento de contexto. O escopo detalhado da primeira versão comercial permanece **pendente de definição**.

## 12. Critérios mínimos de qualidade

- Testes de isolamento entre tenants, organizações e atendimentos; cenário Mauro/Pedro.
- Concorrência, mensagens fora de ordem, duplicação e idempotência.
- Controle de acesso por filial e fila compartilhada.
- Continuidade após handoff IA ↔ humano.
- Falha de provedor de IA e de endpoints externos.
- Conteúdo clínico sem fonte válida deve resultar em esclarecimento/escalonamento.
- Sem credenciais reais no repositório.
- Compilação e testes reproduzíveis no VS Code e via CLI.
- Migrations revisadas e rollback planejado.

## 13. Decisões ainda abertas

> **Revisão pendente (30/11/2026):** esta lista é de outubro/2026 e **não foi reconciliada** com os ADRs 0006 a 0044. Vários itens já têm decisão (por exemplo, hospedagem e filas no ADR 0006 e 0033; retenção no ADR 0025; modelos de mensagem no ADR 0027; acesso a dados com EF Core + Npgsql na prática). Os itens empresariais (limites do MVP, primeira versão comercial, SLA e prioridades) dependem do responsável. Reconciliar item a item exige a aprovação dele; por isso a lista foi mantida como estava.

- Escolha final do banco e da hospedagem. O mecanismo de filas inicial é o PostgreSQL (ADR 0006); os critérios para introduzir um broker dependem de testes de carga.
- Limites exatos do MVP.
- Escopo detalhado da primeira versão comercial (voz fora; prioridades: WhatsApp, IA e atendimento humano; Assistente interno somente leitura integra o MVP).
- Política de atendimento encerrado versus nova sessão e recuperação de histórico.
- Estratégia de migração dos atendimentos legados do LabNet.
- Contratos dos endpoints LabNet, autenticação e eventos de sincronização.
- Regras de retenção, LGPD e acordos com provedores.
- Disponibilidade e restrições atuais das APIs de voz e canais sociais.
- Modelos de permissão detalhados, SLA e prioridades de fila.
- Compatibilidade de toolchain no Windows 10.
- Acesso a dados dos módulos: EF Core com Npgsql ou SQL direto.
- Confirmação, na documentação oficial da Meta, dos parâmetros de vazão, códigos de erro, assinatura de webhook e retentativas, antes da implementação do Channels (ADR 0006, `BOUNDARIES.md` §12.11).
- Política de uso de templates aprovados quando a janela de atendimento de 24 horas do WhatsApp estiver fechada.
- Retenção do Inbox, da fila de envio e do payload bruto (LGPD).
- Calibração dos valores de agrupamento e de interrupção (`QuietWindow`, `MaxWait`, `MaxSupersedesPerBurst`, `MaxTurnAttempts`) com dados reais do piloto.
- Responsável pelo processamento de mídia (download, transcrição, extração) e prazos por tipo de conteúdo (`CONVERSATION-LIFECYCLE.md` §10).
- Configuração por tenant da recuperação de falha definitiva de envio (`OnReplyDeliveryFailure`): no MVP a política é fixa (registrar, sinalizar o atendimento e permitir recuperação autorizada pelo atendente, por `RequestResend` com autorização explícita, vínculo auditável, idempotência e sem repetir `SendUnknown` automaticamente); alternativas automáticas são evolução futura.
- Fluxo completo do modo `AiSupervised` (aprovação, edição e rejeição).
- Exceção de resposta defasada (`allowStaleInput`) e política `Queue`: evolução futura documentada em `CONVERSATION-LIFECYCLE.md` §6.3, fora do MVP, sem chave de configuração, e dependente de novo ADR.
- Rajada longa: no MVP `OnChattyBurst` sinaliza o atendimento ao ContactCenter e permite a transferência por ação do atendente; a transferência automática exige configuração explícita do tenant. Calibrar `ChattyBurstMaxMessages` e `ChattyBurstMaxInterruptions` com o piloto.
- Papéis de banco por módulo, a avaliar depois da fase 2b (`BOUNDARIES.md` §9).
- Resultado do spike do ArchUnitNET (compatibilidade comprovada com .NET 10) antes de instalar o pacote (`BOUNDARIES.md` §8).

## 14. Referências de trabalho

Este documento é uma **síntese operacional** das decisões debatidas, não substitui o documento Word de arquitetura com diagramas. Divergências ou novas escolhas devem ser registradas como ADRs em `docs/adr/` antes de mudanças estruturais. A estrutura em módulos, as camadas e a matriz de dependências estão em `docs/architecture/BOUNDARIES.md` (ADR 0005). O processamento assíncrono de mensagens está no mesmo documento (seção 12) e no ADR 0006. O ciclo de vida de mensagens e turnos de IA está em `docs/architecture/CONVERSATION-LIFECYCLE.md` (ADR 0007).


## 15. Assistente interno de IA para colaboradores — decisão adicionada em 26/10/2026

**Decidido:** qualquer colaborador **autorizado** do tenant, e não apenas atendentes, poderá conversar com um agente de IA na **mesma aplicação** da Central de Atendimento, em uma aba/painel próprio chamado **Assistente IA** (`Employee AI Workspace`). Esse modo funciona sem atendimento de cliente aberto.

- **Reutilizar** AI Agent Runtime, AI Provider Gateway/BYOK, Knowledge Engine, Capability Execution Engine, autenticação e auditoria.
- **Separar rigorosamente** `EmployeeAssistantSession` (sessão privada do colaborador) de `ServiceSession`/`ConversationId` (atendimento ao cliente). Nenhuma resposta do assistente interno deve ser enviada automaticamente ao cliente; contexto de atendimento só pode ser incorporado por ação explícita e autorizada.
- **Permissões por solicitação:** validar identidade do colaborador, tenant, organização, unidade, setor, cargo e concessões efetivas. Um atendente não acessa faturamento geral sem permissão. Conector técnico não amplia o direito do usuário.
- **Dados atuais vêm da origem:** consultas ao LabNet (agendas, requisições, convênios, indicadores autorizados) ou BImeta e outros sistemas via ferramentas/API tipadas e auditadas; não gerar SQL livre para executar contra ERPs.
- **Conhecimento aprovado** (normas, preparos, procedimentos) via Knowledge Engine; fatos operacionais pelo sistema oficial. Mostrar fonte e horário da consulta quando pertinente.
- **MVP:** consultas somente leitura, com um catálogo pequeno de capacidades LabNet homologadas. Escritas/ações transacionais ficam para fase posterior, com confirmação, autorização, idempotência e auditoria.
- **UX:** na mesma interface React, aba/painel próprio e opção de painel lateral durante o atendimento, sem misturar mensagens privadas e mensagens destinadas ao cliente.
- **Segurança:** LGPD, minimização de dados sensíveis, paginação/limites, logs apropriados, proteção contra prompt injection e testes de isolamento por colaborador/tenant/unidade.
- **Roadmap:** primeira versão comercial prioriza WhatsApp, IA e atendimento humano; **voz será acrescentada posteriormente**. Preservar abstrações para futura integração de voz.

**Pendências de detalhamento:** matriz de papéis, catálogo inicial de consultas LabNet, retenção do histórico interno, escopo de relatórios e critérios de autenticação reforçada.

> **Etapa 06 — quinta auditoria (01/12/2026), correção consolidada (ADR 0044 §17):** a localização de uma sessão é estabilizada por uma trava consultiva **por sessão** (`SessionLocationLock`: exclusiva na transferência, compartilhada nas operações que autorizam pela localização), sempre depois da trava estrutural do tenant; a admissão da mensagem do cliente com o contexto bloqueado é uma **marca durável** (`received_while_structure_blocked`), decidida pelo estado confirmado e não por relógio, que a IA e os fluxos respeitam; instâncias recusadas por estrutura são adiadas ou canceladas, nunca reivindicadas indefinidamente. `ContactCenter` passa a integrar a guarda do banco compartilhado.

> **Nota (02/12/2026, Etapa 06, 7.ª rodada, ADR 0044 §18):** a mensagem de cliente aceita pelo Receiver durante o bloqueio estrutural e mantida no Inbox durável é julgada pelo instante de **recepção** (carimbado sob a trava estrutural compartilhada do tenant) e pela marca gravada no evento, nunca pelo instante do processamento; ela é preservada e nunca vira entrada automática. Não altera as fronteiras aprovadas.

> **Nota (02/12/2026, Etapa 06, 8.ª rodada, ADR 0044 §19):** a prova de ordem entre a recepção da mensagem e as restaurações de estrutura é **por entidade** (organização, unidade e setor do contexto da rota), nunca por tenant inteiro: contextos não afetados seguem elegíveis. O ajuste do BOUNDARIES §12.2 aguarda autorização expressa do proprietário; as fronteiras aprovadas não mudaram.

> **Nota (02/12/2026, Etapa 06, 9.ª rodada, ADR 0044 §20):** a elegibilidade de uma mensagem que esperou no Inbox é julgada por **evidência durável da ordem** (snapshot transacional tomado pelo Receiver) comparada, pelo Tenancy, com as transações de restauração que alteraram a cadeia do contexto efetivo da sessão; não por contenção de trava nem por relógio. O Receiver não decide nem espera. O ajuste do BOUNDARIES §12.2 aguarda autorização expressa; as fronteiras aprovadas não mudaram.

> **Nota (02/12/2026, Etapa 06, ADR 0044 §21):** a 9.ª auditoria deu parecer favorável com ressalvas e o proprietário aprovou o texto do BOUNDARIES §12.2 (REC-7, v0.4.13): o Receiver captura o snapshot transacional (sem trava, sem espera, sem chamada a outro módulo, à IA ou ao provedor), e o Tenancy julga. Restauração em **outro** cluster exige automação suspensa e reconciliação segura (BACKUP-E-RESTAURACAO.md).

> **Nota (05/12/2026, encerramento técnico da Etapa 06):** nenhuma decisão arquitetural nova. A Etapa 06 foi validada (11.ª auditoria favorável; 7004 testes aprovados, 0 reprovados, 15 ignorados por dependerem de pgvector e Ollama reais, BL-44) e aguarda só o commit definitivo. Registrado, sem implementação: a diretriz de **configuração inicial simplificada com personalização progressiva** (uma única arquitetura para todos os portes; ESTRATEGIA-EMPRESARIAL §13) e as ressalvas BL-58 (revalidar autorização sob a trava na revogação de sessões) e BL-60 (eventos diretos de auditoria após o commit). Ver `docs/operations/ETAPA-06-ESTRUTURA-EMPRESARIAL.md` §22.
