# Maakt het tabletpakket (inhoud voor de usb-stick): bouwt AgOpenGPS en AgIO, en zet programma,
# percelen, profielen en startfoto's bij elkaar. Draait op de laptop.
#   -Uit      doelmap van het pakket (standaard gps-johan\tabletpakket, twee mappen boven deze repo)
#   -Data     AgOpenGPS-datamap waar percelen en profielen uit komen
#   -Extra    map met installatiebestanden van Tailscale en RustDesk (mogen ontbreken)
# Alleen ASCII in dit bestand: Windows PowerShell 5.1 leest het anders verkeerd.
param(
    [string]$Uit = (Join-Path $PSScriptRoot "..\..\..\tabletpakket"),
    [string]$Data = (Join-Path ([Environment]::GetFolderPath("MyDocuments")) "AgOpenGPS"),
    [string]$Extra = (Join-Path $PSScriptRoot "..\..\..\tabletpakket-extra"),
    [string]$Trekker = "New Holland T7.210",
    [switch]$NietBouwen
)
$ErrorActionPreference = "Stop"
$repo = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$bron = Join-Path $repo "SourceCode"
$Uit = [IO.Path]::GetFullPath($Uit)
$Extra = [IO.Path]::GetFullPath($Extra)

# 1. Build
if (-not $NietBouwen) {
    foreach ($proj in "AgIO\Source\AgIO.csproj", "GPS\AgOpenGPS.csproj") {
        Write-Host "Bouwen: $proj"
        dotnet build (Join-Path $bron $proj) -c Release -p:NoWarn=CA2024 -v:q -nologo | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "Bouwen mislukt: $proj" }
    }
}

# 2. Fresh package folder (keeps nothing from an earlier package)
if (Test-Path $Uit) { Remove-Item $Uit -Recurse -Force }
New-Item -ItemType Directory -Force $Uit | Out-Null
foreach ($f in "Installeer.cmd", "installeer.ps1", "LEESMIJ.txt") { Copy-Item (Join-Path $PSScriptRoot $f) $Uit }

# 3. Program: AgIO first, then AgOpenGPS on top (shared libraries come from the GPS build)
$prog = Join-Path $Uit "programma"
New-Item -ItemType Directory -Force $prog | Out-Null
robocopy (Join-Path $bron "AgIO\Source\bin\Release") $prog /E /XF *.pdb *.lock /NFL /NDL /NJH /NJS /NP | Out-Null
robocopy (Join-Path $bron "GPS\bin\Release\win-x64") $prog /E /XF *.pdb *.lock /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "Programma kopieren mislukt" }
foreach ($m in "AgOpenGPS.exe", "AgIO.exe") { if (-not (Test-Path (Join-Path $prog $m))) { throw "$m ontbreekt in het pakket" } }

# 4. Data: environment, startfotos, profiles (no .last backups), fields with boundary and aerial photo only
$geg = Join-Path $Uit "gegevens"
New-Item -ItemType Directory -Force "$geg\Environment" | Out-Null
Copy-Item "$Data\Environment\DefaultEnvironment.xml" "$geg\Environment\"
Copy-Item "$Data\Environment\startfotos" "$geg\Environment\" -Recurse
foreach ($m in "VehicleProfiles", "ToolProfiles", "AgIO") {
    New-Item -ItemType Directory -Force "$geg\$m" | Out-Null
    Get-ChildItem "$Data\$m" -File | Where-Object { $_.Extension -match '^\.(xml|XML)$' } | Copy-Item -Destination "$geg\$m"
}
$percelen = Get-ChildItem "$Data\Fields" -Directory | Where-Object { $_.Name -notlike "Proef*" }
foreach ($p in $percelen) {
    $d = Join-Path $geg "Fields\$($p.Name)"
    New-Item -ItemType Directory -Force $d | Out-Null
    foreach ($f in "Field.txt", "Boundary.txt", "Elevation.txt", "BackPic.png", "BackPic.txt") {
        if (Test-Path "$($p.FullName)\$f") { Copy-Item "$($p.FullName)\$f" $d }
    }
    # empty work records: no test coverage or test lines go to the tablet
    Set-Content "$d\TrackLines.txt" "`$TrackLines" -Encoding ASCII
    Set-Content "$d\Flags.txt" "`$Flags`r`n0" -Encoding ASCII
    Set-Content "$d\Contour.txt" "`$Contour" -Encoding ASCII
    Set-Content "$d\RecPath.txt" "`$RecPath`r`n0" -Encoding ASCII
    New-Item -ItemType File "$d\Sections.txt" -Force | Out-Null
}

# 5. Start values for the registry (tractor, tool, language)
$reg = Get-ItemProperty "HKCU:\SOFTWARE\AgOpenGPS"
@(
    "Language=nl",
    "WorkingDirectory=Default",
    "EnvironmentFileName=Default",
    "VehicleProfileName=$Trekker",
    "ProfileName=$Trekker",
    "ToolProfileName=$($reg.ToolProfileName)"
) | Set-Content (Join-Path $Uit "beginwaarden.txt") -Encoding ASCII
# point the environment at a field that is in the package
$envUit = "$geg\Environment\DefaultEnvironment.xml"
$x = Get-Content $envUit -Raw
$eerste = ($percelen | Select-Object -First 1).Name
if ($x -match '<setting name="setF_CurrentDir" serializeAs="String">\s*<value>([^<]*)</value>' -and -not ($percelen.Name -contains $Matches[1])) {
    $x = $x -replace '(<setting name="setF_CurrentDir" serializeAs="String">\s*<value>)[^<]*(</value>)', "`${1}$eerste`${2}"
    Set-Content $envUit $x -Encoding UTF8 -NoNewline
}

# 6. Extras (Tailscale, RustDesk) if present
if (Test-Path $Extra) {
    New-Item -ItemType Directory -Force "$Uit\extra" | Out-Null
    Get-ChildItem $Extra -File | Where-Object { $_.Name -match '^(tailscale.*\.msi|rustdesk.*\.exe)$' } | Copy-Item -Destination "$Uit\extra"
}

# 7. Version
$commit = git -C $repo rev-parse --short HEAD
$vuil = if (git -C $repo status --porcelain -- SourceCode) { " (met niet-gecommitte wijzigingen)" } else { "" }
@("$commit$vuil", "gemaakt $(Get-Date -Format 'd-M-yyyy HH:mm')") | Set-Content (Join-Path $Uit "versie.txt") -Encoding ASCII

$mb = [math]::Round((Get-ChildItem $Uit -Recurse -File | Measure-Object Length -Sum).Sum / 1MB)
Write-Host "Pakket klaar: $Uit ($mb MB, $($percelen.Count) percelen, versie $commit$vuil)"
Get-ChildItem "$Uit\extra" -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "  extra: $($_.Name)" }
