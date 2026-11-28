# Etapa 05 — Interface de configuração dos provedores de inteligência artificial

Status: **implementada e validada somente com simuladores** (27/11/2026). Uma migration ADITIVA (coluna nullable `ai_gateway.ai_tenant_settings.ai_enabled_since`, autorizada pelo proprietário em 27/11/2026; seção 17), sem chamada paga, sem chave real, sem instalar o Ollama. O controle geral de ativação e desativação da IA (seção 17) foi acrescentado depois do commit `2f76cf9`. A validação real dos provedores (OpenAI, Anthropic, Ollama) continua na **Etapa 13**; nada aqui comprova compatibilidade com as APIs comerciais.

## 1. Estratégia comercial aprovada (modalidade C, híbrida)

O ia.bimeta suportará, progressivamente, **A) BYOK** (o cliente usa a credencial do próprio contrato e paga direto) e **B) IA fornecida pela BImeta** (provedores comerciais ou infraestrutura própria). **Esta etapa implementa só o necessário para a modalidade A e para o Ollama em infraestrutura autorizada**: OpenAI e Anthropic com credencial própria, Ollama sem chave. Nada foi construído "para o futuro": não há credencial comercial compartilhada, repasse, plano, franquia, crédito, cobrança por token, faturamento nem limite monetário (Etapa 12). A convivência futura das duas modalidades fica aberta porque o campo `supply` de cada provedor (`Byok` ou `Infrastructure`) já distingue quem fornece, e a origem da credencial (`AiCredentialSource`) continua com `PlatformManaged` reservada e recusada.

## 2. Diagnóstico e componentes reaproveitados

| Já existia (reaproveitado, não duplicado) | Uso nesta etapa |
|---|---|
| `AiTenantConfigurationService` (BYOK cifrado AES-GCM por tenant+provedor, padrão, auditoria, conflito por versão) | Cadastro, substituição e remoção de credencial; escolha do padrão |
| `AiGatewayService` (suspensão, limites, ledger, adaptadores) | Teste de geração |
| `AiModelCatalog` / `AiModelSelector` / `AiProviderRegistry` | Provedores e modelos autorizados |
| `IAiProvider.RequiresCredential` (Etapa 04) | Ollama sem chave, OpenAI e Anthropic exigem |
| `OllamaServerProbe` (Etapa 04) | Verificação do servidor Ollama (agora também usada pelo teste de conectividade) |
| Permissões híbridas e catálogo de permissões (Etapa 01); suspensão (Etapa 02) | Permissões de IA; regras de suspensão |
| `Configuracoes` no React, `createApi`, `criarFetch` dos testes | Nova aba "Inteligência artificial" |

**Novo:** `AiProviderAdminService` (Core do AiGateway, casos de uso da tela), `AiAccess`, `AiDiagnosticStore`, `AiDiagnosticThrottle`, a porta opcional `IAiProviderDiagnostics` nos três adaptadores, `AiGatewayService.GenerateDiagnosticAsync`, o projeto `IaBimeta.AiGateway.Presentation` (rotas) e o componente `IaProvedores`. A `Presentation` é a C1.5 prevista no ADR 0017 (a API administrativa); a matriz de dependências entre módulos **não mudou** (teste de arquitetura atualizado: Presentation referencia só o SharedKernel e o Core).

## 3. Responsabilidades

| BImeta (plataforma) | Tenant |
|---|---|
| Disponibilizar provedores; administrar o catálogo autorizado de modelos; configurar endpoints; administrar a infraestrutura Ollama; definir capacidades e restrições técnicas; (futuro) modalidades comerciais | Cadastrar, substituir e remover **credenciais próprias**; testar conectividade e geração; escolher **provedor e modelo padrão** dentre os autorizados; consultar a situação |

O tenant **não** pode: alterar endpoints, informar URL, habilitar modelo fora do catálogo, alterar preços ou limites comerciais, acessar credencial de outro tenant, nem recuperar uma chave já guardada. **Operadores da plataforma não recebem nenhuma das permissões de IA e nenhuma rota devolve o valor de uma chave.** O catálogo e os endereços continuam sendo configuração de infraestrutura (`AiGateway:Catalog`, `AiGateway:Providers:*`), sem interface nesta etapa.

## 4. Permissões

Cinco permissões novas, de **escopo do tenant** (nunca de organização), delegáveis pelo mecanismo da Etapa 01 (catálogo "Inteligência artificial"; proibição de escalada preservada), concedidas **por padrão só ao administrador do tenant**:

| Permissão | Faz |
|---|---|
| `AiSettingsRead` | consultar provedores, modelos, situação das credenciais e diagnósticos |
| `AiSettingsManage` | escolher o provedor e o modelo padrão |
| `AiCredentialManage` | cadastrar, substituir e remover credenciais |
| `AiConnectivityTest` | testar conectividade (sem geração) |
| `AiGenerationTest` | testar geração (pode gerar cobrança) |

**Correção (complementação, 27/11/2026):** a permissão genérica `TenantSettingsManage` **NÃO substitui** mais as específicas de IA. Antes, `AiAccess` aceitava a genérica como alternativa e uma restrição individual explícita a uma permissão específica (por exemplo, retirar `AiCredentialManage` de quem tem `TenantSettingsManage`) seria neutralizada por ela. Agora vale **só a permissão específica** de cada operação (teste de integração: quem tem a genérica e nenhuma específica é recusado em todas as operações). O administrador do tenant continua com as cinco por padrão; o contexto de sistema (provisionamento, desenvolvimento) segue autorizado como em todo o produto. Supervisores, atendentes e usuários não recebem nada por padrão; o Embedded não alcança as rotas. **A segurança está no servidor**; a interface só esconde o que não pode.

## 5. API administrativa (`/ai`, `IaBimeta.AiGateway.Presentation`)

| Rota | Faz | Permissão |
|---|---|---|
| `GET /ai/settings` | padrão atual, provedores, modelos autorizados, credenciais (só presença, impressão digital e data), diagnósticos, avisos | `AiSettingsRead` |
| `PUT /ai/settings/default` `{providerId, modelId}` | escolhe o padrão | `AiSettingsManage` |
| `PUT /ai/providers/{id}/credential` `{apiKey}` → 204 | cadastra ou substitui | `AiCredentialManage` |
| `DELETE /ai/providers/{id}/credential` | remove; devolve `{revoked, wasDefaultProvider}` | `AiCredentialManage` |
| `POST /ai/providers/{id}/connectivity-test` `{modelId?}` | verificação sem geração | `AiConnectivityTest` |
| `POST /ai/providers/{id}/generation-test` `{modelId, confirmed}` | geração sintética | `AiGenerationTest` |

DTOs próprios (nunca entidades). O tenant vem do contexto da sessão: um `tenantId` no corpo é ignorado, e **não existe** rota para informar URL, identificador livre de modelo, preço ou limite. Erros: 401 sem sessão, 403 sem permissão, 400 validação (código estável), 409 conflito (`credential-required`, `tenant-suspended`, `test-in-progress`, `config-changed`), 429 `rate-limited` com `Retry-After`, 503 `secrets-unavailable`.

## 6. Credenciais

- **Reaproveitamento integral do BYOK**: cifra AES-256-GCM em repouso, vinculada a tenant+credencial+provedor; isolamento por tenant. A substituição é **uma só gravação** do registro (o valor novo é cifrado antes; a anterior não é removida antes de a nova estar gravada).
- A API **nunca devolve** a chave. A interface mostra só: cadastrada ou não, **impressão digital** (12 hex, já existente), data de atualização e o resultado do último teste.
- Sem chave em log, auditoria ou mensagem de erro (testes de integração varrem as tabelas do esquema, a auditoria e os logs do Api e do Worker; testes de interface conferem o DOM, o `localStorage` e o `sessionStorage`).
- Frontend: campo de **senha** (`autocomplete="new-password"`), enviado uma vez e **apagado do estado** antes mesmo do fim do envio (sucesso, falha e cancelamento); nunca é lido de volta para preencher edição, nem guardado em URL, armazenamento do navegador ou estado global.
- **Ollama não tem chave** (`RequiresCredential = false`): a API recusa cadastrar credencial para ele (`credential-not-used`) e a interface não mostra campo. **OpenAI e Anthropic continuam exigindo** (`RequiresCredential = true`, padrão).
- Cadastrar ou substituir ou remover a credencial **invalida** os diagnósticos daquele provedor.

## 7. Múltiplos provedores e padrão

Um tenant mantém simultaneamente credencial OpenAI, credencial Anthropic e acesso ao Ollama (quando a plataforma ativou o modelo no catálogo). **Há um único provedor/modelo padrão por tenant** (por agente é a Etapa 09). Cadastrar credencial ou testar outro provedor **nunca altera o padrão**. **Não há fallback automático nem troca silenciosa de modelo.**

`PUT /ai/settings/default` valida **no servidor**: adaptador registrado (`provider-not-implemented`), modelo **ativo no catálogo** (`model-not-authorized`; identificador livre é recusado), credencial presente quando exigida (`credential-required`) e coerência (a situação habilitada/desabilitada da IA é preservada; `Blocked` continua só da plataforma). **Configuração elegível não é configuração testada:** salvar **não faz chamada** ao provedor; a resposta traz avisos (`connectivity-not-verified`, `generation-not-tested`, `model-unavailable-per-last-check`). Só um diagnóstico **fresco** que diga que o modelo **não serve à conversa** recusa a escolha (`model-not-conversational`); sondagem negativa ou inconclusiva **nunca** é tomada como confirmação de disponibilidade.

**Remoção da credencial do provedor padrão:** é **sempre permitida** (inclusive por segurança). A interface avisa o impacto antes de confirmar; depois, o aviso `default-credential-missing` fica visível. O atendimento **falha fechado** (o AiGateway devolve `credential-missing` sem chamar nenhum provedor), e a conversa segue o tratamento existente de indisponibilidade da IA: transferência ao atendente. **Limitação documentada:** uma chamada de IA já admitida (em voo) antes da remoção termina com a credencial que já foi resolvida; as seguintes falham. Nenhum outro provedor é usado (teste de integração).

## 8. Estados e diagnósticos

A interface **não apresenta provedor como operacional só porque existe adaptador**. Estados mostrados, separados: implementado, autorizado (modelos ativos), configurado, credencial cadastrada, conectividade não verificada / verificada / falha de autenticação / servidor inacessível / modelo indisponível / não suportada / inconclusiva, modelo autorizado, geração testada / falha / não executada. **Cada resultado leva a data e hora**; fica **desatualizado** (e nunca confirma) quando a credencial muda ou é removida depois do teste, ou passa de 24 horas. Para o **Ollama** a tela mostra os seis estados separados: cadastrado no catálogo, habilitado, servidor acessível, modelo instalado, capacidade conversacional **declarada** e compatibilidade funcional **validada** (só o teste de geração a confirma).

**Armazenamento dos resultados:** em memória do Api (`AiDiagnosticStore`), por tenant, provedor, modelo e tipo. **Sem migration.** Limites assumidos: o resultado não sobrevive a um reinício do Api nem é compartilhado entre instâncias; nesses casos volta a "não verificado", nunca a "verificado". O histórico durável fica na auditoria e no ledger (os testes de geração). Se um dia for preciso persistir, é migration aditiva à parte (com autorização).

### 8.1 Teste de conectividade (sem geração)

Cada adaptador implementa a porta opcional `IAiProviderDiagnostics` com **só o que a documentação oficial oferece** (lida em 27/11/2026):

| Provedor | Verificação | Referência | O que a documentação NÃO diz |
|---|---|---|---|
| OpenAI | `GET {base}/models/{modelo}` com `Authorization: Bearer` (objeto `id`, `object`, `created`, `owned_by`) | https://developers.openai.com/api/reference/resources/models | códigos 401/403/404 desta chamada; se é gratuita ou limitada por taxa; escopo de chave restrita (um 403 vira *inconclusivo*, nunca "indisponível"); **não há campo de capacidades** (conversa fica "não verificado") |
| Anthropic | `GET {base}/models/{modelo}` com `Authorization: Bearer` e `anthropic-version` (`id`, `lifecycle`, `capabilities`...) | https://platform.claude.com/docs/en/api/models | se é gratuita; o 404 específico do modelo inexistente; se `x-api-key` serve aqui; nenhuma capacidade diz "serve à conversa" (fica "não verificado"); `retired` = indisponível |
| Ollama | `GET /api/version`, `GET /api/tags`, `POST /api/show` (`OllamaServerProbe`) | docs.ollama.com (ver `ETAPA-04-OLLAMA.md`) | o diagnóstico é instantâneo; "declara `completion`" não é compatibilidade funcional |

**Que seja gratuita não está documentado**: a chamada não gera texto nem consumo registrado no ledger, mas a cobrança, se houver, não é afirmada. Regras: **não substitui por geração** (provedor sem verificação própria responde `supported: false` e nada é verificado); timeout de 10 s, cancelamento, sem redirecionamento, **sem dado de cliente**, não altera o padrão, proteção contra abuso (10 por 5 minutos por empresa e **um teste por vez por provedor**), respeita a suspensão e a autorização. Nunca devolve o endereço do servidor nem texto do provedor.

### 8.2 Teste de geração

Operação **distinta**: `AiGatewayService.GenerateDiagnosticAsync(provedor, modelo)`. Provedor e modelo são escolhidos **explicitamente** (do catálogo) **sem tocar o padrão** do tenant, passando pela **mesma sequência** do atendimento: suspensão, habilitação (IA desabilitada ou bloqueada recusa), limites do tenant (os padrão da plataforma se ele ainda não tem configuração), credencial **do tenant**, vaga e **ledger**, adaptador. A mensagem é **sintética e fixa** (sistema e usuário definidos no código, sem conversa, canal, workflow, ferramenta nem consulta externa), com **saída limitada a 64 tokens** e tempo de 30 s. **Exige confirmação explícita** (`confirmed: true`; a interface avisa que provedores comerciais podem cobrar). O consumo é registrado como qualquer chamada, com `correlation_id = diagnostic:<id>` (a finalidade diagnóstica no ledger, **sem coluna nova**). Não faz fallback. Proteção contra abuso: 5 por 10 minutos por empresa e um por vez por provedor (429 com `Retry-After`). Falha **antes** de chamar o provedor (limite, suspensão, configuração) aparece como "não executado" e não vira "falha do provedor" guardada.

## 9. Consumo e custos

O **ledger não foi alterado**. Os testes de geração são operações reais de consumo: `Confirmed`/`Reported` com tokens do provedor, ou `Indeterminate`/`Unknown` quando o resultado é incerto (cobra a reserva). Preservada a distinção entre consumo confirmado, desconhecido, ausência comprovada e **ausência de tarifa comercial por token** (Ollama: custo estimado 0, que não significa custo operacional zero). Gestão financeira: Etapa 12.

## 10. Auditoria

Reaproveita o módulo Audit. Entradas (tenant, usuário, data, correlação do contexto): `ai-gateway.credential.set` e `.revoke` (recurso `provedor:credencial`), `ai-gateway.settings.set` (recurso `provedor:modelo`), `ai-gateway.connectivity.test` e `ai-gateway.generation.test` (recurso `provedor:modelo`, resultado `Success`/`Failed`). **Nunca** chave, texto cifrado, prompt nem resposta. **As recusas por permissão (403) também são auditadas**, com resultado `Denied` (operação e tipo de recurso, sem provedor, modelo nem dado), como nos demais módulos.

## 11. Concorrência

- Troca da credencial **durante** um teste: o teste guarda o marcador (impressão digital) da credencial com que começou; ao terminar, **relê sem rastreamento** o que está gravado; se mudou, o resultado **não é guardado como validado** (`superseded: true`). Cobre também a remoção.
- Dois testes do mesmo provedor ao mesmo tempo: o segundo é recusado (`test-in-progress`); excesso de testes: 429.
- Alteração concorrente de padrão e credencial: o token de versão e os índices únicos existentes viram `409 config-changed`; a interface recarrega.
- Suspensão: empresa suspensa recusa os dois testes (409 `tenant-suspended`) sem chamar o provedor nem gravar ledger; a reativação **não refaz nada** sozinha.
- Sem arquitetura distribuída: o limitador e o armazenamento de diagnósticos são do processo (ver limites na seção 8).

## 12. Interface

Configurações → **Inteligência artificial** (só com `AiSettingsRead`; a área Configurações abre também para quem só tem essa permissão). Duas áreas:

- **Provedores**: um cartão por provedor (OpenAI, Anthropic, Ollama) com nome, tipo de fornecimento ("credencial própria da empresa" ou "servidor da infraestrutura, sem chave"), situação, credencial (cadastrada/não, identificador, data), modelos autorizados com janela de contexto, limite de saída e resultados dos diagnósticos (com data e "desatualizado"), selo de provedor padrão. Ações por permissão: cadastrar/substituir credencial, remover (com confirmação e aviso de impacto), testar conexão, testar geração (com confirmação de cobrança). **Nenhum campo de endereço de servidor.**
- **Modelo padrão**: escolha de provedor e modelo autorizado, características técnicas, avisos de indisponibilidade e de "não testado".

Estados claros: carregando, sucesso, falha, ausência de configuração, permissão insuficiente (403), serviço indisponível (com "tentar de novo"). Reaproveita os estilos e componentes existentes.

## 13. Testes

Todos com **servidores HTTP simulados** (nenhuma rede, chave ou modelo real).

| Suíte | Resultado (27/11/2026, implementador) |
|---|---|
| Integração da Etapa 05 (`ProvedoresDeIaAdminTests` 19 + `ProvedoresDeIaApiTests` 4) | 23 aprovados |
| Integração direcionada ampla (Identity, Usuários, Permissões, Embedded, AiGateway, Agents, Provision, DevelopmentAi, Tenancy, Retenção, Plataforma), antes dos ajustes finais de dois testes e da auditoria de recusas | 734 de 736; as 2 falhas eram **dos próprios testes novos** (dependiam de contagens globais dos simuladores e da ordem de auditorias com o relógio controlado), corrigidos e reexecutados (23 aprovados). **A faixa ampla não foi reexecutada depois** da auditoria de recusas (alteração só no `AiProviderAdminService`) |
| OpenAI / Anthropic / Ollama (adaptadores) | 98 / 94 / 106 |
| AiGateway unitário / Identity / SharedKernel / Tenancy / Agents unitário | 197 / 338 / 112 / 116 / 908 |
| Arquitetura | 92 |
| Frontend (todas as suítes; 26 novas) | 541 (38 arquivos) |

- **Backend (integração, PostgreSQL real):** `ProvedoresDeIaAdminTests` (19): consulta sem estados positivos inventados; isolamento entre empresas; permissões específicas; cadastro/substituição/remoção sem exposição (tabelas, auditoria) e invalidação de diagnósticos; credenciais simultâneas sem mudar o padrão; Ollama sem chave; validações de padrão; elegível × testado; conectividade sem geração e sem ledger; falhas de autenticação/modelo/inconclusivo; teste de geração (confirmação, AiGateway, ledger `diagnostic:`, padrão intacto, 64 tokens); ausência de fallback; suspensão; credencial trocada durante o teste; concorrência e limite; revogação da credencial do provedor padrão. `ProvedoresDeIaApiTests` (4): 401/403 em todas as rotas, sem chave em resposta ou log, validação do servidor, tenant do corpo ignorado, ausência de rotas de URL/preço/limite.
- **Adaptadores (unidade):** `OpenAiConnectivityTests`, `AnthropicConnectivityTests`, e os de conectividade do Ollama em `OllamaChatProviderTests`.
- **Contratos/arquitetura:** `GatewaySemCredencialTests` e a atualização do grafo de projetos.
- **Frontend (26):** `IaProvedores.test.tsx` cobre provedores, estados, permissões, formulários de credencial, limpeza, confirmações de remoção e de geração, seleção do padrão, carregamento, falhas e atualização após cada operação.

## 14. Procedimento de validação funcional (simuladores)

1. `Start-WhatsAppSimulado.ps1` (5198), `Start-OpenAiSimulada.ps1` (5199), `Start-AnthropicSimulada.ps1` (5200) e `Start-OllamaSimulado.ps1` (5201); PostgreSQL 5433.
2. Api e Worker com `AiGateway__Providers__OpenAi__BaseAddress=http://127.0.0.1:5199/v1/`, `AiGateway__Providers__Anthropic__BaseAddress=http://127.0.0.1:5200/v1/`, `AiGateway__Providers__Ollama__BaseAddress=http://127.0.0.1:5201/` e `AiGateway__Catalog__Models__3__Status=Active` (o modelo do Ollama vem desativado).
3. `.\tools\dev\Novo-TenantDeProvedoresDeDemonstracao.ps1` cria a empresa `demo-provedores` (administrador com as permissões de IA e uma atendente sem elas).
4. Interface (http://localhost:5173): entrar como o administrador e percorrer **Configurações → Inteligência artificial**: cadastrar a chave sintética da OpenAI e a da Anthropic (qualquer texto serve nos simuladores); ver o Ollama sem campo de chave; testar conexão e geração de cada um; escolher o padrão; enviar uma mensagem por `Send-MensagemWhatsApp.ps1 -Tenant demo-provedores` e ver a resposta do provedor escolhido; trocar o padrão e repetir; substituir e remover credenciais; parar o simulador do provedor padrão e ver o atendimento transferir ao atendente sem usar outro provedor; entrar como a atendente e confirmar que a aba não existe.

## 15. Limitações e pendências

1. **Nada foi validado com as APIs reais**: formatos seguem a documentação oficial (seção 8.1). Pendência da **Etapa 13** (incluindo a verificação de modelos da OpenAI e da Anthropic, o 404 de modelo inexistente, a eventual cobrança e os limites de taxa das chamadas de modelos).
2. Resultados dos diagnósticos **em memória** (seção 8): não persistem, não são compartilhados entre instâncias.
3. Os limites de abuso são **do processo** (não distribuídos).
4. Uma chamada de IA já admitida antes da remoção da credencial termina com a credencial já resolvida.
5. Nomes comerciais dos provedores vivem na interface (o catálogo não os traz); capacidades dos modelos só quando o provedor as informa (Ollama) ou o catálogo as declara (janela e saída).
6. Catálogo, endpoints e infraestrutura Ollama continuam sem interface (configuração da plataforma).
7. Preservadas as pendências das Etapas 01 a 04, 12 e 13, e as jurídicas (retenção, política de uso dos provedores, licença do modelo local).

## 16. Resultado da validação funcional local (27/11/2026, empresa `demo-provedores`, simuladores)

Feito **pela interface real** (navegador): login do administrador, aba Configurações → Inteligência artificial, cadastro da chave sintética da OpenAI (campo de senha, mensagem "Credencial salva (cifrada)... não será exibida de novo"), teste de conexão da OpenAI ("Conectividade verificada em 27/11/2026 11:35:47", com os itens acessível, autenticação, modelo disponível e capacidade "não verificado"). O restante foi exercido pelas **mesmas rotas que a interface chama** (curl, com o token do administrador): atendente sem permissão recebe 403; Anthropic (chave sintética, conectividade `Verified`, geração `Succeeded` com 900/40 tokens); Ollama sem chave (conectividade com os itens acessível/instalado/conversa declarada, geração 300/40; cadastro de chave recusado `credential-not-used`); OpenAI (geração); padrão trocado para OpenAI (sem avisos, pois conectividade e geração estavam válidas) e mensagem de WhatsApp respondida por `openai/gpt-5-mini`; padrão trocado para a Anthropic e nova mensagem respondida por `anthropic/claude-haiku-5-5` (ledger `Confirmed`/`Reported`); **substituição da credencial** (diagnósticos do provedor voltam a "não verificado/não testado"); **remoção da credencial do provedor padrão** (`wasDefaultProvider: true`, aviso `default-credential-missing`) e mensagem seguinte **sem nenhuma chamada** a provedor nem linha nova no ledger (5 antes e 5 depois), sem fallback; **indisponibilidade**: com o Ollama simulado desligado e como padrão, a mensagem gerou 3 tentativas `Indeterminate`/`Unknown` (`server-unavailable`), nenhuma chamada à OpenAI nem à Anthropic, e a conversa seguiu ao atendente. Nenhuma API comercial foi acessada. As telas dos demais passos (remoção e geração com confirmação, modelo padrão) estão cobertas pelos 26 testes de interface; **não foram todas percorridas no navegador nesta rodada**.

## 17. Controle geral de ativação e desativação da IA (complementação aprovada em 27/11/2026)

### 17.1 Regra de negócio

O administrador autorizado do tenant ativa ou desativa o **atendimento por IA da própria empresa**. **Reaproveita o mecanismo que já existia** (`AiTenantStatus`: `Enabled`, `Disabled`, `Blocked`, no `AiTenantConfigurationService`): nenhum segundo interruptor. Rota `PUT /ai/settings/enabled` `{enabled}` (permissão `AiSettingsManage`; consulta por `AiSettingsRead`, campo `aiEnabled` e `enabledSince` em `GET /ai/settings`). A resposta traz o estado que o servidor **gravou** (`aiEnabled`, `status`, `changed`, `enabledSince`).

**Desativar a IA NÃO é suspender a empresa.** A suspensão é da BImeta (Etapa 02), bloqueia toda a operação automática da empresa e **prevalece**; a desativação é do tenant, só afeta a IA, e **não** reativa nem suspende nada. O tenant também não reverte uma IA **bloqueada pela plataforma** (`ai-blocked`) nem altera outro tenant.

| Com a IA desativada | Situação |
|---|---|
| Mensagens dos clientes | continuam chegando e ficam **preservadas** (mensagem e histórico) |
| Atendimento humano | segue; a conversa nova é **encaminhada ao atendente** pelo mecanismo existente (`HandoffFlow` do Agents, motivo `ai-disabled`, com o aviso aprovado do tenant) |
| Chamadas de IA do atendimento | **nenhuma** (nem modelo, nem resposta direta do FAQ, nem por similaridade) |
| Respostas automáticas geradas por IA | **nenhuma** nova |
| Teste de geração | **recusado** (`409 ai-disabled`, antes de qualquer chamada) |
| Credenciais, provedor e modelo padrão | **preservados** |
| Configuração dos provedores, cadastro/substituição/remoção de credenciais | **disponíveis** |
| Teste de conectividade (sem geração) | **disponível** |
| Workflows que não dependem de IA | **preservados** (o roteador e o runtime não consultam o estado da IA) |
| Workflow com nó de IA | o fluxo executa até entregar ao agente; o agente então **encaminha ao atendente** sem chamar o modelo |

O aviso de transferência é um **texto aprovado do tenant, determinístico** (não gerado por IA): é o mesmo que o produto já usa quando a IA não está configurada, e nenhuma conversa fica sem tratamento só porque a IA está desativada. Nenhuma arquitetura de filas nova (a Etapa 07 não foi antecipada).

### 17.2 Como o corte funciona (migration aditiva)

Para a reativação não reprocessar o período desativado, como a suspensão faz com `OperationalSince`, a configuração guarda **`ai_enabled_since`** (nullable): o instante da última transição **para Habilitada** (nulo se nunca foi desativada). Trocar provedor, modelo ou limites **não** o move. O estado chega ao atendimento pela porta `ITenantAiGate` (SharedKernel, implementada no AiGateway e injetada como dependência **opcional**; sem ela a IA vale como ativada, como nos testes de módulo isolado). **Migration** `20261127224121_AiEnabledSince` (aditiva; `Down` remove a coluna; nenhum dado é reescrito; **rollback:** `dotnet ef migrations remove`/`database update <anterior>` ou executar o `Down`).

### 17.3 Operações pendentes e concorrência

| Situação | Comportamento |
|---|---|
| Mensagem recebida com a IA desativada | abre turno (para tratamento); o executor a **encaminha ao atendente**, sem modelo |
| Turno **agendado** antes da desativação, ainda não executado | idem: vai ao atendente quando executa (verificado no `RunClaimedAsync`, antes do FAQ, da busca e do modelo) |
| Turno **em execução** (chamada ao modelo já iniciada) quando a IA é desativada | **a chamada não é cancelada** (não se promete cancelar chamada externa já iniciada); o **consumo fica no ledger**; ao voltar, a resposta é **suprimida** (não vira mensagem) e a conversa vai ao atendente |
| Falha e nova tentativa de turno | cada execução reavalia o estado: desativada → atendente |
| Resposta **gerada e ainda não enviada** | o `OutboundSender` a **suprime** (falha definitiva visível `ai-disabled`, nenhuma chamada ao provedor do canal) se a IA está desativada ou a mensagem é anterior à última reativação; **só** a resposta GERADA pelo modelo (o aviso e os textos aprovados não são suprimidos). O atendente decide (`RequestResend`). Uma mensagem que o provedor do canal já recebeu **não** é cancelada |
| Alterações simultâneas | o gateway recusa a chamada com `TenantAiDisabled` mesmo se a desativação ocorrer entre a verificação do turno e a chamada (a recusa vira encaminhamento ao atendente pelo tratamento existente); a versão otimista da configuração protege duas alterações do estado |

**Ao reativar:** só mensagens **recebidas depois** (e turnos criados depois) do corte são atendidas pela IA; o agendador **não abre turno** para estímulo anterior ao corte; um turno antigo que ainda esteja pendente vai ao atendente (nunca é respondido pela IA); respostas suprimidas **não são reenviadas**; conversas **assumidas por humano** continuam com ele (o turno é cancelado por "não é mais da IA"). Nada usa bloqueio distribuído nem infraestrutura nova.

### 17.4 Atividades de conhecimento (decisão aprovada)

Decisão do proprietário em 27/11/2026: **manter disponíveis** as atividades que **não respondem a clientes**; bloquear só o que responde ao cliente.

| Atividade | Com a IA do tenant desativada |
|---|---|
| Resposta direta do FAQ, resposta por similaridade (busca semântica) e modelo no turno | **bloqueadas** (o turno vai ao atendente; teste de integração com FAQ `AutoReply`) |
| Indexação/vetorização do FAQ (embeddings, Ollama local, fora do AiGateway) | **disponível**: é infraestrutura de indexação, não atende cliente. **Pode consumir CPU/memória do servidor de IA local** |
| Sugestões da IA local ao administrador (geração local, `ILocalGenerationProvider`) | **disponíveis**: o administrador as pede e aprova, nunca vão a cliente. **Podem consumir recursos do servidor de IA local** |
| Revisão de lacunas e configuração semântica | disponíveis (administrativas, sem IA) |

Garantia estrutural: um teste varre o código e confirma que o Knowledge e os serviços administrativos do Agents **não** consultam o estado da IA do tenant, e que o turno e o agendador consultam. Os caminhos de geração local **não atendem cliente**, então a desativação não pode ser contornada por eles. A suspensão da empresa, esta sim, continua adiando a indexação (Etapa 02).

### 17.5 Auditoria

`ai-gateway.status.disable` e `ai-gateway.status.enable` (tenant, usuário, data e correlação do contexto), com o **estado anterior e o novo** no recurso (`Enabled:Disabled`, `Disabled:Enabled`) e resultado `Success`; repetir o mesmo estado não grava; recusas por permissão ficam como `Denied` (`ai-gateway.status.set`). Nunca credencial nem conteúdo.

### 17.6 Interface

Em **Configurações → Inteligência artificial**, o bloco **"Atendimento por inteligência artificial"** fica em destaque **acima** das abas Provedores e Modelo padrão: estado (Ativada, Desativada ou Bloqueada pela plataforma), explicação das consequências, botão **Desativar a IA** / **Reativar a IA** com **confirmação** (diálogo com as consequências), estado de carregamento ("Desativando..."), confirmação de sucesso **somente depois** de o servidor confirmar e a tela recarregar (a tela mostra sempre o estado que o servidor devolve) e tratamento de falhas. Sem `AiSettingsManage` fica somente leitura; sem padrão configurado ou com IA bloqueada não oferece o botão. Desativada: a tela **mantém** provedores, credenciais e teste de conexão e **desabilita o teste de geração**, com a explicação.

### 17.7 Testes e resultados desta complementação

- **Integração (`IaDesativadaTests`, 14):** desativar/reativar preservando credencial e padrão e auditando anterior/novo; permissões (só leitura, atendente, **genérica sem a específica**) e recusa auditada; isolamento entre empresas; mensagem preservada, atendimento humano e nenhuma chamada nem resposta gerada; turno agendado antes; atendimento assumido por humano; teste de geração recusado e de conectividade permitido (mais configuração de provedores); **resposta gerada depois da desativação suprimida** (consumo no ledger); **resposta pendente suprimida pelo Sender** e não revivida na reativação; reativação sem reprocessar e mensagem nova atendida; suspensão prevalecendo (nos dois sentidos); IA bloqueada pela plataforma não revertida pelo tenant; resposta direta do FAQ bloqueada e restaurada; conhecimento administrativo independente.
- **Workflows (2, em `FluxoPontaAPontaTests`):** fluxo sem IA preservado; fluxo com nó de IA vai ao atendente.
- **API (`ProvedoresDeIaApiTests`, 5):** 401/403 em `PUT /ai/settings/enabled`, ativar/desativar pela API com `tenantId` do corpo ignorado, consulta refletindo o estado, geração recusada com 409 e conectividade permitida.
- **Frontend (+9, total 550):** controle em destaque, confirmações, carregamento, falha, estado refletindo o backend, somente leitura, bloqueada, e o teste de geração desabilitado com explicação.
- Resultados das regressões e da faixa ampla: ver seção 18.

### 17.8 Limitações

1. A chamada de IA **já iniciada** não é cancelada; só sua resposta é suprimida.
2. A resposta suprimida pelo Sender aparece como **falha de envio** (`ai-disabled`) para o atendente decidir; ela não é reenviada sozinha.
3. O aviso de transferência (determinístico) é enviado mesmo com a IA desativada.
4. A indexação e as sugestões locais seguem usando o servidor de IA local.
5. O corte `ai_enabled_since` é por tenant; o estado é lido a cada turno, agendamento e envio (sem cache).
## 18. Resultados da complementação (27/11/2026)

- **Testes direcionados:** `IaDesativadaTests` (14), 2 de workflows, 5 de API e 9 de frontend (total do frontend: 550) passaram.
- **Faixa ampla de integração:** 1353 de 1354 na primeira execução; a falha era um teste novo dependente de ordem/contagem global dos simuladores, corrigido. Depois da correção foram reexecutados apenas `ProvedoresDeIa|IaDesativada`; **a faixa ampla completa não foi reexecutada** depois dessa correção.
- **Demonstração (`demo-provedores`, simuladores, sem chamada real):** desativar e reativar a IA, seleção do modelo padrão e teste de geração com confirmação pela interface; credencial da OpenAI removida pela interface (a consulta `GET /ai/settings` mostra `present:false`). Restrição do atendente comprovada pela API (`ana@demo-provedores.local`: `GET /ai/settings` e `PUT /ai/settings/enabled` respondem 403); **a aba oculta ao atendente não foi capturada pela interface nesta sessão**.
- **Sem commit, push, merge ou rebase.** O HEAD real é `2f76cf9` (Etapa 05).

## 19. Correção dos apontamentos da revisão independente do Codex (parecer REPROVADO: 2 × P1 e 1 × P2)

**Situação do Git:** worktree `ia.bimeta-embedded`, branch `feature/v1-embedded`, HEAD `2f76cf98ef62f8fcc879ab886285903defc24b65` (commit intermediário da Etapa 05, ancestral do último aprovado `1e386c85d5855aafb1903d80fef8bfc4d2947149`). A complementação do controle da IA e estas correções **não estão commitadas**. Histórico preservado; nenhum commit, push, merge, rebase ou reset.

### 19.1 P1-01 — Reconciliação de mensagens anteriores à reativação da IA

**Causa.** O reconciliador (`AgentsReconciler`) só aplicava o corte da suspensão (`OperationalSince`). Uma mensagem recebida com a IA desativada, cujo evento chegou atrasado (depois da reativação), não abria turno em `OnInboundMessageAsync` (estímulo anterior a `ai_enabled_since`), mas continuava com mensagem não respondida em `AiAutonomous`; o reconciliador a encontrava e `EnsureTurnForPendingAsync` criava o turno com o **horário atual**, que passava no teste `LastReceivedAt < EnabledSince` do `TurnRunner`.

**Correção da 1.ª rodada (INSUFICIENTE, substituída em 19.8).** `EnsureTurnForPendingAsync` passou a receber um instante e a aplicar os cortes; o Worker passava `LastMessageAt`, o que se mostrou incorreto (ver 19.8).

**Limitação declarada na 1.ª rodada — JUSTIFICATIVA INCORRETA, retirada.** Afirmava-se que uma saída posterior à reativação implicava atendimento humano. Não implica: um fluxo com `DelegateToAgent` registra texto determinístico SEM cobrir a entrada e a sessão continua `AiAutonomous` (19.8).

### 19.2 P1-02 — Admissão final do envio de respostas geradas por IA

**Causa.** O `OutboundSender` verificava a IA uma vez, antes da espera de vazão e das gravações preparatórias; a admissão final reconsultava só a situação operacional do tenant. Uma desativação (ou desativação seguida de reativação) nesse intervalo não impedia o envio.

**Correção.** No mesmo ponto da admissão final da suspensão (Etapa 02), depois de todas as esperas e gravações e imediatamente antes do adaptador, o Sender reconsulta o estado **persistido** da IA (`ITenantAiGate`, sem entidade rastreada) para a resposta `Ai/Generated`: desativada, ou pedida antes de `ai_enabled_since` (referência = instante original do envelope, nunca o de uma retentativa), a tentativa que não aconteceu é desfeita (`RevertAttempt`, não contabilizada), a mensagem falha de forma visível e definitiva (`ai-disabled`, sem reenvio automático, sem nenhuma chamada ao adaptador); falha ao ler o estado (fail-closed) desfaz a tentativa e **adia** (`ai-state-unavailable`), nunca envia. Textos humanos, avisos determinísticos e textos aprovados não passam por esse bloco. Verificação inicial, proteção de suspensão e consumo já registrado no ledger preservados. Sem trava distribuída. **Limite declarado (igual ao da suspensão):** uma desativação exatamente entre esta leitura e a chamada imediata ao adaptador não cancela uma operação externa já admitida.

### 19.3 P2-01 — Diagnóstico de geração apresentado como sucesso

**Causa.** `IsSuccess` do resultado significa "houve completion e nenhum erro" e não avalia `StopReason`: uma recusa ou um truncamento virava `Succeeded` e validava o modelo.

**Correção (local, sem mudar `IsSuccess`).** Em `AiProviderAdminService.TestGenerationAsync` o estado passa a ser: `Succeeded` **somente** se `StopReason = Completed` com texto; `Refused` (código `model-refused`), `Truncated` (`output-truncated`), `Inconclusive` (`empty-response`, defensivo: o adaptador já trata saída vazia como falha técnica `empty-output`), `Failed` (falha técnica) e `NotExecuted`. Recusa, truncamento e inconclusivo guardam o diagnóstico mas **não validam** o modelo (o padrão exige geração `Succeeded` não desatualizada); a auditoria só registra `Success` para a concluída; o consumo continua no ledger. A interface mostra "geração NÃO validada" com o motivo.

### 19.4 Testes criados e evidências

| Apontamento | Testes (integração, PostgreSQL real) | Antes da correção | Depois |
|---|---|---|---|
| P1-01 | `IaDesativadaTests.O_reconciliador_nao_cria_turno_de_IA_…` (histórico de turnos, mensagem na desativação, evento atrasado depois da reativação, sessão sem turno, **caminho real** do `AgentsReconciler`, sem modelo, sem resposta, mensagem preservada, sessão humana preservada, mensagem nova reconciliada e respondida) | **falha** | passa |
| P1-02 | `SenderIaDesativadaDuranteOEnvioTests` (4 intercalações determinísticas: desativação na espera de vazão; na gravação da tentativa (trava de linha e `pg_stat_activity`); desativação+reativação na espera e na gravação; sem tentativa contabilizada; sem reenvio; controle com IA ativada) | 4 de 4 **falham**; o controle passa | passam |
| P2-01 | `ProvedoresDeIaAdminTests.O_teste_de_geracao_com_recusa_truncamento_…` (3 casos) e 3 testes de frontend (`Refused`, `Truncated`, `Inconclusive`) | `Refused`/`Truncated` validariam o modelo (apontamento do Codex; não reproduzido antes da correção por teste executado) | passam |

O "antes" de P1-01 e P1-02 foi medido neutralizando temporariamente as duas correções (5 de 6 testes novos falharam); os arquivos foram restaurados em seguida. Nenhuma migration nova (`20261127224121_AiEnabledSince` preservada; `Down` não executado).

### 19.5 Resultados da versão final da 1.ª rodada (27/11/2026) — **anteriores à correção 19.8; não valem para a versão final**

| Execução | Resultado |
|---|---|
| Faixa direcionada de integração (`SenderIaDesativada`, `IaDesativadaTests`, `ProvedoresDeIa*`, `SenderSuspensao`, Agents, Workflows, AiGateway) | 355 aprovados, 0 falhas |
| **Faixa ampla completa de integração** (reexecutada na versão final; a anterior, 1353 de 1354, é de versão superada) | **2268 aprovados, 15 ignorados, 0 falhas** (41 min) |
| Unitários: Agents / Channels / AiGateway / Workflows | 908 / 159 / 197 / 60, todos aprovados |
| Testes de arquitetura | 92 aprovados |
| Frontend (vitest) e build de produção | 553 aprovados (38 arquivos); build concluído |

Nenhuma falha intermitente nesta execução. O teste de recusa/truncamento/vazio mostrou que `end_turn` com texto vazio já é falha técnica no adaptador (`empty-output`); o estado `Inconclusive` ficou como defesa.

### 19.6 Validação funcional (simuladores locais, tenant `demo-provedores`; outros ambientes intactos)

Api e Worker recompilados e reiniciados. Sequência (o log do simulador da Anthropic é a testemunha das chamadas): mensagem 1 com a IA ativada → **chamada e resposta**; desativação **pela interface** (confirmação, "confirmado pelo servidor"; credencial e padrão preservados) → mensagem 2 **sem chamada** e na fila do atendimento humano (visível para a atendente); teste de geração **desabilitado com o motivo**, teste de conexão **disponível** (verificação, sem geração); reativação **pela interface** → mensagem 3 **atendida pela IA**; a mensagem 2 **não foi reprocessada**. Pela interface, a atendente (`ana`) **não vê** Configurações nem a configuração de provedores. Nenhuma API real acessada.

### 19.7 Limitações remanescentes e pendências preservadas

Reconciliação/devolução: a entrada pendente é lida nas 100 mensagens mais recentes da sessão; se não aparecer nelas, não é determinável e nenhum turno nasce (ver 19.8). Admissão final: operação já admitida pode concluir e uma desativação exatamente entre a leitura e a chamada ao adaptador não a cancela (19.2). Preservadas: diagnósticos em memória, limitador por processo, atividades administrativas de conhecimento e indexação, gestão financeira (Etapa 12), validação real dos provedores (Etapa 13) e pendências jurídicas e anteriores.

### 19.8 P1-01 remanescente (2.ª confirmação do Codex): o estímulo é o `ReceivedAt` da entrada pendente efetiva

**Causa confirmada.** `LastMessageAt` da sessão é atualizado também por mensagens de **saída** (`ServiceSession`). Há caminhos em que uma saída o move sem cobrir a entrada pendente e sem tirar a sessão de `AiAutonomous`: o fluxo com `DelegateToAgent` registra texto determinístico com `CoversInbound = false` (`FlowRuntime`/`TurnService`), e `AnsweredThroughSeq` não avança. A 1.ª correção passava `LastMessageAt` como estímulo: uma entrada do período desativado, seguida de uma saída depois da reativação, parecia "nova". Além disso, `OnReturnedToAiAsync` (devolução ao agente, `FlowReleasedToAgent`/`FlowDrainedToAgent`/volta ao modo IA) ainda criava o turno com o horário atual.

**Diferença.** `LastMessageAt` = último movimento da sessão (entrada **ou** saída). `ReceivedAt` (da `Message`, já persistido e exposto em `MessageView`) = quando o Conversations registrou **aquela** mensagem. Só o `ReceivedAt` da entrada que justifica o turno é o estímulo.

**Solução.** Sem migration, sem contrato público novo: o `TurnScheduler` passou a receber `IConversationQueries` (já referenciado pelo Agents) e resolve a **entrada pendente efetiva**: sessão com a IA no comando e `LastInboundSeq > AnsweredThroughSeq` (consulta existente `GetSessionAsync`); entre as 100 mensagens mais recentes (`GetHistoryAsync`, mais nova primeiro), a entrada do cliente de **maior sequência de entrada acima de `AnsweredThroughSeq`**. O turno nasce com o `ReceivedAt` **dela** (limitado ao agora), e só se ela não for anterior ao corte da suspensão (`OperationalSince`) nem ao da última reativação da IA (`ai_enabled_since`), aplicados num único ponto (`IsBlockedByCutoffAsync`, também usado por `OnInboundMessageAsync`). A IA **desativada** continua não bloqueando aqui (o turno nasce e vai ao atendente, sem modelo). Sem entrada pendente elegível, ou sem como determiná-la (não está nas 100 recentes), **nenhum turno de IA nasce e não há fallback para o horário atual**: a mensagem fica preservada para o atendimento humano.
- **Reconciliador** (`AgentsReconciler`): deixou de filtrar por `LastMessageAt` contra o corte; usa só `EnsureTurnForPendingAsync(sessão)`, que aplica a regra acima. (`LastMessageAt <= limite` segue como simples período de quietude.)
- **Devolução ao agente** (`OnReturnedToAiAsync`): sem turno aberto, aplica a mesma resolução. Com turno aberto, só o acorda (inalterado).
- **Várias pendentes:** vale a mais recente; uma entrada nova posterior à reativação inicia o atendimento normalmente e o histórico antigo continua permitido ao modelo. **Cobertura:** entrada já coberta ou sessão sem pendente não gera turno. **Humano:** sessão fora de `AiAutonomous` não gera turno.
- Verificados os demais pontos de criação de turno diretamente relacionados: `OnInboundMessageAsync` (já usa o `receivedAt` do evento), `OnContentChangedAsync` (só acorda turno aberto) e `OnSessionStateChangedAsync`/`Supersede`. **Correção documental P3 (parecer final do Codex):** a versão anterior desta linha afirmava que `OnSessionStateChangedAsync`/`Supersede` herdam as referências temporais do turno substituído. **Isso não corresponde ao código:** `OnSessionStateChangedAsync` passa `agora` (`TurnScheduler.cs:154`) e `AiTurn.Supersede` usa o parâmetro recebido como referência do sucessor (`AiTurn.cs:204`). O comportamento **não foi alterado** nesta rodada. Não foi demonstrado cenário comercial alcançável em que essa divergência contorne os caminhos corrigidos (o sucessor só nasce de um turno `Running` aberto, que já passou pelos cortes, e o executor revalida o corte com `LastReceivedAt` antes de qualquer chamada ao modelo). Nenhum outro ponto de criação de turno, além desse, usa `LastMessageAt` ou "agora" como estímulo.

**Testes (integração, PostgreSQL real, `IaDesativadaTests`):** Cenário 1 (reconciliador real; histórico de turnos; entrada na desativação; reativação; fluxo registra texto sem cobrir; `LastMessageAt` > corte e `ReceivedAt` < corte; sem turno, modelo ou resposta gerada; entrada e saída determinística preservadas); Cenário 2 (entrega real do `FlowReleasedToAgent` pelo relay até `OnReturnedToAiAsync`); Cenário 3/3b (controle positivo: entrada nova reconciliada com o `ReceivedAt` dela; devolução legítima com o `ReceivedAt` original; histórico preservado); Cenário 4 (entrada coberta, sem pendente, humano, várias pendentes, corte de suspensão com saída intermediária). Unitários: o `TurnScheduler` passou a receber um fake de `IConversationQueries` (`ConversasComPendenteFalsas`). **Antes da correção** (resolução voltando ao `LastMessageAt` da versão anterior): os Cenários 1, 2 e 4 **falham** (3/3b passam, são controles); voltando a "agora": 1, 2, 3 e 4 falham. **Depois:** todos passam.

**Limitação efetivamente remanescente.** A entrada pendente é procurada nas 100 mensagens mais recentes (máximo da consulta de histórico): numa sessão com mais de 100 saídas depois da entrada pendente, ela não é determinável e não há turno de IA. A mensagem não se perde e o histórico segue acessível por paginação; o encaminhamento humano é por ação autorizada do atendente: **não há encaminhamento automático nem alerta específico nesse ramo e pode ser necessária intervenção operacional** (registrado como BL-32, P2, para avaliação na Etapa 07). A resolução faz duas leituras do Conversations por sessão candidata (só quando há turno a criar).

**Resultados após a última alteração (versão final do P1-01, 27/11/2026):** faixa direcionada de integração (`IaDesativadaTests`, `SenderIaDesativada`, `SenderSuspensao`, `ProvedoresDeIa*`, Agents, Workflows, suspensão, reconciliador): **301 aprovados, 0 falhas**; unitários Agents 908, Channels 159, AiGateway 197, Conversations 532, Workflows 60 e arquitetura 92, todos aprovados. A faixa ampla de 2268 testes **não foi repetida** (é de antes desta correção localizada; os resultados da seção 19.5 pertencem à versão anterior). Frontend não foi alterado nesta rodada.

## 20. Encerramento formal da Etapa 05 (28/11/2026)

**Parecer final do Codex (revisão estática, sem execução independente das suítes): APROVADO COM RESSALVAS NÃO IMPEDITIVAS.** Não há P0 nem P1 remanescentes nos caminhos examinados. O proprietário autorizou o encerramento técnico e o commit local de conclusão. **O encerramento não autoriza exposição pública nem operação comercial em produção.**

### 20.1 Os três apontamentos originais: resolvidos
- **P1-01** — reconciliação e devolução ao agente: o estímulo é o `ReceivedAt` da entrada pendente efetiva (seções 19.1 e 19.8).
- **P1-02** — admissão final do Sender para respostas geradas (seção 19.2).
- **P2-01** — diagnóstico de geração com recusa, truncamento e resultado inconclusivo (seção 19.3).

### 20.2 Correção documental P3 e ressalva P2
- **P3:** a afirmação (seção 19.8) de que `OnSessionStateChangedAsync`/`Supersede` herdam as referências temporais foi corrigida: o código passa `agora` (`TurnScheduler.cs:154`) e `AiTurn.Supersede` usa o parâmetro recebido (`AiTurn.cs:204`). O comportamento NÃO foi alterado; não foi demonstrado cenário comercial alcançável que converta a divergência em bypass dos caminhos corrigidos.
- **P2:** registrada como **BL-32** em `docs/architecture/EMBEDDED-BACKLOG.md` (consulta específica à entrada pendente e recuperação operacional de sessões sem turno), para avaliação na Etapa 07. Não implementada.

### 20.3 Histórico dos commits da Etapa 05
- `2f76cf9` — interface de configuração dos provedores de IA (intermediário, preservado).
- Commit de encerramento (este): controle geral de ativação/desativação da IA (migration `20261127224121_AiEnabledSince`, corte `ai_enabled_since`), correções P1-01, P1-02 e P2-01, correção P3 e registro BL-32.

### 20.4 Migration
`20261127224121_AiEnabledSince` (AiGateway, aditiva: `ai_enabled_since`). Nenhuma migration adicional; `Down` não executado.

### 20.5 Resultados dos testes, por versão (sem misturar)
**Execução ampla ANTERIOR à última correção (P1-01 remanescente):** 2.268 testes de integração aprovados, 15 ignorados, 0 falhas; 553 testes de frontend aprovados; build de produção concluído.

**Regressões APÓS a última correção (execução do implementador):** integração direcionada 301; Agents 908; Channels 159; AiGateway 197; Conversations 532; Workflows 60; Arquitetura 92. **Total 2.249 aprovados, nenhuma falha reportada.** A faixa ampla NÃO foi repetida depois da última correção.

**Revisão independente:** o Codex fez inspeção estática; não executou as suítes de forma independente.

**Os 15 testes ignorados NÃO são aprovados:** 12 dependem de PostgreSQL/pgvector real e 3 são de qualidade semântica com Ollama real.

### 20.6 Validação funcional do encerramento (28/11/2026, `demo-provedores`, simuladores locais)
**Executada pelo implementador** (sem API comercial, sem credencial real), pelas mesmas rotas que a interface usa (API em 5155): login do administrador (200); `GET /ai/settings` (IA ativa desde 28/11 01:16 UTC, padrão `anthropic/claude-haiku-5-5`, provedores OpenAI, Anthropic e Ollama com seus modelos); mensagem sintética por `Send-MensagemWhatsApp.ps1` (webhook 200) respondida pelo simulador da Anthropic (sessão `AiAutonomous`, `answeredThroughSeq = lastInboundSeq`, resposta `Outbound/Ai` no histórico); fila do atendimento humano acessível à atendente `ana` (`/contact-center/items`); restrição administrativa: `GET /ai/settings` e `PUT /ai/settings/enabled` respondem 403 para `ana`. A interface React (5173) responde 200, mas **esta rodada não percorreu as telas no navegador**.
**Validação pessoal do proprietário:** nenhuma foi confirmada ao implementador; nada é atribuído a ele.

### 20.7 Limitações remanescentes e pendências preservadas
Entrada pendente fora das 100 mensagens recentes não gera turno (BL-32); diagnósticos em memória; limitador de abuso por processo; operações externas já admitidas (uma desativação exatamente entre a leitura e a chamada ao adaptador não cancela a operação, 19.2); atividades administrativas de conhecimento e indexação; gestão financeira (Etapa 12); validação real de OpenAI, Anthropic e Ollama (Etapa 13); pendências de segurança, infraestrutura e jurídicas já registradas (2FA da plataforma, BL-28, e demais).
