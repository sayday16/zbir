param(
    [Parameter(Mandatory)]
    [ValidateSet('connect', 'create', 'restore', 'schedule')]
    [string] $Action,
    [string] $File
)

$ErrorActionPreference = 'Stop'
$folder = if ($env:ZBIR_BACKUPS) { $env:ZBIR_BACKUPS } else { Join-Path $HOME 'Zbir-backups' }
$addressFile = Join-Path $folder 'address.xml'
$image = 'postgres:17-alpine'
$keptCopies = 14

function Read-Address([string] $prompt) {
    $address = Read-Host $prompt -AsSecureString
    if ((ConvertTo-PlainText $address) -notmatch '^postgres(ql)?://') {
        throw 'Copy the whole address that starts with postgresql://'
    }
    $address
}

function ConvertTo-PlainText([securestring] $value) {
    [Net.NetworkCredential]::new('', $value).Password
}

function Invoke-Postgres([securestring] $address, [string] $command) {
    $env:DATABASE_ADDRESS = ConvertTo-PlainText $address
    try {
        docker run --rm --env DATABASE_ADDRESS --volume "${folder}:/backups" $image sh -c $command
        if ($LASTEXITCODE -ne 0) { throw 'The command failed. Check that Docker Desktop is running and the address is right.' }
    }
    finally {
        Remove-Item Env:DATABASE_ADDRESS
    }
}

function Save-Copy {
    if (-not (Test-Path $addressFile)) { throw 'Run .\backup-remote.ps1 connect first.' }
    $name = 'zbir-{0}.dump' -f [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss')
    Invoke-Postgres (Import-Clixml $addressFile) 'pg_dump --format=custom --no-owner --file=/backups/unfinished --dbname=$DATABASE_ADDRESS && pg_restore --list /backups/unfinished > /dev/null'
    Move-Item (Join-Path $folder 'unfinished') (Join-Path $folder $name)
    Get-ChildItem $folder -Filter 'zbir-*.dump' | Sort-Object Name -Descending | Select-Object -Skip $keptCopies | Remove-Item
    Write-Output "Backup is saved: $(Join-Path $folder $name)"
}

function Restore-Copy {
    if (-not $File -or -not (Test-Path (Join-Path $folder $File))) { throw "Pass the name of a file from $folder" }
    if ($File -notmatch '^[\w.-]+$') { throw 'Pass only the name of the file.' }
    $target = Read-Address 'Address of the new empty database'
    $tables = Invoke-Postgres $target 'psql --dbname=$DATABASE_ADDRESS --tuples-only --no-align --command=''select count(*) from pg_tables where schemaname = current_schema()'''
    if ("$tables".Trim() -ne '0') { throw 'This database is not empty. Nothing was changed.' }
    Invoke-Postgres $target "pg_restore --no-owner --exit-on-error --single-transaction --dbname=`$DATABASE_ADDRESS /backups/$File"
    Write-Output 'Data is restored. Run the "telegram restored" command before you start the app with this database.'
}

function Register-Schedule {
    $run = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument "-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$PSCommandPath`" create"
    $time = New-ScheduledTaskTrigger -Daily -At '12:00'
    $settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -RestartCount 5 -RestartInterval (New-TimeSpan -Hours 1)
    Register-ScheduledTask -TaskName 'Zbir backup' -Action $run -Trigger $time -Settings $settings -Force | Out-Null
    Write-Output 'A backup will be created every day at 12:00, or later when the computer is on.'
}

New-Item -ItemType Directory -Force $folder | Out-Null

switch ($Action) {
    'connect' { Read-Address 'Address of the database' | Export-Clixml $addressFile; Save-Copy }
    'create' { Save-Copy }
    'restore' { Restore-Copy }
    'schedule' { Register-Schedule }
}
