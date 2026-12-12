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

// Workspace-based App Insights: its telemetry is stored in the Log Analytics workspace above.
resource appInsights 'Microsoft.Insights/components@2020-02-02' = {
  name: 'appi-${resourceToken}'
  location: location
  tags: tags
  kind: 'web'
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: logs.id
  }
}

// The Day 5 KQL, saved as a function. In the workspace, App Insights `requests` is `AppRequests`.
// Run it from the workspace's Logs tab: EndpointLatency() or EndpointLatency(2h)
resource endpointLatencyFunction 'Microsoft.OperationalInsights/workspaces/savedSearches@2020-08-01' = {
  parent: logs
  name: 'endpoint-latency'
  properties: {
    category: 'QuotesApi'
    displayName: 'Endpoint latency (count, p50, p99)'
    functionAlias: 'EndpointLatency'
    functionParameters: 'lookback:timespan = 30m'
    query: loadTextContent('../../app-insights-kql/kql/endpoint-latency.workspace.kql')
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
module existingApi 'fetch-container-image.bicep' = {
  name: 'api-fetch-image'
  params: {
    exists: apiExists
    name: apiName
  }
}

var apiImage = apiExists ? existingApi.outputs.containers[0].image : placeholderImage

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
        {
          name: 'appinsights-connection-string'
          value: appInsights.properties.ConnectionString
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
            // Program.cs calls UseAzureMonitor() only when AzureMonitor:ConnectionString is set.
            { name: 'AzureMonitor__ConnectionString', secretRef: 'appinsights-connection-string' }
            // The standard variable name, set as well for tools that look for it.
            { name: 'APPLICATIONINSIGHTS_CONNECTION_STRING', secretRef: 'appinsights-connection-string' }
            // The Azure Monitor distro rate-limits to 5 traces/s by default, which dropped most
            // of a traffic burst. Keep 100% of requests so KQL counts are exact at this volume.
            { name: 'OTEL_TRACES_SAMPLER', value: 'microsoft.fixed_percentage' }
            { name: 'OTEL_TRACES_SAMPLER_ARG', value: '1.0' }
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

output appInsightsName string = appInsights.name
output logAnalyticsWorkspaceName string = logs.name
output registryLoginServer string = registry.properties.loginServer
output environmentName string = containerAppsEnvironment.name
output apiName string = api.name
output apiUri string = 'https://${api.properties.configuration.ingress.fqdn}'
