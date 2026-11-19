# Cập nhật CSDL theo migration mới nhất.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
dotnet ef database update `
    --project (Join-Path $root 'AutoPartsManagement.Data') `
    --startup-project (Join-Path $root 'AutoPartsManagement.Web')
exit $LASTEXITCODE
