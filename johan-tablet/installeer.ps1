# Johan-tablet: zet AgOpenGPS (Johan-versie) en de tablet in een keer klaar, of werkt het programma bij.
# Start via Installeer.cmd (dubbelklik). Draait in twee delen:
#   1. als de gebruiker die rijdt: gegevens, eigen instellingen, opstart en snelkoppeling, meldingen;
#   2. als beheerder (een keer "Ja" op de Windows-vraag): programma, energie, updates, tijdzone,
#      netwerkpoort naar de stuurprint, firewall, Tailscale en RustDesk.
# Een tweede keer draaien vervangt alleen het programma; percelen, lijnen en instellingen blijven staan.
# Alleen ASCII in dit bestand: Windows PowerShell 5.1 leest het anders verkeerd.
param(
    [switch]$Beheerder,        # intern: het beheerdersdeel
    [string]$Log,              # intern: gedeeld logbestand van beide delen
    [switch]$Proef,            # proefstand: alles in $ProefMap, niets aan Windows veranderen
    [string]$ProefMap,
    [switch]$GeenVenster       # geen eindvenster en GPS niet starten (voor een proef)
)

$ErrorActionPreference = "Stop"
$pakket = $PSScriptRoot

if ($Proef) {
    if (-not $ProefMap) { throw "Proefstand vraagt -ProefMap" }
    $programmaMap = Join-Path $ProefMap "AgOpenGPS"
    $dataMap = Join-Path $ProefMap "Documenten\AgOpenGPS"
    $opstartMap = Join-Path $ProefMap "Opstart"
    $bureaublad = Join-Path $ProefMap "Bureaublad"
} else {
    $programmaMap = "C:\AgOpenGPS"
    $dataMap = Join-Path ([Environment]::GetFolderPath("MyDocuments")) "AgOpenGPS"
    $opstartMap = [Environment]::GetFolderPath("Startup")
    $bureaublad = [Environment]::GetFolderPath("Desktop")
}
$exe = Join-Path $programmaMap "AgOpenGPS.exe"
if (-not $Log) { $Log = Join-Path $env:PUBLIC "johan-tablet-installatie.log" }
if ($Proef) { $Log = Join-Path $ProefMap "installatie.log" }

function Schrijf([string]$soort, [string]$tekst) {
    Add-Content -Path $Log -Value "$soort|$tekst" -Encoding UTF8
    Write-Host ("{0,-4} {1}" -f $soort, $tekst)
}
# Run a step; a failure is logged and the rest carries on
function Stap([string]$naam, [scriptblock]$werk) {
    try {
        $uit = & $werk
        Schrijf "OK" ($naam + $(if ($uit) { ": $uit" } else { "" }))
    } catch {
        Schrijf "FOUT" "${naam}: $($_.Exception.Message)"
    }
}
# Something that changes Windows itself: skipped (only logged) in the proef stand
function Windows([string]$wat, [scriptblock]$werk) {
    if ($Proef) { return "(proef, niet uitgevoerd) $wat" }
    & $werk | Out-Null
    return $wat
}
function ZetReg([string]$pad, [string]$naam, $waarde, [string]$soort = "DWord") {
    if (-not (Test-Path $pad)) { New-Item -Path $pad -Force | Out-Null }
    New-ItemProperty -Path $pad -Name $naam -Value $waarde -PropertyType $soort -Force | Out-Null
}

# ======================================================================= beheerdersdeel
if ($Beheerder) {
    Stap "Programma naar $programmaMap" {
        $bron = Join-Path $pakket "programma"
        if (-not (Test-Path (Join-Path $bron "AgOpenGPS.exe"))) { throw "geen programma in het pakket" }
        New-Item -ItemType Directory -Force $programmaMap | Out-Null
        robocopy $bron $programmaMap /E /R:2 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
        if ($LASTEXITCODE -ge 8) { throw "kopieren mislukt (robocopy $LASTEXITCODE)" }
        $lock = Join-Path $programmaMap "johan.lock"
        if (-not (Test-Path $lock)) { Set-Content $lock "Johan-stand. Verwijder dit bestand voor de gewone AgOpenGPS." -Encoding UTF8 }
        $versie = Join-Path $pakket "versie.txt"
        if (Test-Path $versie) { Copy-Item $versie $programmaMap -Force; "versie " + (Get-Content $versie -TotalCount 1) }
    }
    Stap "Schrijfrechten programmamap" {
        Windows "Gebruikers mogen in $programmaMap schrijven" { icacls $programmaMap /grant "*S-1-5-32-545:(OI)(CI)M" /T /Q }
    }
    Stap "Energie" {
        Windows "aan de lader nooit slapen en scherm altijd aan, op de accu scherm uit na 10 en slapen na 30 min, usb-poorten niet uitzetten" {
            powercfg /change standby-timeout-ac 0
            powercfg /change monitor-timeout-ac 0
            powercfg /change hibernate-timeout-ac 0
            powercfg /change monitor-timeout-dc 10
            powercfg /change standby-timeout-dc 30
            # USB selective suspend off: the GPS and the steering board must never drop out
            powercfg /setacvalueindex SCHEME_CURRENT 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 0
            powercfg /setdcvalueindex SCHEME_CURRENT 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 0
            powercfg /setactive SCHEME_CURRENT
        }
    }
    Stap "Windows-updates" {
        Windows "geen herstart zolang iemand ingelogd is, werktijd 6 tot 23 uur" {
            ZetReg "HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU" "NoAutoRebootWithLoggedOnUsers" 1
            ZetReg "HKLM:\SOFTWARE\Microsoft\WindowsUpdate\UX\Settings" "ActiveHoursStart" 6
            ZetReg "HKLM:\SOFTWARE\Microsoft\WindowsUpdate\UX\Settings" "ActiveHoursEnd" 23
            ZetReg "HKLM:\SOFTWARE\Microsoft\WindowsUpdate\UX\Settings" "SmartActiveHoursState" 0
        }
    }
    Stap "Tijdzone" {
        Windows "Nederlandse tijd" { Set-TimeZone -Id "W. Europe Standard Time" }
    }
    Stap "Firewall" {
        Windows "AgIO en AgOpenGPS mogen berichten van de stuurprint ontvangen (geen Windows-vraag op de trekker)" {
            foreach ($p in "AgIO", "AgOpenGPS") {
                $prog = Join-Path $programmaMap "$p.exe"
                Get-NetFirewallRule -DisplayName "Johan $p" -ErrorAction SilentlyContinue | Remove-NetFirewallRule
                New-NetFirewallRule -DisplayName "Johan $p" -Direction Inbound -Program $prog -Action Allow -Profile Any | Out-Null
            }
        }
    }
    Stap "Netwerkpoort naar de stuurprint" {
        # The AIO board talks UDP on 192.168.5.x. Only a wired port gets the fixed address; wifi stays as it is.
        $poorten = @(Get-NetAdapter -Physical -ErrorAction SilentlyContinue | Where-Object { $_.NdisPhysicalMedium -eq 14 })
        if ($poorten.Count -eq 0) { return "geen netwerkpoort gevonden; de print gaat dan via usb (niets nodig)" }
        $p = $poorten[0]
        $al = Get-NetIPAddress -InterfaceIndex $p.ifIndex -AddressFamily IPv4 -ErrorAction SilentlyContinue | Where-Object { $_.IPAddress -like "192.168.5.*" }
        if ($al) { return "$($p.Name) heeft al $($al.IPAddress)" }
        Windows "$($p.Name) krijgt 192.168.5.10" {
            Set-NetIPInterface -InterfaceIndex $p.ifIndex -Dhcp Disabled
            Get-NetIPAddress -InterfaceIndex $p.ifIndex -AddressFamily IPv4 -ErrorAction SilentlyContinue | Remove-NetIPAddress -Confirm:$false
            New-NetIPAddress -InterfaceIndex $p.ifIndex -IPAddress 192.168.5.10 -PrefixLength 24 | Out-Null
        }
    }
    Stap "Tailscale (meekijken op afstand, netwerk)" {
        $msi = Get-ChildItem (Join-Path $pakket "extra") -Filter "tailscale*.msi" -ErrorAction SilentlyContinue | Select-Object -First 1
        if (-not $msi) { return "niet in het pakket, overgeslagen" }
        Windows "geinstalleerd; inloggen doet Johan zelf" {
            $p = Start-Process msiexec.exe -ArgumentList "/i `"$($msi.FullName)`" /quiet /norestart" -Wait -PassThru
            if ($p.ExitCode -ne 0 -and $p.ExitCode -ne 3010) { throw "msiexec $($p.ExitCode)" }
        }
    }
    Stap "RustDesk (scherm delen, alleen als Johan het opent)" {
        $rd = Get-ChildItem (Join-Path $pakket "extra") -Filter "rustdesk*.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
        if (-not $rd) { return "niet in het pakket, overgeslagen" }
        Windows "geinstalleerd; de achtergronddienst staat uit, meekijken kan alleen met RustDesk open" {
            Start-Process $rd.FullName -ArgumentList "--silent-install" -Wait
            Start-Sleep 5
            $dienst = Get-Service RustDesk -ErrorAction SilentlyContinue
            if ($dienst) { Stop-Service RustDesk -Force -ErrorAction SilentlyContinue; Set-Service RustDesk -StartupType Manual }
        }
    }
    exit 0
}

# ======================================================================= gebruikersdeel
Remove-Item $Log -ErrorAction SilentlyContinue
Schrijf "INFO" "Johan-tablet $(Get-Date -Format 'd-M-yyyy HH:mm'), gebruiker $env:USERNAME"

# The program must be closed, otherwise it writes its settings over ours when it stops
if (-not $Proef) {
    Add-Type -AssemblyName System.Windows.Forms
    while (Get-Process AgOpenGPS, AgIO -ErrorAction SilentlyContinue) {
        $a = [System.Windows.Forms.MessageBox]::Show("Sluit eerst het GPS-programma af (aan/uit-knop rechtsboven) en klik dan op OK.", "Johan-tablet", "OKCancel", "Information")
        if ($a -ne "OK") { Schrijf "FOUT" "Gestopt: het GPS-programma stond nog open"; exit 1 }
    }
}

$nieuw = -not (Test-Path (Join-Path $dataMap "Environment\DefaultEnvironment.xml"))
Schrijf "INFO" $(if ($nieuw) { "Eerste installatie" } else { "Bijwerken: percelen, lijnen en instellingen blijven staan" })

Stap "Percelen, trekkers en werktuigen" {
    # Only what is not there yet: a field folder that exists is never touched, other files are never overwritten
    $bron = Join-Path $pakket "gegevens"
    $nieuweBestanden = 0; $nieuwePercelen = 0
    foreach ($b in Get-ChildItem $bron -Recurse -File) {
        $rel = $b.FullName.Substring($bron.Length + 1)
        if ($rel -like "Fields\*") {
            $perceel = $rel.Split('\')[1]
            if ($script:bestaand -eq $null) { $script:bestaand = @{} }
            if (-not $script:bestaand.ContainsKey($perceel)) { $script:bestaand[$perceel] = Test-Path (Join-Path $dataMap "Fields\$perceel") }
            if ($script:bestaand[$perceel]) { continue }
        }
        $doel = Join-Path $dataMap $rel
        if (Test-Path $doel) { continue }
        New-Item -ItemType Directory -Force (Split-Path $doel) | Out-Null
        Copy-Item $b.FullName $doel
        $nieuweBestanden++
    }
    if ($script:bestaand) { $nieuwePercelen = @($script:bestaand.Values | Where-Object { -not $_ }).Count }
    "$nieuwePercelen nieuwe percelen, $nieuweBestanden bestanden in $dataMap"
}

Stap "Instellingen van het programma" {
    $envXml = Join-Path $dataMap "Environment\DefaultEnvironment.xml"
    $x = Get-Content $envXml -Raw
    $waarden = [ordered]@{ "setWindow_isKioskMode" = "True"; "setDisplay_isTermsAccepted" = "True"; "setDisplay_isAutoStartAgIO" = "True";
                           "setDisplay_isAutoResumeField" = "True"; "setDisplay_isDriverMode" = "True"; "setDisplay_isStartScreen" = "True";
                           "setDisplay_isJohanIcons" = "True" }
    if ($nieuw) { $waarden["setMenu_isSimulatorOn"] = "False" }
    foreach ($naam in $waarden.Keys) {
        $patroon = "(<setting name=`"$naam`" serializeAs=`"String`">\s*<value>)(True|False)(</value>)"
        if ($x -match $patroon) { $x = [regex]::Replace($x, $patroon, "`${1}$($waarden[$naam])`${3}") }
    }
    Set-Content $envXml $x -Encoding UTF8 -NoNewline
    "Johan-stand aan" + $(if ($nieuw) { ", simulator uit" } else { "" })
}

Stap "Trekker en taal" {
    $sleutel = "HKCU:\SOFTWARE\AgOpenGPS"
    if (-not $nieuw -and (Test-Path $sleutel)) { return "bestond al, niet veranderd" }
    $begin = Join-Path $pakket "beginwaarden.txt"   # regels naam=waarde, gemaakt door maak-pakket.ps1
    $paren = @{}
    foreach ($r in Get-Content $begin) { $i = $r.IndexOf('='); if ($i -gt 0) { $paren[$r.Substring(0, $i)] = $r.Substring($i + 1) } }
    Windows "trekker $($paren['VehicleProfileName']), werktuig $($paren['ToolProfileName']), taal $($paren['Language'])" {
        foreach ($k in $paren.Keys) { ZetReg $sleutel $k $paren[$k] "String" }
    }
}

Stap "Starten met de tablet en snelkoppeling" {
    New-Item -ItemType Directory -Force $opstartMap, $bureaublad | Out-Null
    $shell = New-Object -ComObject WScript.Shell
    foreach ($lnk in (Join-Path $opstartMap "AgOpenGPS.lnk"), (Join-Path $bureaublad "GPS.lnk")) {
        $s = $shell.CreateShortcut($lnk)
        $s.TargetPath = $exe
        $s.WorkingDirectory = $programmaMap
        $s.IconLocation = "$exe,0"
        $s.Save()
    }
    "GPS start als de tablet aangaat; terug via GPS op het bureaublad"
}

Stap "Meldingen en toetsenbord" {
    Windows "geen Windows-meldingen over het scherm, aanraaktoetsenbord als er geen toetsenbord aan zit" {
        ZetReg "HKCU:\Software\Microsoft\Windows\CurrentVersion\PushNotifications" "ToastEnabled" 0
        ZetReg "HKCU:\Software\Microsoft\TabletTip\1.7" "EnableDesktopModeAutoInvoke" 1
        ZetReg "HKCU:\Software\Microsoft\TabletTip\1.7" "TipbandDesiredVisibility" 1
    }
}

# Second part as administrator; Windows asks once
if ($Proef) {
    & $PSCommandPath -Beheerder -Proef -ProefMap $ProefMap -Log $Log
} else {
    try {
        $p = Start-Process powershell.exe -Verb RunAs -Wait -PassThru -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Beheerder -Log `"$Log`""
        if ($p.ExitCode -ne 0) { Schrijf "FOUT" "Beheerdersdeel stopte met code $($p.ExitCode)" }
    } catch {
        Schrijf "FOUT" "Beheerdersdeel niet gedaan (geen Ja op de Windows-vraag): programma, energie, updates, netwerk"
    }
}

# ======================================================================= eindlijst
$regels = Get-Content $Log -Encoding UTF8
$fouten = @($regels | Where-Object { $_ -like "FOUT|*" }).Count
$tekst = ($regels | ForEach-Object {
    $d = $_.Split('|', 2)
    switch ($d[0]) { "OK" { "[ok]   " + $d[1] } "FOUT" { "[FOUT] " + $d[1] } default { $d[1] } }
}) -join "`r`n"
$tekst += "`r`n`r`nNog zelf doen (eenmalig):`r`n- Automatisch inloggen: Windows-toets, netplwiz, vinkje uit, wachtwoord intikken.`r`n- Tailscale: openen en inloggen (als het erop staat).`r`n- In het GPS-programma: Instellingen, Verbindingen instellen, poort van de print kiezen."
if (-not $Proef) { Set-Content (Join-Path $pakket "laatste-installatie.txt") $tekst -Encoding UTF8 -ErrorAction SilentlyContinue }

if (-not $GeenVenster -and -not $Proef) {
    Add-Type -AssemblyName System.Windows.Forms
    $kop = if ($fouten -eq 0) { "Klaar. Het GPS-programma start nu." } else { "Klaar, maar $fouten stap(pen) gingen mis. Het GPS-programma start nu." }
    [System.Windows.Forms.MessageBox]::Show("$kop`r`n`r`n$tekst", "Johan-tablet", "OK", $(if ($fouten -eq 0) { "Information" } else { "Warning" })) | Out-Null
    if (Test-Path $exe) { Start-Process $exe -WorkingDirectory $programmaMap }
}
Write-Host ""
Write-Host $tekst
exit $(if ($fouten -eq 0) { 0 } else { 1 })
