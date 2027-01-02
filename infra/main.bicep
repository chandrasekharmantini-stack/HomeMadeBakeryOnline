targetScope = 'resourceGroup'

@description('Short name used as a prefix for all resources.')
param appName string = 'homemadebakery'

@description('Region for the API and database.')
param location string = resourceGroup().location

@description('Static Web Apps (Free) is only available in a few regions.')
@allowed([ 'eastasia', 'westeurope', 'centralus', 'eastus2', 'westus2' ])
param staticWebAppLocation string = 'eastasia'

param sqlAdminLogin string = 'bakeryadmin'

@secure()
param sqlAdminPassword string

@secure()
@minLength(32)
param jwtSigningKey string

@secure()
param adminSeedPassword string

param adminEmail string = ''

param emailHost string = ''
param emailPort int = 587
param emailUsername string = ''
param emailFromAddress string = ''

@secure()
param emailPassword string

var suffix = uniqueString(resourceGroup().id)
var sqlServerName = 'sql-${appName}-${suffix}'
var databaseName = 'BakeryDb'
var planName = 'plan-${appName}'
var webAppName = 'api-${appName}-${suffix}'
var staticWebAppName = 'web-${appName}-${suffix}'

resource sqlServer 'Microsoft.Sql/servers@2023-08-01-preview' = {
  name: sqlServerName
  location: location
  properties: {
    administratorLogin: sqlAdminLogin
    administratorLoginPassword: sqlAdminPassword
    minimalTlsVersion: '1.2'
    publicNetworkAccess: 'Enabled'
  }
}

resource allowAzureServices 'Microsoft.Sql/servers/firewallRules@2023-08-01-preview' = {
  parent: sqlServer
  name: 'AllowAzureServices'
  properties: {
    startIpAddress: '0.0.0.0'
    endIpAddress: '0.0.0.0'
  }
}

resource database 'Microsoft.Sql/servers/databases@2023-08-01-preview' = {
  parent: sqlServer
  name: databaseName
  location: location
  sku: {
    name: 'GP_S_Gen5'
    tier: 'GeneralPurpose'
    family: 'Gen5'
    capacity: 1
  }
  properties: {
    useFreeLimit: true
    freeLimitExhaustionBehavior: 'AutoPause'
    autoPauseDelay: 60
    minCapacity: json('0.5')
    maxSizeBytes: 34359738368
  }
}

resource staticWebApp 'Microsoft.Web/staticSites@2023-12-01' = {
  name: staticWebAppName
  location: staticWebAppLocation
  sku: {
    name: 'Free'
    tier: 'Free'
  }
  properties: {}
}

resource plan 'Microsoft.Web/serverfarms@2023-12-01' = {
  name: planName
  location: location
  kind: 'linux'
  sku: {
    name: 'F1'
    tier: 'Free'
  }
  properties: {
    reserved: true
  }
}

var webUrl = 'https://${staticWebApp.properties.defaultHostname}'
var apiUrl = 'https://${webAppName}.azurewebsites.net'
var productionWebUrl = 'https://www.homemadebakery.com'
var apexWebUrl = 'https://homemadebakery.com'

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
        { name: 'Cors__AllowedOrigins__1', value: productionWebUrl }
        { name: 'Cors__AllowedOrigins__2', value: apexWebUrl }
        { name: 'Notifications__FrontendBaseUrl', value: productionWebUrl }
        { name: 'Notifications__PublicApiBaseUrl', value: apiUrl }
        { name: 'Email__Host', value: emailHost }
        { name: 'Email__Port', value: string(emailPort) }
        { name: 'Email__UseTls', value: 'true' }
        { name: 'Email__Username', value: emailUsername }
        { name: 'Email__Password', value: emailPassword }
        { name: 'Email__FromAddress', value: emailFromAddress }
        { name: 'ImageUpload__StorageRoot', value: '/home/uploads' }
      ]
    }
  }
}

output webAppName string = webApp.name
output apiUrl string = apiUrl
output staticWebAppName string = staticWebApp.name
output webUrl string = webUrl
output sqlServerName string = sqlServer.name
