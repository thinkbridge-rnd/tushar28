# Day 5 — Azure Container Apps environment

## az commands: resource group + environment

```powershell
# one-time setup
az login
az extension add --name containerapp --upgrade
az provider register --namespace Microsoft.App --wait
az provider register --namespace Microsoft.OperationalInsights --wait

# resource group
az group create -n thinkschool-rg -l centralindia

# Container Apps environment
az containerapp env create -n thinkschool-env -g thinkschool-rg -l centralindia

# show the environment
az containerapp env show -n thinkschool-env -g thinkschool-rg -o json
```

All of the above is in [create-environment.ps1](create-environment.ps1). It runs the commands, saves the output to `env-show.json` and pastes it below.

## az containerapp env show output

<!-- env-show:start -->
_Not run yet: needs an Azure subscription. Run `create-environment.ps1` to fill this in._
<!-- env-show:end -->

## Clean up

```powershell
az group delete -n thinkschool-rg --yes --no-wait
```
