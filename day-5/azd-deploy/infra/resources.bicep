param location string
param tags object
@description('uniqueString() output: always 13 characters.')
@minLength(13)
@maxLength(13)
param resourceToken string
param apiExists bool

@secure()
param jwtSigningKey string

var apiName = 'ca-api-${resourceToken}'

// Placeholder used only on the very first provision, before azd has pushed QuotesApi.
// It listens on 8080, the same port as QuotesApi.
var placeholderImage = 'mcr.microsoft.com/dotnet/samples:aspnetapp'

resource logs 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: 'log-${resourceToken}'
  location: location
  tags: tags
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 30
  }
}

resource registry 'Microsoft.ContainerRegistry/registries@2023-07-01' = {
  name: 'cr${resourceToken}'
  location: location
  tags: tags
  sku: { name: 'Basic' }
  properties: {
    adminUserEnabled: false
  }
}

// The app pulls from the registry with this identity instead of a password.
resource apiIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'id-api-${resourceToken}'
  location: location
  tags: tags
}

var acrPullRoleId = subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '7f951dda-4ed3-4680-a7ca-43fe172d538d')

resource acrPull 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(registry.id, apiIdentity.id, acrPullRoleId)
  scope: registry
  properties: {
    roleDefinitionId: acrPullRoleId
    principalId: apiIdentity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

resource containerAppsEnvironment 'Microsoft.App/managedEnvironments@2024-03-01' = {
  name: 'cae-${resourceToken}'
  location: location
  tags: tags
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logs.properties.customerId
        sharedKey: logs.listKeys().primarySharedKey
      }
    }
  }
}

// On re-provision, keep the image azd last deployed instead of resetting to the placeholder.
resource existingApi 'Microsoft.App/containerApps@2024-03-01' existing = if (apiExists) {
  name: apiName
}

var apiImage = apiExists ? existingApi!.properties.template.containers[0].image : placeholderImage

resource api 'Microsoft.App/containerApps@2024-03-01' = {
  name: apiName
  location: location
  tags: union(tags, { 'azd-service-name': 'api' })
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${apiIdentity.id}': {} }
  }
  properties: {
    managedEnvironmentId: containerAppsEnvironment.id
    configuration: {
      activeRevisionsMode: 'Single'
      ingress: {
        external: true
        targetPort: 8080
        transport: 'auto'
      }
      registries: [
        {
          server: registry.properties.loginServer
          identity: apiIdentity.id
        }
      ]
      secrets: [
        {
          name: 'jwt-signing-key'
          value: jwtSigningKey
        }
      ]
    }
    template: {
      containers: [
        {
          name: 'api'
          image: apiImage
          resources: {
            cpu: json('0.5')
            memory: '1Gi'
          }
          env: [
            { name: 'Jwt__SigningKey', secretRef: 'jwt-signing-key' }
            // SQLite in the container's temp folder: fine for a demo, data resets on restart.
            { name: 'ConnectionStrings__DefaultConnection', value: 'Data Source=/tmp/quotes.db' }
            // No OTLP collector runs in Azure.
            { name: 'Telemetry__ExportToOtlp', value: 'false' }
          ]
        }
      ]
      scale: {
        minReplicas: 0
        maxReplicas: 3
        rules: [
          {
            name: 'http-scale'
            http: { metadata: { concurrentRequests: '50' } }
          }
        ]
      }
    }
  }
  dependsOn: [ acrPull ]
}

output registryLoginServer string = registry.properties.loginServer
output environmentName string = containerAppsEnvironment.name
output apiName string = api.name
output apiUri string = 'https://${api.properties.configuration.ingress.fqdn}'
