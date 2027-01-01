param(
    [switch]$SeparateWindows
)

$ErrorActionPreference = "Stop"

$rootDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$backendDir = Join-Path $rootDir "backend"
$aiDir = Join-Path $rootDir "ai-service"
$frontendDir = Join-Path $rootDir "frontend"
$aiPython = Join-Path $aiDir ".venv\Scripts\python.exe"
$nodeModules = Join-Path $frontendDir "node_modules"

if (-not (Test-Path $aiPython)) {
    Write-Warning "Khong tim thay Python virtualenv tai: $aiPython"
    Write-Host "Hay chay:" -ForegroundColor Yellow
    Write-Host "  cd ai-service; python -m venv .venv; .\.venv\Scripts\pip.exe install -r requirements.txt" -ForegroundColor Gray
    exit 1
}

if (-not (Test-Path $nodeModules)) {
    Write-Warning "Khong tim thay node_modules tai: $nodeModules"
    Write-Host "Hay chay: cd frontend; npm install" -ForegroundColor Yellow
    exit 1
}

$backendCmd = "dotnet run --launch-profile http"
$aiCmd = "& '$aiPython' -m uvicorn app.main:app --reload --port 8001"
$frontendCmd = "npm run dev"

Write-Host ""
Write-Host "=== Dang khoi dong 3 server EatRush ===" -ForegroundColor Cyan
Write-Host "  1. Backend (.NET 8)    : https://localhost:7147/swagger" -ForegroundColor Green
Write-Host "  2. AI Service (FastAPI): http://localhost:8001/health" -ForegroundColor Magenta
Write-Host "  3. Frontend (Vite)     : http://localhost:5173" -ForegroundColor Yellow
Write-Host ""

$wtCmd = Get-Command wt.exe -ErrorAction SilentlyContinue
if ($wtCmd -and -not $SeparateWindows) {
    $wtArgs = @(
        "new-tab --title `"Backend (.NET 7147)`" -d `"$backendDir`" powershell -NoExit -Command `"$backendCmd`""
        "; new-tab --title `"AI Service (FastAPI 8001)`" -d `"$aiDir`" powershell -NoExit -Command `"$aiCmd`""
        "; new-tab --title `"Frontend (Vite 5173)`" -d `"$frontendDir`" powershell -NoExit -Command `"$frontendCmd`""
    ) -join " "

    Start-Process -FilePath $wtCmd.Source -ArgumentList $wtArgs
} else {
    Start-Process powershell -WorkingDirectory $backendDir -ArgumentList "-NoExit", "-Command", "`$Host.UI.RawUI.WindowTitle='Backend (.NET 7147)'; $backendCmd"
    Start-Process powershell -WorkingDirectory $aiDir -ArgumentList "-NoExit", "-Command", "`$Host.UI.RawUI.WindowTitle='AI Service (FastAPI 8001)'; $aiCmd"
    Start-Process powershell -WorkingDirectory $frontendDir -ArgumentList "-NoExit", "-Command", "`$Host.UI.RawUI.WindowTitle='Frontend (Vite 5173)'; $frontendCmd"
}
