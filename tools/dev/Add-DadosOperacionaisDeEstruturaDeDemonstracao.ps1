<#
.SYNOPSIS
    Acrescenta ao tenant demo-estrutura os DADOS OPERACIONAIS que a homologacao funcional da Etapa 06 usa: um numero de WhatsApp SIMULADO (so o cadastro, sem credencial: nada sai), conversas de clientes FICTICIOS em unidades e
    setores diferentes, os itens delas na fila de atendimento humano, e um fluxo com ativacoes por unidade. Repetir e seguro (o que ja existe e reaproveitado).

.DESCRIPTION
    Pre-requisitos: o Api no ar (perfil simulador-ia, porta 5155) e o tenant criado por Novo-TenantDeEstruturaDeDemonstracao.ps1.
    Usa o simulador de DESENVOLVIMENTO (/simulator/inbound, cabecalho X-Dev-Tenant): nenhuma chamada a WhatsApp, a ERP, a IA paga ou a qualquer servico externo. Credenciais exclusivamente ficticias.
    Nao cria conversa em unidade INATIVA (a Filial Encerrada fica sem atendimento de proposito).

.EXAMPLE
    .\tools\dev\Add-DadosOperacionaisDeEstruturaDeDemonstracao.ps1
#>
[CmdletBinding()]
param(
    [string]$Url = 'http://localhost:5155',
    [string]$Tenant = 'demo-estrutura',
    [string]$SenhaDoAdministrador = 'DevLocal-AdminEstrutura-2026!'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$corpoLogin = ConvertTo-Json -InputObject @{ tenant = $Tenant; email = 'admin@demo-estrutura.local'; password = $SenhaDoAdministrador } -Compress
try { $login = Invoke-RestMethod -Method Post -Uri ($Url + '/auth/login') -ContentType 'application/json' -Body $corpoLogin }
catch { Write-Host 'FALHA: nao consegui entrar como o administrador. O Api esta no ar em' $Url '? O tenant demo-estrutura existe?'; exit 1 }
$auth = @{ Authorization = ('Bearer ' + $login.token) }
$dev = @{ 'X-Dev-Tenant' = $Tenant }

function Chamar([string]$metodo, [string]$caminho, $corpo = $null, [hashtable]$cabecalhos = $auth) {
    $params = @{ Method = $metodo; Uri = ($Url + $caminho); Headers = $cabecalhos }
    if ($null -ne $corpo) { $params.ContentType = 'application/json'; $params.Body = (ConvertTo-Json -InputObject $corpo -Compress -Depth 8) }
    try { return Invoke-RestMethod @params }
    catch {
        $codigo = $null
        if ($_.Exception.Response) { $codigo = [int]$_.Exception.Response.StatusCode }
        if ($codigo -eq 409) { return $null }   # ja existe: repetir e seguro
        Write-Host ('FALHA em ' + $metodo + ' ' + $caminho + ' (HTTP ' + $codigo + ')')
        throw
    }
}

function Lista([string]$caminho) { return @(Chamar 'Get' $caminho | ForEach-Object { $_ }) }

# Estrutura existente.
$alfa = ((Lista '/organizations') | Where-Object { $_.name -eq 'Alfa Laboratorios' } | Select-Object -First 1).id
if (-not $alfa) { Write-Host 'FALHA: a organizacao Alfa Laboratorios nao existe. Rode antes Novo-TenantDeEstruturaDeDemonstracao.ps1.'; exit 1 }
$unidades = (Lista ('/organizations/' + $alfa + '/business-units'))
function Unidade([string]$nome) { return ($unidades | Where-Object { $_.name -eq $nome } | Select-Object -First 1).id }
$matriz = Unidade 'Matriz'; $centro = Unidade 'Filial Centro'; $norte = Unidade 'Filial Norte'
$coletaCentro = ((Lista ('/business-units/' + $centro + '/departments')) | Where-Object { $_.name -eq 'Coleta' } | Select-Object -First 1).id
$coletaNorte = ((Lista ('/business-units/' + $norte + '/departments')) | Where-Object { $_.name -eq 'Coleta' } | Select-Object -First 1).id
$fila = ((Lista '/contact-center/queues') | Select-Object -First 1).id
if (-not $fila) { Write-Host 'FALHA: o tenant nao tem fila de atendimento humano.'; exit 1 }

# 1. Numero de WhatsApp SIMULADO (so o cadastro, sem credencial), autorizado para as tres unidades da Alfa.
$conta = (Lista '/channels/accounts') | Where-Object { $_.name -eq 'Conta WhatsApp Demo Estrutura' } | Select-Object -First 1
if (-not $conta) { $conta = Chamar 'Post' '/channels/accounts' @{ organizationId = $alfa; provider = 'WhatsAppCloud'; providerAccountId = 'waba-demo-estrutura'; name = 'Conta WhatsApp Demo Estrutura' } }
$instancia = (Lista '/channels/instances') | Where-Object { $_.name -eq 'Numero Demo Estrutura' } | Select-Object -First 1
if (-not $instancia) { $instancia = Chamar 'Post' '/channels/instances' @{ accountId = $conta.id; name = 'Numero Demo Estrutura'; phoneNumberId = 'pn-demo-estrutura'; displayPhoneNumber = '+55 11 3000-1000' } }
foreach ($u in @($matriz, $centro, $norte)) { Chamar 'Put' ('/channels/instances/' + $instancia.id + '/authorized-units/' + $u) | Out-Null }
Chamar 'Put' ('/channels/instances/' + $instancia.id + '/defaults') @{ defaultBusinessUnitId = $matriz } | Out-Null
Chamar 'Post' ('/channels/instances/' + $instancia.id + '/activate') | Out-Null
Write-Host ('Numero simulado: ' + $instancia.id)

# 1b. Os atendentes e o administrador restrito participam da fila de atendimento humano (papel Atendente): sem isso a tela de atendimento deles ficaria vazia por falta de participacao, e nao por causa do vinculo.
foreach ($email in @('atendente.multi@demo-estrutura.local', 'atendente.restrito@demo-estrutura.local', 'atendente.setor@demo-estrutura.local')) {
    $pagina = Invoke-RestMethod -Method Get -Uri ($Url + '/users?search=' + [uri]::EscapeDataString($email)) -Headers $auth
    $usuario = @($pagina.items | Where-Object { $_.email -eq $email }) | Select-Object -First 1
    if ($usuario) { Chamar 'Put' ('/contact-center/queues/' + $fila + '/members/' + $usuario.id) @{ role = 'Agent' } | Out-Null }
}

# 2. Conversas de clientes FICTICIOS, cada uma numa unidade/setor, em modo humano, e o item na fila.
$conversas = @(
    @{ ref = '5511999993001'; nome = 'Cliente Centro Coleta';   unidade = $centro; setor = $coletaCentro; texto = 'Preciso agendar uma coleta na Filial Centro' },
    @{ ref = '5511999993002'; nome = 'Cliente Centro Balcao';   unidade = $centro; setor = $null;         texto = 'Quero o resultado do exame (Filial Centro)' },
    @{ ref = '5511999993003'; nome = 'Cliente Norte Coleta';    unidade = $norte;  setor = $coletaNorte;  texto = 'Qual o horario da coleta na Filial Norte?' },
    @{ ref = '5511999993004'; nome = 'Cliente Norte Balcao';    unidade = $norte;  setor = $null;         texto = 'Preciso de uma segunda via (Filial Norte)' },
    @{ ref = '5511999993005'; nome = 'Cliente Matriz';          unidade = $matriz; setor = $null;         texto = 'Pergunta para a Matriz' }
)
foreach ($c in $conversas) {
    $corpo = @{ channelInstanceId = $instancia.id; contactRef = $c.ref; contactName = $c.nome; organizationId = $alfa; businessUnitId = $c.unidade; text = $c.texto; initialHandlingMode = 'HumanAssisted' }
    if ($c.setor) { $corpo.departmentId = $c.setor }
    $entrada = Chamar 'Post' '/simulator/inbound' $corpo $dev
    Chamar 'Post' '/contact-center/handoffs' @{ sessionId = $entrada.sessionId; queueId = $fila; requestId = [guid]::NewGuid().ToString(); reason = 'demonstracao-homologacao' } | Out-Null
    Write-Host ('Conversa: ' + $c.nome + ' (sessao ' + $entrada.sessionId + ')')
}

# 3. Um fluxo simples e duas ativacoes, UMA POR UNIDADE (Filial Centro e Filial Norte), desligadas.
$grafo = @{
    schemaVersion = 1; start = 'ola'
    nodes = @(
        @{ id = 'ola'; type = 'message'; config = @{ text = 'Ola! Este e o fluxo de demonstracao da estrutura.' } },
        @{ id = 'fim'; type = 'end'; config = @{} }
    )
    edges = @(@{ from = 'ola'; port = 'next'; to = 'fim' })
    variables = @()
}
$definicoes = (Lista '/workflows/definitions')
if (-not ($definicoes | Where-Object { $_.key -eq 'demo-estrutura' })) {
    $salvo = Chamar 'Post' '/workflows/definitions' @{ organizationId = $alfa; key = 'demo-estrutura'; name = 'Fluxo de demonstracao da estrutura'; description = 'Fluxo sintetico para a homologacao'; graph = $grafo }
    if ($salvo.problems -and @($salvo.problems).Count -gt 0) { Write-Host ('AVISO: o fluxo tem problemas de validacao: ' + (ConvertTo-Json -InputObject $salvo.problems -Compress)) }
    else { Chamar 'Post' ('/workflows/definitions/' + $salvo.workflow.id + '/publish') | Out-Null }
}
$ativacoes = (Lista '/workflows/activations')
foreach ($u in @(@{ id = $centro; nome = 'Filial Centro' }, @{ id = $norte; nome = 'Filial Norte' })) {
    if (-not ($ativacoes | Where-Object { $_.businessUnitId -eq $u.id -and $_.workflowKey -eq 'demo-estrutura' })) {
        Chamar 'Post' '/workflows/activations' @{ organizationId = $alfa; businessUnitId = $u.id; channelInstanceId = $instancia.id; workflowKey = 'demo-estrutura'; priority = 0; rolloutPercent = 100; onFailure = 'Agent' } | Out-Null
        Write-Host ('Ativacao do fluxo na unidade: ' + $u.nome + ' (desligada)')
    }
}

Write-Host ''
Write-Host 'Pronto. Dados operacionais do demo-estrutura: numero simulado, 5 conversas (Centro/Coleta, Centro, Norte/Coleta, Norte, Matriz) na fila e o fluxo com ativacoes por unidade.'
