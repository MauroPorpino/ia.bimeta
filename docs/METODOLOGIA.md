# ia.bimeta — Metodologia, responsabilidades e governança

> **Origem:** decisão de governança DG-001 a DG-004, aprovada expressamente pelo responsável em 30/11/2026 (DG-005 também, registrada em 01/12/2026) ([HISTORICO-DECISOES.md](HISTORICO-DECISOES.md)). Prevalece sobre práticas anteriores que a contradigam. Regras técnicas do implementador: [../CLAUDE.md](../CLAUDE.md), que aponta para este arquivo e não o duplica.

## 1. Responsabilidades

| Papel | Quem | Responsabilidades |
|---|---|---|
| **Responsável pelo projeto** | Proprietário do produto | Define a estratégia empresarial e comercial; aprova as regras de negócio; decide alternativas estratégicas e arquiteturais relevantes; **autoriza o início e o encerramento das etapas**; realiza ou aprova a homologação; **autoriza commits definitivos e a publicação em produção**. |
| **ChatGPT** | Coordenador estratégico, analista de negócios e orientador técnico | Planejamento; discussão das decisões empresariais; avaliação de alternativas; organização do roadmap; elaboração de prompts; análise crítica dos relatórios; coordenação das auditorias; preservação da continuidade. |
| **Claude Code** | Implementador principal | Inspeção do código; propostas técnicas; implementação **autorizada**; testes; correções; preparação dos ambientes de demonstração; documentação técnica; relatórios detalhados. |
| **Codex** | Auditor técnico independente | Verifica segurança, isolamento multi-tenant, autorização, concorrência, integridade transacional, idempotência, arquitetura, desempenho, regressões, testes e conformidade empresarial. Auditorias **preferencialmente estáticas e somente leitura**, salvo autorização expressa. **A independência entre implementação e auditoria é preservada**: quem implementou não é o auditor independente. |

## 2. Antes de iniciar cada etapa

1. Consultar o [roadmap](architecture/ROADMAP-ETAPAS.md), o [backlog](architecture/EMBEDDED-BACKLOG.md) e a documentação vigente.
2. Identificar as decisões empresariais necessárias.
3. Discutir **cada decisão individualmente** com o responsável, por intermédio do ChatGPT.
4. Apresentar alternativas, vantagens, desvantagens e recomendações.
5. **Aguardar aprovação expressa.**
6. Registrar as decisões aprovadas na documentação oficial ([HISTORICO-DECISOES.md](HISTORICO-DECISOES.md), [REGRAS-DE-NEGOCIO.md](REGRAS-DE-NEGOCIO.md)).
7. Elaborar e executar o prompt consolidado de implementação.

**Não se implementa funcionalidade cuja definição empresarial relevante esteja pendente.**

## 3. Depois da implementação

1. O Claude Code apresenta o relatório detalhado.
2. O ChatGPT analisa criticamente.
3. O Codex realiza a auditoria independente.
4. O ChatGPT analisa os achados.
5. O Claude Code executa as correções autorizadas.
6. O Codex faz a reauditoria, proporcional aos riscos.
7. Prepara-se a homologação funcional.
8. Aguarda-se a aprovação do responsável.
9. Atualiza-se a documentação.
10. **O commit definitivo só ocorre mediante autorização expressa.**
11. Confirma-se o status final e prepara-se a continuidade.

**A etapa seguinte nunca é iniciada automaticamente.**

## 4. Auditoria

Severidade: **P0** crítico; **P1** grave; **P2** moderado; **P3** menor. P0 e P1 **impedem o encerramento** enquanto não forem corrigidos ou tecnicamente descaracterizados com evidências. P2 e P3 podem ficar no backlog quando não comprometem garantias essenciais.

Cada achado traz, quando aplicável: evidência, localização no código, cenário concreto, impacto, correção proporcional e teste recomendado. A severidade **não é reclassificada unilateralmente**. Distingue-se **teste executado diretamente** de **resultado reportado por terceiros**, e **não se declara ausência absoluta de riscos** com base apenas em testes aprovados ou inspeções parciais.

## 5. Homologação

A homologação funcional é feita ou aprovada pelo responsável, em ambiente de demonstração com dados e credenciais **exclusivamente sintéticos**, seguindo um roteiro em `docs/operations/`. Encerramento **técnico** não autoriza produção. Nenhuma homologação é presumida.

## 6. Restrições operacionais permanentes

- **Sem commit, push, merge, rebase, reset destrutivo ou alteração de `main` e tags sem autorização expressa.**
- Sem migrations destrutivas nem `Down` sem autorização; **backup antes de migrations** no ambiente local.
- Sem chamadas pagas a provedores reais, sem mensagens reais pelo WhatsApp, sem publicação externa e sem alteração de produção sem autorização.
- Sem instalar Docker, WSL, bancos, SDKs ou extensões sem verificar a necessidade e pedir autorização.
- Credenciais **exclusivamente sintéticas**; nenhum segredo em documento, log ou commit.
- Preservar os ambientes de demonstração existentes e o trabalho de outros agentes.
- Divergência entre o pedido e a arquitetura é **explicada antes de codificar**; na dúvida, preserva-se a incerteza no documento.

## 7. Registro das decisões

Cada decisão empresarial é registrada com: identificador único, etapa, data de aprovação, descrição completa, regras decorrentes, restrições, exceções, dependências, status e **evidência ou referência de aprovação**. Padrão de identificadores (preservam-se os existentes; não se renumera):

| Padrão | Uso |
|---|---|
| `DE-E06-001` | Decisão empresarial da Etapa 06 (idem `DE-E07-014` na Etapa 07) |
| `DE-GERAL-001` | Decisão empresarial geral |
| `DG-001` | Decisão de governança (até DG-005) |
| `ADR-0044` | Decisão arquitetural |
| `BL-040` | Item de backlog |

Situação de uma decisão: **Aprovada**, **Pendente de ratificação**, **Parcialmente recuperada**, **Não recuperada**, **Em discussão** ou **Substituída**. **O comportamento implementado no código não é, por si só, evidência de aprovação empresarial.** Nenhuma decisão aprovada muda sem autorização expressa do responsável.

## 8. Continuidade

- O [STATUS-PROJETO.md](STATUS-PROJETO.md) é a **referência operacional** e é atualizado ao final de cada etapa.
- Antes de substituir uma conversa extensa ou abrir uma nova de coordenação, disponibiliza-se o contexto atualizado: decisões, funcionalidades, auditorias, pendências e o próximo passo autorizado.
- A documentação versionada **prevalece** como mecanismo de continuidade, sem ignorar aprovações expressas posteriores ainda não incorporadas.
- **Projeto do ChatGPT:** os dez documentos oficiais ficam disponíveis (lista em [PROJETO-MESTRE.md](PROJETO-MESTRE.md) §6); os complementares (ADRs, relatórios, auditorias, roteiros) acompanham a etapa vigente e saem do Projeto quando ela encerra, permanecendo no Git. **Não se presume sincronização automática**: o responsável carrega os arquivos. Nenhum arquivo enviado ao Projeto pode conter credenciais, tokens ou dados sensíveis (ver a nota de segurança em [STATUS-PROJETO.md](STATUS-PROJETO.md) §10).

### 8.1. Esforço de raciocínio do ChatGPT na coordenação (DG-005, aprovada em 30/11/2026)

Padrão: **GPT-6.2 com esforço Médio** (gerenciamento cotidiano, planejamento, discussões empresariais, organização do projeto). **Instantâneo**: confirmações, orientações e tarefas simples. **Alto**: arquitetura, segurança, concorrência, análise de relatórios, auditorias e prompts complexos. O ChatGPT **recomenda previamente** subir o esforço quando houver benefício relevante e **voltar** a um menor quando a tarefa permitir, equilibrando qualidade e consumo da franquia. **A mudança é feita pelo responsável na interface**; não se presume que o ChatGPT a altere. É regra de metodologia de coordenação: **não gera funcionalidade no produto**.

**Complemento aprovado em 01/12/2026 (obrigatório, permanente).** O ChatGPT deve: (1) avaliar previamente a complexidade da atividade; (2) identificar o esforço adequado (Instantâneo, Médio ou Alto); (3) quando recomendar uma alteração em relação ao último esforço **confirmado**, informar a recomendação **antes** de executar a atividade; (4) aguardar a **confirmação expressa do proprietário** de que alterou a configuração na interface; (5) só então iniciar a atividade; (6) aplicar o mesmo procedimento para **aumentar** e para **reduzir**; (7) prosseguir normalmente, sem confirmações repetitivas, quando o esforço já confirmado continuar adequado. Padrão: **Médio** para planejamento, discussões empresariais e coordenação cotidiana; **Alto** para arquitetura, segurança, concorrência, auditorias, análise crítica de relatórios e prompts complexos; **Instantâneo** para confirmações e atividades simples. O proprietário altera a configuração; o ChatGPT **não presume** que a altera nem que a verifica. Pertence **exclusivamente** à metodologia de coordenação: nenhuma funcionalidade do produto ia.bimeta se relaciona ao esforço de raciocínio do ChatGPT.

## 9. Princípios técnicos que orientam a revisão

Arquitetura modular; isolamento absoluto entre tenants; autorização efetiva no backend; menor privilégio; separação entre identidade, permissões e abrangência; integridade transacional; concorrência segura; idempotência; auditoria; preservação de históricos; compatibilidade com múltiplas instâncias; testes automatizados e verificações com PostgreSQL real quando pertinentes. Evitar complexidade desnecessária, mecanismos duplicados e implementação antecipada; **não substituir mecanismos determinísticos por IA quando forem mais adequados, seguros e econômicos**.

## 10. Diretriz metodológica: pragmatismo e proporcionalidade (aprovada em 05/12/2026)

O desenvolvimento privilegia:
- pragmatismo, simplicidade e **proporcionalidade aos riscos**;
- **reaproveitamento** das soluções existentes e **consolidação** das implementações e correções;
- **redução do retrabalho** e das idas e vindas entre Claude Code e Codex;
- **auditorias direcionadas aos riscos relevantes**; **reauditorias restritas aos achados corrigidos e seus impactos**;
- **homologação automatizada** sempre que adequada;
- **validação completa sobre a versão estabilizada** (uma rodada planejada, sem reexecução indiscriminada).

Evitam-se perfeccionismo, complexidade prematura, refatorações desnecessárias e antecipação de funcionalidades.

**Limite:** essas diretrizes **não autorizam reduzir artificialmente a severidade** de problemas reais nem comprometer garantias essenciais (isolamento, autorização efetiva, atomicidade, auditoria). Não alteram o fluxo do §3 nem as restrições do §6 (commit só com autorização expressa; a etapa seguinte nunca é iniciada automaticamente). Aplicação na Etapa 06: a validação definitiva (ETAPA-06 §22) foi uma única rodada, sobre a versão estabilizada.

## 11. Metodologia de Desenvolvimento Acelerado (DG-006, aprovada em 11/12/2026)

Aprovada pelo proprietário em 11/12/2026 para acelerar a entrega sem perder as garantias do §9 e o limite do §10. Complementa o §10; não o revoga.

- **Autonomia técnica dentro do escopo:** o implementador corrige, sem nova autorização, problemas técnicos dentro do escopo aprovado da etapa (inclusive ajustes estruturais pequenos e necessários, como uma migration aditiva), registrando a justificativa no plano da etapa. Fora do escopo, ou diante de conflito com decisão aprovada, explica e pede orientação.
- **Testes intermediários direcionados:** durante as correções, executam-se só os testes dos componentes afetados e das garantias em risco (unitários, integração direcionada, arquitetura), sempre com dados sintéticos e ambiente isolado.
- **Auditoria consolidada:** a auditoria independente avalia o conjunto da entrega numa rodada, em vez de rodadas sucessivas por detalhe.
- **Reauditorias proporcionais:** restritas aos achados corrigidos e aos impactos diretos, com profundidade proporcional à severidade.
- **Regressão completa preferencialmente sobre a versão final estabilizada:** uma rodada planejada, sem repetição indiscriminada; reexecuções isoladas classificam falhas como preexistentes, regressões comprovadas ou causas indeterminadas.

**Preservado (sem exceção):** **aprovação expressa do proprietário** para decisões empresariais, homologação, **commit definitivo** e **produção**; as restrições do §6; e o limite do §10 (não reduzir severidade de problemas reais nem comprometer isolamento, autorização efetiva, atomicidade e auditoria).
