# Build toàn bộ solution (Web, Desktop, Data, Services, Tests).
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
dotnet build (Join-Path $root 'AutoPartsManagement.slnx')
exit $LASTEXITCODE
