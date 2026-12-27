$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$exe = Join-Path $root 'bin\CodexDragonPet.exe'
if (-not (Test-Path $exe)) {
    throw "未找到 $exe，请先运行 build.ps1 构建。"
}
Start-Process -FilePath $exe -WorkingDirectory $root

