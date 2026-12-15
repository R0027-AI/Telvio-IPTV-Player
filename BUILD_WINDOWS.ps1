#requires -Version 7
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$temp = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString()))

function Test-Engine($out,$arch) {
    $proc = Start-Process "$out/TelvioIPTVPlayer.exe" -ArgumentList "--test-engine $arch" -PassThru
    if (!$proc.WaitForExit(30000)) { $proc.Kill($true); throw "Timeout $arch" }
    if ($proc.ExitCode -ne 0) {
        Get-Content "$out/test-error.txt" -ErrorAction SilentlyContinue
        throw "$arch failed: $($proc.ExitCode)"
    }
    Write-Host "Passed $arch MPV, PiP and volume"
}
foreach ($arch in 'x86','x64') {
$out = Join-Path $temp.FullName $arch
# Generate an exact list of obsolete satellite DLLs, never delete entire language trees.
$full = Join-Path $temp.FullName "full-$arch"
dotnet publish src/TelvioIPTV/TelvioIPTV.csproj -c Release -r "win-$arch" "-p:Platform=$arch" -p:FullLocaleBaseline=true --self-contained true -o $full
if ($LASTEXITCODE -ne 0) { throw 'Baseline publish failed' }
dotnet publish src/TelvioIPTV/TelvioIPTV.csproj -c Release -r "win-$arch" "-p:Platform=$arch" --self-contained true -o $out
if ($LASTEXITCODE -ne 0) { throw 'Publish failed' }
$unused = 'cs','de','es','fr','it','ja','ko','pl','pt-BR','tr','zh-Hans','zh-Hant'
$removed = @()
$cleanup = foreach ($locale in $unused) {
    foreach ($file in (Get-ChildItem "$full/$locale" -Filter '*.resources.dll' -File)) {
        $removed += $file
        'Delete "$INSTDIR\' + $locale + '\' + $file.Name + '"'
    }
    'RMDir "$INSTDIR\' + $locale + '"'
    if (Test-Path "$out/$locale") { throw "Unexpected locale $locale" }
}
# Only clean files from the known previous publish layout on upgrade.
$cleanup += foreach ($file in (Get-ChildItem $full -File -Recurse)) {
    if ($file.DirectoryName -ne $full -and $file.Directory.Name -ne 'ru') { continue }
    $relative = [IO.Path]::GetRelativePath($full,$file.FullName)
    if (!(Test-Path "$out/$relative")) { 'Delete "$INSTDIR\' + $relative + '"' }
}
$cleanup += 'RMDir "$INSTDIR\ru"'
$cleanup | Set-Content "locales-$arch.nsh" -Encoding utf8BOM
$bundle = @(Get-ChildItem $out -File -Recurse)
if ($bundle.Count -ne 1 -or $bundle[0].Name -ne 'TelvioIPTVPlayer.exe') {
    throw "Unexpected bundle contents: $($bundle.Name)"
}
Write-Host "Bundle test $arch $(@(Get-ChildItem $full -File -Recurse).Count) files to 1, $($bundle[0].Length) bytes"
Write-Host "Locale test $arch removed $($removed.Count) files, $(($removed | Measure-Object Length -Sum).Sum) bytes"
$asset = if ($arch -eq 'x86') { 'mpv-v0.42.0-i686-w64-mingw32' } else { 'libmpv-v0.42.0-x86_64-w64-mingw32-lgpl' }
$url = "https://github.com/mpv-player/mpv/releases/download/v0.42.0/$asset.zip"
Invoke-WebRequest $url -OutFile "$temp/$asset.zip"
Expand-Archive "$temp/$asset.zip" "$temp/$asset"
$engine = if ($arch -eq 'x86') { 'mpv.exe' } else { 'libmpv-2.dll' }
Get-ChildItem "$temp/$asset" -Recurse -File | Where-Object { $_.Name -eq $engine -or $_.Extension -eq '.dll' } | Copy-Item -Destination $out
Copy-Item Licenses $out -Recurse
if ($arch -eq 'x86') {
    Remove-Item "$out/Licenses/FFmpeg-build.txt"
    & "$out/mpv.exe" --no-config --version | Set-Content "$out/Licenses/mpv-build.txt"
    Get-ChildItem "$temp/$asset" -Recurse -File -Include 'COPYING*','LICENSE*' | Copy-Item -Destination "$out/Licenses"
}
# Collect runtime notices from the packages actually selected by the SDK.
Get-ChildItem "$out/Licenses" -Directory -Filter "*win-x64*" | Rename-Item -NewName { $_.Name.Replace("win-x64","reference") }
$packages = @((Get-Content src/TelvioIPTV/obj/project.assets.json -Raw | ConvertFrom-Json -AsHashtable).packageFolders.Keys) + @("$env:ProgramFiles/dotnet/packs", "$env:DOTNET_ROOT/packs")
foreach ($package in 'microsoft.netcore.app.host','microsoft.netcore.app.runtime','microsoft.windowsdesktop.app.runtime') {
    $name = "$package.win-$arch"
    $versions = foreach ($folder in $packages) { Get-ChildItem "$folder/$name" -Directory -Filter '8.0.*' -ErrorAction SilentlyContinue }
    $selected = $versions | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
    if (!$selected) { Write-Warning "Using shared license for $name"; continue }
    $dest = New-Item -ItemType Directory "$out/Licenses/$name-$($selected.Name)"
    Get-ChildItem $selected.FullName -File | Where-Object Name -Match '^(LICENSE|THIRD-PARTY)' | Copy-Item -Destination $dest.FullName
}
foreach ($lang in 'en','ru','uz') {
  Copy-Item "Terms/$lang.txt" "$out/Licenses/EULA-$lang.txt"
  if ((Get-FileHash "Terms/$lang.txt").Hash -ne (Get-FileHash "$out/Licenses/EULA-$lang.txt").Hash) { throw "Terms changed $lang" }
}
foreach ($name in 'TelvioIPTVPlayer.exe',$engine,'Licenses/EULA-uz.txt') {
  if (!(Test-Path "$out/$name")) { throw "Missing $name" }
}
$lines = foreach ($item in (Get-ChildItem $out -Recurse | Sort-Object { $_.FullName.Length } -Descending)) {
  $action = if ($item.PSIsContainer) { 'RMDir' } else { 'Delete' }
  $relative = [IO.Path]::GetRelativePath($out,$item.FullName).Replace('$','$$')
  $action + ' "$INSTDIR\' + $relative + '"'
}
$lines | Set-Content "remove-$arch.nsh" -Encoding utf8BOM

Test-Engine $out $arch
}
$compiler = 'C:\Program Files (x86)\NSIS\makensis.exe'
if (!(Test-Path $compiler)) { $compiler = 'makensis.exe' }
foreach ($arch in 'x86','x64') {
    & $compiler /INPUTCHARSET UTF8 "/DARCH=$arch" "/DPAYLOAD=$temp\$arch" setup.nsi
    if ($LASTEXITCODE -ne 0) { throw "Installer build failed for $arch" }
}
if ($env:GITHUB_ACTIONS -eq "true") {
$installed = "$temp\installed"
Copy-Item "$temp/full-x64" $installed -Recurse
Set-Content "$installed/de/user.txt" 'keep'
$setup = Start-Process .\Telvio-IPTV-Player-1.1.0-x64-Setup.exe -ArgumentList "/S /D=$installed" -PassThru -Wait
if ($setup.ExitCode -ne 0 -or (Test-Path "$installed/mpv.exe")) { throw "Installer selection failed" }
if (!(Test-Path "$installed/de/user.txt")) { throw "Unexpected cleanup" }
foreach ($locale in $unused) {
    if (Test-Path "$installed/$locale/*.resources.dll") { throw "Old satellite left in $locale" }
}
foreach ($file in (Get-ChildItem "$temp/x64/Licenses" -File -Recurse)) {
    $relative = [IO.Path]::GetRelativePath("$temp/x64",$file.FullName)
    if ((Get-FileHash $file.FullName).Hash -ne (Get-FileHash "$installed/$relative").Hash) { throw "License mismatch $relative" }
}
if (@(Get-ChildItem $installed -File).Count -ne 3) { throw "Unexpected installed files: $((Get-ChildItem $installed -File).Name)" }
Write-Host "Upgrade and license hashes passed"
Test-Engine $installed x64
Start-Process "$installed\Uninstall.exe" -ArgumentList "/S _?=$installed" -Wait
if (Test-Path "$installed/TelvioIPTVPlayer.exe") { throw "Uninstall failed" }
}
if ($env:GITHUB_ACTIONS -eq "true") {
    $test86 = "$temp\installed86"
    $result = Start-Process .\Telvio-IPTV-Player-1.1.0-x86-Setup.exe -ArgumentList "/S /D=$test86" -PassThru -Wait
    if ($result.ExitCode -ne 0 -or !(Test-Path "$test86/mpv.exe")) { throw "x86 install failed" }
    Test-Engine $test86 x86
    Start-Process "$test86\Uninstall.exe" -ArgumentList "/S _?=$test86" -Wait
    if (Test-Path "$test86/TelvioIPTVPlayer.exe") { throw "x86 uninstall failed" }
}
Remove-Item -LiteralPath $temp.FullName -Recurse -Force
