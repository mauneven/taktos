# Builds Release Rust core DLL, Native WinUI 3 x64 app (0 warnings policy), and runs all Rust + C# tests.
$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$dotnet = if (Get-Command dotnet -ErrorAction SilentlyContinue) { "dotnet" } else { Join-Path $env:LOCALAPPDATA "Microsoft\dotnet\dotnet.exe" }

Write-Host "=== 1/4: Rust Core Tests & Release Build ===" -ForegroundColor Cyan
Push-Location (Join-Path $repoRoot "core")
try {
    $env:RUSTFLAGS = "-D warnings"
    cargo test
    if ($LASTEXITCODE -ne 0) { throw "cargo test failed" }
    cargo build --release
    if ($LASTEXITCODE -ne 0) { throw "cargo build --release failed" }
} finally {
    Pop-Location
}

Write-Host "=== 2/4: WinUI 3 Release x64 Build (TreatWarningsAsErrors=true) ===" -ForegroundColor Cyan
& $dotnet build (Join-Path $repoRoot "app\Taktos.csproj") -c Release -p:Platform=x64 -p:TreatWarningsAsErrors=true
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed" }

Write-Host "=== 3/4: C# xUnit & FFI Integration Tests ===" -ForegroundColor Cyan
& $dotnet test (Join-Path $repoRoot "tests\Taktos.Tests.csproj") -c Release
if ($LASTEXITCODE -ne 0) { throw "dotnet test failed" }

Write-Host "=== 4/4: Build Complete (0 warnings, 0 errors) ===" -ForegroundColor Green
