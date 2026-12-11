targetScope = 'subscription'

@minLength(1)
@maxLength(64)
@description('Name of the azd environment. Used to name the resource group and tag resources.')
param environmentName string

@minLength(1)
@description('Azure region for all resources.')
param location string

@description('Set by azd: true once the api container app has been deployed.')
param apiExists bool = false

@secure()
@minLength(44)
@description('Base64 JWT signing key, at least 256 bits. Set with: azd env set JWT_SIGNING_KEY <key>')
param jwtSigningKey string

var tags = { 'azd-env-name': environmentName }

resource rg 'Microsoft.Resources/resourceGroups@2024-03-01' = {
  name: 'rg-${environmentName}'
  location: location
  tags: tags
}

module resources 'resources.bicep' = {
  name: 'resources'
  scope: rg
  params: {
    location: location
    tags: tags
    resourceToken: toLower(uniqueString(subscription().id, environmentName, location))
    apiExists: apiExists
    jwtSigningKey: jwtSigningKey
  }
}

// azd reads these outputs: the registry to push to, and the URL to print.
output AZURE_CONTAINER_REGISTRY_ENDPOINT string = resources.outputs.registryLoginServer
output AZURE_CONTAINER_APPS_ENVIRONMENT_NAME string = resources.outputs.environmentName
output SERVICE_API_NAME string = resources.outputs.apiName
output SERVICE_API_URI string = resources.outputs.apiUri
output AZURE_RESOURCE_GROUP string = rg.name
output APPLICATIONINSIGHTS_NAME string = resources.outputs.appInsightsName
output AZURE_LOG_ANALYTICS_WORKSPACE_NAME string = resources.outputs.logAnalyticsWorkspaceName
