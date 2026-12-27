$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
 dotnet publish app/CodexDragonPet.csproj -c Release -o bin --nologo
 if($LASTEXITCODE){throw 'Build failed'}
} finally {Pop-Location}
