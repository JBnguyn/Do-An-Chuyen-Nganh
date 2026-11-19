# Chạy toàn bộ unit test.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
dotnet test (Join-Path $root 'AutoPartsManagement.Tests')
exit $LASTEXITCODE
