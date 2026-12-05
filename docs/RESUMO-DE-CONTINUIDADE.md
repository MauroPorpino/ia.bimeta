# ia.bimeta — Resumo de continuidade (fechamento técnico da Etapa 06, 05/12/2026)

> **Natureza:** resumo consolidado para retomar o projeto (por exemplo, numa nova conversa do ChatGPT). **Não substitui** os documentos oficiais: cada assunto aponta para a sua fonte, para evitar duplicação. Estado vigente: [STATUS-PROJETO.md](STATUS-PROJETO.md). Não contém credenciais.

## 1. Objetivos do projeto
Plataforma SaaS independente da BImeta (multi-tenant, segura, modular) de IA, comunicação omnichannel, atendimento humano e automação, para empresas de portes e segmentos diferentes, com ou sem ERP; modalidades **Standalone** e **Embedded**. LabNet e BImeta ERP são sistemas externos integráveis. Fonte: [PROJETO-MESTRE.md](PROJETO-MESTRE.md), [ESTRATEGIA-EMPRESARIAL.md](ESTRATEGIA-EMPRESARIAL.md).

## 2. Etapas concluídas
Etapas 01 (usuários), 02 (plataforma BImeta), 03 (Anthropic), 04 (Ollama) e 05 (provedores de IA, commit `b44796c`). **Etapa 06 (estrutura empresarial): tecnicamente validada e homologada pelo responsável; falta só o commit definitivo.** Etapas 07 a 13 planejadas; a 07 **não foi iniciada**. Fonte: [ROADMAP-ETAPAS.md](architecture/ROADMAP-ETAPAS.md).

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

## 9. Objetivos previstos para a Etapa 07 (não iniciada)
Atendentes, filas e supervisão (BL-32, BL-33, BL-34, BL-38; setor sem unidade nos módulos de atendimento; operação completa de filas e equipes compartilhadas; transferência e recuperação operacional; indicador consolidado de pendentes; redistribuição em lote de atendimentos de usuário desativado); **administração descentralizada de usuários** (DE-E06-017: cadastro e vínculos restritivos numa só operação transacional, licenciamento centralizado); **simplificação da configuração de usuários** pela nova diretriz, reaproveitando a arquitetura da Etapa 06; BL-58, BL-47, BL-48 e BL-60/61 como candidatos. Fonte: [ROADMAP-ETAPAS.md](architecture/ROADMAP-ETAPAS.md).

## 10. Decisões empresariais ainda necessárias antes de implementar a Etapa 07
- As **14 decisões da Etapa 07** continuam **não recuperadas** (incluindo o licenciamento progressivo por faixas, DE-E07-014); recuperá-las ou rediscuti-las é obrigatório ([HISTORICO-DECISOES.md](HISTORICO-DECISOES.md) §4).
- **Detalhar a configuração simplificada de usuários:** quais perfis padronizados, o que é gerado automaticamente em cada perfil, o que é personalização posterior e quando unidades e setores passam a ser exigidos (nenhuma dessas respostas está decidida).
- Pendências empresariais RN-P1 a RN-P4, RN-P6 e RN-P7 e EST-P1 a EST-P6 ([REGRAS-DE-NEGOCIO.md](REGRAS-DE-NEGOCIO.md) §10; [ESTRATEGIA-EMPRESARIAL.md](ESTRATEGIA-EMPRESARIAL.md) §12).
- Autorização expressa do responsável para **iniciar** a etapa (nunca automática).

## 11. Restrições vigentes
Sem commit, push, merge ou rebase sem autorização expressa; sem produção, WhatsApp real, IA paga ou ERP real; credenciais só sintéticas; a Etapa 07 só começa por ordem expressa ([METODOLOGIA.md](METODOLOGIA.md) §6).
