$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    & node tools/package-editor.mjs
    if ($LASTEXITCODE -ne 0) { throw 'VSIX packaging failed.' }
} finally { Pop-Location }