# Creates the local PostgreSQL role and database for Beirut Lights and stores the connection string in
# dotnet user-secrets (never in a project file). Safe to run again: it then just sets a new password.
# Asks once for the password of your PostgreSQL superuser ("postgres").
$ErrorActionPreference = 'Stop'
$psql = 'C:\Program Files\PostgreSQL\18\bin\psql.exe'
$project = Join-Path $PSScriptRoot '..\src\BeirutLights.Web'
$role = 'beirutlights'
$database = 'beirutlights'

# A new random password for the store's own role (letters and digits only).
$bytes = New-Object byte[] 24
[System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
$pw = ([Convert]::ToBase64String($bytes) -replace '[^A-Za-z0-9]', '')

$sql = Join-Path $env:TEMP ("bl-setup-" + [guid]::NewGuid().ToString('N') + '.sql')
@"
SELECT 'CREATE ROLE $role LOGIN' WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '$role') \gexec
ALTER ROLE $role LOGIN PASSWORD '$pw';
SELECT 'CREATE DATABASE $database OWNER $role TEMPLATE template0 ENCODING ''UTF8''' WHERE NOT EXISTS (SELECT 1 FROM pg_database WHERE datname = '$database') \gexec
"@ | Set-Content -Path $sql -Encoding ascii

try {
    Write-Host "Enter the password of the PostgreSQL user 'postgres':"
    & $psql -h localhost -U postgres -d postgres -v ON_ERROR_STOP=1 -q -f $sql
    if ($LASTEXITCODE -ne 0) { throw "psql failed (exit $LASTEXITCODE); nothing was saved." }
}
finally {
    Remove-Item $sql -Force -ErrorAction SilentlyContinue
}

dotnet user-secrets set "ConnectionStrings:Postgres" "Host=localhost;Port=5432;Database=$database;Username=$role;Password=$pw" --project $project | Out-Null
if ($LASTEXITCODE -ne 0) { throw "Could not save the connection string to user-secrets." }
$pw = $null
Write-Host "Done: database '$database' and role '$role' are ready; the connection string is saved in user-secrets." -ForegroundColor Green
