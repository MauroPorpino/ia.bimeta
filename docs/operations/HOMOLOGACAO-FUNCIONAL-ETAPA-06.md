# Etapa 06: roteiro de homologação funcional (estrutura empresarial)

**Situação vigente (05/12/2026):** a **homologação funcional foi concluída e aprovada pelo responsável**; a etapa está tecnicamente validada (11.ª auditoria FAVORÁVEL; validação completa 7004 aprovados, 0 reprovados, 15 ignorados) e aguarda só o commit definitivo (ETAPA-06 §22). A situação abaixo é a da época (01/12/2026), preservada como histórico.

**Situação (atualizada em 01/12/2026):** a Etapa 06 estava "tecnicamente apta para homologação funcional" na **3.ª auditoria (APROVADO COM RESSALVAS, 30/11/2026)**; esse juízo foi **superado** pela **4.ª auditoria independente, REPROVADA (01/12/2026; P1 = 3, P2 = 5, P3 = 1)**, cujas correções do implementador (R4-01 a R4-09) aguardam **reauditoria independente**. **A homologação definitiva não deve ser considerada antes dessa reauditoria.** Este roteiro continua útil para a verificação funcional preliminar do proprietário, **sem commit**, e não autoriza produção nem o commit definitivo: depende da sua homologação e da autorização expressa do responsável. Decisões e arquitetura: [ADR 0044](../adr/0044-estrutura-empresarial-vinculos-abrangencia-de-setores-bloqueio-operacional-e-mapeamentos-externos.md). Resultados dos testes: seção 8. **Quinta rodada (DE-E06-022 e 023): seção 11.**

## 0. Ambiente e acesso

- **Interface:** http://localhost:5173. Na tela de entrada informe a empresa (tenant) **`demo-estrutura`**, o e-mail e a senha. **API:** http://localhost:5155 (`/health`). **Banco:** PostgreSQL 5433 (`iabimeta_dev`).
- **Tudo é simulado e fictício.** WhatsApp simulado (5198), IA simulada (OpenAI 5199, Anthropic 5200, Ollama 5201). O número de WhatsApp do demo só tem cadastro, **sem credencial**: nada sai. Nenhum ERP, provedor pago ou serviço externo é chamado.
- **Banco compartilhado:** a API e o Worker só sobem se Tenancy, Identity e Conversations usarem o mesmo banco (E06-R3-01). A configuração efetiva do dev é uma única string (`ConnectionStrings:Tenancy`, por fallback para todos os módulos): servidor 127.0.0.1, porta 5433, banco `iabimeta_dev`.
- **Preparar/recompor os dados** (idempotente, nunca apaga): `.\tools\dev\Novo-TenantDeEstruturaDeDemonstracao.ps1` e depois `.\tools\dev\Add-DadosOperacionaisDeEstruturaDeDemonstracao.ps1` (numero simulado, 5 conversas na fila, fluxo e ativações por unidade).
- **Backup feito antes da homologação:** `C:\Projetos\ferramentas\backups\ia.bimeta\H06-pre-homologacao-20261130-095856` (sha256 `18B0DE3F…F6F11`).

### Usuários fictícios (senhas só de desenvolvimento)

| Usuário | Senha | Perfil e vínculos | O que deve alcançar |
|---|---|---|---|
| `admin@demo-estrutura.local` | `DevLocal-AdminEstrutura-2026!` | **Administrador geral** (escopo do tenant), sem vínculos | Tudo: 3 organizações, 5 conversas, 2 ativações |
| `admin.beta@demo-estrutura.local` | `DevLocal-AdminBeta-2026!` | **Administrador da organização Beta**, sem vínculos | Só a Beta (Loja Sul, Centro de Distribuição); nenhuma conversa da Alfa |
| `supervisor@demo-estrutura.local` | `DevLocal-SupEstrutura-2026!` | **Gestor** da Alfa, sem vínculos | A Alfa inteira (5 conversas, 2 ativações); sem usuários de outras organizações |
| `atendente.multi@demo-estrutura.local` | `DevLocal-AtendMulti-2026!` | **Atendente** em Alfa e Beta; vínculos: Filial Centro, Filial Norte (Alfa) e Loja Sul (Beta) | 4 conversas (Centro e Norte; **não** a Matriz) |
| `atendente.restrito@demo-estrutura.local` | `DevLocal-AtendRestrito-2026!` | **Atendente** da Alfa; vínculo: Filial Norte | 2 conversas (Norte) |
| `admin.norte@demo-estrutura.local` | `DevLocal-AdminNorte-2026!` | **Administrador da Alfa restrito à unidade** Filial Norte | Só a Filial Norte (2 conversas, 1 ativação); edita só ela |
| `atendente.setor@demo-estrutura.local` | `DevLocal-AtendSetor-2026!` | **Atendente** da Alfa; vínculo: setor Coleta da Filial Centro (unidade + setor) | 1 conversa (Centro, setor Coleta); **não** as outras do Centro |

### Estrutura e dados de demonstração

- **Alfa Laboratórios** (CNPJ fictício `11222333000181`): Matriz; Filial Centro; Filial Norte; Filial Encerrada (**inativa**). Setores: *Coleta* (Filial Centro), *Coleta* (Filial Norte), *Setor Antigo* (na Filial Encerrada: ativo no cadastro, **bloqueado** pela unidade inativa), *Central de Resultados* (direto na organização; abrangência: todas as unidades da Alfa), *Atendimento Compartilhado* (direto na organização; abrangência: Alfa, Beta e Gama).
- **Beta Distribuidora:** Loja Sul (setor *Vendas*); Centro de Distribuição. **Gama Serviços:** sem unidades (setor *Financeiro* direto na organização).
- **Conversas fictícias** (fila "Atendimento humano", números 5511999993001 a 5511999993005): *Cliente Centro Coleta* (Centro, setor Coleta), *Cliente Centro Balcão* (Centro), *Cliente Norte Coleta* (Norte, setor Coleta), *Cliente Norte Balcão* (Norte), *Cliente Matriz* (Matriz).
- **Fluxo** `demo-estrutura` com **duas ativações desligadas**: uma na Filial Centro e outra na Filial Norte.
- **Conexão Embedded fictícia** "ERP Fictício Alfa", com os mapeamentos `0001` (Alfa), `00123` (Filial Centro), `00124` (Filial Norte) e `SET-COLETA-CENTRO` (Coleta do Centro).
- **Sem dados de demonstração** para: anexos (exigem a mídia do WhatsApp) e histórico por cliente (exige o vínculo do ERP assinado). Veja a seção 7.

**Legenda:** 🖥 = na interface; 🔧 = só pela API; 🧪 = só por teste automatizado.

## A. Estrutura empresarial

| # | Passos (entre como `admin@…`) | Resultado esperado |
|---|---|---|
| A1 🖥 | Configurações → **Estrutura** → *Organizações* | Alfa, Beta e Gama; Alfa com CNPJ `11222333000181`. Sem botão de excluir em lugar algum. |
| A2 🖥 | *Unidades* | Alfa: Matriz, Centro, Norte e **Filial Encerrada (inativa)**; Beta: Loja Sul e Centro de Distribuição. |
| A3 🖥 | *Setores* | *Coleta* aparece na Centro e na Norte; *Financeiro* é "Direto na organização" (Gama); *Central de Resultados* e *Atendimento Compartilhado* são diretos na Alfa. |
| A4 🖥 | *Setores* → botão **Abrangência** de *Atendimento Compartilhado* | Selecionadas Alfa, Beta e Gama. *Central de Resultados*: todas as unidades da Alfa. |
| A5 🖥 | *Setores* → *Setor Antigo* | Aparece **Ativo, mas "Bloqueado por estrutura superior inativa"**. |
| A6 🖥 | Edite a Beta com CNPJ inválido (`11222333000182`); depois ponha `11.222.333/0001-81` na Gama | Inválido: recusado. Válido repetido: aceito **com aviso de duplicidade**. |
| A7 🖥 | **Seletor de contexto** (topo): escolha Alfa, depois Filial Norte, depois *Visão consolidada* | A fila de atendimento acompanha o contexto; a visão consolidada mostra tudo a que você tem acesso. |

## B. Administração de usuários

| # | Passos | Resultado esperado |
|---|---|---|
| B1 🖥 | Entre como `admin@…`: Configurações → **Usuários** → *Marta Atendente Múltipla* → seção **Unidades e setores** | Vínculos Filial Centro, Filial Norte e Loja Sul. A licença usada continua 1 por usuário (*Uso de usuários*). |
| B2 🖥 | Em *Sonia Atendente da Coleta* | Um vínculo de **unidade + setor** (Filial Centro, Coleta). |
| B3 🖥 | Entre como `admin.norte@…` → Estrutura | Em *Unidades* só a **Filial Norte** aparece (as outras unidades não). Editar a Norte funciona; a organização Alfa (visível, só leitura) e a Filial Centro **não** podem ser editadas (a API responde 403). |
| B4 🔧 | Como `admin.norte@…`, `PUT /business-units/{id da Filial Centro}` e `PUT /organizations/{id da Alfa}` | **403** nos dois; `PUT` na Norte: 200. |
| B5 🖥 | Como `admin@…`, remova um vínculo de *Rita Atendente Restrita* (o único: Norte) | Permitido ao administrador geral (volta à organização inteira). **Restaure em seguida** (veja a seção 9). |
| B6 🔧 | Como `admin.norte@…`: `DELETE /users/{Rita}/structure-links/{vínculo da Norte}` | **403**: remover o **último** vínculo devolveria a organização inteira e ele não a tem (proteção contra ampliação indevida). |
| B7 🔧 | Como `admin.norte@…`: `POST /organizations/{Alfa}/users/admissions` | Recusado: administrador restrito não admite nem cria usuário (**limitação provisória do BL-38**, mantida de propósito). |
| B8 🧪 | Autoridade revogada durante a operação | `AutoridadeAdministrativaRevalidadaApiTests` (6): a operação de quem teve a autoridade restringida, revogada ou foi desativado enquanto esperava é recusada. |

## C. Isolamento operacional

Entre em cada usuário, **Atendimento** (fila "Atendimento humano").

| # | Usuário | Resultado esperado |
|---|---|---|
| C1 🖥 | `admin@…` / `supervisor@…` | 5 itens: os três de Centro/Matriz e os dois de Norte. |
| C2 🖥 | `atendente.multi@…` | 4 itens: Centro Coleta, Centro Balcão, Norte Coleta, Norte Balcão (**sem** Matriz). |
| C3 🖥 | `atendente.restrito@…` e `admin.norte@…` | 2 itens: Norte Coleta e Norte Balcão. |
| C4 🖥 | `atendente.setor@…` | **1** item: Centro Coleta (Centro Balcão **não** aparece: o vínculo é do setor, não da unidade). |
| C5 🔧 | Como `atendente.restrito@…`: `GET /conversations/sessions/{id de uma conversa do Centro}` e `/messages`, `GET /contact-center/items/{item do Centro}` | **404** (inexistente: nem metadados, mensagens ou histórico). Na Norte: 200. |
| C6 🖥 | Entre como `admin@…`: **Fluxos** → *Ativações* | 2 ativações (Centro e Norte), desligadas. Como `admin.norte@…`: só a da **Norte**. |
| C7 🖥 | Como `admin.norte@…`: ligar e desligar a ativação da Norte | Funciona. A da Centro não aparece; por API (`POST /workflows/activations/{id}/enable`) responde 403. |
| C8 🧪 | Paginação, histórico, anexos, clientes (Embedded) | `IsolamentoPorVinculoTests`, `IsolamentoPorVinculoNaFilaTests`, `IsolamentoPorVinculoEmbeddedApiTests`, `EstruturaCorrecoesApiTests` (anexos e histórico por cliente não têm dado de demonstração). |

## D. Desativação e reativação

| # | Passos (como `admin@…`, Estrutura) | Resultado esperado |
|---|---|---|
| D1 🖥 | Desative a **Filial Norte**: exige **motivo e confirmação**. Veja o *Histórico* | Registrados situação anterior, posterior, motivo, responsável e momento. Os setores da Norte continuam ativos no cadastro, mas **bloqueados**. |
| D2 🖥 | Com a Norte inativa, em *Setores*: *Coleta (Norte)* | "Bloqueado por estrutura superior inativa". Conversas e histórico continuam visíveis (nada é apagado). |
| D3 🖥 | Reative a Norte | Tudo volta; o que estava **inativo individualmente** (Filial Encerrada) **continua inativo**. |
| D4 🖥 | Desative a **organização Alfa**; depois reative | Unidades e setores ficam ativos no cadastro e bloqueados; ao reativar, volta o que estava ativo. |
| D5 🖥 | Desative a Beta e a Gama; tente desativar a Alfa | **Última organização ativa não pode ser desativada** (recusado). **Reative a Beta e a Gama em seguida.** |
| D6 🖥 | Desative um **setor** (Coleta da Norte) e reative | Só ele é bloqueado; a unidade segue operando. |
| D7 🧪 | Novas operações, transferência, consulta externa e retomada | Transferência para destino inativo é recusada; consulta externa e envio não são admitidos; turnos e fluxos antigos **não** são retomados depois da reativação: `JanelaDaDesativacaoNaTransferenciaTests`, `AdmissaoEConfirmacaoPorEstruturaTests`, `EstruturaInativaTurnosTests`, `FluxoPontaAPontaTests`. |

## E. Embedded

A interface cobre só os **mapeamentos**; a administração de conexões e as sessões Embedded exigem API assinada (não há SDK nesta etapa, BL-37).

| # | Verificação | Como |
|---|---|---|
| E1 🖥 | Mapeamentos | Estrutura → *Mapeamentos externos* (conexão "ERP Fictício Alfa"): crie `000450` para a Matriz (tipo Unidade) e confira que os **zeros à esquerda permanecem**; repita um código usado (conflito); **Testar código** `00123` (encontrado e operacional); desative a Filial Centro e teste de novo (**bloqueado**). Reative. |
| E2 🧪 | FullAttendant com vínculo de unidade; revogação do vínculo em sessão existente (sem novo login) | `IsolamentoPorVinculoEmbeddedApiTests` (2) |
| E3 🧪 | CustomerOnly com cliente autorizado e atendimento em unidade fora do vínculo | `IsolamentoPorVinculoEmbeddedApiTests` (CustomerOnly) e `CustomerOnlyAccessTests` |
| E4 🧪 | Organização da conexão inativa invalida a sessão embutida | `EmbeddedEstruturaInativaApiTests` |
| E5 🧪 | Contexto empresarial e mapeamento por conexão (isolamento por tenant e conexão) | `EstruturaEmpresarialApiTests` (mapeamentos) |

Para rodar só os de Embedded: `dotnet test tests\IaBimeta.IntegrationTests --filter "FullyQualifiedName~Embedded"` (compile antes com a API e o Worker parados).

## F. Interface

| # | Passos | Resultado esperado |
|---|---|---|
| F1 🖥 | Como `admin@…`, escolha a Filial Norte no seletor; recarregue a página | Volta ao último contexto **válido**. |
| F2 🖥 | Abra uma **segunda aba** e escolha outro contexto | Cada aba tem o seu contexto (independente). |
| F3 🖥 | Alterne para *Visão consolidada* | Listagens atualizam e mostram tudo que o usuário alcança. |
| F4 🖥 | Desative a estrutura selecionada e recarregue | O contexto **não** é restaurado (volta ao válido). |
| F5 🖥 | Como `admin@…`, remova o vínculo do `atendente.restrito@…` e, **com ele logado em outra janela**, atualize a fila | Na requisição seguinte a fila passa a refletir a nova abrangência, sem novo login. **Restaure o vínculo.** |
| F6 🖥 | Entre como `atendente.restrito@…` | O seletor mostra só o que ela alcança e ela não consegue alterar a estrutura. |

## G. Ratificações de 30/11/2026 (DE-E06-013 a 016)

Roteiro das quatro ratificações **implementadas ou verificadas** na Etapa 06. A quinta (DE-E06-017, administração descentralizada de usuários) é da **Etapa 07 e não foi implementada**: o passo G5 só confirma que a limitação preventiva continua. **Nenhum passo abaixo foi executado pelo proprietário; todos aguardam a sua homologação.** Os usuários e as senhas fictícias são os da seção 0 (não se repetem aqui).

**Preparar os dados (idempotente, nunca apaga):** `.\tools\dev\Add-DadosDeRatificacoesDeEstruturaDeDemonstracao.ps1`. Cria a organização **Delta Consultoria**, o setor **Suporte Alfa-Beta (R01)** (direto na Alfa, compartilhado de forma selecionada com Alfa e Beta; a Gama fica de fora), o setor **Central Global (R04)** (direto na Alfa, "Todas as organizações do tenant") e o setor **Comercial Beta (R04)** (direto na Beta, abrangência própria).

> **Limite de observação (leia antes do G1).** O estado operacional de um setor compartilhado **por organização atendida** é calculado pelo gate de estrutura e verificado pelos testes automáticos (inclusive PostgreSQL real). A interface mostra a situação do setor **no contexto da organização responsável** e as estruturas atendidas, mas **não** mostra, por organização atendida, se ele opera. Além disso, conversas em setor compartilhado entre organizações só existirão na **Etapa 07** (o Conversations exige setor dentro da unidade da sessão). Por isso o G1 é uma verificação **parcial pela interface**; a prova completa está nos testes. Registrado como BL-47 para decisão após a homologação.

### G1. Setores compartilhados — continuidade após a inativação da organização responsável (Ratificação 01)

| # | Passo | Resultado esperado |
|---|---|---|
| G1.1 | Administrador geral → Configurações → Estrutura → **Setores** → "Suporte Alfa-Beta (R01)" → **Abrangência** | Modo "Unidades ou organizações selecionadas": **Alfa Laboratórios** e **Beta Distribuidora** marcadas; a **Gama** não. |
| G1.2 | Estrutura → **Organizações** → desative a **Alfa Laboratórios** (motivo e confirmação) | A Alfa fica **Inativa**; a Beta e a Gama continuam **Ativas e operacionais**. |
| G1.3 | Volte a **Setores** e abra "Suporte Alfa-Beta (R01)" | O setor continua **Ativo** no cadastro, com a **mesma organização responsável (Alfa)** e a **mesma abrangência** (Alfa e Beta). Não há transferência de propriedade nem mudança de cadastro. No contexto da Alfa ele aparece **bloqueado por estrutura superior inativa** (as operações e os dados da Alfa estão bloqueados). |
| G1.4 | Confirme que os setores da Beta (ex.: **Vendas**, **Comercial Beta (R04)**) seguem operacionais | Sem bloqueio: a inativação da Alfa não afeta a Beta. |
| G1.5 | Reative a Alfa | A Alfa volta; o que estava inativo individualmente continua inativo (**Filial Encerrada**); o cadastro do setor não mudou. |
| G1.6 | Desative **a unidade Loja Sul** (Beta) e depois reative | A unidade fica **bloqueada**; a organização Beta segue operacional; ao reativar, volta. |
| G1.7 | Isolamento: entre como `admin.beta@…` | Só a Beta aparece; nenhum dado da Alfa. A participação no setor compartilhado **não** dá acesso à Alfa. |

**Cobertura automática (não depende da interface):** A/B/C, A inativa com B ativa, A ativa com B inativa, ambas inativas, setor inativo, organização fora da abrangência (`coverage`), unidade atendida inativa, outro tenant, reativação sem reprocessamento e setores exclusivos (testes `R01_*` em `StructureOperationGateTests` e `RatificacoesDaEtapa06ApiTests`).

### G2. Última organização ativa (Ratificação 02)

| # | Passo | Resultado esperado |
|---|---|---|
| G2.1 | Como administrador geral, em **Organizações** (agora há Alfa, Beta, Gama e Delta), desative **Delta**, depois **Gama**, depois **Beta**, cada uma com motivo e confirmação | As três são aceitas; ficam **Inativas** (a Alfa é a única ativa). |
| G2.2 | Tente desativar a **Alfa** | **Recusado**: "A última organização ativa do tenant não pode ser desativada." A Alfa continua ativa. |
| G2.3 | Reative a **Beta** e tente desativar a **Alfa** de novo | **Aceito** (existe outra organização ativa). Reative a Alfa em seguida. |
| G2.4 | Veja o **Histórico** de uma organização | Situação anterior, posterior, motivo, responsável e momento de cada alteração, inclusive a recusada não gera mudança. |
| G2.5 | Reative tudo (Delta, Gama, Beta, Alfa) | Cenário restaurado. |

A concorrência (duas inativações simultâneas das duas últimas organizações) é verificada pelo teste `R02_tentativas_concorrentes...` (PostgreSQL real, seis rodadas): exatamente uma passa e nunca fica zero ativas.

### G3. Ausência de vínculos e remoção de vínculos (Ratificação 03)

| # | Passo | Resultado esperado |
|---|---|---|
| G3.1 | Entre como `supervisor@…` (Gestor da Alfa, **sem vínculos**) | Vê a **Alfa inteira** (5 conversas). **Não** vê a Beta nem a Gama: a ausência de vínculo não abre outras organizações. |
| G3.2 | Entre como `admin.norte@…` (administrador da Alfa **restrito à Filial Norte**). Configurações → Usuários → **Rita** (vínculo: Filial Norte) → seção **Unidades e setores** → tente **remover o vínculo** | **Recusado** (permissão): remover o último vínculo restritivo devolveria a **Alfa inteira** a quem só alcança a Filial Norte. O vínculo continua. |
| G3.3 | Ainda como `admin.norte@…`, no mesmo usuário, tente **adicionar** a Filial Centro | **Recusado** (fora da abrangência dele). |
| G3.4 | Como `admin.norte@…`, em **Usuários**, tente remover o **próprio** último vínculo | **Recusado** (autopromoção). |
| G3.5 | Entre como administrador geral e remova o vínculo da Rita | **Aceito** (ele tem a organização inteira). A Rita passa a ver a Alfa inteira. **Recrie o vínculo** com a Filial Norte para restaurar. A auditoria registra a operação **`identity.structure-link.remove-last`**. |
| G3.6 | **Marta Atendente Múltipla** (vínculos Centro, Norte e Loja Sul): como administrador geral remova **um** dos vínculos | **Aceito** (restringe). Remover o **último** de **uma organização** só é aceito ao administrador com a organização inteira (G3.5). Recrie. |

A concorrência (dois administradores restritos removendo ao mesmo tempo os dois últimos vínculos) é verificada pelo teste `R03_dois_administradores_restritos...` com barreira determinística na trava: uma passa e a outra é recusada; o usuário continua restrito.

### G4. Abrangência `AllTenant` (Ratificação 04)

| # | Passo | Resultado esperado |
|---|---|---|
| G4.1 | Entre como `admin.beta@…` → Estrutura → **Setores** → "Comercial Beta (R04)" → **Abrangência** | O modo **"Todas as organizações do tenant"** aparece **desabilitado** ("exige permissão no nível da empresa"). |
| G4.2 | (Opcional, API) como `admin.beta@…`, `PUT /departments/{id}/coverage` com `{"mode":"AllTenant"}` | **403**. O backend recusa mesmo sem a interface. |
| G4.3 | Como administrador geral, **Setores** → "Comercial Beta (R04)" → Abrangência → **Todas as organizações do tenant** | **Aceito**; o rótulo na tela é exatamente "Todas as organizações do tenant". Fica registrado no histórico do setor (abrangência). |
| G4.4 | Como `admin.beta@…`, tente voltar a abrangência para "Somente a própria unidade ou organização" | **Recusado (403)**: retirar a abrangência global também é decisão do tenant. (Correção desta ratificação.) |
| G4.5 | Como administrador geral, cadastre uma organização **Epsilon** | **Aceito**. Ela passa a ser atendida **automaticamente** pelos setores `AllTenant` (Central Global e Comercial Beta), sem cadastro adicional, e **sem** acesso de nenhum usuário a ela (nenhuma permissão é concedida). |
| G4.6 | Desative **Epsilon**; reative | Enquanto inativa, não opera; ao reativar, volta; as demais organizações não são afetadas. |
| G4.7 | Desative "Central Global (R04)" (setor) | O setor inativo bloqueia todas as organizações; reative-o. |
| G4.8 | Outro tenant | (Sem tenant adicional no demo.) Coberto pelos testes `R04_nenhum_compartilhamento_cruza_tenants...`. |

### G5. Administração descentralizada de usuários — **NÃO implementada** (Ratificação 05; Etapa 07)

| # | Passo | Resultado esperado |
|---|---|---|
| G5.1 | Como `admin.norte@…`, tente **cadastrar ou admitir um usuário** na Alfa | **Recusado**: a limitação preventiva do **BL-38** continua. (`POST /organizations/{id}/users/admissions`.) |

Nenhuma tela ou regra nova foi criada para a Ratificação 05.

### G6. Restauração depois do roteiro G

Reative organizações, unidades e setores desativados; recrie os vínculos removidos (Rita → Filial Norte; Marta → o que removeu); a abrangência de "Comercial Beta (R04)" pode permanecer `AllTenant` ou ser revertida pelo administrador geral. Repetir `.\tools\dev\Add-DadosDeRatificacoesDeEstruturaDeDemonstracao.ps1` recompõe os setores e a Delta.

### G7. BL-46 (01/12/2026): administração do setor compartilhado com a responsável inativa e operações pendentes (DE-E06-018 e 019)

Usa os dados do G1 (setor **Suporte Alfa-Beta (R01)**, responsável **Alfa**, atende Alfa e Beta) e os usuários da seção 0 (nenhum usuário novo). **Nenhum passo foi executado pelo proprietário; todos aguardam a homologação.**

| # | Passo | Resultado esperado |
|---|---|---|
| G7.1 🖥 | Como `admin@…`, desative a **Alfa** (motivo e confirmação) | Alfa **Inativa**; o setor continua **Ativo**, responsável **Alfa**. |
| G7.2 🖥 | Ainda como `admin@…`, Estrutura → Setores → "Suporte Alfa-Beta (R01)": consulte, **edite o nome/descrição** e **altere a abrangência** (acrescente a **Gama**, depois remova) | **Aceito** (nível do tenant). A organização responsável continua **Alfa**; cada alteração aparece no **Histórico** do setor e na auditoria (`tenancy.department.update` / `tenancy.department.coverage`). Restaure a abrangência (Alfa e Beta). |
| G7.3 🔧 | Como `admin.beta@…` (administrador local de uma organização **atendida**), `PUT /departments/{id}`, `PUT /departments/{id}/coverage` e `POST /departments/{id}/status` no setor | **403** ou **404** nos três: usar o setor não dá autoridade administrativa sobre ele. Nada muda. |
| G7.4 🔧 | Como `supervisor@…` (sem `StructureManage`), as mesmas três chamadas | **403** (ou 404). |
| G7.5 🖥 | Como `admin@…`, **inative o próprio setor** e depois **reative-o** | Aceito; com o setor inativo todos os contextos que o usam ficam bloqueados; reativado, volta. A responsável (Alfa) continua inativa e **não** é reaberta. (Reativar o setor com a responsável inativa depende do nível do tenant: **DE-E06-021**, aprovada em 01/12/2026; ver G8.) |
| G7.6 🖥 | Como `admin.beta@…`: a Beta e seus setores (**Vendas**, **Comercial Beta (R04)**) continuam operacionais | Sem bloqueio: a inativação da Alfa não afeta a Beta. |
| G7.7 🖥 | Reative a **Alfa** | Volta; as conversas e mensagens da Alfa estavam **preservadas** (Fila: 5 itens para o supervisor) e **nada foi reprocessado** nem reenviado automaticamente. |

**O que a interface demonstra e o que não demonstra (DE-E06-019):** a interface mostra a situação cadastral, a organização responsável, o histórico e a recusa por permissão (G7.1 a G7.6). O **bloqueio das operações pendentes da organização inativa** (IA, envio, fluxos, consultas externas, mensagens recebidas sem processamento, nenhum reprocessamento na reativação) é **garantia comprovada por testes automáticos e leitura de código** (gate, `TurnScheduler`/`TurnRunner`, `OutboundSender`, `FlowRuntime`, `CapabilityExecutionService`: ver ETAPA-06 §10), **não demonstrável de ponta a ponta pela interface atual**: conversas em setor compartilhado entre organizações e a situação por organização atendida são da **Etapa 07 (BL-47, BL-48)**. Não declare essas partes homologadas pela interface.

**Embedded e CustomerOnly:** sessões Embedded exigem chamada assinada do ERP (simulador, `/embed/v1/exchange`); a prova de que os vínculos valem nessas sessões, inclusive a remoção do último vínculo e a revogação na mesma sessão, está nos testes `IsolamentoPorVinculoEmbeddedApiTests` (3 testes, PostgreSQL e API reais). Não há passo de interface para elas.

| Garantia | Demonstrável pela interface atual | Somente por testes | Etapa 07 |
|---|---|---|---|
| Administração só do nível do tenant com a responsável inativa | sim (G7.2 a G7.4) | concorrência | — |
| Propriedade preservada, auditoria | sim (histórico) | auditoria `Denied` | — |
| Operação de B continua; A bloqueada | parcial (situação do cadastro) | gate por organização atendida | visualização (BL-47) |
| Pendentes preservados, sem reprocessamento | não | sim | recuperação completa |
| Embedded/CustomerOnly respeitam vínculos | não | sim | — |

### G8. DE-E06-020 e DE-E06-021 (01/12/2026): resposta humana em contexto inativo e reativação de setor compartilhado

Usa os usuários e dados já existentes (nenhum usuário novo). **Nenhum passo foi executado pelo proprietário; todos aguardam a homologação.** Legenda: 🖥 interface · 🔧 chamada de API · 🧪 somente por teste automático.

**G8.A — Resposta humana em contexto inativo (DE-E06-020).** Conversa de demonstração: *Cliente Norte Balcão* (Filial Norte), na fila "Atendimento humano", com o `atendente.restrito@…`.

| # | Passo | Resultado esperado |
|---|---|---|
| G8.1 🖥 | Como `atendente.restrito@…`, **assuma** *Cliente Norte Balcão* e envie uma resposta de texto | Aceita; aparece no histórico. |
| G8.2 🖥 | Como `admin@…`, **desative a unidade Filial Norte** (motivo e confirmação) | Unidade Inativa. |
| G8.3 🖥 | Com o atendente logado, tente enviar **outra** resposta nessa conversa | **Recusada** com a faixa de erro "Atendimento indisponível" e a explicação de que a estrutura está inativa; a resposta **não** entra no histórico. O histórico anterior e a mensagem do cliente continuam visíveis. |
| G8.4 🔧 | Mesma recusa por chamada direta: `POST /contact-center/items/{id}/reply` com o token do atendente | **409**, `code = StructureNotOperational`; nada gravado (`GET …/messages` não ganha mensagem). O mesmo vale para `reply-template` e `reply-media`. |
| G8.5 🖥 | Como `admin@…`, **reative a Filial Norte** | Nada é reenviado nem reprocessado sozinho (o histórico não muda). |
| G8.6 🖥 | Como o atendente, envie a resposta de novo (retomada **manual**) | Aceita. |
| G8.7 🖥 | Repita G8.2 a G8.6 com o **setor** *Coleta (Norte)* no lugar da unidade (e, opcionalmente, com a organização **Alfa**) | Mesma recusa. Com a **organização inativa** o atendente pode ser recusado já na entrada da conversa (403/404/409, conforme a permissão efetiva): o essencial é que **nenhuma mensagem oficial** seja gravada. |

**G8.B — Reativação de setor compartilhado com a responsável inativa (DE-E06-021).** Setor **Suporte Alfa-Beta (R01)** (responsável Alfa, atende Alfa e Beta), como no G7.

| # | Passo | Resultado esperado |
|---|---|---|
| G8.8 🖥 | Como `admin@…`, desative a **Alfa** e, em seguida, **inative o setor** (R01) | Alfa e setor Inativos. |
| G8.9 🔧 | Como `admin.beta@…` (administrador local de organização **atendida**): `POST /departments/{id}/status` `{active:true,…}`; depois `PUT /departments/{id}/coverage` com `Own`, `AllTenant`, `AllOrganization` e `Selected` | **403** ou **404** em todas; o setor continua Inativo e a abrangência não muda. O mesmo para um administrador local da **Alfa** (responsável inativa). |
| G8.10 🖥 | Como `admin@…` (nível do tenant), **reative o setor** informando o motivo e confirmando | Aceito. A interface exige motivo e confirmação; chamada direta sem um dos dois (`POST …/status`) é **recusada com 400** (provado em teste). O **Histórico** do setor mostra a reativação com a justificativa; a organização responsável continua **Alfa** e continua **Inativa**. |
| G8.11 🖥 | Verifique as organizações | **Alfa** segue bloqueada (situação cadastral Inativa); **Beta** volta a usar o setor; **Gama** (não abrangida) não. |
| G8.12 🧪 | Organização de **outro tenant** tenta consultar ou administrar o setor; corte temporal de B posterior à reativação; nenhuma operação antiga reprocessada; setores exclusivos e `AllTenant` sem regressão | Somente por teste: `AdministracaoDeSetorCompartilhadoApiTests` (3 testes). |
| G8.13 | **Restauração:** reative a **Alfa** | Volta ao estado anterior. |

| Garantia | Demonstrável pela interface atual | Somente por testes | Etapa 07 |
|---|---|---|---|
| Recusa da resposta humana com unidade, setor ou organização inativa (Standalone) | sim (G8.1 a G8.7) | concorrência com a inativação; ausência de evento de envio | — |
| Mesma recusa na sessão Embedded `FullAttendant` | não (exige chamada assinada do ERP) | sim (`RespostaHumanaEmEstruturaInativaApiTests`) | — |
| `CustomerOnly` | não | não há rota de resposta (nada a recusar) | — |
| Reenvio recusado com contexto inativo | não (não há ação de interface para reenvio) | sim | — |
| Reativação do setor pelo tenant com a responsável inativa | sim (G8.8 a G8.11) | outro tenant, cortes temporais, abrangência sucessiva | — |
| Setor compartilhado de outra organização como colocação de sessão | não | demonstrada a limitação do produto | colocação (Etapa 07) |

### G9. Quarta auditoria (01/12/2026): bloqueio das operações de atendimento, abrangência e administração de setores

Usa os usuários e dados existentes (nenhum novo). **Nenhum passo foi executado pelo proprietário; a homologação definitiva só depois da próxima reauditoria independente.** Legenda: 🖥 interface · 🔧 chamada direta à API · 🧪 somente por teste. **A operação completa de setores compartilhados ENTRE organizações NÃO é demonstrável pela interface: é da Etapa 07 (BL-47).**

| # | Passo | Resultado esperado |
|---|---|---|
| G9.1 🖥 | Como `atendente.restrito@…`, **assuma** *Cliente Norte Balcão*; como `admin@…`, **desative a unidade Filial Norte**; volte ao atendente e tente **liberar**, **devolver à IA**, **transferir** e **encerrar** | Cada ação é **recusada** com "Atendimento indisponível"; o responsável, o modo e a situação **não mudam**; o histórico e a mensagem do cliente continuam visíveis. |
| G9.2 🖥 | Com a Filial Norte inativa, outro atendente da Norte tenta **assumir** uma conversa que espera | Recusado; a conversa continua na fila, sem responsável. |
| G9.3 🖥 | Reative a Filial Norte e repita a ação (retomada **manual**) | Aceita. Nada foi efetivado sozinho durante nem depois da reativação. |
| G9.4 🔧 | `POST /contact-center/items/{id}/claim`, `/release`, `/return-to-ai`, `/transfer`, `/close` e `/reply` com o contexto inativo | **409** `StructureNotOperational`; consulte `GET …/messages` (sem mensagem nova) e a fila (item inalterado). |
| G9.5 🖥 | Como `admin@…`, em *Setores*, retire a Filial Norte da abrangência de um setor compartilhado que a atende e tente responder numa conversa dela | Recusada (contexto fora da abrangência). **Restaure** a abrangência: a ação **antiga** não é executada sozinha; uma ação **nova** vale. |
| G9.6 🔧 | Com a organização responsável **inativa**, como administrador local, `PUT /departments/{id}/coverage` de `Own` para qualquer outro modo (e o inverso) | **403/404**; a abrangência não muda. Como `admin@…` (tenant): aceito. |
| G9.7 🧪 | Sessão **Embedded FullAttendant** (unidade ou setor inativos): mesmas recusas; **CustomerOnly**: sem rotas de escrita; vínculo de unidade+setor; revogação na mesma sessão; repetição idempotente | Somente por teste (exige chamada assinada do ERP): `OperacoesDeAtendimentoEmEstruturaInativaApiTests`, `IsolamentoPorVinculoEmbeddedApiTests`. |
| G9.8 🧪 | Concorrência (inativação × operação) e retirada/restauração de abrangência sem Worker, scanner antes/depois da recusa, `SharedDatabaseGuard` | Somente por teste: `ConcorrenciaDeterministicaDaEstruturaTests`, `AbrangenciaEOperacoesDoSetorTests`, `VerificacaoDeArquivoAposRecusaEstruturalTests`, `SharedDatabaseGuard*`. |

Decisão pendente de confirmação (ETAPA-06 §11.2): `priority` e `customer-link` não são bloqueados por estrutura inativa.

## 7. O que não tem dado de demonstração

Anexos (exigem a mídia do WhatsApp simulado), histórico por cliente e sessões Embedded (exigem chamada assinada do ERP) e o roteamento de filas com contingência. Essas verificações estão nos testes automatizados indicados (C8, E2 a E5, D7); não foram criadas funcionalidades novas para a homologação.

## 8. Resultados dos testes (30/11/2026)

- **Rodada de 01/12/2026 (4.ª auditoria, R4-01 a R4-09):** ver ETAPA-06 §11.7 (unitários 3.852 aprovados; frontend 616 aprovados e build ok; integração completa 2.388 testes: 2.372 aprovados, 15 ignorados, 1 falha de classificação de retenção da tabela nova, corrigida e aprovada isoladamente).
- **Rodada de 01/12/2026 (DE-E06-020 e 021):** ver ETAPA-06 §10.6.4 (unitários 3.846 aprovados; integração completa 2.371 testes: 1.ª execução 2.354 aprovados, 15 ignorados, **2 falhas intermitentes** (aprovaram isoladas); 2.ª execução 2.356 aprovados, 15 ignorados, 0 falhas; 7 testes novos).
- **Rodada de 01/12/2026 (BL-46):** ver ETAPA-06-ESTRUTURA-EMPRESARIAL.md �10.5 (unitarios 3.846 aprovados; integracao completa 2.364 testes, 2.349 aprovados, 15 ignorados, 0 falhas; 14 testes direcionados aprovados).

- Unitários e arquitetura: 3.824 aprovados na rodada anterior (0 falhas) + 12 novos da guarda do banco, todos aprovados.
- Guarda do banco compartilhado (E06-R3-01): 12 unitários (`SharedDatabaseGuardTests`) e 5 de integração com PostgreSQL real (`BancoCompartilhadoDaPartidaTests`) aprovados.
- Travas e concorrência (270 testes direcionados, 0 falhas): ver `C:\Projetos\ferramentas\backups\ia.bimeta\resultados-etapa06-rodada3\`.
- Última integração completa (rodada anterior, mesmo código funcional): 2.347 testes, 2.332 aprovados, 15 ignorados, 0 falhas.

## 9. Restauração do cenário depois dos testes

1. **Reversões manuais:** reative organizações, unidades e setores desativados (D1 a D6, exceto a **Filial Encerrada**, que deve continuar inativa); recrie os vínculos removidos (B5, F5: Rita → Filial Norte).
2. **Recomposição automática (idempotente):** `.\tools\dev\Novo-TenantDeEstruturaDeDemonstracao.ps1` recria o que faltar (usuários, vínculos, mapeamentos) e `.\tools\dev\Add-DadosOperacionaisDeEstruturaDeDemonstracao.ps1` recria conversas, fila e ativações. Eles **não** apagam o que você criou nos testes (por exemplo, a unidade extra de A6, que não pode ser excluída por política: renomeie ou deixe).
3. **Estado exato anterior:** o backup `H06-pre-homologacao-20261130-095856` pode ser restaurado em um banco **novo** com `.\tools\ops\Restaurar-Backup.ps1` (o script recusa destino existente) para comparação; trocar o banco do ambiente é decisão sua e não é feita automaticamente.

## 10. Resultados dos testes das ratificações de 30/11/2026

Ver `docs/operations/ETAPA-06-ESTRUTURA-EMPRESARIAL.md` §9 (build 0 erros; unitários e arquitetura 3.846 aprovados; 9 testes novos de integração; 5 mutações detectadas; integração completa 2.361 testes, 2.344 aprovados, 15 ignorados, 2 falhas intermitentes do BL-25 que passam isoladas; frontend 616 aprovados). **A homologação do roteiro G (seção "Ratificações") não foi realizada pelo proprietário.**

## 11. Quinta rodada (01/12/2026): prioridade e vínculo manual de cliente em contexto inativo (DE-E06-022 e DE-E06-023)

**Este roteiro NÃO declara a homologação realizada.** Cada cenário traz **como** demonstrar: 🖥 pela interface · 🔌 pela API (curl/cliente HTTP com o token do usuário) · 🧪 somente por teste automatizado · 🔍 somente por inspeção técnica. Prioridade e vínculo manual **não têm tela** (o painel só exibe a prioridade): **não se criou funcionalidade nova** para torná-los demonstráveis na interface. Sempre dados fictícios do `demo-estrutura`; restaure o cenário depois (seção 9).

| # | Cenário | Como | Esperado |
|---|---|---|---|
| H1 | Alteração autorizada de prioridade em contexto **ativo** (supervisor da fila: `POST /contact-center/items/{id}/priority` com `{priority, requestId}`) | 🔌 🧪 | 200; prioridade nova no item e no histórico; o painel (🖥) passa a mostrar a prioridade e a ordem da fila muda |
| H2 | **Inative** a unidade (ou o setor) do atendimento (🖥 tela de Estrutura) e repita H1 | 🔌 🧪 | **409** com `code = StructureNotOperational` e mensagem explicativa; prioridade e histórico **inalterados**; a consulta do item continua funcionando |
| H3 | Repita H2 pedindo o **mesmo** valor | 🔌 🧪 | também 409 (sem recibo) |
| H4 | **Retire a abrangência** do contexto (setor compartilhado, tela de Abrangência) e repita H1 | 🔌 🧪 | 409; nada alterado |
| H5 | **Reative** o contexto sem fazer mais nada | 🖥 🔌 | a prioridade continua a **anterior** (nada foi reprocessado) |
| H6 | Depois da reativação, repita H1 com um **novo** `requestId` | 🔌 🧪 | 200 (retomada manual) |
| H7 | Atendente **embutido** (FullAttendant ou CustomerOnly) tenta a prioridade | 🔌 🧪 | 403/404 (a rota não existe para a sessão embutida) |
| H8 | Vínculo manual do cliente (sessão embutida FullAttendant do ERP simulado: `POST /contact-center/items/{id}/customer-link`) em contexto **ativo** | 🔌 🧪 | 200; vínculo ativo |
| H9 | Com a unidade/setor **inativos**: criar e remover o vínculo | 🔌 🧪 | **409** `StructureNotOperational`; o vínculo anterior, o histórico e a auditoria ficam **intactos** |
| H10 | Idem com a **abrangência retirada** | 🔌 🧪 | 409; nada gravado |
| H11 | Reativado: o vínculo continua como estava; refazer a ação (nova chamada) | 🔌 🧪 | funciona; nada foi reprocessado |
| H12 | **Preservação das exceções de segurança** com o contexto inativo: revogar as sessões embutidas (`/embedded/connections/{id}/sessions/revoke`), registrar consentimento/opt-out, chamada **assinada** do servidor do ERP (`/embed/v1/customer-links`) | 🔌 🧪 | continuam funcionando (a revogação derruba o token; o vínculo assinado segue o contrato de integração) |
| H13 | Outra organização e outro tenant | 🔌 🧪 | 404/403, sem revelar o estado estrutural |
| H14 | Concorrência (alteração × inativação/abrangência) e identidade `MappedOnly` | 🧪 (não reproduzível à mão) | provados por `PrioridadeEVinculoEmEstruturaInativaApiTests` e `OperacoesDeIdentidadeMapeadaEmbeddedApiTests` |
| H15 | Mensagem de recusa **na interface** | 🔍 | **não existe tela** para prioridade/vínculo: a mensagem (409 `StructureNotOperational`) só aparece na resposta da API; para resposta/assumir/liberar/devolver/transferir/encerrar a interface mostra a mensagem (G8) |

## 12. Sexta rodada (01/12/2026): correção da quinta auditoria

**Continua NÃO declarando a homologação realizada.** Legenda: 🖥 interface · 🔌 API · 🧪 só teste automatizado · 🔍 só inspeção.

**Divergência corrigida (R5-08).** O cenário **G9.4** já pedia **409 `StructureNotOperational`** para assumir, liberar, devolver à IA, transferir, encerrar e responder com o contexto inativo; na implementação anterior assumir, liberar, devolver à IA e transferir respondiam **422 `TargetUnitNotAllowed`**. Agora **todas** devolvem 409 `StructureNotOperational` (provado por teste com status e `code` exatos); item inexistente continua 404 e destino inexistente conserva o próprio código.

| # | Cenário | Como | Esperado |
|---|---|---|---|
| I1 | Mensagem do cliente chega com a unidade **inativa**; reative a unidade | 🔌 🧪 | a mensagem fica **preservada e visível** no atendimento; a IA e o fluxo **não** respondem sozinhos por causa da reativação; uma mensagem **nova** é atendida normalmente |
| I2 | Transferência **pendente** com o destino que perdeu e recuperou a abrangência | 🧪 (não reproduzível à mão) | recusada, sem mudar localização, fila ou histórico; uma nova transferência funciona |
| I3 | Prioridade/vínculo concorrentes com a transferência da mesma conversa | 🧪 (`pg_locks`) | a operação não usa a localização antiga |
| I4 | Vários fluxos antigos de uma unidade inativa e um fluxo legítimo de outra | 🧪 | o legítimo progride; os bloqueados não monopolizam o lote |
| I5 | Prioridade com o **mesmo valor** com a unidade inativa | 🔌 🧪 | 409; nenhum recibo novo |
| I6 | Mensagem marcada na interface | 🔍 | a interface **não** destaca a marca (nenhuma funcionalidade nova); a mensagem aparece no histórico normalmente |

## 13. Sétima rodada (02/12/2026): mensagem aceita durante o bloqueio e mantida no Inbox (R6-01)
Roteiro para a homologação (não realizada). Cenários 🧪 já provados por teste automatizado; o responsável pode repetir 🔌 pela interface e pelo canal de simulação.

| # | Cenário | Prova | Resultado esperado |
|---|---|---|---|
| J1 | Inativar a unidade do canal, enviar uma mensagem do cliente (com o Worker parado ou não), reativar a unidade e deixar o Worker processar | 🧪 🔌 | a mensagem aparece no histórico, **sem** resposta da IA, sem fluxo e sem envio; uma mensagem NOVA depois da reativação é respondida |
| J2 | Mensagem que chega no instante de uma restauração ainda sem commit | 🧪 | preservada e sem resposta automática (marcada no evento) |
| J3 | Inativar e reativar rapidamente a unidade (ou a abrangência) com uma mensagem esperando no Inbox | 🧪 | a mensagem aceita antes do corte não é executada automaticamente |
| J4 | Contexto de outra unidade, durante o bloqueio da primeira | 🧪 | segue normal: a IA responde |
| J5 | O mesmo webhook reenviado pela Meta | 🧪 | uma única linha no Inbox e uma única mensagem |
| J6 | Interface | 🔍 | a marca não é destacada (nenhuma funcionalidade nova); a mensagem fica no histórico; **não há sinal de atenção ao atendente** (BL-57, backlog) |

## 14. Oitava rodada (02/12/2026): contextos afetados e não afetados com uma restauração em curso (R7-01)
Cenários 🧪 já provados por teste automatizado (PostgreSQL real); a homologação funcional não foi realizada.

| # | Cenário | Prova | Resultado esperado |
|---|---|---|---|
| K1 | Restauração (reativação ou abrangência) em curso numa organização; mensagem de outra organização ativa | 🧪 | a de outra organização é respondida normalmente |
| K2 | Restauração de uma unidade em curso; mensagem de outra unidade da mesma organização | 🧪 | a da outra unidade é respondida; a da unidade em restauração fica no histórico sem resposta automática |
| K3 | Restauração desfeita (rollback) | 🧪 | nenhum efeito na estrutura; a mensagem do intervalo fica sem resposta automática (conservador); as demais seguem |
| K4 | Mensagem nova no contexto depois da restauração | 🧪 | respondida normalmente |
| K5 | Sessão transferida para outra localização durante uma restauração em curso | 🧪 | **atualizado na 9.ª rodada (ADR 0044 §20):** a elegibilidade é julgada pelo contexto efetivo da sessão (e pela origem, se a transferência foi posterior à recepção); a restauração de outro contexto não suprime a mensagem (ver §15, L2) |

## 15. Nona rodada e validação final (02/12/2026): evidência da ordem da recepção (R8-01)
**A homologação funcional NÃO foi realizada.** Os cenários de entrada de mensagem **só são verificáveis por teste automatizado**: o número de WhatsApp do demo-estrutura não tem credencial, então a interface não consegue receber mensagem de cliente. Pela interface dá para exercitar as ações de estrutura que alimentam essas regras.

| # | Cenário | Prova | Resultado esperado |
|---|---|---|---|
| L1 | Sessão transferida; restauração de OUTRO contexto em curso quando a mensagem chega | 🧪 `AdmissaoPorEvidenciaDeRecepcaoTests` | a mensagem é elegível (marca = falso) e respondida |
| L2 | Sessão transferida depois da recepção; origem bloqueada na recepção | 🧪 | marcada, sem automação |
| L3 | Alteração real de abrangência; contexto que continua atendido | 🧪 (+ gate em `EvidenciaDeRecepcaoNoGateTests`) | elegível; a época (corte e transação) do contexto contínuo fica intacta; só o que passa a ser atendido ganha corte novo |
| L4 | Contexto bloqueado recebendo mensagem durante restauração real sem commit | 🧪 | fica no histórico sem automação; a mensagem posterior é normal |
| L5 | Rollback da alteração | 🧪 | nada muda; ativo segue ativo, bloqueado segue bloqueado |
| L6 | Desativar e reativar unidade, setor e organização; alterar abrangência de setor | 🖥 (seções A, D e G1) | estados, histórico e fila coerentes (já roteirizado) |

**Estado das suítes na validação final:** ver ETAPA-06 §17: integração completa **2418 aprovados, 0 falhas**, depois da correção da preparação dos testes de L1/L3 (relógio simulado compartilhado).

### Início da homologação (orientações ao proprietário)
- **Ambiente no ar (verificado em 02/12/2026):** interface http://localhost:5173 (empresa `demo-estrutura`), API http://localhost:5155/health, Worker, PostgreSQL 5433, WhatsApp simulado 5198, IA simulada 5199. Os 7 acessos de demonstração entram (seção 0). Dados fictícios preservados.
- **Perfis:** `admin@`, `admin.beta@`, `supervisor@`, `atendente.multi@`, `atendente.restrito@`, `admin.norte@`, `atendente.setor@` (senhas na seção 0).
- **Sequência recomendada:** A (estrutura) → B (usuários) → C (isolamento) → D (desativação e reativação; restaurar no fim) → G1 a G4 → F (interface) → E1 (mapeamentos). Restaure o cenário pela seção 9 ao terminar.
- **Só por teste automatizado:** C8, D7, E2 a E5, B8 e L1 a L5.
