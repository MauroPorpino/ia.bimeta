# Etapa 07, subetapa 07.2A — Plano técnico detalhado: Estrutura Comercial e Licenciamento

> ## SITUAÇÃO VIGENTE (10/12/2026, Prompt 03 da 07.2A — revisão 3 do plano) — leia isto primeiro
>
> - **ENCERRADA em 11/12/2026 (Prompt 12, prevalece sobre os itens seguintes):** homologação aprovada pelo proprietário; ADR 0045 **Aceito**; **7.528 testes aprovados, 0 falhas, 15 ignorados (BL-44)**; commit definitivo na `feature/v1-embedded`; BL-69 novo; condição bloqueante de produção preservada; continuidade para a 07.2B no **§30**.
> - **Prompt 09 (11/12/2026):** conclusão da R2 — pendência comercial como marca explícita, restrição individual coexistente e preservada pela aprovação; DG-006; BL-68 — **§28**.
> - **Prompt 07 (11/12/2026):** correções residuais da reauditoria do Prompt 06 — R1 (autorização administrativa consolidada), R2 (aprovação comercial pendente preservada, elevada a P1), P3 (motivos dos eventos derivados), **condição bloqueante de produção** (E072A-04-06) e BL-66/67 — **§27**. Sem commit; R1 e R2 não encerrados antes da confirmação independente; **07.2A NÃO encerrada**.
> - **Prompt 05 (10/12/2026):** correção dos seis achados da auditoria independente do Prompt 04 (E072A-04-01 a 06) e verificações VC-2A-01 a 04 — **§26**. Sem commit; nenhum achado declarado encerrado antes da reauditoria; **07.2A NÃO encerrada**.
> - **Revisão 3 (10/12/2026):** o proprietário **autorizou a implementação integral da 07.2A** (B1–B4, T0–T5), sem 07.2B, commit definitivo, push, merge ou publicação, e aprovou **DE-E07-H22** (resolve a AMB-2A-01), **H23** (fuso comercial) e **H24** (mínimo contratual) — §3.3. Ajustes técnicos aprovados e desenho final da transição das permissões: **§25**. O texto das revisões 1 e 2 abaixo é preservado; onde diverge, prevalece o §3.3/§25.
> - **Natureza (revisão 2, histórica):** planejamento técnico, exclusivamente documental; a implementação dependia de autorização expressa (concedida no Prompt 03).
> - **Decisões registradas:** **DE-E07-H01 a H03** (Prompt 01) e **DE-E07-H04 a H21** (Prompt 02), todas aprovadas pelo proprietário em 09/12/2026 e **não implementadas**. As 17 questões **Q-2A-01 a Q-2A-17** e a decisão técnica **T-2A-01** estão **decididas** (rastreabilidade no §24).
> - **Revisão 2:** incorporadas as 18 decisões novas e as seis correções da análise do ChatGPT: exemplo aritmético (§6.6), imutabilidade integral (§7.4), autoridade comercial sob concorrência (§13.2), mensalidade negociada distinta de desconto (§6.4), regras temporais e não sobreposição das condições (§8.4) e dependências de implementação (§16). Casos de teste: **TC-2A-01 a 74** (53 revisados, 21 novos).
> - **Princípio central:** na 07.2A todo registro comercial é **preparatório** e **sem efeito operacional** (§4.2). Nenhuma operação da 07.2A altera limites, vagas, usuários, sessões ou situação operacional dos tenants.
> - **Ambiguidade remanescente:** **uma** (AMB-2A-01, §20.2: como a configuração padrão de H17 alcança os operadores **já existentes** sem "ampliação silenciosa"). Duas interpretações técnicas adotadas para ratificação (§20.3).
> - **Base:** worktree `feature/v1-embedded`, HEAD **`a118b2d`**; alterações só documentais, sem commit. Backups: `…\backups\ia.bimeta\docs-pre-etapa07-2a-plano-20261209` (Prompt 01) e `…\docs-pre-etapa07-2a-plano-rev2-20261209` (Prompt 02).

**Datas:** revisão 1 em 09/12/2026 (Prompt 01); **revisão 2 em 09/12/2026 (Prompt 02)**. **Autor:** Claude Code (implementador). **Método e limites:** inspeção **estática** do worktree no HEAD `a118b2d`; **nada foi compilado, executado ou testado**; linhas citadas podem se deslocar; itens *não verificados* estão marcados. Decisões empresariais anteriores **não são alteradas**; valores de exemplo são **ilustrativos (ER)** e **não** constituem política comercial.

**Siglas.** **TC-2A-nn** caso de teste planejado; **HOM-2A-nn** passo de homologação; **R(x)** arredondamento Half Up a duas casas (§6.5); **data comercial** = data civil no fuso comercial (H08); **mês comercial** = mês civil (H07).

---

## 1. Autorização e restrições

Prompt 01 e Prompt 02 da 07.2A (09/12/2026): autorizados **exclusivamente** o planejamento técnico, o registro das decisões e a atualização documental. **Não autorizados:** implementar; alterar código, testes, configurações, migrations ou bancos; usar provedores reais; iniciar a 07.2B; commit, push, merge, rebase ou publicação.

## 2. Verificações preliminares

| Verificação | Prompt 01 | Prompt 02 |
|---|---|---|
| Worktree / branch | `ia.bimeta-embedded` / `feature/v1-embedded` | idem [verificado] |
| HEAD | `a118b2d` (encerramento da 07.1) | `a118b2d` [verificado] |
| Situação ao iniciar | árvore limpa | 7 documentos modificados e este plano não rastreado — **as alterações do Prompt 01, preservadas** [verificado] |
| Colisão de identificadores | `E07-H` inexistente | `DE-E07-H04` a `H21` inexistentes no repositório [verificado] |
| Backup | `docs-pre-etapa07-2a-plano-20261209` (9 docs) | `docs-pre-etapa07-2a-plano-rev2-20261209` (8 docs, `SHA256SUMS-rev2.txt`) |
| Outros worktrees | checkout principal com `BOUNDARIES.md` modificado e arquivo não rastreado de outro trabalho: **não tocados** | idem |

---

## 3. Decisões aprovadas (DE-E07-H01 a H21)

**Evidência comum:** aprovação **expressa** do proprietário na conversa de coordenação da Etapa 07.2A (ChatGPT), transmitida nos *Prompts 01 e 02 da Etapa 07.2A* (09/12/2026) — a evidência localizada; a conversa é **inacessível a esta sessão e não foi verificada por mim**. **Etapa:** 07 (subetapa 07.2A). **Data de aprovação:** 09/12/2026. **Situação de todas:** **Aprovada — não implementada.** **Identificadores:** sufixo `H`, sequencial, sem colisão (§2). As H04 a H21 resolvem as questões Q-2A e a T-2A-01 da revisão 1 (§24).

### 3.1. Decisões do Prompt 01

| Id | Descrição integral | Regras decorrentes no plano | Restrições / exceções | Dependências |
|---|---|---|---|---|
| **H01** | PA ratificada **exclusivamente no escopo da 07.2A**, com as garantias: (1) preservar a G01; (2) separação lógica entre licenciamento, usuários e permissões **dentro do Identity**; (3) estrutura comercial **sem alterar limites operacionais**; (4) tenants e usuários existentes preservados; (5) **nenhum contrato automático para legados**; (6) **dados comerciais sintéticos** em testes e demonstrações; (7) **sem módulos, controles de vagas ou infraestrutura paralelos**; (8) **auditoria independente do Codex**; (9) operações que alteram contratos, vagas e situações operacionais **reservadas à 07.2B** | §4, §5, §12, §15 | Não é aprovação técnica definitiva de ADR nem autorização de implementação | G01; PA; 014.x; ADR 0042/0043 |
| **H02** | Precisão monetária: decimais **exatos**; **2 casas** em preços e valores finais (BRL); **4 casas** em percentuais; **≥ 8 casas** nos intermediários, sem arredondamento antecipado; **Half Up** para não negativos; cálculo **só no backend**; consistência simulação × contrato × histórico; **moeda explícita** (BRL inicial), sem conversão nem mistura; compatível com a Etapa 12; testes com dados sintéticos | §6 | Não define negativos: o motor nunca os arredonda (§6.5) | 014.2, 014.6, 014.17 |
| **H03** | Quatro blocos: **B1** tabelas e versionamento; **B2** estrutura contratual (sem efeito sobre vagas, sem ativação automática, sem alterar situação operacional); **B3** motor e simulações; **B4** interfaces administrativas; "Meu licenciamento" na **07.2B** | §7 a §10, §16 | — | H01, H02 |

### 3.2. Decisões do Prompt 02

| Id | Questão | Descrição integral (aprovada) | Regras decorrentes no plano | Restrições / exceções | Dependências |
|---|---|---|---|---|---|
| **H04** | Q-2A-01 | Arredondar **exclusivamente a mensalidade final** (Half Up); desconto apresentado = **bruto − líquida**; preservar o percentual contratado; sem arredondamento antecipado; reconciliação exata | §6.3 passo 4; §6.7 | Só desconto percentual | H02 |
| **H05** | Q-2A-02 | **Recusar** desconto fixo superior à mensalidade bruta; em simulação que resultaria negativa, apresentar **zero com aviso de revisão obrigatória**; preservar o desconto contratado até revisão expressa; permitir descontos **até 100 %**; **sem créditos, saldos negativos ou restituições**; na 07.2B, impedir a efetivação enquanto a condição não for regularizada | §6.3; §8.3; §8.5 | A regra da 07.2B **não** é implementada agora | 014.6, H02 |
| **H06** | Q-2A-03 | Mensalidade negociada **inferior, igual ou superior** à tabela; superior ⇒ **aviso informativo**, sem apresentar o acréscimo como desconto negativo; ampliação e redução exigem **revisão expressa** pela BImeta; o simulador mostra a vigente, a referência da tabela e aceita **nova negociada hipotética**; efetivação na 07.2B; histórico preservado; **não acumula** com descontos | §6.4; §8.5; §9 | Efetivação fora da 07.2A | 014.6 |
| **H07** | Q-2A-04 | **Mês civil** como período padrão; dias reais (28 a 31); **inclui o dia da disponibilização**; vencimento financeiro independente (Etapa 12); o motor recebe **início e fim do período como parâmetros**; sem períodos personalizados por contrato | §6.3 passo 6 | Sem vencimento nem fatura | 014.17; Etapa 12 |
| **H08** | Q-2A-05 | Fuso comercial **único**, inicialmente **America/Sao_Paulo**, **configurável pela administração da plataforma**; instantes em **UTC**; vigências e proporcionalidade pelo **fuso comercial**; fusos operacionais dos tenants preservados; **datas comerciais históricas preservadas** após mudança de fuso; arquitetura preparada para internacionalização, **sem fusos individualizados** | §6.2; §13.4 | Interpretação de "configurável" em §20.3 | — |
| **H09** | Q-2A-06 | Reajustes **individuais ou coletivos**; efetivação **só no 1.º dia de um mês civil futuro**; programação antecipada permitida; **sem retroatividade ordinária**; nova tabela **não** altera contratos; respeita condições especiais e contratuais; **simular antes**; na 07.2A **só simulação** | §9.2 | Efetivação e programação persistida na 07.2B | 014.5 |
| **H10** | Q-2A-07 | Início e encerramento das condições **alinhados aos meses**; vigência **indeterminada** permitida; **sem proporcionalidade** de condição dentro do mês; histórico preservado; **sem sobreposição** | §8.4 | — | 014.6 |
| **H11** | Q-2A-08 | Primeira faixa **sempre em 1**; **mínimo contratual** é configuração **independente** das faixas; aplicação operacional na 07.2B | §7.2; §7.3 | Na 07.2A o mínimo é só informativo | 014.8 |
| **H12** | Q-2A-09 | Última faixa com limite ⇒ **sem cotação nem contratação acima** pela tabela; última faixa **sem limite** permitida; **sem extrapolar** o preço da última | §6.3 passo 1; §7.2 | — | 014.4 |
| **H13** | Q-2A-10 | **Preço unitário zero proibido**; gratuidade por condição especial ou experimentação autorizada; decisões anteriores sobre gratuidade preservadas | §7.2 | Desconto de 100 % permanece possível (H05) | 014.6, 014.9 |
| **H14** | Q-2A-13 | **Toda versão publicada é imutável**, usada ou não; correções por **nova versão**; imutabilidade **integral** da composição (inclusão, alteração e exclusão de faixas) | §7.4 | — | 014.5 |
| **H15** | Q-2A-14 | Sem publicação com vigência **anterior à data comercial vigente**; versões e condições históricas preservadas | §7.3 | — | 014.5, H08 |
| **H16** | Q-2A-12 | **Preparação individual** de contratos para tenants **legados** permitida, **sem** alterar limites, vagas, permissões, classificação comercial ou situação operacional; **sem** cobranças nem ativação automática | §8.2 | Regularização efetiva na 07.2B | 014.14, H01 |
| **H17** | Q-2A-11 | Configuração padrão: Administrador e Comercial — consulta comercial, gestão de tabelas, de contratos, de condições especiais e consulta da auditoria comercial; Visualizador — **só consulta comercial**. Preservar o modelo híbrido; **não ampliar silenciosamente** privilégios de operadores existentes; sem acesso a conversas ou dados individuais de usuários de clientes; confirmar compatibilidade com o catálogo de papéis; formalizar a decisão arquitetural **sem** promover ADR a Aceito | §11 | AMB-2A-01 (§20.2) | ADR 0042 §9; ADR 0043 §2; 014.12 |
| **H18** | Q-2A-17 | Operadores com autorização comercial veem **só agregados**: quantidade de licenças ou limite vigente, vagas ocupadas, vagas disponíveis; **sem dados individuais**; **ilimitado representado como tal**, nunca como zero | §8.6 | — | ADR 0042 §2–§3; ADR 0043 §2 |
| **H19** | Q-2A-15 | Catálogo **centralizado** de motivos por operação comercial; **sem texto livre**; reaproveitar confirmação, validação no backend e auditoria; **correspondência operação × motivos detalhada no plano** | §13.3 | — | DE-E06 (motivos predefinidos); 07.1 |
| **H20** | Q-2A-16 | Limites técnicos: **100.000 licenças** por contrato e **R$ 99.999.999,99** por preço unitário — **não são política comercial**; comprovar a representação segura de máximos, produtos, somas, descontos, diferenças e proporcionais em todas as camadas | §6.1; §6.8 | — | H02 |
| **H21** | T-2A-01 | Reutilizar a **outbox de auditoria do Identity** e o **Worker** existente; atomicidade entre operação, histórico e auditoria; **sem mecanismos paralelos**; **não disputar desnecessariamente a trava de admissão** na 07.2A; preservar as garantias existentes; **detalhar e comprovar** a revalidação da autoridade comercial sob alterações concorrentes; submeter ao Codex | §13.1; §13.2 | — | BL-60; ADR 0042 §4; PA §4.8 |

### 3.3. Decisões do Prompt 03 (aprovadas em 10/12/2026)

**Evidência:** *Prompt 03 da Etapa 07.2A* (10/12/2026). **Situação:** Aprovada — em implementação na 07.2A (sem commit). Ids sem colisão (verificado).

| Id | Resolve | Descrição integral (aprovada) | Regras decorrentes | Restrições | Dependências |
|---|---|---|---|---|---|
| **H22** | AMB-2A-01 | Matriz de H17 aplicada por padrão aos **novos** operadores, conforme o papel; **existentes** só com aprovação expressa de uma relação de operadores ou grupos identificados; relatório prévio dos potencialmente afetados; não aprovados continuam sem as permissões; reutilizar o modelo híbrido; menor privilégio e rastreabilidade; documentar solução e critérios de transição | §25.1 | Nenhuma concessão a operadores reais nesta implementação; só operadores sintéticos | H17 |
| **H23** | §20.3-1 | Fuso comercial em `Licensing:CommercialTimeZone`, inicial `America/Sao_Paulo`, IANA, validado; datas históricas e informações de interpretação preservadas | §6.2; §25.2 | Sem interface; fusos dos tenants inalterados | H08 |
| **H24** | §20.3-2 | Mínimo contratual na versão da tabela, independente da primeira faixa, configurável na preparação, imutável após publicar | §7.2; §7.4 | Informativo na 07.2A; aplicação na 07.2B | H11, H14 |

---

## 4. Escopo e separação entre registro preparatório e efeito operacional

### 4.1. Incluído e excluído

| Bloco | Incluído | Excluído (07.2B, Etapa 12 ou vedado) |
|---|---|---|
| **B1** | Várias tabelas; tabela padrão; faixas progressivas cumulativas a partir de 1; última faixa com ou sem limite; preço > 0; versionamento, vigência ≥ data comercial; **imutabilidade integral**; mínimo contratual informativo por versão; permissões e auditoria | Reajuste **executado**; cupons, campanhas, comissões (014.6) |
| **B2** | Contrato **preparatório** por tenant (inclusive legado, H16); quantidade; vínculo a versão publicada; desconto percentual, fixo ou mensalidade negociada (uma por vez, meses inteiros, H10); vigência planejada; histórico somente acréscimo; consulta por data; ocupação **agregada** (H18) | Ativação, contratação com efeito, ampliação/redução/cancelamento efetivos, experimentação, autocontratação, alterações programadas persistidas, regularização de legados, mínimo contratual aplicado, "Meu licenciamento" |
| **B3** | Motor único (faixas marginais, condições, proporcional com dia inclusivo, H04–H07, H12, H20); simulações de cotação, ampliação (vários eventos), redução e reajuste individual e coletivo; precisão e consistência | Apuração, faturamento, vencimento, créditos e restituições (Etapa 12); aceitação vinculada à simulação (07.2B) |
| **B4** | Telas de tabelas, versões e faixas; contrato preparatório, histórico e condições; simulador; auditoria comercial; ações por permissão; responsividade | Qualquer tela comercial do tenant |

### 4.2. Registro preparatório × contrato com efeito operacional

Um contrato "vigente" com quantidade diferente do `MaxUsers` atual criaria o estado que a PA proíbe (invariante I1 da PA §4.4). Como a 07.2A não pode alterar o limite (H01-3), **nenhum contrato da 07.2A pode ser vigente**.

| Camada | Garantia |
|---|---|
| Domínio | Contrato com dois estados apenas: **`Preparation`** ("Em preparação") e **`Discarded`** ("Descartado"). Não há ativação, efetivação nem leitura do contrato pelo guarda de vagas. |
| Banco | `CHECK (status IN (1, 9))`; os demais valores ficam reservados a uma migration aprovada da 07.2B. |
| Fronteira de código | Pastas/namespaces `Licensing` dentro do Identity. Teste de arquitetura (conjunto **não vazio**): nenhum tipo `Licensing` referencia `TenantUserPolicy`, `ITenantUserPolicyService`, `UserAdmissionGuard`, escritas do `IUserAdminStore`, `ITenantOperationGate` ou contratos de escrita do Tenancy. A ocupação agregada (H18) é lida por **uma porta de leitura** própria, sem tipos de escrita. |
| Travas | **Nunca** a trava de admissão de um tenant **cliente**. A trava de autoridade da plataforma é tomada em modo **compartilhado** (§13.2), sem relação com vagas. |
| Invariante testado | TC-2A-40: após **todos** os fluxos B1–B4, `identity.tenant_user_policies`, `identity.users`, `identity.sessions`, `tenancy.tenants` e `tenancy.tenant_status_changes` ficam **idênticos** ao instantâneo anterior. |
| Interface | Faixa fixa: "Registro preparatório — não altera vagas, limite nem situação da empresa"; limite e ocupação lado a lado, **só para informação**. |
| Legados | Nenhuma migration insere linha comercial; ausência ou presença de contrato **não** muda a classificação do tenant e **não** é autorização (preserva R02-02 para a 07.2B). |

---

## 5. Levantamento do existente (evidência estática no HEAD `a118b2d`)

Caminhos relativos ao worktree; linhas podem se deslocar.

| Tema | Evidência | Consequência |
|---|---|---|
| Fronteira | `module-dependencies.json`: `"Identity": ["Tenancy", "Audit"]` | Leitura do tenant-alvo pelos contratos do Tenancy, **sem aresta nova** |
| Permissões e papéis de plataforma | `SharedKernel/Permission.cs:103-130` (`PlatformTenantRead = 30` a `PlatformOverviewRead = 39`); `SharedKernel/PlatformPermissions.cs:7-13`; `Identity.Core/Domain/PermissionCatalog.cs:54-66`; `Identity.Core/Domain/Role.cs:21-33`; **`RolePermissions.cs:94-122` [verificado]**: Administrador = 10 permissões (todas as de plataforma); Comercial = TenantRead, TenantCreate, TenantUpdate, TenantQuotaManage, FirstAdminManage, OverviewRead; Visualizador = TenantRead, OverviewRead | H17 é **compatível**: só acrescenta permissões novas aos três papéis, sem retirar nenhuma; nomes sem `Limit`, `Registration`, `UserPolicy` (`UsuariosApiTests.cs:147`) |
| Autorização da plataforma | `TenantAdministrationService.RequirePlatformAsync` (`tenancy/…:53-67`) e `PlatformOperatorService.RequirePlatformAsync` (`:393-407`) — contexto de usuário do tenant técnico, permissão no escopo nulo, `Denied` direto | Primeira camada das rotas comerciais |
| **Mudanças de autoridade dos operadores [verificado]** | Em `PlatformOperatorService`, **todas** as operações que mudam autoridade de operador (emitir acesso `:116`, revogar sessões `:143`, perfil `:157`, desativar `:175`, reativar `:196`, papel `:220`, ajustes `:249`, `:293`, `:320`) passam por `ExclusiveAsync` (`:386-390`) ⇒ `_store.RunExclusiveAsync` ⇒ `pg_advisory_xact_lock` **exclusivo** na chave `identity.user-admission|{tenant técnico}` (`UserAdminStore.cs:40-67`); admissão e primeiro administrador também (`:97`, `:355`) | Base da prova de concorrência do §13.2 |
| Releitura do operador | `FreshAuthorityAsync` (`:416-427`): relê usuário ativo + concessões + ajustes; autoridade = **interseção** com o contexto da requisição (`HasAuthority`, `:429-430`). `SetLimitAsync` da empresa autoriza fora da trava e **não** relê (`PlatformCompanyService.cs:223-239`) | A 07.2A reaproveita o padrão; a lacuna do `SetLimitAsync` fica para a 07.2B |
| Contexto do tenant-alvo | `PlatformCompanyService.WithTargetAsync` (`:350-356`) | Leitura agregada do tenant-alvo |
| Persistência | `IdentityDbContext`, esquema `identity`; filtro global e isolamento no `SaveChanges` para `ITenantOwned` (`:85-98`, `:129-144`); última migration `20261205122520_AuditOutboxReason` | Catálogo **sem** `ITenantOwned`; contratos, condições e histórico **com** `tenant_id` do cliente e acesso só pelo serviço comercial (§8.1) |
| Monetário | Único precedente: `AiGatewayConfigurations.cs:147` (`HasPrecision(18, 8)`); nenhum `decimal` no Identity | `HasPrecision` explícito em toda coluna comercial |
| Outbox | `AddPendingAuditAsync` (`UserAdminStore.cs:26-38`) exige transação com a trava **exclusiva** de admissão; `PendingAudit` (`Reason` ≤ 300); entrega `IdentityAuditOutbox` (`FOR UPDATE SKIP LOCKED`) | §13.1 (H21) |
| Motivos | `SensitiveOperation.cs` (`SensitiveKind`, códigos, descrições, mapa operação→tipo); `GET /users/sensitive-reasons`; `MotivosDeAuditoriaEDeCatalogoApiTests.cs` | §13.3 (H19) |
| Relógio e fuso | `TimeProvider`; `StructureRules.DefaultTimeZone = "America/Sao_Paulo"` só para organizações; sem fuso comercial | §6.2 (H08) |
| Testes restritivos | `UsuariosApiTests.cs:120-148` (regex sobre **todas** as rotas de escrita); `AdministracaoDescentralizadaB2ApiTests.cs:340-356`; `OperacoesDeUsuarioExigemAutoridadeSobATravaTests.cs`; `OrdemDasTravasIdentityTenancyTests.cs` | TC-2A-52, 53, 72 |
| Frontend da plataforma | `main.tsx:12-15` → `PlataformaApp` (estado + `pushState`); menu por permissão `plataforma/menu.ts:13-19`; **nenhum** formatador de moeda | §10 |
| Legado | `UserPolicy.Legacy` (`UserAdminPorts.cs:7-9`); `MaxUsers` nulo = ilimitado; visão geral exclui legados dos totais (`PlatformCompanyService.cs:95-101`) | §8.6 (H18) |
| Inexistente | Nenhum tipo, tabela ou tela de licença comercial, contrato, preço, faixa ou tabela comercial (o único "Price" é `AiModelPrices`) | Tudo é novo e aditivo |

**Não verificado:** o teste que exige descrição para todo código de motivo; se `GrafoDeProjetosTests.cs:283` aceita tabelas novas no esquema `identity` (esperado); se algum caminho **fora** de `PlatformOperatorService` (comando de CLI, `platform-init`) altera autoridade de operador sem a trava — o B1 começa por esse inventário (TC-2A-72).

---

## 6. Política monetária e regras de cálculo (H02, H04–H07, H12, H20)

### 6.1. Tipos e limites de representação

| Grandeza | C# | PostgreSQL | Faixa aceita (técnica, H20) |
|---|---|---|---|
| Quantidade | `int` | `integer` | 1 a **100.000** |
| Preço unitário | `decimal` (escala 2) | `numeric(14,2)` | **0,01** a **99.999.999,99** (zero proibido, H13) |
| Bruto, líquida, desconto, negociada, parcelas, diferenças, proporcionais | `decimal` (escala 2) | `numeric(18,2)` | 0,00 a 9.999.999.999.999,99 (máximo de bruto + folga, §6.8) |
| Desconto fixo | idem | `numeric(18,2)` | 0,01 a bruto (H05) |
| Mensalidade negociada | idem | `numeric(18,2)` | 0,00 a 9.999.999.999.999,99 (limite técnico derivado de H20, não política) |
| Percentual | `decimal` (escala 4) | `numeric(7,4)` | 0,0001 a 100,0000 (H05) |
| Intermediários | `decimal` sem arredondar | não persistidos; devolvidos com **10 casas** no detalhamento | ≥ 8 casas garantidas (§6.8) |
| Datas comerciais | `DateOnly` | `date` | — |
| Instantes | `DateTimeOffset` UTC | `timestamptz` | — |
| Moeda | `CurrencyCode` (ISO 4217) | `char(3)` + `CHECK (~ '^[A-Z]{3}$')` | Lista permitida: **{BRL}**, com 2 dígitos menores |

**Proibições verificáveis:** nenhum `double`/`float` em tipos comerciais (TC-2A-49); a API transporta valores monetários e percentuais como **cadeias decimais** (`"2075.00"`, `"12.5000"`), nunca como número JSON; o frontend **não calcula** (TC-2A-47).

### 6.2. Moeda e data comercial

- **Moeda:** fixada na criação da tabela (imutável); versões, faixas, contratos e condições herdam a moeda da tabela; divergência = 422 `commercial.currency-mismatch`; simulações recusam mistura; **sem conversão cambial**. Habilitar outra moeda exige parametrizar o arredondamento **por moeda** (dígitos menores da ISO 4217) e decisão própria.
- **Data comercial (H08):** `hoje_comercial = data civil de TimeProvider.GetUtcNow()` convertida ao **fuso comercial** configurado (padrão `America/Sao_Paulo`, identificador IANA validado na inicialização; falha fechada se inválido). Vigências, "dia da disponibilização" e meses comerciais usam essa data. **Instantes** de eventos em UTC. Cada registro de histórico grava o **fuso usado** (`commercial_time_zone`) e as datas **já resolvidas** (`date`): uma mudança posterior do fuso **não** recalcula datas gravadas (TC-2A-61). Os fusos operacionais de organizações e filas **não** são lidos nem alterados.

### 6.3. Ordem dos cálculos (motor único)

**Entradas:** versão *V* (faixas `bᵢ = [deᵢ, atéᵢ]`, `atéₖ` nulo só na última; preço `pᵢ`), quantidade *q*, condição *C* vigente na data de referência (ou nenhuma), e — quando houver proporcional — período `[s, e]` e data `t` de disponibilização.

1. **Validar** `1 ≤ q ≤ 100.000` e, se `atéₖ` existe, `q ≤ atéₖ` (senão 422 `commercial.quantity-above-table`; **sem extrapolar**, H12).
2. **Parcelas marginais:** `nᵢ = max(0, min(q, atéᵢ) − deᵢ + 1)`; `parcelaᵢ = nᵢ × pᵢ` (**exato**).
3. **Valor de referência da tabela:** `B = Σ parcelaᵢ` (**exato**). É o "bruto" nas composições com desconto e a "referência" na negociada.
4. **Composição da mensalidade** (discriminada; §6.4):
   - **Sem condição:** `L = B`.
   - **Desconto percentual *d*** (H04): `L_exato = B − B × d / 100` (até 6 casas); `L = R(L_exato)`; `D = B − L` (derivado, exato); *d* preservado com 4 casas.
   - **Desconto fixo *v*** (H05): registro exige `v ≤ B`; no cálculo, `L = max(B − v, 0)` e `D = B − L`; se `v > B` (só alcançável em simulação), `L = 0,00`, `D = B`, sinal **`commercial.review-required.fixed-discount`** e `v` contratado **inalterado**.
   - **Mensalidade negociada *m*** (H06): `L = m`; **não há desconto**; `Δtab = m − B` é **variação em relação à tabela** (pode ser negativa, zero ou positiva), só informativa; se `m > B`, aviso **`commercial.negotiated-above-table`**.
5. **Mensalidade final:** `L` (2 casas, ≥ 0).
6. **Proporcional da ampliação** (014.17, H07): `[s, e]` é **o mês civil** que contém `t` (o motor recebe `s` e `e` como parâmetros; a aplicação os deriva do mês comercial); `Δ = L_depois − L_antes`; se `Δ ≤ 0`, proporcional **0,00** e sinal `commercial.no-increase` (sem restituição, 014.17); `r = e − t + 1` (**inclui o dia da disponibilização**); `n = e − s + 1` (28 a 31); `A_exato = (Δ × r) / n` (**multiplica antes de dividir**; uma divisão); `A = R(A_exato)`.
7. **Várias ampliações no período:** eventos ordenados por data (e, no mesmo dia, pela ordem informada); cada um usa a mensalidade imediatamente anterior: `Aⱼ = R((L_j − L_{j−1}) × r_j / n)`; total `= Σ Aⱼ` (soma exata de valores de 2 casas). Sem dupla cobrança: cada evento cobra só o próprio acréscimo.
8. **Redução simulada:** nova `L` a partir do **1.º dia do mês comercial seguinte**; sem proporcional e sem restituição (014.8, 014.17); com negociada ou fixo que ficaria acima do bruto, os sinais de revisão dos passos 4.
9. **Reajuste simulado** (H09): mesma quantidade e condição, nova versão, **a partir do 1.º dia de um mês civil futuro** informado; nunca retroativo.

### 6.4. Desconto × mensalidade negociada (correção 4.4)

| Composição | Campos do resultado | Identidades | Apresentação |
|---|---|---|---|
| `TableOnly` | `reference = B`, `monthly = L` | `L = B` | "Mensalidade pela tabela" |
| `PercentDiscount` | `gross = B`, `percent = d`, `discount = D`, `monthly = L` | `B − D = L`; `0 ≤ D ≤ B`; `L = R(B − B·d/100)` | "Bruto", "Desconto (d %)", "Mensalidade" |
| `FixedDiscount` | `gross = B`, `fixedAmount = v`, `discount = D`, `monthly = L`, `reviewRequired` | `B − D = L`; `0 ≤ D ≤ B`; `D = min(v, B)` | "Bruto", "Desconto fixo", "Mensalidade"; aviso se `reviewRequired` |
| `NegotiatedFee` | `reference = B`, `negotiated = m`, `variation = m − B`, `monthly = L` | `L = m`; `variation = L − B`; **campo `discount` inexistente** | "Referência da tabela", "Mensalidade negociada", "Diferença em relação à tabela: acima/abaixo/igual R$ x" — **nunca** "desconto negativo" |

O tipo do resultado é **discriminado** (uma variante por composição): o compilador impede ler "desconto" de uma negociada.

### 6.5. Arredondamento

`R(x) = Math.Round(x, 2, MidpointRounding.AwayFromZero)` para `x ≥ 0` (igual a Half Up); **nunca** o padrão `ToEven`. **Pontos únicos:** mensalidade com desconto percentual (passo 4) e cada proporcional (passos 6–7). Todos os demais valores são exatos em 2 casas por construção. `R(x)` com `x < 0` ⇒ erro de invariante (falha fechada, TC-2A-33): o motor **nunca** arredonda negativos (Δ ≤ 0 não entra no passo 6; fixo limitado a `B`; a variação da negociada não é arredondada, por ser diferença exata).

### 6.6. Exemplo ilustrativo corrigido (correção 4.1; ER, **não é política**)

Faixas ilustrativas: 1–5 a 99,00; 6–10 a 89,00; 11–20 a 79,00; 21–30 a 69,00; 31–50 a 59,00.

| Caso | Cálculo | Resultado |
|---|---|---|
| 25 licenças | 5×99 + 5×89 + 10×79 + 5×69 = 495 + 445 + 790 + 345 | **R$ 2.075,00** |
| 35 licenças | 495 + 445 + 790 + 10×69 + 5×59 = 495 + 445 + 790 + 690 + 295 | **R$ 2.715,00** |
| Acréscimo mensal 25 → 35 | 2.715,00 − 2.075,00 | **R$ 640,00** |
| Proporcional, disponibilização em 15/01 (mês de 31 dias) | `r = 31 − 15 + 1 = 17`; `640,00 × 17 / 31 = 350,9677419…` | **R$ 350,97** |
| Exemplo **independente** (acréscimo hipotético de R$ 690,00) | `690,00 × 17 / 31 = 378,3870967…` | **R$ 378,39** |

**Origem da inconsistência:** o exemplo de 014.17 ("25→35 em 15/01, acréscimo mensal de R$ 690,00") foi combinado, na revisão 1 deste plano e em textos de referência, com a tabela de 014.2; com essa tabela o acréscimo correto é 640,00 (as 5 licenças de 31 a 35 estão na faixa de 59,00, não na de 69,00). O 378,39 continua correto **só** para o acréscimo hipotético de 690,00. **Documentos que reproduzem o exemplo:** `ETAPA-07-USUARIOS-LICENCIAMENTO-ATENDIMENTO.md` (§4, linha da 014.17; §16, cenário 8) e `HISTORICO-DECISOES.md` (§4.1, bloco B); nesta revisão recebem **nota de esclarecimento** sem alterar o texto das decisões aprovadas (§22).

### 6.7. Reconciliação entre os valores apresentados

| Identidade | Onde |
|---|---|
| `Σ parcelaᵢ = B` | Detalhamento por faixa |
| Descontos: `B − D = L`, `0 ≤ D ≤ B` | Composição |
| Negociada: `L = m`, `variation = L − B` | Composição |
| `Aⱼ = R((L_j − L_{j−1}) × r_j / n)` e total `= Σ Aⱼ` | Ampliação |
| Instantâneo do histórico = recálculo pelo motor com os mesmos insumos e a mesma `calculation_rule_version` | Histórico |
| Simulação = prévia do B1 = histórico do B2, para os mesmos insumos | TC-2A-46 |
| Interface exibe a cadeia do backend, formatada em pt-BR, sem recálculo | TC-2A-47 |

Cada resultado traz `calculation_rule_version` (ex.: `licensing-calc-v1`); o histórico nunca é recalculado silenciosamente.

### 6.8. Prova de representabilidade (H20)

| Valor | Máximo | Dígitos | Cabe em |
|---|---|---|---|
| Parcela / bruto `B` | 100.000 × 99.999.999,99 = 9.999.999.999.000,00 | 13 inteiros + 2 | `numeric(18,2)` (16 inteiros) ✓; `decimal` (28–29 significativos) ✓ |
| `B × d` (antes de /100) | 9,999…×10¹² × 100,0000 ≈ 10¹⁵, 6 casas | até 22 significativos | `decimal` ✓ |
| Desconto, líquida, diferenças | ≤ `B` (descontos) ou ≤ máx. da negociada | ≤ 16 inteiros | `numeric(18,2)` ✓ |
| `Δ × r` (antes de /n) | 9.999.999.999.999,99 × 31 ≈ 3,1×10¹⁴ | 15 inteiros + 2 | `decimal` ✓ |
| `A_exato` | ≤ `Δ`, com 28 significativos ⇒ ≥ 13 casas para 15 inteiros | ≥ 8 casas | H02-4 ✓ |
| Soma de proporcionais | até 100 eventos por período (limite técnico) × 10¹³ = 10¹⁵ | 16 inteiros | `numeric(18,2)` ✓ |
| JSON | cadeia decimal | — | sem `double` ✓ |
| Npgsql | `numeric(18,2)` ↔ `decimal` | — | exato ✓ |

TC-2A-67 exercita os máximos em todas as camadas (C#, PostgreSQL, JSON, interface).

---

## 7. B1 — Tabelas comerciais e versionamento

### 7.1. Objetivo e componentes

Manter várias tabelas versionadas com faixas validadas, uma tabela padrão e versões **integralmente imutáveis** depois de publicadas. Reaproveita: `IdentityDbContext` e migrations do Identity, catálogo de permissões, `PlatformRouteGuardMiddleware`, padrão de operação nomeada da plataforma, `audit_outbox`, `SensitiveOperation`, `TimeProvider`. Serviço `IPriceTableService`; porta `ILicensingStore` (separada do `IUserAdminStore`); domínio `PriceTable`, `PriceTableVersion`, `PriceBand`, `PriceBandSet` (validação pura).

### 7.2. Persistência (esquema `identity`; nomes ilustrativos)

| Tabela | Colunas | Restrições |
|---|---|---|
| `license_price_tables` | `id`, `name`, `description`, `currency_code`, `is_default`, `status` (1 Ativa, 2 Arquivada), autoria, `row_version` | nome único (sem distinção de maiúsculas); índice único parcial `WHERE is_default`; `CHECK (NOT is_default OR status = 1)`; gatilho recusa mudar `currency_code` se houver versão |
| `license_price_table_versions` | `id`, `table_id`, `version_number`, `status` (1 Rascunho, 2 Publicada), `effective_from date`, `minimum_quantity` (≥ 1, padrão 1; **informativo**, H11), `composition_hash` (SHA-256 da composição canônica, preenchido na publicação), `published_at/by`, autoria, `row_version` | `(table_id, version_number)` único; `(table_id, effective_from)` único entre publicadas (índice parcial); `CHECK (status = 1 OR composition_hash IS NOT NULL)`; FK `RESTRICT` |
| `license_price_bands` | `version_id`, `ordinal`, `from_quantity`, `to_quantity` (nulo = sem limite), `unit_price numeric(14,2)` | PK `(version_id, ordinal)`; `CHECK (from_quantity ≥ 1)`; `CHECK (to_quantity IS NULL OR to_quantity ≥ from_quantity)`; `CHECK (unit_price ≥ 0.01 AND unit_price ≤ 99999999.99)` (H13, H20); FK `RESTRICT` |

**Validação das faixas** (rascunho e publicação; o endpoint de validação devolve **todos** os erros com o índice da faixa): ao menos uma; a primeira em **1** (H11, `commercial.bands-must-start-at-one`); `deᵢ = atéᵢ₋₁ + 1` (`commercial.bands-gap` / `commercial.bands-overlap`); só a **última** pode ter `até` nulo (`commercial.only-last-band-unbounded`); `até ≥ de`; última faixa finita ⇒ `até ≤ 100.000`; preços no intervalo técnico e > 0 (`commercial.invalid-amount`).

### 7.3. Vigência e publicação

- Vigente numa data *D* = a **publicada** de maior `effective_from ≤ D`; o fim é implícito (início da seguinte).
- Publicar exige `effective_from ≥ hoje_comercial` (H15; `commercial.retroactive-date`) e **maior** que o de todas as publicadas da tabela.
- Contratos ficam presos à **versão** referenciada (014.4); publicar não altera contratos (TC-2A-21).
- Tabela padrão: só ativa e com versão publicada vigente ou futura (`commercial.default-requires-published-version`); troca em uma transação; arquivar a padrão é recusado. A padrão apenas **sugere** a tabela de novos contratos preparatórios.

### 7.4. Imutabilidade integral (H14; correção 4.2)

| Operação contra versão publicada | Aplicação | Banco |
|---|---|---|
| Alterar qualquer coluna da versão (inclusive `effective_from`, `minimum_quantity`, `composition_hash`, `status` de volta a Rascunho) | 422 `commercial.version-immutable` | gatilho `BEFORE UPDATE` em `license_price_table_versions`: se `OLD.status = 2`, recusa **qualquer** atualização |
| Excluir a versão | 422 | gatilho `BEFORE DELETE`: recusa se `OLD.status = 2`; FK `RESTRICT` de contratos |
| **Incluir** faixa | 422 | gatilho `BEFORE INSERT` em `license_price_bands`: lê a versão-mãe **`FOR SHARE`** e recusa se publicada |
| **Alterar** faixa (preço, limites, ordinal) | 422 | gatilho `BEFORE UPDATE`: recusa se a versão de `OLD` **ou** de `NEW` for publicada (impede também **mover** faixa para dentro ou para fora de uma versão publicada) |
| **Excluir** faixa | 422 | gatilho `BEFORE DELETE`: recusa se a versão de `OLD` for publicada |
| `TRUNCATE` das tabelas de versões ou faixas | não existe na aplicação | gatilho `BEFORE TRUNCATE` (por instrução) que sempre recusa |
| Publicação concorrente com edição do rascunho | a publicação toma `FOR UPDATE` da versão, revalida as faixas e grava `composition_hash` na mesma transação | o `FOR SHARE` do gatilho de faixa **espera** o `FOR UPDATE` da publicação e, depois do commit, vê a versão publicada e recusa: nenhuma faixa entra depois da validação (TC-2A-07) |

**Integridade verificável:** `composition_hash` = SHA-256 da serialização canônica (moeda, `effective_from`, `minimum_quantity`, faixas ordenadas). Teste e homologação recalculam e comparam (TC-2A-69); o histórico do contrato grava o hash da versão usada. **Limite declarado:** quem tem privilégio de dono do banco pode desativar gatilhos; isso está fora do alcance da aplicação e é coberto pela gestão de acesso ao banco.

### 7.5. Endpoints

| Rota | Permissão |
|---|---|
| `GET /platform/commercial/price-tables`, `GET …/{tableId}` | `PlatformCommercialRead` |
| `POST /platform/commercial/price-tables`; `PUT …/{tableId}` (`row_version`) | `PlatformPriceTableManage` |
| `POST …/{tableId}/default`; `POST …/{tableId}/archive` (confirmação + motivo) | `PlatformPriceTableManage` |
| `POST …/{tableId}/versions` (rascunho, opcionalmente copiado); `PUT …/versions/{versionId}` (só rascunho; substitui o conjunto de faixas inteiro); `POST …/validate`; `POST …/publish` (confirmação + motivo; irreversível); `DELETE …/versions/{versionId}` (só rascunho) | `PlatformPriceTableManage` |
| `GET /platform/commercial/reasons` (catálogo de motivos, §13.3) | `PlatformCommercialRead` |

Nomes sem `limit`, `registration`, `user-policy`, `max-users`, `habilita` (TC-2A-53).

### 7.6. Concorrência, auditoria e aceitação

Concorrência: §14. Auditoria: eventos `identity.license.price-table.*` e `identity.license.price-version.*` na outbox, na mesma transação, **sem preços** (§13.1). **Aceitação do B1:** faixas inválidas recusadas com o erro certo; preço zero recusado; vigência retroativa recusada; versão publicada imutável pela aplicação **e** pelo banco em **todas** as operações do §7.4 (inclusive inclusão e movimentação de faixa, por SQL direto e sob concorrência); no máximo uma padrão; hash recalculável; outbox atômica; permissões conforme H17.

---

## 8. B2 — Estrutura contratual preparatória

### 8.1. Persistência

| Tabela | Colunas | Restrições |
|---|---|---|
| `license_contracts` | `id`, `tenant_id`, `status` (1 Em preparação, 9 Descartado), `currency_code`, `price_table_id`, `price_table_version_id`, `licensed_quantity`, `planned_start_date`, `planned_end_date` (nulo = indeterminado), autoria, `discarded_at/by`, `row_version` | `CHECK (status IN (1, 9))`; índice único parcial `(tenant_id) WHERE status = 1`; FK para versão (a aplicação exige publicada); `1 ≤ licensed_quantity ≤ 100.000`; `planned_end_date ≥ planned_start_date` |
| `license_special_conditions` | `id`, `contract_id`, `tenant_id`, `kind` (1 percentual, 2 fixo, 3 negociada), `percent numeric(7,4)`, `amount numeric(18,2)`, `valid_from date`, `valid_until date` (**exclusivo**; nulo = indeterminada), `status` (1 Registrada, 2 Cancelada), autoria, `cancelled_at/by`, `row_version` | coerência tipo × valor (`CHECK`); `0 < percent ≤ 100`; `amount ≥ 0` (fixo > 0); **`CHECK (EXTRACT(DAY FROM valid_from) = 1)`** e idem para `valid_until`; `valid_until > valid_from`; gatilho de não sobreposição (§8.4) |
| `license_contract_history` | `id`, `contract_id`, `tenant_id`, `sequence`, `kind`, `reference_date`, instantâneo (quantidade, tabela, versão, `composition_hash`, moeda, condição vigente, composição calculada com variante e valores, `calculation_rule_version`, `commercial_time_zone`), `actor_id`, `reason_code`, `occurred_at` (UTC) | somente acréscimo (gatilho recusa UPDATE, DELETE e TRUNCATE); `(contract_id, sequence)` único |

As linhas carregam o `tenant_id` do **cliente**, mas são lidas e escritas **somente** pelo serviço comercial no contexto da plataforma, com o `tenant_id` obtido do **registro** do Tenancy pelo `slug` da rota (nunca do corpo). Nenhuma rota de tenant as expõe (TC-2A-45).

### 8.2. Tenants elegíveis (H16)

Tenants **comerciais** existentes, **inclusive legados** sem política; o tenant técnico é recusado (`commercial.platform-tenant-not-licensable`). A situação operacional do tenant não é condição nem é alterada. Preparar contrato para legado **não** muda limite, vagas, permissões, classificação comercial nem situação; não gera cobrança nem ativação.

### 8.3. Operações

`IContractPreparationService`: `CreateAsync`, `UpdateAsync` (quantidade, versão, datas planejadas), `DiscardAsync`, `AddConditionAsync`, `ScheduleConditionEndAsync`, `CancelConditionAsync`, `GetAsync`, `GetHistoryAsync(asOf?)`.

- **Alteração de quantidade com negociada vigente ou futura** (H06): exige `negotiatedFeeReview` explícito (`keep` ou novo valor, que encerra a negociada atual no fim do mês e registra a nova a partir do mês seguinte, por H10); sem ele ⇒ 422 `commercial.review-required.negotiated-fee`.
- **Alteração que tornaria um desconto fixo vigente ou futuro maior que o bruto** (H05): 422 `commercial.review-required.fixed-discount` (o desconto contratado é preservado; a revisão é expressa — encerrar ou substituir a condição).
- **Troca de versão:** só para versão publicada da mesma moeda; registra histórico com o novo hash.

### 8.4. Condições especiais: regras temporais e não sobreposição (H10; correção 4.5)

**Modelo:** intervalo **semiaberto** `[valid_from, valid_until)`, ambos no **dia 1** de um mês comercial; `valid_until` nulo = indeterminada. Condições **canceladas** saem do cálculo e permanecem no histórico. "Encerrada" **não** é estado gravado: deriva de `valid_until ≤ data de referência`.

| Regra | Detalhe |
|---|---|
| R-C1 início | `valid_from` = dia 1 de um mês ≥ mês de `planned_start_date`; e, se `hoje_comercial` já passou do início planejado, ≥ **mês seguinte** a `hoje_comercial` (nenhuma mudança alcança mês comercial já iniciado) |
| R-C2 encerramento programado | `valid_until` = dia 1 de um mês **futuro** (≥ mês seguinte a `hoje_comercial`) e > `valid_from`; só para condição Registrada com `valid_until` nulo ou posterior |
| R-C3 cancelamento | só **antes** de `valid_from` (`hoje_comercial < valid_from`); depois disso, só encerramento programado |
| R-C4 valores | não se alteram valores de condição registrada: troca = encerrar + registrar nova (histórico completo) |
| R-C5 não sobreposição | para o mesmo contrato, nenhum par de condições **Registradas** com `[f₁, u₁) ∩ [f₂, u₂) ≠ ∅` (u nulo = +∞). Uma indeterminada impede qualquer posterior até ser encerrada |
| R-C6 tipos | uma só por vez, de qualquer tipo: **negociada não acumula com desconto** (H06) |
| R-C7 sem proporcional | a condição vale para meses inteiros; o motor usa a condição vigente no **dia 1** do mês da referência (H10) |
| R-C8 fixo | registro só com `v ≤ B` na quantidade e versão do contrato (H05) |

**Garantia sob concorrência (sem extensão):** (1) a aplicação trava a linha do contrato (`SELECT … FOR UPDATE`) antes de ler as condições e gravar; (2) **defesa no banco:** gatilho `BEFORE INSERT OR UPDATE` em `license_special_conditions` que **primeiro trava a linha do contrato** (`PERFORM … FOR UPDATE`) e **depois** procura sobreposição com as Registradas. Sob `READ COMMITTED`, a consulta do gatilho, executada após a espera pela trava, enxerga as linhas confirmadas pela transação concorrente; assim duas inserções sobrepostas — inclusive por **SQL direto** — nunca são ambas aceitas (TC-2A-20, TC-2A-63). **Não** se usa `EXCLUDE USING gist` (exigiria a extensão `btree_gist`, não autorizada).

**Consulta por data de referência (`asOf`):** devolve a versão do contrato registrada e a condição Registrada com `valid_from ≤ asOf < valid_until`, segundo o **conhecimento atual**; o histórico lista todos os registros com `occurred_at` (o que se sabia e quando). Consequências avaliadas: cancelamentos não "apagam" o passado (ficam no histórico); encerramentos programados aparecem nas consultas de datas posteriores; datas comerciais gravadas não mudam com o fuso (H08).

### 8.5. Composição exibida no contrato

Calculada pelo motor (§6.3), com a variante do §6.4; avisos de revisão (H05, H06) exibidos, nunca convertidos em valores negativos ou créditos.

### 8.6. Ocupação agregada (H18)

`GET` do contrato devolve um bloco **`seatSummary`** — só contagens, nenhum identificador ou dado de usuário:

| Situação do tenant | `limitKind` | `limit` | `occupied` | `available` |
|---|---|---|---|---|
| Política com limite | `Limited` | n | ocupadas | `max(n − ocupadas, 0)` e `exceededBy = max(ocupadas − n, 0)` |
| Política sem limite (`MaxUsers` nulo) | `Unlimited` | **nulo** | ocupadas | **nulo** ("Ilimitado") |
| Sem política (legado) | `LegacyUnlimited` | **nulo** | ocupadas | **nulo** ("Ilimitado — legado") |

Nunca se converte ilimitado em zero (TC-2A-65). A leitura usa a mesma contagem de vagas da visão geral (sem nova regra de ocupação) por uma porta **só de leitura**.

### 8.7. Endpoints, auditoria e aceitação

| Rota | Permissão |
|---|---|
| `GET /platform/companies/{slug}/commercial/contract` (com `seatSummary`); `GET …/contract/history?asOf=AAAA-MM-DD` | `PlatformCommercialRead` |
| `POST …/contract`; `PUT …/contract`; `POST …/contract/discard` | `PlatformContractManage` |
| `POST …/contract/conditions`; `POST …/conditions/{id}/schedule-end`; `POST …/conditions/{id}/cancel` | `PlatformDiscountManage` |

Auditoria: `identity.license.contract.*` e `identity.license.condition.*`, sem valores, na outbox e na mesma transação do histórico. **Aceitação do B2:** estados só 1 e 9 (também por SQL); um preparatório por tenant; legado aceito sem efeito; condições alinhadas e sem sobreposição (aplicação, SQL direto e concorrência); revisão expressa exigida (H05, H06); histórico somente acréscimo e consulta por data correta; `seatSummary` correto nos três casos; **TC-2A-40 verde**.

---

## 9. B3 — Motor de cálculos e simulações

### 9.1. Núcleo

`Core/Domain/Licensing/Pricing`: `PriceCalculator` (passos 1–5), `ProrationCalculator` (6–7), `CommercialPeriod` (mês civil a partir de uma data), valores de domínio `Money`, `Percentage`, `CurrencyCode`, `CommercialRounding.HalfUp2` (ponto único), `MonthlyComposition` (variantes do §6.4), `CalculationBreakdown`. **Puro:** sem banco, sem relógio; datas e período entram como parâmetros.

### 9.2. Simulações

`ICommercialSimulationService`; `POST /platform/commercial/simulations/{quote|expansion|reduction|readjustment}`; permissão `PlatformCommercialRead`; **nada é gravado** (TC-2A-60); a resposta traz `fingerprint` (SHA-256 dos insumos canônicos + `calculation_rule_version`) para a 07.2B vincular aceitação, **sem** criar tabela de simulações agora.

| Simulação | Entradas | Saída |
|---|---|---|
| Cotação | versão (ou tabela + data), quantidade, condição hipotética | parcelas, composição, mínimo contratual informativo (aviso se abaixo, H11) |
| Ampliação | contrato preparatório ou cenário; eventos (nova quantidade, data de disponibilização), todos no mesmo mês comercial ou em meses distintos (um bloco por mês) | por evento: `L_antes`, `L_depois`, `Δ`, `r`, `n`, `A_exato` (10 casas), `A`; total por mês |
| Redução | quantidade atual → nova; `seatSummary` informativo | nova `L` a partir do mês seguinte; aviso se a ocupação supera a nova quantidade (G05, sem efeito); sinais de revisão (H05, H06) |
| Reajuste | **individual** (um contrato ou cenário) ou **coletivo** (contratos preparatórios de uma versão de origem); versão de destino; **data de efeito = dia 1 de mês civil futuro** (senão 422 `commercial.readjustment-date`) | `L` atual × `L` nova por contrato; condições respeitadas (a negociada permanece e mostra a nova referência, H06) |
| Negociada hipotética (H06) | em ampliação ou redução, campo opcional `hypotheticalNegotiatedFee` | composição com a negociada hipotética, rotulada "hipotética" |

**Aceitação do B3:** todos os casos do §15.2 verdes; nenhum `double`; resultados idênticos entre simulação, prévia e histórico.

---

## 10. B4 — Interfaces administrativas

Área **"Comercial"** no painel `/plataforma` (item no `menu.ts` por permissão + telas no `PlataformaApp`): (1) Tabelas; (2) Detalhe da tabela (versões, editor de faixas com a validação do servidor por linha, prévia, publicação com aviso de irreversibilidade e motivo); (3) Empresa → Comercial (contrato preparatório, composição com a variante correta, condições com meses, histórico por data, `seatSummary`); (4) Simulador (cotação, ampliação multievento, redução, reajuste individual e coletivo, negociada hipotética; detalhamento com as identidades do §6.7); (5) Auditoria comercial (filtro `identity.license.*`).

**Princípios:** sem aritmética monetária no frontend; formatador pt-BR que opera sobre a **cadeia** decimal (`"2075.00"` → `R$ 2.075,00`, sem converter para número); "Ilimitado" exibido como texto, nunca 0; negociada acima da tabela mostrada como "acima da tabela", nunca como desconto negativo; ações exibidas conforme as permissões efetivas do servidor (princípio do BL-65); motivos do catálogo oficial; faixa de "registro preparatório"; 1440, 1024, 800 e 390 px; **nenhuma tela comercial para o tenant**.

---

## 11. Permissões (H17)

| Permissão (nome técnico proposto; valores ≥ 40 no enum) | Administrador | Comercial | Visualizador |
|---|---|---|---|
| `PlatformCommercialRead` — consulta comercial (tabelas, contratos, histórico, simulador, `seatSummary`) | Sim | Sim | Sim |
| `PlatformPriceTableManage` — gestão de tabelas | Sim | Sim | Não |
| `PlatformContractManage` — gestão de contratos preparatórios | Sim | Sim | Não |
| `PlatformDiscountManage` — gestão de condições especiais | Sim | Sim | Não |
| `PlatformCommercialAuditRead` — auditoria comercial | Sim | Sim | Não |

**Compatibilidade [verificado]:** os três papéis existem (`Role.cs:21-27`) e só ganham permissões novas; nenhuma permissão atual é retirada. Entram em `Permission`, `PlatformPermissions` (logo, descartadas pelo `SessionAuthenticator` fora do tenant técnico), `PermissionCatalog` e `RolePermissions`. Modelo híbrido preservado: concessões e **restrições individuais** prevalecem (um `Deny` individual continua negando). **Separações:** nenhuma permissão comercial alcança conversas, usuários individuais, filas ou dados operacionais (o único dado operacional exposto é o agregado do §8.6); permissões operacionais dos tenants não alcançam `/platform/*`. **Formalização:** ADR 0045 **Proposto** (§22), sem promoção a Aceito. **Aplicação aos operadores existentes:** AMB-2A-01 (§20.2). Reservadas para a 07.2B e **não criadas**: reajuste executado, experimentação, autocontratação, permissões comerciais do tenant (PI-07). BL-28 (2FA) permanece requisito antes da exposição pública, mais crítico com estas permissões.

---

## 12. Migrations, retenção e rollback

| Ordem | Migration (ilustrativa) | Conteúdo | Bloco |
|---|---|---|---|
| 1 | `Licensing01_PriceTables` | três tabelas do catálogo, índices, `CHECK`s, gatilhos de imutabilidade (§7.4) e da moeda | B1 |
| 2 | `Licensing02_PreparatoryContracts` | contratos (`CHECK (status IN (1, 9))`), condições (alinhamento, gatilho de não sobreposição), histórico (somente acréscimo) | B2 |

Somente criação; nenhuma linha inserida (**nenhum contrato para legados**, TC-2A-41); nenhuma FK de tabelas existentes para as novas; aplicação com backup e só depois de autorizada; ensaio em banco descartável. **Rollback:** sem `Down` destrutivo; a versão anterior do código não lê as tabelas novas (aditivas), e a suíte da 07.1 continua verde com elas vazias; remoção física só por migration própria autorizada. **Retenção** (`RetentionInventory`): catálogo, contratos e condições = `Configuration`; histórico = `LegalRecord`; o pós-encerramento continua **PI-04** (07.2B).

---

## 13. Auditoria, autoridade e motivos

### 13.1. Auditoria transacional (H21)

- **Mesma tabela, mesmo Worker:** `PendingAudit` gravado em `identity.audit_outbox` e entregue pelo `IdentityAuditOutbox` existente. Nenhum mecanismo paralelo.
- **Gravação:** novo método da porta `ILicensingStore`, `AddPendingAuditAsync`, que exige **transação aberta do `IdentityDbContext` com a trava de autoridade da plataforma detida** (§13.2) — análogo ao guarda atual, que exige a trava de admissão; sem ela, falha fechada. O método existente do `IUserAdminStore` **não muda** (garantias da 07.1 preservadas).
- **Atomicidade:** operação comercial + histórico + `PendingAudit` na **mesma transação**; falha injetada em qualquer passo ⇒ nada gravado (TC-2A-12, 24).
- **Conteúdo:** operador, operação, identificadores, versão, hash, tenant-alvo, código de motivo; **sem preços nem valores de condição** (PROPOSTAS §15). Recusas por permissão: `Denied` direto (padrão vigente).

### 13.2. Revalidação da autoridade comercial sob concorrência (correção 4.3)

**Problema.** Uma releitura isolada não prova nada: entre a releitura e o commit, outra transação pode revogar a permissão, desativar o operador ou revogar a sessão, e a escrita comercial confirmaria **depois** da revogação.

**Desenho.**
1. **Borda:** `RequirePlatformAsync` (contexto de **usuário** do tenant técnico, permissão no escopo nulo).
2. **Transação comercial:** abre transação no `IdentityDbContext` e toma **`pg_advisory_xact_lock_shared`** na **mesma chave** `identity.user-admission|{tenant técnico}`. Todas as mudanças de autoridade de operador já tomam essa chave em modo **exclusivo** (§5, `PlatformOperatorService` via `RunExclusiveAsync`). Compartilhado × exclusivo **conflitam**; compartilhado × compartilhado **não**: operações comerciais concorrentes não se bloqueiam entre si.
3. **Sob a trava:** relê o operador (ativo), suas concessões e ajustes (padrão `FreshAuthorityAsync`) **e** a sessão da requisição (não revogada, não expirada); autoridade efetiva = **interseção** entre o contexto da requisição e o estado relido; sem a permissão exigida ⇒ `Denied` + 403, nada gravado.
4. **Escrita comercial, histórico e outbox** na mesma transação; **commit libera a trava.**

**Prova (linearização).** Seja *X* uma mudança de autoridade (revogar permissão, desativar, revogar sessão) e *C* uma operação comercial. *X* detém a trava exclusiva do início ao commit; *C* detém a compartilhada do momento da releitura ao commit. Os dois intervalos **não se sobrepõem**. Logo: ou *C* confirma **antes** de *X* começar a mudar a autoridade (a operação ocorreu quando o operador ainda tinha a permissão — ordem legítima), ou *C* toma a trava **depois** do commit de *X* e a releitura enxerga a revogação (recusa). Não existe execução em que *C* confirme com autoridade já revogada. TC-2A-51 e TC-2A-73 provam os dois ramos com barreiras determinísticas, e TC-2A-72 prova que nenhum caminho altera autoridade de operador sem a trava exclusiva (inventário; ver "não verificado" do §5).

**Por que não disputa a trava de admissão desnecessariamente (H21):** a chave é a do **tenant técnico**, que **não tem vagas comerciais** (ADR 0043 §1); a trava de admissão de **clientes** nunca é tomada; o modo compartilhado não serializa operações comerciais entre si. **Alternativa descartada:** chave nova `identity.platform-authority` — exigiria alterar todas as operações de operador existentes (risco de regressão nas garantias da Etapa 02 e da 07.1).

**Ordem de travas (sem inversão):** trava compartilhada da plataforma → linhas comerciais (`FOR UPDATE`). Nenhum caminho comercial toma trava de cliente, estrutural ou de Tenancy; nenhuma chamada a outro módulo com a trava detida (a leitura agregada do §8.6 e a resolução do tenant-alvo acontecem **antes** da transação, e o `tenant_id` resolvido é revalidado por chave natural dentro dela). TC-2A-72 acrescenta o caminho ao teste de ordem das travas.

**Separação comercial × operacional:** as permissões comerciais só existem no tenant técnico (descartadas fora dele); a autorização comercial nunca consulta permissões de tenant cliente; as rotas comerciais não alcançam conversas, usuários individuais ou filas (TC-2A-74); a única leitura de dado de cliente é o agregado de vagas (H18).

### 13.3. Motivos predefinidos (H19)

Fonte única no backend (`SensitiveOperation`: novos `SensitiveKind` comerciais, códigos com descrição, mapa operação→tipo), validação no backend, **sem texto livre**, exposta por `GET /platform/commercial/reasons`. Correspondência (nomes técnicos ilustrativos, rótulos definitivos no catálogo):

| Operação | Motivos admissíveis |
|---|---|
| Publicar versão | nova tabela comercial; revisão de preços; correção de configuração |
| Definir tabela padrão | mudança de política comercial; correção de configuração |
| Arquivar tabela | tabela descontinuada; correção de configuração |
| Preparar contrato | nova contratação em preparação; preparação de regularização de legado |
| Alterar contrato preparatório (quantidade, versão, datas) | negociação com o cliente; revisão de quantidade; troca de versão da tabela; correção de configuração |
| Descartar contrato preparatório | desistência do cliente; registro duplicado ou incorreto; correção de configuração |
| Registrar condição especial | negociação comercial; retenção de cliente; correção de configuração |
| Programar encerramento de condição | fim da negociação; revisão comercial; correção de configuração |
| Cancelar condição futura | negociação cancelada; correção de configuração |
| Revisão expressa da negociada ou do fixo (H05, H06) | revisão por ampliação/redução; correção de configuração |

Código de outra operação ou inexistente ⇒ 422 `commercial.invalid-reason` (TC-2A-66). Criar/renomear tabela, criar/editar/excluir rascunho e simular **não** exigem motivo (sem efeito irreversível), mas são auditados.

### 13.4. Histórico

Somente acréscimo; instantâneo completo com variante de composição, valores calculados, `calculation_rule_version`, `composition_hash` e `commercial_time_zone`; consulta por data conforme §8.4; nunca recalculado.

---

## 14. Erros e concorrência

| Situação | Mecanismo | Resultado |
|---|---|---|
| Edição concorrente de rascunho, tabela ou contrato | `row_version` | 409 `commercial.stale` |
| Publicações concorrentes da mesma tabela | `FOR UPDATE` da tabela + índice único de vigência | uma vence; 409 |
| Inclusão/alteração de faixa × publicação | `FOR UPDATE` (publicação) × `FOR SHARE` (gatilho) | a faixa é recusada após a publicação |
| Trocas concorrentes da padrão | índice único parcial | no máximo uma; 409 |
| Dois contratos preparatórios | índice único parcial | 409 `commercial.contract-exists` |
| Duas condições sobrepostas (aplicação ou SQL) | `FOR UPDATE` do contrato + gatilho que trava o contrato | 409 `commercial.condition-overlap` |
| Mudança de autoridade × operação comercial | trava exclusiva × compartilhada (§13.2) | ordem linearizável; recusa se revogada antes |
| Operações comerciais entre si | trava compartilhada | sem bloqueio mútuo (TC-2A-72) |
| Operação comercial × admissão de usuário em cliente | nenhuma trava comum | sem interferência (TC-2A-44) |

As validações temporais usam o `TimeProvider` lido **depois** de obtidas as travas (cf. R02-03), em data comercial. **Códigos:** 403; 404; 409 `stale`, `contract-exists`, `condition-overlap`, `default-conflict`; 422 `bands-*`, `version-immutable`, `currency-mismatch`, `quantity-above-table`, `invalid-amount`, `retroactive-date`, `readjustment-date`, `condition-alignment`, `condition-not-cancellable`, `review-required.fixed-discount`, `review-required.negotiated-fee`, `default-requires-published-version`, `platform-tenant-not-licensable`, `invalid-reason`. **Idempotência:** unicidade + `row_version`; `license_operations` fica para a 07.2B.

---

## 15. Testes automatizados

### 15.1. Camadas

Unitários do domínio e do motor (tabulados com valores sintéticos "estranhos" e por **propriedades**); integração com **PostgreSQL real em banco descartável** (gatilhos, índices, concorrência com barreiras, outbox, permissões, isolamento, invariantes); arquitetura (conjuntos **não vazios**); frontend (vitest); **mutações temporárias** nos pontos críticos (`ToEven` no lugar de `AwayFromZero`, `r` sem `+1`, validação de lacuna, gatilhos de imutabilidade e de sobreposição, `CHECK` de estado, trava compartilhada omitida, variante negociada lida como desconto). **Dados exclusivamente sintéticos**; o exemplo ER do §6.6 só no TC-2A-71, rotulado.

### 15.2. Catálogo (TC-2A-01 a 74)

**Legenda:** *R* = revisado nesta revisão; *N* = novo.

| TC | Bloco | Verificação | Decisões |
|---|---|---|---|
| 01 *R* | B1 | Primeira faixa ≠ 1 recusada; faixas contíguas aceitas | H11 |
| 02 *R* | B1 | Ilimitada só na última; última finita aceita (≤ 100.000) | H12, H20 |
| 03 | B1 | Lacuna, sobreposição e ordem inválida recusadas com o índice da faixa | 014.4 |
| 04 *R* | B1 | Preço 0,00 recusado; 0,01 e 99.999.999,99 aceitos; 100.000.000,00 recusado | H13, H20 |
| 05 *R* | B1 | Versão publicada (usada **ou não**): editar e excluir pela aplicação ⇒ 422 | H14 |
| 06 *R* | B1 | SQL direto: UPDATE de qualquer coluna da versão publicada, DELETE da versão, UPDATE/DELETE de faixa ⇒ recusados pelo banco | H14 |
| 07 *R* | B1 | SQL direto: **INSERT** de faixa em publicada, **mover** faixa de/para publicada, TRUNCATE ⇒ recusados; inclusão concorrente com a publicação ⇒ recusada após o commit | H14 |
| 08 | B1 | No máximo uma padrão; padrão exige versão publicada; arquivar a padrão recusado | 014.4 |
| 09 *R* | B1 | `effective_from` < hoje comercial recusado; = hoje aceito; resolução da vigente por data | H15, H08 |
| 10 | B1 | Publicações concorrentes da mesma tabela ⇒ uma | — |
| 11 *R* | B1 | Rotas do B1 × papéis e ajustes individuais conforme a tabela do §11 | H17 |
| 12 *R* | B1 | Falha injetada entre escrita e outbox ⇒ nada gravado; evento sem preços | H21 |
| 13 | B2 | Contrato só nos estados 1 e 9 pela aplicação | H01, H03 |
| 14 | B2 | SQL direto com estado 2 ⇒ `CHECK` recusa | H03 |
| 15 | B2 | Dois preparatórios simultâneos para o mesmo tenant ⇒ um | — |
| 16 | B2 | Tenant técnico recusado | 014.14 |
| 17 | B2 | Isolamento: contrato de A nunca aparece em consulta de B; `tenant_id` só pelo registro | — |
| 18 *R* | B2 | Rotas do B2 × papéis conforme §11 | H17 |
| 19 *R* | B2 | Condição sobreposta recusada; `valid_from`/`valid_until` fora do dia 1 recusados | H10 |
| 20 *R* | B2 | Duas condições sobrepostas concorrentes pela aplicação ⇒ uma | H10 |
| 21 | B2 | Nova versão publicada não altera contrato, composição nem histórico | 014.4 |
| 22 | B2 | Consulta por data de referência devolve o estado gravado | 014.10 |
| 23 | B2 | Histórico: UPDATE, DELETE, TRUNCATE por SQL recusados | 014.10 |
| 24 *R* | B2 | Outbox atômica com histórico; sem valores no evento | H21 |
| 25 | B3 | Transições de faixa (último de uma, primeiro da seguinte) | 014.2 |
| 26 | B3 | q = 1; q no topo de faixa finita | — |
| 27 | B3 | Última ilimitada com q grande (≤ 100.000) | H12 |
| 28 *R* | B3 | Última finita: q acima ⇒ 422 em cotação **e** em contrato; sem extrapolação | H12 |
| 29 *R* | B3 | Percentual com meio centavo: B 10,00, d 1,2500 % ⇒ `L_exato` 9,875 ⇒ L 9,88, D 0,12 (arredondando só a final) | H04 |
| 30 | B3 | Proporcional com dízima | H02 |
| 31 | B3 | Lote sintético comparado com `round(numeric, 2)` do PostgreSQL | H02 |
| 32 *R* | B3 | Cada variante de composição com seus campos (§6.4) | H04–H06 |
| 33 *R* | B3 | Fixo > bruto: registro recusado; simulação ⇒ 0,00 + aviso; fixo contratado inalterado; sem crédito; `R` negativo ⇒ erro de invariante | H05 |
| 34 *R* | B3 | Propriedade: descontos com `L ≥ 0` e `0 ≤ D ≤ B`; negociada sem campo de desconto | H04–H06 |
| 35 *R* | B3 | Meses de 28, 29, 30 e 31 dias; disponibilização no dia 1 (`r = n`) e no último (`r = 1`); período derivado do mês civil | H07 |
| 36 | B3 | Três ampliações no mês, duas no mesmo dia; total = Σ `Aⱼ` | 014.17 |
| 37 | B3 | Moeda da tabela imutável (aplicação e gatilho) | H02 |
| 38 *R* | B3 | Divergência de moeda: teste de domínio com moeda fictícia habilitada só no teste; integração: contrato/versão divergentes ⇒ 422 | H02 |
| 39 | B3 | Moeda fora da lista ⇒ 422 | H02 |
| 40 | B2–B4 | Instantâneo operacional idêntico após todos os fluxos | H01, H03 |
| 41 | B1–B2 | Migrations não inserem linhas | H01-5 |
| 42 | — | Teste de enumeração de rotas do tenant verde e não vazio | ADR 0042 §3 |
| 43 | B2 | Preparatório com quantidade ≠ limite não altera limite nem admissão | H01-3 |
| 44 | B2 | Admissão em cliente concorrente com operações comerciais: sem trava comum | H21 |
| 45 | B1–B4 | Sessão de empresa ⇒ 403 em todas as rotas comerciais (enumeração não vazia) | ADR 0043 |
| 46 | B3 | Simulação = prévia = histórico para os mesmos insumos | H02-7 |
| 47 | B4 | Frontend exibe a cadeia sem recálculo; "Ilimitado" como texto | H02-6, H18 |
| 48 | — | Arquitetura: `Licensing` sem referência a escrita de vagas, gate ou Tenancy | H01-7 |
| 49 | — | Arquitetura: sem `double`/`float` em tipos comerciais | H02-1 |
| 50 | — | Retenção: tabelas novas classificadas | PI-04 (parcial) |
| 51 *R* | B1–B2 | Revogação de permissão confirmada **antes** ⇒ operação comercial recusada sob a trava; revogação que chega **durante** ⇒ aguarda a operação comercial (que confirma antes); barreiras determinísticas | H21 |
| 52 | — | Classificação obrigatória dos métodos públicos comerciais quanto à autoridade sob a trava | H21 |
| 53 | — | Regex de `UsuariosApiTests.cs:131,147` verdes com as rotas e permissões novas | ADR 0042 §3 |
| 54 *N* | B3 | Negociada **acima** da tabela: `variation` positiva, aviso, nenhum desconto negativo | H06 |
| 55 *N* | B2–B3 | Negociada abaixo e igual; tentativa de desconto simultâneo ⇒ sobreposição recusada | H06 |
| 56 *N* | B2 | Alteração de quantidade com negociada sem revisão ⇒ 422; com `keep` ou novo valor ⇒ histórico correto | H06 |
| 57 *N* | B2 | Alteração que tornaria fixo > bruto ⇒ 422 revisão; condição preservada | H05 |
| 58 *N* | B3 | Percentual 100,0000 % ⇒ L 0,00, D = B; fixo = B ⇒ L 0,00 | H05 |
| 59 *N* | B3 | Reajuste: data ≠ dia 1 de mês futuro ⇒ 422; individual e coletivo; condições respeitadas | H09 |
| 60 *N* | B3 | Simulações não gravam nada (contagem de linhas antes/depois) | H09, H03 |
| 61 *N* | B1–B3 | Data comercial na virada UTC (ex.: 02:30 UTC = 23:30 do dia anterior em São Paulo); histórico grava o fuso; mudar a configuração não altera datas gravadas | H08 |
| 62 *N* | B2 | Encerramento programado no dia 1 futuro; cancelamento só antes do início; indeterminada bloqueia nova até encerrada | H10 |
| 63 *N* | B2 | Duas inserções sobrepostas por **SQL direto** em transações concorrentes ⇒ o gatilho recusa uma | H10 |
| 64 *N* | B2 | `asOf` com condição encerrada, cancelada e futura | H10, 014.10 |
| 65 *N* | B2 | `seatSummary`: limitado, ilimitado, legado (nulo, nunca zero); ocupação > limite ⇒ disponíveis 0 + excedente; resposta sem campos individuais (enumeração) | H18 |
| 66 *N* | B1–B2 | Motivos: cada operação aceita só os seus; inexistente, de outra operação ou texto livre ⇒ 422; catálogo único | H19 |
| 67 *N* | B3 | Máximos de H20 em C#, PostgreSQL, JSON e interface: produtos, somas, descontos, diferenças, proporcionais e soma de 100 eventos | H20 |
| 68 *N* | B1 | Permissões padrão por papel; `Deny` individual prevalece; aplicação aos operadores existentes conforme a resposta à AMB-2A-01 | H17 |
| 69 *N* | B1 | `composition_hash` gravado = recalculado; histórico do contrato referencia o hash | H14 |
| 70 *N* | B1–B3 | Mínimo contratual armazenado na versão, imutável, só informativo (aviso na simulação, nenhum efeito) | H11 |
| 71 *N* | B3 | Exemplo ER corrigido: 2.075,00; 2.715,00; 640,00; 350,97; e o independente 378,39 | correção 4.1 |
| 72 *N* | — | Arquitetura/integração: operações comerciais não se bloqueiam entre si; inventário de quem altera autoridade de operador (todos com trava exclusiva); ordem de travas sem inversão | H21 |
| 73 *N* | B1–B2 | Sessão do operador revogada ou operador desativado concorrentemente ⇒ recusa sob a trava | H21 |
| 74 *N* | — | Separação: permissões comerciais não dão acesso a usuários, conversas, filas nem a outras operações de plataforma; permissões de tenant não alcançam rotas comerciais | H17, 014.12 |

### 15.3. Cenários obrigatórios do Prompt 01 (§6) → casos

Faixas e transições: 25, 26, 01–03 · Última ilimitada: 02, 27, 28 · Frações de centavo: 29–31 · Descontos e negociada: 32, 33, 54–58 · Não acumulação: 19, 20, 55, 63 · Não negativos: 33, 34, 58 · Meses de durações diferentes: 35 · Várias ampliações: 36 · Imutabilidade: 05–07, 69 · Preços históricos: 21, 22, 64 · Consistência: 46, 47, 71 · Moeda: 37–39 · Legados e limites: 40–44, 65.

### 15.4. Validação

Por bloco: testes direcionados + regressão do Identity, da plataforma e de arquitetura. **Validação completa em uma única rodada** sobre a versão estabilizada, depois das correções da auditoria (METODOLOGIA §10), com BL-25 e BL-44 como ressalvas conhecidas.

---

## 16. Dependências e sequência de implementação (correção 4.6)

**Organização funcional preservada (H03):** B1, B2, B3, B4 continuam sendo os blocos de **disponibilização e aceitação**. **Ordem técnica** distinta:

| Passo técnico | Conteúdo | Pertence a | Por que antes |
|---|---|---|---|
| **T0** | Inventário de autoridade de operador (TC-2A-72) e esqueleto da trava compartilhada + outbox comercial (§13.1, §13.2) | B1 (fundação) | Toda escrita comercial depende dela |
| **T1** | **Núcleo do motor** (§9.1) com os testes unitários e de propriedades (TC-2A-25 a 36, 54, 58, 67, 71) | **B3** (núcleo) | Prévia do B1, validação do fixo e instantâneo do B2 usam o motor |
| T2 | Catálogo, versões, imutabilidade, padrão, permissões | B1 | — |
| T3 | Contrato preparatório, condições, histórico, `seatSummary` | B2 | Usa T1 e T2 |
| T4 | Simulações e endpoints (ampliação, redução, reajuste, negociada hipotética) | B3 (restante) | Usa T1–T3 |
| T5 | Telas | B4 | Usa T2–T4 |

**Aceitação por bloco:** o B3 só é aceito com T1 **e** T4; o B1, com T0 e T2. **Depois:** autoavaliação e validação direcionada → **auditoria independente consolidada do Codex** (proporcional ao risco médio da PROPOSTAS §13.3; foco em aritmética, imutabilidade integral, integridade, autoridade sob concorrência, permissões, isolamento e ausência de efeitos operacionais) → correções autorizadas → reauditoria restrita → validação completa única → homologação → encerramento com autorização expressa. Ponto de controle opcional do Codex após T1 + B1, se o proprietário preferir.

---

## 17. Critérios objetivos de aceitação e encerramento

1. Cálculos progressivos e proporcionais provados, inclusive frações de centavo, meses de 28 a 31 dias e o exemplo corrigido (TC-2A-25 a 36, 71).
2. Arredondamento Half Up em ponto único, com as identidades do §6.7 e as variantes do §6.4.
3. Faixas sem lacunas nem sobreposições, a partir de 1, preço > 0.
4. Versões publicadas **integralmente** imutáveis pela aplicação e pelo banco (TC-2A-05 a 07, 69).
5. Condições alinhadas a meses, sem sobreposição inclusive sob concorrência e SQL direto.
6. Autoridade comercial linearizável frente a revogações (TC-2A-51, 72, 73) e separação comercial × operacional (TC-2A-74).
7. Permissões efetivas conforme H17 e isolamento multi-tenant.
8. Legados preservados; **nenhuma** alteração em limites, vagas, usuários, sessões ou situação dos tenants (TC-2A-40 a 44, 65).
9. Nenhum valor comercial real no código, migrations, seeds de produção ou documentos.
10. Nenhum P0/P1 no escopo; auditoria independente e homologação **aprovadas pelo proprietário**; commit só com autorização expressa.

---

## 18. Questões empresariais da revisão 1 — situação

**Todas decididas em 09/12/2026** (§3.2; rastreabilidade no §24). Nenhuma pendência empresarial nova foi criada; a única ambiguidade remanescente está no §20.2.

## 19. Pendências das subetapas posteriores (preservadas, não antecipadas)

| Pendência | Classificação preservada | Interferência na 07.2A |
|---|---|---|
| PI-04 retenção pós-encerramento | 07.2B | Só a classificação de retenção das tabelas novas |
| PI-07 responsável comercial do tenant | 07.2B | Nenhuma |
| PI-08 marcação de ambientes | 07.2B | Nenhuma (tenants de demonstração seguem sem registro comercial) |
| D-01 / emenda ao ADR 0042 §3 | Exige ADR antes de funcionalidade com efeito | Nenhuma rota de tenant nova; TC-2A-42 |
| PB (ratificação técnica) | 07.2B | Sem suspensão nem gate |
| E07-01 a E07-04, E07-08 | P1/P2; gates da 07.2B | Nenhuma correção antecipada |
| R02-01 a R02-03 | P1 (07.2B) | A 07.2A não usa contrato como autorização (R02-02) e decide instantes após as travas (R02-03), sem resolvê-los |
| H05 (efetivação bloqueada sem regularização), H06/H09 (efetivações), H11 (mínimo aplicado) | Partes reservadas à 07.2B | Não implementadas; só sinais e simulação |
| BL-25, BL-28, BL-44, BL-64, BL-65 e demais | Preservados | BL-28 mais crítico; BL-25/44 ressalvas da validação; BL-65 orienta a interface |

---

## 20. Divergências, ambiguidade remanescente e interpretações adotadas

### 20.1. Divergências (situação após a revisão 2)

| Id | Divergência | Situação |
|---|---|---|
| DV-2A-01 | A PA §4.3 lista tabelas da 07.2B (programadas, experimentação, operações, situação comercial) | Não criadas; subconjunto compatível |
| DV-2A-02 | A PA §4.4 usa `UserAdmissionLock` do cliente | Não tomada na 07.2A; a 07.2B a tomará na ativação |
| DV-2A-03 | Não sobreposição idealmente por `EXCLUDE` | **Resolvida sem extensão:** trava do contrato na aplicação + gatilho que trava o contrato (§8.4) |
| DV-2A-04 | Auditoria sem valores × histórico com preços | Eventos sem valores; valores só no histórico de acesso controlado |
| DV-2A-05 | H02 não define negativos | Motor nunca arredonda negativos (§6.5) |
| DV-2A-06 | Nomes técnicos das permissões | Propostos (§11); padrão aprovado por H17; formalização no ADR 0045 Proposto |
| DV-2A-07 | Outbox exige a trava de admissão | **Resolvida por H21 + §13.1/§13.2**: guarda equivalente com a trava compartilhada da plataforma |
| DV-2A-08 | Operações de plataforma auditam direto | As comerciais usam a outbox; as existentes não mudam |
| DV-2A-09 | Motivos expostos só em rota de tenant | Rota de plataforma com a mesma fonte única (§13.3) |
| DV-2A-10 *(novo)* | Exemplo de 014.17 combinado com a tabela de 014.2 dava 378,39 em vez de 350,97 | **Corrigido** no plano; notas nos documentos de referência (§6.6, §22) |
| L-2A-01 | `SetLimitAsync` não relê o operador sob trava | Registrada para a 07.2B; não corrigida |

### 20.2. Ambiguidade remanescente (relevante)

**AMB-2A-01 — Alcance de H17 sobre operadores já existentes.** No código, as permissões de um papel são **calculadas a partir do papel** a cada sessão (`RolePermissions.Expand`): acrescentar as permissões comerciais aos papéis faz **todos** os operadores atuais com esses papéis as receberem no próximo login. H17 aprova essa configuração padrão **e** determina "não ampliar silenciosamente os privilégios dos operadores existentes". *Por que é relevante:* é ampliação de privilégio de segurança sobre contas reais da plataforma.

| Alternativa | Efeito | Custo |
|---|---|---|
| **A (recomendada)** — aplicar pelo papel, **de forma não silenciosa** | Antes de implantar, relatório dos operadores por papel e das permissões que ganharão; ADR 0045 registra a mudança; evento de auditoria por operador afetado na primeira aplicação; quem não deva recebê-las recebe `Deny` individual antes da implantação (mecanismo existente) | Baixo; usa o modelo existente |
| B — operadores existentes não recebem automaticamente | Migração de dados cria `Deny` individuais para as 5 permissões em todos os operadores atuais; liberação posterior caso a caso | Migração de dados em contas de plataforma; mais trabalho operacional |
| C — só por concessão explícita | Os papéis não mudam; toda permissão comercial é concedida individualmente | Contraria a configuração padrão aprovada |

**Recomendação: A**, que cumpre a configuração padrão e torna a ampliação explícita, auditada e reversível por operador. **Impeditiva** apenas do passo que registra as permissões nos papéis (T2).

### 20.3. Interpretações técnicas adotadas (a ratificar; não são pendências novas)

1. **H08 "configurável pela administração da plataforma":** chave de configuração de implantação (`Licensing:CommercialTimeZone`, IANA, validada na inicialização), mantida pela equipe que administra a plataforma; **sem** tela nem permissão novas. Uma tela de configuração seria funcionalidade adicional.
2. **H11 local do mínimo contratual:** atributo **da versão da tabela** (imutável com ela), só informativo na 07.2A. A forma de aplicação (inclusive se o contrato poderá ter mínimo próprio) é detalhamento da 07.2B.

---

## 21. Homologação funcional (roteiro planejado; dados exclusivamente sintéticos)

Ambiente isolado no padrão do `homologacao-etapa07-1`; tabelas e empresas "SINTÉTICO"; roteiro `HOMOLOGACAO-FUNCIONAL-ETAPA-07-2A.md` preparado na implementação.

| Passo | Verificação |
|---|---|
| HOM-2A-01 | Faixas inválidas (começo ≠ 1, lacuna, sobreposição, ilimitada no meio, preço 0) recusadas com mensagens legíveis |
| HOM-2A-02 | Publicar versão com vigência hoje; tentar vigência de ontem (recusa); tentar editar, incluir e excluir faixa da publicada (recusas); conferir o hash |
| HOM-2A-03 | Definir e trocar a padrão |
| HOM-2A-04 | Preparar contrato para empresa sintética **e** para um legado sintético; faixa "preparatório"; `seatSummary` limitado e ilimitado |
| HOM-2A-05 | Condição percentual a partir do mês seguinte; tentar outra sobreposta e datas fora do dia 1 (recusas); programar encerramento; cancelar uma futura |
| HOM-2A-06 | Negociada acima da tabela (aviso, sem desconto negativo); alterar quantidade sem revisão (recusa) e com revisão |
| HOM-2A-07 | Fixo: registrar acima do bruto (recusa); simular redução que o torna maior (0,00 + aviso) |
| HOM-2A-08 | Simulador: exemplo ER corrigido (2.075,00 → 2.715,00, Δ 640,00, 350,97), meses de 28 e 31 dias, várias ampliações, reajuste individual e coletivo no dia 1 do mês seguinte |
| HOM-2A-09 | Publicar nova versão e conferir que contrato e histórico não mudaram; consultar por data de referência |
| HOM-2A-10 | Limite, habilitação, usuários, sessões e situação da empresa **inalterados** (painel e `status`) |
| HOM-2A-11 | Operador Visualizador: só consulta; Comercial: gestão; permissão retirada durante a sessão: recusa |
| HOM-2A-12 | Sessão de empresa: nenhuma rota comercial |
| HOM-2A-13 | Auditoria comercial: eventos com motivo, sem valores; entrega pelo Worker |

Responsividade em 1440, 1024, 800 e 390 px. A avaliação do implementador não substitui a aprovação do proprietário.

---

## 22. Documentação

**Nesta revisão:** este plano; notas de esclarecimento do exemplo aritmético em `ETAPA-07-USUARIOS-LICENCIAMENTO-ATENDIMENTO.md` e `HISTORICO-DECISOES.md` (sem alterar o texto das decisões); registro das H04–H21 nos documentos permanentes. **Na implementação:** **ADR 0045 (Proposto ao iniciar o T0)** — estrutura comercial no Identity, imutabilidade, autoridade comercial com trava compartilhada, outbox comercial e permissões padrão (H17, ADR 0042 §9), aceito só com aprovação do proprietário; ajuste **menor** do BOUNDARIES (subdomínio `Licensing` no Identity, sem módulo nem aresta), com aprovação; `RetentionInventory`; roteiro de homologação; `ARCHITECTURE.md` só após decisão aprovada.

## 23. Restrições desta rodada e próximo passo

Nesta rodada **não** foram: alterado código, teste, configuração ou migration; executados build, testes ou operações de banco; usados provedores reais; iniciada a 07.2B; feitos stage, commit, push, merge ou rebase; promovido ADR; encerrado ou reclassificado item de backlog ou achado.

**Próximo passo:** análise do ChatGPT; resposta à **AMB-2A-01** e ratificação das duas interpretações do §20.3; **autorização expressa** para implementar (sequência técnica T0 → T5 do §16, auditoria consolidada ao final).

---

## 24. Rastreabilidade das questões da revisão 1

| Questão (rev. 1) | Recomendação da rev. 1 | Decisão | Diferença em relação à recomendação |
|---|---|---|---|
| Q-2A-01 arredondamento com percentual | A (só a final) | **H04** | Nenhuma |
| Q-2A-02 fixo > bruto | A | **H05** | Acrescenta: até 100 %, sem créditos, bloqueio da efetivação na 07.2B |
| Q-2A-03 negociada | A | **H06** | Acrescenta: não acumula; histórico preservado |
| Q-2A-04 período | A (mês civil) | **H07** | Acrescenta: vencimento financeiro independente (Etapa 12) |
| Q-2A-05 fuso | A | **H08** | Acrescenta: UTC nos instantes, preservação das datas históricas, preparação internacional |
| Q-2A-06 reajuste | A | **H09** | Acrescenta: individuais ou coletivos, programação antecipada (07.2B) |
| Q-2A-07 condição no meio do mês | B (alinhar) | **H10** | Nenhuma |
| Q-2A-08 primeira faixa | A | **H11** | Nenhuma |
| Q-2A-09 última finita | A | **H12** | Nenhuma |
| Q-2A-10 preço zero | A | **H13** | Nenhuma |
| Q-2A-11 permissões padrão | Comercial e Administrador: todas; Visualizador: consulta | **H17** | Acrescenta: não ampliar silenciosamente (AMB-2A-01) |
| Q-2A-12 legados | A | **H16** | Nenhuma |
| Q-2A-13 publicada não usada | A (imutável) | **H14** | Acrescenta: imutabilidade integral da composição |
| Q-2A-14 retroativa | A | **H15** | Nenhuma |
| Q-2A-15 motivos | ratificar lista | **H19** | Exige a correspondência operação × motivos (§13.3) |
| Q-2A-16 limites técnicos | aceitar | **H20** | Exige a prova de representabilidade (§6.8) |
| Q-2A-17 ocupação | A | **H18** | Acrescenta: ilimitado nunca como zero |
| T-2A-01 auditoria | A (outbox sem a trava de admissão) | **H21** | Exige provar a revalidação sob concorrência (§13.2) |

**Histórico da revisão 1 (preservado):** a revisão 1 (Prompt 01) registrou H01–H03, a separação preparatório × efeito, a política monetária inicial, 53 casos de teste, Q-2A-01 a 17 e T-2A-01 abertas. Seu texto integral está no backup `docs-pre-etapa07-2a-plano-rev2-20261209`.

---

## 25. Revisão 3 (10/12/2026, Prompt 03): decisões H22–H24, ajustes técnicos e desenho final

### 25.1. H22 — transição das permissões comerciais (solução arquitetural e critérios)

| Elemento | Desenho |
|---|---|
| Matriz padrão | As cinco permissões de H17 entram em `RolePermissions` (Administrador e Comercial: as cinco; Visualizador: só `PlatformCommercialRead`). **Novo** operador recebe-as pelo papel, como qualquer permissão de plataforma. |
| Operadores existentes | Migration de transição `Licensing00_CommercialAccessTransition`: para **todo** usuário que, no momento da migration, tem concessão de papel de plataforma (papéis 10, 11, 12, escopo do tenant), grava **restrição individual (`Deny`)** de escopo do tenant para cada uma das cinco permissões, com `created_by_user_id` nulo (marca da transição). Idempotente. Vale para ativos, pendentes e inativos (reativar não amplia); a restrição acompanha o operador numa troca de papel. Mecanismo **existente** (modelo híbrido: a restrição prevalece). |
| Relatório prévio | Comando operacional `commercial-access report` (contexto de sistema do tenant técnico, sem rede): operador, papel, situação, permissões comerciais que o papel daria, as restritas pela transição e as efetivas. Só leitura. |
| Aprovação expressa | `commercial-access approve --operator <e-mail> … \| --role <papel> … --confirm`: sem `--confirm` só mostra o que faria; com `--confirm`, **sob a trava exclusiva de autoridade da plataforma**, remove **somente** as restrições da transição (comerciais, `created_by` nulo) dos operadores da relação e grava um evento de auditoria por operador (`platform.commercial.access.approve`) na outbox do Identity, na mesma transação. Restrições manuais (com autor) nunca são removidas por este comando. |
| Por que comando e não tela | A regra de não elevação (quem altera precisa ter o que concede) impede qualquer administrador **existente** — também restrito — de aprovar outro; a aprovação inicial é ato do proprietário, como o `platform-init`. Depois de aprovado, um administrador pode gerir as restrições pela tela de operadores (mecanismo existente). |
| Consequência transitória (risco conhecido) | Até a aprovação, um administrador existente **não** consegue admitir nem atribuir os papéis Comercial/Administrador (que agora incluem as permissões comerciais) nem administrar operadores novos que as tenham: efeito do menor privilégio. Mitigação: aprovar primeiro o(s) administrador(es) responsáveis. |
| Nesta implementação | **Nenhuma** aprovação executada em banco real; demonstração e testes só com operadores sintéticos. Formalização: ADR 0045 **Proposto**. |

### 25.2. H23 e H24

- **H23:** `Licensing:CommercialTimeZone` (padrão `America/Sao_Paulo`) validada na inicialização: precisa ser identificador **IANA** existente (`TimeZoneInfo.HasIanaId`); id do Windows ou inexistente ⇒ falha fechada na partida. O histórico grava o fuso usado e as datas já resolvidas.
- **H24:** `minimum_quantity` na versão (rascunho editável, ≥ 1, independente da primeira faixa), incluída no `composition_hash` e protegida pelos gatilhos de imutabilidade; simulações e composição só **avisam** (`commercial.below-contract-minimum`), sem efeito.

### 25.3. Ajustes técnicos aprovados

| Ajuste | Implementação | Teste |
|---|---|---|
| 1. Precisão harmonizada | `numeric(14,2)` preço; `numeric(18,2)` valores, inclusive a **variação com sinal** da negociada (±9.999.999.999.999,99); `numeric(7,4)` percentual; API em cadeias decimais com sinal; frontend formata a cadeia (com sinal) sem converter em número | TC-2A-67, **78** |
| 2. Abrangência da autorização | Toda escrita comercial passa por `CommercialAuthority` (trava compartilhada + releitura de operador, concessões, ajustes **e sessão**); teste estrutural classifica todos os métodos públicos dos serviços comerciais | TC-2A-51, 72, 73, **81** |
| 3. Registrado × futuro conhecido | A consulta por data devolve separadamente: (a) o **efetivo** na data (conhecimento atual); (b) o **registrado até** a data (entradas do histórico com data comercial ≤ data); (c) as condições **futuras conhecidas** naquela data (registradas até ela, com início posterior e não canceladas até ela) | **79** |
| 4. Não sobreposição por nível de isolamento | O gatilho **atualiza** a linha do contrato (contador de condições) antes de verificar: em `READ COMMITTED` a segunda transação espera e enxerga a primeira; em `REPEATABLE READ`/`SERIALIZABLE` a segunda falha com erro de serialização (40001), nunca grava sobreposição | TC-2A-63, **80** |

### 25.4. Divergências e novos casos

- **DV-2A-11:** o catálogo de motivos comerciais é uma classe própria (`CommercialReasons`), com o mesmo padrão de `SensitiveOperation`, para **não** expor motivos comerciais na rota de tenant `/users/sensitive-reasons`; a descrição na auditoria usa o mesmo `IAuditReasonDisclosure`.
- **DV-2A-12:** as rotas ficam no host (`Platform/`), como as demais da plataforma; domínio, serviços e persistência no Identity (`Licensing`).
- **Novos casos:** TC-2A-75 (H22: transição, relatório, aprovação só da relação, auditoria, novos pelo papel), 76 (H23), 77 (H24), 78 (variação negativa e positiva em todas as camadas), 79 (registrado × futuro conhecido), 80 (sobreposição em `REPEATABLE READ` e `SERIALIZABLE`), 81 (classificação estrutural da autoridade comercial).

### 25.5. Implementação (10/12/2026) — situação para a auditoria independente

**Sem commit; sem push; Etapa 07.2A NÃO encerrada.** Implementados T0 a T5 conforme §16; ADR 0045 **Proposto**; roteiro `HOMOLOGACAO-FUNCIONAL-ETAPA-07-2A.md` **preparado, não executado**.

| Camada | Entregue |
|---|---|
| Domínio (`Identity.Core/Domain/Licensing`) | motor puro (faixas marginais, composições discriminadas, proporcional, Half Up único, limites H20, hashes), entidades de tabela, versão, faixa, contrato preparatório, condição e histórico |
| Aplicação (`Identity.Core/Application/Licensing`) | `CommercialAuthority` (trava compartilhada + releitura de operador, concessões, ajustes e sessão), `PriceTableService`, `ContractPreparationService`, `CommercialSimulationService`, `CommercialReasons`, `CommercialClock` (H23); `CommercialAccessTransitionService` (H22) |
| Infraestrutura | `LicensingStore`, configurações EF, migrations `Licensing01PriceTables`, `Licensing02PreparatoryContracts` (gatilhos de imutabilidade, não sobreposição, somente acréscimo, TRUNCATE) e `Licensing03CommercialAccessTransition` (Deny dos operadores existentes) — todas **sem Down destrutivo** |
| Host | `Platform/CommercialEndpoints.cs` (B1–B3 + auditoria comercial), comando `commercial-access report|approve`, `RetentionInventory` (6 tabelas) |
| Audit | recorte `ListPlatformCommercialAsync` (prefixo imposto) |
| Frontend | área "Comercial" (tabelas, rascunho com validação no servidor, publicação, contratos, condições, histórico por data, simulador) e "Auditoria comercial"; formatador sobre a cadeia (`comercial-modelo.ts`) |

**Diferenças em relação ao texto das revisões 1–2:** rotas de versão em `/platform/commercial/price-versions/{id}` (DV-2A-14); eventos `platform.commercial.*` em vez de `identity.license.*` (DV-2A-13, alinhado à trilha da plataforma); catálogo de motivos em classe própria (DV-2A-11); permissões com valores 50–54 (40–46 já ocupados).

**Testes novos (73):** 34 unitários do motor e das regras (`MotorComercialTests`), 4 de arquitetura (`LicenciamentoArquiteturaTests`: TC-48, 49, 52/81, 72), 14 de banco por SQL direto (`LicenciamentoNoBancoTests`: TC-06, 07 ×2, 14, 15, 19, 23, 37, 41, 63/80 ×3, 67/31), 14 de API (`GestaoComercialApiTests`: B1, B2, legado/ilimitado/isolamento, B3, permissões, sessão de empresa, H22, autoridade ×2, condições concorrentes, publicações concorrentes + moeda, fuso, falha injetada na outbox, fuso inválido) e 7 de frontend (`Comercial.test.tsx`).

**Execução:** suíte .NET completa (59 min) — unitários **3.896/3.896**, arquitetura **114/114**, integração **2.771 aprovados, 2 falhas, 15 ignorados (BL-44)**; frontend **706/706**; `tsc` sem erros; formato de arquivos OK. As 2 falhas (`AdmissaoPorEvidenciaDeRecepcaoTests.Sessao_transferida…` e `SharedDatabaseGuardComPostgresRealTests.Mesmo_endpoint…`) estão em módulos **não alterados** e passaram em **3 reexecuções isoladas**: intermitência, não regressão demonstrada (causa não investigada). Os 2 testes de banco acrescentados depois da suíte (TC-67/31) passaram na reexecução direcionada.

**Não validado:** a interface em navegador real (só testes de componente com a API simulada) e a entrega dos eventos pelo Worker (a outbox é a existente; o teste confere a linha gravada). Ambos entram na homologação HOM-2A.

## 26. Prompt 05 (10/12/2026): correções da auditoria independente do Prompt 04 e verificações complementares

**Autorização:** o proprietário aprovou em 10/12/2026 a correção integral dos seis achados da auditoria independente do Codex (Prompt 04) e as verificações complementares VC-2A-01 a 04 definidas pelo ChatGPT. **Sem ampliação de escopo, sem 07.2B, sem decisão empresarial nova, sem commit, push, merge ou publicação. A 07.2A NÃO está encerrada e nenhum achado é declarado encerrado antes da reauditoria.**

**Verificação preliminar:** worktree `ia.bimeta-embedded`, branch `feature/v1-embedded`, HEAD `a118b2dc5ab8a5568ef1d8950a220600f5d85952`; 25 arquivos modificados, 38 não rastreados e stage vazio — conforme o inventário da auditoria. Backup: `C:\Projetos\ferramentas\backups\ia.bimeta\pre-etapa07-2a-p05-20261210` (`tracked.patch`, `untracked.tar` com os 38 arquivos, `status.txt`, `SHA256SUMS.txt`). **Limitação:** o relatório completo do Codex não estava disponível em arquivo local; as correções seguem a descrição dos achados no Prompt 05.

### 26.1. Achados e correções

| Achado | Problema | Correção | Situação |
|---|---|---|---|
| **E072A-04-01** (P1) | A alteração do contrato com `negotiatedFeeReview=replace` encerrava/cancelava a negociada e registrava outra só com `PlatformContractManage`, contornando `PlatformDiscountManage` (H17/H21) | `CommercialAuthority.RunAsync/RequireAsync` com **várias permissões** (todas na borda e relidas sob a trava, numa leitura); `ChangeAsync` exige contrato **e** condições quando substitui; "manter" exige só contrato; as condições alteradas geram `platform.commercial.condition.cancel\|schedule-end\|register` na mesma transação; a interface só oferece "substituir" com as duas permissões | Correção implementada e validada pelo implementador |
| **E072A-04-02** (P1) | Administração de operadores incoerente com H22: um administrador com a matriz completa podia levantar a restrição da transição por "conceder", "restaurar o padrão" ou "restaurar todas" (aprovação sem relatório nem relação); a admissão conferia a cobertura do papel só pelo contexto da requisição, fora da trava; um administrador existente (não aprovado) não conseguia nem trocar o papel de um operador existente também restrito | Restrição da transição (Deny comercial sem autor) só sai pela aprovação expressa: recusa de conceder por cima e de remover; "restaurar todas" a preserva; restringir de novo a torna individual (com autor). Admissão e troca de papel conferem a cobertura **sob a trava** com a autoridade relida; para permissões **comerciais** vale o resultado efetivo (papel + ajustes do alvo); para as demais, a regra da 07.1 sem mudança. Detalhe do operador com `transitionRestricted` e rótulo "Aguardando aprovação (transição comercial)" | Correção implementada e validada pelo implementador |
| **E072A-04-03** (P2) | Consulta por data usava o contrato aberto atual (ou o mais recente), a quantidade/versão atuais e as condições futuras com validade e cancelamentos atuais — informação posterior aparecia como conhecida antes; preparatório descartado e substituído escolhia o errado | Contrato **da data** (o que estava em preparação na data; se todos descartados, o último); estado do contrato e futuras conhecidas reconstruídos do **último instantâneo do histórico até a data** (reuso do histórico, sem reescrita); efetivo com o conhecimento atual das condições; sem registro até a data ⇒ 404 | Correção implementada e validada pelo implementador |
| **E072A-04-04** (P2) | Ampliações em meses diferentes encadeavam a mensalidade nova do mês anterior (com a condição daquele mês) como "anterior" do mês seguinte: o acréscimo misturava licenças e fim de condição (R$ 100,00 em vez de R$ 50,00 no exemplo) | `ExpansionStep.PreviousMonthly`: a anterior é recalculada com a quantidade anterior e as **condições do mês do evento**; com negociada hipotética, a partir do 2.º evento a anterior já é a negociada | Correção implementada e validada pelo implementador |
| **E072A-04-05** (P2) | A interface não enviava o término planejado e a API tratava a ausência como remoção: toda alteração apagava o término | `PlannedEndDateChange` (`keep` / `set` / `clear`; sem ação: data ⇒ `set`, sem data ⇒ `keep`); contraditórias ⇒ 422 `commercial.invalid-input`; interface com "Manter / Alterar / Remover o término"; histórico com `planned-end:<modo>` | Correção implementada e validada pelo implementador |
| **E072A-04-06** (P2) | Estratégia de implantação e recuperação da `Licensing03` não documentada (compatibilidade entre versões, instâncias mistas, recuperação, limites do retorno ao binário anterior) | §26.6, ensaiada em instância PostgreSQL **descartável** com os binários anterior e novo | Correção implementada e validada pelo implementador (documentação + ensaio) |

### 26.2. Testes criados e alterados

- **Unitários** (`MotorComercialTests`, +12): exemplo da auditoria (R$ 50,00; janeiro 35,48; encadeamento sem a anterior = 100,00; 350,97 preservado) e intenção do término (7 válidas, 4 contraditórias).
- **API** (`GestaoComercialCorrecoesDaAuditoriaTests.cs`, parte da classe parcial `GestaoComercialApiTests`, +6): E072A-04-01 (403 sem gravar nada, `Denied` auditado; manter OK; substituir com as duas permissões e eventos de condição); E072A-04-02 (conceder/remover recusados, restaurar preserva, restrição individual, troca de papel pelo administrador não aprovado, admissão recusada, aprovação expressa); E072A-04-03 (relógio ajustável: D0, D1, D2, antes do primeiro registro); E072A-04-04 (empresa com condição só no 1.º mês, fórmula conferida e 50,00 literal em mês de 28 dias); E072A-04-05 (keep implícito e explícito, set, três contraditórias, clear, histórico); **VC-2A-02**.
- **Concorrência (VC-2A-03)**: os três `Task.Delay(800)` de `GestaoComercialApiTests` substituídos por `EsperarNaTravaDaPlataformaAsync`, que prova pelo `pg_locks` um pedido **não concedido** da trava consultiva da plataforma (chave `hashtextextended`, `classid`/`objid`) antes de liberar; a asserção fraca `>= 0` sobre a outbox foi substituída por: exatamente um `Denied` na trilha por operador recusado e nenhuma linha de sucesso na outbox.
- **Frontend** (`Comercial.test.tsx`, +4): "substituir" oculto sem a permissão de condições e presente com ela; término mantido por padrão (`plannedEndDateAction: keep`, sem data) e removido só por escolha; rótulo da restrição da transição.

### 26.3. VC-2A-01 — falhas da regressão completa anterior

Fontes: TRX da regressão do Prompt 03 recuperado do diretório temporário da sessão (`gate072a_net10.0_20261210102705.trx`, copiado com os demais 18 TRX para `vc-2a-01\gate-original\`) e log do servidor PostgreSQL (`C:\Projetos\ferramentas\pgdata\iabimeta-start.log`). Nenhum arquivo dos caminhos envolvidos (`IaBimeta.Messaging`, Conversations, Agents, ContactCenter, Channels, Worker e os próprios testes) foi alterado pela 07.2A (`git status` vazio nesses caminhos). **Nenhuma das duas é associada ao BL-25** (o BL-25 é a troca do `EmbeddedHardeningApiTests`).

| Teste | Evidência | Classificação |
|---|---|---|
| `AdmissaoPorEvidenciaDeRecepcaoTests.Sessao_transferida…` | Regressão original: "O ensaio não concluiu em 30 s: deveriam sair 2 resposta(s) pelo WhatsApp." (35,7 s). Reexecuções isoladas do código atual: 2 falhas em 8. Execuções **alternadas** com o código de referência `a118b2d` (extraído por `git archive`, mesmo banco, mesma máquina, sem outra carga): referência **2 falhas em 10** (execuções 6 e 7), atual 1 falha em 10 — todas com a **mesma mensagem** e duração ≈ 40 s. Totais: referência 2/15, atual 3/18 | **Falha preexistente comprovada** (intermitência reproduzida no código anterior à 07.2A, com o mesmo sintoma); não é regressão. Causa provável: a espera fixa de 30 s pela resposta depois de reiniciar o Worker; não investigada além disso (fora do escopo) |
| `SharedDatabaseGuardComPostgresRealTests.Mesmo_endpoint…` | Regressão original: `NpgsqlException` ao sondar `localhost:5433` (10,8 s, compatível com dois limites de 5 s da sondagem). O servidor escuta só em `127.0.0.1` (`listen_addresses`), e `localhost` resolve primeiro para `::1`; o log do servidor não tem erro de conexão no intervalo. Aprovado em **todas** as reexecuções isoladas (3 no Prompt 03 + 3 neste prompt) | **Intermitência caracterizada; causa indeterminada** (hipótese: limite de 5 s esgotado sob a carga da suíte completa ao tentar `::1` e depois `127.0.0.1`). Não reproduzida isoladamente; não relacionada à 07.2A. Recomendação para decisão posterior: registrar no backlog e, se o proprietário aprovar, ensaiar com `listen_addresses` incluindo `::1` ou um limite maior na sondagem de teste |

Registros: `vc-2a-01\isolado-1..3.trx`, `atual-1..5.trx`, `baseline-1..5.trx`, `alt-{baseline,atual}-1..10.trx`, `alternado.txt` e `alternado.sh`.


### 26.4. VC-2A-02 — Worker da auditoria comercial

Teste `VC_2A_02_…` (PostgreSQL real): a criação de tabela pelo operador comercial deixa **exatamente uma** linha na `identity.audit_outbox` (ator, recurso, sucesso, sem valores) e nada na trilha nem na consulta; o **reconciliador real do Worker** (`IdentityAuditReconciler`, obtido do host do Worker montado com a configuração de desenvolvimento, um ciclo por vez) entrega à `audit.audit_events` e apaga a linha; a consulta `/platform/commercial/audit` mostra o evento (ator, `price-table`, `Success`); a **reentrega** da mesma linha (cópia reinserida, simulando queda do Worker antes de apagar) não duplica o evento (chave de idempotência da trilha). **Resultado: aprovado.** Limite: o reconciliador entrega as pendências de todos os tenants do banco de teste compartilhado (é o comportamento real do Worker).

### 26.5. VC-2A-03 — qualidade dos testes de concorrência

- **Condição verificada:** que a requisição concorrente chegou à trava e está bloqueada nela (pedido não concedido no `pg_locks`), não apenas que "não terminou em 800 ms"; o teste falha se a requisição terminar antes ou se o pedido não aparecer em 30 s.
- **Resultados:** os três testes (TC-2A-51/73 ramos 1 e 2, TC-2A-51/72/44) aprovados com a nova espera; a recusa sob a trava é auditada como `Denied` exatamente uma vez por operador.
- **Limitações remanescentes:** em banco compartilhado, outra coleção de testes em paralelo que esperasse a mesma trava também satisfaria a condição (as coleções do PostgreSQL são serializadas; risco baixo); a TC-2A-44 (trava do cliente não bloqueia) continua com limite de 15 s, porque prova ausência de espera; a TC-2A-20 (condições concorrentes) depende do escalonamento real das 6 requisições, compensada pelos testes por SQL direto em três níveis de isolamento (`LicenciamentoNoBancoTests`).

### 26.6. Implantação e recuperação da `Licensing03CommercialAccessTransition` (E072A-04-06)

**Compatibilidade (provada no ensaio de 10/12/2026):**

| Binário | Banco | Resultado |
|---|---|---|
| Novo (07.2A) | migrado até `Licensing03` | **Suportado**: login 200; operadores 200; comercial 403 para o operador existente até a aprovação; 200 depois |
| Anterior (`a118b2d`) | sem as migrations comerciais (backup restaurado) | **Suportado** (retorno): `migrate --list` em dia; login e operadores 200 |
| Anterior | migrado até `Licensing03` | **NÃO suportado**: login 200, mas a lista de operadores responde **500** (`Cannot convert string value 'PlatformCommercialAuditRead' … 'Permission' enum`); `/health` responde 200 e **não detecta** |
| Novo | sem as migrations comerciais | **NÃO suportado**: as rotas comerciais dependem das tabelas; `migrate --list` acusa as pendentes do Identity (quatro, a partir de `a118b2d`) (código 1) |

**Pré-requisitos:** (1) Api e **Worker** da versão anterior **parados** (instâncias de versões diferentes não são suportadas: o binário anterior não lê os ajustes comerciais da transição); (2) backup verificado do banco (`tools/ops/Backup-Banco.ps1` + `Verificar-Backup.ps1`), guardado com o hash; (3) `migrate --list` com o binário novo mostrando **exatamente** as migrations comerciais do Identity que faltam — partindo da referência `a118b2d`, as **quatro** (`Licensing01PriceTables`, `Licensing02PreparatoryContracts`, `Licensing03CommercialAccessTransition`, `Licensing04CommercialApprovalPending`); se as três primeiras já estiverem aplicadas, **somente** a `Licensing04` — e nenhum outro módulo pendente (correção documental do Prompt 11, 11/12/2026); (4) `migrate`; (5) subir Api e Worker novos; (6) `commercial-access report` e aprovação expressa conforme a H22 (nunca sem relação aprovada).

**Recuperação segura (retorno ao binário anterior):** o `Down` das migrations comerciais **recusa** a reversão (nenhuma migration destrutiva). O único retorno suportado é **restaurar o backup pré-implantação num banco NOVO** (`tools/ops/Restaurar-Backup.ps1`, nunca sobre o banco migrado) e apontar o binário anterior para ele. O banco migrado é **preservado** para análise (no ensaio: 3 migrations comerciais e o evento de aprovação intactos). **Perde-se** tudo o que foi gravado depois da implantação (tabelas, contratos, aprovações H22 e qualquer operação não comercial do período): por isso a recuperação é decisão do proprietário, e a correção para a frente (manter o binário novo) é preferível quando o problema não for de dados.

**Critérios de sucesso da recuperação:** `migrate --list` do binário anterior com código **0** no banco restaurado; **nenhuma** migration `Licensing*` no histórico do Identity e nenhuma tabela `identity.license_*`; contagens de usuários e ajustes iguais às do momento do backup; login de um operador e lista de operadores com **200** no binário anterior; sonda `/health` com 200 (necessária, **não suficiente** — ela não detecta a incompatibilidade).

**Ensaio (ambiente descartável, dados sintéticos):** instância própria (`initdb` em `…\evidencias\ia.bimeta\etapa07-2a-p05-20261210\ensaio-04-06\pgdata`, 127.0.0.1:55471, desligada ao final), binário anterior extraído por `git archive a118b2d` (sem alterar branches) e binário novo da worktree; roteiro `Ensaio-Implantacao-Licensing03.ps1` e registro `ensaio.log` na mesma pasta (A1–G1: estado anterior, backup, migrate, anterior sobre migrado, novo, aprovação, restauração e retorno). Nenhum banco existente foi tocado.

**Limitações:** sem compatibilidade retroativa do binário anterior com a `Licensing03` (não há como corrigir o binário já publicado); a sonda de saúde não acusa a incompatibilidade; o retorno perde as gravações posteriores ao backup; não há implantação sem parada (instância única no piloto).

### 26.7. Resultados consolidados

Solução .NET compilada com **0 avisos e 0 erros** (`logs\build-solucao.log`). Regressão .NET completa (`trx\regressao\`, 55 min de integração): **unitários 3.908/3.908** (3.896 + 12), **integração 2.780 aprovados, 0 falhas, 15 ignorados (BL-44)** (2.773 executados antes + 7 novos), **arquitetura 113/114 na rodada** — a falha foi o TC-2A-52/81 acusando o método `PlannedEndDateChange.From` (criado no 04-05) dentro de `ContractPreparationService.cs`; o tipo foi movido para `PlannedEndDateChange.cs` (só regra de valor, sem acesso a banco; o teste NÃO foi afrouxado) e a arquitetura reexecutada deu **114/114** (`trx\arquitetura-pos-correcao.trx`); Identity 481/481 e testes comerciais de API e banco 33/33 reexecutados depois da mudança. Frontend: `tsc` sem erros, **710/710** (706 + 4). Formato de arquivos OK (0 falhas; avisos de BOM preexistentes) e `git diff --check` limpo. As duas falhas da regressão do Prompt 03 **não se repetiram** nesta regressão (ver §26.3: uma é preexistente comprovada, a outra intermitência).

### 26.8. Evidências preservadas (VC-2A-04)

Pasta `C:\Projetos\ferramentas\evidencias\ia.bimeta\etapa07-2a-p05-20261210\` (sem credenciais): `trx\` (relatórios TRX das execuções direcionadas e da regressão), `vc-2a-01\` (TRX da regressão original do Prompt 03 em `gate-original\`, execuções isoladas, alternadas com a referência `a118b2d` e o código atual, e o roteiro `alternado.sh`), `ensaio-04-06\` (roteiro, `ensaio.log`, logs das APIs, backup pré-implantação do ensaio, binários anterior e novo do ensaio), `logs\` (compilação e suítes) e `AMBIENTE.txt`.

## 27. Prompt 07 (11/12/2026): correções residuais da reauditoria do Prompt 06

**Autorização:** em 11/12/2026 o proprietário aprovou as cinco recomendações do ChatGPT após a reauditoria independente do Codex (Prompt 06) e **elevou R2 a P1 (impeditivo)**. A 07.2A **continua aberta**; sem commit, push, merge ou publicação; sem 07.2B. **Encerrados pelo Codex (não reimplementados):** E072A-04-01, 04-03, 04-04 e 04-05. **Parcialmente corrigidos antes deste prompt:** E072A-04-02 e 04-06. **R1 e R2 NÃO são declarados encerrados antes da confirmação independente.**

**Verificação preliminar:** worktree `ia.bimeta-embedded`, branch `feature/v1-embedded`, HEAD `a118b2dc5ab8a5568ef1d8950a220600f5d85952`; 28 modificados, 40 não rastreados, stage vazio — conforme o esperado. Backup: `C:\Projetos\ferramentas\backups\ia.bimeta\pre-etapa07-2a-p07-20261211` (`tracked.patch`, `untracked.tar` com os 40 arquivos, `status.txt`, `SHA256SUMS.txt`). **Limitação:** o relatório da reauditoria do Prompt 06 não estava disponível em arquivo local; as correções seguem as recomendações descritas no Prompt 07 e a análise consolidada do código.

### 27.1. R1 (P1) — autorização administrativa consolidada (H17, H21)

**Avaliação consolidada das operações de `PlatformOperatorService`:** todas tomam a trava exclusiva de autoridade da plataforma; dentro dela, todas as que atuam sobre um operador conferem `RequireAdministrableAsync` (sem autoadministração, alvo coberto e permissão da operação pela autoridade **relida**). Duas inconsistências restavam:

| Operação | Antes | Depois |
|---|---|---|
| Concessão individual (`SetOverrideAsync`, `Grant`) | conferia a permissão concedida só pelo **contexto da requisição** (`contexto.IsAllowed`): uma revogação do responsável confirmada durante a espera da trava não era vista | confere o **resultado** (permissões efetivas do alvo depois do ajuste) contra a autoridade relida sob a trava (`RequireResultCoveredAsync`) — a mesma regra de remover e restaurar |
| Admissão (`AdmitAsync`) | relia sob a trava a cobertura do papel e a gestão de permissões, mas **não** a gestão de operadores (a permissão da própria operação) | relê também `PlatformOperatorManage` sob a trava (`RequireFreshAuthorityAsync`) |

Regra única resultante: **o contexto da requisição só é consultado na borda (`RequirePlatformAsync`) e como interseção (`HasAuthority`)**; toda decisão dentro da operação usa a autoridade persistida relida sob a trava, e toda alteração de permissões confere o resultado. A regra da 07.1 para as permissões **não comerciais** do papel (cobertura integral) foi mantida. **Verificações defensivas:** teste de arquitetura `R1_operacoes_de_operador_conferem_a_autoridade_relida_sob_a_trava_e_o_resultado_das_permissoes` (cada operação sobre operador chama a releitura; cada operação que muda permissões confere o resultado; o contexto da requisição aparece só nos dois pontos permitidos) e dois testes de concorrência com PostgreSQL real (`R1_concessao_individual_…` e `R1_admissao_…`): a operação espera na trava (provado pelo `pg_locks`), a permissão do responsável é retirada e confirmada, a operação é recusada (403), nada é gravado e a recusa é auditada; sem corrida, a operação legítima continua aceita.

### 27.2. R2 (P1) — preservação da aprovação comercial pendente (H22)

**Brecha encontrada:** depois do Prompt 05, um administrador podia "restringir de novo" uma permissão comercial pendente — o registro da transição (Deny sem autor) virava restrição **individual** (com autor) — e em seguida "restaurar o padrão": a restrição individual era removida e a permissão passava a valer **sem aprovação expressa**.

**Correção (reaproveitando o mecanismo híbrido; sem tabela nova, sem alteração estrutural):** a restrição comercial **sem autor** continua sendo a marca da aprovação pendente, agora protegida em três camadas:

1. **Domínio (`UserPermissionOverride`):** `IsCommercialTransitionRestriction()`; `Create` recusa restrição comercial sem autor (só a migration `Licensing03` a cria); `Replace` recusa substituir a marca e recusa fabricá-la por substituição.
2. **Persistência (`IUserAdminStore`/`UserAdminStore`):** `RemoveOverrideAsync` recusa a marca; `RemoveOverridesAsync` a preserva **no próprio filtro do banco**; a nova porta `RemoveCommercialTransitionRestrictionAsync` remove **só** a marca e é usada **só** pela aprovação expressa (`CommercialAccessTransitionService`, contexto de sistema, trava exclusiva, um evento `platform.commercial.access.approve` por operador). Isso vale também para a administração de usuários das empresas, que usa a mesma porta.
3. **Serviço (`PlatformOperatorService`):** qualquer ajuste individual (conceder **ou** restringir) sobre permissão pendente é recusado com `Denied` auditado; remover é recusado; restaurar o padrão preserva a marca.

**Situações distinguíveis:** (a) **pendente** — marca sem autor (`transitionRestricted`, "Aguardando aprovação (transição comercial)", coluna "restritas pela transição" do relatório); (b) **restrição individual** — Deny com autor, decidido pela administração **depois** da aprovação ("restrições manuais" do relatório); (c) **aprovada** — sem marca, efetiva pelo papel, com o evento de aprovação; (d) **operador novo** — admitido depois da migration, nasce pela matriz vigente, sem ajuste algum. Para restringir uma permissão de um operador pendente, aprova-se e depois restringe-se (ou não se aprova).

**Verificações:** `R2_aprovacao_comercial_pendente_e_preservada_em_todas_as_operacoes_administrativas_…` (15 tentativas recusadas e auditadas; restringir→restaurar, troca de papel ida e volta, desativação e reativação, alteração de perfil preservam as 5 marcas; o operador segue sem acesso; relatório e detalhe distinguem; só a aprovação levanta; depois dela a restrição individual vale e restaurar o padrão a remove); teste de arquitetura `R2_so_a_aprovacao_expressa_remove_a_marca_…` (a porta só é usada pela aprovação; filtro do banco; guardas do domínio); unitários de domínio. Teste do Prompt 05 (`E072A_04_02_…`) **ajustado** ao comportamento correto: restringir de novo passou a ser recusado (era a brecha); a restrição individual é aplicada depois da aprovação. TC-2A-68 passou a criar a restrição individual **com autor** (a regra testada — restrição prevalece sobre o papel — é a mesma).

### 27.3. P3 — motivos dos eventos comerciais derivados (H19)

**Problema:** na substituição da mensalidade negociada (E072A-04-01), os eventos de condição derivados (`condition.cancel`, `condition.schedule-end`, `condition.register`) levavam o motivo da alteração do contrato (por exemplo `revisao-de-quantidade`), que não pertence ao catálogo das operações de condição: a consulta da auditoria comercial os mostrava sem descrição.

**Correção:** os eventos derivados levam `revisao-por-ampliacao-ou-reducao` — código já existente do catálogo da revisão expressa, o mesmo do evento `condition.express-review` da operação principal (`CommercialReasons.ExpressReviewDerivedReason`). O catálogo reconhece esse código nas três operações de condição **por derivação** (`DerivedFrom`); as rotas diretas de condição continuam recusando-o (catálogo da própria operação), então um evento de condição com esse motivo só nasce da revisão. Sem texto livre, sem código novo, sem mudança de decisão; o evento `contract.change` mantém o motivo escolhido. Eventos já gravados no banco de teste não foram reescritos (preservação do histórico). **Testes:** `P3_eventos_derivados_…` (API, entrega pela outbox e leitura em `/platform/commercial/audit` com `reason` e `reasonDescription` de cada evento; recusa do código na rota direta) e dois unitários do catálogo.

### 27.4. E072A-04-06 — CONDIÇÃO BLOQUEANTE PARA PUBLICAÇÃO EM PRODUÇÃO

Aprovada pelo proprietário em 11/12/2026 como condição **explícita e bloqueante**; complementa o §26.6. **A publicação da 07.2A em produção é PROIBIDA enquanto todas as condições abaixo não forem atendidas. O encerramento funcional da 07.2A não autoriza a publicação.**

1. **Incompatibilidade comprovada:** o binário anterior (`a118b2d`) sobre o banco com `Licensing03CommercialAccessTransition` faz login, mas a lista de operadores responde **500** (o enum `Permission` anterior não lê os nomes comerciais) — ensaio de 10/12/2026.
2. **Sem suporte à coexistência:** não há suporte comprovado a instâncias de versões incompatíveis sobre o mesmo banco; Api e Worker anteriores precisam estar parados antes da migration.
3. **`/health` é insuficiente:** a sonda respondeu 200 com a administração quebrada; não é evidência de prontidão.
4. **Verificação de prontidão obrigatória:** antes de liberar uma implantação, executar operações administrativas representativas (login de operador, lista e detalhe de operadores, uma leitura comercial, `commercial-access report`) e conferir a entrega de um evento de auditoria pelo Worker.
5. **Recuperação que preserve ou reconcilie as gravações posteriores:** é obrigatória uma estratégia segura que **preserve ou reconcilie** o que for gravado depois da implantação. **Restaurar o backup e descartar as gravações posteriores NÃO é estratégia normal aceitável** (o procedimento do §26.6 vale apenas como último recurso, por decisão expressa do proprietário).
6. **Validação prévia:** essa estratégia precisa ser validada antes em ambiente controlado, com dados sintéticos.
7. **Proibição:** sem 1 a 6 atendidos, não há publicação em produção.
8. **Autorização expressa do proprietário (acrescentada em 11/12/2026, Prompt 09):** mesmo com 1 a 6 atendidos, a publicação em produção exige a autorização expressa do proprietário, registrada.

Situação: **publicação em produção PROIBIDA** até que 1 a 6 estejam atendidos e o item 8 tenha sido concedido.

**Fora do escopo desta etapa (não implementado):** infraestrutura completa de compatibilidade retroativa, atualização sem interrupção e recuperação de produção.

### 27.5. Pendências registradas no backlog (`EMBEDDED-BACKLOG.md`)

- **BL-66** — intermitência da recepção após transferência (`AdmissaoPorEvidenciaDeRecepcaoTests.Sessao_transferida…`): reproduzida na referência `a118b2d` (2/15) e na versão examinada (3/18); causa desconhecida; sem conclusão estatística sobre agravamento; evidências em `…\etapa07-2a-p05-20261210\vc-2a-01\`.
- **BL-67** — intermitência do `SharedDatabaseGuardComPostgresRealTests.Mesmo_endpoint…`: causa indeterminada; sem relação causal demonstrada com a 07.2A; aprovado nas reexecuções isoladas e na última regressão integral; investigação futura.

Nenhuma das duas é o BL-25; nenhuma foi corrigida e nenhum tempo de espera foi aumentado.

### 27.6. Resultados

Solução .NET compilada com **0 avisos e 0 erros**. Testes direcionados: Identity **489/489** (+8), arquitetura **116/116** (+2), integração comercial/administrativa/plataforma **75/75** e administrativa/auditoria/permissões **472/472**, Audit **33/33**. Regressão .NET completa (`trx\regressao\`, 1 h 9 min de integração): **unitários 3.915 aprovados e 1 falha** — `AnthropicRequestTests.Chamadas_simultaneas_de_tenants_diferentes_nunca_misturam_a_credencial` (16 de 40 chamadas simultâneas em tempo limite no início da suíte; adaptador e testes **não alterados**; **aprovado 3/3 isolado**: intermitência sob carga, causa não investigada, sem relação demonstrada com a 07.2A); **arquitetura 116/116**; **integração 2.783 aprovados, 1 falha, 15 ignorados (BL-44)** — a falha é `EmbeddedHardeningApiTests.O_exchange_recusa_corpo_acima_do_teto…` (`/embed/v1/exchange`), a intermitência **preexistente do BL-25**, aprovada **3/3 isolada**. BL-66 e BL-67 **não** falharam nesta regressão. Frontend: `tsc` sem erros e **710/710** (frontend não alterado neste prompt). Formato de arquivos OK e `git diff --check` limpo. **Nenhuma regressão comprovada.**

### 27.7. Evidências

`C:\Projetos\ferramentas\evidencias\ia.bimeta\etapa07-2a-p07-20261211\` (sem credenciais): `trx\` (direcionados e regressão), `logs\` (compilação, suítes, formato) e `AMBIENTE.txt`. As evidências do Prompt 05 continuam em `…\etapa07-2a-p05-20261210\`.

## 28. Prompt 09 (11/12/2026): conclusão da R2 (reauditoria do Prompt 08)

**Contexto:** a reauditoria do Prompt 08 apontou que a correção da R2 (Prompt 07) preservava a aprovação pendente **bloqueando** restrições individuais legítimas sobre permissões pendentes. Aplicada a Metodologia de Desenvolvimento Acelerado (**DG-006**, aprovada em 11/12/2026): correção técnica dentro do escopo, testes direcionados, sem regressão completa nesta rodada. Verificação preliminar: HEAD `a118b2d`, 33 modificados, 41 não rastreados, stage vazio; backup em `C:\Projetos\ferramentas\backups\ia.bimeta\pre-etapa07-2a-p09-20261211`. Sem commit; R2 **não** declarada encerrada antes da conferência independente.

### 28.1. Solução adotada

**Causa:** a pendência estava codificada pela **ausência de autor** na própria linha de restrição; como só existe uma linha por operador e permissão, ela não podia ser ao mesmo tempo "pendente" e "restrição individual com autor".

**Correção (a mais simples compatível):** a pendência vira uma **marca explícita** na mesma linha — coluna `identity.user_permission_overrides.commercial_approval_pending` (migration aditiva `Licensing04CommercialApprovalPending`: adiciona a coluna, preenche a marca nas restrições criadas pela `Licensing03` com o SQL congelado `CommercialAccessTransitionSql.MarkPending`, e cria o `CHECK ck_user_permission_overrides_commercial_pending`: pendência só em **restrição** comercial do escopo do tenant; `Down` recusa a reversão). Justificativa da alteração estrutural: sem a marca separada, a única alternativa seria proibir a restrição individual (o problema apontado) ou aceitar que retirá-la concedesse acesso sem aprovação (a brecha do Prompt 07).

| Situação | Linha | Efeito |
|---|---|---|
| Pendente | Deny, pendente, sem autor | negada |
| Pendente + restrição individual | Deny, pendente, com autor | negada |
| Aprovada | linha removida | efetiva pelo papel |
| Aprovada com restrição individual | Deny, não pendente, com autor (preservada) | negada (restrição comum) |
| Operador novo | sem linha | matriz do papel |

**Regras:** conceder sobre pendência → recusado; **restringir** pendência → permitido, sem autorização comercial prévia (só a gestão de permissões, relida sob a trava — R1), ganha autor e segue pendente; **remover** → numa pendência com restrição individual, retira só a restrição (volta a "só pendente", negada); numa pendência pura → recusado; **restaurar todas** → apaga as linhas não pendentes e retira as restrições individuais das pendentes (que continuam negadas); **aprovação expressa** (`ResolveCommercialApprovalAsync`, única porta, só usada pelo comando) → sem restrição individual remove a linha; com ela, só desmarca a pendência (restrição **preservada**, sem janela de acesso). Em nenhuma transição a permissão pendente fica efetiva. O relatório e a saída da aprovação distinguem pendências removidas e restrições individuais preservadas; o detalhe do operador expõe `transitionRestricted` e `individualRestriction`; a tela oferece "Restringir individualmente" / "Retirar restrição individual" (nunca "conceder") numa permissão pendente.

**Arquivos modificados:** `UserPermissionOverride.cs` (marca e transições de estado), `UserPermissionOverrideConfiguration.cs`, `UserAdminPorts.cs` e `UserAdminStore.cs` (`RemoveOverridesAsync`, `ResolveCommercialApprovalAsync`), `CommercialAccessTransitionSql.cs` (`MarkPending`), nova migration `20261211150701_Licensing04CommercialApprovalPending` (+Designer) e `IdentityDbContextModelSnapshot.cs`, `PlatformOperatorService.cs`, `CommercialAccessTransitionService.cs`, `CommercialAccessCommand.cs`; frontend `Operadores.tsx`, `types.ts`; testes `Fakes.cs`, `MotorComercialTests.cs`, `LicenciamentoArquiteturaTests.cs`, `GestaoComercialApiTests.cs`, `GestaoComercialCorrecoesDaAuditoriaTests.cs`, `GestaoComercialAutorizacaoAdministrativaTests.cs`, `LicenciamentoNoBancoTests.cs`, `Comercial.test.tsx`.

### 28.2. Testes (direcionados; sem regressão completa nesta rodada, conforme DG-006)

- **Novos/reescritos:** unitário de domínio `R2_prompt09_pendencia_e_restricao_individual_coexistem_…`; API `R2_aprovacao_comercial_pendente_e_preservada_e_restricao_individual_legitima_coexiste_e_sobrevive_a_aprovacao` (substitui o do Prompt 07) e `R2_o_banco_recusa_pendencia_que_nao_seja_restricao_comercial` (CHECK); arquitetura `R2_so_a_aprovacao_expressa_resolve_a_pendencia_…` (porta única; marca só ligada pelo SQL da migration e só desligada pela aprovação; filtro do store; CHECK); caso de frontend do rótulo.
- **Ajustados ao comportamento correto:** `E072A_04_02_…` (restringir pendência agora é permitido e mantém a pendência), TC-2A-75 e os auxiliares que aplicam a transição (passam a gravar também a marca da `Licensing04`), TC-2A-41 (inventário: 4 migrations comerciais, nenhuma insere linha comercial).
- **Resultados:** Identity **490/490**; arquitetura **116/116**; integração comercial, plataforma, operadores e permissões **125/125** (`trx\direcionado-2.trx`; a 1.ª execução acusou só o inventário de migrations, corrigido); administração de usuários das empresas (mesma porta do store) **222/222**; frontend da plataforma **34/34**, `tsc` sem erros. Evidências: `C:\Projetos\ferramentas\evidencias\ia.bimeta\etapa07-2a-p09-20261211\`.

### 28.3. Documentação e registros desta rodada

HOM-2A-24 reescrito (restrição individual preservada); **item 8** da condição de produção (§27.4: autorização expressa do proprietário); **BL-68** (intermitência do adaptador Anthropic, causa indeterminada; não havia registro anterior); **DG-006** formalizada em `METODOLOGIA.md` §11 e `HISTORICO-DECISOES.md`.

### 28.4. Limitações remanescentes

A migration `Licensing04` foi aplicada apenas ao banco de teste sintético; reforça a incompatibilidade do binário anterior (§27.4). Regressão completa não executada nesta rodada (DG-006): será feita sobre a versão final estabilizada. BL-25 e BL-66 a BL-68 abertos; L-2A-01 preservado.

## 29. Prompt 11 (11/12/2026): preparação da homologação funcional

**Contexto:** parecer **favorável com ressalvas não impeditivas** do Codex no Prompt 10; **R1 e R2 encerrados**. Aplicada a **DG-006**. Sem commit; **07.2A NÃO encerrada** — aguarda a homologação e a aprovação expressa do proprietário.

- **Correção documental:** HOM-2A-21 e §26.6 — a partir da referência `a118b2d` são **quatro** migrations comerciais (`Licensing01` a `Licensing04`); **somente** a `Licensing04` quando as três anteriores já estiverem aplicadas.
- **Regressão consolidada final (versão estabilizada):** solução .NET compilada com 0 avisos e 0 erros; **unitários 3.917/3.917**, **arquitetura 116/116**, **integração 2.785 aprovados, 0 falhas, 15 ignorados (BL-44)**; frontend `tsc` sem erros e **710/710**; formato de arquivos OK. **Nenhuma falha**; BL-25 e BL-66 a 68 não se manifestaram nesta rodada. Evidências: `C:\Projetos\ferramentas\evidencias\ia.bimeta\etapa07-2a-p11-homologacao-20261211\` (`trx\regressao\`, `logs\`).
- **Ambiente isolado:** `C:\Projetos\ferramentas\homologacao-etapa07-2a\ambiente` — PostgreSQL próprio (127.0.0.1:5435), Api (5256), Worker em execução e interface (5274), modo de desenvolvimento, dados exclusivamente fictícios (`Carregar-Dados.ps1`: operadores novos e dois "anteriores" com a transição H22, empresas fictícias, duas tabelas ilustrativas publicadas). Acessos em `ACESSOS.md` (senha sintética em `segredos\`).
- **Verificação preliminar no navegador (pelo implementador):** login de operador; tabelas e versão publicada (hash, mínimo, faixas) e rascunho com validação no servidor (lacuna acusada na faixa certa); contrato preparatório sem efeito na ocupação; condição especial (negociada "acima da tabela", sem "desconto"); alteração com substituição da negociada mantendo o término planejado; histórico registrado; simulação 25 → 35 em 15/01/2027 = **R$ 350,97**; auditoria comercial com 15 eventos **entregues pelo Worker em execução**, todos com motivo descrito (derivados com "Revisão por ampliação ou redução"); detalhe do operador anterior com aprovação pendente, restrição individual registrada e retirada sem tornar a permissão efetiva; relatório `commercial-access report`; fila de auditoria pendente = 0.
- **Observações não impeditivas:** a auditoria comercial mostra o **ator como identificador** (não o nome); a verificação preliminar não substitui o roteiro HOM-2A-01 a 28, que é do proprietário.

## 30. ENCERRAMENTO DA ETAPA 07.2A (11/12/2026, Prompt 12)

**Aprovação expressa do proprietário (11/12/2026):** homologação funcional aprovada com base nas evidências apresentadas (§29); **ADR 0045 promovido a Aceito**; commit definitivo autorizado na `feature/v1-embedded` (sem push, merge, rebase ou publicação). Aplicada a **DG-006**: sem alteração funcional depois da versão homologada, a regressão integral **não** foi repetida.

### 30.1. Resultado final

- **Testes:** **7.528 aprovados, 0 falhas, 15 ignorados (BL-44)** — unitários .NET 3.917, arquitetura 116, integração 2.785, frontend 710 (regressão consolidada do §29 sobre a versão homologada).
- **Decisões:** **DE-E07-H01 a H24** aprovadas e implementadas (H01–H03 no Prompt 01, H04–H21 no Prompt 02, H22–H24 no Prompt 03; tabela no §3), com o desenho final do §25 e as correções dos §26 a §28.
- **Auditorias e correções:** auditoria do Prompt 04 (seis achados E072A-04-01 a 06) → correções no Prompt 05 (§26); reauditoria do Prompt 06 (04-01, 03, 04 e 05 encerrados; R1 e R2, P3, condição de produção) → Prompt 07 (§27); reauditoria do Prompt 08 (R2 residual) → Prompt 09 (§28); **parecer final do Codex no Prompt 10: favorável com ressalvas não impeditivas; R1 e R2 encerrados**. Verificações complementares VC-2A-01 a 04 concluídas (§26.3 a §26.5).
- **Migrations:** `Licensing01PriceTables`, `Licensing02PreparatoryContracts`, `Licensing03CommercialAccessTransition`, `Licensing04CommercialApprovalPending` — aditivas, sem `Down` destrutivo, sem linha comercial inserida; aplicadas só em bancos de teste e no ambiente isolado de homologação.
- **Arquitetura:** ADR 0045 **Aceito**; `BOUNDARIES.md` (subdomínio `Licensing` no Identity, sem aresta nova) e `ARCHITECTURE.md` §0 atualizados.
- **Backlog:** novo **BL-69** (nome do operador na auditoria comercial). Preservados **BL-25, BL-28, BL-44, BL-64 a BL-69** e **L-2A-01**.
- **CONDIÇÃO BLOQUEANTE DE PRODUÇÃO PRESERVADA (§27.4):** a publicação da 07.2A em produção continua **PROIBIDA** até haver estratégia de recuperação que preserve ou reconcilie as gravações posteriores, validada em ambiente controlado, verificação administrativa de prontidão além do `/health`, ausência de coexistência de versões incompatíveis e **autorização expressa do proprietário**. O encerramento da etapa **não** autoriza publicação.
- **Ambiente de homologação:** `C:\Projetos\ferramentas\homologacao-etapa07-2a\ambiente` (isolado, fictício; fora do repositório e do commit), pode ser parado com `Parar-Ambiente.ps1` e descartado apagando a pasta.

### 30.2. Continuidade — resumo para o planejamento da Etapa 07.2B (NÃO iniciada; NÃO autorizada)

**Objetivo (consolidado do documento da Etapa 07 e do §19):** dar **efeito operacional** ao licenciamento: ativar contratos preparados, aplicar o limite contratado (inclusive o mínimo contratual da H24/H11) com ampliação e limite na mesma transação, efetivar reduções, reajustes e substituições de condições conforme H05, H06 e H09, e vincular a aceitação comercial às simulações (impressão digital já devolvida pela 07.2A).

**Decisões já aprovadas que a 07.2B herda:** H01–H24 (em especial: contrato só preparatório na 07.2A com estados reservados para a 07.2B no `CHECK`; H05 efetivação bloqueada sem regularização; H06 revisão expressa da negociada; H09 reajuste no dia 1 de mês futuro, sem retroatividade; H11/H24 mínimo contratual na versão, aplicado na 07.2B; H17/H21/H22 permissões comerciais, autoridade sob a trava e aprovação expressa dos operadores existentes; H23 fuso comercial); DG-006 (metodologia acelerada); ADR 0045 (Aceito) e ADR 0042 (vagas e permissões híbridas).

**Dependências e pré-condições (§19 e ETAPA-07 PROPOSTAS §13.2):** ratificação técnica da **PB**; correções **E07-01 a E07-03** (e E07-04) e o ensaio **E07-08**; **R02-01 a R02-03** (contrato nunca como autorização isolada; instantes decididos após as travas); emenda ao **ADR 0042 §3** (D-01) antes de funcionalidade com efeito sobre o tenant; PI-04 (retenção pós-encerramento), PI-07 (responsável comercial do tenant), PI-08 (marcação de ambientes); a trava de admissão do cliente (`UserAdmissionLock`) passa a ser tomada na ativação (DV-2A-02); estados contratuais novos exigem migration aprovada (o `CHECK (status IN (1, 9))` reserva os demais).

**Pendências a tratar ou preservar:** **L-2A-01** (releitura da autoridade em `SetLimitAsync` sob a trava — obrigatória antes de qualquer efeito sobre limites); BL-28 (2FA) mais crítico com efeitos comerciais; BL-64 (limite agregado antes de várias instâncias); BL-69 (nome do operador na auditoria comercial); BL-25, BL-44, BL-65, BL-66, BL-67, BL-68 preservados.

**Restrições:** nada de faturamento, cobrança, apuração ou funcionalidades financeiras da **Etapa 12**; sem chamadas externas e sem dados reais; nenhuma concessão comercial a operadores reais sem a aprovação expressa da H22; **condição bloqueante de produção** (§27.4) vigente; planejamento, decisões empresariais, homologação, commit e produção só com **aprovação expressa do proprietário** (DG-006). A 07.2B começa pelo planejamento detalhado, **somente quando autorizado**.
