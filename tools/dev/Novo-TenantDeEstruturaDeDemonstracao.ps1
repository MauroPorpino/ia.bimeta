<#
.SYNOPSIS
    Cria a empresa SINTETICA "demo-estrutura" para voce validar a Etapa 06 (estrutura empresarial) pela interface:
    3 organizacoes, varias unidades, setores exclusivos/centralizado/compartilhado, estrutura inativa, usuarios com
    vinculos e mapeamentos externos ficticios.

.DESCRIPTION
    Nao toca em nenhuma empresa existente (demo-ia, demo-usuarios, demo-provedores...). Repetir e seguro: o que ja existe e mantido.
    O Api precisa estar no ar (perfil simulador-ia, porta 5155). As senhas sao SINTETICAS e so valem neste banco de desenvolvimento.

      Organizacoes : Alfa Laboratorios (Matriz + 3 filiais), Beta Distribuidora (2 unidades), Gama Servicos (simples, sem unidades)
      Setores      : exclusivos de unidade (Coleta na Filial Centro e na Filial Norte), direto na organizacao (Financeiro na Gama),
                     centralizado (Central de Resultados, AllOrganization), compartilhado entre as tres organizacoes (Atendimento Compartilhado)
      Inativa      : Filial Encerrada (Alfa), com um setor dentro
      Usuarios     : administrador geral, administrador da Beta, supervisor, atendente com acesso a varias estruturas e atendente restrito
      Mapeamentos  : conexao Embedded ficticia (Alfa) com codigos externos de organizacao, unidade e setor

.EXAMPLE
    .\tools\dev\Novo-TenantDeEstruturaDeDemonstracao.ps1
#>
[CmdletBinding()]
param(
    [string]$Url = 'http://localhost:5155',
    [string]$Tenant = 'demo-estrutura',
    [string]$SenhaDoAdministrador = 'DevLocal-AdminEstrutura-2026!',
    [string]$SenhaDoAdminDaBeta = 'DevLocal-AdminBeta-2026!',
    [string]$SenhaDoSupervisor = 'DevLocal-SupEstrutura-2026!',
    [string]$SenhaDoAtendenteMulti = 'DevLocal-AtendMulti-2026!',
    [string]$SenhaDoAtendenteRestrito = 'DevLocal-AtendRestrito-2026!',
    [string]$SenhaDoAdminDaNorte = 'DevLocal-AdminNorte-2026!',
    [string]$SenhaDoAtendenteDoSetor = 'DevLocal-AtendSetor-2026!'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$raiz = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$emailAdmin = 'admin@demo-estrutura.local'

# 1. A empresa (tenant, administrador geral, organizacao Alfa com a unidade Matriz e a fila) pelo comando provision.
$env:DEMO_ESTRUTURA_SENHA_ADMIN = $SenhaDoAdministrador
& (Join-Path $raiz 'tools\ops\Novo-Tenant.ps1') -Arquivo (Join-Path $raiz 'tools\dev\empresa-estrutura-demo.json')
if ($LASTEXITCODE -ne 0) { Write-Host 'FALHA: o provisionamento da empresa nao terminou. Veja a saida acima.'; exit 1 }

$corpoLogin = ConvertTo-Json -InputObject @{ tenant = $Tenant; email = $emailAdmin; password = $SenhaDoAdministrador } -Compress
try { $login = Invoke-RestMethod -Method Post -Uri ($Url + '/auth/login') -ContentType 'application/json' -Body $corpoLogin }
catch { Write-Host 'FALHA: nao consegui entrar como o administrador. O Api esta no ar em' $Url '?'; exit 1 }
$auth = @{ Authorization = ('Bearer ' + $login.token) }

function Chamar([string]$metodo, [string]$caminho, $corpo = $null) {
    $json = $null
    if ($null -ne $corpo) { $json = ConvertTo-Json -InputObject $corpo -Compress -Depth 6 }
    try {
        if ($null -ne $json) { return Invoke-RestMethod -Method $metodo -Uri ($Url + $caminho) -Headers $auth -ContentType 'application/json' -Body $json }
        return Invoke-RestMethod -Method $metodo -Uri ($Url + $caminho) -Headers $auth
    } catch {
        $codigo = $null
        if ($_.Exception.Response) { $codigo = [int]$_.Exception.Response.StatusCode }
        if ($codigo -eq 409) { return $null }   # ja existe: repetir e seguro
        throw
    }
}

# 2. Organizacoes.
$organizacoes = @(Chamar 'Get' '/organizations' | ForEach-Object { $_ })
$alfa = ($organizacoes | Where-Object { $_.name -eq 'Alfa Laboratorios' } | Select-Object -First 1).id
Chamar 'Put' ('/organizations/' + $alfa) @{ name = 'Alfa Laboratorios'; legalName = 'Alfa Laboratorios Clinicos Ltda'; taxId = '11222333000181'; country = 'BR'; timeZone = 'America/Sao_Paulo'; email = 'contato@alfa.exemplo.com.br' } | Out-Null

function Garantir-Organizacao([string]$nome, $corpo) {
    $lista = @(Chamar 'Get' '/organizations' | ForEach-Object { $_ })
    $existente = $lista | Where-Object { $_.name -eq $nome } | Select-Object -First 1
    if ($existente) { return $existente.id }
    return (Chamar 'Post' '/organizations' $corpo).id
}
$beta = Garantir-Organizacao 'Beta Distribuidora' @{ name = 'Beta Distribuidora'; legalName = 'Beta Distribuidora de Insumos SA'; country = 'BR'; timeZone = 'America/Manaus' }
$gama = Garantir-Organizacao 'Gama Servicos' @{ name = 'Gama Servicos'; country = 'BR'; timeZone = 'America/Sao_Paulo' }

# 3. Unidades.
function Garantir-Unidade([string]$org, [string]$nome, [string]$tipo) {
    $lista = @(Chamar 'Get' ('/organizations/' + $org + '/business-units') | ForEach-Object { $_ })
    $existente = $lista | Where-Object { $_.name -eq $nome } | Select-Object -First 1
    if ($existente) { return $existente.id }
    return (Chamar 'Post' ('/organizations/' + $org + '/business-units') @{ name = $nome; kind = $tipo }).id
}
$centro = Garantir-Unidade $alfa 'Filial Centro' 'Branch'
$norte = Garantir-Unidade $alfa 'Filial Norte' 'Branch'
$encerrada = Garantir-Unidade $alfa 'Filial Encerrada' 'Branch'
$lojaSul = Garantir-Unidade $beta 'Loja Sul' 'Store'
$cd = Garantir-Unidade $beta 'Centro de Distribuicao' 'DistributionCenter'

# 4. Setores.
function Garantir-Setor([string]$rota, [string]$listagem, [string]$nome) {
    $lista = @(Chamar 'Get' $listagem | ForEach-Object { $_ })
    $existente = $lista | Where-Object { $_.name -eq $nome } | Select-Object -First 1
    if ($existente) { return $existente.id }
    return (Chamar 'Post' $rota @{ name = $nome }).id
}
$coletaCentro = Garantir-Setor ('/business-units/' + $centro + '/departments') ('/business-units/' + $centro + '/departments') 'Coleta'
$coletaNorte = Garantir-Setor ('/business-units/' + $norte + '/departments') ('/business-units/' + $norte + '/departments') 'Coleta'
$antigo = Garantir-Setor ('/business-units/' + $encerrada + '/departments') ('/business-units/' + $encerrada + '/departments') 'Setor Antigo'
$vendas = Garantir-Setor ('/business-units/' + $lojaSul + '/departments') ('/business-units/' + $lojaSul + '/departments') 'Vendas'
$financeiro = Garantir-Setor ('/organizations/' + $gama + '/departments') ('/organizations/' + $gama + '/departments?directOnly=true') 'Financeiro'
$central = Garantir-Setor ('/organizations/' + $alfa + '/departments') ('/organizations/' + $alfa + '/departments?directOnly=true') 'Central de Resultados'
$compartilhado = Garantir-Setor ('/organizations/' + $alfa + '/departments') ('/organizations/' + $alfa + '/departments?directOnly=true') 'Atendimento Compartilhado'

# Abrangencia: centralizado atende todas as unidades da Alfa; compartilhado atende as tres organizacoes.
Chamar 'Put' ('/departments/' + $central + '/coverage') @{ mode = 'AllOrganization' } | Out-Null
Chamar 'Put' ('/departments/' + $compartilhado + '/coverage') @{ mode = 'Selected'; targets = @(@{ organizationId = $alfa }, @{ organizationId = $beta }, @{ organizationId = $gama }) } | Out-Null

# 5. Estrutura inativa (a Filial Encerrada e seu setor ficam bloqueados; a situacao cadastral do setor continua ativa).
$u = Chamar 'Get' ('/business-units/' + $encerrada)
if ($u.isActive) { Chamar 'Post' ('/business-units/' + $encerrada + '/status') @{ active = $false; reason = 'Filial encerrada para a demonstracao'; confirmed = $true } | Out-Null }

# 6. Usuarios (mesmo caminho da interface: admissao com token e primeiro acesso).
function Garantir-Usuario([string]$org, [string]$email, [string]$nome, [string]$papel, [string]$senha) {
    $pagina = Invoke-RestMethod -Method Get -Uri ($Url + '/users?search=' + [uri]::EscapeDataString($email)) -Headers $auth
    $existente = @($pagina.items | Where-Object { $_.email -eq $email })
    if ($existente.Count -gt 0) { Write-Host ('Ja existia: ' + $email); return $existente[0].id }
    $admitido = Chamar 'Post' ('/organizations/' + $org + '/users/admissions') @{ email = $email; displayName = $nome; role = $papel }
    $resgate = ConvertTo-Json -InputObject @{ tenant = $Tenant; email = $email; token = $admitido.token; newPassword = $senha } -Compress
    Invoke-RestMethod -Method Post -Uri ($Url + '/auth/password-reset/redeem') -ContentType 'application/json' -Body $resgate | Out-Null
    Write-Host ('Criado: ' + $email + ' (' + $papel + ')')
    return $admitido.user.id
}
$adminBeta = Garantir-Usuario $beta 'admin.beta@demo-estrutura.local' 'Bruno Administrador da Beta' 'OrganizationAdmin' $SenhaDoAdminDaBeta
$supervisor = Garantir-Usuario $alfa 'supervisor@demo-estrutura.local' 'Sergio Supervisor' 'Manager' $SenhaDoSupervisor
$multi = Garantir-Usuario $alfa 'atendente.multi@demo-estrutura.local' 'Marta Atendente Multipla' 'Attendant' $SenhaDoAtendenteMulti
$restrito = Garantir-Usuario $alfa 'atendente.restrito@demo-estrutura.local' 'Rita Atendente Restrita' 'Attendant' $SenhaDoAtendenteRestrito
$adminNorte = Garantir-Usuario $alfa 'admin.norte@demo-estrutura.local' 'Nelson Administrador da Filial Norte' 'OrganizationAdmin' $SenhaDoAdminDaNorte
$doSetor = Garantir-Usuario $alfa 'atendente.setor@demo-estrutura.local' 'Sonia Atendente da Coleta' 'Attendant' $SenhaDoAtendenteDoSetor

# A atendente multipla tambem tem perfil na Beta (um usuario, uma licenca, perfis por organizacao) e vinculos a varias estruturas.
Chamar 'Put' ('/organizations/' + $beta + '/users/' + $multi + '/role') @{ role = 'Attendant' } | Out-Null
Chamar 'Post' ('/users/' + $multi + '/structure-links') @{ organizationId = $alfa; businessUnitId = $centro } | Out-Null
Chamar 'Post' ('/users/' + $multi + '/structure-links') @{ organizationId = $alfa; businessUnitId = $norte } | Out-Null
Chamar 'Post' ('/users/' + $multi + '/structure-links') @{ organizationId = $beta; businessUnitId = $lojaSul } | Out-Null
# A atendente restrita so alcanca a Filial Norte.
Chamar 'Post' ('/users/' + $restrito + '/structure-links') @{ organizationId = $alfa; businessUnitId = $norte } | Out-Null
# Administrador restrito (Etapa 06, E06-01): administra so a Filial Norte da Alfa; nao altera a organizacao nem as outras unidades.
Chamar 'Post' ('/users/' + $adminNorte + '/structure-links') @{ organizationId = $alfa; businessUnitId = $norte } | Out-Null
# Atendente restrita a UM SETOR (E06-02): so a Coleta da Filial Centro, nao a unidade inteira.
Chamar 'Post' ('/users/' + $doSetor + '/structure-links') @{ organizationId = $alfa; businessUnitId = $centro; departmentId = $coletaCentro } | Out-Null

# 7. Mapeamentos externos ficticios (conexao Embedded da Alfa).
$conexoes = @(Chamar 'Get' '/embedded/connections' | ForEach-Object { $_ })
$conexao = $conexoes | Where-Object { $_.name -eq 'ERP Ficticio Alfa' } | Select-Object -First 1
if (-not $conexao) {
    $conexao = Chamar 'Post' '/embedded/connections' @{ organizationId = $alfa; name = 'ERP Ficticio Alfa'; mode = 'FullAttendant'; provisioning = 'MappedOnly'; allowedOrigins = @('https://erp.exemplo.com'); allowStartConversation = $false }
}
$rotaMap = '/embedded/connections/' + $conexao.id + '/structure-mappings'
Chamar 'Post' $rotaMap @{ kind = 'Organization'; externalCode = '0001'; organizationId = $alfa } | Out-Null
Chamar 'Post' $rotaMap @{ kind = 'BusinessUnit'; externalCode = '00123'; businessUnitId = $centro } | Out-Null
Chamar 'Post' $rotaMap @{ kind = 'BusinessUnit'; externalCode = '00124'; businessUnitId = $norte } | Out-Null
Chamar 'Post' $rotaMap @{ kind = 'Department'; externalCode = 'SET-COLETA-CENTRO'; departmentId = $coletaCentro } | Out-Null

Write-Host ''
Write-Host 'Pronto. Empresa demo-estrutura (3 organizacoes, unidades, setores, vinculos e mapeamentos ficticios).'
Write-Host ('  Administrador geral    : ' + $emailAdmin + ' / ' + $SenhaDoAdministrador)
Write-Host ('  Administrador da Beta  : admin.beta@demo-estrutura.local / ' + $SenhaDoAdminDaBeta)
Write-Host ('  Supervisor (Alfa)      : supervisor@demo-estrutura.local / ' + $SenhaDoSupervisor)
Write-Host ('  Atendente multipla     : atendente.multi@demo-estrutura.local / ' + $SenhaDoAtendenteMulti + '  (Alfa e Beta; vinculos: Filial Centro, Filial Norte, Loja Sul)')
Write-Host ('  Atendente restrita     : atendente.restrito@demo-estrutura.local / ' + $SenhaDoAtendenteRestrito + '  (Alfa; so Filial Norte)')
Write-Host ('  Administrador restrito : admin.norte@demo-estrutura.local / ' + $SenhaDoAdminDaNorte + '  (Alfa; administra so a Filial Norte)')
Write-Host ('  Atendente de um setor  : atendente.setor@demo-estrutura.local / ' + $SenhaDoAtendenteDoSetor + '  (Alfa; so a Coleta da Filial Centro)')
Write-Host 'Interface: http://localhost:5173 (empresa demo-estrutura). Roteiro: docs\operations\ETAPA-06-ESTRUTURA-EMPRESARIAL.md.'
