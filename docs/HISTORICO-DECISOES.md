# ia.bimeta — Histórico de decisões

> **Criado em:** 30/11/2026. Registro cronológico das decisões empresariais, de governança e técnicas, com a **evidência** de cada uma. **Os ADRs em `docs/adr/` continuam sendo o texto normativo das decisões arquiteturais e não foram alterados**; aqui só se indexa e se classifica.
> **Fontes consultadas nesta recuperação (30/11/2026), na ordem de prioridade do responsável:** (1) conversas do ChatGPT: **inacessíveis** a esta sessão, não consultadas; (2) documentação no Git (todos os 98 arquivos `.md`); (3) memória e transcrições do Claude Code (20 notas de memória e 5 transcrições de sessão, no computador do desenvolvedor); (4) código, testes e relatórios. **Não se presumiu acesso a fontes indisponíveis.**
> Situação: **Aprovada** · **Pendente de ratificação** · **Parcialmente recuperada** · **Não recuperada** · **Em discussão** · **Substituída**.
> Como as decisões são numeradas e registradas: [METODOLOGIA.md](METODOLOGIA.md) §7. Regras resultantes: [REGRAS-DE-NEGOCIO.md](REGRAS-DE-NEGOCIO.md).

## 1. Decisões de governança (30/11/2026)

Aprovadas expressamente pelo responsável do projeto em 30/11/2026 (evidência: o prompt de reorganização documental dessa data, na conversa de implementação; os identificadores DG-001 a DG-004 estavam livres e foram adotados).

| Id | Decisão | Situação |
|---|---|---|
| **DG-001** | **Estrutura documental oficial:** dez documentos oficiais (`PROJETO-MESTRE`, `ESTRATEGIA-EMPRESARIAL`, `REGRAS-DE-NEGOCIO`, `ARCHITECTURE`, `ROADMAP-ETAPAS`, `EMBEDDED-BACKLOG`, `METODOLOGIA`, `HISTORICO-DECISOES`, `STATUS-PROJETO`, `CLAUDE`), reaproveitando o existente, sem versões paralelas e sem excluir históricos | Aprovada |
| **DG-002** | **Disponibilidade e sincronização documental:** os dez oficiais ficam disponíveis no Projeto ia.bimeta do ChatGPT; os complementares (ADRs, relatórios, auditorias, roteiros) acompanham a etapa vigente; os demais ficam no Git; sem presumir sincronização automática; nada sensível nos arquivos enviados | Aprovada |
| **DG-003** | **Registro e preservação das decisões empresariais:** identificadores `DE-Exx-nnn`, `DE-GERAL-nnn`, `DG-nnn`, `ADR-nnnn`, `BL-nnn`; campos obrigatórios; preservar identificadores existentes; nenhuma decisão aprovada muda sem autorização expressa | Aprovada |
| **DG-004** | **Recuperação e consolidação das decisões anteriores**, com prioridade de fontes (ChatGPT, Git, memória do Claude Code, código), classificação de situação e sem presumir aprovação pelo código | Aprovada |
| **DG-005** | **Gestão do esforço de raciocínio do ChatGPT** (aprovada em 30/11/2026, registrada em 01/12/2026): GPT-6.2 com esforço **Médio** como padrão; **Instantâneo** para confirmações, orientações e tarefas simples; **Alto** para arquitetura, segurança, concorrência, análise de relatórios, auditorias e prompts complexos. O ChatGPT recomenda previamente subir o esforço quando houver benefício relevante e voltar a um menor quando a tarefa permitir; **a mudança é feita pelo responsável na interface** (não se presume que o ChatGPT a altere). Metodologia de coordenação apenas: **nenhuma funcionalidade do produto**. **Complemento aprovado em 01/12/2026:** o ChatGPT avalia previamente a complexidade e identifica o esforço adequado; ao recomendar mudança em relação ao último esforço **confirmado**, informa a recomendação **antes** de executar e **aguarda a confirmação expressa do proprietário** de que alterou a interface (para aumentar e para reduzir); prossegue sem confirmações repetitivas quando o esforço confirmado continua adequado (detalhe em [METODOLOGIA.md](METODOLOGIA.md) §8.1) | Aprovada |

Também registradas em 30/11/2026, no mesmo prompt: a divisão de responsabilidades (responsável, ChatGPT, Claude Code, Codex), o processo antes e depois de cada etapa e a regra de severidade de auditoria — ver [METODOLOGIA.md](METODOLOGIA.md).

## 2. Cronologia

Datas conforme os ADRs e as notas de memória. Onde o ADR não registra a data, indica-se o mês.

| Data | Decisão | Tipo | Referência | Situação |
|---|---|---|---|---|
| Out/2026 | Ambiente de desenvolvimento Windows 10, instalação portátil de Node e PostgreSQL | técnica | ADR 0001, 0004 | Aprovada |
| 26/10 | **Assistente interno de IA** para colaboradores e **roadmap de voz** (voz depois de WhatsApp+humano+IA) | empresarial | ADR 0002; `CLAUDE.md` | Aprovada; implementação não iniciada |
| Out/2026 | Monólito modular e fronteiras; processamento assíncrono; ciclo de vida de turnos de IA | técnica | ADR 0005, 0006, 0007 | Aprovada |
| 28/10 | Autorização de unidade por canal mediada pelo host | técnica | ADR 0008 | Aprovada |
| 03/11 | ADRs 0009 a 0016 aceitos **parcialmente**, para o escopo do MVP; ADR 0010 aceito integral; **ADR 0017 (IA, 6a)**: OpenAI e Anthropic | técnica | ADR 0009–0017 | Aprovada parcialmente |
| 05/11 a 10/11 | Fluxo do MVP WhatsApp + IA + atendente; preparação do WhatsApp real; confiabilidade do envio; operação do ContactCenter na interface; segurança de acesso, retenção e backup; automação operacional; modelos de mensagem; mídia; FAQ direto; lacunas do FAQ; envio de arquivos; segurança dos arquivos; implantação em VM Linux | técnica e empresarial | ADR 0018–0033 | Aprovada para o MVP (ratificada pelo decisor) |
| 10/11 | **Metas de prazo**: homologação em 19/11 e piloto em 30/11 | empresarial | Notas de memória (ADR 0032) | **Substituída** a meta anterior de 15/02/2027 |
| 12/11 | Motor de integração (Capabilities), Agents consulta operações públicas, Chatbot Visual e Workflows | técnica | ADR 0035–0038 | Aprovada |
| 16/11 | Embedded (painel incorporável, ticket de uso único, vínculo cliente-contato) e início ativo de conversas | técnica e empresarial | ADR 0039, 0040 | Aprovada |
| 18/11 | Embedded E2: histórico do cliente, consentimento rastreável e revogação por palavra-chave | empresarial | ADR 0041 | Aprovada |
| 25/11 | **Etapa 01:** usuários, status, vagas, habilitação, permissões individuais e primeiro acesso | empresarial e técnica | ADR 0042 | Aprovada |
| 27/11 | **Etapa 02:** administração da plataforma BImeta, tenant técnico, suspensão | empresarial e técnica | ADR 0043 | Aprovada |
| 27/11 | Etapas 03 e 04: adaptadores Anthropic e Ollama | técnica | `ETAPA-03`, `ETAPA-04` | Concluídas (revisão do Codex: aprovado com ressalvas) |
| 28/11 | **Etapa 05** encerrada (commit `b44796c`): configuração dos provedores de IA e controle geral de ativação | empresarial e técnica | `ETAPA-05-PROVEDORES-IA.md` | Aprovada (encerramento técnico; não autoriza produção) |
| 28/11 | **Etapa 06: as 12 decisões empresariais** (DE-E06-001 a 012) e a autorização de implementação | empresarial | Prompt do responsável; ADR 0044 §2 | Aprovada |
| 29/11 | Decisões técnicas da Etapa 06 ratificadas: setor direto só no Tenancy; abrangência por tabela; vínculo restringe | técnica | ADR 0044 §3 | Aprovada |
| 29–30/11 | Auditorias da Etapa 06 e correções (E06-01 a E06-07; E06-R3-01; BL-39 a BL-45) | técnica | ADR 0044 §10–12; backlog | Registradas; Etapa **não** encerrada |
| 30/11 | **DG-001 a DG-004** | governança | Seção 1 | Aprovada |
| 30/11 | **Ratificações 01 a 05 da Etapa 06** (DE-E06-013 a 017): setores compartilhados, última organização ativa, vínculos, `AllTenant` e administração descentralizada (esta para a Etapa 07) | empresarial | Seção 3.4; ADR 0044 §13 | Aprovada; Etapa 06 segue aberta |
| 30/11 | **DG-005** — gestão do esforço de raciocínio do ChatGPT na coordenação (padrão Médio; Alto para arquitetura, segurança, concorrência, auditorias; Instantâneo para o simples) | governança | Seção 1; [METODOLOGIA.md](METODOLOGIA.md) | Aprovada |
| 01/12 | **BL-46** (DE-E06-018 e 019): administração de setor compartilhado com a responsável inativa e operações pendentes | empresarial | Seção 3.4; ADR 0044 §14 | Aprovada; Etapa 06 segue aberta |
| 01/12 | **BL-46, complemento** (DE-E06-020 e 021): bloqueio de respostas humanas em contexto inativo e reativação de setor compartilhado com a responsável inativa | empresarial | Seção 3.4; ADR 0044 §14.1 e §14.2 | Aprovada; implementada/provada por teste; Etapa 06 segue aberta |
| 01/12 | **Quarta auditoria independente da Etapa 06 (Codex): REPROVADA** (P0 = 0, P1 = 3, P2 = 5, P3 = 1) e correções R4-01 a R4-09 | técnica | ADR 0044 §15; ETAPA-06 §11 | Corrigidas pelo implementador, com testes do implementador; reauditoria pendente; **nenhuma decisão empresarial nova**; Etapa 06 aberta |
| 01/12 | **DE-E06-022 e DE-E06-023**: bloqueio da alteração manual de prioridade e da vinculação manual ordinária de clientes em contexto operacionalmente inativo (resolvem a questão que a quarta rodada deixou a confirmar sobre `priority` e `customer-link`) | empresarial | Prompt de adequações complementares e preparação para a quinta auditoria (01/12/2026); ADR 0044 §16 | Aprovada pelo proprietário; implementada/provada por teste; reauditoria pendente; Etapa 06 aberta |
| 01/12 | **5.ª auditoria (Codex): REPROVADA** (0 P0, 4 P1, 2 P2, 2 P3) e **sexta rodada de correção consolidada**. Nenhuma decisão empresarial nova (23 mantidas). O proprietário autorizou, **só para esta rodada**, uma abordagem simplificada: correção das causas com revisão técnica interna por subagentes antes da entrega (ADR 0044 §17). Pareceres anteriores preservados. |
| 02/12 | **6.ª auditoria (Codex):** sete dos oito achados da 5.ª resolvidos; **um P1 impeditivo, R6-01 (BL-50)**: mensagem aceita pelo Receiver durante o bloqueio e mantida no Inbox, registrada só depois da restauração. O proprietário determinou agilizar o encerramento; **correção direcionada (sétima rodada)**: instante de recepção carimbado sob a trava estrutural, marca no evento para o intervalo sem commit, admissão decidida no Conversations (ADR 0044 §18). Nenhuma decisão empresarial nova (23 mantidas). Pareceres anteriores preservados; Etapa 06 não encerrada. |
| 02/12 | **7.ª auditoria (Codex):** confirmou a correção do R6-01 para novas mensagens de contextos afetados e apontou uma **regressão P1, R7-01** (a falha da trava por tenant marcava mensagens de contextos não afetados) e a ressalva R7-02 (eventos antigos). O proprietário determinou agilizar o encerramento; **correção direcionada (oitava rodada)**: prova por entidade no Receiver, travas por entidade no Tenancy só na restauração efetiva (ADR 0044 §19). Ajuste do BOUNDARIES §12.2 considerado aprovável, **aguardando autorização expressa**. Nenhuma decisão empresarial nova (23 mantidas). Etapa 06 não encerrada. |
| 02/12 | **8.ª auditoria (Codex): REPROVADA** com um P1 (**R8-01**: sessão transferida suprimida pelo fallback do tenant; contexto continuamente atendido suprimido pela trava do setor). O proprietário determinou resolver a **causa fundamental** (contenção de trava não é bloqueio operacional; instante não prova ordem) e **não** executar a suíte completa antes do parecer. **Nona rodada:** evidência durável da recepção (snapshot transacional) julgada pelo Tenancy sobre a cadeia do contexto efetivo; migration aditiva (txid por gatilho); abrangência por diferença; travas por entidade removidas (ADR 0044 §20). BOUNDARIES §12.2 segue aguardando autorização. Nenhuma decisão empresarial nova (23 mantidas). Etapa 06 não encerrada. |
| 02/12 | **9.ª auditoria (Codex): FAVORÁVEL COM RESSALVAS** ao prosseguimento da validação final; R8-01 resolvido no fluxo normal do cluster compartilhado; sem P0/P1 demonstrado. O ChatGPT concordou. **O proprietário aprovou expressamente:** executar as suítes completas; atualizar o BOUNDARIES §12.2 (REC-7, v0.4.13); documentar a restauração entre clusters (requisito operacional: automação suspensa, reconciliação segura, nada reescrito); manter as ressalvas no backlog; sincronizar os 13 documentos do Projeto ChatGPT. Não é homologação funcional; Etapa 06 não encerrada (ADR 0044 §21) |
| 02/12 | **Última adequação da validação (proprietário):** autorizada exclusivamente a correção da preparação dos testes de `AdmissaoPorEvidenciaDeRecepcaoTests` (relógio simulado compartilhado). Reprodução controlada mostrou que o relógio é o `RelogioDosAgentes` (não o `RelogioDaMensageria` citado); aplicado `RelogioDosAgentes.Sincronizar()` em `MontarAsync` (2 linhas, sem tocar produto); integração completa 2418 aprovados, 0 falhas, 15 ignorados (ETAPA-06 §17.4). Homologação funcional ainda não realizada; Etapa 06 não encerrada |
| 01/12 | **DG-005, complemento**: recomendação prévia do esforço, confirmação expressa do proprietário antes de executar, regra para aumentar e reduzir | governança | Seção 1; [METODOLOGIA.md](METODOLOGIA.md) §8.1 | Aprovada |

## 3. Decisões empresariais por etapa

### 3.1. Etapa 01 — usuários (ADR 0042; identificadores propostos)

DE-E01-001 status do usuário · DE-E01-002 uma vaga por pessoa por tenant · DE-E01-003 limite e habilitação definidos só pela plataforma, no Identity · DE-E01-004 trava de concorrência para vagas e último administrador · DE-E01-005 permissões híbridas · DE-E01-006 proteção contra elevação de privilégio · DE-E01-007 último administrador · DE-E01-008 primeiro acesso por token · DE-E01-009 evolução dos perfis padrão. Numeração **proposta** por seção do ADR 0042; situação **Aprovada** (ADR Aceito em 25/11/2026). Texto completo no ADR; resumo em [REGRAS-DE-NEGOCIO.md](REGRAS-DE-NEGOCIO.md) §2.

### 3.2. Etapa 02 — plataforma BImeta (ADR 0043; identificadores propostos)

DE-E02-001 tenant técnico reservado · DE-E02-002 autoridades distintas e sessões separadas · DE-E02-003 provisionamento retomável · DE-E02-004 limite e habilitação por rotas da plataforma · DE-E02-005 suspensão efetiva e reativação. Situação **Aprovada** (ADR Aceito em 27/11/2026).

### 3.3. Etapas 03, 04 e 05 — provedores de IA

Decisões de produto registradas nos documentos operacionais, sem identificadores de decisão: adaptador Anthropic, adaptador Ollama, interface de provedores e controle geral de ativação da IA. Situação **Aprovada** (encerramentos registrados); **Parcialmente recuperada** quanto às decisões empresariais de origem (as discussões estão nas conversas do ChatGPT, inacessíveis).

### 3.4. Etapa 06 — estrutura empresarial

| Id | Título | Origem | Situação |
|---|---|---|---|
| DE-E06-001 | Hierarquia empresarial padronizada e flexível | Prompt de 28/11; ADR 0044 §2 | Aprovada |
| DE-E06-002 | Cadastro de organizações, unidades e setores | idem | Aprovada |
| DE-E06-003 | CNPJ, matriz e filiais | idem | Aprovada |
| DE-E06-004 | Setores exclusivos, centralizados e compartilhados | idem | Aprovada |
| DE-E06-005 | Vinculação de usuários | idem | Aprovada |
| DE-E06-006 | Abrangência e herança das permissões | idem | Aprovada |
| DE-E06-007 | Isolamento e compartilhamento de informações | idem | Aprovada |
| DE-E06-008 | Ativação e desativação | idem | Aprovada; **complementada** pelas ratificações DE-E06-013 e 014 (30/11/2026) |
| DE-E06-009 | Mapeamentos de identificadores externos | idem | Aprovada |
| DE-E06-010 | Interface administrativa e contexto de trabalho | idem | Aprovada |
| DE-E06-011 | Relacionamento com a estrutura de atendimento | idem | Aprovada |
| DE-E06-012 | Estratégia Embedded e comercial | idem | Aprovada |
| DE-E06-013 | **Ratificação 01** — continuidade operacional dos setores compartilhados (revisa DE-E06-008 e complementa DE-E06-004) | Aprovada expressamente pelo proprietário em 30/11/2026 (prompt de adequações finais); ADR 0044 §13 | Aprovada; implementada |
| DE-E06-014 | **Ratificação 02** — proteção da última organização ativa, independentemente de operação constituída | idem | Aprovada; verificada |
| DE-E06-015 | **Ratificação 03** — abrangência na ausência de vínculos e remoção de vínculos que amplia o acesso | idem | Aprovada; verificada |
| DE-E06-016 | **Ratificação 04** — abrangência `AllTenant` dinâmica; "Todas as organizações do tenant" | idem | Aprovada; verificada |
| DE-E06-017 | **Ratificação 05** — administração descentralizada de usuários (implementação na **Etapa 07**; BL-38) | idem | Aprovada; **programada, não implementada** |
| DE-E06-018 | **BL-46 (1)** — administração de setor compartilhado com a organização responsável inativa: só `StructureManage` no nível do tenant; propriedade preservada; sem reabrir operação | Aprovada expressamente pelo proprietário em 01/12/2026 (prompt de adequações complementares); ADR 0044 §14 | Aprovada; implementada; reauditoria pendente |
| DE-E06-019 | **BL-46 (2)** — operações pendentes na inativação de organização (preservar, bloquear novas, sem reprocessamento na reativação) | idem | Aprovada; verificada sem alteração (a lacuna da resposta humana foi corrigida pela DE-E06-020); reauditoria pendente |
| DE-E06-020 | **BL-46, complemento (1)** — bloqueio de respostas humanas (e de novas solicitações de envio) quando o contexto operacional do atendimento está inativo; histórico preservado; retomada manual depois da reativação; Standalone e Embedded | Aprovada expressamente pelo proprietário em 01/12/2026 (prompt de adequações complementares finais); ADR 0044 §14.1 | Aprovada; implementada; reauditoria pendente |
| DE-E06-021 | **BL-46, complemento (2)** — reativação de setor compartilhado pelo nível do tenant com a responsável inativa (confirmação, justificativa, auditoria; responsável segue bloqueada; sem reprocessamento) | idem; ADR 0044 §14.2 | Aprovada; comportamento já existente provado por teste; reauditoria pendente |
| DE-E06-022 | **Prioridade em contexto inativo** — a alteração manual da prioridade é bloqueada no backend; prioridade e histórico preservados; consulta permitida; retomada manual depois da reativação, sem reprocessar o que foi recusado; Standalone e Embedded | Aprovada expressamente pelo proprietário em 01/12/2026 (prompt de adequações complementares e preparação para a quinta auditoria); ADR 0044 §16.1 | Aprovada; implementada; reauditoria pendente |
| DE-E06-023 | **Vinculação manual ordinária de clientes em contexto inativo** — criação, alteração e remoção manuais bloqueadas no backend; vínculos e histórico preservados; exceções de segurança (revogação de acesso, consentimento e opt-out, proteção de dados, invalidação de autorizações, mensagens recebidas) e a chamada assinada do servidor do sistema externo preservadas; sem funcionalidade nova de exclusão, anonimização ou consentimento | idem; ADR 0044 §16.2 | Aprovada; implementada; reauditoria pendente |

**Ratificações de 30/11/2026.** As cinco regras identificadas na seção 5.2 de `REGRAS-DE-NEGOCIO.md` foram discutidas individualmente e aprovadas expressamente pelo proprietário em 30/11/2026. Os identificadores DE-E06-013 a 017 foram **verificados como livres** antes do uso e **complementam** (não renumeram nem substituem) as DE-E06-001 a 012. **DE-E06-017 não corresponde a nenhum identificador histórico não recuperado da Etapa 07**, e sua aprovação **não** significa que as 14 decisões originais da Etapa 07 tenham sido recuperadas. A regra antiga do ADR 0044 §6 ("setor compartilhado bloqueado para todos quando a responsável está inativa") está **substituída** pela DE-E06-013; o histórico dela permanece no ADR.

**Evidência:** o texto integral das 12 decisões está no prompt do responsável que autorizou a Etapa 06 ("Está autorizada a implementação ... conforme as 12 decisões ... aprovadas pelo proprietário do produto"), preservado na transcrição da sessão de implementação, e resumido no ADR 0044 §2. **Não se localizou** registro das discussões individuais anteriores (estão nas conversas do ChatGPT). **A Etapa 06 não está homologada nem encerrada.** A confirmação de datas e redação pelo responsável permanece como pendência RN-P7.

## 4. Etapa 07 — as 14 decisões empresariais

**Resultado da busca: o conteúdo das 14 decisões não foi localizado.** Pesquisei por "Decisão 14", "DE-E07", "licenciamento progressivo", "faixas de" e "Etapa 07" em: todos os `.md` do repositório (incluindo ADRs, roadmap, backlog e roteiros), as 20 notas de memória do Claude Code e as 5 transcrições de sessão. As únicas ocorrências de "DE-E07", "Decisão 14" e "licenciamento progressivo" são **o próprio prompt de 30/11/2026**. As conversas do ChatGPT, onde as decisões teriam sido aprovadas, **não são acessíveis** a esta sessão.

O que existe sobre a Etapa 07 são **fragmentos de escopo**, nunca decisões numeradas. Eles **não** são as 14 decisões e **não** autorizam implementar:

- Título no roadmap: "Atendentes, filas e supervisão (inclui BL-32, BL-33, BL-34 e o setor sem unidade nos módulos de atendimento)".
- ADR 0044 e prompt da Etapa 06: "operação completa das filas e equipes compartilhadas"; "transferência e recuperação operacional completa dos atendimentos"; "indicador consolidado de atendimentos pendentes"; relacionamentos configuráveis entre canais, filas, agentes, atendentes e supervisores.
- Etapa 01: "redistribuição em lote de atendimentos de usuário desativado fica para a Etapa 07" (definido pelo responsável).
- Backlog: BL-32 (entrada pendente e recuperação de sessões sem turno), BL-33 (distribuição de filas), BL-34 (restrição por vínculo nos demais módulos), BL-38 (administrador restrito por vínculo admitir usuário).

| Id | Conteúdo recuperado | Fonte | Evidência de aprovação | Lacuna | Situação |
|---|---|---|---|---|---|
| DE-E07-001 | Nenhum | — | Informada pelo responsável como existente | Todo o conteúdo | Não recuperada |
| DE-E07-002 | Nenhum | — | idem | Todo o conteúdo | Não recuperada |
| DE-E07-003 | Nenhum | — | idem | Todo o conteúdo | Não recuperada |
| DE-E07-004 | Nenhum | — | idem | Todo o conteúdo | Não recuperada |
| DE-E07-005 | Nenhum | — | idem | Todo o conteúdo | Não recuperada |
| DE-E07-006 | Nenhum | — | idem | Todo o conteúdo | Não recuperada |
| DE-E07-007 | Nenhum | — | idem | Todo o conteúdo | Não recuperada |
| DE-E07-008 | Nenhum | — | idem | Todo o conteúdo | Não recuperada |
| DE-E07-009 | Nenhum | — | idem | Todo o conteúdo | Não recuperada |
| DE-E07-010 | Nenhum | — | idem | Todo o conteúdo | Não recuperada |
| DE-E07-011 | Nenhum | — | idem | Todo o conteúdo | Não recuperada |
| DE-E07-012 | Nenhum | — | idem | Todo o conteúdo | Não recuperada |
| DE-E07-013 | Nenhum | — | idem | Todo o conteúdo | Não recuperada |
| DE-E07-014 | **Só o tema:** licenciamento progressivo cumulativo por faixas de quantidade de usuários | Prompt do responsável de 30/11/2026 (informação parcial) | Informada, sem texto de aprovação | Faixas, valores, limites, unidade de cobrança, regras de transição, relação com o limite único atual (`max_users`) | **Parcialmente recuperada** (só a existência e o tema) |

A numeração 001 a 013 acima é só uma grade de controle: **a ordem real das decisões não é conhecida**, exceto a 14. Cada linha deve ser preenchida com o texto aprovado, trazido pelo responsável ou pelo ChatGPT. **A recuperação documental não autoriza implementar a Etapa 07.**

## 5. Decisões gerais e substituídas

| Id | Decisão | Situação |
|---|---|---|
| DE-GERAL-001 | ia.bimeta é produto SaaS **independente** do BImeta ERP, com **Standalone e Embedded** compartilhando infraestrutura, identidade, permissões, licenciamento e regras | Aprovada (prompts de 28/11 e 30/11; `ARCHITECTURE.md` §1) |
| DE-GERAL-002 | Roadmap de **13 etapas** (01 a 13), com SDK, administração de conexões Embedded, kit de integração e CSP planejados **antes** da Etapa 13 | Aprovada (prompt de 28/11) |
| DE-GERAL-003 | Voz **depois** do lançamento de WhatsApp + atendimento humano + IA, sem remover da arquitetura futura | Aprovada (ADR 0002; `CLAUDE.md`) |
| DE-GERAL-004 | Primeiro caso de uso: LabNet; LabNet e BImeta ERP são sistemas externos | Aprovada (`CLAUDE.md`) |
| — | Meta de 15/02/2027 | **Substituída** (10/11/2026) pelas metas de 19/11 e 30/11 |
| — | ADR 0003, itens 1 e 4 | **Substituídos** pelo ADR 0005 |

## 6. Divergências entre fontes (registradas, não corrigidas)

1. **Meta de homologação:** as notas de memória trazem "19/11" no título e "20/11" no índice. Confirmar com o responsável.
2. **ADR 0034 (Knowledge híbrido):** consta **Proposto**, mas a memória registra os pacotes como implementados (desligados por padrão). O desfecho formal da decisão precisa ser registrado.
3. **ADR 0044:** não tem linha de status; seu conteúdo registra ratificações em 29/11. Recomenda-se uma linha de status quando o responsável aprovar.
4. **`ARCHITECTURE.md` §11 e §13** descrevem etapas "a validar" e "decisões abertas" que divergem do roadmap de 13 etapas (atualizado em 30/11/2026: ver o cabeçalho do documento).
5. **`ETAPA-06-ESTRUTURA-EMPRESARIAL.md`:** o cabeçalho (linha 5) ainda diz que a etapa "aguarda a auditoria direcionada do Codex", enquanto as seções 5 a 8 do mesmo arquivo, o roadmap e o ADR 0044 §10 a §12 registram três auditorias (1.ª e 2.ª **REPROVADO**, 3.ª **APROVADO COM RESSALVAS**). O corpo está mais atualizado que o cabeçalho. Não corrigi esse arquivo, por ser alteração da Etapa 06.
6. **Licenciamento:** o código tem **um limite único por tenant**; a decisão DE-E07-014 menciona faixas progressivas. São modelos diferentes; **o implementado não confirma a decisão**.

| 03–04/12 | **Correções finais da homologação (proprietário):** supervisão por organização (`QueueSupervise`, só leitura, restrição por fila prevalece), CNPJ único por tenant com exceção da matriz (revisa a DE-E06-003; a regra de aviso fica no histórico), confirmação e motivo no backend para operações sensíveis de usuário, ajustes de interface UI-01 a UI-10 (parcial em 04, 05, 06 e 08). Implementação sem commit; auditoria independente pendente (ETAPA-06 §18, ADR 0044 §22) |

| 05/12 | **Complementação das correções finais (Etapa 06):** registro da confirmação das operações sensíveis de usuário atômico com a operação (outbox do Identity, migration aditiva `AuditOutboxReason`); revisão da concessão de `QueueSupervise` (Gerente e Administrador; necessária pela regra de cobertura); UI-04/05/06/08 concluídos nas ocorrências identificadas. **Em aberto para o proprietário:** o motivo em texto livre conflita com a política "sem texto livre" da trilha (ETAPA-06 §19.3). Sem commit; auditoria independente pendente |

| 05/12 | **Decisão do responsável (alternativa B):** o motivo das confirmações sensíveis de usuário é um código predefinido por operação, validado no backend, sem texto livre; sem módulo administrativo; registros anteriores preservados; justificativas de outras funcionalidades inalteradas (ETAPA-06 §20). Sem commit; auditoria independente pendente |

| 05/12 | **Etapa 06: validação definitiva e homologação aprovada pelo responsável.** 11 auditorias independentes (11.ª FAVORÁVEL, sem P0/P1); validação completa em uma única rodada sem alteração de código ou testes (7004 aprovados, 0 reprovados, 15 ignorados = BL-44: 12 pgvector e 3 Ollama); manifesto de 1644 arquivos íntegro; ressalvas encaminhadas ao backlog (BL-58 a BL-63). Etapa tecnicamente validada e homologada, **aguardando só a autorização do commit definitivo**; Etapa 07 não iniciada (ETAPA-06 §22) |
| 05/12 | **Nova diretriz empresarial (responsável): configuração inicial simplificada com personalização progressiva** ("simples por padrão, avançado quando necessário"; perfis padronizados, personalização posterior, unidades e setores só quando necessários, uma única arquitetura). **Não implementada**; discussão e detalhamento na Etapa 07; orienta também agentes de IA, filas, canais, fluxos e integrações (ESTRATEGIA-EMPRESARIAL §13) |
| 05/12 | **Diretriz metodológica (responsável): pragmatismo, simplicidade e proporcionalidade aos riscos**, reaproveitamento, menos idas e vindas entre Claude Code e Codex, auditorias e reauditorias direcionadas, homologação automatizada, validação completa sobre a versão estabilizada; sem reduzir severidade real nem garantias essenciais (METODOLOGIA §10) |
