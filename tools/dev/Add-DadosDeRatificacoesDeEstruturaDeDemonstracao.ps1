<#
.SYNOPSIS
    Acrescenta ao tenant demo-estrutura os dados FICTICIOS que a homologacao das ratificacoes de 30/11/2026 (Etapa 06, DE-E06-013 a 016) usa. Repetir e seguro (o que ja existe e reaproveitado; nada e apagado).

.DESCRIPTION
    Cria, se ainda nao existirem:
      - a organizacao "Delta Consultoria" (ativa), para o cenario de organizacao cadastrada depois e para a protecao da ultima organizacao ativa;
      - o setor "Suporte Alfa-Beta (R01)", direto na Alfa, compartilhado de forma SELECIONADA com Alfa e Beta (a Gama fica de fora);
      - o setor "Central Global (R04)", direto na Alfa, com abrangencia "Todas as organizacoes do tenant";
      - o setor "Comercial Beta (R04)", direto na Beta, com abrangencia propria (para o administrador da Beta tentar torna-la global e ser recusado).
    Pre-requisitos: o Api no ar (perfil simulador-ia, porta 5155) e o tenant criado por Novo-TenantDeEstruturaDeDemonstracao.ps1.
    Nao chama WhatsApp, ERP, IA paga nem servico externo. Credenciais exclusivamente ficticias de desenvolvimento.

.EXAMPLE
    .\tools\dev\Add-DadosDeRatificacoesDeEstruturaDeDemonstracao.ps1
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

function Chamar([string]$metodo, [string]$caminho, $corpo = $null) {
    $params = @{ Method = $metodo; Uri = ($Url + $caminho); Headers = $auth }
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

$organizacoes = Lista '/organizations'
$alfa = ($organizacoes | Where-Object { $_.name -eq 'Alfa Laboratorios' } | Select-Object -First 1).id
$beta = ($organizacoes | Where-Object { $_.name -like 'Beta*' } | Select-Object -First 1).id
if (-not $alfa -or -not $beta) { Write-Host 'FALHA: as organizacoes Alfa e Beta nao existem. Rode antes Novo-TenantDeEstruturaDeDemonstracao.ps1.'; exit 1 }

# 1. Organizacao Delta (nova, ativa).
$delta = ($organizacoes | Where-Object { $_.name -eq 'Delta Consultoria' } | Select-Object -First 1)
if (-not $delta) { $delta = Chamar 'Post' '/organizations' @{ name = 'Delta Consultoria' } }
Write-Host ('Organizacao Delta: ' + $delta.id)

# 2. Setores (diretos na organizacao) e abrangencias.
function Setor([string]$org, [string]$nome) {
    $existente = (Lista ('/departments?organizationId=' + $org)) | Where-Object { $_.name -eq $nome } | Select-Object -First 1
    if ($existente) { return $existente }
    return Chamar 'Post' ('/organizations/' + $org + '/departments') @{ name = $nome }
}

$suporte = Setor $alfa 'Suporte Alfa-Beta (R01)'
Chamar 'Put' ('/departments/' + $suporte.id + '/coverage') @{ mode = 'Selected'; targets = @(@{ organizationId = $alfa }, @{ organizationId = $beta }) } | Out-Null
Write-Host ('Setor compartilhado Alfa-Beta: ' + $suporte.id)

$global = Setor $alfa 'Central Global (R04)'
Chamar 'Put' ('/departments/' + $global.id + '/coverage') @{ mode = 'AllTenant' } | Out-Null
Write-Host ('Setor para todas as organizacoes do tenant: ' + $global.id)

$comercial = Setor $beta 'Comercial Beta (R04)'
Write-Host ('Setor proprio da Beta: ' + $comercial.id)

Write-Host 'Pronto. Siga o roteiro da secao "Ratificacoes de 30/11/2026" em docs/operations/HOMOLOGACAO-FUNCIONAL-ETAPA-06.md.'
