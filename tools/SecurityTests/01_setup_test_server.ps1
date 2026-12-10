$ErrorActionPreference = "Stop"
$sp   = $PSScriptRoot
$pgb  = "C:\Program Files\PostgreSQL\17\bin"
$data = Join-Path $env:TEMP "dcm_audit_pg"
$bk   = Join-Path $env:TEMP "dcm_audit_backups"

if (Test-Path $data) { & "$pgb\pg_ctl.exe" stop -D $data -m fast 2>$null | Out-Null; Start-Sleep 2; Remove-Item -Recurse -Force $data }
New-Item -ItemType Directory -Force $bk | Out-Null

& "$pgb\initdb.exe" -D $data -U postgres -A trust -E UTF8 2>&1 | Select-Object -Last 2

# start in its own hidden process (a captured pg_ctl start never returns)
Start-Process -FilePath "$pgb\pg_ctl.exe" -ArgumentList @("start","-D",$data,"-o","`"-p 5433`"","-l",(Join-Path $data "server.log")) -WindowStyle Hidden | Out-Null
for ($i = 0; $i -lt 30; $i++) { & "$pgb\pg_isready.exe" -p 5433 2>$null | Out-Null; if ($LASTEXITCODE -eq 0) { break }; Start-Sleep 1 }
"pg ready: $($LASTEXITCODE -eq 0)"
& "$pgb\createdb.exe" -p 5433 -U postgres nasimaudit

$secret = [Convert]::ToBase64String((1..64 | ForEach-Object { Get-Random -Maximum 256 } | ForEach-Object { [byte]$_ }))
$settings = [ordered]@{
    ConnectionStrings = [ordered]@{ Default = "Host=localhost;Port=5433;Database=nasimaudit;Username=postgres;Password=unused" }
    Jwt     = [ordered]@{ Secret = $secret }
    Backup  = [ordered]@{ Folder = $bk; EncryptionPassword = "audit-backup-password"; PostgresBinDirectory = $pgb }
    Http    = [ordered]@{ Port = 5099 }
    Https   = [ordered]@{ Enabled = $false }
    Seed    = [ordered]@{ InitialAdminPassword = "Audit-Admin-2026x" }
    # a 1-minute block (the real default is 15) so that "the block ends by itself" can be tested without a long wait
    Security = [ordered]@{ BlockMinutes = 1 }
}
$settingsPath = Join-Path $sp "audit.settings.json"
[IO.File]::WriteAllText($settingsPath, ($settings | ConvertTo-Json -Depth 6), (New-Object Text.UTF8Encoding($false)))
"settings: $settingsPath"
