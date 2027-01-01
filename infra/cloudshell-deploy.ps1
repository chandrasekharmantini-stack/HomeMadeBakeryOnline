# Run in Azure Cloud Shell (PowerShell mode), signed in as chandrasekhar.mantini@hotmail.com.
# Creates Azure resources, then builds and deploys the API and the Angular site from the main branch.
$ErrorActionPreference = 'Stop'

$rg        = 'rg-homemadebakery'
$location  = 'centralindia'
$repoUrl   = 'https://github.com/chandrasekharmantini-stack/HomeMadeBakeryOnline.git'
$adminMail = 'mantini.csn@gmail.com'

function ConvertTo-Plain([securestring]$s) { [System.Net.NetworkCredential]::new('', $s).Password }
function New-Secret([int]$n) { -join (1..$n | ForEach-Object { [char](((48..57) + (65..90) + (97..122)) | Get-Random) }) }

$emailPassword = ConvertTo-Plain (Read-Host 'Gmail app password for mantini.csn@gmail.com' -AsSecureString)
$adminPassword = ConvertTo-Plain (Read-Host 'NEW production admin password (8+ chars, upper, lower, digit, symbol)' -AsSecureString)

$sub = az account show | ConvertFrom-Json
Write-Host "Subscription: $($sub.name) ($($sub.id))"

foreach ($ns in 'Microsoft.Web', 'Microsoft.Sql') { az provider register --namespace $ns --wait | Out-Null }

$bicep = @'
targetScope = 'resourceGroup'
param appName string = 'homemadebakery'
param location string = resourceGroup().location
param staticWebAppLocation string = 'eastasia'
param sqlAdminLogin string = 'bakeryadmin'
@secure()
param sqlAdminPassword string
@secure()
param jwtSigningKey string
@secure()
param adminSeedPassword string
param adminEmail string
param emailHost string = 'smtp.gmail.com'
param emailPort int = 465
@secure()
param emailPassword string

var suffix = uniqueString(resourceGroup().id)
var databaseName = 'BakeryDb'
var webAppName = 'api-${appName}-${suffix}'

resource sqlServer 'Microsoft.Sql/servers@2023-08-01-preview' = {
  name: 'sql-${appName}-${suffix}'
  location: location
  properties: {
    administratorLogin: sqlAdminLogin
    administratorLoginPassword: sqlAdminPassword
    minimalTlsVersion: '1.2'
    publicNetworkAccess: 'Enabled'
  }
}

resource allowAzure 'Microsoft.Sql/servers/firewallRules@2023-08-01-preview' = {
  parent: sqlServer
  name: 'AllowAzureServices'
  properties: { startIpAddress: '0.0.0.0', endIpAddress: '0.0.0.0' }
}

resource database 'Microsoft.Sql/servers/databases@2023-08-01-preview' = {
  parent: sqlServer
  name: databaseName
  location: location
  sku: { name: 'GP_S_Gen5', tier: 'GeneralPurpose', family: 'Gen5', capacity: 1 }
  properties: {
    useFreeLimit: true
    freeLimitExhaustionBehavior: 'AutoPause'
    autoPauseDelay: 60
    minCapacity: json('0.5')
    maxSizeBytes: 34359738368
  }
}

resource staticWebApp 'Microsoft.Web/staticSites@2023-12-01' = {
  name: 'web-${appName}-${suffix}'
  location: staticWebAppLocation
  sku: { name: 'Free', tier: 'Free' }
  properties: {}
}

resource plan 'Microsoft.Web/serverfarms@2023-12-01' = {
  name: 'plan-${appName}'
  location: location
  kind: 'linux'
  sku: { name: 'F1', tier: 'Free' }
  properties: { reserved: true }
}

var webUrl = 'https://${staticWebApp.properties.defaultHostname}'
var apiUrl = 'https://${webAppName}.azurewebsites.net'

resource webApp 'Microsoft.Web/sites@2023-12-01' = {
  name: webAppName
  location: location
  properties: {
    serverFarmId: plan.id
    httpsOnly: true
    siteConfig: {
      linuxFxVersion: 'DOTNETCORE|8.0'
      alwaysOn: false
      ftpsState: 'Disabled'
      minTlsVersion: '1.2'
      appSettings: [
        { name: 'ASPNETCORE_ENVIRONMENT', value: 'Production' }
        { name: 'ConnectionStrings__DefaultConnection', value: 'Server=tcp:${sqlServer.properties.fullyQualifiedDomainName},1433;Database=${databaseName};User ID=${sqlAdminLogin};Password=${sqlAdminPassword};Encrypt=True;TrustServerCertificate=False;Connection Timeout=90;ConnectRetryCount=5;ConnectRetryInterval=10;' }
        { name: 'Database__Initialization', value: 'Migrate' }
        { name: 'Database__SeedData', value: 'true' }
        { name: 'Jwt__SigningKey', value: jwtSigningKey }
        { name: 'AdminSeed__Email', value: adminEmail }
        { name: 'AdminSeed__Password', value: adminSeedPassword }
        { name: 'Cors__AllowedOrigins__0', value: webUrl }
        { name: 'Notifications__AdminEmail', value: adminEmail }
        { name: 'Notifications__FrontendBaseUrl', value: webUrl }
        { name: 'Notifications__PublicApiBaseUrl', value: apiUrl }
        { name: 'Email__Host', value: emailHost }
        { name: 'Email__Port', value: string(emailPort) }
        { name: 'Email__UseTls', value: 'true' }
        { name: 'Email__Username', value: adminEmail }
        { name: 'Email__Password', value: emailPassword }
        { name: 'Email__FromAddress', value: adminEmail }
        { name: 'ImageUpload__StorageRoot', value: '/home/uploads' }
      ]
    }
  }
}

output webAppName string = webApp.name
output apiUrl string = apiUrl
output staticWebAppName string = staticWebApp.name
output webUrl string = webUrl
'@
Set-Content -Path ./main.bicep -Value $bicep

az group create --name $rg --location $location | Out-Null
Write-Host 'Creating Azure resources (5-10 minutes)...'
$out = az deployment group create --resource-group $rg --template-file ./main.bicep `
    --parameters location=$location adminEmail=$adminMail `
        sqlAdminPassword="Aa1!$(New-Secret 20)" jwtSigningKey=(New-Secret 64) `
        adminSeedPassword=$adminPassword emailPassword=$emailPassword `
    --query properties.outputs | ConvertFrom-Json
if (-not $out) { throw 'Infrastructure deployment failed - see the error above.' }

Remove-Item -Recurse -Force ./bakery-src -ErrorAction SilentlyContinue
git clone --depth 1 --branch main $repoUrl bakery-src

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue) -or -not ((dotnet --list-sdks) -match '^(8|9|10)\.')) {
    Invoke-WebRequest https://dot.net/v1/dotnet-install.sh -OutFile dotnet-install.sh
    bash dotnet-install.sh --channel 8.0
    $env:PATH = "$HOME/.dotnet:$env:PATH"
}

Write-Host 'Publishing and deploying the API...'
dotnet publish ./bakery-src/API/src/Bakery.API/Bakery.API.csproj -c Release -o ./publish
Compress-Archive -Path ./publish/* -DestinationPath ./app.zip -Force
az webapp deploy --resource-group $rg --name $out.webAppName --src-path ./app.zip --type zip

Write-Host 'Building the Angular site...'
Set-Content -Path ./bakery-src/Front/src/environments/environment.ts -Value "export const environment = { production: true, apiBaseUrl: '$($out.apiUrl)' };"
Push-Location ./bakery-src/Front
npx --yes -p node@22 -c 'npm ci && npx ng build --configuration production'
Pop-Location
$dist = './bakery-src/Front/dist/homemade-bakery/browser'
Set-Content -Path "$dist/staticwebapp.config.json" -Value '{"navigationFallback":{"rewrite":"/index.html","exclude":["/*.{css,js,ico,png,jpg,jpeg,svg,webp,woff,woff2,json,txt,map}"]}}'

Write-Host 'Deploying the Angular site...'
$token = az staticwebapp secrets list --name $out.staticWebAppName --resource-group $rg --query properties.apiKey -o tsv
npx --yes -p node@22 -c "npx --yes @azure/static-web-apps-cli deploy $dist --deployment-token $token --env production"

Write-Host ''
Write-Host "WEBSITE : $($out.webUrl)"
Write-Host "API     : $($out.apiUrl)/health"
Write-Host "ADMIN   : $adminMail (password you entered)"
Write-Host ''
Write-Host 'GitHub pipeline values (add under Settings > Secrets and variables > Actions):'
Write-Host "  variable AZURE_WEBAPP_NAME = $($out.webAppName)"
Write-Host "  secret   AZURE_STATIC_WEB_APPS_API_TOKEN = $token"
Write-Host "  secret   AZURE_TENANT_ID = $($sub.tenantId)"
Write-Host "  secret   AZURE_SUBSCRIPTION_ID = $($sub.id)"

try {
    $appId = az ad app create --display-name github-homemadebakery-deploy --query appId -o tsv
    az ad sp create --id $appId | Out-Null
    $cred = @{ name = 'github-main'; issuer = 'https://token.actions.githubusercontent.com'
        subject = 'repo:chandrasekharmantini-stack/HomeMadeBakeryOnline:ref:refs/heads/main'
        audiences = @('api://AzureADTokenExchange') } | ConvertTo-Json -Compress
    Set-Content -Path ./cred.json -Value $cred
    az ad app federated-credential create --id $appId --parameters ./cred.json | Out-Null
    az role assignment create --assignee $appId --role Contributor --scope "/subscriptions/$($sub.id)/resourceGroups/$rg" | Out-Null
    Write-Host "  secret   AZURE_CLIENT_ID = $appId"
}
catch {
    Write-Warning "Could not create the GitHub deploy identity automatically: $($_.Exception.Message)"
}
