# First-time setup on Windows (run from the repository root in PowerShell).
$ErrorActionPreference = "Stop"
function Check { if ($LASTEXITCODE -ne 0) { throw "The previous step failed. Fix the error above and run setup.ps1 again." } }

dotnet restore; Check
if (-not (Get-Command dotnet-ef -ErrorAction SilentlyContinue)) { dotnet tool install --global dotnet-ef --version "10.*"; Check }
dotnet run --project tests/BoundaRizz.Tests; Check
if (-not (Test-Path "src/BoundaRizz.Web/Data/Migrations")) {
    dotnet ef migrations add InitialCreate --project src/BoundaRizz.Web --output-dir Data/Migrations; Check
}
dotnet ef database update --project src/BoundaRizz.Web; Check
dotnet dev-certs https --trust
Write-Host "Done. Start the app with: dotnet run --project src/BoundaRizz.Web --launch-profile BoundaRizz"
