# ia.bimeta — Projeto mestre

> **Natureza:** documento central e índice da documentação oficial. É curto de propósito: cada assunto tem **uma fonte oficial** (seção 6) e este arquivo apenas aponta para ela.
> **Criado em:** 30/11/2026 (DG-001, ver [HISTORICO-DECISOES.md](HISTORICO-DECISOES.md)). **Estado vigente:** [STATUS-PROJETO.md](STATUS-PROJETO.md).
> **Regra de precedência:** o que estiver aprovado e registrado nos documentos oficiais prevalece sobre conversas antigas. Uma aprovação expressa posterior ainda não incorporada vale, mas deve ser registrada em [HISTORICO-DECISOES.md](HISTORICO-DECISOES.md) assim que for informada (DG-003).

## 1. Identidade do produto

O **ia.bimeta** é uma plataforma empresarial de inteligência artificial, comunicação omnichannel, atendimento humano e automação de processos, desenvolvida pela **BImeta**. É um produto **SaaS independente**, modular, multi-tenant, seguro, escalável e comercialmente sustentável, aplicável a empresas de portes e segmentos diferentes, e **independente do BImeta ERP**. O LabNet (gestão laboratorial) e o BImeta ERP são sistemas externos integráveis, nunca dependências do núcleo.

## 2. Objetivos

1. Colocar o ia.bimeta em operação, validar o potencial comercial e construir um negócio SaaS escalável.
2. Servir empresas com ou sem ERP, com atendimento humano, agentes de IA e fluxos determinísticos.
3. Priorizar escalabilidade empresarial e tecnológica, facilidade de implantação, segurança, experiência do usuário e menor dependência de serviços personalizados.

## 3. Visão empresarial (resumo)

Duas modalidades complementares, que compartilham infraestrutura, identidade, permissões, licenciamento, regras de negócio e dados autorizados, sem duplicar funcionalidades:

- **Standalone:** uso independente da plataforma.
- **Embedded:** uso integrado a ERPs, CRMs e outros sistemas, inclusive legados. O BImeta ERP é o primeiro integrador oficial e usa os mesmos contratos públicos dos terceiros.

Estratégia, licenciamento e comercialização: [ESTRATEGIA-EMPRESARIAL.md](ESTRATEGIA-EMPRESARIAL.md). O que ainda **não** está decidido (preços, faixas de licenciamento, cobrança) está lá marcado como pendência.

## 4. Visão tecnológica (resumo)

Monólito modular em .NET 10 (C#/ASP.NET Core), React/TypeScript e PostgreSQL; hospedagem API + Worker; módulos que só se comunicam por `Contracts`; um banco, esquemas e migrations por módulo; Inbox/Outbox para mensagens; BYOK (a IA é contratada pelo próprio tenant). Detalhes: [../ARCHITECTURE.md](../ARCHITECTURE.md), [architecture/BOUNDARIES.md](architecture/BOUNDARIES.md) e os ADRs.

## 5. Princípios fundamentais

Isolamento absoluto entre tenants; autorização efetiva no backend (menor privilégio); separação entre identidade, permissões e abrangência empresarial; o LLM interpreta e sugere, nunca executa operação sem validação; fatos transacionais vêm do sistema de origem; idempotência e concorrência seguras; auditoria e rastreabilidade; preservação de históricos; mecanismos determinísticos antes de IA quando forem mais seguros e econômicos; nada de complexidade nem de funcionalidade antecipada. Diretrizes aprovadas em 05/12/2026: **configuração simples por padrão, avançada quando necessário** ([ESTRATEGIA-EMPRESARIAL.md](ESTRATEGIA-EMPRESARIAL.md) §13) e **pragmatismo e proporcionalidade aos riscos** ([METODOLOGIA.md](METODOLOGIA.md) §10), sem reduzir severidade real nem garantias essenciais. A lista completa de regras técnicas está em [../CLAUDE.md](../CLAUDE.md).

## 6. Índice dos documentos oficiais (uma fonte por assunto)

| Documento | Caminho | Assunto oficial |
|---|---|---|
| Projeto mestre | `docs/PROJETO-MESTRE.md` | Este índice e a visão central |
| Estratégia empresarial | `docs/ESTRATEGIA-EMPRESARIAL.md` | Posicionamento, SaaS, Standalone/Embedded, licenciamento, comercialização |
| Regras de negócio | `docs/REGRAS-DE-NEGOCIO.md` | Regras empresariais aprovadas e sua situação de aprovação |
| Arquitetura | `ARCHITECTURE.md` (+ `docs/architecture/BOUNDARIES.md`, `CONVERSATION-LIFECYCLE.md`) | Arquitetura tecnológica |
| Roadmap | `docs/architecture/ROADMAP-ETAPAS.md` | As 13 etapas: escopo, dependências, critérios, status |
| Backlog | `docs/architecture/EMBEDDED-BACKLOG.md` | Pendências técnicas e funcionais (BL-xx) |
| Metodologia | `docs/METODOLOGIA.md` | Responsabilidades, processo, auditoria, homologação, commits |
| Histórico de decisões | `docs/HISTORICO-DECISOES.md` | Registro cronológico das decisões (DE, DG, ADR) |
| Status do projeto | `docs/STATUS-PROJETO.md` | Estado vigente e continuidade entre conversas |
| Instruções do implementador | `CLAUDE.md` | Regras permanentes do Claude Code |

**Decisões arquiteturais:** `docs/adr/` (0001 a 0044), preservadas integralmente. **Operação e homologação:** `docs/operations/` (roteiros, backup, implantação, validações por etapa). Relatórios de auditoria e pacotes do Embedded: `docs/architecture/EMBEDDED-*.md` (históricos).

**Continuidade:** [RESUMO-DE-CONTINUIDADE.md](RESUMO-DE-CONTINUIDADE.md) (resumo consolidado de 05/12/2026; complementar). **Situação (05/12/2026):** Etapa 06 tecnicamente validada e homologada, aguardando o commit definitivo; Etapa 07 não iniciada.

## 7. Como manter

- O [STATUS-PROJETO.md](STATUS-PROJETO.md) é atualizado ao final de cada etapa e antes de trocar de conversa de coordenação.
- Nenhuma decisão aprovada muda sem autorização expressa do responsável; mudança relevante de fronteira exige ADR.
- Nenhum documento oficial contém credenciais, tokens ou dados pessoais.
