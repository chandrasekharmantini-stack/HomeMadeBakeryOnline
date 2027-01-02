<#
.SYNOPSIS
Provisions the Azure resources for Homemade Bakery and wires GitHub Actions deployment (one-time setup).

.DESCRIPTION
Requires `az login` to the target subscription. Creates the resource group, deploys infra/main.bicep,
creates an Entra app registration with a GitHub OIDC federated credential, and prints (or, when the
GitHub CLI is authenticated, sets) the secrets and variable used by .github/workflows/deploy.yml.
#>
[CmdletBinding()]
param(
    [string]$ResourceGroup = 'rg-homemadebakery',
    [string]$Location = 'centralindia',
    [string]$Repository = 'chandrasekharmantini-stack/HomeMadeBakeryOnline',
    [Parameter(Mandatory)][string]$AdminEmail,
    [Parameter(Mandatory)][securestring]$EmailPassword,
    [Parameter(Mandatory)][securestring]$AdminSeedPassword
)

$ErrorActionPreference = 'Stop'

function New-RandomSecret([int]$Length) {
    $chars = (48..57) + (65..90) + (97..122)
    -join (1..$Length | ForEach-Object { [char]($chars | Get-Random) })
}

function ConvertTo-PlainText([securestring]$Value) {
    [System.Net.NetworkCredential]::new('', $Value).Password
}

$account = az account show | ConvertFrom-Json
Write-Host "Deploying to subscription '$($account.name)' ($($account.id))"

az group create --name $ResourceGroup --location $Location | Out-Null

$sqlPassword = "Aa1!$(New-RandomSecret 20)"
$jwtKey = New-RandomSecret 64

$deployment = az deployment group create `
    --resource-group $ResourceGroup `
    --template-file (Join-Path $PSScriptRoot 'main.bicep') `
    --parameters location=$Location `
        sqlAdminPassword=$sqlPassword `
        jwtSigningKey=$jwtKey `
        adminEmail=$AdminEmail `
        adminSeedPassword=(ConvertTo-PlainText $AdminSeedPassword) `
        emailPassword=(ConvertTo-PlainText $EmailPassword) `
    --query properties.outputs | ConvertFrom-Json

$appName = "github-homemadebakery-deploy"
$appId = az ad app list --display-name $appName --query '[0].appId' -o tsv
if (-not $appId) { $appId = az ad app create --display-name $appName --query appId -o tsv }

if (-not (az ad sp show --id $appId 2>$null)) { az ad sp create --id $appId | Out-Null }

$existing = az ad app federated-credential list --id $appId --query "[?name=='github-main'].name" -o tsv
if (-not $existing) {
    $credential = @{
        name      = 'github-main'
        issuer    = 'https://token.actions.githubusercontent.com'
        subject   = "repo:${Repository}:ref:refs/heads/main"
        audiences = @('api://AzureADTokenExchange')
    } | ConvertTo-Json -Compress
    $file = New-TemporaryFile
    Set-Content -Path $file -Value $credential
    az ad app federated-credential create --id $appId --parameters "@$file" | Out-Null
    Remove-Item $file
}

$scope = "/subscriptions/$($account.id)/resourceGroups/$ResourceGroup"
az role assignment create --assignee $appId --role Contributor --scope $scope | Out-Null

$swaToken = az staticwebapp secrets list --name $deployment.staticWebAppName --resource-group $ResourceGroup --query properties.apiKey -o tsv

$secrets = @{
    AZURE_CLIENT_ID                 = $appId
    AZURE_TENANT_ID                 = $account.tenantId
    AZURE_SUBSCRIPTION_ID           = $account.id
    AZURE_STATIC_WEB_APPS_API_TOKEN = $swaToken
}
$variables = @{ AZURE_WEBAPP_NAME = $deployment.webAppName }

if (Get-Command gh -ErrorAction SilentlyContinue) {
    $secrets.GetEnumerator() | ForEach-Object { $_.Value | gh secret set $_.Key --repo $Repository }
    $variables.GetEnumerator() | ForEach-Object { gh variable set $_.Key --body $_.Value --repo $Repository }
    Write-Host 'GitHub secrets and variables set.'
}
else {
    Write-Host "`nAdd these in GitHub > Settings > Secrets and variables > Actions:"
    $secrets.GetEnumerator() | ForEach-Object { Write-Host "  secret   $($_.Key) = $($_.Value)" }
    $variables.GetEnumerator() | ForEach-Object { Write-Host "  variable $($_.Key) = $($_.Value)" }
}

Write-Host "`nAPI: $($deployment.apiUrl)"
Write-Host "Web: $($deployment.webUrl)"
