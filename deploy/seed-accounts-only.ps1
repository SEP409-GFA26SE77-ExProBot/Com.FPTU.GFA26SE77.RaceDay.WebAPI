<#
.SYNOPSIS
  Seed tai khoan + gia goi + promo RaceDay vao Docker Postgres (khong giai, khong nhan su).
.DESCRIPTION
  Chay deploy/sql/seed_accounts_only.sql: roles + admin, manager, cuong.le (Organizer,
  chua co giai) va 13 VDV, cung gia goi + promo. Chay sau khi DB da co schema (API da migrate, hoac
  01_create_schema.sql). Mac dinh XOA SACH du lieu cu (giu __EFMigrationsHistory) roi moi seed.
.PARAMETER KeepExistingData
  KHONG xoa du lieu cu, chi them tai khoan / gia goi / promo con thieu.
.PARAMETER PostgresContainer
  Ten container Postgres. Mac dinh: service postgres trong deploy/docker-compose.yml.
.EXAMPLE
  .\deploy\seed-accounts-only.ps1
.EXAMPLE
  .\deploy\seed-accounts-only.ps1 -KeepExistingData
#>

[CmdletBinding()]
param(
    [switch]$KeepExistingData,
    [string]$PostgresContainer
)

$ErrorActionPreference = "Stop"
$DeployDir = $PSScriptRoot
$ComposeFile = Join-Path $DeployDir "docker-compose.yml"
$SqlFile = Join-Path $DeployDir "sql\seed_accounts_only.sql"

function Write-Step([string]$msg) {
    Write-Host ""
    Write-Host "==> $msg" -ForegroundColor Cyan
}

function Resolve-ComposeService([string]$service, [string]$ancestorFilter) {
    if (Test-Path $ComposeFile) {
        Push-Location $DeployDir
        try {
            $id = (docker compose -f $ComposeFile ps -q $service 2>$null | Select-Object -First 1)
            if ($id) {
                return (docker inspect -f '{{.Name}}' $id).TrimStart('/')
            }
        }
        finally { Pop-Location }
    }
    if ($ancestorFilter) {
        return docker ps --filter "ancestor=$ancestorFilter" --format "{{.Names}}" 2>$null | Select-Object -First 1
    }
    return $null
}

if (-not (Test-Path $SqlFile)) {
    throw "Missing $SqlFile"
}

Write-Step "Resolve containers"
$pg = $PostgresContainer
if (-not $pg) { $pg = Resolve-ComposeService "postgres" "postgres:18-alpine" }
if (-not $pg) {
    foreach ($c in @("deploy-postgres-1", "raceday-postgres-1", "postgres")) {
        if (docker ps --format "{{.Names}}" | Where-Object { $_ -eq $c }) { $pg = $c; break }
    }
}
if (-not $pg) {
    throw "Postgres not found. Start: docker compose -f deploy/docker-compose.yml up -d postgres"
}
Write-Host "    postgres: $pg"

Write-Step "Wait pg_isready"
$ok = $false
for ($i = 0; $i -lt 30; $i++) {
    docker exec $pg pg_isready -U postgres -d postgres 2>$null | Out-Null
    if ($LASTEXITCODE -eq 0) { $ok = $true; break }
    Start-Sleep -Seconds 1
}
if (-not $ok) { throw "Postgres not ready: $pg" }

$psqlArgs = @('-X', '-U', 'postgres', '-d', 'postgres', '-v', 'ON_ERROR_STOP=1')
if ($KeepExistingData) {
    Write-Host "    -KeepExistingData: giu du lieu cu, chi them phan con thieu" -ForegroundColor Yellow
}
else {
    $psqlArgs += @('-v', 'reset=1')
    Write-Host "    Xoa sach du lieu cu (giai, dang ky, nhan su, ...) truoc khi seed" -ForegroundColor Yellow
}

# Do NOT pipe SQL through PowerShell stdin (Windows re-encodes -> mojibake).
# Copy UTF-8 file into the container, then psql -f.
Write-Step "Apply seed_accounts_only.sql (UTF-8 docker cp)"
$remoteSql = "/tmp/raceday_seed_accounts_only.sql"
docker cp $SqlFile "${pg}:${remoteSql}"
if ($LASTEXITCODE -ne 0) { throw "docker cp failed" }

try {
    docker exec -e PGCLIENTENCODING=UTF8 $pg psql @psqlArgs -f $remoteSql | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "psql failed (exit $LASTEXITCODE). See the PostgreSQL error above." }
}
finally {
    docker exec $pg rm -f $remoteSql 2>$null | Out-Null
}

Write-Step "Done"
Write-Host ""
Write-Host 'Password ALL: MatKhau@123 (email verified, no OTP)' -ForegroundColor Green
Write-Host '  admin / admin@raceday.vn'
Write-Host '  manager / manager@raceday.vn'
Write-Host '  cuong.le / cuong.le@raceday.vn     (Organizer, chua co giai nao)'
Write-Host '  an.nguyen .. uyen.mai              (13 VDV, chua dang ky giai nao)'
Write-Host 'Co: gia goi theo thoi han, phu phi suc chua, promo RACEDAY10/20/50/99'
Write-Host 'Khong co: giai, nhan su (coord/vol/photo), thanh toan, goi da mua'
Write-Host ""
