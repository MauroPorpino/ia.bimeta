# Homologação funcional da Etapa 07.1 — Gestão de Usuários e Administração Descentralizada

**Data de preparação:** 09/12/2026 (Prompt 21). **Natureza:** roteiro para o proprietário. **A preparação deste roteiro e do ambiente NÃO é homologação aprovada.** A 07.1 continua formalmente aberta até a homologação pelo proprietário e a autorização expressa do commit.

Complementa os cenários HF-01 a HF-05 do [plano detalhado](ETAPA-07-1-PLANO-DETALHADO.md) §13 e §25.6. Duração prevista: **cerca de 30 minutos** (blocos A a G; o bloco H é opcional).

> **Atualização de 09/12/2026 (Prompts 22 e 23):** a homologação assistida pelo implementador foi executada (não substitui a sua) e os ajustes HOM-071-01 a 04 foram aplicados **só no frontend**; o ambiente já serve o novo build (Api e Worker inalterados). Na sua conferência, observe em especial: (1) entrando como `otavio.coleta@hf-grande.local`, o cadastro já vem com **"Unidade Filial Centro · Setor Coleta"** (não a unidade inteira); (2) na auditoria, "Permissões restauradas ao perfil (confirmação)" em vez do código técnico; (3) a coluna **Abrangência** mostra "organização inteira", "1 unidade", "1 setor", "N vínculos" ou "abrangência no detalhe" (informação indisponível); (4) a coluna **Personalizado** muda logo depois de retirar/conceder uma permissão. Dados sintéticos criados nos ajustes: "Paula Teste P23" (pendente, hf-grande) e personalizações já restauradas da Beatriz (hf-media). Ver [PLANO §30](ETAPA-07-1-PLANO-DETALHADO.md).

> **Encerramento (09/12/2026, Prompt 24):** a homologação funcional da 07.1 foi **aprovada expressamente pelo proprietário**, com as ressalvas não impeditivas; a 07.1 está **encerrada**. Este roteiro fica como registro; o ambiente de homologação é descartável.

## 1. Ambiente (isolado e descartável)

| Item | Valor |
|---|---|
| Interface | **http://localhost:5273** |
| Api | http://localhost:5255 (versão validada no Prompt 21; binários copiados, sem recompilar) |
| Worker | processo próprio, mesmo banco |
| Banco | PostgreSQL 17 **próprio** (cluster novo, porta 5434, só 127.0.0.1), banco `iabimeta_homolog071` |
| Pasta | `C:\Projetos\ferramentas\homologacao-etapa07-1\ambiente\` (scripts, logs, dados, `ACESSOS.md`) |
| Preservados | PostgreSQL 5432/5433 (`iabimeta_dev`, `iabimeta_test`), ambientes de demonstração (5155/5173), user-secrets e o worktree: **não tocados** |
| Provedores externos | nenhum: sem chave de IA, sem conta de WhatsApp, sem ERP. Nenhuma chamada paga ou externa é possível |

Comandos (PowerShell, na pasta do ambiente): `.\Iniciar-Ambiente.ps1` (sobe tudo), `.\Status-Ambiente.ps1` (processos e fila de auditoria), `.\Parar-Ambiente.ps1` (para só este ambiente; `-SoWorker` para só o Worker). Para descartar: parar e apagar a pasta.

## 2. Empresas e pessoas fictícias

Senha sintética **única** de todas as pessoas: ver `ACESSOS.md` na pasta do ambiente. Na tela de entrada, digite a **empresa** (slug) indicada.

| Empresa (slug) | Porte | Estrutura | Pessoas (e-mail — perfil — situação) |
|---|---|---|---|
| `hf-pequena` | pequena | 1 organização (Padaria Pão Dourado, unidade Loja); limite 5, **3 vagas livres** | `admin@hf-pequena.local` — administradora; `caio@hf-pequena.local` — Atendente |
| `hf-media` | média | 2 organizações: Clínica Aurora (Matriz) e Laboratório Boreal (Sede Boreal); **vagas cheias** (limite = uso) | `admin@hf-media.local` — administradora do tenant; `bruno.boreal@hf-media.local` — administrador **só do Laboratório Boreal**; `sabrina@` — Supervisora (Aurora); `carla@` — Atendente **ativa** (Aurora); `pedro@` — **pendente** de primeiro acesso (Aurora); `ivo@` — **inativo** (Aurora); `beatriz@` — Atendente (Boreal) |
| `hf-grande` | grande | 3 organizações: Horizonte Saúde (Matriz, Filial Centro, Filial Norte; setores Coleta, Recepção, Central de Laudos; **Atendimento Compartilhado** com as três), Horizonte Diagnósticos (Unidade Sul), Horizonte Serviços (setor Financeiro); limite 30 | `admin@hf-grande.local` — administrador geral; `nadia.norte@` — administradora **restrita à Filial Norte**; `otavio.coleta@` — administrador **restrito ao setor Coleta da Filial Centro**; `diana.diag@` — administradora só da Diagnósticos; `sergio@` — Supervisor; `rita.norte@`, `sonia.coleta@`, `marta@` — Atendentes com vínculos |

(Os e-mails abreviados terminam no domínio da própria empresa, por exemplo `carla@hf-media.local`.)

## 3. Roteiro (marque OK / NOK / Observação)

### A. Cadastro simplificado e primeiro acesso — empresa pequena (HF-01) · ~5 min
1. Entre em `hf-pequena` como `admin@hf-pequena.local`. Abra **Configurações → Usuários**.
2. **Cadastrar usuário**: digite um e-mail novo (ex.: `nina@hf-pequena.local`). Esperado: o sistema informa que não há cadastro e oferece o cadastro simplificado (nome e perfil); a **organização é preenchida automaticamente** (há uma só); unidade e setor são opcionais; "Avançado" fica recolhido.
3. Escolha o perfil **Atendente** e cadastre. Esperado: aparece o **token de primeiro acesso** (mostrado uma vez) e a pessoa fica **Pendente**; o painel de vagas passa a 3 usadas / 2 livres.
4. Saia. Na tela de entrada, clique em **"Esqueci a senha (tenho um token)"**, informe `hf-pequena`, o e-mail e o token, e defina a senha (é o primeiro acesso). Entre como a nova pessoa. Esperado: ela entra e **não vê** a área de usuários (perfil Atendente).

### B. Perfis, permissões e administração descentralizada — empresa grande (HF-02, HF-03) · ~7 min
5. Entre em `hf-grande` como `nadia.norte@hf-grande.local` (restrita à Filial Norte). **Cadastrar usuário** com e-mail novo. Esperado: a organização Horizonte Saúde é a única oferecida; **os vínculos são obrigatórios** e só a **Filial Norte** (e o que estiver nela) é oferecida; perfis acima da autoridade dela não aparecem ou são recusados. Cadastre com a Filial Norte.
6. Ainda como Nadia, abra a ficha de `marta@` (Matriz) se ela aparecer na lista: esperado **não poder** alterá-la (fora da abrangência). Tente dar a **si mesma** um perfil ou permissão maior: esperado **recusa** (autopromoção negada).
7. Entre como `otavio.coleta@hf-grande.local` (restrito ao setor Coleta da Filial Centro) e repita o cadastro: esperado só o setor **Coleta (Filial Centro)** como vínculo possível.
8. Entre como `admin@hf-grande.local`. Abra a ficha de `rita.norte@` → **Vínculos e perfil**: confira perfis por organização, unidades/setores e a **abrangência**. Em **Permissões individuais**, restrinja uma permissão com motivo do catálogo e depois **Restaurar permissões do perfil**.

### C. Associação de pessoa existente a outra organização e licenças — empresa média (HF-04) · ~6 min
9. Entre em `hf-media` como `bruno.boreal@hf-media.local` (administra só o Laboratório Boreal). Em **Configurações → Usuários**, o painel "Uso de usuários" mostra **Vagas disponíveis 0** e o aviso "Sem vagas disponíveis".
10. **Cadastrar usuário** e digite um e-mail **novo**: esperado **recusa por vagas esgotadas** (não cadastra).
11. **Cadastrar usuário** com `carla@hf-media.local` (ativa, só da Aurora e que Bruno **não** vê na lista). Esperado: a pessoa é localizada **só pelo e-mail completo** (e-mail parcial é recusado), aparece o nome e a opção de **associar**; escolha o perfil, motivo e confirme. O resumo diz que **não consome nova vaga** e que os acessos anteriores e a situação não mudam. Esperado: associação concluída e **vagas usadas inalteradas**.
12. Repita com `pedro@hf-media.local` (pendente) e `ivo@hf-media.local` (inativo): esperado **"não elegível"**, sem dizer o motivo exato, e nada alterado. Com `beatriz@hf-media.local` (já do Boreal): esperado **"já tem acesso"**.
13. Entre como `admin@hf-media.local`: a Carla aparece com **duas organizações** (Aurora e Boreal), mesma pessoa, mesma senha.

### D. Disponibilidade das ações conforme a situação cadastral · ~3 min
14. Como `admin@hf-media.local`, abra as fichas de **Pedro** (pendente), **Ivo** (inativo) e **Carla** (ativa). Esperado: "Vincular a outra organização" **só para a ativa**, com a explicação "Só pessoas ativas podem ser associadas a outra organização" para as demais; para o pendente: emitir/substituir token e cancelar a admissão; para o inativo: reativar.

### E. Revogação de sessões, desativação e reativação (HF-05) · ~4 min
15. Abra uma janela anônima e entre como `carla@hf-media.local`. Na janela do administrador, na ficha da Carla, **revogue as sessões** (motivo opcional). Esperado: na janela anônima a próxima ação exige nova entrada.
16. **Desative** a Carla com motivo do catálogo (ex.: "Afastamento temporário"). Esperado: confirmação com motivo obrigatório; ela não entra mais. **Reative**: volta a entrar; vagas coerentes.
17. Na `hf-grande`, como `admin@`, remova o **último vínculo restritivo** de `sonia.coleta@`: esperado aviso explícito de que a abrangência passa à organização inteira e confirmação com motivo. Como `nadia.norte@`, tente revogar o acesso de alguém fora da Filial Norte: esperado **recusa**.

### F. Auditoria e motivos · ~3 min
18. Como administrador do tenant (`admin@hf-media.local` ou `admin@hf-grande.local`), abra **Auditoria de usuários**. Esperado: as operações feitas acima (cadastro, associação — rótulos de localização e de associação —, desativação, reativação, revogação de sessões, retirada de vínculo) com **data e hora, responsável, usuário relacionado, resultado e motivo oficial** (ou "Sem motivo registrado"). Nenhum e-mail ou texto livre exibido como motivo.
19. Como `bruno.boreal@` (sem `AuditRead`): esperado **sem acesso** à auditoria.

### G. Telas de tamanhos diferentes · ~2 min
20. Com a lista de usuários, a ficha e um diálogo abertos, reduza a janela (ou use o modo responsivo do navegador) para **~1440, ~1024, ~800 e ~390 px**. Esperado: sem rolagem horizontal da página; lista e auditoria em **cartões** nas larguras menores; botões e "Sair" visíveis; textos e e-mails longos quebrando linha.

### H. (Opcional) Worker e entrega dos eventos · ~3 min
21. `.\Status-Ambiente.ps1`: "Auditoria pendente de entrega: 0" com o Worker no ar.
22. `.\Parar-Ambiente.ps1 -SoWorker`; faça uma operação (ex.: reativar alguém). `.\Status-Ambiente.ps1` mostra **1 ou mais pendentes** e o evento **ainda não aparece** na Auditoria. `.\Iniciar-Ambiente.ps1` (religa só o Worker): em segundos a fila volta a 0 e o evento **aparece**, sem duplicar.

## 4. Registro do resultado

Para cada passo: OK, NOK (com o que apareceu) ou observação. Um NOK não autoriza correção automática: volta ao ChatGPT para análise e à autorização do proprietário.

## 5. Limites conhecidos (não são defeitos desta homologação)

- **BL-64:** o limite de consultas de localização (20/min por pessoa) é **em memória e por instância**; o ambiente tem uma instância.
- **Referência de associação:** **assinada (HMAC-SHA256), não cifrada**, validade de 10 min; neste ambiente a chave `Identity:AssociationReferenceKey` é configurada por variável de ambiente, como exige a implantação com várias instâncias.
- Associação de pessoa **pendente** de primeiro acesso não é permitida (decisão não tomada); operações do **operador da plataforma** ficam fora deste roteiro (Alternativa A).
- Na carga, o passo "IA do tenant" do `provision` é recusado (modelo fora do catálogo): esperado; sem IA nem chave, nenhuma chamada externa.
- O ambiente roda o Api em modo **Development** (migrations automáticas, rotas de desenvolvimento) com os tenants de exemplo `demo-a`/`demo-b` do seed, que não fazem parte do roteiro.
- Ressalvas preservadas e fora do escopo: Sender, mídia, Embedded, pgvector e Ollama; filas, licenciamento comercial e distribuição (07.2 em diante).
