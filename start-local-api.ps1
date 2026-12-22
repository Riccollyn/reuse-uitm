$ErrorActionPreference = 'Stop'
$settings = Get-Content -LiteralPath (Join-Path $PSScriptRoot '.mysql/connection.json') -Raw | ConvertFrom-Json
$env:ConnectionStrings__MySql = $settings.ConnectionString
$env:Database__UseInMemory = 'false'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
if ([string]::IsNullOrWhiteSpace($env:Gemini__ApiKey)) {
    $env:Gemini__ApiKey = [Environment]::GetEnvironmentVariable('Gemini__ApiKey', 'User')
}
$env:DOTNET_CLI_HOME = Join-Path $PSScriptRoot '.dotnet-home'
$env:NUGET_PACKAGES = Join-Path $PSScriptRoot '.nuget/packages'
$env:SatelliteResourceLanguages = 'en'
$adminFile = Join-Path $PSScriptRoot '.mysql/admin.local.json'
if (Test-Path -LiteralPath $adminFile) {
    $admin = Get-Content -LiteralPath $adminFile -Raw | ConvertFrom-Json
    $env:Admin__Email = $admin.email
    $env:Admin__PasswordHash = $admin.passwordHash
    $env:Admin__LocalTestingPasswordHash = $admin.localTestingPasswordHash
}

& (Join-Path $PSScriptRoot '.dotnet/dotnet.exe') run --project (Join-Path $PSScriptRoot 'backend/ReUseUiTM.Api') --no-launch-profile --no-restore --urls http://127.0.0.1:5050
exit $LASTEXITCODE
