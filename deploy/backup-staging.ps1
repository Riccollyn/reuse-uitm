param(
    [Parameter(Mandatory)] [string] $ConfigPath
)

$ErrorActionPreference = 'Stop'
$config = Get-Content -LiteralPath $ConfigPath -Raw | ConvertFrom-Json
if ($config.Host -ne 'ssh.railway.com' -or $config.User -notmatch '^[0-9a-f-]{36}$') {
    throw 'Expected the Railway SSH endpoint and staging service user.'
}
New-Item -ItemType Directory -Force -Path $config.OutputDirectory | Out-Null

$command = 'MYSQL_PWD="$MYSQL_ROOT_PASSWORD" exec mysqldump --user=root --single-transaction --quick --no-tablespaces --set-gtid-purged=OFF --hex-blob -- "$MYSQL_DATABASE"'
$ssh = [Diagnostics.ProcessStartInfo]::new((Get-Command ssh -CommandType Application).Source)
$ssh.RedirectStandardOutput = $true
$ssh.RedirectStandardError = $true
foreach ($argument in '-T', '-o', 'BatchMode=yes', '-o', 'ConnectTimeout=20',
    '-o', 'ServerAliveInterval=15', '-o', 'ServerAliveCountMax=3', '-o', 'IdentitiesOnly=yes',
    '-o', 'StrictHostKeyChecking=yes', '-o', "UserKnownHostsFile=$($config.KnownHosts)",
    '-i', $config.IdentityFile, "$($config.User)@$($config.Host)", $command) {
    $ssh.ArgumentList.Add($argument)
}

$buffer = [IO.MemoryStream]::new()
$process = [Diagnostics.Process]::Start($ssh)
try {
    $errors = $process.StandardError.ReadToEndAsync()
    $gzip = [IO.Compression.GZipStream]::new($buffer, [IO.Compression.CompressionLevel]::Optimal, $true)
    try { $process.StandardOutput.BaseStream.CopyTo($gzip) }
    finally { $gzip.Dispose() }
    $process.WaitForExit()
    $null = $errors.GetAwaiter().GetResult()
    if ($process.ExitCode -ne 0 -or $buffer.Length -lt 100) {
        throw "The staging database dump failed (SSH exit $($process.ExitCode))."
    }

    $sealed = [Security.Cryptography.ProtectedData]::Protect(
        $buffer.ToArray(), $null, [Security.Cryptography.DataProtectionScope]::CurrentUser)
    $timestamp = (Get-Date).ToUniversalTime().ToString('yyyyMMddTHHmmssfffZ')
    $destination = Join-Path $config.OutputDirectory "reuse-uitm-staging-$timestamp.sql.gz.dpapi"
    $temporary = "$destination.partial"
    try {
        [IO.File]::WriteAllBytes($temporary, $sealed)
        [IO.File]::Move($temporary, $destination)
    }
    finally {
        if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary }
    }
    Write-Output $destination
}
finally {
    $process.Dispose()
    $buffer.Dispose()
}
