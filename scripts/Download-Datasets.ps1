param([string]$Destination='')
$ErrorActionPreference='Stop'
$projectRoot=Split-Path -Parent $PSScriptRoot
if(-not $Destination){$Destination=Join-Path $projectRoot '.local\datasets'}
$Destination=[IO.Path]::GetFullPath($Destination)
New-Item -ItemType Directory -Force -Path $Destination|Out-Null
node (Join-Path $PSScriptRoot 'download-datasets.mjs') $Destination
if($LASTEXITCODE -ne 0){throw 'Dataset download failed'}
Expand-Archive -LiteralPath (Join-Path $Destination 'sciq.zip') -DestinationPath (Join-Path $Destination 'sciq') -Force
node (Join-Path $PSScriptRoot 'curate-datasets.mjs') $Destination
if($LASTEXITCODE -ne 0){throw 'Dataset selection failed'}
Write-Output 'Downloaded originals, hashes and selection audit are in the private destination. Review quality, licenses and changed source hashes before any new import. Runtime uses only local SQL data.'
