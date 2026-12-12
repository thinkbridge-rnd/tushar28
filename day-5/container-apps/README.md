# Day 5 · Azure Container Apps fundamentals

## az commands

<!-- commands:start -->
```pwsh
az provider register -n Microsoft.App --wait
az provider register -n Microsoft.OperationalInsights --wait
az extension add -n containerapp --upgrade -y

az group create -n thinkschool-rg -l centralindia
az containerapp env create -n thinkschool-env -g thinkschool-rg -l centralindia
az containerapp env show -n thinkschool-env -g thinkschool-rg -o json
```
<!-- commands:end -->

## `az containerapp env show` output

<!-- env-show:start -->
> Subscription ID and user email are masked as `<subscription-id>` and `<user-email>`; all other values are the real output.

```json
{
  "id": "/subscriptions/<subscription-id>/resourceGroups/thinkschool-rg/providers/Microsoft.App/managedEnvironments/thinkschool-env",
  "location": "Central India",
  "name": "thinkschool-env",
  "properties": {
    "appInsightsConfiguration": null,
    "appLogsConfiguration": {
      "destination": "log-analytics",
      "logAnalyticsConfiguration": {
        "customerId": "7bdb7dd6-164b-4952-b002-e879f27cd0fd",
        "dynamicJsonColumns": false,
        "sharedKey": null
      }
    },
    "availabilityZones": null,
    "customDomainConfiguration": {
      "certificateKeyVaultProperties": null,
      "certificatePassword": null,
      "certificateValue": null,
      "customDomainVerificationId": "D2792528FCA35936AB49B978C9B6BA45E84485CF22178C392875910C1F6825EF",
      "dnsSuffix": null,
      "expirationDate": null,
      "subjectName": null,
      "thumbprint": null
    },
    "daprAIConnectionString": null,
    "daprAIInstrumentationKey": null,
    "daprConfiguration": {
      "version": "1.16.4-msft.15"
    },
    "defaultDomain": "ambitiousmushroom-b406aecd.centralindia.azurecontainerapps.io",
    "diskEncryptionConfiguration": null,
    "environmentMode": "WorkloadProfiles",
    "eventStreamEndpoint": "https://centralindia.azurecontainerapps.dev/subscriptions/<subscription-id>/resourceGroups/thinkschool-rg/managedEnvironments/thinkschool-env/eventstream",
    "infrastructureResourceGroup": null,
    "ingressConfiguration": null,
    "kedaConfiguration": {
      "version": "2.20.2"
    },
    "openTelemetryConfiguration": null,
    "peerAuthentication": {
      "mtls": {
        "enabled": false
      }
    },
    "peerTrafficConfiguration": {
      "encryption": {
        "enabled": false
      }
    },
    "provisioningState": "Succeeded",
    "publicNetworkAccess": "Enabled",
    "staticIp": "4.186.200.165",
    "vnetConfiguration": null,
    "workloadProfiles": [
      {
        "enableFips": false,
        "name": "Consumption",
        "workloadProfileType": "Consumption"
      }
    ],
    "zoneRedundant": false
  },
  "resourceGroup": "thinkschool-rg",
  "systemData": {
    "createdAt": "2026-12-12T03:03:14.6334581",
    "createdBy": "<user-email>",
    "createdByType": "User",
    "lastModifiedAt": "2026-12-12T03:03:14.6334581",
    "lastModifiedBy": "<user-email>",
    "lastModifiedByType": "User"
  },
  "type": "Microsoft.App/managedEnvironments"
}
```
<!-- env-show:end -->
