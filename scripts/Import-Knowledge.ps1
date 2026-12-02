param([string]$File='')
$ErrorActionPreference='Stop'
$project=Split-Path -Parent $PSScriptRoot
Push-Location $project
try {
 if($File){$resolved=(Resolve-Path -LiteralPath $File).Path;dotnet run -- --ImportOnly true --Import:File $resolved}
 else{dotnet run -- --ImportOnly true}
 if($LASTEXITCODE -ne 0){throw 'Import failed. Read the validation error; existing data is preserved transactionally.'}
}finally{Pop-Location}
