# ia.bimeta — Estratégia empresarial

> **Criado em:** 30/11/2026. **Regra deste documento:** só consolida o que tem **evidência** (decisão do proprietário registrada, ADR aceito ou prompt aprovado). **Nada aqui inventa preços, faixas comerciais, condições de contratação ou regras de cobrança.** O que não tem evidência está na seção 12 como **pendência de recuperação ou ratificação**.
> Legenda de situação: **Aprovada** (decisão expressa documentada), **Planejada** (consta do roadmap, ainda não construída), **Pendente** (sem evidência localizada).
> Identificadores: ver [HISTORICO-DECISOES.md](HISTORICO-DECISOES.md). Visão geral: [PROJETO-MESTRE.md](PROJETO-MESTRE.md).

## 1. Posicionamento e objetivo (Aprovada)

Plataforma empresarial de IA, comunicação omnichannel, atendimento humano e automação, desenvolvida pela BImeta, concebida como produto **SaaS independente, modular, multi-tenant, seguro e escalável**, aplicável a empresas de diferentes portes e segmentos, **independente do BImeta ERP** (DE-GERAL-001; origem: prompts do responsável de 28/11 e 30/11/2026; ARCHITECTURE.md §1). O objetivo comercial declarado é **colocar em operação, validar o potencial comercial e construir um negócio SaaS escalável** (prompt da Etapa 06).

## 2. Público-alvo

Empresas de portes e segmentos variados, com ou sem ERP (Aprovada, no nível de princípio). O **primeiro caso de uso** é um laboratório que usa o LabNet (ARCHITECTURE.md §1), sem que o núcleo contenha domínio laboratorial. Segmentação mais fina, personas e priorização de mercado: **Pendente** (não localizada).

## 3. Diferenciais competitivos

Evidências nos documentos técnicos, não numa decisão comercial formal: um produto único com Standalone e Embedded; atendimento humano e IA no mesmo estado de conversa; BYOK; fluxos determinísticos antes de IA; isolamento multi-tenant e auditoria; menor dependência de serviço personalizado (meta de integração em um dia, ainda não comprovada). A redação comercial dos diferenciais: **Pendente de ratificação**.

## 4. Modelo SaaS (Aprovada, no nível de princípio)

Plataforma multi-tenant, com empresas (tenants) administradas pela BImeta (cadastro, primeiro administrador, limite e habilitação de usuários, suspensão: ADR 0043) e administração rotineira da estrutura, dos usuários e das configurações feita pelo **próprio tenant** (ADR 0042, ADR 0044). Hierarquia tenant → organização → unidade (opcional) → setor (opcional). A **plataforma BImeta é um ambiente administrativo separado** do ambiente dos tenants.

## 5. Standalone e Embedded (Aprovada: DE-E06-012)

Duas modalidades de utilização da mesma plataforma, que compartilham módulos, cadastros e mecanismos centrais, respeitadas as autorizações:

- **Standalone:** uso independente.
- **Embedded:** interface incorporada a ERPs, CRMs e outros sistemas (ADR 0039, 0041), com autenticação federada, sessões restritas ao contexto autenticado e a troca de organização no ERP estabelecendo novo contexto.

Duas **integrações independentes**, que o cliente pode usar uma ou ambas: (1) incorporação da interface em sistemas externos; (2) consultas autenticadas dos agentes a informações de sistemas externos (Etapa 11, priorizando APIs; **sem acesso irrestrito a bancos de clientes**; conectores locais para legados sem API só depois, conforme demanda comercial).

Apresentação Embedded: **tela principal integrada ao ERP** (prioritária), **painel lateral contextual** do cliente e **botão flutuante** (evolução posterior, que não bloqueia o lançamento).

## 6. Desenvolvedores e integradores (Aprovada, Planejada)

- **Portal ia.bimeta Developers** (Planejada, antes da Etapa 13): SDK JavaScript, documentação de autenticação, referência de APIs, guia de mapeamentos, sandbox, exemplos (ASP.NET WebForms/C#, ASP.NET Core, PHP, Java, Node.js, web moderno), diagnóstico de integração, orientação a parceiros. **Sem SDK independente por linguagem;** desktop por componentes web seguros com backend autenticado.
- **BImeta ERP é o primeiro integrador oficial**, com **exatamente os mesmos contratos públicos** dos terceiros: sem integração privilegiada e sem acesso direto ao banco do ia.bimeta.
- **Meta comercial:** integração Embedded básica em **um dia de trabalho**, registrada como **meta ainda não comprovada**, sujeita a validação prática.
- **Segurança de exposição:** configuração administrativa das conexões e política de origens planejadas; **CSP/`frame-ancestors` resolvido antes da exposição Embedded externa real**.

Fonte: ADR 0044 §8 e [ROADMAP-ETAPAS.md](architecture/ROADMAP-ETAPAS.md) ("Itens planejados antes da Etapa 13").

## 7. Licenciamento

**Aprovado e implementado (ADR 0042, Etapa 01; DE-E01):** o licenciamento é **centralizado no tenant**; **uma licença por pessoa por tenant**, independentemente do número de vínculos com organizações, unidades e setores (DE-E06-005); há **limite de usuários** e **habilitação de cadastro** definidos **só pela plataforma BImeta**; usuário `Active` e `Pending` com primeiro acesso vivo ocupam vaga; não há limite contratual de organizações, unidades ou setores nesta fase (DE-E06-002). **Complemento de 30/11/2026 (DE-E06-017, para a Etapa 07):** quando administradores locais passarem a cadastrar usuários na própria abrangência, o licenciamento **continua centralizado no tenant** e os limites comerciais contratados **não podem ser alterados localmente**.

**Atualização de 06/12/2026:** o mecanismo comercial do licenciamento (faixas progressivas cumulativas, tabelas versionadas, ampliação, redução programada, experimentação, cancelamento, "Meu licenciamento") foi registrado em DE-E07-014.1 a 014.17 ([ETAPA-07-USUARIOS-LICENCIAMENTO-ATENDIMENTO.md](operations/ETAPA-07-USUARIOS-LICENCIAMENTO-ATENDIMENTO.md) §4); **valores, faixas e planos reais não foram aprovados** (exemplos são ilustrativos) e a execução financeira fica na Etapa 12. O texto abaixo é o registro anterior, preservado.

**Pendente de recuperação (informação parcial, registro de 30/11/2026):** o responsável informou, em 30/11/2026, que existe uma decisão (numerada **14** entre as da Etapa 07) sobre **licenciamento progressivo cumulativo por faixas de quantidade de usuários**. **Nenhum conteúdo dela foi localizado** em documento, memória ou histórico do Claude Code: não se sabem faixas, valores, limites, unidade de cobrança nem regras de transição. O que está implementado hoje é **um único limite por tenant** (`max_users`), e **isso não equivale a essa decisão**. Ver [HISTORICO-DECISOES.md](HISTORICO-DECISOES.md) e [REGRAS-DE-NEGOCIO.md](REGRAS-DE-NEGOCIO.md) §10.

## 8. Modelo de comercialização

**Atualização de 06/12/2026:** o mecanismo (tabelas configuráveis pela BImeta, experimentação sem plano gratuito permanente, ampliação e cancelamento) está em DE-E07-014.x; os itens abaixo seguem **pendentes quanto aos valores e à política comercial reais**. **Pendente** (não localizado): planos, preços, faixas, condições de contratação, ciclo de cobrança, canais de venda, política de testes. Nada foi inventado.

## 9. Consumo de inteligência artificial

**Aprovado (princípio):** **BYOK**: a IA é contratada pelo tenant, sem fornecedor único nem credenciais no código (ARCHITECTURE.md §5; ADR 0017). Provedores suportados: OpenAI, Anthropic e Ollama (ADRs 0017 e Etapas 03 a 05). O tenant configura provedores, credenciais, modelo padrão e pode desativar a IA (Etapa 05).
**Planejada (Etapa 12):** consumo, custos e limites de IA, incluindo gestão financeira e reconciliação. **Pendente:** as regras comerciais (quem paga o consumo, repasse, limites contratuais, cobrança por uso).

## 10. Gestão financeira

**Planejada** na Etapa 12 (escopo no [ROADMAP-ETAPAS.md](architecture/ROADMAP-ETAPAS.md)); **a decisão empresarial da etapa deve ser tomada antes da implementação** (regra do processo em [METODOLOGIA.md](METODOLOGIA.md), seção "Antes de iniciar cada etapa"). Nenhuma regra financeira aprovada foi localizada.

## 11. Escalabilidade empresarial

Aprovada como princípio: uma instalação serve muitos tenants; cada tenant cresce em organizações, unidades e setores sem limite contratual nesta fase; compartilhamento seletivo de recursos (filas, canais, agentes, FAQ, documentos, fluxos, integrações) é preparado, não implementado por completo (DE-E06-007, DE-E06-011). Escalabilidade tecnológica (múltiplas instâncias, banco): [ARCHITECTURE.md](../ARCHITECTURE.md) e ADR 0033.

## 12. Pendências de recuperação ou ratificação (estratégia)

| Id | Assunto | O que falta |
|---|---|---|
| EST-P1 | Posicionamento e diferenciais comerciais | Redação ratificada pelo responsável |
| EST-P2 | Público-alvo e priorização | Segmentação e prioridade de mercado |
| EST-P3 | Licenciamento progressivo por faixas (DE-E07-014) | **Mecanismo registrado em 06/12/2026 (014.1 a 014.17); faltam faixas, valores e regras reais (PI-06).** Anterior: Todo o conteúdo: faixas, valores, regras |
| EST-P4 | Modelo de comercialização | Planos, preços, cobrança, contratação | **(06/12/2026: mecanismos de contratação definidos; planos, preços e política seguem pendentes)**
| EST-P5 | Consumo de IA e gestão financeira | Regras comerciais e financeiras da Etapa 12 |
| EST-P6 | Estratégia de lançamento comercial | Ordem de entrada em mercado, parceiros |

## 13. Diretriz: configuração inicial simplificada com personalização progressiva (aprovada em 05/12/2026; NÃO implementada)

Princípio: **simples por padrão, avançado quando necessário.** Requisitos aprovados:
- configuração inicial **automática**, baseada em **perfis padronizados**;
- permissões e habilitações iniciais **geradas conforme o perfil**;
- personalizações individuais **opcionais e posteriores**;
- unidades e setores configurados **somente quando necessários**;
- configurações avançadas disponíveis **sem dificultar o uso básico**;
- **uma única arquitetura** para empresas de todos os portes;
- preservação da segurança, do isolamento e das autorizações efetivas.

**Encaminhamento:** a simplificação da configuração de **usuários** será discutida e detalhada na **Etapa 07**, reaproveitando prioritariamente a arquitetura da Etapa 06 (perfis, permissões híbridas, vínculos restritivos, estrutura opcional). O princípio também orienta as configurações futuras de **agentes de IA, filas, canais, fluxos e integrações**. Nada foi implementado nesta data. As decisões empresariais que a Etapa 07 ainda precisa tomar estão em [RESUMO-DE-CONTINUIDADE.md](RESUMO-DE-CONTINUIDADE.md).

## 14. Gestão comercial do licenciamento antecipada para a Etapa 07 (decisão registrada em 06/12/2026; NÃO implementada)

A gestão comercial completa do licenciamento (tabelas, contratos, condições, ampliação, redução, experimentação, cancelamento, histórico, "Meu licenciamento" e permissões comerciais da BImeta) passa a ser da **Etapa 07**; **faturamento, cobrança, pagamentos, conciliação, inadimplência, consumo e limites de IA e apuração financeira definitiva permanecem na Etapa 12**. Fonte única do detalhe: [ETAPA-07-USUARIOS-LICENCIAMENTO-ATENDIMENTO.md](operations/ETAPA-07-USUARIOS-LICENCIAMENTO-ATENDIMENTO.md) §4. **Nenhuma tabela, valor ou prazo comercial foi aprovado**; os exemplos do documento da etapa são ilustrativos. Nada foi implementado. **Revisão 3 (06/12/2026):** aprovada a **alternativa A** (domínio comercial dentro do Identity; DE-E07-G01), a **redução programada bloqueada** se a ocupação superar o novo limite (G05) e o **bloqueio comercial preventivo** (G06); o financeiro continua na Etapa 12. Detalhe: ETAPA-07 §20.
