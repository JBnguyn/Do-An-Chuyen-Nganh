# Tạo migration mới. Ví dụ: .\tools\them-migration.ps1 -Name AddMaGiamGia
param(
    [Parameter(Mandatory = $true)][string]$Name
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
dotnet ef migrations add $Name `
    --project (Join-Path $root 'AutoPartsManagement.Data') `
    --startup-project (Join-Path $root 'AutoPartsManagement.Web') `
    --output-dir Migrations
exit $LASTEXITCODE
