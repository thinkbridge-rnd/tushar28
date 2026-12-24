// QuoteHub: Azure SQL, container registry, the quote_backend and quote_proxy Container Apps, and the
// Static Web App with the proxy linked behind /api.
// Every connection between them uses a managed identity. There is no password, key or secret here.

param location string = resourceGroup().location

@description('Object id and sign-in name of the Entra user who administers the SQL server.')
param sqlAdminObjectId string
param sqlAdminLogin string

@description('Image tag in the registry, e.g. quote-backend:v1. Empty on the first run, before an image exists.')
param apiImage string = ''

@description('Image tag of the proxy, e.g. quote-proxy:v1. Needs apiImage. Empty skips the proxy and the site.')
param proxyImage string = ''

@description('Application id of the QuotesApi-Entra registration, the audience the API checks.')
param apiAppId string = '55d5b075-ef95-4163-b68c-a2c608d2d8a5'

@description('Static Web Apps runs in few regions. East Asia is the closest to India.')
param siteLocation string = 'eastasia'

var token = uniqueString(resourceGroup().id)
var acrPullRoleId = subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '7f951dda-4ed3-4680-a7ca-43fe172d538d')

// The API's identity: pulls its image and signs in to the database.
resource apiIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'id-quote-backend'
  location: location
}

resource registry 'Microsoft.ContainerRegistry/registries@2023-07-01' = {
  name: 'cr${token}'
  location: location
  sku: { name: 'Basic' }
  properties: { adminUserEnabled: false }
}

resource acrPull 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(registry.id, apiIdentity.id, acrPullRoleId)
  scope: registry
  properties: {
    roleDefinitionId: acrPullRoleId
    principalId: apiIdentity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

resource sqlServer 'Microsoft.Sql/servers@2023-08-01' = {
  name: 'sql-quotehub-${token}'
  location: location
  properties: {
    minimalTlsVersion: '1.2'
    administrators: {
      administratorType: 'ActiveDirectory'
      azureADOnlyAuthentication: true // SQL logins with passwords are switched off
      principalType: 'User'
      login: sqlAdminLogin
      sid: sqlAdminObjectId
      tenantId: tenant().tenantId
    }
  }
}

// 0.0.0.0 is Azure's special rule for "Azure services only". Callers still need an Entra token.
resource allowAzure 'Microsoft.Sql/servers/firewallRules@2023-08-01' = {
  parent: sqlServer
  name: 'AllowAzureServices'
  properties: { startIpAddress: '0.0.0.0', endIpAddress: '0.0.0.0' }
}

// Serverless on the free offer: pauses when idle, and stops instead of billing past the free amount.
resource database 'Microsoft.Sql/servers/databases@2023-08-01' = {
  parent: sqlServer
  name: 'quotehub'
  location: location
  sku: { name: 'GP_S_Gen5_1', tier: 'GeneralPurpose' }
  properties: {
    useFreeLimit: true
    freeLimitExhaustionBehavior: 'AutoPause'
    autoPauseDelay: 60
    minCapacity: json('0.5')
    maxSizeBytes: 34359738368
    requestedBackupStorageRedundancy: 'Local'
  }
}

resource environment 'Microsoft.App/managedEnvironments@2024-03-01' = if (!empty(apiImage)) {
  name: 'cae-quotehub'
  location: location
  properties: {}
}

resource api 'Microsoft.App/containerApps@2024-03-01' = if (!empty(apiImage)) {
  name: 'ca-quote-backend'
  location: location
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${apiIdentity.id}': {} }
  }
  properties: {
    managedEnvironmentId: environment.id
    configuration: {
      activeRevisionsMode: 'Single'
      ingress: { external: true, targetPort: 8080, allowInsecure: false }
      registries: [ { server: registry.properties.loginServer, identity: apiIdentity.id } ]
    }
    template: {
      containers: [
        {
          name: 'api'
          image: '${registry.properties.loginServer}/${apiImage}'
          resources: { cpu: json('0.25'), memory: '0.5Gi' }
          env: [
            {
              name: 'ConnectionStrings__Quotes'
              value: 'Server=tcp:${sqlServer.properties.fullyQualifiedDomainName},1433;Database=${database.name};Encrypt=True;Connect Timeout=30;Authentication=Active Directory Managed Identity;User Id=${apiIdentity.properties.clientId}'
            }
          ]
          probes: [
            { type: 'Readiness', httpGet: { path: '/health', port: 8080 } }
            { type: 'Liveness', httpGet: { path: '/health', port: 8080 } }
          ]
        }
      ]
      scale: { minReplicas: 0, maxReplicas: 2 }
    }
  }
  dependsOn: [ acrPull ]
}

// The proxy's own identity, separate from the API's: it can call the API but not open the database.
// Its app role on the API (Quotes.ReadWrite) is an Entra assignment, made after the link is verified.
resource proxyIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'id-quote-proxy'
  location: location
}

resource proxyAcrPull 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(registry.id, proxyIdentity.id, acrPullRoleId)
  scope: registry
  properties: {
    roleDefinitionId: acrPullRoleId
    principalId: proxyIdentity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

resource proxy 'Microsoft.App/containerApps@2024-03-01' = if (!empty(proxyImage)) {
  name: 'ca-quote-proxy'
  location: location
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${proxyIdentity.id}': {} }
  }
  properties: {
    managedEnvironmentId: environment.id
    configuration: {
      activeRevisionsMode: 'Single'
      ingress: { external: true, targetPort: 8080, allowInsecure: false }
      registries: [ { server: registry.properties.loginServer, identity: proxyIdentity.id } ]
    }
    template: {
      containers: [
        {
          name: 'proxy'
          image: '${registry.properties.loginServer}/${proxyImage}'
          resources: { cpu: json('0.25'), memory: '0.5Gi' }
          env: [
            { name: 'QuotesApi__BaseUrl', value: 'https://${api!.properties.configuration.ingress.fqdn}' }
            { name: 'ManagedIdentityClientId', value: proxyIdentity.properties.clientId }
            // The API's app id instead of api://<id>. Azure caches managed identity tokens per resource
            // name for up to 24 h, and the api:// one was cached before the app role was assigned.
            { name: 'QuotesApi__Scope', value: '${apiAppId}/.default' }
          ]
          probes: [
            { type: 'Readiness', httpGet: { path: '/health', port: 8080 } }
            { type: 'Liveness', httpGet: { path: '/health', port: 8080 } }
          ]
        }
      ]
      scale: { minReplicas: 0, maxReplicas: 2 }
    }
  }
  dependsOn: [ proxyAcrPull ]
}

// Standard plan: the free one can't link a backend.
resource site 'Microsoft.Web/staticSites@2023-12-01' = if (!empty(proxyImage)) {
  name: 'swa-quotehub'
  location: siteLocation
  sku: { name: 'Standard', tier: 'Standard' }
  properties: {}
}

// Sends the site's /api/* to the proxy, and makes the proxy refuse callers other than the site.
resource proxyLink 'Microsoft.Web/staticSites/linkedBackends@2023-12-01' = if (!empty(proxyImage)) {
  parent: site
  name: 'quote-proxy'
  properties: {
    backendResourceId: proxy.id
    region: location
  }
}

output registryName string = registry.name
output registryServer string = registry.properties.loginServer
output sqlServerName string = sqlServer.name
output sqlServerFqdn string = sqlServer.properties.fullyQualifiedDomainName
output databaseName string = database.name
output apiIdentityName string = apiIdentity.name
output apiIdentityClientId string = apiIdentity.properties.clientId
output apiUrl string = empty(apiImage) ? '' : 'https://${api!.properties.configuration.ingress.fqdn}'
output proxyUrl string = empty(proxyImage) ? '' : 'https://${proxy!.properties.configuration.ingress.fqdn}'
output proxyIdentityPrincipalId string = proxyIdentity.properties.principalId
output siteUrl string = empty(proxyImage) ? '' : 'https://${site!.properties.defaultHostname}'
