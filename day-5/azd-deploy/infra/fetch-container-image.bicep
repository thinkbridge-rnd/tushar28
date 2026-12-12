// Reads the image the container app is running now, so re-provisioning keeps it.
// A separate module: referencing an existing app with the same name in the template
// that deploys it is a circular dependency.
param exists bool
param name string

resource existingApp 'Microsoft.App/containerApps@2024-03-01' existing = if (exists) {
  name: name
}

output containers array = exists ? existingApp!.properties.template.containers : []
