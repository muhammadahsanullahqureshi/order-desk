# Builds the site, creates the sample data if it is missing, and starts the app on http://localhost:5253
$ErrorActionPreference = 'Stop'
function Invoke-Step([scriptblock]$step) { & $step; if ($LASTEXITCODE) { exit $LASTEXITCODE } }
Set-Location $PSScriptRoot
Invoke-Step { npm --prefix web ci }
Invoke-Step { npm --prefix web run build }
Invoke-Step { dotnet run --project api -- seed }
dotnet run --project api
