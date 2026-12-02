param([string]$File='')
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
if(-not $File){$File=Join-Path $root 'Data\purpose-knowledge.json'}
$artifact=(Resolve-Path -LiteralPath $File).Path
Write-Output 'Use a reviewed artifact with a new unique version, and back up the dedicated database first. Stop the running app before rebuilding.'
dotnet build $root -v quiet
if($LASTEXITCODE -ne 0){throw 'Build failed'}
dotnet run --no-build --project $root -- --ImportOnly true --PurposeImport:File $artifact
if($LASTEXITCODE -ne 0){throw 'Purpose import failed'}
