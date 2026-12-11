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
> **Pending:** not run yet (no Azure subscription). The block below shows the expected structure with `<placeholders>`; it will be replaced with the real output.

```json
{
  "id": "/subscriptions/<subscription-id>/resourceGroups/thinkschool-rg/providers/Microsoft.App/managedEnvironments/thinkschool-env",
  "location": "<region>",
  "name": "thinkschool-env",
  "properties": {
    "appLogsConfiguration": {
      "destination": "log-analytics",
      "logAnalyticsConfiguration": {
        "customerId": "<log-analytics-workspace-id>",
        "sharedKey": null
      }
    },
    "defaultDomain": "<generated-name>.<region>.azurecontainerapps.io",
    "environmentMode": "WorkloadProfiles",
    "provisioningState": "<provisioning-state>",
    "publicNetworkAccess": "Enabled",
    "staticIp": "<static-ip>",
    "vnetConfiguration": null,
    "workloadProfiles": [
      {
        "name": "Consumption",
        "workloadProfileType": "Consumption"
      }
    ],
    "zoneRedundant": false
  },
  "resourceGroup": "thinkschool-rg",
  "type": "Microsoft.App/managedEnvironments"
}
```
<!-- env-show:end -->
