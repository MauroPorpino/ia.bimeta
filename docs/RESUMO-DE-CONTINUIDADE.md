# ia.bimeta — Resumo de continuidade (atualizado em 06/12/2026: Etapa 06 encerrada; Etapa 07 consolidada, não iniciada; revisão 3 após a auditoria 01)

> ## SITUAÇÃO VIGENTE (09/12/2026, Prompt 24) — leia isto primeiro
>
> - **Onde estamos:** **Etapa 07.1 ENCERRADA em 09/12/2026** (B1, B2, B3 e DE-E07-A04), com aprovação expressa do proprietário e **commit definitivo** na branch `feature/v1-embedded` (sem push, sem merge). **Próxima etapa: 07.2 (07.2A, estrutura comercial), aguardando planejamento e autorização de início — não iniciada.** 07.3 a 07.7 não iniciadas.
> - **Como foi encerrada:** auditorias independentes aprovadas (reauditoria do Prompt 20 **FAVORÁVEL COM RESSALVAS NÃO IMPEDITIVAS**; E071-18-01/02 aprovados; E071-18-03 → BL-64); validação automatizada (Prompt 21); homologação assistida (Prompt 22); achados de interface **HOM-071-01 a 04 corrigidos** só no frontend (Prompt 23); **homologação funcional aprovada pelo proprietário** (Prompt 24). Registro: [PLANO §31](operations/ETAPA-07-1-PLANO-DETALHADO.md).
> - **Resultados consolidados:** **7.416 aprovados** (unitários .NET 3.862; arquitetura 110; integração 2.745; frontend 699), **2 falhas intermitentes do BL-25** (não resolvidas) e **15 ignorados do BL-44**. Os resultados .NET são da versão anterior aos ajustes finais, que foram exclusivamente de frontend; o backend validado foi preservado.
> - **Decisões consolidadas (09/12/2026):** **Alternativa A** (o provisionamento pelo operador da plataforma fica fora da regra "só pessoa ativa" da associação organizacional); a **referência de associação é assinada (HMAC-SHA256), não cifrada**; com várias instâncias, a **mesma** `Identity:AssociationReferenceKey` deve ser configurada de forma **segura e compartilhada**; **BL-64** é condição de reavaliação antes da implantação multi-instância e da exposição pública.
> - **Backlog:** **encerrados** BL-38 (com DE-E06-017), BL-58, BL-63 e as parcelas da 07.1 do BL-60 e do BL-61. **Abertos:** BL-25, BL-28, BL-44, BL-64, BL-65, partes remanescentes do BL-60 e do BL-61, E07-01 a E07-09, R02-01 a R02-06 e G01 a G08 com seus gates; ressalvas não impeditivas preservadas (PLANO §29.5).
> - **Para iniciar a 07.2A (PROPOSTAS §13.2):** ratificar a **PA**; aprovar **formato monetário e arredondamento**; plano detalhado aprovado; sem valores reais no código (PI-06 como fixture sintética). A 07.2B exige ainda a **PB**, as correções **E07-01 a E07-03** e o ensaio **E07-08**. Resumo para o planejamento: [PLANO §31.4](operations/ETAPA-07-1-PLANO-DETALHADO.md).
> - **Manifestos:** de referência `manifesto-etapa07-1-ajustes-interface.txt` (1.685 arquivos, preservado); o final do encerramento está em `C:\Projetos\ferramentas\homologacao-etapa07-1\`.
> - **O que abaixo é histórico:** as seções posteriores a este bloco preservam o registro cronológico e as decisões; em caso de divergência, **prevalece este bloco**.


> **Natureza:** resumo consolidado para retomar o projeto (por exemplo, numa nova conversa do ChatGPT). **Não substitui** os documentos oficiais: cada assunto aponta para a sua fonte, para evitar duplicação. Estado vigente: [STATUS-PROJETO.md](STATUS-PROJETO.md). Não contém credenciais.

## 1. Objetivos do projeto
Plataforma SaaS independente da BImeta (multi-tenant, segura, modular) de IA, comunicação omnichannel, atendimento humano e automação, para empresas de portes e segmentos diferentes, com ou sem ERP; modalidades **Standalone** e **Embedded**. LabNet e BImeta ERP são sistemas externos integráveis. Fonte: [PROJETO-MESTRE.md](PROJETO-MESTRE.md), [ESTRATEGIA-EMPRESARIAL.md](ESTRATEGIA-EMPRESARIAL.md).

## 2. Etapas concluídas
Etapas 01 (usuários), 02 (plataforma BImeta), 03 (Anthropic), 04 (Ollama) e 05 (provedores de IA, commit `b44796c`). **Etapa 06 (estrutura empresarial): encerrada — validada, homologada pelo responsável, commit `f11f314` feito e enviado a `origin` em 06/12/2026.** Etapas 07 a 13 planejadas; a **07 ("Gestão de Usuários, Licenciamento e Operações de Atendimento") não foi iniciada no código**: em 06/12/2026 suas decisões foram reconstruídas e o planejamento preliminar foi elaborado (seção 12). Fonte: [ROADMAP-ETAPAS.md](architecture/ROADMAP-ETAPAS.md). **Etapa 07.1 (gestão de usuários e administração descentralizada: B1, B2, B3 e DE-E07-A04): encerrada em 09/12/2026** — auditada, validada (7.416 aprovados; BL-25 e BL-44 como ressalvas), homologada pelo proprietário e com commit definitivo na `feature/v1-embedded` (sem push). Resumo para o planejamento da 07.2: [PLANO §31.4](operations/ETAPA-07-1-PLANO-DETALHADO.md).

## 3. Decisões empresariais vigentes da Etapa 06
Estrutura tenant → organização → unidade → setor (unidade e setor opcionais; setor compartilhado com responsável e abrangência); vínculos que **restringem** e nunca concedem, uma licença por usuário; permissões híbridas por perfil (Administrador, Supervisor, Atendente, Usuário); bloqueio operacional por estrutura inativa ou fora da abrangência (409 `StructureNotOperational`); supervisor lê, não opera; **CNPJ único no tenant**, exceto organização e a própria unidade matriz; confirmação e motivo das operações sensíveis validados no backend; **registro de auditoria atômico com a operação**; **motivos predefinidos por operação, sem texto livre** nas novas confirmações de usuário. Tabela com fonte de cada uma: [ETAPA-06 §22.2](operations/ETAPA-06-ESTRUTURA-EMPRESARIAL.md); regras: [REGRAS-DE-NEGOCIO.md](REGRAS-DE-NEGOCIO.md) §5; histórico: [HISTORICO-DECISOES.md](HISTORICO-DECISOES.md).

## 4. Arquitetura atual
Monólito modular .NET 10 (Api + Worker), React/TypeScript, PostgreSQL 17 (porta 5433 no ambiente local); módulos só por `Contracts`; esquema, `DbContext` e migrations por módulo; Inbox/Outbox; BYOK; `RequestContext` criado pelo Host como única fonte de tenant e permissões. Fonte: [ARCHITECTURE.md](../ARCHITECTURE.md) §0, [BOUNDARIES.md](architecture/BOUNDARIES.md), ADR 0005 e 0044.

## 5. Resultado definitivo da Etapa 06
11 auditorias independentes; **11.ª FAVORÁVEL**, sem P0/P1. Validação completa em uma rodada, sem mudança de código ou testes: **7004 aprovados, 0 reprovados, 15 ignorados** (unitários 3838; arquitetura 92; integração com PostgreSQL real 2440 + 15 ignorados; frontend 634). Os 15 ignorados são pgvector (12) e Ollama real (3): BL-44. Manifesto auditado de 1644 arquivos íntegro (`manifesto-final-pos-p1.txt`, SHA-256 `E6BF2C5ACF303DB50F78C58EC888FD3718AAB510D22AFDEA882B02490747BDA9`). Detalhes: [ETAPA-06 §22](operations/ETAPA-06-ESTRUTURA-EMPRESARIAL.md).

## 6. Ressalvas e backlog (nada resolvido)
Em [EMBEDDED-BACKLOG.md](architecture/EMBEDDED-BACKLOG.md), seção "Encerramento técnico da Etapa 06": BL-58 (revalidar autorização sob a trava na revogação de sessões; recomendada para a Etapa 07), BL-59 (L3, P3-01), BL-60 (eventos diretos de auditoria após o commit), BL-61 (melhorias de interface), BL-62 (segredo de demonstração no status do simulador de WhatsApp), BL-63 (Worker: processamento efetivo não confirmado), além de BL-44, BL-47 e BL-48 e demais itens preservados.

## 7. Nova diretriz: configuração simplificada com personalização progressiva
"Simples por padrão, avançado quando necessário": configuração inicial automática por perfis, permissões geradas pelo perfil, personalização individual opcional e posterior, unidades e setores só quando necessários, uma única arquitetura para todos os portes, sem perder segurança, isolamento e autorização efetiva. **Não implementada.** Fonte: [ESTRATEGIA-EMPRESARIAL.md](ESTRATEGIA-EMPRESARIAL.md) §13.

## 8. Diretriz metodológica
Pragmatismo, simplicidade e proporcionalidade aos riscos; reaproveitar; menos idas e vindas Claude Code ↔ Codex; auditorias e reauditorias direcionadas aos achados e seus impactos; homologação automatizada; validação completa sobre a versão estabilizada; sem reduzir severidade real. Fonte: [METODOLOGIA.md](METODOLOGIA.md) §10.

## 9. Objetivos previstos para a Etapa 07 (não iniciada; texto histórico, ver §12 a §14)
Atendentes, filas e supervisão (BL-32, BL-33, BL-34, BL-38; setor sem unidade nos módulos de atendimento; operação completa de filas e equipes compartilhadas; transferência e recuperação operacional; indicador consolidado de pendentes; redistribuição em lote de atendimentos de usuário desativado); **administração descentralizada de usuários** (DE-E06-017: cadastro e vínculos restritivos numa só operação transacional, licenciamento centralizado); **simplificação da configuração de usuários** pela nova diretriz, reaproveitando a arquitetura da Etapa 06; BL-58, BL-47, BL-48 e BL-60/61 como candidatos. Fonte: [ROADMAP-ETAPAS.md](architecture/ROADMAP-ETAPAS.md).

## 10. Decisões empresariais ainda necessárias antes de implementar a Etapa 07 (texto histórico; situação vigente na §14)
- As **14 decisões da Etapa 07** continuam **não recuperadas** (incluindo o licenciamento progressivo por faixas, DE-E07-014); recuperá-las ou rediscuti-las é obrigatório ([HISTORICO-DECISOES.md](HISTORICO-DECISOES.md) §4). **Atualização:** o conteúdo foi reconstruído em 06/12/2026 com ids com sufixo (§12); as 001 a 013 originais seguem não recuperadas.
- **Detalhar a configuração simplificada de usuários:** quais perfis padronizados, o que é gerado automaticamente em cada perfil, o que é personalização posterior e quando unidades e setores passam a ser exigidos (nenhuma dessas respostas está decidida). **Atualização:** parcialmente respondidas por DE-E07-A01 e A02 (05/12/2026).
- Pendências empresariais RN-P1 a RN-P4, RN-P6 e RN-P7 e EST-P1 a EST-P6 ([REGRAS-DE-NEGOCIO.md](REGRAS-DE-NEGOCIO.md) §10; [ESTRATEGIA-EMPRESARIAL.md](ESTRATEGIA-EMPRESARIAL.md) §12).
- Autorização expressa do responsável para **iniciar** a etapa (nunca automática).

## 11. Restrições vigentes
Sem commit, push, merge ou rebase sem autorização expressa; sem produção, WhatsApp real, IA paga ou ERP real; credenciais só sintéticas; a Etapa 07 só começa por ordem expressa ([METODOLOGIA.md](METODOLOGIA.md) §6).

## 12. Atualização de 06/12/2026 — Etapa 07 consolidada documentalmente (não iniciada no código)

**Denominação:** *Gestão de Usuários, Licenciamento e Operações de Atendimento* (a numeração das 13 etapas não muda). **Fonte única do detalhe:** [operations/ETAPA-07-USUARIOS-LICENCIAMENTO-ATENDIMENTO.md](operations/ETAPA-07-USUARIOS-LICENCIAMENTO-ATENDIMENTO.md).

- **Decisões reconstruídas (aprovadas, não implementadas):** Bloco A, usuários (cadastro simplificado, perfis e permissões híbridas, administração descentralizada transacional: DE-E07-A01 a A03); Bloco B, licenciamento (DE-E07-014.1 a 014.17: faixas progressivas cumulativas, tabelas versionadas, ampliação e autocontratação por política, redução programada, experimentação, histórico, "Meu licenciamento", permissões comerciais da BImeta, cancelamento, cobrança proporcional); Bloco C, atendimento (DE-E07-C01 a C10: atendentes, equipes, filas, abrangência, distribuição, disponibilidade, capacidade padrão 5, prioridades, transferências, recuperação); Bloco D (supervisão, indicadores e SLA); Bloco E (transição humano↔IA; Standalone e Embedded).
- **Gestão comercial antecipada da Etapa 12 para a 07.** Permanecem na 12: faturamento, cobrança, pagamentos, conciliação, inadimplência, consumo e limites de IA, apuração financeira, créditos e restituições.
- **As DE-E07-001 a 013 originais continuam não recuperadas**; os ids reconstruídos têm sufixo para não colidir. **Nenhuma tabela, valor ou prazo comercial foi aprovado** (os números do prompt são exemplos ilustrativos).
- **Planejamento preliminar (histórico; substituído pelo plano revisado da §13 e pela §14):** 07.1 usuários e administração descentralizada; 07.2 gestão comercial (divisível em 07.2a e 07.2b); 07.3 atendentes, equipes, filas e abrangência; 07.4 distribuição, disponibilidade, horários e capacidade; 07.5 prioridades, transferências e recuperação; 07.6 supervisão, indicadores e SLA; 07.7 integração e validação completa.
- **Decisões que exigiam aprovação (histórico; vigente na §14: D-02, D-05, D-06, D-07 e D-08 têm diretriz ratificada em 06/12/2026; D-01, PI-02, PI-03, PI-04 e PI-06 seguem abertas):** autocontratação × ADR 0042 §3 (D-01); suspensão comercial com causas independentes (D-02); local e atomicidade da persistência comercial (D-05); distribuição automática (D-06); equipes e capacidade (D-07 e D-08); fórmulas do SLA e parâmetros operacionais (PI-02 e PI-03); valores comerciais reais e retenção após cancelamento (PI-04 e PI-06). A classe dos desdobramentos 014.x **foi corrigida** (aprovados individualmente; PI-05 encerrada em 06/12/2026).
- **Backlog:** BL-38, BL-58, BL-60 e BL-61 propostos para a 07.1; BL-33/34 para 07.3 e 07.4; BL-32/35 para 07.5; BL-47/48 para 07.3 ou 07.5; BL-28 **não** incluído (requisito antes da exposição pública). Nada foi encerrado.
- **Implementação:** **não autorizada**; depende de nova autorização expressa do proprietário.

## 13. Complemento do Prompt 02 da Etapa 07 (06/12/2026)

PI-05 encerrada (014.1 a 014.17 aprovadas individualmente). Elaboradas, **sem aceitar**, as propostas **PA** (domínio comercial, atomicidade com vagas, Alt. A recomendada), **PB** (causas independentes de bloqueio sobre o gate único; migração sem reativar suspensos) e **PC** (despachante, equipes, capacidade sem contadores, presença com heartbeat, lote idempotente). Novas pendências PI-09 a PI-13 e divergências D-13 a D-16. Plano: 07.1, 07.2A, 07.2B, 07.3 a 07.7. **Detalhe:** [operations/ETAPA-07-PROPOSTAS-ARQUITETURAIS.md](operations/ETAPA-07-PROPOSTAS-ARQUITETURAIS.md). **Aguarda orientação do proprietário; nada implementado nem commitado.** (PI-09 e PI-12 foram encerradas depois: §14.)

## 14. Situação vigente em 06/12/2026 (revisão 3): auditoria 01, revisão documental e oito decisões

> As seções 9, 10, 12 e 13 preservam o **histórico**; **onde divergirem, vale esta seção.**

- **Primeira auditoria arquitetural independente (Codex):** nove achados sobre as propostas: **E07-01 e E07-02 (P1, defeitos existentes no código**, por inspeção estática, sem teste de reprodução), E07-03 a E07-06 (P1, riscos arquiteturais) e E07-07 a E07-09 (P2). O relatório não está disponível localmente; a classificação vem do Prompt 03.
- **Revisão documental (rev 2):** os nove achados foram tratados nos dois documentos da etapa, **sem alterar código**; **nenhum foi resolvido tecnicamente**.
- **Oito decisões aprovadas em 06/12/2026 (DE-E07-G01 a G08):** G01 domínio comercial dentro do Identity (alternativa A; PI-12 encerrada); G02 verificação do tenant no ponto de admissão com `ITenantOperationGate`, sem trava nova, com janela residual documentada e **correção obrigatória de E07-01 e E07-02** (PI-14 encerrada); G03 recuperação **expressa** de atendimentos anteriores à suspensão (alternativa B; PI-15 encerrada); G04 ordem das travas por operação e fase, reaproveitando o existente (E07-07); G05 redução programada bloqueada se a ocupação superar o novo limite (PI-09 encerrada); G06 **bloqueio comercial preventivo** (E07-03); G07 PB ratificada (causas independentes, sessão restrita, migração); G08 PC ratificada (PI-10 não é pendência). **Diretriz ratificada não equivale à aprovação técnica definitiva; nenhum ADR foi aceito.** Registro: [ETAPA-07 §20](operations/ETAPA-07-USUARIOS-LICENCIAMENTO-ATENDIMENTO.md).
- **Pendências técnicas:** correção de código de E07-01 e E07-02 (antes da 07.2B e da distribuição automática); o gate composto do bloqueio preventivo ([propostas §5.10](operations/ETAPA-07-PROPOSTAS-ARQUITETURAIS.md)) exige ajuste menor do BOUNDARIES e reauditoria; testes de concorrência com PostgreSQL real.
- **Pendências futuras:** arredondamento monetário (antes da 07.2A); retenção após o cancelamento e classificação comercial dos ambientes (antes da 07.2B); parâmetros de disponibilidade (antes da 07.4); fórmulas de SLA e `T1` (antes da 07.6); valores comerciais reais (antes do lançamento comercial). Seguem abertas: PI-01 a PI-04, PI-06 a PI-08, PI-13 e D-01.
- **Próximo passo autorizado:** reauditoria independente do Codex e análise do ChatGPT; depois, aprovação do plano detalhado da 07.1 e autorização expressa do proprietário.
- **Situação:** Etapa 07 **não iniciada no código**; a 07.1 **não foi iniciada**; sem commit nem push (HEAD `f11f314`).

## 15. Situação vigente (revisão 4, 06/12/2026) — prevalece sobre o §14

- **Auditoria 02 (Codex):** parecer A (adequação arquitetural geral) **desfavorável**; parecer B (preparação da 07.1) **favorável com ressalvas não impeditivas**. Seis novos achados R02-01 a R02-06 (R02-01 a R02-04 P1; R02-05 e R02-06 P2 com texto já corrigido): `docs/operations/ETAPA-07-PROPOSTAS-ARQUITETURAIS.md` §23. Relatório da auditoria não disponível localmente.
- **Preservado:** G01 a G08; severidades; E07-01 e E07-02 como defeitos existentes no código. **Pendente para a 07.2B:** localização do gate composto (host × Application do Identity), R02-01 a R02-03.
- **Plano detalhado da 07.1:** `docs/operations/ETAPA-07-1-PLANO-DETALHADO.md` (3 blocos; auditoria consolidada após o B2; decisões D07.1-1 a D07.1-3; nenhuma decisão empresarial nova).
- **Situação:** só documentação; **implementação NÃO autorizada**; nenhum ADR aceito; sem commit nem push (HEAD `f11f314`). Próximo passo: análise do ChatGPT e autorização expressa do proprietário.

> **07/12/2026:** B1 e B2 da 07.1 implementados no working tree (sem commit), para auditoria; D07.1-1 aplicada; ver `docs/operations/ETAPA-07-1-PLANO-DETALHADO.md` §19. Nada encerrado; B3 não iniciado.

> **07/12/2026:** correções da auditoria B1/B2 (E071-06-01 a 04) entregues para reauditoria; ver [PLANO §21](ETAPA-07-1-PLANO-DETALHADO.md); nada encerrado.

> **07/12/2026:** segunda rodada de correções (E071-08-01 a 05) entregue para reauditoria; ver [PLANO §22](ETAPA-07-1-PLANO-DETALHADO.md); nada encerrado.
