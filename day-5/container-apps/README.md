# Day 5 — Azure Container Apps fundamentals

**Exercise:** paste your az commands for creating the resource group and the
environment, and the JSON output of `az containerapp env show`.

| Deliverable | Where |
| --- | --- |
| az commands: resource group + environment | [1. az commands](#1-az-commands) |
| JSON output of `az containerapp env show` | [2. az containerapp env show output](#2-az-containerapp-env-show-output) |

A Container Apps **environment** is the shared boundary that container apps
run in. Apps in the same environment share its network, its log destination
and its Dapr/KEDA runtime. This day creates one empty environment for the
QuotesApi image from [container-image](../container-image/README.md) to run in
later.

## Result at a glance

| Field (from the JSON below) | Value |
| --- | --- |
| Resource group | `thinkschool-rg` |
| Environment | `thinkschool-env` |
| Region | Central India |
| `provisioningState` | `Succeeded` |
| `environmentMode` | `WorkloadProfiles`, with the `Consumption` profile |
| `appLogsConfiguration.destination` | `log-analytics` |
| `defaultDomain` | `ambitiousmushroom-b406aecd.centralindia.azurecontainerapps.io` |
| `staticIp` | `4.186.200.165` |

## 1. az commands

[`create-environment.ps1`](create-environment.ps1) runs these commands and
writes the exact commands and the real output back into this README.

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

What each step does:

| Step | Command | Notes |
| --- | --- | --- |
| One-time setup | `az provider register -n Microsoft.App` / `Microsoft.OperationalInsights` | Registers the resource providers for Container Apps and Log Analytics in the subscription. |
| One-time setup | `az extension add -n containerapp` | Installs the Azure CLI commands for Container Apps. |
| **Resource group** | `az group create` | Creates `thinkschool-rg` in `centralindia`. |
| **Environment** | `az containerapp env create` | Creates `thinkschool-env`. No `--logs-workspace-id` is given, so Azure also creates a Log Analytics workspace for it. That workspace's ID is the `customerId` in the JSON. |
| Verify | `az containerapp env show -o json` | Prints the JSON below. |

To run it again:

```pwsh
powershell -ExecutionPolicy Bypass -File .\create-environment.ps1
# If the subscription's policy blocks centralindia (Azure for Students can):
powershell -ExecutionPolicy Bypass -File .\create-environment.ps1 -Location southeastasia
```

## 2. `az containerapp env show` output

The same JSON is also saved in [`env-show.json`](env-show.json).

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

What to read in it:

- `provisioningState: "Succeeded"`: the environment was created and is ready
  for apps.
- `environmentMode: "WorkloadProfiles"` with one `Consumption` profile: apps
  are serverless and billed per use, and scale to zero when idle.
- `appLogsConfiguration`: container console and system logs go to the
  auto-created Log Analytics workspace (`customerId`). `sharedKey` is `null`
  because `show` never returns secrets.
- `defaultDomain`: each app with external ingress gets a URL under
  `<app-name>.ambitiousmushroom-b406aecd.centralindia.azurecontainerapps.io`.
- `staticIp`, with `publicNetworkAccess: "Enabled"` and
  `vnetConfiguration: null`: the environment is public and not joined to a
  VNet.
- `daprConfiguration` and `kedaConfiguration`: the Dapr and KEDA versions the
  platform manages for you. KEDA is what drives scale rules.
