# Etapa 06 — Estrutura empresarial, vínculos, contexto e mapeamentos externos

Decisões e arquitetura: [ADR 0044](../adr/0044-estrutura-empresarial-vinculos-abrangencia-de-setores-bloqueio-operacional-e-mapeamentos-externos.md). Planejamento geral: [ROADMAP-ETAPAS.md](../architecture/ROADMAP-ETAPAS.md). Pendências: `EMBEDDED-BACKLOG.md` (BL-33 a BL-49).

**Situação vigente (05/12/2026):** **tecnicamente validada e homologada pelo responsável; 11.ª auditoria FAVORÁVEL; aguarda exclusivamente o commit definitivo** (ver §22). A linha de situação abaixo e as seções 5 a 21 são o histórico das rodadas e auditorias, preservado e superado por esta linha.

**Situação (atualizada em 01/12/2026):** implementada, **sem commit**. Três auditorias do Codex (1.ª e 2.ª REPROVADO; 3.ª APROVADO COM RESSALVAS, ver §5 a §8) e, em 30/11/2026, cinco ratificações empresariais do proprietário (§9; DE-E06-013 a 017), quatro tratadas aqui e uma programada para a Etapa 07. Em 01/12/2026, duas decisões complementares do BL-46 (§10; DE-E06-018 e 019) foram implementadas ou verificadas. Ainda em 01/12/2026, DE-E06-020 e 021 (§10.6) e a **4.ª auditoria independente do Codex, REPROVADA** (P1 = 3, P2 = 5, P3 = 1), cujas correções do implementador (R4-01 a R4-09) estão na **§11**. As afirmações anteriores de "apta para homologação" (3.ª auditoria) estão **superadas** por essa reprovação. Aguarda a **reauditoria independente**, a homologação funcional e a autorização expressa do responsável. **Não encerrada. Reprovada na última auditoria independente. Não autoriza produção.**

## 1. Ambiente de demonstração (`demo-estrutura`)

Criado por `.\tools\dev\Novo-TenantDeEstruturaDeDemonstracao.ps1` (repetir é seguro). Exige o Api no ar (perfil `simulador-ia`, porta 5155). Não toca em `demo-ia`, `demo-usuarios`, `demo-provedores` nem nos demais. Interface: http://localhost:5173, tenant `demo-estrutura`. **Credenciais exclusivamente fictícias de desenvolvimento (não são segredos; nunca usar em produção):**

| Papel | E-mail | Senha |
|---|---|---|
| Administrador geral (tenant) | `admin@demo-estrutura.local` | `DevLocal-AdminEstrutura-2026!` |
| Administrador da Beta | `admin.beta@demo-estrutura.local` | `DevLocal-AdminBeta-2026!` |
| Supervisor (Alfa) | `supervisor@demo-estrutura.local` | `DevLocal-SupEstrutura-2026!` |
| Atendente com várias estruturas (Alfa e Beta) | `atendente.multi@demo-estrutura.local` | `DevLocal-AtendMulti-2026!` |
| Atendente restrita (Alfa, só Filial Norte) | `atendente.restrito@demo-estrutura.local` | `DevLocal-AtendRestrito-2026!` |

Estrutura criada: **Alfa Laboratórios** (Matriz, Filial Centro, Filial Norte, Filial Encerrada *inativa*), **Beta Distribuidora** (Loja Sul, Centro de Distribuição), **Gama Serviços** (simples, sem unidades). Setores: *Coleta* (exclusivo da Filial Centro e da Filial Norte), *Setor Antigo* (na Filial Encerrada → bloqueado), *Vendas* (Loja Sul), *Financeiro* (direto na Gama), *Central de Resultados* (direto na Alfa, centralizado: todas as unidades da Alfa), *Atendimento Compartilhado* (direto na Alfa, compartilhado com as três organizações). Conexão Embedded fictícia **ERP Fictício Alfa** com mapeamentos `0001` (Alfa), `00123` (Filial Centro), `00124` (Filial Norte) e `SET-COLETA-CENTRO` (Coleta da Filial Centro).

## 2. Roteiro de validação manual pelo navegador

1. **Administrador geral:** entre. No topo aparece o seletor de contexto (há mais de uma organização). Configurações → **Estrutura** → *Organizações*: três organizações, a Alfa com CNPJ `11222333000181`.
2. **Dados cadastrais:** edite a Beta e informe um CNPJ inválido (`11222333000182`) → recusado. Informe `11.222.333/0001-81` na Gama → aceito **com aviso de duplicidade** (o mesmo CNPJ já consta na Alfa). Não há botão de excluir em lugar algum.
3. **Unidades:** a Alfa mostra a *Filial Encerrada* inativa. Crie uma unidade sem tipo (permitido) e outra com fuso próprio.
4. **Setores:** o *Financeiro* da Gama é "Direto na organização". O *Setor Antigo* aparece **Ativo, mas "Bloqueado por estrutura superior inativa"** (situação cadastral ≠ operacional). Abra **Abrangência** do *Atendimento Compartilhado*: Alfa, Beta e Gama selecionadas.
5. **Desativação:** desative a *Filial Norte* — o sistema exige **motivo e confirmação**. Veja o *Histórico* (situação anterior, posterior, motivo, responsável, momento). Reative. Tente desativar a **última** organização ativa (desative Beta e Gama antes, se quiser) → recusado.
6. **Hierarquia:** desative a **Alfa**: as unidades e setores dela ficam ativos no cadastro e **bloqueados**; reative e confirme que o que estava ativo voltou e a *Filial Encerrada* continua inativa.
7. **Usuários:** Configurações → Usuários → *Marta Atendente Múltipla* → seção **Unidades e setores**: vínculos Filial Centro, Filial Norte (Alfa) e Loja Sul (Beta). A licença usada continua 1 por usuário (Uso de usuários). Remova e adicione um vínculo.
8. **Restrição:** entre como `atendente.restrito@…`: o seletor mostra só o que ela alcança; sem a aba Configurações/Estrutura de escrita (atendente não administra).
9. **Mapeamentos:** Estrutura → *Mapeamentos externos* (conexão ERP Fictício Alfa): crie o código `000450` para a Matriz da Alfa (tipo Unidade) e confira que **os zeros à esquerda permanecem**; repita um código já usado → conflito; use **Testar código** `00123` → encontrado e operacional; desative a Filial Centro e teste de novo → encontrado, **bloqueado**.
10. **Seletor de contexto:** alterne entre organização/unidade/setor e visão consolidada; recarregue a página (volta ao último válido); abra outra aba (contexto independente); desative a estrutura selecionada e recarregue (não é restaurada).

Validação executada pelo implementador: ver seção 4. **Nenhuma validação pessoal do proprietário foi confirmada até aqui.**

## 3. O que foi implementado (resumo; detalhes no ADR 0044)

Backend: modelo e migrations do Tenancy (`StructureHierarchy`) e do Identity (`StructureLinksAndMappings`); `StructureAdminService`; permissão `StructureStatusManage`; `IStructureOperationGate` (Sender, TurnRunner, FlowRouter, Capabilities e sessão Embedded); `IStructureDirectory`; vínculos (`UserStructureLinkService`, `QueueAccess`); mapeamentos (`StructureMappingService`). Frontend: aba Estrutura, vínculos no usuário, seletor de contexto e filtro da fila.

## 4. Resultados dos testes

Execuções reais do implementador em 29/11/2026 (sem execução independente do Codex):

- **Unitários e de arquitetura (todas as suítes, versão final): 3.818 aprovados, 0 falhas** (inclui +44 novos do Tenancy/Channels: CNPJ, modelo flexível, gate, vínculos, Sender com estrutura inativa; arquitetura: 92).
- **Integração, suíte completa (versão logo antes das duas últimas correções): 2.282 aprovados, 15 ignorados, 2 falhas.** As duas falhas foram tratadas: (1) `RetencaoDeDadosTests` — as 4 tabelas novas não estavam classificadas no inventário de retenção (corrigido em `RetentionInventory.cs`); (2) `ProvisionamentoDeEmpresaTests` — passou isolado e em reexecução (falha sob a carga da suíte de ~1 h, não relacionada). Depois das correções foram reexecutados: retenção, estrutura, Embedded e provisionamento (**38 aprovados**). A suíte completa **não** foi repetida depois dessas duas correções.
- **Achado fora da Etapa 06:** o teste `OperacaoDoContactCenterTests.O_cliente_volta_depois_de_devolvido_a_IA…` falhava desde a correção do P1-01 da Etapa 05 (o teste esperava um turno na devolução à IA mesmo sem mensagem pendente); a expectativa foi atualizada para o desenho correto. A faixa direcionada da Etapa 05 não incluía essa classe.
- **Novos testes de integração (PostgreSQL real, API real): 11** — `EstruturaEmpresarialApiTests` (10: empresa simples, setor direto, CNPJ/cadastro, desativação hierárquica e reativação, última organização, pai inativo, abrangência, isolamento e permissões, vínculos, mapeamentos, isolamento de mapeamentos) e `EmbeddedEstruturaInativaApiTests` (1).
- **Frontend: 616 testes aprovados (553 + 63 novos), build de produção concluído** (reexecutado por mim após o relatório do subagente que o implementou).
- **Validação funcional do implementador:** script `Novo-TenantDeEstruturaDeDemonstracao.ps1` executado contra a API real (organizações, unidades, setores, abrangência, desativação, usuários, vínculos e mapeamentos, sem erro) e conferência visual no navegador embutido: login do administrador geral, seletor "Visão consolidada", Estrutura → Organizações e Setores (exclusivo, direto, centralizado, compartilhado e "bloqueada por estrutura superior inativa"). **Não percorri no navegador**: o roteiro inteiro, vínculos na tela do usuário, mapeamentos pela tela, troca de contexto entre abas, nem a visão do atendente restrito. Responsividade em celular **não testada**.
- **Não executados:** testes do TurnRunner/FlowRouter/Capabilities com estrutura inativa (só o código e o Sender/Embedded têm teste dedicado); teste de concorrência da desativação com operação em curso; teste de isolamento da fila por vínculo com banco real (BL-34); testes com provedores reais ou WhatsApp real (proibidos nesta etapa).

## 5. Correções da auditoria (29/11/2026)

A Etapa 06 foi **reprovada** na auditoria (seis P1 e um P2: E06-01 a E06-07). As correções estão no ADR 0044 §10, **sem commit**, aguardando reavaliação e reauditoria do Codex. Novos usuários fictícios do `demo-estrutura` (rodar de novo `Novo-TenantDeEstruturaDeDemonstracao.ps1`): `admin.norte@demo-estrutura.local` / `DevLocal-AdminNorte-2026!` (administrador restrito: só a Filial Norte da Alfa) e `atendente.setor@demo-estrutura.local` / `DevLocal-AtendSetor-2026!` (só a Coleta da Filial Centro). Credenciais fictícias de desenvolvimento.

Roteiro adicional pelo navegador: (a) entre como `admin.norte`: só a Filial Norte aparece em Estrutura; editar a Filial Centro ou a organização é recusado; (b) como `atendente.setor`: só os atendimentos da Coleta da Filial Centro (não os outros setores da unidade); (c) como `admin.norte`, remover o ÚLTIMO vínculo da Rita (Filial Norte) é recusado (devolveria a organização inteira); como administrador geral, a mesma remoção é permitida.

## 6. Validação complementar (29/11/2026)

Novos testes (8, todos aprovados): `IsolamentoPorVinculoNaFilaTests` (3, ContactCenter com filas populadas), `IsolamentoPorVinculoEmbeddedApiTests` (1, sessão Embedded com revogação), `JanelaDaDesativacaoNaTransferenciaTests` (2, intercalação controlada), e 2 em `FluxoPontaAPontaTests` (consulta externa admitida antes da desativação conclui; desativação antes do gate impede a admissão). Suíte completa de integração: **2.328 testes, 2.313 aprovados, 15 ignorados, 0 falhas, 41,9 min**. Resultados completos (TRX, saída do console e resumo por teste) em `C:\Projetos\ferramentas\backups\ia.bimeta\resultados-integracao-20261129\`. Limite residual declarado: BL-39.

## 7. Segunda rodada de correções (29/11/2026)

Reauditoria do Codex: REPROVADO com quatro P1 remanescentes (E06-01 CustomerOnly e ativações; E06-03 autoridade desatualizada; E06-04 admissão de operações externas; E06-05/BL-39 transferência). Corrigidos e descritos no ADR 0044 §11, **sem commit**, aguardando nova auditoria. Testes novos (todos com PostgreSQL real): `AutoridadeAdministrativaRevalidadaApiTests` (6, barreira determinística na trava de admissão), `AdmissaoEConfirmacaoPorEstruturaTests` (8, conector simulado), `JanelaDaDesativacaoNaTransferenciaTests` (5, cenários A, B, C e D), `IsolamentoPorVinculoEmbeddedApiTests` (2, inclui CustomerOnly), um de ativações por unidade em `FluxoPontaAPontaTests` e um de defesa em profundidade em `CustomerOnlyAccessTests`. Roteiro adicional: como `admin.norte`, `/workflows` mostra só as ativações da Filial Norte. Resultados e logs em `C:\Projetos\ferramentas\backups\ia.bimeta\resultados-etapa06-rodada2\`.

Resultados finais desta rodada (30/11/2026): unitários e arquitetura **3.824 aprovados, 0 falhas**; integração completa **2.347 testes, 2.332 aprovados, 15 ignorados, 0 falhas, 37,1 min** (logs completos em `C:\Projetos\ferramentas\backups\ia.bimeta\resultados-etapa06-rodada2\final\`). Uma execução anterior da mesma rodada teve 6 falhas: 4 de `UserAdmission*` (o preparo usava um ator inexistente no banco, agora persistido; ver ADR 0044 §11) e 2 intermitentes (`Tres_administradores_enviando...` e `A_conferencia_acha_o_arquivo_sumido...`) que passaram isoladas (2 de 2) e na execução final, causa não identificada. Demonstração de falha sem a correção: 4 mutações temporárias (backup e restauração conferidos por SHA-1) derrubaram os testes de E06-03, E06-04, E06-05 e E06-01 (esta só quando as duas camadas foram mutadas). Frontend: sem alteração nesta rodada (último resultado: 616 aprovados).

## 8. Terceira auditoria e preparação da homologação funcional (30/11/2026)

Parecer do Codex (3.ª auditoria): **APROVADO COM RESSALVAS** (E06-01 a E06-07 resolvidos; sem P0 e P1 **naquela auditoria**; afirmação histórica, **superada** pelas 4.ª e 5.ª auditorias, ambas REPROVADAS: ver §12 e §13). Implementada a proteção preventiva **E06-R3-01** (ADR 0044 §12, BL-40): a API e o Worker só sobem se Tenancy, Identity e Conversations usarem o mesmo banco PostgreSQL (`SharedDatabaseGuard`; 12 testes unitários e 5 de integração; 270 testes direcionados de travas e concorrência, 0 falhas). Ressalvas consolidadas no backlog: BL-41 a BL-45. O roteiro de homologação funcional (usuários, dados, passos, resultados esperados e restauração) está em [HOMOLOGACAO-FUNCIONAL-ETAPA-06.md](HOMOLOGACAO-FUNCIONAL-ETAPA-06.md). Novo script de dados: `tools\dev\Add-DadosOperacionaisDeEstruturaDeDemonstracao.ps1` (número simulado sem credencial, 5 conversas fictícias na fila, fluxo e ativações por unidade). Backup pré-homologação: `C:\Projetos\ferramentas\backups\ia.bimeta\H06-pre-homologacao-20261130-095856`.


## 9. Ratificações empresariais de 30/11/2026 (DE-E06-013 a 017)

Cinco regras foram aprovadas pelo proprietário em 30/11/2026 (texto normativo: ADR 0044 §13; regras: `docs/REGRAS-DE-NEGOCIO.md` §5 e §5.2). **Aprovação empresarial não é conclusão técnica: a Etapa 06 continua aberta, sem commit, aguardando reauditoria independente, homologação funcional e autorização expressa.**

| Ratificação | Comportamento anterior | Comportamento final | Situação |
|---|---|---|---|
| 01 — setores compartilhados (DE-E06-013) | Organização responsável inativa bloqueava o setor para todos | O gate distingue o contexto atendido do responsável: a responsável inativa só bloqueia o próprio contexto; para outra organização vale a abrangência (`coverage` se não atende); setor inativo bloqueia todos; unidade atendida inativa bloqueia só ela; o corte de reativação de B não é movido pela reativação de A | **Implementada** |
| 02 — última organização ativa (DE-E06-014) | Já protegida sempre, sob a trava do tenant | Sem mudança de comportamento; verificada, inclusive com concorrência | **Verificada sem alteração** |
| 03 — vínculos (DE-E06-015) | Remover o último vínculo exigia a organização inteira; auditoria igual à das demais remoções | Mesma regra; **auditoria própria `identity.structure-link.remove-last`** para a remoção que amplia o acesso | **Verificada; auditoria acrescentada** |
| 04 — `AllTenant` (DE-E06-016) | Configurar exigia o nível do tenant, mas **retirar ou reduzir** a abrangência global não | Retirar ou alterar `AllTenant` também exige `StructureManage` no nível do tenant; rótulo "Todas as organizações do tenant" | **Lacuna corrigida** |
| 05 — admissão descentralizada (DE-E06-017) | Limitação preventiva (BL-38) | Sem alteração; **programada para a Etapa 07** | **Não implementada** |

**Arquivos de código alterados:** `Department.cs` (`Serves`), `IStructureStore.cs` (`StructureChain.Coverages`), `StructureStore.cs`, `StructureOperationGate.cs`, `StructureDirectory.cs`, `StructureAdminService.cs` (guarda `AllTenant`), `UserStructureLinkService.cs` (auditoria), frontend `estrutura.ts` e `Estrutura.test.tsx` (rótulo). **Sem migration, sem mudança de contrato público, sem alteração dos consumidores do gate.**

### Resultados (execuções reais do implementador, 30/11/2026)

- Build da solução: 0 erros.
- Unitários e arquitetura (18 projetos, inclusive 92 de arquitetura): **3.846 aprovados, 0 falhas, 0 ignorados**. Tenancy 159 (11 novos: `R01_*` e `R04_*` em `StructureOperationGateTests`).
- Integração direcionada, PostgreSQL e API reais: **9 testes novos** em `RatificacoesDaEtapa06ApiTests` (R01 ×2, R02 ×2 inclusive concorrente, R03 ×3 inclusive concorrente com barreira determinística na trava, R04 ×2), todos aprovados.
- **Integração completa: 2.361 testes, 2.344 aprovados, 15 ignorados, 2 falhas** (34 min). As 2 falhas são `EmbeddedHardeningApiTests.O_exchange_recusa_corpo_acima_do_teto_com_ou_sem_content_length_sem_virar_500` (`/embed/v1/exchange`), a intermitência de infraestrutura já registrada (BL-25); reexecutada a classe **3 vezes isoladamente: 58/58 aprovados nas três**. Não foi reproduzida nem explicada além disso, e não há relação demonstrada com esta mudança.
- Frontend: **616 testes aprovados** e build de produção concluído.
- **Evidência de regressão (mutações temporárias, backup e restauração conferida por hash):** (M1) gate sem a distinção do contexto atendido → R01 falha; (M2) sem a guarda de `AllTenant` → R04 falha; (M3a) sem a recusa do último vínculo → os dois R03 falham; (M3b) remoção sem a trava → o teste concorrente falha; (M4) inativação sem a contagem → os dois R02 falham. A cobertura unitária do R01 também foi demonstrada com o gate anterior (4 dos 11 testes novos falham). Esta evidência é do **implementador**, não de avaliador independente (BL-45).
- Verificação ao vivo no Api de desenvolvimento (R04): administrador da Beta recusado (403) ao tornar o setor global e ao revertê-lo; administrador geral aceito (200); setor restaurado.

### Limitações e riscos remanescentes

- O R01 **não é observável de ponta a ponta pela interface**: conversas em setor compartilhado entre organizações só existirão na Etapa 07 (o Conversations exige o setor na unidade da sessão) e a interface não mostra o estado por organização atendida (BL-47). A prova é o gate, em teste.
- **BL-46** foi decidido em 01/12/2026 (DE-E06-018, 019, 020 e 021): ver §10 e §10.6. Implementado/provado por teste; **não** declarado resolvido (reauditoria independente e homologação funcional pendentes).
- Concorrência do R02 e do R03: provada por barreira determinística (R03) e por seis rodadas de requisições simultâneas (R02), não por prova formal; a segurança vem da trava consultiva do tenant em PostgreSQL (premissa de banco compartilhado, `SharedDatabaseGuard`).
- **CORREÇÃO (01/12/2026):** a frase anterior "os vínculos não se aplicam às sessões Embedded/CustomerOnly" estava **errada**: os vínculos se aplicam, são relidos a cada requisição e têm teste (§10.3). Não testado: responsividade em celular.


## 10. BL-46, Embedded/CustomerOnly, consumidores do gate e BL-25 (rodada de 01/12/2026)

Decisões empresariais **DE-E06-018 e DE-E06-019** (aprovadas em 01/12/2026; texto: ADR 0044 §14; `docs/REGRAS-DE-NEGOCIO.md` §5). **A Etapa 06 continua aberta; sem commit; reauditoria independente e homologação funcional pendentes.**

### 10.1. DE-E06-018 — administração do setor compartilhado com a responsável inativa

- **Antes:** a atualização, a abrangência e a situação de um setor exigiam a permissão sobre a organização **responsável** (inclusive o administrador local dela, mesmo inativa); administradores de organizações atendidas já eram recusados.
- **Agora:** se o setor é compartilhado (abrangência diferente de `Own`) e a responsável está inativa, `StructureAdminService.RequireTenantLevelWhenSharedAndResponsibleInactiveAsync` exige `StructureManage` no **nível do tenant** em `UpdateDepartment`, `SetCoverage` e `SetStatus(Department)`; recusa auditada como `Denied`. Propriedade preservada; sem transferência; sem mecanismo paralelo; sem migration. `UpdateDepartment` e `SetCoverage` passaram a rodar sob a trava consultiva do tenant (a mesma da desativação), sem nova ordem de aquisição.
- **Não é exceção ao bloqueio operacional:** o gate não foi tocado e segue bloqueando o contexto da responsável.
- **Reativar o próprio setor com a responsável inativa:** estava sem decisão neste ponto; foi decidido depois, no mesmo dia (DE-E06-021, §10.6).

### 10.2. DE-E06-019 — operações pendentes (verificação por leitura de código, sem alteração de comportamento)

Resultado da inspeção (feita por um subagente de leitura e conferida por mim nos pontos centrais; **não** é auditoria independente): todos os consumidores do gate (`OutboundSender`, `TurnScheduler`, `TurnRunner`, `FlowRouter`, `FlowRuntime`, `CapabilityExecutionService`, `QueueRouter`, `HandlingService`, `SessionAuthenticator`, `StructureMappingService`) usam apenas `IsOperational`/`OperationalSince`; nenhum compara `BlockedBy` por string nem trata motivo desconhecido como operacional; exceções do gate nunca liberam (Sender e Capabilities convertem em bloqueio `unavailable`; os demais propagam).
- Corretos: pendentes preservados; novas operações automáticas bloqueadas; mensagens recebidas preservadas e não processadas; resposta de IA bloqueada antes do modelo; envio não admitido adiado (Defer sem gastar tentativa) e, ao reativar, falha definitiva visível `structure-reactivated` (sem reenvio automático; retomada por `RequestResend`); fluxos e efeitos preparados antes do corte nunca realizados; consultas externas não admitidas recusadas, admitidas concluem; a reativação não reprocessa (corte por `OperationalSince`; o de B não é movido pelo de A).
- **Ressalvas registradas (sem correção nesta rodada):** BL-35 (mantida); **BL-48** (`coverage` é permanente, mas tratado como suspensão: reenfileiramento ocioso a cada 1–2 min; rótulo cru na tela); **BL-49** (lacunas de teste; org nula pula a conferência em `TurnRunner`/`CapabilityExecutionService`, alcance não demonstrado; a resposta humana era registrada no Conversations mesmo com estrutura inativa, mas o envio ficava retido). A interpretação pedida ao proprietário foi respondida: o **registro** da resposta oficial também é bloqueado (DE-E06-020, corrigido em §10.6).

### 10.3. Embedded e CustomerOnly — resposta à dúvida sobre os vínculos

A frase do relatório anterior ("os vínculos não se aplicam a elas") estava **errada**. Os vínculos **se aplicam** às duas modalidades; o que não existe é administrar vínculos pela interface Embedded.
- **Modelo:** só há sessões `Interactive` e `Embedded`; dentro de `Embedded`, identidade `Mapped` (usuário interno mapeado) ou `Jit` (federado); modo `FullAttendant` (6 permissões, só a organização da conexão) ou `CustomerOnly` (sem permissões; só atendimentos do cliente autorizado). Contas administrativas são inelegíveis (`EmbeddedSessionPolicy.IsEligible`). O principal Embedded carrega os vínculos da organização da conexão (`SessionAuthenticator`, leitura a cada requisição, sem cache; token opaco).
- **Interseção (E, nunca OU):** limite da conexão (`AccessPolicy.IsOutsideEmbeddedScope`) E vínculos (`QueueAccess.Within` / `StructureScope`, também no SQL antes da paginação) E, no CustomerOnly, cliente autorizado (`CustomerRead` exige `Within`; a autorização por cliente nunca amplia a abrangência).
- **Administrar × respeitar:** `EmbeddedRoutePolicy` (lista fechada, sem `/users/...`), teto de permissões e inelegibilidade administrativa impedem administrar vínculos pela sessão Embedded; o acesso operacional (itens, conversa, mensagens, anexo, histórico do cliente) passa por `Within` em todas as rotas (404 se fora da abrangência).
- **Cenários provados por API real e PostgreSQL real** (`IsolamentoPorVinculoEmbeddedApiTests`): vínculo de unidade em `FullAttendant`; CustomerOnly com cliente em duas unidades; alteração e remoção de vínculo na mesma sessão, sem novo login; **novo em 01/12/2026:** remoção do **último** vínculo restritivo com sessão Embedded: administrador restrito é recusado (a sessão segue restrita), quem tem a organização inteira remove, a sessão passa a ver a organização da conexão inteira (e só ela) e a auditoria `identity.structure-link.remove-last` é gravada. Limite entre organizações/tenants: `EmbeddedOrganizacaoApiTests`, `HistoricoPorClienteApiTests`; organização da conexão inativa derruba a sessão: `EmbeddedEstruturaInativaApiTests`.
- **Achados (nenhuma violação P0/P1):** P2/P3 de teste e desenho em BL-49 (vínculo de setor, anexo, escritas e `history` do item sem teste Embedded de API; `IStructureLinkReader` opcional no `SessionAuthenticator`, só a composição real o impede; unidade ou setor inativos não derrubam a sessão Embedded, só bloqueiam operações, coerente com o ADR 0044 §6).
- **Não aplicável, com justificativa:** conceder permissão por vínculo (o vínculo só restringe); administrar vínculos pela interface Embedded (bloqueado em três camadas).

### 10.4. BL-25 — investigação (permanece ABERTO)

`O_exchange_recusa_corpo_acima_do_teto_com_ou_sem_content_length_sem_virar_500` usa Kestrel real em loopback: o servidor recusa cedo (400 com `Content-Length`; 413 por `BadHttpRequestException` sem ele) enquanto o cliente ainda envia ~200 KB; o log "quiet" da suíte de 30/11 não preservou a exceção das 2 falhas. Hipótese (não demonstrada): sob carga a conexão é reiniciada antes de o cliente ler a resposta (exceção de transporte, não resposta HTTP). Reproduções: 3 execuções isoladas e 6 execuções da classe inteira (58 testes) com 8 processos girando CPU: 58/58 em todas; a suíte completa de 01/12 (2.364 testes) **não repetiu** a falha. Classificação: causa **desconhecida**; sem evidência de defeito funcional ou de segurança (o servidor recusa); provável instabilidade de teste/transporte; sem relação demonstrada com as alterações recentes. Risco residual: falso negativo intermitente no gate. Recomendação: capturar a exceção (logger `trx` ou verbosity normal) na próxima ocorrência; só então decidir entre tratar o reset do transporte no teste (sem relaxar o status esperado) ou corrigir o servidor. **Nenhum teste foi alterado, nenhum timeout aumentado; severidade não reclassificada.**

### 10.5. Resultados (execuções reais, 01/12/2026)

- Build: 0 erros. Unitários e arquitetura (18 projetos, 92 de arquitetura): **3.846 aprovados, 0 falhas, 0 ignorados** (sem teste unitário novo; a cobertura do BL-46 é de integração).
- Testes direcionados novos/ampliados: `AdministracaoDeSetorCompartilhadoApiTests` (2), `RatificacoesDaEtapa06ApiTests` (9) e `IsolamentoPorVinculoEmbeddedApiTests` (3): **14 aprovados**.
- Mutações temporárias (backup, recompilação efetiva, restauração conferida por hash `True`): M5 (helper do BL-46 sem efeito) → o teste de administração falha; M6 (remoção do último vínculo sem a recusa) → o teste Embedded R03 falha. As cinco mutações anteriores (M1 a M4) seguem válidas. Evidência do **implementador** (BL-45).
- **Integração completa:** 2.364 testes, **2.349 aprovados, 15 ignorados, 0 falhas** (cerca de 37 min; relatório trx de 700 MB removido depois da leitura). Os 15 ignorados são os mesmos das rodadas anteriores (não investigados nesta rodada). A falha do BL-25 **não ocorreu**, o que não prova resolução.
- Frontend: sem alteração nesta rodada (616 aprovados e build ok em 30/11).
- Verificação ao vivo no Api de desenvolvimento (DE-E06-018): com a Alfa inativa, `admin.beta` recebe 404 em cadastro, abrangência e situação do setor da Alfa; `supervisor` recebe 403; `admin` (tenant) recebe 200; a Alfa foi reativada e o setor está inalterado.

## 10.6. DE-E06-020 e DE-E06-021 (adequações complementares finais de 01/12/2026)

Decisões empresariais aprovadas em 01/12/2026 (texto: ADR 0044 §14.1 e §14.2; `docs/REGRAS-DE-NEGOCIO.md` §5). **Aprovação empresarial, implementação, auditoria e homologação são coisas distintas: aqui há implementação e prova por teste do implementador. Etapa 06 aberta; sem commit; BL-46 não declarado resolvido.** Backup antes das alterações: `C:\Projetos\ferramentas\backups\ia.bimeta\pre-de020-20261201`.

### 10.6.1. DE-E06-020 — resposta humana em contexto inativo

- **Divergência (comprovada antes de corrigir):** `HandlingService.RegisterHumanReplyAsync` gravava a mensagem oficial e o evento `OutboundMessageRequested` sem consultar o gate; só o envio ficava retido pelo Sender. `RequestResendAsync` também.
- **Correção:** nos dois métodos, depois da trava da sessão e das condições do pedido, `LockStructureSharedAsync` e leitura de `IStructureOperationGate.GetAsync(tenant, org, unidade, setor)` **na mesma transação da gravação**; inativo → `StructureNotOperational` (resposta, valor 11) / `StructureNotOperational` (reenvio, valor 9), sem gravar nada. A desativação toma a mesma trava em modo exclusivo (E06-05/BL-39): não há janela entre a leitura e o commit. Ordem de aquisição inalterada (sessão → estrutura → cota de anexos). Sem migration. `ContactCenterEndpoints.ReplyResult` traduz para **409** `code = StructureNotOperational` com mensagem explicativa (os três caminhos: texto, modelo, arquivo). O `DelegatedContractsShapeTests` (guarda do contrato do ADR 0014) foi atualizado, de forma **aditiva** (valor novo ao fim), para incluir o desfecho.
- **Preservado:** mensagens do cliente, histórico, idempotência (o mesmo `OperationId` já aplicado devolve o original), operações externas já admitidas, cortes temporais, travas existentes e `SharedDatabaseGuard`. Sem rascunho, anotação interna ou recuperação adicionais.
- **Testes novos (PostgreSQL real; API real onde indicado):**
  - `RespostaHumanaEmEstruturaInativaTests` (Conversations, 4): organização, unidade e setor inativos recusam a resposta sem gravar mensagem nem evento, preservam o histórico e as mensagens do cliente, a repetição do mesmo `OperationId` segue recusada e a **retomada manual** vale depois da reativação sem reprocessamento; reenvio recusado e retomado; **concorrência** (6 respondentes × 12 respostas contra a inativação da organização: todo desfecho é `Applied`, `StructureNotOperational` ou `StaleState`, **nenhuma resposta é registrada depois do instante efetivo da inativação** e o que está gravado é exatamente o que foi aplicado); limitação do produto (sessão não nasce em setor de outra organização).
  - `RespostaHumanaEmEstruturaInativaApiTests` (Embedded, 2): atendente do painel (**Standalone**) e sessão **Embedded FullAttendant** respondem em contexto ativo; com a unidade ou o setor inativos a chamada direta à API é **409** com mensagem explicativa, sem mensagem oficial persistida, histórico consultável (200), retomada manual após a reativação; organização inativa derruba a sessão Embedded (401) e recusa o painel no backend (401/403/404/409), sem gravar nada, e a retomada volta. `CustomerOnly` não tem rota de resposta (`HistoricoPorClienteApiTests`): nada a recusar.
- **Mutações temporárias (backup, recompilação efetiva, restauração conferida por hash):** M7 (resposta sem a recusa do gate) → 4 dos 6 testes novos de resposta falham; M8 (reenvio sem a recusa) → o teste de reenvio falha; M9 (resposta sem a trava estrutural compartilhada) → o teste de concorrência falha **em uma execução** (a detecção de uma corrida depende do intercalamento; **não** é prova formal, ver limitações). Hash original restaurado nas três (`mutacoes-de020.log`). Evidência do **implementador** (BL-45).
- **Não suportado pelo produto hoje (demonstrado, sem antecipar a Etapa 07):** "setor compartilhado cuja responsável está inativa, com a atendida ativa e autorizada" **não é colocação possível de uma sessão** (a ingestão recusa o setor de outra organização), portanto não há resposta humana a testar nesse caso; ele é provado no gate (`AdministracaoDeSetorCompartilhadoApiTests`). Ausência de abrangência operacional: idem (só aparece em setor de outra organização).

### 10.6.2. DE-E06-021 — reativação de setor compartilhado com a responsável inativa

- **Verificação do código:** o comportamento **já existia** (DE-E06-018 + `SetStatusAsync`): confirmação e justificativa obrigatórias, `StructureStatusManage` na responsável e `StructureManage` do tenant quando compartilhado e a responsável inativa, `StructureChange` com motivo e ator, auditoria `tenancy.structure.reactivate`, corte `OperationalSince` por estrutura. **Nenhuma divergência comprovada; nenhuma alteração de código.**
- **Teste novo** (`AdministracaoDeSetorCompartilhadoApiTests`, 1; A responsável inativa, B atendida ativa, C não abrangida, D de outro tenant): administrador do tenant reativa; administradores locais (A e B) recusados na reativação e em quatro mudanças sucessivas de abrangência; sem confirmação ou sem justificativa → 400; A permanece `organization`; B volta a operar com `OperationalSince` posterior à reativação; C permanece `coverage`; D não alcança o setor; propriedade inalterada; auditoria de sucesso e negação; justificativa no histórico. Regressão de setor exclusivo e `AllTenant` no teste vizinho (já existente).

### 10.6.4. Resultados (execuções reais, 01/12/2026)

- Build da solução: 0 erros, 0 avisos. Unitários e arquitetura (18 projetos, 92 de arquitetura): **3.846 aprovados, 0 ignorados**; na primeira execução **1 falha** (`DelegatedContractsShapeTests`, guarda do contrato que lista os desfechos da resposta humana, esperada pelo valor novo): atualizada de forma aditiva e reexecutada, 0 falhas. Sem teste unitário novo.
- Testes novos: 7 (4 + 2 + 1), todos aprovados isoladamente e na suíte.
- **Integração completa, 1.ª execução: 2.371 testes, 2.354 aprovados, 15 ignorados, 2 FALHAS** (40 min 37 s): `StatusDoAmbienteTests.O_limite_vem_da_configuracao_e_uma_empresa_nao_enxerga_a_outra` (esperado código 0, obtido 2; 22 s contra 2 s isolado) e `EditorDeFluxosComApiRealTests.O_administrador_cria_edita_valida_publica_simula_e_ativa_um_fluxo_pelo_editor_contra_a_API_real` (37 s contra 10 s isolado). **Causa não demonstrada**; aprovaram isolados (12 de 12) e na 2.ª execução. Sinal de lentidão sob carga prolongada, mesma família do BL-43; **não classificadas como irrelevantes e não relacionadas por prova** (log: `integracao-completa.log`).
- **Integração completa, 2.ª execução (sem alteração de código): 2.371 testes, 2.356 aprovados, 15 ignorados, 0 falhas** (40 min 46 s; `integracao-completa-2.log`). Os 15 ignorados continuam os do BL-44 (pgvector e Ollama reais). BL-25 não ocorreu em nenhuma das duas.
- Frontend: não alterado, não reexecutado.
- Mutações M7, M8 e M9: ver §10.6.1.

### 10.6.3. Garantias e limitações

- **Concorrência e integridade:** a decisão e a gravação da resposta ocorrem sob a trava estrutural compartilhada, na mesma transação (atomicidade da mensagem + evento). **Isolamento:** o gate é por tenant e falha fechada; a sessão pertence a um tenant e organização; nada cruza tenants.
- **Limitações:** (1) a prova de concorrência é por intercalação real (72 respostas × 1 inativação), não formal; a segurança vem da trava consultiva em PostgreSQL (`SharedDatabaseGuard`); (2) a interface não foi alterada nem verificada visualmente (exibe o erro genérico com o texto do backend); (3) `CustomerOnly`, setor de outra organização como colocação de sessão e abrangência operacional só se observam por gate/testes; (4) idempotência: uma resposta já aplicada antes da inativação e repetida depois devolve o resultado original (sem novo efeito), comportamento deliberado.

## 11. Quarta auditoria independente (Codex, 01/12/2026): REPROVADA (P1 = 3, P2 = 5, P3 = 1) e correções do implementador

**Parecer original preservado: REPROVADA.** O relatório integral não está disponível no ambiente local; os achados constam do prompt do proprietário de 01/12/2026. Não há decisão empresarial nova (DE-E06-001 a 021 valem). Cada achado: **identificado pelo auditor; corrigido pelo implementador; comprovado por testes do implementador; reauditoria independente PENDENTE; nenhum confirmado pelo auditor.** Texto de decisão técnica: ADR 0044 §15. Backup antes das alterações: `C:\Projetos\ferramentas\backups\ia.bimeta\pre-r4-20261201`.

### 11.1. R4-01 — matriz das operações que alteram atendimento (inventário por leitura de código, subagente de leitura; conferido nos pontos centrais)

| Operação (rota) | Persistência | Antes | Agora (no ponto de efetivação) | Embedded |
|---|---|---|---|---|
| Entrar na fila / handoff (`POST /handoffs`, TurnRunner, fluxos) | item no CC (tx própria) → `Transition` no Conversations | só consulta do `QueueRouter` (sem trava) | `Transition` sob sessão→estrutura compartilhada→gate; intenção cancelada se recusada | não (fora da lista) |
| Assumir (`claim`), próxima da fila (`claim-next`) | idem | sem gate | `Transition` com gate; 409 `StructureNotOperational`; estado inalterado | FullAttendant |
| Atribuir (`assign`) | idem | sem gate | idem | não (fora da lista) |
| Liberar (`release`), devolver à IA (`return-to-ai`) | idem | sem gate | idem | FullAttendant |
| Transferir entre filas / contextos (`transfer`) | `TransferSession` (se muda unidade) + `Transition` | só o DESTINO; mesma unidade sem gate nenhum | ORIGEM e destino no `TransferSession`; mesma unidade coberta pelo `Transition` | FullAttendant |
| Encerrar (`close`) | `CloseSessionDelegated` | sem gate | gate depois da idempotência e das condições | FullAttendant |
| Responder / modelo / arquivo (`reply*`) | `RegisterHumanReply` | gate (DE-E06-020) | inalterado; scanner só depois da verificação prévia (R4-06) | FullAttendant |
| Reenvio | `RequestResend` | gate (DE-E06-020) | inalterado | n/a |
| Prioridade (`priority`), vínculo de cliente (`customer-link`) | só DB do CC / dado do contato | sem gate | **sem gate, por decisão de escopo** (não mudam responsável, modo nem envio; ver 11.2) | não / FullAttendant |
| Reconciliador do Worker, projeções (`ApplyHandlingModeChanged` etc.), `ResyncAsync` | espelham o que o Conversations decidiu | isentos | **isentos** (reconciliação de efeito já efetivado) | n/a |
| Recepção de mensagem, status de entrega, leituras, histórico, anexo, consentimento/opt-out, `FenceHandling`, `RaiseSessionAttention`, locale | — | isentos | **isentos** (preservam histórico e segurança do cliente) | leituras: FullAttendant e CustomerOnly |

CustomerOnly não alcança nenhuma rota de escrita.

### 11.2. Exceções legítimas e decisões de escopo

- **Isentas:** o que preserva história e segurança do cliente (recepção, leitura, consentimento/opt-out) e a reconciliação de efeito JÁ efetivado: a repetição de uma transição ou resposta já aplicada devolve `AlreadyApplied`, mesmo com o contexto inativo, porque a idempotência é avaliada antes do gate (teste `Intencao_nascida_antes...`).
- **Decisão do implementador da 4.ª rodada (SUPERADA em 01/12/2026 pelas DE-E06-022 e DE-E06-023, §12):** `priority` e `customer-link` ficavam sem gate (não alteram quem atende, o modo, nem geram envio); o proprietário decidiu bloqueá-los em contexto inativo. Encerrar, liberar e devolver à IA FORAM bloqueados, em linha com a DE-E06-019 ("nenhum encerramento nem transferência automáticos" e "novas operações humanas bloqueadas"); a consequência é que a fila de um contexto inativo não pode ser esvaziada por atendente até a reativação. Se o proprietário preferir isentar `release` e `close` para esvaziar a fila, é decisão empresarial nova e não foi tomada.
- **Intenção pendente:** `IntentStartedAt` (o `PendingOperation.StartedAt` do item) vai para o Conversations: intenção nascida antes do corte `OperationalSince` do contexto é recusada e cancelada; a reativação nunca a efetiva sozinha. Não há recuperação operacional (Etapa 07).

### 11.3. R4-02/R4-05 — abrangência e execução tardia

Regra central: `Department.ServesContext` (gate e diretório). Corte: tabela `tenancy.department_service_epochs` (uma linha por contexto que PASSOU a ser atendido; ver ADR 0044 §15). Cenários obrigatórios (testes `AbrangenciaEOperacoesDoSetorTests`): **A** (unidade com atendimento é retirada e restaurada: a operação antiga é recusada; a nova vale); **B** (retirada e restauração sem Worker observar: o corte, não a observação, impede a execução); **C** (só uma unidade é alterada: o corte e as operações da outra permanecem idênticos). **A correção do R4-02 CONFIRMOU a nova alcançabilidade levantada pelo ChatGPT** (conversa existente na própria organização responsável ou em unidade retirada passa a ficar `coverage`-bloqueada). `TurnRunner` cancela e `OutboundSender` falha de modo visível (`structure-coverage`); `FlowRouter`/`FlowRuntime`/`CapabilityExecutionService` já encerravam por `!IsOperational` e pelo corte. Desempenho: uma leitura indexada a mais por consulta do gate; no `SetCoverage`, uma varredura de organizações e unidades do tenant (pequena). Migration aditiva `20261201152109_AddDepartmentServiceEpochs` (tabela nova; sem dados a inicializar; ausência de linha = atendido desde sempre).

### 11.4. R4-03 — matriz da autorização de abrangência (teste `AutorizacaoDeAbrangenciaApiTests`)

Com a responsável inativa: `Own→Own` (permissões existentes: admin da responsável aceito); `Own→AllOrganization/Selected(A)/Selected(B)/AllTenant`, `Selected→Own/AllOrganization/Selected`, `AllOrganization→Selected`, `AllTenant→Own`: **só o nível do tenant**; recusados (403/404, abrangência e auditoria de sucesso inalteradas): admin da responsável, admin da atendida, admin com concessões em duas organizações sem o tenant, usuário sem permissão e administrador de outro tenant. Com a responsável ativa o comportamento anterior se mantém.

### 11.5. Endurecimento preventivo

R4-04 (leitor obrigatório; 3 testes unitários novos); R4-06 (2 testes de integração com verificador espião); R4-08 (guarda: 6 testes unitários + 3 com PostgreSQL real: **comprovado**: mesmo endpoint, `localhost` x `127.0.0.1` do mesmo servidor, banco diferente recusado, endereço inalcançável recusado; **só recusado preventivamente** (não comprovável neste ambiente): `::1` quando o servidor não escuta nele, instâncias distintas atrás de apelidos, listas de hosts); `RunExclusiveAsync` (Tenancy e Identity): reaproveitar transação só se ela detém a trava (senão falha fechada); nenhum caminho produtivo inseguro foi encontrado na leitura (o Tenancy só abre transação aí). Configuração suportada: **um destino PostgreSQL único** para Tenancy, Identity e Conversations.

### 11.6. Testes novos e mutações

Testes novos de integração: `OperacoesDeAtendimentoEmEstruturaInativaApiTests` (2), `AbrangenciaEOperacoesDoSetorTests` (3), `AutorizacaoDeAbrangenciaApiTests` (2), `VerificacaoDeArquivoAposRecusaEstruturalTests` (2), `ConcorrenciaDeterministicaDaEstruturaTests` (4, determinísticos: barreiras = travas consultivas reais observadas em `pg_locks`; sem `Task.Delay` na ordem), `SharedDatabaseGuardComPostgresRealTests` (3), `IsolamentoPorVinculoEmbeddedApiTests` (+1: vínculo unidade+setor, leitura, histórico, anexo, escritas, revogação e repetição); unitários: `AuthenticationServiceTests` (+3), `SharedDatabaseGuardTests` (reescritos/ampliados). O teste probabilístico da DE-E06-020 foi mantido como complemento. **Mutações temporárias (backup, recompilação efetiva, hash restaurado `True` em todas):** M10 (`Transition` sem gate) → 4 falhas; M11 (encerramento sem gate) → 1; M12 (transferência sem a origem) → 1; M13 (abrangência só para organização diferente da responsável, como antes) → 2; M14 (guarda administrativa só pelo modo atual) → 1; M15 (cortes não gravados) → 1; M16 (verificação prévia removida) → 1; M17 (loopback unificado de novo) → 2. Evidência do **implementador**.
### 11.7. Resultados (execuções reais, 01/12/2026)

- **Build da solução:** 0 erros, 0 avisos. **Unitários e arquitetura (18 projetos, 92 de arquitetura): 3.852 aprovados, 0 falhas, 0 ignorados** (+3 do Identity e +3 do guarda; na primeira rodada de unitários dos módulos afetados houve 1 falha esperada em `DelegatedContractsShapeTests`, guarda do contrato de desfechos, atualizada de forma aditiva).
- **Frontend:** **616 testes aprovados** (42 arquivos), `npm run build` (tsc + vite) **ok** (aviso preexistente de tamanho de chunk). Frontend não alterado nesta rodada.
- **Integração completa (PostgreSQL real): 2.388 testes: 2.372 aprovados, 15 ignorados, 1 FALHA** (43 min). A falha foi `RetencaoDeDadosTests.Toda_tabela_do_banco_esta_classificada_e_so_as_tecnicas_tem_tarefa_de_expurgo`: **causa DEMONSTRADA** — a tabela nova `tenancy.department_service_epochs` não estava no inventário de retenção (`RetentionInventory`); classificada como Configuração e reexecutada: **18 de 18 aprovados** (`Retencao*`). **A suíte completa NÃO foi reexecutada depois dessa correção** (alteração de um dicionário de classificação; reexecução isolada aprovada). Não houve intermitência BL-25 nem BL-43 nesta execução. Os 15 ignorados são os do BL-44.
- **Migration aditiva:** `AddDepartmentServiceEpochs` aplicada no banco de desenvolvimento (5433) depois de backup (`pre-r4-migration-epochs-20261201-135728`, pg_dump válido); o banco de teste migra pelo fixture. **Rollback:** tabela nova e vazia de dados de negócio; o `Down` só a descarta; nunca executar com dados em produção; contextos sem linha equivalem a "atendido desde sempre".
- **Determinísticos × probabilísticos:** determinísticos todos, exceto o teste de concorrência da DE-E06-020 (`Concorrencia_entre_respostas_e_a_inativacao...`, 72 respostas × 1 inativação), que é **probabilístico** e foi mantido como complemento; a prova de ordem está nos 4 testes de `ConcorrenciaDeterministicaDaEstruturaTests`.
- **Ambiente:** Api (http://localhost:5155, `/health` 200), Worker, frontend (5173), simuladores (5198 a 5201) e PostgreSQL (5433) no ar; Api e Worker subidos por `dotnet run --no-build`.
- **Limitações:** o relatório integral da 4.ª auditoria não estava disponível; `Mapped` (Embedded) não foi exercitado nas escritas (complementado na 5.ª rodada, §12.5); `CustomerOnly` não tem rota de escrita; IPv6 e instâncias atrás de apelidos só recusados preventivamente; a recusa de `priority`/`customer-link` não existia (decidida e implementada na 5.ª rodada, §12); a visualização na interface da mensagem 409 não foi verificada em navegador.

## 12. Quinta rodada (01/12/2026): DE-E06-022, DE-E06-023, verificação dos cortes e cobertura Mapped

**Situação:** a Etapa 06 **continua aberta**. O parecer **REPROVADA** da quarta auditoria permanece vigente até nova avaliação independente. Tudo abaixo é **evidência do implementador** (identificado/corrigido/verificado e comprovado por testes do implementador); **não confirmado pelo auditor**; a quinta auditoria independente, a homologação funcional e a autorização expressa do proprietário para o commit estão pendentes. Detalhe normativo: ADR 0044 §16.

### 12.1. DE-E06-022 — prioridade

- **Caminhos:** um só, `POST /contact-center/items/{id}/priority` → `QueueItemService.SetPriorityAsync` (permissão: supervisor da fila; contexto: posição da sessão no Conversations, com a projeção do item como reserva; persistência: `contact_center.queue_items` + `queue_item_history` + `queue_operations` + auditoria, na transação própria do ContactCenter; sem evento nem caminho assíncrono; **não** é rota Embedded).
- **Correção:** `IQueueItemRepository.SaveUnderStructureAsync` (trava estrutural **compartilhada** na transação do ContactCenter, gate lido sob a trava, recusa sem gravar). Outro módulo, outra conexão: **não** se presume atomicidade; a ordem é dada pela trava consultiva do banco (premissa de banco PostgreSQL único). HTTP **409 `StructureNotOperational`**.
- **Testes** (`PrioridadeEVinculoEmEstruturaInativaApiTests`, 15 com os de vínculo): ativo altera; unidade, setor e abrangência retirada recusam; organização inativa recusa; mesmo valor recusado; estado persistido (prioridade, histórico, recibos, auditoria de sucesso) idêntico; retomada manual; nada reprocessado; repetição idempotente de pedido já aplicado reconhecida; outro tenant/outra organização 404; sessão embutida/CustomerOnly 403/404; concorrência determinística (A, B/C × inativação e abrangência, D) por `pg_locks`.

### 12.2. DE-E06-023 — vínculo manual ordinário

- **Inventário:** ver ADR 0044 §16.2. Ordinário e agora bloqueado: criar e desvincular pelo atendente embutido (FullAttendant). Preservados e **não alterados**: chamada assinada do servidor do sistema externo, revogação de acesso/sessões, consentimento e opt-out, recepção de mensagens. Não há alteração/substituição de vínculo no produto (não foi criada).
- **Correção:** `ContactLinkService.RequireStructureOperationalAsync` (trava compartilhada na unidade de trabalho do vínculo → gate da sessão → recusa antes de qualquer gravação).
- **Testes:** criação e remoção recusadas em unidade/setor/abrangência, vínculo anterior, histórico e auditoria idênticos, retomada manual; 404/403 de outra organização/tenant/não embutido **antes** do estado estrutural (sem oráculo); CustomerOnly 403; consentimento, chamada assinada e revogação de sessões continuam com a unidade inativa; concorrência determinística (A, B/C, D). **Mutações (evidência do implementador; backup, recompilação efetiva, hash restaurado `True` em todas):** M18 (vínculo sem recusa) → 4 falhas; M19 (prioridade sem recusa) → 6; M20 (prioridade sem a trava compartilhada) → 3; M21 (desvinculação sem recusa) → 2.

### 12.3. R4-01 — matriz final das operações humanas ordinárias

| Operação | Bloqueada em contexto inativo? | Onde | Observação |
|---|---|---|---|
| claim, claim-next, assign | Sim | HandlingExecutor → Conversations (trava compartilhada) | intenção recusada é cancelada; sem intenção pendente |
| release, return-to-ai | Sim | Conversations (`TransitionHandlingMode`) | DE-E06-019 |
| transferência | Sim (origem e destino) | Conversations (`TransferSession`) | |
| encerramento | Sim | Conversations (`CloseSessionDelegated`) | |
| resposta (texto, modelo, arquivo), reenvio | Sim | Conversations (`RegisterHumanReply`, `RequestResend`) | DE-E06-020; verificação prévia antes do scanner |
| **prioridade** | **Sim (nova)** | ContactCenter (`SaveUnderStructureAsync`) | DE-E06-022 |
| **vínculo manual de cliente (criar e remover)** | **Sim (nova)** | Conversations (`ContactLinkService`) | DE-E06-023 |
| Isentas legítimas | — | — | recepção de mensagens; consultas autorizadas; consentimento e opt-out; revogação de acesso/sessões; vínculo assinado do servidor do ERP; reconhecimento idempotente de operação já aplicada; projeções e reconciliação de efeito comprovadamente efetivado |

**Não existe** caminho ordinário de escrita de atendimento sem proteção estrutural nos módulos inventariados (conferido na rota a rota do ContactCenter). Não se implementou recuperação operacional (Etapa 07). Operação recusada não deixa intenção pendente (teste: `Pending` nulo).

### 12.4. `department_service_epochs` — as onze respostas (distinção: **verificado** = comportamento já existente confirmado; **alterado** = mudança desta rodada)

1. *Ausência legítima de registro?* **Verificado:** contexto atendido desde sempre, ou criado depois sob abrangência dinâmica (sem conversa anterior).
2. *Ausência que deveria existir?* **Verificado (limite):** não detectável sem preenchimento indiscriminado; protegida por retenção `Configuração`, FK `Restrict`, ausência de cascata e de expurgo; remoção manual no banco é fora do alcance (registrado; sem política de retenção inventada).
3. *Falha de leitura?* **Verificado:** propaga; consumidores bloqueiam ou interrompem; nunca "desde sempre" (teste unitário novo).
4. *Alteração e corte atômicos?* **Verificado:** uma só gravação sob a trava exclusiva; rollback desfaz tudo.
5. *Retenção, desativação, reativação?* **Verificado:** Configuração (sem expiração; nenhuma tarefa de expurgo toca `tenancy`); inativar não apaga linhas (só a mudança de abrangência as recalcula); reativação aplica `ReactivatedAt` por cima, sem reduzir o corte.
6. *Contextos criados depois?* **Verificado:** sem linha e sem corte espúrio; ao serem reatendidos após perda, ganham linha.
7. *Retirada e restauração rápidas?* **Verificado:** o corte restaurado é posterior; a operação antiga (criada antes) é recusada mesmo sem o Worker ter visto o bloqueio (teste `AbrangenciaEOperacoesDoSetorTests`).
8. *Contextos não afetados?* **Verificado:** linhas idênticas e operando (teste de invariantes).
9. *Todos os consumidores respeitam?* **Verificado** (lista no ADR 0044 §16.3 item 6); sem divergência.
10. *Semântica de unidade omitida?* **Verificado:** nível organizacional, nunca amplia; sessão persistida com setor sempre tem unidade (constraint).
11. *Riscos que permanecem?* Relógio da aplicação (instâncias sincronizadas; janela de milissegundos entre captura do corte e commit, sem efeito dentro do bloqueio); varredura sob trava exclusiva (volume por tenant); remoção manual de linha; escala de milhares de unidades **não comprovada**.

**Alterações desta rodada no mecanismo: nenhuma de comportamento** (somente testes novos e documentação).

### 12.5. Embedded `MappedOnly`

`OperacoesDeIdentidadeMapeadaEmbeddedApiTests` (3): ver ADR 0044 §16.4. Não aplicáveis, justificados: prioridade na sessão embutida (rota inexistente na política); CustomerOnly (sem rota de escrita; já coberto); alteração de vínculo de cliente (não existe).

### 12.6. Demonstrabilidade (para a homologação)

Prioridade e vínculo manual **não têm tela no frontend** (o painel só **exibe** a prioridade): demonstráveis **pela API** e **por testes automatizados**; a mensagem 409 de recusa é demonstrável pela API; a apresentação na interface **não existe** (não se criou funcionalidade nova). Resposta, assumir/liberar/devolver/transferir/encerrar continuam demonstráveis pela interface, como no G8.

### 12.7. Resultados (execuções reais, 01/12/2026, sobre a versão final do código)

- Build: 0 erros, 0 avisos. Unitários e arquitetura (18 projetos): **3.854 aprovados, 0 falhas**.
- Integração completa (PostgreSQL real): **2.408 testes, 2.393 aprovados, 15 ignorados (BL-44), 0 falhas, 37 min 14 s**.
- Frontend: **616 aprovados**; build de produção concluído.
- Mutações temporárias M18–M21 (backup e restauração por hash): vínculo sem recusa → 4 falhas; prioridade sem recusa → 6; prioridade sem trava compartilhada → 3; desvinculação sem recusa → 2. Recompilação final 0/0.
- BL-25 e BL-43 permanecem abertos; nenhuma intermitência ocorreu nesta execução, o que não os encerra.
- Evidências (fora do Git): `C:\Projetos\ferramentas\backups\ia.bimeta\pre-r5-20261201\`.

## 13. Sexta rodada (01/12/2026): correção consolidada da quinta auditoria (REPROVADA: 0 P0, 4 P1, 2 P2, 2 P3)

Detalhes técnicos, causas, matriz R5-01 a R5-08, ordem das travas, limites e a revisão interna estão no **ADR 0044 §17**. Resumo: nova trava de localização por sessão (R5-01, R5-05), corte do destino na transferência (R5-02), **marca de admissão durável** da mensagem recebida com o contexto bloqueado (R5-03), adiamento/cancelamento das instâncias recusadas e exclusão de tenants suspensos das listas do Worker (R5-04), `ContactCenter` na guarda do banco compartilhado (R5-06), manifesto SHA-256 integral (R5-07) e 409 `StructureNotOperational` padronizado (R5-08). Abordagem simplificada autorizada pelo proprietário **somente para esta rodada**.

### 13.1. Migration (aditiva)
`20261201190000_MessageReceivedWhileStructureBlocked` (Conversations): coluna `messages.received_while_structure_blocked boolean NOT NULL DEFAULT false`. Não altera nem remove dado; o `Down` remove só a coluna. Backup do banco de desenvolvimento antes de aplicar: `C:\Projetos\ferramentas\backups\ia.bimeta\pre-r6-migration-20261201-180434\` (SHA-256 985F9F42A55A8E8BFDAF25C253165CF83AF2098D64F80EE2C0D0E6161396B376). Aplicada no 5433 com `migrate`.

### 13.2. Testes novos
`AdmissaoEDestinoDaTransferenciaTests` (5: R5-02 e R5-03), 5 em `PrioridadeEVinculoEmEstruturaInativaApiTests` (R5-01, R5-05, R5-08), 1 em `FluxoPontaAPontaTests` (R5-04, 5 bloqueados + 1 legítimo), 2 unitários da guarda do banco (R5-06). O teste antigo de suspensão entre reivindicação e execução foi ajustado: o próximo olhar agora é **adiado** (antes ficava "devido desde antes"); a obsolescência continua decidida pela criação da instância. Mutações **M22 a M29** (uma por garantia nova) com backup e restauração por hash: ver `mutacoes-r6.log` na pasta de evidências.

### 13.3. Resultados (execuções reais, sobre a versão final do código)
- **Versão final congelada:** manifesto SHA-256 integral de 1527 arquivos (código, testes, frontend, configurações e migrations, rastreados e não rastreados; exclui `docs/`, `bin/`, `obj/`, `node_modules/`, `dist/`), vinculado ao HEAD `b44796caf61fb390f0c0625e1a9130fda2186aad`. Hash do manifesto: `F5E76CDC023B800A76A94219A863F9F768BCBF58176BC4E07911205AB8C4207D`, **idêntico antes e depois das suítes** (`manifesto-pre-suites.txt` e `manifesto-pos-suites.txt`). Evidências fora do Git em `C:Projetoserramentasackupsia.bimetapre-r6-20261201`.
- **Build** da solução: 0 aviso, 0 erro. **Unitários e arquitetura** (18 projetos): **3856 aprovados, 0 falhas** (arquitetura 92). **Frontend:** 616 testes (42 arquivos) aprovados e build concluído.
- **Integração completa** (PostgreSQL real, `iabimeta_test`): execução final **2404 aprovados, 0 falhas, 15 ignorados** (BL-44, Ollama/pgvector; preservados). Histórico honesto das execuções desta rodada: a 1.ª sobre a versão anterior à correção do pool teve **1 falha real** (esgotamento do pool, ADR 0044 §17.5, corrigida); a 2.ª (versão final) teve **1 falha** em `SharedDatabaseGuardComPostgresRealTests.Mesmo_endpoint_e_aceito_...` (sonda sem pool, limite de 5 s por conexão; 14 s sob carga; passou 3/3 isolada; **causa não demonstrada**, registrada em BL-43, não relaxada); a **3.ª, sobre o mesmo código (manifesto idêntico), foi limpa**. Logs: `integracao-completa-execucao2.log` e `integracao-completa.log`.
- **Mutações M22 a M29** (código real alterado, recompilado, teste direcionado executado e arquivo restaurado por hash; `mutacoes-r6.log`): todas **detectadas** (M22, M23, M24, M25, M27, M28, M29: 1 falha em cada; M26: a mutação original não compilou, foi refeita como M26b e novamente como M26c sobre a versão final: 2 falhas). Todas restauradas (`restaurado=True`); recompilação final 0 aviso/0 erro.
- **Git:** HEAD inalterado; 214 entradas em `git status --porcelain` (130 modificados, 84 novos), 0 em stage; nada commitado.
- **Migration:** `20261201190000_MessageReceivedWhileStructureBlocked` aplicada no banco de desenvolvimento (5433) após backup SHA-256 `985F9F42A55A8E8BFDAF25C253165CF83AF2098D64F80EE2C0D0E6161396B376`.

## 14. Sétima rodada (02/12/2026): correção direcionada do R6-01 (BL-50)
A 6.ª auditoria independente (Codex) confirmou sete dos oito achados da 5.ª como resolvidos e apontou **um P1**, R6-01 (BL-50): mensagem aceita pelo Receiver durante o bloqueio, mantida na Inbox durável e registrada só depois da restauração, sem a marca de admissão. O proprietário determinou agilizar o encerramento. Causa, solução e o tratamento do intervalo anterior ao commit: ADR 0044 §18.

### 14.1. Arquivos alterados (código e testes)
`InboundEventWriter` (`MessagingStores.cs`, Channels.Infrastructure: trava estrutural compartilhada por tentativa, carimbo sob a trava, marca no payload); `ChannelEvents.cs` (campo opcional `ReceivedDuringStructureChange`); `ChannelEventHandlers.cs` (repasse de `envelope.OccurredAt` e da marca); `IngestionContracts.cs` (`ReceivedAt`, `ReceivedWhileStructureChanging`, opcionais no fim); `InboundMessageService.cs` (decisão da admissão); `SharedDatabaseGuard.cs` (Channels na guarda). Testes: novo `AdmissaoDoReceiverTests` (6); `SharedDatabaseGuardTests`, `DelegatedContractsShapeTests` e `AssociationAndLimitsTests` atualizados para a nova forma (os contratos continuam aditivos, só parâmetros opcionais no fim). Sem migration nova (usa a coluna `received_while_structure_blocked` da rodada anterior).

### 14.2. Testes direcionados (PostgreSQL real, Api, Worker e Receiver reais)
Os sete cenários exigidos: bloqueio com a mensagem mantida no Inbox e processada só depois da reativação; mensagem com a restauração ainda sem commit (marca no evento); retirada e restauração rápidas sem observação do Worker; mensagem legítima depois da restauração; contexto não afetado seguindo; repetição idempotente (uma linha, uma mensagem, o primeiro carimbo prevalece); nada de turno, chamada externa ou envio automático indevido. Mais: evento antigo do Inbox sem o campo novo continua protegido pelo `occurred_at`. Mutações M30 (handler sem o instante original), M31 (Receiver sem a marca de alteração em curso) e M32 (Conversations ignorando o instante original): todas detectadas, e o comportamento anterior é reproduzido (M30 e M32 reprovam 4 dos 6 testes; M31, o do intervalo sem commit).

### 14.3. Resultados (execuções reais, sobre a versão final do código)
- **Versão final congelada:** manifesto SHA-256 integral de **1526 arquivos de código** (código, testes, frontend, configurações e migrations, rastreados e não rastreados; exclui `docs/`, `bin/`, `obj/`, `node_modules/`, `dist/` e os dois documentos da raiz, `ARCHITECTURE.md` e `CLAUDE.md`, que receberam notas de documentação DURANTE a execução das suítes; o manifesto completo de 1528 arquivos difere só nesses dois), vinculado ao HEAD `b44796caf61fb390f0c0625e1a9130fda2186aad`. Hash do manifesto de código: `5296F936F76517815A18B3F275595603DE5D71C68AD3A5E140862BB094DEAEE7`, **idêntico antes e depois das suítes** (`manifesto-codigo-pre.txt` e `manifesto-codigo-pos.txt`). Evidências fora do Git em `C:\Projetos\ferramentas\backups\ia.bimeta\pre-r7-20261202\`.
- **Build** da solução e do projeto de integração: 0 aviso, 0 erro. **Unitários e arquitetura** (18 projetos): **3856 aprovados, 0 falhas** (arquitetura 92). **Frontend:** 616 testes (42 arquivos) aprovados e build concluído.
- **Integração completa** (PostgreSQL real, `iabimeta_test`), **uma única rodada final**: **2410 aprovados, 0 falhas, 15 ignorados** (BL-44, Ollama/pgvector; preservados), 44 min 54 s. São 6 testes a mais que na rodada anterior (2404): `AdmissaoDoReceiverTests`.
- **Durante a implementação** (antes da rodada final, não substituem esta): os 6 testes novos passaram 6/6 depois de corrigir duas falhas do PRÓPRIO teste (uma asserção de formato do JSON do Postgres e identificadores de mensagem repetidos entre execuções no banco compartilhado); regressão direcionada de 117 testes (Fluxo WhatsApp, mídia, guarda do banco com Postgres real, admissão e destino da transferência, persistência de Conversations, prioridade e vínculo, confiabilidade do envio, fluxo ponta a ponta) aprovada; 2 testes unitários de forma de contrato (`DelegatedContractsShapeTests`, `AssociationAndLimitsTests`) reprovaram por fixarem o parâmetro `Attachment` como último e foram atualizados para a nova forma, mantendo a regra (só parâmetros opcionais no fim).
- **Mutações** (M30 a M32, sobre os 6 testes novos; `mutacoes-r7.log`): todas **detectadas** e restauradas por hash (`restaurado=True`); recompilação final 0 aviso/0 erro. M30 (handler sem o instante original) e M32 (Conversations ignorando o instante original) reprovam 4 dos 6 testes e reproduzem o comportamento anterior; M31 (Receiver sem a marca de alteração em curso) reprova o teste do intervalo sem commit. As mutações das rodadas anteriores não foram repetidas.
- **Git:** HEAD inalterado (`b44796c`); 220 entradas em `git status --porcelain` (135 modificados, 85 novos), 0 em stage; nada commitado.
- **Migration:** nenhuma nova nesta rodada.

## 15. Oitava rodada (02/12/2026): correção direcionada do R7-01 (regressão P1) e R7-02
A 7.ª auditoria independente (Codex) confirmou a correção do R6-01 para novas mensagens de contextos afetados e apontou uma regressão P1 (R7-01: a falha da trava por tenant marcava mensagens de contextos não afetados) e uma ressalva P2 (R7-02: eventos antigos). Causa, solução, revisão interna, riscos e a verificação do R7-02: ADR 0044 §19.

### 15.1. Arquivos alterados (código e testes)
Novo `StructureScopeLock.cs` (SharedKernel); `StructureAdminService.cs`, `IStructureStore.cs` e `StructureStore.cs` (Tenancy: `LockRestorationScopeAsync`, tomada só na restauração efetiva e na abrangência, antes do relógio); `MessagingStores.cs` (`InboundEventWriter`: tentativas por contexto sem esperar, carimbo único, prova `Contention`); `ChannelEvents.cs`, `ChannelsMessagingPorts.cs`, `ChannelWebhookService.cs` e `ChannelEventHandlers.cs` (contexto da rota e prova no evento); `IngestionContracts.cs` (`Contention` substitui o bit `ReceivedWhileStructureChanging` da rodada anterior, ainda não liberado); `InboundMessageService.cs` (decisão por contexto). Testes: novo `ContencaoPorEntidadeNoReceiverTests` (6); `AdmissaoDoReceiverTests`, `DelegatedContractsShapeTests`, `AssociationAndLimitsTests` e `StructureOperationGateTests` ajustados. Sem migration nova.

### 15.2. Testes determinísticos (PostgreSQL real)
Os sete cenários exigidos: (1) organização A em restauração sem commit, mensagem de B ativa e não afetada gera automação; (2) unidade em alteração sem afetar outra unidade da mesma organização; (3) contexto efetivamente bloqueado com a restauração sem commit: mensagem preservada sem automação; (4) retirada e restauração rápidas de abrangência (teste do R6-01, preservado); (5) mensagem legítima depois da restauração; (6) repetição idempotente (R6-01, preservado); (7) rollback. A prova de que o código real do Tenancy toma as chaves certas, e só na restauração efetiva, está nos dois testes de "reativação real". Mutações M33 (marca por tenant no Receiver), M34 (Tenancy sem as travas por entidade), M35 (Receiver ignora as travas por entidade) e M36 (Conversations usa o bit do tenant): todas detectadas.

### 15.3. Resultados (execuções reais, sobre a versão final do código)
- **Versão final congelada:** manifesto SHA-256 integral de **1530 arquivos** (código, testes, frontend, configurações, migrations e os documentos da raiz `ARCHITECTURE.md` e `CLAUDE.md`, rastreados e não rastreados; exclui `docs/`, `bin/`, `obj/`, `node_modules/`, `dist/`), vinculado ao HEAD `b44796caf61fb390f0c0625e1a9130fda2186aad`. Hash: `CA280160154EA71D39DCF242272F473090A82E785783F7235D11AF400EC98DE5`, **idêntico antes e depois das suítes** (`manifesto-pre-suites.txt` e `manifesto-pos-suites.txt`; desta vez a documentação da raiz foi concluída ANTES do manifesto). Evidências fora do Git em `C:Projetoserramentasackupsia.bimetapre-r8-20261202` (e as mutações em `pre-r7-20261202mutacoes-r8.log`).
- **Build** da solução e do projeto de integração: 0 aviso, 0 erro. **Unitários e arquitetura** (18 projetos): **3856 aprovados, 0 falhas** (arquitetura 92). **Frontend:** 616 testes (42 arquivos) aprovados e build concluído.
- **Integração completa** (PostgreSQL real, `iabimeta_test`), **uma única rodada final, limpa**: **2416 aprovados, 0 falhas, 15 ignorados** (BL-44, Ollama/pgvector; preservados), 47 min 56 s. São 6 testes a mais que na rodada anterior (2410): `ContencaoPorEntidadeNoReceiverTests`. Nenhuma intermitência (BL-25, BL-43) ocorreu nesta rodada.
- **Durante a implementação** (antes da rodada final, não substituem esta): os 12 testes do R6-01 e do R7-01 passaram na 1.ª execução depois de compilar; regressão direcionada de 106 testes de integração (fluxo WhatsApp, mídia, guarda do banco, admissão e destino da transferência, prioridade e vínculo, correções de estrutura, janela da desativação na transferência, fluxo ponta a ponta) e dos unitários de Channels, Conversations, Tenancy, Messaging, SharedKernel e arquitetura, aprovados.
- **Mutações** (M33 a M36, sobre os 12 testes; apenas as desta rodada): todas **detectadas** e restauradas por hash (`restaurado=True`); recompilação final 0 aviso/0 erro. M33 (marca por tenant no Receiver) e M36 (Conversations usando o bit do tenant) reproduzem a regressão R7-01 e reprovam 4 testes; M34 (Tenancy sem as travas por entidade) reprova os 2 testes de código real; M35 (Receiver ignorando as travas por entidade) reprova 6. As mutações anteriores não foram repetidas.
- **Revisão interna:** um subagente de leitura revisou o desenho antes da implementação (ADR 0044 §19.3); os achados foram incorporados.
- **R7-02:** verificação somente leitura no banco de desenvolvimento: 39 eventos de mensagem, todos concluídos, nenhum pendente, nenhum com o campo novo; nada alterado.
- **Git:** HEAD inalterado (`b44796c`); 224 entradas em `git status --porcelain` (137 modificados, 87 novos), 0 em stage; nada commitado.
- **Migration:** nenhuma nova nesta rodada.

## 16. Nona rodada (02/12/2026): resolução da causa fundamental do R8-01
A 8.ª auditoria independente (Codex) permaneceu REPROVADA com um P1 (R8-01: sessão transferida e abrangência). Causa, solução, revisão interna e riscos: ADR 0044 §20. **Ordem de validação desta rodada (determinada pelo proprietário):** build, testes direcionados, regressão dos módulos afetados e revisão interna; **a suíte completa de integração NÃO foi executada** e só será após parecer favorável e autorização.

### 16.1. Arquivos alterados (código, nesta rodada)
Migration `20261202120000_RestorationTransactionIds` (colunas de transação e gatilhos); `StructureOperationGate.cs`, `IStructureStore.cs` e `StructureStore.cs` (julgamento da evidência; épocas por diferença); `StructureOperationGate.cs` do SharedKernel (`ReceiptEvidence`, `ReceivedBeforeRestoration`); `MessagingStores.cs`, `ChannelEvents.cs`, `ChannelsMessagingPorts.cs`, `ChannelWebhookService.cs` e `ChannelEventHandlers.cs` (snapshot no Receiver); `IngestionContracts.cs`, `InboundMessageService.cs`, `IConversationStore.cs` e `ConversationStore.cs` (decisão pela localização efetiva e pela origem das transferências). Removidos: `StructureScopeLock`, as travas por entidade do Tenancy e os bits de contenção. Testes: novos `EvidenciaDeRecepcaoNoGateTests` (3) e `AdmissaoPorEvidenciaDeRecepcaoTests` (5); `AdmissaoDoReceiverTests` (R6-01), `AdmissaoEDestinoDaTransferenciaTests` (R5-02/R5-03) preservados; dublês e testes de forma de contrato ajustados.

### 16.2. Testes direcionados (PostgreSQL real; Api, Worker e Receiver reais nos de ponta a ponta)
Os oito cenários: (1) sessão transferida recebendo mensagem durante restauração não relacionada; (2) alteração real de abrangência mantendo atendido o contexto contínuo (gate); (3) contexto bloqueado recebendo mensagem durante restauração **real** sem commit (código real do Tenancy, escrita da auditoria bloqueada até a liberação); (4) mensagem mantida na Inbox até depois da restauração; (5) retirada e restauração rápidas (R6-01 e R5-03, preservados); (6) rollback com contexto ativo e bloqueado; (7) mensagem legítima depois da restauração; (8) idempotência e ausência de efeitos automáticos (turno, chamada externa e envio). Mutações M37 (julgar no contexto errado), M38 (recriar todas as épocas), M39 (ignorar a origem da transferência) e M40 (ignorar o snapshot): todas detectadas; M37 e M38 reproduzem os dois comportamentos incorretos apontados.

### 16.3. Resultados (execuções reais, sobre a versão final do código; sem a suíte completa)
- **Versão testada:** manifesto SHA-256 integral de **1531 arquivos** (código, testes, frontend, configurações, migrations e os documentos da raiz `ARCHITECTURE.md` e `CLAUDE.md`, rastreados e não rastreados; exclui `docs/`, `bin/`, `obj/`, `node_modules/`, `dist/`), vinculado ao HEAD `b44796caf61fb390f0c0625e1a9130fda2186aad`. Hash: `25DBF44387F6F2D93CA05FADA26374E3F9C735A21000A7951BD08D4995F6420A` (`manifesto-versao-testada.txt`). Evidências fora do Git em `C:\Projetos\ferramentas\backups\ia.bimeta\pre-r9-20261202\`.
- **Build** da solução e do projeto de integração: 0 aviso, 0 erro.
- **Testes direcionados novos** (PostgreSQL real): `EvidenciaDeRecepcaoNoGateTests` (3) e `AdmissaoPorEvidenciaDeRecepcaoTests` (5): **8 aprovados, 0 falhas**. Falhas encontradas e corrigidas durante o desenvolvimento (antes desta versão): expressão regular do snapshot corrompida pelo shell na geração do código (o julgamento caía sempre no instante; achada por um teste direto do gate) e preparação de cenário dos testes.
- **Regressão dos módulos diretamente afetados:** unitários e arquitetura de Channels (162), Conversations (532), Tenancy (161), Messaging (44), SharedKernel (112), arquitetura (92), ContactCenter (168), Agents (908) e Workflows (60): **2239 aprovados, 0 falhas**. Integração direcionada (Receiver R6-01, admissão e destino da transferência R5-02/R5-03, evidência de recepção, fluxo WhatsApp, mídia, guarda do banco, prioridade e vínculo, correções e ratificações da estrutura, setor compartilhado, janela da desativação, cortes de abrangência, persistência do Conversations, confiabilidade do envio, fluxo ponta a ponta, admissão e confirmação por estrutura, saída com estrutura inativa): **174 aprovados, 0 falhas**.
- **Mutações** (M37 a M40; `mutacoes-r9.log`): todas **detectadas** e restauradas por hash (`restaurado=True`); recompilação final sem incremental, 0 aviso/0 erro. **M37** (julgar no contexto errado) reproduz o 1.º comportamento incorreto da 8.ª auditoria; **M38** (recriar todas as épocas de abrangência) reproduz o 2.º; **M39** (ignorar a origem da transferência) e **M40** (ignorar o snapshot) cobrem o resto do mecanismo. As mutações das rodadas anteriores não foram repetidas.
- **NÃO executados (ordem do proprietário):** a suíte completa de integração e, por não haver mudança no frontend, o frontend. Serão executados após parecer favorável e autorização.
- **Revisão interna:** um subagente de leitura revisou o desenho antes da implementação (ADR 0044 §20.5); os achados foram incorporados.
- **Git:** HEAD inalterado (`b44796c`); 225 entradas em `git status --porcelain` (137 modificados, 88 novos), 0 em stage; nada commitado.
- **Migration (aditiva):** `20261202120000_RestorationTransactionIds` (colunas `bigint NULL` e gatilhos), aplicada ao banco de desenvolvimento (5433) após backup SHA-256 `84A7A63B89010B529B919247FF8A0EBF0F636956A0B0F526692179565949D4F1` (`pre-r9-migration-20261202\iabimeta_dev.dump`). O `Down` remove só o que o `Up` criou. Api (`/health` = 200) e Worker religados sem erros.

## 17. Validação final (02/12/2026): suítes completas após o parecer favorável com ressalvas da 9.ª auditoria

Sem alteração de código, testes, migrations ou configurações. Logs completos em `C:\Projetos\ferramentas\backups\ia.bimeta\validacao-final-20261202\`.

### 17.1. Correspondência com a versão auditada
- **Antes e depois das suítes:** manifesto de **código** (1529 arquivos: tudo o que o manifesto auditado de 1531 cobre, exceto `ARCHITECTURE.md` e `CLAUDE.md` da raiz) com o MESMO hash `4BBBADE9B5DCBD34B98FC50C1F3E01E81F8316ABF95AFA11EF17E5C686E727A9` antes e depois: **código, testes, migrations e configurações idênticos ao auditado**. O manifesto completo auditado (1531 arquivos, `25DBF44387F6F2D93CA05FADA26374E3F9C735A21000A7951BD08D4995F6420A`) foi reproduzido antes de qualquer edição; depois das edições documentais autorizadas só diferem `ARCHITECTURE.md` e `CLAUDE.md` (notas), hash completo `428CD744E640CC61881F11B974C8CF2384652901B5BB58BAA8504CC861FEECA4`. Os arquivos de `docs/` não fazem parte do manifesto: alterados BOUNDARIES (§12.2, REC-7, v0.4.13), ADR 0044 (§21), ADR 0025 (adendo), BACKUP-E-RESTAURACAO, HISTÓRICO, BACKLOG, ROADMAP, STATUS, ETAPA-06 e HOMOLOGAÇÃO FUNCIONAL.
- **Git:** HEAD `b44796c` inalterado; 228 entradas (140 modificadas, 88 novas; as 3 a mais são os documentos acima), 0 em stage; nada commitado.

### 17.2. Resultados
| Suíte | Resultado |
|---|---|
| Build do backend (`--no-incremental`) | 0 aviso, 0 erro |
| Unitários e arquitetura (18 projetos) | **3856 aprovados, 0 falhas** (arquitetura 92) |
| **Integração completa** (PostgreSQL real), **antes da correção de teste** | 2433 testes: 2416 aprovados, **2 falhas**, 15 ignorados (execução 1: 19:21–20:01; reexecução: 20:04–20:49, mesmas 2 falhas) |
| **Integração completa, depois da correção de teste (§17.4)** | **2433 testes: 2418 aprovados, 0 falhas, 15 ignorados** (21:18–21:56, 38 min 39 s) |
| Frontend (vitest) | **616 aprovados** (42 arquivos), 0 falhas |
| Build do frontend (`tsc --noEmit && vite build`) | exit 0 |

Os 15 ignorados são testes que exigem serviços opcionais (pgvector e Ollama), ignorados por desenho. A tabela acima mostra a situação **antes** da correção de teste; o resultado final está no §17.4.

### 17.3. As 2 falhas e o diagnóstico (NENHUMA correção foi aplicada)
Falharam, de forma **reprodutível na suíte completa** e **aprovando isoladamente** (a classe inteira: 8/8, três execuções), dois testes **novos da 9.ª rodada**, ambos de `AdmissaoPorEvidenciaDeRecepcaoTests`:
- `Sessao_transferida_recebendo_mensagem_com_uma_restauracao_nao_relacionada_em_curso_continua_elegivel_…`
- `Alteracao_real_de_abrangencia_nao_suprime_a_mensagem_do_contexto_que_continuou_atendido_…`

Erro (nos dois): `O ensaio não concluiu em 30 s: deveriam sair 2 resposta(s) pelo WhatsApp` (a 2.ª mensagem não gera resposta).

**Evidências, lidas no banco de teste (somente leitura):**
1. Nas execuções que falharam, a mensagem foi **registrada e NÃO marcada** (`received_while_structure_blocked = false`): a decisão de elegibilidade do R8-01 acertou (a mensagem é elegível). O que falta é o **turno de IA** da 2.ª mensagem: a sessão tem um único turno (o da 1.ª mensagem).
2. A transferência da sessão (`conversations.session_transfers`) ficou datada **no futuro** nas execuções que falharam (por exemplo 21:56:58 para uma mensagem real de 20:27:37; 21:14 para 19:42), e **antes** da mensagem nas que passaram (20:02:31 para 20:02:47).
3. Causa provável: os dois testes transferem a sessão por `ComoSistemaAsync`, escopo que usa o **relógio simulado compartilhado** do fixture (`RelogioDaMensageria`, singleton que outros testes AVANÇAM e que os testes que dependem do tempo reiniciam com `Sincronizar()`, como `HistoryBoundaryTests` e `BoundaryProvenanceTests`). Meus testes não chamam `Sincronizar()`: na suíte completa herdam um relógio adiantado (~1h30) e a transferência carimba um instante futuro em relação às mensagens reais do Receiver. Os outros 3 testes da classe não transferem sessão para depois esperar resposta e por isso não são afetados.
4. **Limite do diagnóstico:** não identifiquei a linha exata do produto que deixa de agendar o turno diante do carimbo futuro (o log do host não foi preservado) e não reproduzi o defeito de forma controlada (isso exigiria alterar o teste). Em produção só existe o relógio real, de modo que a combinação (transferência futura, mensagem real anterior) não ocorre; **não há indício de regressão do R8-01** (a decisão de elegibilidade está correta nas execuções que falharam).

**Correção proposta no diagnóstico original:** `banco.RelogioDaMensageria.Sincronizar()` no início de `MontarAsync`. **Refinada na reprodução controlada do §17.4** (o relógio compartilhado em questão é o `RelogioDosAgentes`, não o `RelogioDaMensageria`). Não relaxa asserção nem prazo. Depois: reexecutar a classe e a suíte completa e gerar novo manifesto (o manifesto de código mudará só nesse arquivo de teste).

### 17.4. Correção da preparação dos testes (autorizada pelo proprietário em 02/12/2026), reprodução controlada e resultado final
Autorização restrita à preparação dos testes de `AdmissaoPorEvidenciaDeRecepcaoTests`. Código do produto, migrations e configurações **não** foram tocados.

**Reprodução controlada** (linha temporária no início de `MontarAsync`, removida depois; logs `repro-*.log`):
1. `RelogioDaMensageria.Avancar(90 min)`: a classe **passou** (5/5) e a transferência ficou com a hora real. **O relógio nomeado no diagnóstico original NÃO é o do escopo de sistema do ensaio**: `ComoSistemaAsync` usa `NovoEscopoComAgentes`, que usa o `RelogioDosAgentes` (descoberto ao ler `EnsaioDeIa.ComoSistemaAsync` e `PostgresFixture`). A hipótese (relógio simulado compartilhado adiantado) estava certa; o relógio indicado estava errado.
2. `RelogioDosAgentes.Avancar(90 min)`: **reproduziu exatamente** as duas falhas (as mesmas duas, a mesma mensagem `deveriam sair 2 resposta(s) pelo WhatsApp`), com os outros 3 testes da classe aprovados.
3. `RelogioDosAgentes.Avancar(90 min)` seguido de `Sincronizar()`: a classe **passou** (5/5): os testes corrigidos passam mesmo quando o fixture herda um relógio adiantado.

**Correção aplicada** (única mudança em testes, 2 linhas; asserções, cenários e prazos intactos; diff completo em `diff-correcao-teste.txt`):
```diff
     private async Task<Cena> MontarAsync(string prefixo)
     {
+        // O escopo de sistema do ensaio (ComoSistemaAsync) usa o relógio simulado COMPARTILHADO dos Agents, que outros testes adiantam: sem reiniciá-lo, a transferência da sessão ficaria datada no futuro em relação às mensagens reais do Receiver.
+        banco.RelogioDosAgentes.Sincronizar();
         var e = await EnsaioDeWhatsApp.IniciarAsync(banco, prefixo);
```
**Desvio da instrução literal, a registrar:** a autorização citava `RelogioDaMensageria.Sincronizar()`; apliquei `RelogioDosAgentes.Sincronizar()` porque a reprodução (item 1) provou que o primeiro não tem efeito sobre as falhas. Mesma intenção e mesmo arquivo.

**Resultados:** classe afetada e gate (8 testes): 8/8. **Suíte completa de integração: 2433 testes, 2418 aprovados, 0 falhas, 15 ignorados.**

**Manifestos finais:** manifesto de código (1529 arquivos) final `40581018976F66AC4CE12338B93CFFF53CC76832B934FD0DD639AC93F4FAF8A4`, contra `4BBBADE9B5DCBD34B98FC50C1F3E01E81F8316ABF95AFA11EF17E5C686E727A9` da versão auditada: **a única diferença é `tests/IaBimeta.IntegrationTests/Api/AdmissaoPorEvidenciaDeRecepcaoTests.cs`** (`C810F2E1…` → `5051E754…`); código do produto, migrations e configurações idênticos ao auditado. Manifesto completo (1531, com `ARCHITECTURE.md` e `CLAUDE.md`): `246CC79CBD34E2C60C376BD91F4F566537A3219710E76D1F2D7FAE9576E8326C`. Os unitários, a arquitetura e o frontend não foram repetidos: nenhum arquivo deles nem do produto mudou. Git: HEAD `b44796c`, 228 entradas, 0 em stage, sem commit.

## 18. Correções finais da homologação funcional (04/12/2026)

Implementação das correções da homologação manual e automatizada (relatório: `C:\Projetos\ferramentas\homologacao-etapa06-auto\RELATORIO-HOMOLOGACAO-AUTOMATIZADA-ETAPA-06.md`). **Sem commit; a auditoria independente (Codex) NÃO foi realizada; a Etapa 06 NÃO está encerrada.** Conjunto de alterações desta rodada: `C:\Projetos\ferramentas\homologacao-etapa06-auto\alteracoes-desta-rodada.txt` (7 arquivos novos, 41 alterados) com os manifestos `manifesto-base-pre-correcoes.txt` (= o manifesto completo de 1531 arquivos da validação final, `246CC79C…E8326C`) e `manifesto-final-pos-correcoes.txt` (`6A5A8104…AFBD`).

| Item | Situação | O que mudou |
|---|---|---|
| H06-FUN-01 | **Implementado** | Permissão nova `QueueSupervise` (ADR 0044 §22): o Manager e o Administrador a recebem por padrão; leitura do conteúdo SEM operar, só com `QueueRead` e sem participação em fila da organização (a restrição por fila prevalece; fechado por padrão). Não toca `QueueManage`; nunca entra no Embedded. |
| H06-RN-01 | **Implementado** | CNPJ único por tenant, exceto organização e a PRÓPRIA matriz; validação sob a trava estrutural do tenant (a mesma da última organização ativa), na mesma transação da gravação; só valida quando o CNPJ ou o tipo da unidade mudam (dado legado não bloqueia outras edições). Sem migration. 409 `TaxIdAlreadyRegistered`; o nome da estrutura conflitante só aparece para quem lê a organização dela. |
| H06-UI-09 | **Implementado** (backend e interface) | Confirmação e motivo validados no backend em: desativar usuário, alterar perfil, desvincular organização, permissões (conceder, retirar, restaurar) = confirmação + motivo; revogar sessões = confirmação; remoção de vínculo de unidade/setor = confirmação sempre e motivo SÓ quando é o ÚLTIMO vínculo (decidido sob a trava transacional). Auditoria com o motivo: **migration aditiva** `AuditReason` (coluna `audit.audit_events.reason`, 300 caracteres). **Decisão a auditar:** exceção consciente ao "sem texto livre" da trilha (motivo curto, sanitizado). Registro da confirmação: **atômico** com a operação desde a complementação de 05/12/2026 (§19), pela outbox do Identity. |
| H06-FUN-02 | **Apresentação ajustada** | Setor compartilhado bloqueado pela responsável inativa: "Bloqueado na organização responsável" com explicação; gate não alterado. |
| H06-UI-01 | Implementado | CSS compartilhado: checkbox/radio ao lado do texto, texto clicável. |
| H06-UI-02 | Implementado | Seletor "Organização — Unidade — Setor"; "Minha abrangência" via `restrictedOrganizationIds` em `/auth/me`. |
| H06-UI-03, UI-10 | Implementado | Lista na largura toda sem seleção; detalhe com seções e divisórias. |
| H06-UI-04 | **Concluído nas ocorrências identificadas** (§19) | Nome — perfil no cabeçalho do detalhe do usuário; as demais telas já separam nome e função em colunas ou só mostram o nome. |
| H06-UI-05 | **Concluído nas ocorrências identificadas** (§19) | "Cadastrar usuário" desabilitado com motivo; "Assumir" desabilitado para quem só acompanha (`canClaim`); "Desativar" desabilitado para a única organização ativa; AllTenant já vinha desabilitado com o motivo. |
| H06-UI-06 | **Concluído nas ocorrências identificadas** (§19) | Mapeamentos (conexão, destino hierárquico, bloqueio traduzido) e nomes de organização e unidade nas telas de fluxos, ativações e conexões, onde havia só o identificador abreviado. Canais, filas, agentes e clientes não tinham identificador exposto na homologação. |
| H06-UI-07 | Implementado (estrutura) | Operação em português, responsável por nome, valores e entidades traduzidos, sem UUID. Auditoria de usuários não tem tela. |
| H06-UI-08 | **Concluído nas ocorrências identificadas** (§19) | Notificação da operação anterior limpa ao abrir nova confirmação; o erro de uma ação deixa de persistir ao trocar de conversa ou de área. Sem novo mecanismo. |
| P3-01 (L3) | Analisado, **sem defeito de produto** | Ver §18.2. |

### 18.1. Resultados
Build do backend 0 aviso e 0 erro. Unitários e arquitetura (18 projetos): **3860 aprovados, 0 falhas** (+4 novos). Frontend: **622 aprovados** (43 arquivos), build ok. Integração completa (PostgreSQL real): **2445 testes, 2429 aprovados, 15 ignorados, 1 falha** (teste antigo que codificava "o gerente não lê o conteúdo", ajustado à decisão aprovada); depois do ajuste, as classes afetadas foram reexecutadas: 33/33. **A suíte completa NÃO foi reexecutada inteira depois desse único ajuste.** Novos: 12 de integração (`SupervisaoDeFilasTests` 4, `CorrecoesFinaisDaEtapa06ApiTests` 8: tabela do CNPJ, tipo/inativa/tenant, alfanumérico, 2 concorrências, confirmações, último vínculo, remoção simultânea), 4 unitários, 6 de frontend. Os testes de autorização anteriores continuam provando o que provavam: o auxiliar de teste completa a confirmação e o motivo, e os novos testes o desligam para provar a exigência. Verificação no navegador: `evidencias\verificacao-navegador.txt`.

### 18.2. P3-01 (intermitência do L3) e o log do Worker
- **L3:** a 1.ª execução falhou com os scripts da API em paralelo; sem carga passou 83/83 e a classe passou isolada. Sob carga de CPU controlada (16 laços) todos os testes da classe demoraram 17 a 40 s (contra 7 a 14 s) e o L3 passou com 25 s de um teto de 30 s: a margem some sob carga. Conclusão: sensibilidade do teste à carga da máquina, não regressão do R8-01. Nenhum timeout foi alterado.
- **Log do Worker:** 157 mil comandos SQL do EF em ~8,5 h (~11 MB/h) porque o Worker não tem configuração de log (padrão Information). Questão operacional, não defeito. A variável `Logging__LogLevel__Microsoft__EntityFrameworkCore` que usei antes não surtia efeito (o nível é por categoria com ponto); com `Logging__LogLevel__Microsoft.EntityFrameworkCore=Warning` o ambiente de demonstração foi religado. Sem alteração de arquivo de configuração.

### 18.3. Limites desta rodada
Sem captura de tela gravada em disco (o painel do navegador do app não grava arquivos). Não foi reaplicado o seed nem restaurado backup; a migration foi aplicada ao banco `iabimeta_dev` pela subida da API, depois de `pg_dump` (`backup\iabimeta_dev-pre-migracao-auditoria-*.dump`).

## 19. Complementação final (05/12/2026)

Sem commit; a auditoria independente (Codex) NÃO foi realizada; a Etapa 06 NÃO está encerrada. Só as pendências do relatório anterior; H06-RN-01, H06-FUN-02 e P3-01 (L3) ficaram como estavam, para o Codex confirmar.

### 19.1. H06-FUN-01: revisão da concessão padrão (sem alteração de código)
- `QueueSupervise` está só em **Gerente** e **Administrador da organização/tenant**; não está em Usuário, Atendente, papéis da plataforma nem na sessão embutida. Testes unitários novos fixam isso.
- A concessão ao Administrador é **necessária** pela regra de cobertura (quem administra precisa ter todas as permissões de quem administra: sem ela o administrador deixaria de poder atribuir ou administrar o perfil Gerente) e **não amplia** o poder dele: como tem `QueueManage`, já lia o conteúdo.
- As restrições por fila seguem as decisões aprovadas e já provadas (supervisão só com `QueueRead` + `QueueSupervise` e sem participação em fila da organização; a restrição por fila prevalece; falha ao medir a participação = sem supervisão; leitura não concede operação nem gestão). Nenhuma permissão foi ampliada.

### 19.2. H06-UI-09: atomicidade do registro da confirmação
- **Antes:** a confirmação das operações simples (desativar, perfil, permissões, revogar sessões) era gravada na trilha DEPOIS da operação, num passo separado (a trilha é outro módulo e outro `DbContext`): uma queda entre os dois deixava a operação sem o registro obrigatório.
- **Agora:** o registro é guardado na outbox do Identity (`identity.audit_outbox`, padrão do ADR 0010 decisão C, já usado pelo Embedded) **dentro da mesma transação e sob a mesma trava do tenant** da operação, como último passo do trecho exclusivo: se qualquer regra anterior falha, ou o registro não pode ser guardado, a operação inteira é desfeita; se a transação confirma, o registro existe. A entrega à trilha é depois, pelo Worker (idempotente, com ator, origem e instante originais). A remoção de vínculo usa o mesmo caminho: o evento direto (`structure-link.remove` ou `remove-last`) deixou de carregar texto livre, e o motivo vai no registro `...remove[-last].confirmed`.
- **Migration aditiva** `AuditOutboxReason` (coluna `identity.audit_outbox.reason`, 300 caracteres, nula). Aplicada ao `iabimeta_dev` pela subida da API, depois de `pg_dump` (`backup\iabimeta_dev-pre-migracao-outbox-reason-*.dump`). Rollback: `DROP COLUMN reason` (a coluna só é lida na entrega).
- **Fora de escopo e não alterado:** o evento direto da própria operação (`identity.user.deactivate` etc.) continua gravado depois dela pelo caminho anterior à Etapa 06.

### 19.3. Compatibilidade do motivo com a política de segurança (DECIDIDO em 05/12/2026: alternativa B, ver §20)
A política vigente da trilha (`AuditEntry`, `AuditEvent`) é "sem texto livre": só formatos curtos e sem espaços, para que senha, token ou texto livre não entrem. O motivo de H06-UI-09 é **texto livre** (até 300 caracteres, sem caracteres de controle) e hoje passa por duas tabelas (`identity.audit_outbox` até a entrega, `audit.audit_events` depois). Isso é uma exceção consciente, **não resolvida pela implementação**:
- o texto é digitado por pessoas e pode conter dado pessoal ou segredo colado por engano; a trilha é imutável e não tem expurgo;
- a tela de auditoria de usuários não existe; a trilha com o motivo só é lida por quem tem `AuditRead`.
**Decisão do proprietário, em aberto:** (a) manter o texto livre com a exceção registrada e um aviso na tela ("não informe senhas nem dados pessoais"); (b) trocar o motivo por uma lista fechada de códigos (por exemplo `saiu-da-empresa`, `erro-de-cadastro`, `reorganizacao`, `outro`), compatível com a política, sem texto livre; (c) texto livre só em tabela própria do Identity, fora da trilha imutável, com retenção. Recomendação técnica: (b), por ser o único que preserva a política sem exceção; o custo é perder o detalhe digitado.

### 19.4. H06-UI-04, UI-05, UI-06 e UI-08: o que foi concluído
- **UI-05:** `QueueItemView.CanClaim` (só apresentação: preenchido na leitura de um item; verdadeiro se quem pede é atendente da fila; nulo = desconhecido). "Assumir" desabilitado com o motivo escrito para quem só acompanha. "Desativar" desabilitado, com o motivo, para a única organização ativa, só quando a lista é completa (sem filtro, visão do tenant inteiro); com filtro ou visão parcial nada é inferido e o backend decide. Nada é segurança: o backend recusa de qualquer forma (testado).
- **UI-06:** nomes de organização e unidade (estrutura já carregada) em Fluxos, Ativações de fluxo e Conexões de integração; fora da estrutura carregada (inativa, sem permissão de leitura) volta ao identificador abreviado, sem ampliar acesso para obter o nome.
- **UI-08:** o erro de uma ação deixa de persistir ao trocar de conversa ou de área (falha de conexão mantém o ciclo próprio). Sem teste automatizado dedicado no nível do App.
- **UI-04:** nenhuma ocorrência além do cabeçalho do detalhe foi identificada.
- **Não feito (fora das ocorrências identificadas):** nomes de canal nas ativações de fluxo (continua o identificador abreviado, digitado à mão no formulário); tela de auditoria de usuários.

### 19.5. Testes desta rodada (só os diretamente afetados)
Build do backend e dos testes: 0 aviso e 0 erro; build do frontend ok. Unitários: Identity 346/0 (3 novos), ContactCenter 172/0, arquitetura 92/0. Integração (PostgreSQL real): atomicidade 6/6 (novos), mais as classes afetadas de CorrecoesFinais, RatificacoesDaEtapa06, SupervisaoDeFilas, ContactCenterHandoff e todo o Embedded (que compartilha a outbox): 393 aprovados, 0 falhas. Frontend: 31 arquivos, 458 aprovados (inclui 5 novos de UI-05/UI-06 e 2 de UI-05 da estrutura). **Não** foi reexecutada a suíte completa de integração, nem repetidos o L3 e os testes de carga.

### 19.6. Integridade e evidências
Manifesto (código e testes, fora de `docs/`): `C:\Projetos\ferramentas\homologacao-etapa06-auto\manifesto-final-pos-complementacao.txt` (1542 arquivos, SHA-256 `F562CE80…C523`); base desta rodada = `manifesto-final-pos-correcoes.txt` (`6A5A8104…AFBD`). Diferença: 4 novos, 28 alterados, 0 removidos (`alteracoes-complementacao.txt`). Verificação no navegador: `evidencias\verificacao-navegador-complementacao.txt` (UI-05 "Assumir" e UI-06 nomes; sem captura gravada). Backup do banco antes da migration: `backup\iabimeta_dev-pre-migracao-outbox-reason-20261205-*.dump`. Git: branch `feature/v1-embedded`, HEAD `b44796c`, nada commitado, 0 em stage.

## 20. Decisão empresarial: motivos predefinidos (05/12/2026)

O responsável aprovou a **alternativa B** do §19.3: o motivo das confirmações sensíveis de usuário é um **código predefinido**, pertinente à operação, **sem texto livre**. Sem commit; a auditoria independente (Codex) NÃO foi realizada; a Etapa 06 NÃO está encerrada.

- **Listas fixas no código** (`SensitiveOperation`, sem módulo administrativo; o backend recusa qualquer código fora da lista da operação, em minúsculas e sem espaços, com 400): desativar usuário (`saiu-da-empresa`, `afastamento`, `solicitacao-do-usuario`, `erro-de-cadastro`, `outro`); alterar perfil (`mudanca-de-funcao`, `reorganizacao`, `correcao-de-cadastro`, `outro`); retirar o vínculo com a organização (`saiu-da-organizacao`, `reorganizacao`, `correcao-de-cadastro`, `outro`); permissões (`necessidade-operacional`, `reducao-de-acesso`, `correcao-de-cadastro`, `outro`); revogar sessões, motivo opcional (`suspeita-de-vazamento`, `aparelho-perdido`, `troca-de-acesso`, `outro`); remoção do último vínculo de estrutura (`reorganizacao`, `mudanca-de-funcao`, `correcao-de-cadastro`, `outro`).
- **Obrigatoriedade inalterada** (matriz de H06-UI-09): o código é obrigatório onde o motivo já era; onde era opcional (sessões) e na remoção de vínculo que não amplia o acesso, se informado precisa ser válido.
- **Interface:** o campo de texto virou uma lista de escolha com descrições em português (`frontend/src/motivos.ts`); o que sai é o código.
- **Auditoria:** registra o código no campo `reason` (mesma coluna; sem migration nova). A atomicidade pela outbox do Identity (§19.2) não mudou. A validação defensiva de formato da trilha continua.
- **Histórico preservado:** registros anteriores a esta decisão (desenvolvimento e testes) podem trazer texto livre e não foram alterados nem excluídos. A exceção ao "sem texto livre" deixa de existir para as novas confirmações.
- **Fora do escopo, não alterado:** os mecanismos de justificativa de outras funcionalidades (por exemplo, o motivo de ativar e desativar estruturas, de 1 a 400 caracteres, e os motivos de transferência).
- **Testes desta decisão:** Identity 371/0 (25 novos, em `MotivosPredefinidosTests`: listas, códigos aceitos, texto livre e código de outra operação recusados, obrigatoriedade); integração com PostgreSQL real das classes afetadas 61/0 (inclui o teste novo de códigos por API e a atomicidade, 6/6); arquitetura 92/0; frontend 5 arquivos, 73/0 (inclui 4 novos) e build ok. Não foi reexecutada a suíte completa.

## 21. Correção pontual da 10.ª auditoria (05/12/2026)

**P1 corrigido.** Em `StructureAdminService.CreateOrganizationExclusiveAsync` e `UpdateOrganizationExclusiveAsync`, o país passa por `StructureRules.RequireCountry` (trim + maiúsculas + ISO de duas letras) **antes** da verificação de unicidade do CNPJ; o mesmo valor normalizado é usado na validação e na gravação. Antes, `" BR "` impedia a normalização do CNPJ formatado e a duplicidade escapava. A trava transacional do tenant foi preservada. Inspeção pontual dos demais caminhos: unidades usam `organizacao.Country`, já gravado normalizado; não há divergência.

Testes de regressão (`PaisNormalizadoNaUnicidadeDoCnpjTests`, API e PostgreSQL reais): criação e edição com `" BR "` e CNPJ formatado igual ao de outra organização retornam 409 `TaxIdAlreadyRegistered` sem alterar dados; país `" br "` legítimo é aceito e gravado como `BR`; país inválido continua 400.

**Backlog (registrado, não implementado):**
- P2: revalidar a autorização depois de adquirir a trava na revogação de sessões.
- P3-01: intermitência do L3.
- Ressalvas não impeditivas reconhecidas pelo Codex.

## 22. Validação definitiva, homologação e preparação do encerramento (05/12/2026)

**Situação:** a Etapa 06 está **tecnicamente validada e homologada pelo responsável** (aprovação expressa de 05/12/2026, com o encaminhamento das ressalvas não impeditivas ao backlog). Aguarda **exclusivamente** a autorização e a realização do **commit definitivo** para o encerramento formal. **Não há commit.** A Etapa 07 **não foi iniciada**.

### 22.1. Resultado
- **11 auditorias independentes** do Codex. A **11.ª deu parecer FAVORÁVEL**, confirmando a correção do último P1 (país normalizado antes da unicidade do CNPJ, §21). **Nenhum P0 ou P1 pendente.** Os pareceres anteriores permanecem registrados nas seções 5 a 21; nenhum foi apagado.
- **Homologação manual e automatizada concluída e aprovada pelo responsável** (roteiro: `HOMOLOGACAO-FUNCIONAL-ETAPA-06.md`; correções finais: §18 a §21).
- **Validação completa definitiva, em uma única rodada**, sobre a versão estabilizada, **sem alteração de código nem de testes**:

| Suíte | Aprovados | Reprovados | Ignorados |
|---|---:|---:|---:|
| Unitários do backend (17 projetos) | 3838 | 0 | 0 |
| Arquitetura | 92 | 0 | 0 |
| Integração com PostgreSQL real | 2440 | 0 | 15 |
| Frontend (vitest) | 634 | 0 | 0 |
| **Total** | **7004** | **0** | **15** |

- Builds do backend (0 avisos, 0 erros) e do frontend concluídos com sucesso. Integração: 44 min 15 s; rodada inteira cerca de 47 min.
- **Ignorados (15):** 12 de `PgvectorStoreTests` (exigem PostgreSQL com pgvector, `IABIMETA_TEST_PGVECTOR_CONNECTION`) e 3 de `QualidadeSemanticaOllamaTests` (exigem o Ollama real, `IABIMETA_TEST_OLLAMA_URL`). Cada teste traz essa justificativa na própria mensagem de ignorado ("pendente para a homologação na VM"). **Correspondem ao BL-44**, correspondência demonstrada por essas mensagens e pelos nomes das classes; nada foi implementado para executá-los. Não há outros ignorados.
- **Nenhuma falha**, portanto nenhuma reexecução e nenhum diagnóstico adicional. O L3 (P3-01) não se manifestou.
- **Integridade:** a versão auditada (manifesto `manifesto-final-pos-p1.txt`, 1644 arquivos, SHA-256 `E6BF2C5ACF303DB50F78C58EC888FD3718AAB510D22AFDEA882B02490747BDA9`) foi conferida **antes e depois** das suítes: 1644/1644 idênticos, nenhum arquivo extra. HEAD `b44796caf61fb390f0c0625e1a9130fda2186aad`.
- **Evidências:** `C:\Projetos\ferramentas\homologacao-etapa06-auto\validacao-definitiva` (logs por suíte, `trx\`, `resumo-backend.txt`, `resumo-frontend.txt`).

### 22.2. Decisões empresariais da etapa (consolidação; nada foi alterado)
Registro único das decisões vigentes, com a fonte normativa de cada uma. Decisões posteriormente revisadas aparecem como tal; o histórico não foi apagado.

| Assunto | Decisão vigente | Fonte |
|---|---|---|
| Estrutura e setores compartilhados | Tenant → organização → unidade (opcional) → setor (opcional). Setor compartilhado tem **responsável** e **abrangência** (propriedade administrativa e abrangência operacional são conceitos independentes); administrar o setor com a responsável inativa exige `StructureManage` no nível do tenant | DE-E06-001 a 007, 013, 018 a 021; ADR 0044 §2, §13 |
| Vínculos, permissões e abrangências | Vínculos com unidades e setores **restringem**, nunca concedem; uma licença por usuário; permissões híbridas (perfil + concessões − restrições); quem administra não se autopromove nem alcança quem tem mais permissões; remover o último vínculo da organização amplia o acesso e exige quem tem a organização inteira | DE-E06-005, 006, 015, 016; ADR 0042 §5, ADR 0044 |
| Bloqueios operacionais | Situação cadastral ≠ operacional. Organização, unidade ou setor inativo (ou fora da abrangência) bloqueia as operações novas de atendimento, respostas humanas, prioridade e vínculo manual, com 409 `StructureNotOperational`; retomada manual, sem reprocessamento; preservam-se revogação de acesso, consentimento, opt-out, recepção e vínculo assinado do ERP | DE-E06-008, 019 a 023; ADR 0044 §13 a §21 |
| Autorizações dos supervisores | Supervisor (Manager) **lê** o conteúdo dos atendimentos da abrangência por `QueueRead` + `QueueSupervise`, sem operar; participação em fila restringe às filas dele; assumir exige participar da fila; o Administrador também recebe `QueueSupervise` (exigido pela regra de cobertura, sem poder adicional) | H06-FUN-01, §19.1; ADR 0044 §22 |
| CNPJ | **Revisa a DE-E06-003** (a regra de "só aviso" fica no histórico): CNPJ único no tenant; única coincidência permitida é a organização com a **própria unidade matriz**; estruturas inativas continuam donas do CNPJ; país normalizado antes da verificação | H06-RN-01; §21; ADR 0044 §22 |
| Confirmações sensíveis | Operações sensíveis de usuário exigem confirmação e, onde aplicável, motivo, **validados no backend**; remover o **último** vínculo exige motivo, decidido pelo estado transacional sob a trava, não pela interface | H06-UI-09; §18, §19 |
| Atomicidade da auditoria | O registro obrigatório da confirmação entra na **mesma transação** da operação, pela outbox do Identity (`identity.audit_outbox`): ou os dois, ou nenhum; entrega idempotente pelo Worker com ator, origem e instante originais | H06-UI-09; §19.2; ADR 0010 (decisão C) |
| Motivos predefinidos | **Alternativa B (05/12/2026):** o motivo das novas confirmações sensíveis de usuário é um **código predefinido por operação**, validado no backend, **sem texto livre**, sem módulo administrativo de motivos; registros históricos preservados; justificativas de outras funcionalidades inalteradas | §20; ADR 0044 §22 |

### 22.3. Ressalvas e backlog (não resolvidas)
Registradas em `EMBEDDED-BACKLOG.md` (BL-58 a BL-63 e itens preservados): P2 da revogação de sessões; P3-01 (L3); eventos diretos de auditoria posteriores ao commit; melhorias menores de interface; BL-44, BL-47 e BL-48; validações com pgvector e Ollama na VM; segredo de demonstração no status do simulador de WhatsApp; verificação operacional do Worker.

### 22.4. Diretrizes aprovadas em 05/12/2026 (não implementadas)
**Configuração inicial simplificada com personalização progressiva** (ESTRATEGIA-EMPRESARIAL §13; discussão e detalhamento na Etapa 07) e **diretriz metodológica de pragmatismo** (METODOLOGIA §10).

### 22.5. Pendência única para o encerramento formal
Autorização expressa do responsável e realização do commit definitivo. Esta rodada alterou **somente documentação**.
