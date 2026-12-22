$ErrorActionPreference = 'Stop'
$dotnet = Join-Path $PSScriptRoot '.dotnet/dotnet.exe'
$project = Join-Path $PSScriptRoot 'backend/ReUseUiTM.Api/ReUseUiTM.Api.csproj'
$secureKey = Read-Host 'Enter your Gemini API key' -AsSecureString
try {
    $key = [System.Net.NetworkCredential]::new('', $secureKey).Password
    if ([string]::IsNullOrWhiteSpace($key)) {
        throw 'A Gemini API key is required.'
    }

    @{ 'Gemini:ApiKey' = $key.Trim() } | ConvertTo-Json -Compress |
        & $dotnet user-secrets set --project $project
    if ($LASTEXITCODE -ne 0) {
        throw 'Could not save the Gemini key to .NET user secrets.'
    }
}
finally {
    Remove-Variable key -ErrorAction SilentlyContinue
    $secureKey.Dispose()
}
