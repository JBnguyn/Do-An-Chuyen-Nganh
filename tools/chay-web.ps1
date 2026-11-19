# Chạy website tại http://localhost:5157 (Ctrl+C để dừng).
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
dotnet run --project (Join-Path $root 'AutoPartsManagement.Web') --launch-profile http
exit $LASTEXITCODE
