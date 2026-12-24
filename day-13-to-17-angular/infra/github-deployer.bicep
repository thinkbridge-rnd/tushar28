// What GitHub Actions may do in this resource group: push images, update the two Container Apps, and
// publish the site. No deletes, no access to the database, and no granting access to others.
//
// The identity itself is an Entra app registration (github-quotehub-deploy) with NO client secret. It
// trusts only workflow runs on this repo's main branch, through a federated credential:
//   subject: repo:thinkbridge-rnd@161419152/tushar28@1487932253:ref:refs/heads/main
// The numbers are GitHub's permanent ids for the org and the repo, so a different repo that later
// takes the same name is not trusted.

@description('Object id of the service principal GitHub Actions signs in as.')
param deployerPrincipalId string

resource role 'Microsoft.Authorization/roleDefinitions@2022-04-01' = {
  name: guid(resourceGroup().id, 'quotehub-deployer')
  properties: {
    roleName: 'QuoteHub Deployer'
    description: 'Push images, update the QuoteHub Container Apps, and publish the Static Web App.'
    type: 'CustomRole'
    assignableScopes: [ resourceGroup().id ]
    permissions: [
      {
        actions: [
          'Microsoft.Resources/subscriptions/resourceGroups/read'
          'Microsoft.ContainerRegistry/registries/read'
          'Microsoft.ContainerRegistry/registries/pull/read'
          'Microsoft.ContainerRegistry/registries/push/write'
          'Microsoft.App/containerApps/read'
          'Microsoft.App/containerApps/write'
          'Microsoft.App/containerApps/*/read'
          'Microsoft.App/containerApps/listSecrets/action' // the CLI asks before an update; there are none
          'Microsoft.App/managedEnvironments/read'
          'Microsoft.App/managedEnvironments/join/action'
          'Microsoft.ManagedIdentity/userAssignedIdentities/read'
          'Microsoft.ManagedIdentity/userAssignedIdentities/assign/action' // the apps keep their identities
          'Microsoft.Web/staticSites/read'
          'Microsoft.Web/staticSites/listSecrets/action' // the site's deployment token, read at run time
        ]
      }
    ]
  }
}

resource assignment 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(resourceGroup().id, deployerPrincipalId, role.id)
  properties: {
    roleDefinitionId: role.id
    principalId: deployerPrincipalId
    principalType: 'ServicePrincipal'
  }
}
