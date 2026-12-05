# ia.bimeta — Regras de negócio

> **Criado em:** 30/11/2026. Consolida as regras empresariais das etapas concluídas e da etapa vigente, **com a situação de aprovação de cada grupo**. Não substitui os ADRs (texto técnico normativo) nem o código; aponta para eles.
> **Regra de leitura:** comportamento implementado **não** é evidência de aprovação. Cada regra traz a **evidência** (ADR aceito, prompt de decisão do responsável, ou código apenas).
> Situações: **A** Aprovada · **IC** Implementada, aprovação a confirmar · **PR** Parcialmente recuperada · **P** Proposta futura · **R** Restrição provisória · **PD** Pendência.
> **Decisões da Etapa 06 registradas aqui: DE-E06-001 a DE-E06-023** (013 a 017: ratificações de 30/11/2026; 018 a 021: BL-46, 01/12/2026; **022 e 023: bloqueio da prioridade e do vínculo manual de cliente em contexto inativo, aprovadas em 01/12/2026**). As correções da quarta auditoria independente (R4-01 a R4-09, 01/12/2026) **não criaram decisão empresarial nova**: aplicaram as decisões existentes (ver §5.3); a única questão que ficou aberta nelas (`priority` e `customer-link`) foi decidida nas DE-E06-022 e 023.
> Identificadores e datas: [HISTORICO-DECISOES.md](HISTORICO-DECISOES.md). Estratégia comercial: [ESTRATEGIA-EMPRESARIAL.md](ESTRATEGIA-EMPRESARIAL.md).

## 1. Regras gerais (isolamento, segurança e IA)

| Regra | Sit. | Evidência |
|---|---|---|
| Toda consulta, evento, arquivo e ação respeita o `TenantId` e o escopo organizacional; isolamento absoluto entre tenants | A | `CLAUDE.md`; ARCHITECTURE.md §2; DE-E06-007 |
| Tenant e permissões efetivas vêm só do `RequestContext` criado pelo host, nunca de parâmetro, evento sem envelope confiável ou saída de IA | A | `CLAUDE.md`; BOUNDARIES.md; ADR 0005 |
| A IA é contratada pelo próprio tenant (BYOK); sem credencial nem fornecedor único no código | A | ARCHITECTURE.md §5; ADR 0017; DE-GERAL-001 |
| O LLM interpreta e sugere; **não executa operações** sem o Capability Execution Engine e validações; dados transacionais vêm do sistema de origem; não se inventam exames, preços, horários ou coberturas | A | `CLAUDE.md`; ADR 0035, 0036 |
| A filtragem dos dados enviados ao modelo ocorre **antes** do envio, não por instrução no prompt | A | DE-E06-007 |
| Operação externa com efeito colateral exige idempotência comprovada ou reconciliação; resultado ambíguo não é reenviado automaticamente | A | `CLAUDE.md`; ADR 0006, 0011 |
| Resposta de IA defasada é sempre rejeitada no MVP (sem configuração por tenant) | A | ADR 0007; CONVERSATION-LIFECYCLE.md |
| Estado e contexto da conversa pertencem ao ia.bimeta, não ao provedor; o Conversations é a autoridade do estado e do modo IA/humano | A | `CLAUDE.md`; ADR 0005, 0007 |
| Correções humanas geram **sugestões para revisão**, nunca atualização automática de orientações clínicas | A | `CLAUDE.md` (Knowledge Engine) |
| Consentimento, opt-out e proteção contra respostas automáticas indevidas permanecem e não são enfraquecidos | A | ADR 0040, 0041; DE-E06-007 |

## 2. Identidade, usuários e licenciamento (Etapa 01, ADR 0042)

| Regra | Sit. | Evidência |
|---|---|---|
| Usuário com status `Active`, `Inactive`, `Pending` ou `Cancelled`; só `Active` acessa, conferido a cada requisição; desativar derruba a sessão | A | ADR 0042 §1 (Aceito 25/11/2026) |
| **Uma vaga por pessoa por tenant**, independentemente de organizações; ocupam vaga o `Active` e o `Pending` com primeiro acesso vivo | A | ADR 0042 §2 |
| **Limite de usuários e habilitação do cadastro** são definidos **só pela plataforma BImeta**; o tenant apenas consulta | A | ADR 0042 §3 |
| Permissões híbridas: perfil padrão + concessões individuais − restrições individuais; perfis Administrador, Supervisor (Manager), Atendente e Usuário | A | ADR 0042 §5 |
| Ninguém concede o que não tem, nem fora da própria abrangência; **proibida a autopromoção**; mudar permissões padrão de perfil é mudança de segurança e exige ADR | A | ADR 0042 §6, §9 |
| Proteção do **último administrador** utilizável | A | ADR 0042 §7 |
| Primeiro acesso por token de uso único (até 24 h, nunca em log) | A | ADR 0042 §8 |
| Tenant sem linha de política = empresa anterior à Etapa 01 (ilimitada e habilitada) | IC | ADR 0042 (compatibilidade); aprovação expressa do valor padrão não localizada |
| **Licenciamento progressivo cumulativo por faixas de usuários** (DE-E07-014) | PD | Mencionado pelo responsável em 30/11/2026; **conteúdo não localizado**; a regra implementada é um **limite único**, que não equivale a essa decisão |

## 3. Administração da plataforma (Etapa 02, ADR 0043)

| Regra | Sit. | Evidência |
|---|---|---|
| A BImeta administra empresas (cadastro, limite, habilitação, suspensão) num **ambiente separado** (tenant técnico `bimeta-platform`), sem sistema de autenticação paralelo | A | ADR 0043 §1–2 (Aceito 27/11/2026) |
| Suspensão exige motivo (5 a 500), confirmação e fica registrada; a suspensão bloqueia sessões, envios, IA e fluxos, e a reativação não reprocessa o período suspenso | A | ADR 0043 §5 |
| O tenant não cria nem altera as próprias vagas; operadores da plataforma não ocupam vagas comerciais | A | ADR 0042 §3; ADR 0043 §1 |
| 2FA (TOTP) dos operadores da plataforma antes da exposição pública | R | BL-28 (P1 antes da exposição pública) |

## 4. Provedores de IA (Etapas 03 a 05)

| Regra | Sit. | Evidência |
|---|---|---|
| Provedores OpenAI, Anthropic e Ollama; o tenant configura credenciais, provedor e modelo padrão e testa a conectividade | A | ADR 0017; `docs/operations/ETAPA-05-PROVEDORES-IA.md` |
| IA desativada pelo tenant: mensagens continuam recebidas e preservadas, o atendimento humano usa os mecanismos existentes, nenhuma nova geração ocorre e a reativação não reprocessa o período | IC | ETAPA-05 §17 a 19; prompt de encerramento da Etapa 05; aprovação do encerramento pelo responsável |
| Vários agentes e provedor/modelo por agente | P | Etapa 09 (roadmap) |

## 5. Estrutura empresarial (Etapa 06, ADR 0044) — decisões DE-E06-001 a 017

Origem: as **12 decisões aprovadas pelo proprietário** no prompt de implementação da Etapa 06 (28/11/2026), resumidas no ADR 0044 §2; as decisões técnicas do ADR 0044 §3 foram ratificadas em 29/11/2026. **A Etapa 06 não está homologada nem encerrada** ([STATUS-PROJETO.md](STATUS-PROJETO.md)).

| Id | Regra empresarial | Sit. |
|---|---|---|
| DE-E06-001 | Hierarquia **tenant → organização → unidade (opcional) → setor (opcional)**; setor pode pertencer direto à organização; sem níveis artificiais; múltiplas organizações, unidades e setores; a exigência de organização não impede o provisionamento inicial nem o primeiro acesso | A |
| DE-E06-002 | **Cadastro pelo próprio tenant** (a BImeta não administra a rotina); campos funcionais definidos; fuso herdado da organização quando a unidade não informa; **sem exclusão física**; sem limite contratual de organizações, unidades e setores; alterações auditadas | A |
| DE-E06-003 | **CNPJ é dado cadastral**, não chave nem isolamento: opcional, validado quando informado (numérico e alfanumérico, identificação estrangeira), duplicidade só **aviso**; tipos de unidade (Matriz, Filial, Loja, Escritório, Centro de distribuição, Fábrica, Outros), opcionais; licenciamento permanece no tenant | A |
| DE-E06-004 | **Setores exclusivos, centralizados ou compartilhados** entre unidades e entre organizações **do mesmo tenant** (nunca entre tenants); organização responsável obrigatória; participar de setor compartilhado **não concede** acesso às organizações atendidas; a abrangência do setor é **interseccionada** com as autorizações efetivas do usuário; novas estruturas só entram se expressamente configurado; alterações de abrangência auditadas | A |
| DE-E06-005 | **Vínculos de usuário** com organizações, unidades e setores (múltiplos); perfis distintos por organização; **uma licença por usuário**; remover vínculo não exclui o usuário nem o histórico; desativar o usuário bloqueia todos os contextos; sem cadastro paralelo de pessoas | A |
| DE-E06-006 | **Permissões híbridas** com abrangência **descendente**, sem herança ascendente; permissão de uma organização não vale em outra; restrição explícita prevalece sobre concessão; permissões exclusivas do tenant não são concedidas por abrangência inferior; sem autopromoção; **revogação vale inclusive em sessões existentes**; validação no backend; Embedded e CustomerOnly preservados | A |
| DE-E06-007 | **Isolamento** absoluto entre tenants e **por organização** dentro do tenant (clientes, contatos, conversas, mensagens, históricos, dados privados de integrações); mesmo telefone, e-mail ou identificador fiscal **não** dá acesso entre organizações; arquitetura preparada (não implementada por completo) para compartilhar filas, canais, agentes, FAQ, documentos/RAG, fluxos e integrações; visão consolidada só com registros autorizados; filtragem para IA antes do modelo | A |
| DE-E06-008 | **Ativação/desativação**: situação **cadastral ≠ operacional**; organização, unidade ou setor inativo bloqueia suas operações e dependentes **sem alterar** a situação cadastral dos subordinados; sem novas respostas automáticas, envios, distribuições, consultas externas ou gerações de IA no contexto bloqueado; mensagens recebidas são preservadas; reativação restaura o que estava ativo e **não reprocessa** mensagens, fluxos ou envios antigos; exige **permissão específica, confirmação e motivo**; auditoria completa; **não** desativa usuários nem libera licenças; protege a última organização ativa; operações externas já admitidas podem terminar | A |
| DE-E06-009 | **Mapeamentos de identificadores externos** por conexão (texto, preservando zeros à esquerda; numéricos, alfanuméricos, UUID, compostos); sem ambiguidade na mesma conexão e contexto, códigos iguais permitidos em conexões diferentes; valida a relação organização/unidade/setor; bloqueia acesso a estruturas inativas e novas operações em conexões desativadas; alterações auditadas; **não concede permissões** nem cria estrutura em acesso Embedded; administração manual pelo tenant; modelo preparado para importação em lote e provisionamento por API | A |
| DE-E06-010 | **Interface** administrativa (organizações, unidades, setores, abrangência, vínculos de usuário, mapeamentos) e **seletor de contexto** (específico, compartilhado, visão consolidada); só aparece quando necessário; último contexto válido restaurado, independente por aba, sem contextos desativados ou revogados; é **preferência de interface** (a segurança é do backend); respostas atrasadas não exibem dados do contexto anterior; trocar de contexto não transfere atendimentos; Embedded restrito ao contexto autenticado | A |
| DE-E06-011 | **Estrutura empresarial independente da estrutura de atendimento**: sem exigir fila por setor, canal por unidade nem agente por organização; relacionamentos configuráveis preparados; a organização responsável pelo atendimento é preservada; canal compartilhado sem organização identificável não consulta dados privados | A |
| DE-E06-012 | **Estratégia Embedded e comercial** (ver [ESTRATEGIA-EMPRESARIAL.md](ESTRATEGIA-EMPRESARIAL.md) §5 e §6): SaaS com Standalone e Embedded; portal Developers; BImeta ERP primeiro integrador; meta de um dia não comprovada; CSP/`frame-ancestors` antes da exposição externa | A |
| DE-E06-013 | **Ratificação 01 (30/11/2026): continuidade dos setores compartilhados.** Revisa DE-E06-008 e complementa DE-E06-004: a inativação da organização **responsável** pelo cadastro de um setor compartilhado **não** impede o funcionamento para outras organizações ativas e autorizadas do mesmo tenant, se o setor está cadastralmente ativo, a organização e a unidade **atendidas** estão operacionalmente ativas, a abrangência permite, e o usuário tem permissões e vínculos. Operações e dados privados da organização inativada continuam bloqueados; nada concede permissão; nada cruza o tenant; **propriedade administrativa do setor ≠ contexto operacional do atendimento**; a inativação não transfere a propriedade nem altera cadastro ou abrangência | A (implementada; reauditoria pendente) |
| DE-E06-014 | **Ratificação 02: última organização ativa.** Não se inativa a última organização ativa do tenant, haja ou não operação constituída. O provisionamento inicial pode ocorrer sem organizações; depois de existir uma ativa, só se a inativa havendo outra ativa. A suspensão do tenant é exclusiva da plataforma BImeta | A (verificada) |
| DE-E06-015 | **Ratificação 03: ausência de vínculos e remoção de vínculos.** Sem vínculo específico = abrangência integral **da organização já autorizada**; vínculos só restringem, não concedem. Remover o **último vínculo restritivo** (o que amplia o acesso) exige autoridade compatível (organização inteira) e auditoria; ninguém amplia acima da própria autoridade; sem autopromoção; avaliação no backend | A (verificada; auditoria distinta acrescentada) |
| DE-E06-016 | **Ratificação 04: `AllTenant` dinâmico.** Organizações cadastradas depois entram automaticamente, respeitado o estado operacional, **sem ampliar permissões de usuário**; só `StructureManage` no nível do tenant configura (e retira) a abrangência global; nada cruza tenants; alterações auditadas; interface: **"Todas as organizações do tenant"** | A (verificada; lacuna corrigida) |
| DE-E06-017 | **Ratificação 05: administração descentralizada de usuários.** Administradores locais cadastram usuários na própria abrangência, com permissão específica, delegando só o que podem, vinculando só dentro da própria autoridade, em **uma única operação transacional** (sem janela com a organização inteira), preservando licenciamento centralizado (limites comerciais não se alteram localmente), auditoria, sem autopromoção e preservando concorrência, vagas e último administrador | A (**programada para a Etapa 07; NÃO implementada**; BL-38 aberto) |
| DE-E06-018 | **BL-46 (1): administração de setor compartilhado com a organização responsável inativa** (aprovada em 01/12/2026). O setor continua administrativamente vinculado à responsável (sem transferência automática de propriedade); **somente quem tem `StructureManage` no nível do tenant** altera seu cadastro, sua abrangência e o inativa; administradores das organizações atendidas não ganham autoridade por usarem o setor; tudo é auditado; a autorização administrativa **não reabre operação** nem dá acesso a dados privados da organização inativa; o setor segue operando para as demais organizações ativas e autorizadas (DE-E06-013). Reativar o próprio setor com a responsável inativa: decidido na **DE-E06-021** (abaixo) | A (implementada em 01/12/2026; reauditoria pendente) |
| DE-E06-019 | **BL-46 (2): operações pendentes na inativação de uma organização** (aprovada em 01/12/2026). Atendimentos pendentes preservados (sem encerramento nem transferência automáticos; propriedade, histórico e vínculos preservados); novas operações humanas e automáticas no contexto inativado bloqueadas; mensagens recebidas preservadas e **não** processadas automaticamente; respostas de IA, envios ainda não admitidos, workflows pendentes e consultas/operações externas não admitidas bloqueados, sem reenvio automático posterior; operações externas já admitidas podem concluir; demais organizações operam normalmente; a reativação **não reprocessa** nada automaticamente; retomada por ação humana autorizada com os mecanismos existentes | A (**verificada sem alteração de comportamento**, com ressalvas registradas na ETAPA-06 §10; reauditoria pendente; a lacuna "resposta humana registrada com a estrutura inativa" foi **corrigida pela DE-E06-020**) |
| DE-E06-020 | **Bloqueio de respostas humanas em contexto inativo** (aprovada em 01/12/2026; esclarece a DE-E06-019). Quando o contexto operacional do atendimento (organização, unidade ou setor, ou ausência de abrangência) está inativo: **não se registra** nova resposta oficial do atendente **nem** se cria nova solicitação de envio (inclusive reenvio); a recusa vale no backend, inclusive em chamada direta à API, com mensagem explicativa ao usuário; o histórico anterior e as mensagens do cliente ficam preservados e consultáveis (respeitadas as autorizações); depois da reativação a **retomada é manual**, pelos mecanismos existentes, sem reprocessamento automático; vale nas modalidades Standalone e Embedded, conforme as permissões efetivas de cada uma. **Não** há rascunho, anotação interna nem recuperação operacional adicionais | A (implementada em 01/12/2026; reauditoria pendente) |
| DE-E06-021 | **Reativação de setor compartilhado com a organização responsável inativa** (aprovada em 01/12/2026; decide a pendência remanescente do BL-46). O administrador com `StructureManage` **no nível do tenant** pode reativar o setor mesmo com a responsável inativa, com **confirmação, justificativa e auditoria**; a responsável **permanece inativa e bloqueada**, a propriedade administrativa não muda, **só** organizações ativas, abrangidas e autorizadas operam, nenhuma operação antiga é reprocessada, os cortes temporais (`OperationalSince`) são respeitados e administradores locais não executam a operação enquanto a responsável estiver inativa | A (**comportamento já existente, provado por teste em 01/12/2026; nenhuma alteração de código foi necessária**; reauditoria pendente) |
| DE-E06-022 | **Bloqueio da alteração manual de prioridade em contexto inativo** (aprovada em 01/12/2026; complementa a DE-E06-019). Com o contexto operacional do atendimento (organização, unidade, setor ou abrangência) inativo ou fora da abrangência: a **alteração manual da prioridade é bloqueada** no backend (inclusive em chamada direta à API, Standalone e Embedded conforme as permissões efetivas), a **prioridade existente e o histórico são preservados**, a **consulta** continua permitida a quem é autorizado, e depois da reativação ou da restauração da abrangência a alteração manual autorizada volta a valer, **sem executar automaticamente** pedido anteriormente recusado | A (implementada em 01/12/2026; reauditoria pendente) |
| DE-E06-023 | **Bloqueio da vinculação manual ordinária de clientes em contexto inativo** (aprovada em 01/12/2026). Com o contexto inativo ou fora da abrangência: **criação, alteração e remoção manuais ordinárias** do vínculo do cliente com o atendimento são bloqueadas no backend (Standalone e Embedded); vínculos existentes e histórico são preservados; consultas continuam mediante autorização; nada amplia acesso; depois da reativação a retomada é manual, sem reprocessar solicitações recusadas. **Exceções de segurança preservadas:** revogação de acesso, consentimento e opt-out, proteção de dados pessoais, invalidação de autorizações e o processamento legítimo de mensagens recebidas; a **chamada assinada do servidor do sistema externo** (contrato de integração) **não** é vinculação manual ordinária e não foi alterada. **Não** cria funcionalidade de exclusão, anonimização, tratamento jurídico ou administração de consentimentos | A (implementada em 01/12/2026; reauditoria pendente) |


### 5.1. Decisões técnicas da Etapa 06 ratificadas em 29/11/2026 (ADR 0044 §3)

Setor direto na organização **só no Tenancy** nesta etapa (Conversations, ContactCenter e Channels continuam exigindo unidade e recusam esse setor até a Etapa 07); **setor compartilhado por tabela de abrangência**; **vínculo de unidade ou setor restringe** o acesso dentro da organização (não concede permissão). Situação: **A**, com evidência na escolha registrada pelo responsável nas perguntas da implementação e no ADR 0044 §3.

### 5.2. Ratificações de 30/11/2026 (resolve a pendência RN-P5)

As cinco regras que estavam como "implementadas, aprovação a confirmar" foram discutidas individualmente e **aprovadas expressamente pelo proprietário em 30/11/2026**; estão registradas acima como **DE-E06-013 a 017** (complementam, não substituem, as DE-E06-001 a 012). **Aprovação empresarial não é conclusão técnica:** a Etapa 06 continua aberta, em reauditoria e homologação.

| Ratificação | Id | Situação empresarial | Situação técnica (verificada pelo implementador; reauditoria pendente) |
|---|---|---|---|
| 01 Setores compartilhados | DE-E06-013 | Aprovada | Implementada no gate; regra antiga ("bloqueado para todos") **superada** |
| 02 Última organização ativa | DE-E06-014 | Aprovada | Verificada sem alteração de comportamento; BL-36 resolvido na parte empresarial |
| 03 Ausência e remoção de vínculos | DE-E06-015 | Aprovada | Verificada; auditoria `remove-last` acrescentada |
| 04 Abrangência `AllTenant` | DE-E06-016 | Aprovada | Verificada; lacuna corrigida (retirar a abrangência global exige o nível do tenant) |
| 05 Administração descentralizada | DE-E06-017 | Aprovada para a Etapa 07 | **Não implementada**; restrição preventiva do BL-38 mantida |

**BL-46 decidido em 01/12/2026:** administração de setor compartilhado com a responsável inativa (DE-E06-018) e operações pendentes (DE-E06-019), acima. A pendência da reativação do próprio setor foi **decidida na DE-E06-021** e o bloqueio de respostas humanas, na **DE-E06-020** (ADR 0044 §14). **Aprovação empresarial, implementação, auditoria independente e homologação são etapas distintas:** nada disso encerra a Etapa 06 nem declara o BL-46 resolvido (ver [EMBEDDED-BACKLOG.md](architecture/EMBEDDED-BACKLOG.md)).

### 5.3. Quarta auditoria independente (01/12/2026): aplicação das regras existentes

A quarta auditoria do Codex (REPROVADA; R4-01 a R4-09) **não criou regra empresarial nova**. Esclarece como as regras existentes se aplicam: (a) **propriedade administrativa e abrangência operacional são conceitos independentes** (a organização responsável não opera um setor fora da abrangência configurada; DE-E06-013, DE-E06-004); (b) **nenhuma operação humana nova** de atendimento (assumir, atribuir, liberar, devolver à IA, transferir, encerrar, responder) é efetivada em contexto inativo ou fora da abrangência, e a intenção anterior à reativação ou à restauração da abrangência **não** é efetivada automaticamente (DE-E06-008, 019, 020); (c) com a responsável inativa, alterar a abrangência exige o nível do tenant se o estado anterior ou o resultante é compartilhado (DE-E06-018). Situação: **corrigido pelo implementador; reauditoria independente pendente** (ETAPA-06 §11; ADR 0044 §15). A decisão que ficou a confirmar (`priority` e `customer-link` sem o bloqueio estrutural) foi **tomada em 01/12/2026: DE-E06-022 e DE-E06-023** (acima; ETAPA-06 §12).

**Restrição provisória que permanece:** administrador **restrito por vínculo não admite nem cria usuário** na organização onde é restrito (BL-38), até a Etapa 07.

## 6. Atendimento humano e canais (já existentes; escopo das Etapas 07 e 08)

Regras vigentes no código e nos ADRs 0006 a 0032 (fila, atribuição, transferência IA↔humano, modelos de mensagem, mídia, janela de 24 h do WhatsApp). **A aprovação empresarial das regras de filas, atendentes e supervisão da Etapa 07 não foi recuperada** (seção 10). O que for implementado antes dessa recuperação conta como **IC**.

## 7. Agentes, workflows, conhecimento e integrações

Regras técnicas nos ADRs 0017, 0029 a 0038 (FAQ direto antes da IA, lacunas do FAQ, Knowledge híbrido, motor de integração com governança e proteção contra SSRF, Chatbot Visual). Aprovação: ADRs **Aceitos**, exceto o **0034 (Proposto)**, cujo desfecho precisa ser confirmado. Etapas 09 a 11 (múltiplos agentes, RAG documental, consultas autenticadas) são **P** (propostas do roadmap). Regra de segurança aprovada: documentos e respostas de APIs externas são conteúdo **não confiável** (prompt injection).

## 8. Gestão financeira e consumo de IA

**PD.** Nenhuma regra empresarial aprovada foi localizada. Planejada na Etapa 12.

## 9. Restrições provisórias vigentes

BL-28 (2FA dos operadores da plataforma); BL-38 (administrador restrito não admite usuário); setor sem unidade só no Tenancy; painel `/plataforma` só em ambiente local ou rede administrativa protegida; CSP/`frame-ancestors` e exposição Embedded externa pendentes; nenhuma produção autorizada.

## 10. Pendências de recuperação ou ratificação

| Id | Assunto | Situação |
|---|---|---|
| RN-P1 | 14 decisões empresariais da Etapa 07 | **Não recuperadas** (ver [HISTORICO-DECISOES.md](HISTORICO-DECISOES.md) §4) |
| RN-P2 | Licenciamento progressivo por faixas (DE-E07-014) | Parcialmente recuperada (só a existência e o tema) |
| RN-P3 | Regras da Etapa 12 (consumo, custo, financeiro) | Não recuperadas |
| RN-P4 | Regras das Etapas 08 a 11 | Só escopo do roadmap; sem decisões empresariais registradas |
| RN-P5 | Ratificação dos itens da seção 5.2 | **Resolvida em 30/11/2026** (aprovação empresarial das cinco ratificações, DE-E06-013 a 017). A conclusão técnica continua dependendo de reauditoria e homologação |
| RN-P6 | Desfecho dos ADRs 0013, 0015 e 0034 (Propostos) | Pendente |
| RN-P7 | Aprovação formal das decisões da Etapa 06 com data (o prompt de 28/11 é a evidência localizada) | Pendente de confirmação do responsável |


**Revisão de 03/12/2026 (H06-RN-01):** a DE-E06-003 passa a recusar a duplicidade de CNPJ no tenant, exceto organização e a própria unidade matriz (ADR 0044 §22). **H06-FUN-01:** o supervisor (perfil Manager) lê o conteúdo dos atendimentos da abrangência, sem operar; participação em fila restringe às filas dele.

### 5.4. Consolidação final da Etapa 06 e novas diretrizes (05/12/2026)

**Nenhuma regra empresarial aprovada foi alterada.** A tabela consolidada das decisões vigentes (estrutura e setores compartilhados; vínculos, permissões e abrangências; bloqueios operacionais; autorização dos supervisores; CNPJ e suas exceções; confirmações sensíveis; atomicidade da auditoria; motivos predefinidos) está em `docs/operations/ETAPA-06-ESTRUTURA-EMPRESARIAL.md` §22.2, com a fonte normativa de cada uma. **Decisões revisadas, com o histórico preservado:** DE-E06-003 (duplicidade de CNPJ: de "só aviso" para recusa, 03/12/2026, H06-RN-01) e o motivo das confirmações sensíveis de usuário (de texto livre em aberto para código predefinido, 05/12/2026, alternativa B).

**Novas diretrizes aprovadas em 05/12/2026 (não implementadas):** configuração inicial simplificada com personalização progressiva ([ESTRATEGIA-EMPRESARIAL.md](ESTRATEGIA-EMPRESARIAL.md) §13; detalhada na Etapa 07) e pragmatismo/proporcionalidade como diretriz de método ([METODOLOGIA.md](METODOLOGIA.md) §10).
