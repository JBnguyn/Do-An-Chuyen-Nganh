# Chạy ứng dụng Desktop (WPF).
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
dotnet run --project (Join-Path $root 'desktop')
exit $LASTEXITCODE
