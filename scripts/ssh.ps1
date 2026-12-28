# ssh.ps1 - the OpenSSH server of this Windows: its state, on, off, logins.
#
#   -Do State        what is set. Needs no rights; the keys are listed only
#                    for an administrator
#   -Do On           install it when it is missing, start it now and with
#                    Windows, open its port in the firewall
#   -Do Fix          On, and before it: host keys that are missing, the rights
#                    of the key files, a configuration sshd does not take
#                    (kept as sshd_config.bad, the default one in its place)
#   -Do Off          stop it, keep it from starting, close the port
#   -Do PasswordOn, PasswordOff
#                    logins with a password. Off only with a key in place
#   -Do AddKey, RemoveKey -Key BASE64
#                    a public key (the line, as UTF-8 in base64) for the
#                    administrators of this Windows
#
# Prints one line of JSON. Runs in the elevated helper. The window reads State by
# itself (SshReader.cs, the same rules) and asks here only when it cannot.
# The helper checks the key before it gets here.
#
# Copyright (c) 2026 Ga Hing Woo
# SPDX-License-Identifier: GPL-2.0-only
param(
    [Parameter(Mandatory = $true)][ValidateSet('State', 'On', 'Off', 'Fix', 'PasswordOn', 'PasswordOff', 'AddKey', 'RemoveKey')][string]$Do,
    [ValidatePattern('^[A-Za-z0-9+/=]*$')][string]$Key = ''
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$Data = Join-Path $env:ProgramData 'ssh'
$Config = Join-Path $Data 'sshd_config'
$KeyFile = Join-Path $Data 'administrators_authorized_keys'
$Rule = 'OpenSSH-Server-In-TCP'
$Own = Join-Path $env:ProgramFiles 'OpenSSH'      # where Maskrom Studio puts it
$code = $null; $detail = ''

function Stop-Here([string]$c, [string]$d = '') { $script:code = $c; $script:detail = $d; throw $c }
function Get-Sshd { Get-Service sshd -ErrorAction SilentlyContinue }
function Get-SshdExe {
    $p = (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Services\sshd' -ErrorAction SilentlyContinue).ImagePath
    if ($p) { [Environment]::ExpandEnvironmentVariables($p).Trim('"') }
}
# The lines of the configuration before its first Match block.
function Get-Global([string[]]$lines) {
    $n = 0
    while ($n -lt $lines.Count -and $lines[$n] -notmatch '^\s*Match\s') { $n++ }
    $n
}
function Get-Setting([string]$name, [string]$other) {
    try { $lines = @(Get-Content -LiteralPath $Config) } catch { return $other }
    $end = Get-Global $lines
    for ($i = 0; $i -lt $end; $i++) { if ($lines[$i] -match "^\s*$name\s+(\S+)") { return $Matches[1] } }
    $other
}
function Set-Setting([string]$name, [string]$value) {
    if (-not (Test-Path -LiteralPath $Config)) { Stop-Here 'no_config' $Config }
    $old = [IO.File]::ReadAllBytes($Config)
    $lines = New-Object System.Collections.Generic.List[string]
    Get-Content -LiteralPath $Config | ForEach-Object { $lines.Add($_) }
    $end = Get-Global $lines
    # sshd takes the first line of a name: the new one goes to the top.
    for ($i = $end - 1; $i -ge 0; $i--) { if ($lines[$i] -match "^\s*$name\s") { $lines.RemoveAt($i) } }
    $lines.Insert(0, "$name $value")
    [IO.File]::WriteAllLines($Config, $lines, (New-Object Text.UTF8Encoding $false))
    if (-not (Test-Config)) { [IO.File]::WriteAllBytes($Config, $old); Stop-Here 'config_refused' $said }
    if ((Get-Sshd).Status -eq 'Running') { Restart-Service sshd -Force }
}
function Get-Keys { @(Get-Content -LiteralPath $KeyFile -ErrorAction SilentlyContinue | ForEach-Object { $_.Trim() } | Where-Object { $_ -and $_ -notmatch '^#' }) }
function Set-Keys([string[]]$keys) {
    [IO.File]::WriteAllText($KeyFile, (($keys | ForEach-Object { "$_`n" }) -join ''), (New-Object Text.UTF8Encoding $false))
    Protect-File $KeyFile
}
# sshd ignores a key file that anybody else may write.
function Protect-File([string]$file) {
    & "$env:SystemRoot\System32\icacls.exe" $file /inheritance:r /grant '*S-1-5-32-544:F' '*S-1-5-18:F' | Out-Null
    if ($LASTEXITCODE) { Stop-Here 'rights_failed' "icacls $LASTEXITCODE" }
}
# Whether sshd takes the configuration; what it says goes to $script:said.
function Test-Config {
    $ErrorActionPreference = 'Continue'
    $script:said = (& (Get-SshdExe) -t -f $Config 2>&1 | ForEach-Object { "$_".Trim() }) -join " "
    $LASTEXITCODE -eq 0
}
function Repair-Files {
    $bin = Split-Path (Get-SshdExe)
    if (-not (Test-Path -LiteralPath $Data)) { New-Item -ItemType Directory $Data | Out-Null }
    $ErrorActionPreference = 'Continue'
    & (Join-Path $bin 'ssh-keygen.exe') -A 2>&1 | Out-Null      # makes only those that are missing
    $ErrorActionPreference = 'Stop'
    foreach ($f in @(Get-ChildItem -LiteralPath $Data -Filter 'ssh_host_*_key' -File)) { Protect-File $f.FullName }
    if (Test-Path -LiteralPath $KeyFile) { Protect-File $KeyFile }
    $default = Join-Path $bin 'sshd_config_default'
    if ((Test-Path -LiteralPath $Config) -and -not (Test-Config)) {
        if (-not (Test-Path -LiteralPath $default)) { Stop-Here 'config_refused' $said }
        Move-Item -LiteralPath $Config "$Config.bad" -Force
    }
    if (-not (Test-Path -LiteralPath $Config) -and (Test-Path -LiteralPath $default)) { Copy-Item -LiteralPath $default $Config }
}
# Its type and its content; the name behind them does not count.
function Get-KeyId([string]$line) { (($line -split '\s+') | Select-Object -First 2) -join ' ' }

try {
    $admin = (New-Object Security.Principal.WindowsPrincipal ([Security.Principal.WindowsIdentity]::GetCurrent())).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    if ($Do -ne 'State' -and -not $admin) { Stop-Here 'needs_rights' }
    $line = if ($Key) { [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($Key)).Trim() } else { '' }
    if ($Do -like '*Key' -and -not $line) { Stop-Here 'bad_key' }

    switch ($Do) {
        { $_ -in 'On', 'Fix' } {
            if (-not (Get-Sshd)) {
                $setup = Join-Path $Own 'install-sshd.ps1'
                if (Test-Path -LiteralPath $setup) {
                    & "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File $setup | Out-Null
                } else {
                    # from Windows Update, some minutes
                    try { Add-WindowsCapability -Online -Name 'OpenSSH.Server~~~~0.0.1.0' | Out-Null } catch { Stop-Here 'install_failed' $_.Exception.Message }
                }
                if (-not (Get-Sshd)) { Stop-Here 'install_failed' }
            }
            Set-Service sshd -StartupType Automatic
            if ($Do -eq 'Fix') { Repair-Files; if ((Get-Sshd).Status -eq 'Running') { Stop-Service sshd -Force } }
            if ((Get-Sshd).Status -ne 'Running') { try { Start-Service sshd } catch { Stop-Here 'start_failed' $_.Exception.Message } }
            $port = Get-Setting 'Port' '22'
            # Every profile: the network of a new board is mostly "Public".
            if (Get-NetFirewallRule -Name $Rule -ErrorAction SilentlyContinue) {
                Set-NetFirewallRule -Name $Rule -Enabled True -Action Allow -Profile Any -Protocol TCP -LocalPort $port
            } else {
                New-NetFirewallRule -Name $Rule -DisplayName 'OpenSSH Server (sshd)' -Direction Inbound -Action Allow -Protocol TCP -LocalPort $port -Profile Any | Out-Null
            }
        }
        'Off' {
            if (Get-Sshd) { Stop-Service sshd -Force; Set-Service sshd -StartupType Disabled }
            Get-NetFirewallRule -Name $Rule -ErrorAction SilentlyContinue | Set-NetFirewallRule -Enabled False
        }
        'PasswordOn' { Set-Setting 'PasswordAuthentication' 'yes' }
        'PasswordOff' {
            if (-not @(Get-Keys).Count) { Stop-Here 'no_key' }
            Set-Setting 'PasswordAuthentication' 'no'
        }
        'AddKey' {
            if (-not (Test-Path -LiteralPath $Data)) { Stop-Here 'no_config' $Data }
            $keys = @(Get-Keys)
            if (-not @($keys | Where-Object { (Get-KeyId $_) -ceq (Get-KeyId $line) }).Count) { Set-Keys ($keys + $line) }
        }
        'RemoveKey' {
            $keys = @(Get-Keys | Where-Object { (Get-KeyId $_) -cne (Get-KeyId $line) })
            if (-not $keys.Count -and (Get-Setting 'PasswordAuthentication' 'yes') -eq 'no') { Stop-Here 'last_key' }
            Set-Keys $keys
        }
    }
} catch {
    if (-not $code) { $code = 'failed'; $detail = $_.Exception.Message }
}
$s = Get-Sshd
$out = [ordered]@{
    schema    = 1
    error     = $code
    detail    = $detail
    installed = [bool]$s
    on        = [bool]($s -and $s.Status -eq 'Running')
    password  = (Get-Setting 'PasswordAuthentication' 'yes') -ne 'no'
    port      = [int](Get-Setting 'Port' '22')
    keys      = $(if ($admin) { , @(Get-Keys) } else { $null })
}
$out | ConvertTo-Json -Compress
