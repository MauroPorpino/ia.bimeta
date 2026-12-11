# Etapa 07 — Gestão de Usuários, Licenciamento e Operações de Atendimento

> ## SITUAÇÃO VIGENTE (11/12/2026, encerramento da Etapa 07.2A) — leia isto primeiro
>
> - **ATUALIZAÇÃO 11/12/2026 — ETAPA 07.2A ENCERRADA (Prompt 12; prevalece sobre todos os itens seguintes):** o proprietário **aprovou expressamente** a homologação funcional (evidências do plano §29), **aceitou o ADR 0045** e autorizou o **commit definitivo** na `feature/v1-embedded` (sem push, merge ou publicação). Resultado final: **7.528 testes aprovados, 0 falhas, 15 ignorados (BL-44)** (unitários 3.917, arquitetura 116, integração 2.785, frontend 710). Decisões **DE-E07-H01 a H24** implementadas; auditorias e reauditorias do Codex concluídas (parecer final favorável com ressalvas não impeditivas; R1 e R2 encerrados). Novo **BL-69** (nome do operador na auditoria comercial); preservados BL-25, BL-28, BL-44, BL-64 a BL-69 e L-2A-01. **Condição bloqueante de publicação em produção preservada** (plano §27.4). **Próximo passo: planejamento da Etapa 07.2B, NÃO iniciado — aguarda autorização** (resumo de continuidade no [plano §30](ETAPA-07-2A-PLANO-DETALHADO.md)).
> - **Onde estamos:** **Etapa 07.1 ENCERRADA em 09/12/2026** (B1, B2, B3 e DE-E07-A04), com aprovação expressa do proprietário e **commit definitivo** na branch `feature/v1-embedded` (sem push, sem merge). **Próxima etapa: 07.2 (07.2A, estrutura comercial), aguardando planejamento e autorização de início — não iniciada.** 07.3 a 07.7 não iniciadas.
> - **Como foi encerrada:** auditorias independentes aprovadas (reauditoria do Prompt 20 **FAVORÁVEL COM RESSALVAS NÃO IMPEDITIVAS**; E071-18-01/02 aprovados; E071-18-03 → BL-64); validação automatizada (Prompt 21); homologação assistida (Prompt 22); achados de interface **HOM-071-01 a 04 corrigidos** só no frontend (Prompt 23); **homologação funcional aprovada pelo proprietário** (Prompt 24). Registro: [PLANO §31](ETAPA-07-1-PLANO-DETALHADO.md).
> - **Resultados consolidados:** **7.416 aprovados** (unitários .NET 3.862; arquitetura 110; integração 2.745; frontend 699), **2 falhas intermitentes do BL-25** (não resolvidas) e **15 ignorados do BL-44**. Os resultados .NET são da versão anterior aos ajustes finais, que foram exclusivamente de frontend; o backend validado foi preservado.
> - **Decisões consolidadas (09/12/2026):** **Alternativa A** (o provisionamento pelo operador da plataforma fica fora da regra "só pessoa ativa" da associação organizacional); a **referência de associação é assinada (HMAC-SHA256), não cifrada**; com várias instâncias, a **mesma** `Identity:AssociationReferenceKey` deve ser configurada de forma **segura e compartilhada**; **BL-64** é condição de reavaliação antes da implantação multi-instância e da exposição pública.
> - **Backlog:** **encerrados** BL-38 (com DE-E06-017), BL-58, BL-63 e as parcelas da 07.1 do BL-60 e do BL-61. **Abertos:** BL-25, BL-28, BL-44, BL-64, BL-65, partes remanescentes do BL-60 e do BL-61, E07-01 a E07-09, R02-01 a R02-06 e G01 a G08 com seus gates; ressalvas não impeditivas preservadas (PLANO §29.5).
> - **ATUALIZAÇÃO 10/12/2026 (Prompt 03 da 07.2A — IMPLEMENTAÇÃO, prevalece sobre os itens seguintes):** o proprietário aprovou **DE-E07-H22** (permissões comerciais por padrão só para novos operadores; existentes só por aprovação expressa), **H23** (fuso comercial `Licensing:CommercialTimeZone`) e **H24** (mínimo contratual na versão) e autorizou a implementação integral da 07.2A. **Implementados B1 a B4 (T0 a T5), sem commit**: domínio `Licensing` no Identity, 3 migrations aditivas (gatilhos de imutabilidade, não sobreposição e histórico somente acréscimo; transição por restrição individual), rotas `/platform/commercial/*`, comando `commercial-access`, área Comercial no painel. Resultados: unitários 3.896, arquitetura 114, integração 2.771 aprovados + 2 falhas intermitentes em módulos não alterados (aprovadas em 3 reexecuções isoladas) + 15 ignorados (BL-44), frontend 706. ADR 0045 **Proposto**; homologação HOM-2A preparada e não executada. **A 07.2A NÃO está encerrada**: aguarda análise do ChatGPT e auditoria independente do Codex. Detalhes: [plano §25](ETAPA-07-2A-PLANO-DETALHADO.md).
> - **ATUALIZAÇÃO 09/12/2026 (Prompt 02 da 07.2A, revisão do planejamento; prevalece sobre o item seguinte):** aprovadas **DE-E07-H04 a H21**, que **decidem Q-2A-01 a 17 e T-2A-01**; plano revisado (rev. 2) em [ETAPA-07-2A-PLANO-DETALHADO.md](ETAPA-07-2A-PLANO-DETALHADO.md): exemplo aritmético corrigido (25→35 = acréscimo R$ 640,00, proporcional R$ 350,97; R$ 378,39 só para o acréscimo hipotético de R$ 690,00), imutabilidade integral, autoridade comercial sob concorrência, negociada distinta de desconto, condições em meses inteiros e sequência técnica T0–T5; testes TC-2A-01 a 74. **Ambiguidade remanescente: AMB-2A-01.** **07.2A NÃO iniciada; implementação NÃO autorizada**; sem commit (HEAD `a118b2d`).
> - **ATUALIZAÇÃO 09/12/2026 (Prompt 01 da 07.2A, só planejamento):** aprovadas **DE-E07-H01** (PA ratificada no escopo da 07.2A), **H02** (precisão monetária, Half Up) e **H03** (blocos B1 a B4, sem efeito operacional), registradas no §22; plano em [ETAPA-07-2A-PLANO-DETALHADO.md](ETAPA-07-2A-PLANO-DETALHADO.md), com **Q-2A-01 a 17 e T-2A-01 pendentes**. **07.2A NÃO iniciada; implementação NÃO autorizada**; sem commit.
> - **Para iniciar a 07.2A (PROPOSTAS §13.2):** ratificar a **PA**; aprovar **formato monetário e arredondamento**; plano detalhado aprovado; sem valores reais no código (PI-06 como fixture sintética). A 07.2B exige ainda a **PB**, as correções **E07-01 a E07-03** e o ensaio **E07-08**. Resumo para o planejamento: [PLANO §31.4](ETAPA-07-1-PLANO-DETALHADO.md).
> - **Manifestos:** de referência `manifesto-etapa07-1-ajustes-interface.txt` (1.685 arquivos, preservado); o final do encerramento está em `C:\Projetos\ferramentas\homologacao-etapa07-1\`.
> - **O que abaixo é histórico:** as seções posteriores a este bloco preservam o registro cronológico e as decisões; em caso de divergência, **prevalece este bloco**.


> **Natureza:** documento complementar de referência da Etapa 07 (fonte única do **detalhe** das decisões reconstruídas e do planejamento preliminar; os documentos oficiais apontam para cá). **Criado em 06/12/2026**, na consolidação documental autorizada pelo proprietário (Prompt 01 da Etapa 07).
> **Complemento (Prompt 02, 06/12/2026):** propostas arquiteturais PA, PB e PC (não aceitas), fórmulas de SLA, plano revisado 07.1 a 07.7 (com 07.2A/07.2B), matrizes de travas e dependências, cenários de falha e riscos em [ETAPA-07-PROPOSTAS-ARQUITETURAIS.md](ETAPA-07-PROPOSTAS-ARQUITETURAIS.md). **Onde houver divergência de detalhe, prevalece o complemento** para os temas D-01, D-02, D-05, D-06, D-07, D-08 e SLA; a seção 13 abaixo é o plano **preliminar** anterior.
> **Revisão 2 (06/12/2026, após a auditoria independente 01 do Codex, achados E07-01 a E07-09):** ajustes **exclusivamente documentais** nas propostas arquiteturais, na definição de SLA (§9.1), no tratamento do backlog (§12) e no plano (§13); detalhe e matriz dos achados no complemento ([ETAPA-07-PROPOSTAS-ARQUITETURAIS.md](ETAPA-07-PROPOSTAS-ARQUITETURAIS.md) §19) e resumo na §19 abaixo. **Os defeitos E07-01 e E07-02 do código atual continuam pendentes de correção de código e de testes.** Nada foi promovido a ADR aceito.
> **Revisão 3 (06/12/2026, Prompt 03):** registradas as **oito decisões aprovadas em 06/12/2026** (DE-E07-G01 a G08; §20 abaixo), o **bloqueio comercial preventivo**, a matriz atualizada dos achados e a preparação da 07.1 (complemento §5.10 e §20 a §22). **Diretrizes ratificadas não equivalem à aprovação técnica definitiva; nenhum ADR foi aceito; E07-01 e E07-02 seguem sendo defeitos do código; implementação não iniciada.**
> **Revisão 4 (06/12/2026, Prompt 04):** registrada a **Auditoria 02** do Codex (parecer A, adequação geral: **desfavorável**; parecer B, preparação da 07.1: **favorável com ressalvas não impeditivas**) e os seis achados **R02-01 a R02-06** (4 P1 destinados à 07.2B e às 07.4/07.5; 2 P2 já corrigidos na documentação), em [ETAPA-07-PROPOSTAS-ARQUITETURAIS.md](ETAPA-07-PROPOSTAS-ARQUITETURAIS.md) §23. **Plano detalhado da 07.1** em [ETAPA-07-1-PLANO-DETALHADO.md](ETAPA-07-1-PLANO-DETALHADO.md). **G01 a G08 preservados**; localização do gate composto **pendente para a 07.2B**; **a implementação da 07.1 continua NÃO AUTORIZADA**; nenhum ADR promovido e nenhum achado encerrado.
> **Situação da etapa (06/12/2026): NÃO INICIADA no código.** Esta rodada é **somente documental**: nenhuma funcionalidade, teste, migration, dado, commit ou push. A implementação depende de **nova autorização expressa do proprietário** (seção 17).
> **Denominação aprovada:** *Gestão de Usuários, Licenciamento e Operações de Atendimento* (antes: "Atendentes, filas e supervisão"). A numeração das 13 etapas **não muda**.
> **Documentos relacionados:** [ROADMAP-ETAPAS.md](../architecture/ROADMAP-ETAPAS.md) · [HISTORICO-DECISOES.md](../HISTORICO-DECISOES.md) §4 · [REGRAS-DE-NEGOCIO.md](../REGRAS-DE-NEGOCIO.md) · [ESTRATEGIA-EMPRESARIAL.md](../ESTRATEGIA-EMPRESARIAL.md) §7, §8, §13 · [EMBEDDED-BACKLOG.md](../architecture/EMBEDDED-BACKLOG.md) · ADR 0042, 0043, 0044 · [BOUNDARIES.md](../architecture/BOUNDARIES.md).

## 1. Autorização, escopo e limites desta rodada

O proprietário encerrou, em 06/12/2026, a discussão empresarial ordinária da Etapa 07 e autorizou **exclusivamente**: inspeção do repositório e da documentação; consolidação das decisões; atualização dos documentos oficiais; identificação de componentes reaproveitáveis, dependências, divergências, riscos e lacunas; planejamento técnico preliminar. **Não está autorizada a implementação.** Este documento **não** promove nenhuma proposta técnica a ADR aceito.

## 2. Origem e classificação das decisões (como ler este documento)

**Evidência comum:** as decisões foram discutidas nas conversas de coordenação do ChatGPT em 05 e 06/12/2026 (**inacessíveis a esta sessão: não consultadas, não verificadas por mim**) e transmitidas pelo proprietário no *Prompt 01 da Etapa 07* (06/12/2026), que é a evidência localizada. Em 06/12/2026 o proprietário também **autorizou antecipadamente** as recomendações operacionais restantes, posteriormente apresentadas pelo coordenador, dentro do escopo da Etapa 07.

| Código | Classificação | Significado |
|---|---|---|
| **AI** | Aprovada individualmente | Discutida e aprovada de forma específica pelo proprietário (data indicada no registro) |
| **AA** | Abrangida pela aprovação antecipada de 06/12/2026 | Recomendação operacional apresentada pelo coordenador e coberta pela autorização antecipada (inclusive a proposta imediatamente anterior, no caso da DE-E07-C07) |
| **ER** | Exemplo ilustrativo | Não é decisão nem parâmetro comercial |
| **RT** | Recomendação técnica (desta consolidação) | **Não aprovada**; sujeita a aprovação e, se for o caso, a ADR |
| **PI** | Pendência de identificação ou ratificação | Falta definição ou confirmação |

**Identificadores.** As 14 decisões originais da Etapa 07 (DE-E07-001 a 014) continuam **registradas como lacuna histórica** em [HISTORICO-DECISOES.md](../HISTORICO-DECISOES.md) §4; **o conteúdo de DE-E07-001 a 013 e a correspondência dos identificadores originais com o que segue continuam sem comprovação**, e **nenhuma delas é declarada recuperada**. Para **não colidir** com a numeração numérica existente, as decisões **reconstruídas em dezembro de 2026** recebem: **`DE-E07-A01` a `A03`** (Bloco A, usuários), **`DE-E07-014.1` a `014.17`** (Bloco B, desdobramentos da DE-E07-014, na nomenclatura das aprovações do ChatGPT), **`DE-E07-C01` a `C10`** (atendimento), **`DE-E07-D01` a `D03`** (supervisão, indicadores e SLA) e **`DE-E07-E01` e `E02`** (integração). Os sufixos alfabéticos identificam a **reconstrução de dezembro/2026**; se uma delas corresponder a um identificador original, a equivalência será registrada **só com prova**, sem renumerar (DG-003).

**Campos por decisão (DG-003; METODOLOGIA §7).** Todas pertencem à **Etapa 07**. Cada registro traz: *descrição*, *regras decorrentes e restrições*, *exceções*, *dependências*, *classificação/data de aprovação*, *situação* e *evidência*. Quando um campo for comum, vale o cabeçalho de cada bloco. **Situação de todas as decisões deste documento: "Aprovada — não implementada"** (salvo indicação), porque aprovação empresarial não é conclusão técnica e o código **não** é evidência de aprovação.

---

## 3. BLOCO A — Gestão de usuários

*Evidência:* Prompt 01 (06/12/2026). *Classe:* **AI, 05/12/2026.** *Dependências comuns:* ADR 0042 (vagas, política, permissões híbridas, elevação, último administrador), ADR 0044 (vínculos restritivos), DE-E06-005/006/017, BL-38, BL-58, BL-60, BL-61.

### DE-E07-A01 — Cadastro simplificado
- **Descrição.** Cadastro inicial com **nome, e-mail e perfil**; permissões iniciais determinadas **automaticamente pelo perfil**.
- **Regras.** Organização única autorizada → selecionada automaticamente; várias → seleção da abrangência. Unidades e setores **opcionais**. Configurações avançadas disponíveis durante ou após o cadastro. **Nenhuma ampliação da autoridade** de quem cadastra. Reaproveitar identidade, permissões e segurança existentes.
- **Relação.** Concretiza a diretriz de configuração simplificada ([ESTRATEGIA-EMPRESARIAL.md](../ESTRATEGIA-EMPRESARIAL.md) §13), antes "não implementada".
- **Situação.** Aprovada — não implementada.

### DE-E07-A02 — Perfis e permissões
- **Descrição.** Preservar os **quatro perfis** (Administrador, Supervisor, Atendente, Usuário). Modelo **híbrido**: perfil inicial + concessões individuais + restrições individuais, **prevalecendo as restrições**. Perfis distintos por organização, conforme a arquitetura existente.
- **Regras.** **Sem perfis personalizados** nesta etapa. O Supervisor tem, por padrão, autorizações de **supervisão**, sem autorização operacional automática. **Uma licença por pessoa no tenant**, independentemente de perfis, organizações ou funções.
- **Relação.** Confirma DE-E01-005 e DE-E06-005/006; mudar permissões padrão de perfil continua sendo mudança de segurança que exige ADR (ADR 0042 §9).
- **Situação.** Aprovada — não implementada (confirma o vigente; o novo é o perfil distinto por organização, a verificar contra o código).

### DE-E07-A03 — Administração descentralizada de usuários
- **Descrição.** Administradores autorizados admitem e gerenciam usuários **dentro da sua autoridade empresarial**, **sem** aprovação obrigatória de administrador superior. **Cadastro, concessões e vínculos restritivos em uma única operação transacional.** Licenciamento centralizado no tenant. Complementa **DE-E06-017** e o **BL-38**.
- **Regras.** Administradores locais não extrapolam suas permissões. **Alterar dados pessoais globais ou desativar globalmente** exige autoridade sobre **todos os vínculos relevantes**. **Revogação de acesso local** preserva os demais acessos válidos. Impedir autopromoção e elevação indevida. Preservar confirmações sensíveis, motivos predefinidos, auditoria e concorrência segura (ETAPA-06 §19–§20).
- **Restrição provisória vigente até a implementação:** administrador restrito por vínculo **não** cadastra usuário na organização onde é restrito (BL-38).
- **Situação.** Aprovada — **programada, não implementada**; o BL-38 **não é encerrado** por este registro.

### DE-E07-A04 — Associação descentralizada de usuários existentes por e-mail completo
- **Etapa.** 07 (subetapa 07.1; complementa DE-E07-A03 e DE-E06-017). **Data da aprovação:** 08/12/2026 (alternativa B aprovada expressamente pelo proprietário após as alternativas A — preservar a restrição —, B — localização por e-mail completo — e C — solicitação e aceite pelo usuário —; autorização da implementação no Prompt 17).
- **Descrição.** Um administrador autorizado pode associar um usuário **existente no mesmo tenant** à organização sob sua responsabilidade informando o **e-mail completo**, mesmo que esse usuário ainda não esteja na sua abrangência ordinária de consulta.
- **Regras.** Localização **exclusivamente por e-mail completo** (normalização oficial); **proibida** pesquisa parcial, prefixo e listagem de usuários inacessíveis; **isolamento absoluto entre tenants**; **divulgação mínima** (só o necessário à associação); associação **limitada à organização de destino autorizada**; perfil, permissões e vínculos limitados à **autoridade efetiva** do responsável; **preservação dos acessos anteriores**; uma pessoa, um cadastro e **uma licença por tenant**; **nenhuma vaga adicional**; sem aprovação superior obrigatória quando a autoridade basta; **confirmação explícita, motivo predefinido e auditoria**; proteção contra consultas abusivas; credenciais, sessões e dados pessoais globais preservados.
- **Restrições e exceções.** A autorização de **localizar** não é autorização para **consultar** nem administrar o usuário, nem para operações globais; **não** amplia a visibilidade geral de usuários do tenant (`GET /users` e o detalhe permanecem como estão); a localização **não** antecipa a autorização da associação (o backend a exige de novo); a associação **não** reativa, renova token, readmite nem altera a situação cadastral. Situações não definidas pela regra existente (inativo, pendente, expirado, cancelado) preservam a regra de cada uma; ambiguidade relevante é registrada e encaminhada.
- **Dependências.** DE-E07-A03, DE-E06-017, DE-E07-A01/A02, ADR 0042 e 0044, BL-38, TC-12, HF-04.
- **Complemento de 09/12/2026 (ratificação do proprietário; sem decisão nova):** **somente usuários ativos** podem receber uma **primeira associação** a outra organização, em **qualquer** contrato do backend; a pessoa associada deve ser **a identidade confirmada** pelo administrador (referência assinada validada pelo servidor, com o mesmo e-mail sob a trava). Manutenção de concessão existente, admissão inicial, reativação e readmissão são outros processos e não mudam. Registro: PLANO §28.
- **Status.** Aprovada em 08/12/2026; **implementação autorizada (Prompt 17) — implementada no working tree, aguardando auditoria independente**; sem homologação.

---

## 4. BLOCO B — Gestão comercial e licenciamento (DE-E07-014 e desdobramentos)

*Evidência:* Prompt 01 (06/12/2026), na nomenclatura das aprovações do ChatGPT. *Classe:* **aprovadas nas conversas de coordenação de 05–06/12/2026; o prompt não discrimina, desdobramento a desdobramento, se a aprovação foi individual ou antecipada — **corrigido em 06/12/2026 (Prompt 02): aprovadas individualmente (PI-05 encerrada).** *Dependências comuns:* ADR 0042 §2–§4 (vagas, política, trava), ADR 0043 §4–§5 (limite pela plataforma, suspensão), BL-28, Etapa 12.

**DE-E07-014 (decisão-mãe).** O registro anterior ("Parcialmente recuperada: só o tema") fica **preservado como histórico**. Com os 17 desdobramentos abaixo o **conteúdo comercial do licenciamento progressivo** passa a estar **registrado**; **não** significa que as demais DE-E07-001 a 013 foram recuperadas, **nem** aprova tabela comercial alguma (014.2). Situação: **Aprovada (conteúdo reconstruído em 06/12/2026) — não implementada.**

**Regra transversal de valores:** **nenhum valor, faixa, prazo ou quantidade comercial é codificado**; tudo é **configuração da BImeta** (014.2, 014.4, 014.9). Os valores nos exemplos são **ER**.

| Id | Decisão (resumo fiel) | Regras e restrições principais | Dependências / relação |
|---|---|---|---|
| **014.1** Licenças contratadas | Cobrança pela **quantidade contratada**, independentemente da ocupação; **uma licença por usuário no tenant**; controle centralizado | Preservar a semântica de ocupação (ativos + pendentes com primeiro acesso válido); sem licenciamento por organização, unidade, setor ou equipe; desativar libera vaga **sem reduzir** o contrato; administradores operacionais não alteram limites comerciais | ADR 0042 §2; DE-E06-005 |
| **014.2** Progressivo cumulativo | **Preço marginal por faixas**: cada parcela pelo preço unitário da sua faixa | **ER** (tabela de 7 faixas de R$ 99 a R$ 39; 25 licenças = R$ 2.075,00, conferido: 5×99 + 5×89 + 10×79 + 5×69). **Não é tabela comercial aprovada; não codificar valores** | DE-E07-014.4 |
| **014.3** Gestão comercial na Etapa 07 | Antecipa para a 07 a **gestão comercial completa** do licenciamento | **Permanecem na Etapa 12:** faturamento, cobrança e recebimentos, meios de pagamento, conciliação, inadimplência, consumo/custos/limites financeiros de IA, apuração financeira definitiva, créditos/débitos/restituições. **Roadmap atualizado** | ROADMAP; Etapa 12 |
| **014.4** Tabelas comerciais | Várias tabelas configuráveis pela BImeta; **tabela padrão** para novas contratações; faixas, limites e valores configuráveis | Faixas **sem lacunas nem sobreposições**; última faixa **sem limite superior** possível; contrato vinculado a **tabela e versão**; histórico preservado; **alterar tabela não altera contratos existentes** | 014.5, 014.10 |
| **014.5** Vigência e reajustes | Tabelas **versionadas**; preços das versões usadas **imutáveis**; reajustes individuais, coletivos ou programados | Respeitar condições contratuais e especiais; **simulação do impacto antes** da confirmação; auditoria e confirmação expressa; **sem reajuste retroativo ordinário**; **sem indexação automática complexa** | 014.6, 014.10 |
| **014.6** Condições especiais | Desconto **percentual**, desconto em **valor fixo** ou **mensalidade negociada** | **Uma única condição ativa por vez, sem acumulação**; vigência determinada ou indeterminada; encerramento programado; auditoria; **sem valores negativos**; mensalidade negociada exige **revisão expressa** em ampliação/redução; **sem cupons, campanhas ou comissões** | 014.7, 014.8 |
| **014.7** Ampliação | Pela BImeta ou por **responsável comercial autorizado do tenant**; **autocontratação** conforme política habilitada pela BImeta (limite máximo opcional; casos que exijam aprovação) | Mostrar a **nova mensalidade** antes; **aceitação expressa**; disponibilização **imediata**; **alteração contratual e limite de licenças na mesma operação transacional**; proteção contra concorrência e duplicidade; preservar condições aplicáveis; mensalidade negociada exige revisão pela BImeta; **cadastrar excedente não contrata automaticamente** | **Diverge do ADR 0042 §3 / DE-E01-003** (ver seção 10, D-01) |
| **014.8** Redução | **Programada** para o próximo período contratual elegível | Respeitar mínimo contratual e ocupação; depois de programada, **limitar admissões e reativações ao teto futuro**; contrato vigente até a efetivação; **cancelável** antes; **revalidar transacionalmente**; **nunca desativar usuários automaticamente**; mensalidade negociada exige revisão; confirmação e auditoria | 014.13, ADR 0042 §4 |
| **014.9** Experimentação gratuita | Período e **quantidade de licenças configuráveis** pela BImeta; prorrogação autorizada; **sem cartão de crédito** | Gratuidade especial autorizada, inclusive integral; **sem plano gratuito permanente público**; **sem conversão automática** para pago (conversão por aceitação expressa); preservar usuários, configurações e históricos conforme retenção; aviso de vencimento e **suspensão operacional** sem contratação/prorrogação; **BYOK e custos de terceiros preservados**, sem presumir gratuidade de serviços externos. 30 dias e 5 licenças = **ER** | 014.15 |
| **014.10** Histórico contratual | Histórico estruturado e **versionado**; consulta por **data de referência** | Registrar quantidade, tabela, versão, preços, descontos, mensalidade, vigência, responsável, motivo e aceitação; preservar alterações programadas, canceladas, encerradas e efetivadas; **correções por novos registros auditáveis**, sem sobrescrever; reaproveitar a auditoria; preparar dados da Etapa 12; **sem gestão jurídica de documentos nem assinatura digital** | Audit; Etapa 12 |
| **014.11** Visibilidade pelo cliente | Seção **Meu licenciamento** (Standalone); **duas permissões** (consultar / gerenciar licenciamento comercial), ambas no nível do **tenant** | Administradores locais autorizados consultam **vagas** para a gestão operacional, **sem preços nem condições**; o administrador geral do tenant recebe inicialmente as permissões previstas, **respeitando concessão, restrição e autoridade**; **sem ampliar silenciosamente privilégios de usuários legados**; consulta de composição da mensalidade, histórico, descontos, alterações futuras e operações de ampliação/redução; avisos (ocupação, reajuste, vencimento, descontos, alterações), inicialmente **na plataforma** | ADR 0042 §5–§6 |
| **014.12** Permissões comerciais da BImeta | Permissões **separadas**: consulta comercial, gestão de **tabelas**, **contratos**, **descontos**, **reajustes**, **experimentação**, **autocontratação** e consulta de **auditoria comercial** | Reaproveitar o sistema de permissões; **sem cadastros paralelos nem perfis fixos obrigatórios**; **sem** limites percentuais individuais de desconto, hierarquias comerciais ou aprovações complexas; **não dão acesso às conversas privadas dos clientes**; preservar **BL-28** e as restrições de exposição pública | ADR 0043; BL-28 |
| **014.13** Alterações conflitantes | Mostrar **alterações pendentes** antes de contratação conflitante; **resolução expressa** | Não cancelar silenciosamente; **cancelar redução + ampliar atomicamente**; falha preserva a situação anterior; manter alterações independentes compatíveis; auditar tudo | 014.7, 014.8 |
| **014.14** Clientes existentes | **Transição progressiva** | Preservar tenants, usuários, configurações, permissões e limites, **inclusive tenants legados sem limite** (ADR 0042, "sem linha = ilimitada"); **nenhuma cobrança ou contrato automático**; regularização individual pela BImeta; **autocontratação bloqueada antes da regularização**; novos tenants de clientes **exigem situação comercial definida**; **situação comercial separada da operacional**; dev/demonstração/treinamento/sandbox podem ter gratuidade autorizada; **a administração interna da plataforma não é sujeita ao licenciamento de clientes**; **sem mecanismo paralelo de vagas** | ADR 0042 (compatibilidade); ADR 0043 §1 |
| **014.15** Vencimento da experimentação | **Suspende a operação** no vencimento | Acesso comercial restrito a usuários autenticados **e especificamente autorizados**; contratação direta se a política permitir; prorrogação pela BImeta; **não contratar abaixo da ocupação**; restabelecer **só quando todas as condições forem satisfeitas**; **não remover suspensões administrativas ou de segurança independentes**; bloquear recursos operacionais em **APIs, Standalone e Embedded**; **não reprocessar** o que foi bloqueado | ADR 0043 §5 (D-02) |
| **014.16** Cancelamento | Pela BImeta ou responsável comercial autorizado; **encerramento programado** ao fim do período elegível | Respeitar condições contratuais; desistência antes da efetivação; **motivo predefinido, com opção de não informar**; **sem contato obrigatório com vendedor**; tratar alterações futuras conflitantes; suspender a operação quando efetivado; preservar históricos e dados; **não excluir dados ou usuários automaticamente**; nova contratação permitida; **não restaura preços ou descontos antigos**; efeitos financeiros na Etapa 12. **Prazos de retenção após o encerramento: definição própria pendente** (PI-04) | RETENCAO-DE-DADOS.md |
| **014.17** Cobrança proporcional | Na ampliação, **proporcionalidade aos dias restantes**, **incluindo o dia da disponibilização** | Aplicar descontos e condições vigentes; várias ampliações sem duplicidade; **mostrar o acréscimo proporcional e a nova mensalidade antes**; reduções e cancelamentos **sem restituição proporcional ordinária** (ressalvadas obrigações legais/contratuais); **simulação** na Etapa 07, **apuração definitiva na Etapa 12**. **ER:** 25→35 licenças em 15/01, acréscimo mensal de R$ 690,00, 17 dias de 31 = **R$ 378,39** (conferido: 690×17/31 = 378,387) | Etapa 12 |

> **Nota de esclarecimento (09/12/2026, Prompt 02 da 07.2A; o texto das decisões acima não foi alterado):** os exemplos de 014.2 e 014.17 são **independentes**. Combinados com a tabela ilustrativa (1–5 a 99; 6–10 a 89; 11–20 a 79; 21–30 a 69; 31–50 a 59), 25 licenças = R$ 2.075,00 e **35 licenças = R$ 2.715,00**, logo o acréscimo de 25→35 é **R$ 640,00** e o proporcional de 17 dias em mês de 31 é **R$ 350,97**. O valor **R$ 378,39** só vale para o acréscimo **hipotético** de R$ 690,00. Todos são **ER**, não preços. Detalhe: [ETAPA-07-2A-PLANO-DETALHADO.md](ETAPA-07-2A-PLANO-DETALHADO.md) §6.6.

---

## 5. BLOCO C — Operações de atendimento

*Evidência:* Prompt 01 (06/12/2026). *Classe:* **C01 a C06: AI; C07: aprovada na autorização antecipada de 06/12/2026, incluindo a proposta imediatamente anterior; C08 a C10: AA.** *Dependências comuns:* ADR 0044, DE-E06-001 a 023, BL-32, BL-33, BL-34, BL-47, BL-48, CONVERSATION-LIFECYCLE.md.

| Id | Decisão (resumo fiel) | Regras e restrições principais |
|---|---|---|
| **C01** Atendentes | **Habilitação operacional de um usuário existente** | Perfil Atendente recebe por padrão; Administrador, Supervisor e Usuário podem ser habilitados; **sem cadastro paralelo nem licença adicional**; separar **habilitação, permissões, abrangência, participação em filas e disponibilidade**; revogar preserva históricos e **não revoga silenciosamente permissões**. *Atenção terminológica:* "habilitação" aqui **não** é a "habilitação do cadastro" da ADR 0042 §3 (ver D-04) |
| **C02** Equipes | **Opcionais**; vínculo direto atendente→fila permitido | Usuário em várias equipes; equipe atende várias filas; fila recebe várias equipes; **exclusivas ou compartilhadas**; supervisores opcionais e múltiplos; participação **não amplia permissões**; desativação sem excluir histórico; sem licença adicional |
| **C03** Filas | Múltiplas filas configuráveis | **Fila geral** criada na configuração inicial do atendimento humano, **sem alterar filas existentes**; unidade, setor e equipe opcionais; vínculos diretos e indiretos **sem duplicar participação**; relacionamentos configuráveis entre canais, filas, agentes, atendentes e supervisores; **uma única fila operacional atual por sessão**, histórico de movimentações; fila ativa pode manter pendentes sem atendentes; **fila inativa não recebe entradas**; respeita bloqueios empresariais; sem custo por fila |
| **C04** Abrangência de filas e equipes | Quatro modalidades: **exclusiva de contexto**, **organizacional**, **compartilhada seletivamente**, **global do tenant** (inclui estruturas futuras elegíveis) | Separar **propriedade administrativa** de **abrangência operacional**; reaproveitar Etapa 06; **nunca atravessa tenants**; participação não concede autorização empresarial; contexto desativado segue bloqueado; organização responsável inativa não impede contextos compartilhados elegíveis; administrar compartilhamento com responsável inativa exige autoridade no tenant; considerar abrangência anterior e resultante; administrador local só na sua autoridade; **setor ligado direto à organização, sem unidade**; preservar contexto e histórico; **sem reprocessar** o bloqueado após reativação; desativar equipe elimina a contribuição indireta e preserva vínculos diretos válidos |
| **C05** Distribuição | Métodos **por fila**: livre escolha manual; atribuição manual por supervisor autorizado; **circular (Round Robin)**; **menor carga proporcional** | **Padrão de novas filas: menor carga**; configurações existentes preservadas até alteração autorizada; atribuição exige **elegibilidade, autorização, abrangência, participação, presença, disponibilidade e capacidade**; sem elegível → **pendente**; reavaliar pendências automáticas em disponibilidade, liberação de capacidade, mudança de participação, abertura de horário e recuperação técnica, sem violar bloqueios; **sem atribuição duplicada ou excedente concorrente**; **IA não seleciona atendentes** |
| **C06** Disponibilidade e horários | Situações: **Disponível, Em pausa, Indisponível, Desconectado**; "capacidade atingida" e "horário encerrado" são **condições calculadas** | Disponibilidade inicial **exige confirmação**; controle manual; **pausas com motivos predefinidos**; horário da fila **padrão 24 h, todos os dias**, com horários semanais, intervalos, feriados e exceções opcionais; jornada individual opcional; **fuso do contexto operacional**; **presença compartilhada** entre as sessões do usuário no tenant; tolerância configurável a interrupções breves; após desconexão definitiva, **nova confirmação**. **Fora do horário:** pendente por padrão; redirecionamento autorizado; **IA quando configurada e compatível com o estado da sessão**; comunicação de indisponibilidade conforme o canal; **não devolve à IA** atendimento humano em andamento; atendente fora do horário conclui, responde, encerra ou transfere o existente, **sem assumir novos**; **sem controle de ponto ou folha** |
| **C07** Capacidade simultânea | **Padrão: 5 atendimentos por usuário** (padrão por tenant, personalizável) | Limites opcionais individuais **por fila**; limite **global compartilhado** entre filas, organizações, canais e dispositivos; distribuição pelo **menor percentual de ocupação**, desempate circular; conta **todos os atendimentos humanos atribuídos** (inclusive aguardando cliente ou informação interna); **não conta pendências sem atendente**; libera só após encerramento, transferência efetivada ou retorno efetivo à IA; reduzir preserva os existentes e bloqueia novos excedentes; **supervisor não ignora informalmente** os limites; alteração formal só por autoridade administrativa; integridade transacional, concorrência e auditoria |
| **C08** Prioridades | **Urgente, Alta, Normal (padrão), Baixa** | Distribuição por prioridade e ordem de entrada na mesma prioridade; alteração autorizada ou por **regras determinísticas**; histórico; sinalizar **espera excessiva**; **não contorna** segurança, capacidade ou bloqueios. Coexiste com DE-E06-022 (prioridade manual bloqueada em contexto inativo) |
| **C09** Transferências | Entre atendentes, filas, equipes (por intermédio das filas), setores, unidades e organizações **do mesmo tenant**; retorno à IA conforme regras existentes | Histórico; registrar origem, destino, responsável, instante e motivo; validar destino, origem, abrangência, autoridade e capacidade; **transacional**, falha preserva o anterior; sem acesso indevido a histórico de outro contexto; **nunca entre tenants** |
| **C10** Recuperação operacional | Pausa, fim de expediente ou desconexão **não encerram** atendimentos | Sinalizar atendimentos de usuários desconectados/indisponíveis por tempo prolongado; **usuário desativado** perde acesso e seus atendimentos ficam disponíveis para **recuperação autorizada**; perda de autorização bloqueia e sinaliza; desativar equipe exige reavaliação dos vínculos efetivos; desativar fila bloqueia entradas e disponibiliza tratamento das pendências; redistribuição **individual ou em lote**, retorno à fila ou transferência autorizada; **mostrar antes os itens afetados**; confirmação; resultados individuais registrados; idempotência. **Preserva integralmente DE-E06-019 a 023 e os bloqueios estruturais:** recuperação de contexto bloqueado segue **manual**; **nenhuma exceção** que permita transferir, responder, encerrar ou operar a partir de contexto inativo. Se alguma recuperação exigir revisar isso, **registrar a divergência para decisão expressa** (D-03) |

---

## 6. BLOCO D — Supervisão, indicadores e SLA

*Evidência:* Prompt 01. *Classe:* **AA.** *Dependências:* DE-E06 (`QueueSupervise`), BL-47, BL-48.

- **DE-E07-D01 Supervisão.** O supervisor consulta, **dentro da abrangência autorizada**, filas, atendimentos, conversas, disponibilidade, capacidade e indicadores. **Permissões adicionais** (separadas) para: atribuir, alterar prioridade, transferir, redistribuir em lote, operar diretamente, modificar configurações administrativas. A participação em fila **continua restringindo a supervisão às filas autorizadas** (regra da Etapa 06).
- **DE-E07-D02 Indicadores.** Painel com atualização automática: pendentes; atendimento humano e por IA; encerrados; **primeira resposta humana**; espera média; atendimento médio; resolução total; taxa de transferência; ocupação; cumprimento de SLA; atendimentos que **precisam de recuperação**. **Sessões contadas sem duplicidade** por vínculos múltiplos; **autorização e abrangência aplicadas também às agregações e contagens**.
- **DE-E07-D03 SLA.** **Opcional**, por **fila e prioridade**, em horas corridas ou horários operacionais. **Primeira resposta humana** medida a partir da **solicitação de atendimento humano**; **resposta da IA não é primeira resposta humana**; transferências preservam tempos e histórico; **não reiniciar indevidamente**. **Fórmulas, denominadores, intervalos, reaberturas e critérios de medição: pendentes** (ver seção 9; propostas de definição são **RT**).

## 7. BLOCO E — Integração operacional

*Evidência:* Prompt 01. *Classe:* **AA.**

- **DE-E07-E01 Transição humano ↔ IA.** Conversation Engine continua **autoridade do estado**; o ContactCenter administra políticas e **solicita** transições. **Mesma sessão**; registrar motivo, resumo, pendências e estado do fluxo; contexto autorizado ao atendente; **sem respostas autônomas concorrentes** com humano responsável; assistência privada da IA permitida; retorno autorizado à IA; invalidar respostas obsoletas; impedir duplicidade; registrar mudança de responsabilidade; preservar cancelamento e concorrência existentes. **Não antecipa a gestão avançada de múltiplos agentes (Etapa 09).**
- **DE-E07-E02 Standalone e Embedded.** Backend, identidade, dados, licenciamento e regras **comuns**; respeitar limitações das sessões Embedded; **continuidade autorizada** do atendimento entre modalidades; **nenhuma sessão ou licença duplicada**; revogação e restrições por contexto preservadas; **BImeta ERP usa os mesmos contratos públicos** dos integradores; **sem acesso privilegiado ao banco**; sem exposição pública autorizada.

---

## 8. Matriz de rastreabilidade das decisões

| Decisão | Classe | Dependências diretas | Documentos que a registram (fonte única do detalhe = este) |
|---|---|---|---|
| DE-E07-A01 | AI (05/12) | DE-E06-017; ESTRATEGIA §13; ADR 0042 | HISTORICO §4.1; REGRAS §6A; ESTRATEGIA §13 |
| DE-E07-A02 | AI (05/12) | ADR 0042 §5–§6; DE-E06-005/006 | idem |
| DE-E07-A03 | AI (05/12) | DE-E06-017; BL-38; BL-58 | idem; BACKLOG BL-38 |
| DE-E07-A04 | AI (08/12) | DE-E07-A03; DE-E06-017; HF-04 | ETAPA-07 §3 (A04); REGRAS §6A; HISTORICO; PLANO §27 |
| DE-E07-014.1 a 014.17 | **AI** (aprovadas individualmente; PI-05 encerrada) | ADR 0042/0043; Etapa 12 | HISTORICO §4.1; REGRAS §6A; ESTRATEGIA §7–§8; ROADMAP (07, 12) |
| DE-E07-C01 a C06 | AI | DE-E06; BL-32/33/34/47/48 | HISTORICO §4.1; REGRAS §6A; ROADMAP |
| DE-E07-C07 | Antecipada (inclui a proposta anterior) | C05, C06 | idem |
| DE-E07-C08 a C10 | AA | DE-E06-019 a 023; BL-35 | idem |
| DE-E07-D01 a D03 | AA | `QueueSupervise` (Etapa 06) | idem |
| DE-E07-E01, E02 | AA | ADR 0007; CONVERSATION-LIFECYCLE; ADR 0039–0041 | idem |

---

## 9. Pendências de identificação, ratificação e definição (PI)

| Id | Pendência | Observação |
|---|---|---|
| PI-01 | **DE-E07-001 a 013 originais** | Conteúdo e correspondência com os identificadores reconstruídos **sem comprovação**; permanecem como lacuna histórica (HISTORICO §4). Não declaradas recuperadas |
| PI-02 | **SLA (DE-E07-D03):** fórmulas, denominadores, intervalos, reaberturas, critérios de medição | Propostas na seção 9.1 são **RT** |
| PI-03 | **Parâmetros operacionais:** catálogo de **motivos de pausa**, **tolerância** de desconexão breve, limiares de "período prolongado" e de **espera excessiva**, precedência entre capacidade padrão, individual, por fila e global, nomes das permissões de supervisão/gestão | Nenhum valor foi aprovado além do padrão de **5** atendimentos (C07) e do horário padrão 24 h (C06) |
| PI-04 | **Retenção após o encerramento contratual** (014.16) | Definição própria, sujeita às regras vigentes ([RETENCAO-DE-DADOS.md](RETENCAO-DE-DADOS.md)) |
| PI-05 | **Classe da aprovação dos desdobramentos 014.x** | **ENCERRADA (Prompt 02, 06/12/2026): aprovadas individualmente.** Identificadores e datas preservados |
| PI-06 | **Parâmetros comerciais reais** (tabelas, faixas, valores, prazo e licenças da experimentação, política e teto de autocontratação, antecedência de avisos) | **Nenhum aprovado**; só o mecanismo. EST-P3/P4 seguem pendentes quanto a valores e planos |
| PI-07 | **Quem é o "responsável comercial autorizado do tenant"** e o catálogo de permissões comerciais (014.11/014.12) | Definir nomes e escopos sem criar perfil fixo |
| PI-08 | **Como marcar ambientes de desenvolvimento, demonstração, treinamento e sandbox** (014.14) | Hoje o `provision` conhece o tipo de ambiente apenas para atendentes (ADR 0042 §3); atributo comercial a definir |

### 9.1. Proposta (RT, não aprovada) de definição das medidas de SLA e dos indicadores

> **Revisão 2 (06/12/2026; auditoria independente 01, E07-09):** o texto completo e corrigido está em [ETAPA-07-PROPOSTAS-ARQUITETURAIS.md](ETAPA-07-PROPOSTAS-ARQUITETURAIS.md) §12 e **prevalece** sobre o resumo abaixo. Mudanças: **primeira resposta e resolução são metas independentes** (resposta humana dentro do prazo **não** vira "violada" porque o ciclo segue aberto); a **coorte** de medição é o período em que a meta foi **decidida** (sem recontagem); **registro, aceitação pelo canal, entrega e falha ou resultado incerto** são fatos separados. **Fórmulas e o significado de `T1` continuam propostas pendentes de aprovação (PI-02, PI-13).** O ajuste pertence à 07.6 e **não bloqueia** as subetapas anteriores.

- **Primeira resposta humana** = instante da primeira mensagem **de saída humana** na sessão (proposta: **registrada** no Conversations) − instante da **solicitação de atendimento humano**. IA, mensagens automáticas e notas internas **não contam**.
- **Espera** = atribuição − entrada na fila, por passagem; média sobre itens atribuídos no período; pendentes entram à parte (idade corrente).
- **Atendimento** = encerramento − primeira atribuição; **resolução total** = encerramento − solicitação de atendimento humano (soma transferências).
- **Taxa de transferência** = sessões com ≥ 1 transferência ÷ sessões atendidas por humano no período.
- **Ocupação** = atendimentos atribuídos ÷ capacidade efetiva (instantânea; média por intervalo).
- **Cumprimento do SLA, por meta** (primeira resposta e resolução, **independentes**) = metas **cumpridas** ÷ metas **decididas no período** (cumpridas + violadas) com SLA aplicável; sem SLA e em andamento ficam **fora**. Em SLA por horário operacional, o relógio **só corre dentro do horário**.
- **Reabertura / nova solicitação** inicia **novo ciclo** de medição ligado à mesma sessão; **transferência não reinicia**.
- **Período (coorte):** cada meta é contada **uma vez**, no período do seu **instante de decisão** (T1, encerramento ou vencimento do prazo); volumes pelo de entrada. Contagem **sem duplicidade** por sessão.

## 10. Divergências e questões que exigem decisão expressa

| Id | Divergência / questão | Evidência | Encaminhamento proposto |
|---|---|---|---|
| **D-01** | **Autocontratação (014.7)** × ADR 0042 §3 / DE-E01-003 ("limite só pela plataforma; o tenant apenas consulta") e o teste que enumera as rotas do tenant garantindo que nenhuma altera o limite | ADR 0042 §3; ADR 0043 §4 | Exige **ADR novo (emenda do §3)**; o teste será ajustado de forma deliberada, só para a rota comercial com permissão e política habilitada. **Não aprovado** |
| **D-02** | **Suspensão comercial (014.15)** × suspensão única `Suspended` (ADR 0043 §5): é preciso **não remover suspensões independentes** | `tenancy.tenant_status_changes`; `ITenantOperationGate` (falha fechada) | Modelar **causas independentes** de bloqueio; definir a semântica do gate para "contratação restrita"; ADR |
| **D-03** | **Recuperação (C10)** × DE-E06-019 a 023: transferir/redistribuir a partir de contexto inativo continua bloqueado na **origem** (R4-01) | ADR 0044 §14–§16 | Sem divergência **se** o lote relatar cada item bloqueado como tal (sem forçar). **Confirmar** que itens de contexto inativo ficam pendentes até a reativação manual. Nenhuma exceção proposta |
| **D-04** | **Terminologia:** "habilitação" = habilitação do **cadastro** (ADR 0042 §3) × habilitação como **atendente** (C01) | ADR 0042; `tenant_user_policies` | Adotar nomes distintos no código e na interface (ex.: *cadastro habilitado* × *habilitado para atendimento*) |
| **D-05** | **Onde persistir contratos e tabelas comerciais**; a **ampliação exige contrato + limite na mesma transação** (014.7) | Não há aresta Identity→ContactCenter; `tenant_user_policies` está no Identity e é lida na mesma transação da admissão (ADR 0042 §3) | **RT:** estender o **Identity** (novas tabelas no seu esquema, mesma trava `UserAdmissionLock`) com administração pelo host/Platform; módulo `Licensing` só se vigência e histórico independentes forem necessários. Módulo novo exige **ADR e aresta na matriz** |
| **D-06** | **Distribuição automática (C05)** × modelo atual **por demanda** (`claim-next`; sem Round Robin nem menor carga; atribuição manual) | `QueueItemService`; nenhuma ocorrência de Round Robin ou menor carga no backend | Mudança relevante do ContactCenter (**empurrar** a atribuição pelo Worker, com idempotência e `StateVersion`); **ADR** |
| **D-07** | **Equipes (C02):** não existe entidade de equipe; "equipe" é a lista de membros da fila (`queue_memberships`) | `queue_memberships` (Agent/Supervisor) | Nova entidade e abrangência (C04); migration aditiva |
| **D-08** | **Capacidade (C07):** hoje só `MaxItemsPerAgent` **por fila**; sem limite por usuário nem global | `service_queues.MaxItemsPerAgent` | Novo modelo; definir precedência (PI-03) |
| **D-09** | **Roadmap:** escopo das Etapas 07 e 12 mudou (gestão comercial antecipada) | ROADMAP, linhas 07 e 12 | **Atualizado** nesta rodada |
| **D-10** | **STATUS-PROJETO §1** dizia que a Etapa 06 não estava commitada (HEAD `b44796c`) | `git log`: HEAD `f11f314`, push feito | **Corrigido** nesta rodada |
| **D-11** | **Setor sem unidade** nos módulos de atendimento (BL-33) é pré-requisito de C03/C04 | `departments.BusinessUnitId` nulo só no Tenancy | Tratar no início da 07.3 |
| **D-12** | **"Uma única fila operacional atual por sessão" (C03)** | **Verificada na leitura (Prompt 02):** índice único `ux_queue_items_active_session` em `(tenant_id, session_id)` com `status <> 3`, válido entre filas (`QueueItemConfigurations.cs:119`; migration `20261028185413`). **Sem teste executado nesta rodada** | Provar por teste na 07.3 |

## 11. Reaproveitamento e lacunas (levantamento somente leitura, 06/12/2026)

**Reaproveitável (existe e atende ou quase):**
- **Identity:** vagas e ocupação (`UserAdmissionGuard`, `UserAdminStore.GetSeatUsageAsync`); trava por tenant (`RunExclusiveAsync`, `pg_advisory_xact_lock`); admissão (`UserAdminService.AdmitAsync`, pendente + token de 24 h); perfis (`Role`, `RolePermissions`); permissões híbridas (`UserPermissionOverride`, `EffectivePermissions`); vínculos restritivos (`UserStructureLink`, `UserStructureLinkService`); elevação (`RequireRoleAssignableAsync`, `RequireGrantReachAsync`, `RevalidateAdmissionAuthorityAsync`); último administrador; motivos predefinidos (`SensitiveOperation`); outbox de auditoria atômica (`audit_outbox`).
- **Plataforma:** rotas `/platform` (limite, cadastro, suspensão, operadores, auditoria), visão geral de vagas, papel `PlatformCommercial` (hoje só consulta e cota), histórico de status do tenant.
- **ContactCenter:** `service_queues` (horário, fuso, fora do horário, sem atendente, prioridade padrão, versão), `queue_memberships`, `queue_items`, `queue_item_history`, `queue_operations` (idempotência), `routing_rules`, `queue_schedule_windows`, `queue_closures`, `agent_presences`, supervisão por `QueueSupervise` e `QueueAccess`.
- **Conversations:** `TransitionHandlingMode`, `TransferSession`, `RaiseSessionAttention`, `StateVersion`, histórico de transições e de transferências, gate `StructureNotOperational`.
- **Tenancy:** setor direto na organização, abrangência (`department_coverages`, `AllTenant`), épocas, travas estruturais.
- **Frontend:** `UsuariosConfig`, `NovoUsuario`, `UsuarioDetalhe`, `PermissoesDoUsuario`, `UsoDeUsuarios`, `VinculosDoUsuario`, `motivos.ts`, `QueuePanel`, telas da plataforma (`EmpresaDetalhe`).

**Ainda não existe (confirmado por busca no código):** contrato, tabela de preços, faixas, versão, condição especial, experimentação, redução/ampliação programada, "Meu licenciamento"; permissões comerciais; **BL-38** (cadastro local transacional com vínculos); equipe; distribuição automática (Round Robin e menor carga); capacidade por usuário e global; presença com expiração e confirmação (só Disponível/Pausado; heartbeat não confirmado); jornada individual; SLA e espera excessiva; painel e indicadores; redistribuição em lote; telas de gestão de filas/equipes e de supervisão (**não confirmadas**: a busca por nome não retornou). **Pontos não verificados:** efeito de `RaiseSessionAttention` na fila; expiração de presença; unicidade de item aberto por sessão.

## 12. Tratamento proposto das pendências do backlog

Nenhum item é encerrado ou reclassificado nesta rodada; a coluna indica a proposta de destino **para aprovação**. **Revisão 2:** a reconciliação detalhada, com o critério de encerramento de cada item, está no complemento (§14); **nenhum item é encerrado por alteração documental**.

| Item | Proposta | Subetapa |
|---|---|---|
| **BL-38** / DE-E06-017 | Implementar (DE-E07-A03) | 07.1 |
| **BL-58** (revalidar autorização sob a trava na revogação de sessões) | Incluir (mesma família da A03) | 07.1 |
| **BL-60** (auditoria direta posterior ao commit) | Incluir nas operações de usuário tocadas | 07.1 |
| **BL-61** (melhorias de interface; tela de auditoria de usuários) | Incluir o que a 07.1 tocar | 07.1 |
| **BL-33** (restante: distribuição; setor sem unidade; propriedade do setor compartilhado) | Incluir | 07.3 e 07.4 |
| **BL-34** (restante: restrição por vínculo nos demais módulos) | Incluir nos módulos de atendimento tocados; o restante segue módulo a módulo | 07.3 |
| **BL-32** (entrada pendente e sessões sem turno) | Incluir (recuperação operacional) | 07.5 |
| **BL-35** (turno já admitido volta a esperar) | Candidato (cancelar o turno do contexto bloqueado) | 07.5 |
| **BL-47** (situação por organização atendida na tela de setores) | Candidato | 07.3 |
| **BL-48** (`coverage` permanente tratado como suspensão) | Candidato | 07.3 ou 07.5 |
| Redistribuição em lote de usuário desativado | Incluir (C10) | 07.5 |
| Indicador consolidado de pendentes | Incluir (D02) | 07.6 |
| **BL-28** (2FA da plataforma antes da exposição pública) | **Não incluir**; **requisito antes da exposição pública**, mais crítico com as permissões comerciais (014.12) | — |
| **BL-63** (verificação operacional do Worker) | **Item do roteiro de homologação**, reforçado pelos novos serviços do Worker (despachante e agendador de licenciamento) | 07.7 |
| BL-59, BL-62, BL-44, BL-25, BL-43, BL-50 a BL-57 | **Não incluir** automaticamente; acompanhar | — |

## 13. Planejamento técnico preliminar (RT — nada aprovado)

**Ordem recomendada:** 07.1 → 07.2 → 07.3 → 07.4 → 07.5 → 07.6 → 07.7, com duas ressalvas técnicas fundamentadas: **(a)** a 07.2 só deve começar depois que a 07.1 fixar a admissão transacional, porque ampliação, redução e experimentação usam a **mesma trava** (`UserAdmissionLock`) e o mesmo guarda de admissão; **(b)** a 07.2 é a maior e pode ser **dividida** em **07.2a** (modelo, versionamento, simulação, visualização e histórico, sem alterar o limite) e **07.2b** (ampliação, redução, cancelamento, experimentação, suspensão e autocontratação). A 07.3 depende do BL-33 (setor sem unidade nos módulos de atendimento) como **primeiro passo**. A 07.2 e a 07.3 **não têm dependência técnica entre si** e podem ser reordenadas se o proprietário priorizar o atendimento. **Revisão 2:** as definições necessárias antes da 07.1 e as correções de código obrigatórias antes de cada subetapa estão no complemento §13.4; a matriz E07-01 a E07-09, no complemento §19.

### 07.1 — Usuários e administração descentralizada (A01 a A03)
- **Reaproveita:** guarda de admissão, trava, perfis, permissões híbridas, vínculos, elevação, último administrador, motivos, outbox; telas de usuário.
- **Lacunas:** `AdmitAsync` sem unidade/setor; permissão específica de cadastro local; delegação dentro da própria abrangência; seleção automática de organização única; revogação local × global; perfil distinto por organização (**a verificar**).
- **Módulos:** Identity (Core/Infrastructure/Presentation), Tenancy (leitura de estrutura via Contracts), frontend. **Persistência:** provavelmente nenhuma tabela nova; possível permissão nova no catálogo.
- **Dependências:** nenhuma anterior. **Riscos:** elevação de privilégio e janela com a organização inteira; trava e ordem de travas; autoridade que muda durante a operação (BL-58).
- **Aceitação:** administrador restrito admite usuário **apenas** dentro da própria abrangência, numa única transação, sem janela ampla; nenhuma autopromoção; revogação local preserva acessos; desativação global exige autoridade sobre todos os vínculos.
- **Testes:** PostgreSQL real (seção 16); regressão de ADR 0042/0044. **Auditoria:** completa (segurança/concorrência), reauditoria direcionada. **Homologação:** roteiro de usuários com administrador local e com administrador do tenant.

### 07.2 — Gestão comercial e licenciamento (014.1 a 014.17)
- **Reaproveita:** `tenant_user_policies`, trava, rotas `/platform`, visão geral de vagas, histórico de status, auditoria.
- **Lacunas:** todo o domínio comercial; permissões comerciais; "Meu licenciamento"; suspensão por causa independente; simulação e proporcionalidade; legados sem limite.
- **Módulos:** Identity (**RT** D-05), host/Platform, frontend (plataforma e cliente), Tenancy/gate (D-02). **Persistência:** tabelas novas (tabelas comerciais, versões, contratos, histórico, condições, alterações programadas, experimentação); migrations aditivas com revisão e rollback.
- **Dependências:** 07.1; **ADR** (D-01, D-02, D-05). **Riscos:** concorrência de ampliação/redução; **cobrar ou bloquear indevidamente**; valores codificados; migração de legados; exposição de preços a quem não deve.
- **Aceitação:** contratar, reduzir, cancelar e simular sem desativar usuário nem alterar o histórico; legados intactos; autocontratação só com política; **nenhum valor comercial fixo no código**.
- **Testes:** seção 16; testes de aritmética (marginal, proporcional, arredondamento definido). **Auditoria:** completa (financeiro/segurança/concorrência), reauditoria direcionada. **Homologação:** roteiro comercial com tabela de teste sintética.

### 07.3 — Atendentes, equipes, filas e abrangência (C01 a C04)
- **Reaproveita:** `service_queues`, `queue_memberships`, abrangência da Etapa 06, `QueueAccess`, telas de fila.
- **Lacunas:** habilitação de atendente (D-04); **equipe** (D-07); fila geral automática; setor sem unidade em ContactCenter/Conversations/Channels (D-11); abrangência de fila/equipe; telas de gestão; BL-47/48.
- **Módulos:** ContactCenter, Identity (habilitação), Tenancy (leitura), Conversations/Channels (setor sem unidade), frontend. **Persistência:** equipes, vínculos equipe↔fila e equipe↔usuário, abrangência de fila/equipe, atributo de habilitação; migrations aditivas.
- **Dependências:** 07.1; BL-33. **Riscos:** vazamento entre contextos; participação virar permissão; duplicidade de vínculo direto e indireto.
- **Aceitação:** vínculos diretos e indiretos sem duplicar; abrangência respeitada; contexto inativo bloqueado; fila geral só na configuração inicial. **Testes:** isolamento e abrangência com PostgreSQL real. **Auditoria:** direcionada à autorização e ao isolamento. **Homologação:** roteiro de filas e equipes.

### 07.4 — Distribuição, disponibilidade, horários e capacidade (C05 a C07)
- **Reaproveita:** `queue_operations` (idempotência), `agent_presences`, `queue_schedule_windows`, `queue_closures`, fuso e fora do horário da fila, `MaxItemsPerAgent`, `claim-next`.
- **Lacunas:** Round Robin e menor carga (D-06); capacidade por usuário, por fila e global (D-08); presença compartilhada com confirmação e tolerância; jornada individual; reavaliação de pendências.
- **Módulos:** ContactCenter, Worker (reavaliação), Conversations (atribuição). **Persistência:** capacidade, estado de presença, jornada, cursor circular; aditiva.
- **Dependências:** 07.3; **ADR** (D-06). **Riscos:** **atribuição duplicada ou excedente concorrente**, starvation, relógio, várias instâncias do Worker.
- **Aceitação:** nenhuma atribuição acima da capacidade sob concorrência; sem elegível, pendente; reavaliação nos eventos previstos. **Testes:** seção 16. **Auditoria:** completa (concorrência), reauditoria direcionada. **Homologação:** roteiro de distribuição e disponibilidade.

### 07.5 — Prioridades, transferências e recuperação (C08 a C10)
- **Reaproveita:** `queue_item_history`, `TransferSession`, `Release`, `ReturnToAi`, `SetPriority`, `RaiseSessionAttention`, gate estrutural, `queue_operations`.
- **Lacunas:** prioridade determinística e espera excessiva; transferência entre equipes/setores/unidades/organizações com validação de capacidade; redistribuição em lote com prévia, confirmação e resultado por item; sinalização de recuperação; BL-32, BL-35, BL-48.
- **Módulos:** ContactCenter, Conversations, frontend. **Persistência:** lote e resultados por item; aditiva.
- **Dependências:** 07.4; D-03. **Riscos:** furar o bloqueio estrutural; duplicidade no lote; item parcial.
- **Aceitação:** itens de contexto inativo relatados como bloqueados, nunca forçados; lote idempotente; falha preserva o anterior. **Testes:** seção 16. **Auditoria:** completa (efeitos colaterais e bloqueios). **Homologação:** roteiro de recuperação.

### 07.6 — Supervisão, indicadores e SLA (D01 a D03)
- **Reaproveita:** `QueueSupervise`, `QueueAccess`, `queue_item_history` como fonte de tempos, painel de fila.
- **Lacunas:** painel e endpoints de métricas; SLA; definição de fórmulas (PI-02); permissões adicionais de supervisão; telas.
- **Módulos:** ContactCenter, frontend. **Persistência:** configuração de SLA; instantes necessários às medidas (a confirmar se o histórico atual basta).
- **Dependências:** 07.4 e 07.5. **Riscos:** agregação que vaza entre filas e contextos; dupla contagem; custo de consulta. **Aceitação:** contagens e tempos coerentes com os eventos, sem duplicidade e restritos à abrangência. **Testes:** seção 16 (item 15). **Auditoria:** direcionada (isolamento e correção das medidas). **Homologação:** roteiro do painel.

### 07.7 — Integração, pendências e validação completa (E01, E02)
- **Reaproveita:** ADR 0007 e CONVERSATION-LIFECYCLE, contratos Embedded (ADR 0039 a 0041).
- **Escopo:** transição humano↔IA com a nova atribuição; continuidade Standalone↔Embedded sem sessão ou licença duplicada; fechamento das pendências aprovadas; **validação completa em uma única rodada** sobre a versão estabilizada (METODOLOGIA §10); documentação e homologação. **Auditoria:** final proporcional; **homologação manual e automatizada**.

## 14. Riscos e dependências transversais

1. **Atomicidade comercial** (D-05): contrato + limite na mesma transação com a trava de admissão; falha parcial não pode liberar nem bloquear indevidamente.
2. **Autoridade que muda durante a operação** (BL-58): revalidar sob a trava em todas as operações novas de usuário e de licenciamento.
3. **Distribuição concorrente** em várias instâncias: idempotência, `StateVersion`, ordem de travas e guardas de banco compartilhado.
4. **Bloqueios da Etapa 06** (DE-E06-019 a 023): nenhuma exceção silenciosa em recuperação, transferência e prioridade.
5. **Valores comerciais** jamais no código; exposição de preços só a quem tem permissão.
6. **Legados:** nenhum tenant existente muda de situação por efeito da migração.
7. **Tamanho:** a etapa soma duas áreas grandes (comercial e atendimento); a divisão em subetapas e as auditorias proporcionais existem para evitar o retorno repetido ao Codex.
8. **Fora do escopo e não ampliado:** voz, múltiplos agentes (Etapa 09), financeiro (Etapa 12), SDK e kit Embedded.

## 15. Critérios gerais de aceitação, testes e auditoria

- **Aceitação:** cada decisão implementada tem teste que a prova; isolamento por tenant e abrangência; autorização efetiva no backend; idempotência e concorrência; histórico preservado; auditoria atômica com a operação; compatibilidade Standalone/Embedded e multi-instância; nenhum valor comercial fixo.
- **Testes:** unitários e de arquitetura (regra negativa não pode passar com conjunto vazio); integração com **PostgreSQL real** para concorrência, travas e isolamento; frontend; **fixtures sintéticas**, sem credenciais reais.
- **Auditoria proporcional (METODOLOGIA §10):** **alta** (auditoria independente completa + reauditoria direcionada) para 07.1, 07.2, 07.4 e 07.5; **média** (auditoria direcionada) para 07.3 e 07.6; **validação completa final** em rodada única na 07.7. A severidade real não é reduzida.
- **Homologação:** roteiros por subetapa com ambiente sintético; homologação manual e automatizada; encerramento só com relatório, análise, auditoria sem P0/P1, homologação aprovada pelo proprietário e **commit com autorização expressa** (METODOLOGIA §3).

## 16. Cenários de teste com PostgreSQL real (elaborados; **não implementados**)

1. **Admissão concorrente** no último lugar disponível: exatamente um sucesso; o outro recebe recusa de vaga.
2. **Admissão × ampliação/redução concorrentes:** serializam pela trava; nenhuma ocupação acima do limite vigente.
3. **Cadastro local transacional** com falha após o usuário: nada fica gravado (sem janela com a organização inteira).
4. **Contratação concorrente** (duas ampliações simultâneas): ambas aplicadas sem duplicidade; mensalidade e limite consistentes.
5. **Redução programada × ampliação conflitante:** exige resolução expressa; cancelamento + ampliação atômicos; falha preserva a situação anterior.
6. **Teto futuro:** depois de programada a redução, admissão e reativação acima do teto são recusadas; usuários existentes intactos.
7. **Tabela versionada:** alterar a tabela não modifica contratos existentes; faixas sem lacuna e sem sobreposição.
8. **Proporcionalidade:** 25→35 em 15/01 (ER) = R$ 378,39 *(nota de 09/12/2026: R$ 378,39 só com o acréscimo hipotético de R$ 690,00; com a tabela ilustrativa de 014.2 o acréscimo é R$ 640,00 e o proporcional R$ 350,97 — ver a nota após a tabela do §4)*; várias ampliações sem duplicidade (arredondamento a definir).
9. **Vencimento da experimentação:** suspensão operacional em API, Standalone e Embedded; suspensão administrativa independente **não** é removida na restauração.
10. **Autoridade que muda durante a operação:** revogação de permissão entre a leitura e a trava derruba a operação (BL-58).
11. **Distribuição concorrente:** vários atendentes e instâncias; nunca duas atribuições do mesmo item nem acima da capacidade (individual, por fila e global).
12. **Limite global × por fila:** atendente em duas filas respeita o menor limite efetivo.
13. **Transferência × revogação de permissão** e × desativação do destino: operação recusada, origem preservada.
14. **Desativação e recuperação de estruturas:** itens de contexto inativo relatados como bloqueados; reativação não reprocessa; lote idempotente.
15. **Isolamento de indicadores:** agregações respeitam tenant, abrangência e fila; sessão com vínculos múltiplos contada uma vez.
16. **Continuidade Standalone ↔ Embedded:** mesma sessão e mesma licença; revogação do acesso embutido não afeta o outro canal.
17. **Transição humano ↔ IA:** resposta obsoleta da IA rejeitada após assunção humana; sem duplicidade.
18. **Legados:** tenant sem política segue ilimitado e sem contrato após as migrations.

## 17. Restrições desta rodada e próximo passo

Nesta rodada **não** foram: alterado código ou teste; executada migration ou alteração de dados; feita chamada a provedor pago, WhatsApp ou ERP; feito commit, push, merge, rebase ou reset; alterada a branch principal; publicado nada externamente; promovida qualquer proposta a ADR aceito. **Próximo passo:** aguardar a **nova autorização expressa do proprietário** para iniciar a implementação; antes, decidir os itens D-01 a D-08 e PI-02 a PI-08 que a subetapa escolhida exigir.

## 18. Complemento do Prompt 02 (06/12/2026)

- **PI-05 encerrada:** DE-E07-014.1 a 014.17 são **aprovadas individualmente** (datas e identificadores preservados; DE-E07-001 a 013 seguem não recuperadas).
- **D-12 verificada** (índice único; sem teste executado).
- **Divergências novas** (detalhe no complemento): **D-13** (ContactCenter/Conversations não consultam o gate de tenant **no ponto de efetivação**; o reconciliador do ContactCenter conclui operações sob suspensão; **defeito atual pendente de correção de código e de testes**, complemento §5.8 e §5.9), **D-14** (`Tenant.Suspend()`/`Reactivate()` legados sem motivo e sem `reactivated_at`), **D-15** (contratos EF separados; não foi encontrado mecanismo de transação compartilhada), **D-16** (suspensão comercial exige acesso restrito de usuários autorizados, hoje suspensão = login inválido).
- **Pendências novas:** **PI-09** (redução com ocupação acima do alvo), **PI-10** (supervisor respeita capacidade; **reclassificada na revisão 2**: decisão já aprovada em C07), **PI-11** (reconciliador × gate de tenant; **subsumida** pelo ponto de efetivação), **PI-12** (Alt. A × B de PA), **PI-13** (fonte da primeira resposta humana).
- **Plano revisado:** 07.1; **07.2A** (estrutura comercial); **07.2B** (operações comerciais); 07.3; 07.4; 07.5; 07.6; 07.7 — critérios de entrada e saída e auditorias intermediárias em [ETAPA-07-PROPOSTAS-ARQUITETURAIS.md](ETAPA-07-PROPOSTAS-ARQUITETURAIS.md) §13. **A fronteira comercial (PA) e a migração de suspensos (PB) devem ser planejadas e ratificadas antes de codificar a 07.1.**

## 19. Revisão 2 (06/12/2026) — ajustes após a auditoria independente 01 (E07-01 a E07-09)

- **Natureza.** Ajuste **exclusivamente documental**, concentrado neste documento e no complemento ([ETAPA-07-PROPOSTAS-ARQUITETURAIS.md](ETAPA-07-PROPOSTAS-ARQUITETURAIS.md)); matriz dos achados com seção, pendência de código, teste futuro e gate no complemento §19.1. **Uma correção documental não significa defeito de código resolvido.**
- **Defeitos do código atual ainda pendentes (leitura estática; não testados):** **E07-01** (o ponto de efetivação do Conversations e o reconciliador do ContactCenter não consultam o gate de tenant) e **E07-02** (`CapabilityExecutionService` só consulta o gate estrutural). Correções **obrigatórias antes de ativar a suspensão comercial automática (07.2B)**; **não bloqueiam a 07.1**.
- **Propostas ajustadas (não aceitas):** ordenação e obrigação durável Identity→Tenancy, **sem promessa de atraso máximo** (E07-03); sessão comercial restrita persistente, por lista permitida (E07-04); elegibilidade de itens antigos pela origem do pedido (E07-05); autorização pelo contexto efetivo do recurso, **sem afirmar vazamento atual** (E07-06); matriz de travas por fase real, distinguindo inversão documental demonstrada de deadlock não comprovado (E07-07); migração e rollback das causas sem descartar causas ou histórico (E07-08); primeira resposta × resolução e coorte de medição (E07-09, só 07.6).
- **PA e 07.1.** Alternativa A mantida como **recomendação técnica a aprovar** (PI-12); requisitos adicionais da PA e a fundação da 07.1 (cadastro, concessões, vínculos e auditoria atômicos; autoridade anterior e resultante; vagas; último administrador; revogação local) no complemento §4.8.
- **Pendências.** Novas: **PI-14** (ordenação do gate no ponto de efetivação), **PI-15** (reabilitação explícita de itens antigos). **PI-10 reclassificada** (o supervisor respeitar a capacidade é decisão já aprovada, C07; resta mudança de comportamento do código). **PI-11 subsumida** pelo ponto de efetivação. **PI-13 ampliada** (significado de T1). **A ressalva temporal do ADR 0044 (§16.3, item 5) permanece**, não resolvida.
- **07.1.** Critérios objetivos de liberação no complemento §19.3; **não** exigem resolver SLA nem aprovar preços reais. **Nada foi iniciado**; aguarda a reauditoria pontual do Codex e a autorização expressa do proprietário.

## 20. Decisões aprovadas em 06/12/2026 após a auditoria independente 01 (DE-E07-G01 a G08; Prompt 03)

**Evidência.** Aprovação expressa do proprietário, registrada no *Prompt 03 da Etapa 07* (06/12/2026), a evidência localizada; a discussão ocorreu em conversa de coordenação do ChatGPT, **inacessível a esta sessão e não verificada por mim**. **Identificadores:** o sufixo **`G`** (de "após a auditoria 01") não colide com `A`, `C`, `D`, `E` nem com `014.x`. **Classes:** *diretriz arquitetural ratificada* (a ratificação **não** equivale à aprovação técnica definitiva do detalhamento, que aguarda a reauditoria do Codex) e *decisão empresarial aprovada*. **Situação de todas: aprovada/ratificada, não implementada.** **Nenhum ADR foi promovido a Aceito.**

| Id | Pendência / achado | Classe | Decisão e condições | Dependências |
|---|---|---|---|---|
| **G01** | **PI-12 encerrada** | Diretriz arquitetural | **Alternativa A:** domínio comercial **dentro do Identity**, com separação lógica (entidades, serviços, namespaces), coordenador transacional existente, mecanismo central de vagas, `UserAdmissionLock` e `RunExclusiveAsync`, atomicidade entre contrato, limite, histórico, alterações programadas e obrigação de auditoria, revalidação da autoridade original e **sem mecanismo paralelo**. **Não** criar o módulo `Licensing`; extração futura só por necessidade concreta demonstrada. Financeiro, faturamento, pagamentos, cobrança e conciliação seguem na Etapa 12 | PA (propostas §4, §4.8); D-05, D-15 |
| **G02** | **PI-14 encerrada**; E07-01 e E07-02 | Diretriz arquitetural + exigência de correção | **Alternativa 1:** reutilizar `ITenantOperationGate`, **sem nova trava de operação do tenant**. Garantias: verificar o tenant imediatamente antes da admissão definitiva de cada operação; **falha fechada**; conclusão das operações externas legitimamente admitidas antes da suspensão; **sem retomada automática** de operações antigas após a reativação; **correção obrigatória de E07-01 e E07-02**; **janela residual de concorrência documentada, sem duração máxima comprovada** (não se afirma que seja de milissegundos; não se confunde com atraso de propagação entre módulos); validação futura com testes de concorrência em PostgreSQL real. A coordenação por travas pode ser reconsiderada se testes ou auditorias mostrarem que a solução não preserva garantias essenciais. **A ressalva temporal do ADR 0044 permanece**; comparar relógios ou timestamps **não** resolve a ordem de confirmação das transações | Propostas §5.8, §5.9; ADR 0043; ADR 0044 §16.3 |
| **G03** | **PI-15 encerrada** | **Decisão empresarial** | **Alternativa B:** recuperação **individual ou em lote**, **só por ação expressa e autorizada**. A reativação **não** recupera atendimentos antigos. Exige revalidação de permissões, abrangência e condições operacionais; preservação do contexto efetivo, do histórico e da **origem temporal**; confirmação e auditoria; proteção contra concorrência e duplicidade; reaproveitamento dos mecanismos de recuperação. **Não autoriza** reenvio de mensagens antigas, respostas antigas da IA, retomada de workflows interrompidos, reexecução de consultas ou operações externas anteriores, nem renovação silenciosa de comandos obsoletos. **DE-E06-019 a 023 preservadas** | Propostas §6.2, §7 |
| **G04** | **E07-07** | Diretriz arquitetural | **Reaproveitar os mecanismos existentes**; ordem definida **por operação, fase, conexão, transação e ponto de efetivação**; evitar inversões, ciclos de espera e contenção; transações curtas; **não manter travas** durante chamadas entre módulos ou operações externas demoradas; **não apresentar sequência global como existente sem evidência**. Para a 07.1, demonstrar a compatibilidade entre admissão, concessões e restrições, vínculos estruturais, alterações de autoridade, revogação de acesso e último administrador. Testes futuros com PostgreSQL real e concorrência controlada | Propostas §8.1, §21 |
| **G05** | **PI-09 encerrada** | **Decisão empresarial** | **Alternativa A:** se na data da redução a ocupação superar o novo limite, **bloquear a efetivação**, **preservar contrato e limite vigentes**, registrar a ocorrência, **notificar o responsável** e exigir **regularização expressa e auditável**. **Não** desativar usuários, **não** remarcar silenciosamente; o teto futuro continua controlando admissões e reativações | Propostas §4.5; 014.8 |
| **G06** | **E07-03** | Diretriz arquitetural | **Alternativa B:** obrigação vigente de suspensão comercial **impede novas operações** mesmo com a atualização definitiva pendente; a indisponibilidade do Tenancy ou da reconciliação **não** deixa o tenant operar. Reaproveitar mecanismos; sem transação distribuída, trava nova ou infraestrutura adicional. Preservar revisão monotônica, rejeição de obsoletos, obrigação durável, idempotência, recuperação e independência das causas | Propostas §5.5, **§5.10** |
| **G07** | **PB ratificada** (garantias) | Diretriz arquitetural | Causas independentes **Comercial, Administrativa e Segurança** sob **um único mecanismo central**; reativação só sem causa impeditiva; regularização comercial **nunca** remove outras causas; só com causa comercial, acesso à regularização **apenas a usuários especificamente autorizados, por sessão restrita** (marca persistente, revalidação no backend, lista explícita de rotas e verbos, bloqueio de conteúdo e operações privadas, proteção contra API direta, **sem uso operacional em Embedded**, **sem conversão de sessões operacionais antigas**). Migração **aditiva**, preservando históricos, classificando os suspensos existentes como **Administrativa**, impedindo reativação inadvertida, controlando escritores antigos, verificando invariantes nos dois sentidos e preservando causas e históricos no rollback. **Incorpora G02, G03 e G06**. **Não** inferir causa comercial ou de segurança de dados insuficientes | Propostas §5.1 a §5.7, §5.4, §5.6; D-02, D-14, D-16 |
| **G08** | **PC ratificada** (garantias) | Diretriz arquitetural | ContactCenter com as políticas; **Conversations autoridade do estado**; **Worker existente** para distribuição e reconciliação; mecanismos atuais de atribuição; **capacidade pelas atribuições efetivas e reservas pendentes, sem contadores paralelos**; participação direta e indireta sem duplicidade; equipes compartilhadas no mesmo tenant; presença por heartbeat; **autorização pelo contexto efetivo do recurso**; reservas transacionais; distribuição determinística; múltiplas instâncias; recuperação autorizada. **Incorpora E07-05, E07-06 e E07-07.** **Sem Redis, broker, cache distribuído ou infraestrutura adicional** sem necessidade concreta demonstrada. A capacidade vale também para o **supervisor** (C07): **PI-10 não é pendência empresarial nova** | Propostas §6, §7, §6.8; D-06 a D-08 |

**Situação das divergências e pendências após G01 a G08:** D-02, D-05, D-15 e D-16 têm direção aprovada (G01, G07); D-06, D-07 e D-08, direção aprovada (G08); D-13 vinculada a G02 (**defeito existente pendente**); D-01 (autocontratação × ADR 0042 §3) **segue exigindo a emenda por ADR**, não tratada nas oito decisões. **PI-09, PI-12, PI-14 e PI-15 encerradas; PI-10 não é pendência; PI-11 subsumida em G02.** Abertas: PI-01 a PI-04, PI-06 a PI-08, PI-13, e os detalhamentos técnicos sujeitos à reauditoria.

**Pendências por subetapa (não antecipadas):** precisão monetária e arredondamento, antes da **07.2A**; retenção após o cancelamento e classificação comercial dos ambientes, antes da **07.2B**; disponibilidade, tolerâncias, alertas e demais parâmetros, antes da **07.4**; fórmulas de indicadores e SLA e significado de `T1`, antes da **07.6**; valores e tabelas comerciais reais, antes do **lançamento comercial**. Detalhe e matriz dos achados: [ETAPA-07-PROPOSTAS-ARQUITETURAIS.md](ETAPA-07-PROPOSTAS-ARQUITETURAIS.md) §20 a §22.

---

## 21. Auditoria 02 e planejamento da 07.1 (revisão 4; Prompt 04)

- **Pareceres (distintos):** A — adequação arquitetural geral: **desfavorável**; B — preparação da 07.1: **favorável com ressalvas não impeditivas**. Fonte: Prompt 04 (relatório da auditoria **não disponível localmente**).
- **Aprovado pelo proprietário (sem alterar G01 a G08):** não fazer terceira auditoria geral; tratar os remanescentes nas subetapas; **decisão sobre a localização do gate composto na 07.2B**; autorizar **somente o planejamento detalhado** da 07.1.
- **Novos achados:** R02-01, R02-02, R02-03 (P1, 07.2B); R02-04 (P1, 07.4/07.5, impeditivo da distribuição e da recuperação); R02-05 e R02-06 (P2; texto corrigido). Detalhe em [PROPOSTAS §23](ETAPA-07-PROPOSTAS-ARQUITETURAIS.md).
- **Plano da 07.1:** [ETAPA-07-1-PLANO-DETALHADO.md](ETAPA-07-1-PLANO-DETALHADO.md) (3 blocos, auditoria consolidada após o B2). **Decisões adicionais:** D07.1-1 (padrão do Supervisor), D07.1-2 (aceitar o plano), D07.1-3 (cadastro legado com senha); nenhuma decisão empresarial nova.
- **Preservado:** DE-E07-014.7 e 014.8; a emenda técnica ao ADR 0042 §3 precede as funcionalidades comerciais, não a 07.1. **Nenhum ADR aceito, nenhum achado encerrado, nenhuma implementação.**

> **07/12/2026 (Prompt 05):** 07.1 B1 e B2 implementados e entregues para auditoria (ver [PLANO §19](ETAPA-07-1-PLANO-DETALHADO.md)); nada encerrado.

> **07/12/2026:** correções da auditoria B1/B2 (E071-06-01 a 04) entregues para reauditoria; ver [PLANO §21](ETAPA-07-1-PLANO-DETALHADO.md); nada encerrado.

> **07/12/2026:** segunda rodada de correções (E071-08-01 a 05) entregue para reauditoria; ver [PLANO §22](ETAPA-07-1-PLANO-DETALHADO.md); nada encerrado.

## 22. Decisões aprovadas em 09/12/2026 para a 07.2A (DE-E07-H01 a H03; Prompt 01 da 07.2A)

**Evidência:** aprovação expressa do proprietário no *Prompt 01 da Etapa 07.2A* (09/12/2026); discussão em conversa de coordenação do ChatGPT, **inacessível a esta sessão e não verificada por mim**. Sufixo **`H`** (segue o `G`; sem colisão). **Texto integral e campos da DG-003:** [ETAPA-07-2A-PLANO-DETALHADO.md](ETAPA-07-2A-PLANO-DETALHADO.md) §3.

| Id | Decisão | Classe | Situação |
|---|---|---|---|
| **DE-E07-H01** | **PA ratificada exclusivamente no escopo da 07.2A**, com nove garantias: G01 preservada; separação lógica licenciamento × usuários × permissões dentro do Identity; **sem alterar limites operacionais**; tenants e usuários existentes preservados; **nenhum contrato automático para legados**; só dados comerciais sintéticos; sem módulos, controles de vagas ou infraestrutura paralelos; auditoria independente do Codex; operações que alteram contratos, vagas e situações operacionais **reservadas à 07.2B**. Não é aprovação técnica definitiva de ADR nem autorização de implementação | Diretriz arquitetural ratificada | Aprovada — não implementada |
| **DE-E07-H02** | **Precisão monetária e arredondamento:** decimais exatos (sem ponto flutuante binário); 2 casas para preços e valores finais em BRL; 4 casas para percentuais; ≥ 8 casas nos intermediários, sem arredondamento antecipado; **Half Up** para não negativos; cálculo só no backend; consistência simulação × contrato × histórico; moeda explícita (BRL inicial, sem conversão nem mistura); compatível com a Etapa 12; testes com dados sintéticos | Decisão empresarial | Aprovada — não implementada |
| **DE-E07-H03** | **Organização da 07.2A em quatro blocos:** B1 tabelas e versionamento; B2 estrutura contratual (sem efeito sobre vagas, sem ativação automática, sem alterar situação operacional); B3 motor de cálculos e simulações (proporcional incluindo o dia da disponibilização, 014.17); B4 interfaces administrativas. "Meu licenciamento" fica na 07.2B | Decisão de organização | Aprovada — não implementada |

**Preservados:** DE-E07-014 e 014.1 a 014.17; G01 a G08; DE-E07-001 a 013 seguem **não recuperadas**; nenhum valor ilustrativo vira política. **Pendências da 07.2B intocadas:** PI-04, PI-07, PI-08; D-01 e emenda ao ADR 0042; ratificação técnica da PB; E07-01 a E07-04 e E07-08; R02-01 a R02-03. **Questões novas para o proprietário:** Q-2A-01 a Q-2A-17 e a decisão técnica T-2A-01 (plano §18 e §13.1). **Implementação da 07.2A NÃO autorizada.**

## 23. Decisões aprovadas em 09/12/2026 para a 07.2A (DE-E07-H04 a H21; Prompt 02 da 07.2A)

**Evidência:** aprovação expressa do proprietário na conversa de coordenação da Etapa 07.2A (ChatGPT), transmitida no *Prompt 02 da Etapa 07.2A* (09/12/2026); conversa **inacessível a esta sessão e não verificada por mim**. **Etapa:** 07 (07.2A). **Data:** 09/12/2026. **Situação de todas: Aprovada — não implementada.** Identificadores sequenciais, sem colisão (verificado). **Descrição integral, regras decorrentes, restrições, exceções e dependências de cada uma:** [ETAPA-07-2A-PLANO-DETALHADO.md](ETAPA-07-2A-PLANO-DETALHADO.md) §3.2 (fonte única do detalhe); rastreabilidade com Q-2A-01 a 17 e T-2A-01 no §24 do plano.

| Id | Resolve | Síntese |
|---|---|---|
| **H04** | Q-2A-01 | Desconto percentual: arredonda-se **só a mensalidade final** (Half Up); desconto = bruto − líquida; percentual preservado; reconciliação exata |
| **H05** | Q-2A-02 | Desconto fixo acima do bruto **recusado**; simulação negativa ⇒ **zero com aviso de revisão**; desconto preservado até revisão; até 100 %; sem créditos ou restituições; efetivação bloqueada na 07.2B até regularizar |
| **H06** | Q-2A-03 | Mensalidade negociada inferior, igual ou superior à tabela (superior ⇒ aviso, **nunca desconto negativo**); ampliação/redução exigem revisão expressa; simulador com negociada hipotética; não acumula com descontos |
| **H07** | Q-2A-04 | **Mês civil**, dias reais (28–31), dia da disponibilização incluído; vencimento financeiro na Etapa 12; período como parâmetro do motor; sem períodos por contrato |
| **H08** | Q-2A-05 | Fuso comercial único, inicialmente **America/Sao_Paulo**, configurável pela administração da plataforma; instantes em UTC; datas históricas preservadas; fusos operacionais intactos |
| **H09** | Q-2A-06 | Reajustes individuais ou coletivos, **só no 1.º dia de mês civil futuro**, sem retroatividade; nova tabela não altera contratos; na 07.2A **só simulação** |
| **H10** | Q-2A-07 | Condições especiais **alinhadas a meses**, indeterminadas permitidas, sem proporcional no mês, sem sobreposição, histórico preservado |
| **H11** | Q-2A-08 | Primeira faixa **sempre em 1**; mínimo contratual é configuração independente; aplicação na 07.2B |
| **H12** | Q-2A-09 | Última faixa com limite ⇒ sem cotação/contratação acima; ilimitada permitida; **sem extrapolar** o preço |
| **H13** | Q-2A-10 | **Preço unitário zero proibido**; gratuidade por condição ou experimentação |
| **H14** | Q-2A-13 | Toda versão publicada é **imutável**, usada ou não; correção por nova versão; imutabilidade **integral** (inclusão, alteração, exclusão de faixas) |
| **H15** | Q-2A-14 | Sem vigência anterior à data comercial vigente; históricos preservados |
| **H16** | Q-2A-12 | Contrato **preparatório** para legados permitido, sem alterar limites, vagas, permissões, classificação ou situação; sem cobrança nem ativação |
| **H17** | Q-2A-11 | Permissões comerciais padrão: Administrador e Comercial — consulta, tabelas, contratos, condições e auditoria comercial; Visualizador — só consulta; modelo híbrido preservado; **sem ampliação silenciosa**; sem acesso a conversas ou dados individuais; ADR sem promoção antecipada |
| **H18** | Q-2A-17 | Visibilidade **só agregada** da ocupação (limite ou licenças, ocupadas, disponíveis); ilimitado **nunca** como zero |
| **H19** | Q-2A-15 | Catálogo centralizado de motivos por operação comercial, **sem texto livre**, com correspondência operação × motivos no plano |
| **H20** | Q-2A-16 | Limites **técnicos** (não comerciais): 100.000 licenças e R$ 99.999.999,99 por preço unitário; representabilidade comprovada |
| **H21** | T-2A-01 | Auditoria comercial pela **outbox do Identity** e Worker existentes, atômica com operação e histórico; sem mecanismo paralelo; sem disputar a trava de admissão; revalidação da autoridade **comprovada sob concorrência**; auditoria do Codex |

**Preservados:** 014.1 a 014.17; G01 a G08; H01 a H03; DE-E07-001 a 013 seguem não recuperadas; separação 07.2A × 07.2B × Etapa 12; pendências, severidades e gates da 07.2B; backlog aberto. **Ambiguidade remanescente:** AMB-2A-01 (alcance de H17 sobre operadores existentes; plano §20.2). **Implementação NÃO autorizada.**

## 24. Decisões aprovadas em 10/12/2026 para a 07.2A (DE-E07-H22 a H24; Prompt 03 da 07.2A)

**Evidência:** aprovação expressa do proprietário transmitida no *Prompt 03 da Etapa 07.2A* (10/12/2026), que também autorizou a implementação integral da 07.2A (B1 a B4, sequência T0 a T5), **sem** a 07.2B, commit definitivo, push, merge ou publicação. **Data de aprovação:** 10/12/2026 (as demais decisões mantêm as datas originais). **Identificadores:** sem colisão (verificado). **Situação:** Aprovada — em implementação na 07.2A (sem commit).

| Id | Resolve | Descrição | Regras / restrições | Dependências |
|---|---|---|---|---|
| **H22** | AMB-2A-01 | Concessão explícita das permissões comerciais: a matriz de H17 vale **por padrão para novos operadores**, conforme o papel; **operadores existentes** só recebem as novas permissões mediante **aprovação expressa de uma relação de operadores ou grupos identificados**, precedida de **relatório prévio** dos potencialmente afetados; os não aprovados **continuam sem** elas | Reutiliza o modelo híbrido (papéis + ajustes individuais); menor privilégio; rastreabilidade das concessões; solução arquitetural e critérios de transição documentados (plano §20.2, ADR 0045 Proposto); **nenhuma concessão a operadores reais nesta implementação**; só operadores e dados sintéticos | H17; ADR 0042 §9; ADR 0043 §2 |
| **H23** | Interpretação §20.3-1 | Fuso comercial centralizado em `Licensing:CommercialTimeZone`, valor inicial `America/Sao_Paulo`, identificador **IANA validado** | Datas comerciais históricas e o fuso usado preservados; **sem interface** de alteração; fusos operacionais dos tenants inalterados | H08 |
| **H24** | Interpretação §20.3-2 | O **mínimo contratual integra a versão da tabela**, independente da primeira faixa, configurável na preparação da versão e **imutável após a publicação** | Finalidade comercial e informativa na 07.2A; **aplicação operacional reservada à 07.2B** | H11, H14 |

**Ajustes técnicos aprovados no Prompt 03:** (1) precisão monetária harmonizada em modelos, banco, motor, API e frontend, inclusive diferenças informativas positivas e negativas, sem perda nem estouro nos limites de H20; (2) verificação da abrangência dos mecanismos de autorização e das garantias de consistência durante alterações de autoridade comercial; (3) distinção entre o histórico **efetivamente registrado** numa data e as condições **futuras conhecidas** naquela ocasião; (4) validação da não sobreposição das condições especiais nas condições transacionais suportadas pela aplicação e pelo PostgreSQL. **Preservados:** 014.1 a 014.17; G01 a G08; H01 a H21; DE-E07-001 a 013 seguem não recuperadas; pendências da 07.2B e backlog (BL-25, BL-28, BL-44, BL-64, BL-65).
