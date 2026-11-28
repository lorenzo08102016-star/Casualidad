[CmdletBinding()]
param()

$ErrorActionPreference = "Stop"
$source = Join-Path $PSScriptRoot "..\Assets\Casualidad.ico.base64"
$destination = Join-Path $PSScriptRoot "..\Assets\Casualidad.ico"

if (-not (Test-Path $source)) {
    throw "Fichier source de l'icône manquant : $source"
}

$encoded = (Get-Content -LiteralPath $source -Raw).Trim()
[System.IO.File]::WriteAllBytes($destination, [Convert]::FromBase64String($encoded))
Write-Host "Icône Casualidad restaurée : $destination"
