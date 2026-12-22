$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$server = Join-Path $root '.tools/mysql-8.4.13-winx64/bin/mysqld.exe'
$state = Join-Path $root '.mysql'
$data = Join-Path $state 'data'
$settings = Join-Path $state 'connection.json'
$bootstrap = Join-Path $state 'bootstrap.sql'
$port = 3306

function Test-MySqlPort {
    $client = [Net.Sockets.TcpClient]::new()
    try { $client.Connect('127.0.0.1', $port); return $true }
    catch [Net.Sockets.SocketException] { return $false }
    finally { $client.Dispose() }
}

if (!(Test-Path -LiteralPath $server)) { throw 'Extract the MySQL ZIP into .tools first.' }
if (Test-MySqlPort) {
    throw "Port $port already has a listener."
}
New-Item -ItemType Directory -Path $state -Force | Out-Null

if (!(Test-Path -LiteralPath $data)) {
    $appPassword = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
    $rootPassword = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
    @{
        ConnectionString = "Server=127.0.0.1;Port=$port;Database=reuse_uitm;User ID=reuse_app;Password=$appPassword;SslMode=Required"
        RootPassword = $rootPassword
    } | ConvertTo-Json | Set-Content -LiteralPath $settings
    @(
        "ALTER USER 'root'@'localhost' IDENTIFIED BY '$rootPassword';"
        'CREATE DATABASE reuse_uitm CHARACTER SET utf8mb4;'
        "CREATE USER 'reuse_app'@'127.0.0.1' IDENTIFIED BY '$appPassword';"
        "GRANT SELECT, INSERT, UPDATE, DELETE, CREATE, ALTER, INDEX, REFERENCES ON reuse_uitm.* TO 'reuse_app'@'127.0.0.1';"
    ) | Set-Content -LiteralPath $bootstrap -Encoding ascii

    & $server --no-defaults --initialize-insecure "--datadir=$data" "--log-error=$state/initialize.log"
    if ($LASTEXITCODE -ne 0) { throw 'MySQL initialization failed. See .mysql/initialize.log.' }
}

$arguments = @('--no-defaults', "--datadir=`"$data`"", '--bind-address=127.0.0.1', "--port=$port", '--mysqlx=OFF', "--log-error=`"$state/server.log`"")
if (Test-Path -LiteralPath $bootstrap) { $arguments += "--init-file=`"$bootstrap`"" }
$process = Start-Process -FilePath $server -ArgumentList $arguments -WindowStyle Hidden -PassThru
for ($attempt = 0; $attempt -lt 60; $attempt++) {
    if ($process.HasExited) { throw 'MySQL stopped during startup. See .mysql/server.log.' }
    if (Test-MySqlPort) {
        if (Test-Path -LiteralPath $bootstrap) { Remove-Item -LiteralPath $bootstrap }
        Write-Output "MySQL is listening on 127.0.0.1:$port (PID $($process.Id))."
        return
    }
    Start-Sleep -Milliseconds 500
}
throw 'MySQL did not become ready. See .mysql/server.log.'
