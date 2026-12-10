#!/usr/bin/env bash
# Creates everything QuotesApi needs to send telemetry to Application Insights:
#
#   resource group
#   ├── Log Analytics workspace       (where App Insights stores its data)
#   ├── Application Insights          (workspace-based)
#   ├── Key Vault (RBAC)              holds secret "AzureMonitor--ConnectionString"
#   ├── Action group                  emails the address you pass
#   └── Log search alert              avg duration of POST /api/quotes > 500 ms over 5 min
#
# The connection string goes straight from App Insights into Key Vault: it is
# never printed or written to the repo.
#
# Usage (Git Bash, after `az login` with an account that has a subscription):
#   ./infra/provision.sh <alert-email> [location] [suffix]
#   ./infra/provision.sh you@example.com centralindia
#
# Re-running with the same suffix updates the same resources.

set -euo pipefail

ALERT_EMAIL="${1:?Usage: provision.sh <alert-email> [location] [suffix]}"
LOCATION="${2:-centralindia}"
SUFFIX="${3:-$(od -An -N3 -tx1 /dev/urandom | tr -d ' \n')}"

RG="rg-quotes-$SUFFIX"
WORKSPACE="log-quotes-$SUFFIX"
APP_INSIGHTS="appi-quotes-$SUFFIX"
KEY_VAULT="kv-quotes-$SUFFIX"
ACTION_GROUP="ag-quotes-oncall"
ALERT="alert-post-quotes-slow"
SECRET_NAME="AzureMonitor--ConnectionString"

# az on Windows ends tsv output with \r; strip it from every value we capture.
az_value() { az "$@" -o tsv | tr -d '\r'; }

TMP_DIR="$(mktemp -d)"
trap 'rm -rf "$TMP_DIR"' EXIT

echo "==> Checking the signed-in account has a subscription"
SUBSCRIPTION_ID="$(az_value account show --query id)"
SUBSCRIPTION_NAME="$(az_value account show --query name)"
if [[ "$SUBSCRIPTION_NAME" == N/A* ]]; then
  echo "This account has no Azure subscription. Create one (e.g. the free account at"
  echo "https://azure.microsoft.com/free), then run 'az login' again." >&2
  exit 1
fi
echo "    $SUBSCRIPTION_NAME ($SUBSCRIPTION_ID)"

echo "==> Installing CLI extensions and registering resource providers"
az extension add --upgrade --name application-insights --only-show-errors
az extension add --upgrade --name scheduled-query --only-show-errors
for ns in Microsoft.Insights Microsoft.OperationalInsights Microsoft.KeyVault Microsoft.AlertsManagement; do
  az provider register --namespace "$ns" --wait --only-show-errors
done

echo "==> Resource group $RG ($LOCATION)"
az group create --name "$RG" --location "$LOCATION" --only-show-errors -o none

echo "==> Log Analytics workspace $WORKSPACE"
WORKSPACE_ID="$(az_value monitor log-analytics workspace create \
  --resource-group "$RG" --workspace-name "$WORKSPACE" --location "$LOCATION" \
  --query id --only-show-errors)"

echo "==> Application Insights $APP_INSIGHTS"
APP_INSIGHTS_ID="$(az_value monitor app-insights component create \
  --resource-group "$RG" --app "$APP_INSIGHTS" --location "$LOCATION" \
  --kind web --application-type web --workspace "$WORKSPACE_ID" \
  --query id --only-show-errors)"

echo "==> Key Vault $KEY_VAULT (RBAC permission model)"
KEY_VAULT_ID="$(az_value keyvault create \
  --resource-group "$RG" --name "$KEY_VAULT" --location "$LOCATION" \
  --enable-rbac-authorization true --query id --only-show-errors)"
KEY_VAULT_URI="$(az_value keyvault show --name "$KEY_VAULT" --query properties.vaultUri)"

echo "==> Granting you 'Key Vault Secrets Officer' on the vault"
MY_OBJECT_ID="$(az_value ad signed-in-user show --query id)"
az role assignment create \
  --assignee-object-id "$MY_OBJECT_ID" --assignee-principal-type User \
  --role "Key Vault Secrets Officer" --scope "$KEY_VAULT_ID" \
  --only-show-errors -o none

echo "==> Storing the connection string as secret $SECRET_NAME"
# Through a file, so the value is never on a command line or in the output.
az_value monitor app-insights component show \
  --resource-group "$RG" --app "$APP_INSIGHTS" --query connectionString \
  | tr -d '\n' > "$TMP_DIR/connection-string"

# New role assignments take a minute or two to reach Key Vault.
for attempt in $(seq 1 12); do
  if az keyvault secret set --vault-name "$KEY_VAULT" --name "$SECRET_NAME" \
      --file "$TMP_DIR/connection-string" --encoding utf-8 \
      --only-show-errors -o none 2>/dev/null; then
    break
  fi
  if [[ $attempt -eq 12 ]]; then
    echo "Could not write the secret: the role assignment has not reached the vault yet." >&2
    echo "Wait a few minutes and run this script again with suffix $SUFFIX." >&2
    exit 1
  fi
  echo "    waiting for the role assignment to take effect ($attempt/12)..."
  sleep 15
done

echo "==> Action group $ACTION_GROUP (email)"
ACTION_GROUP_ID="$(az_value monitor action-group create \
  --resource-group "$RG" --name "$ACTION_GROUP" --short-name quotesops \
  --action email oncall "$ALERT_EMAIL" --query id --only-show-errors)"

echo "==> Alert $ALERT: avg duration of POST /api/quotes > 500 ms over 5 minutes"
# Condition and query go through files (@file): az.cmd on Windows mangles
# arguments that contain double quotes.
printf '%s' "avg \"duration\" from 'PostQuotes' > 500 at least 1 violations out of 1 aggregated points" \
  > "$TMP_DIR/condition"
printf '%s' "PostQuotes=requests | where name == 'POST /api/quotes'" \
  > "$TMP_DIR/condition-query"

az monitor scheduled-query create \
  --resource-group "$RG" --name "$ALERT" --location "$LOCATION" \
  --scopes "$APP_INSIGHTS_ID" \
  --condition @"$TMP_DIR/condition" \
  --condition-query @"$TMP_DIR/condition-query" \
  --window-size 5m --evaluation-frequency 5m \
  --severity 2 --action-groups "$ACTION_GROUP_ID" \
  --description "Average response time of POST /api/quotes above 500 ms over 5 minutes." \
  --only-show-errors -o none

cat <<EOF

Done. Resources are in resource group $RG.

Next:
  1. Put the vault URI in QuotesApi/appsettings.json:
       "KeyVault": { "Uri": "$KEY_VAULT_URI" }
  2. Run the API (az login supplies the credential), call some endpoints,
     and after 2-5 minutes query Logs in the $APP_INSIGHTS blade.
  3. Delete everything when finished:
       az group delete --name $RG --yes --no-wait
EOF
