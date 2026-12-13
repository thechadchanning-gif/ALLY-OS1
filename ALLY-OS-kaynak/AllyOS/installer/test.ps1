# End-to-end check on a clean Windows machine: install, open every screen, launch, uninstall.
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot
$out = Join-Path $root "test-output"
New-Item -ItemType Directory -Force $out | Out-Null
$app = "$env:LOCALAPPDATA\Programs\AllyOS"
$run = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
function Check($condition, $what) { if (-not $condition) { throw "BASARISIZ: $what" }; Write-Host "OK: $what" }

$p = Start-Process "$root\dist\ALLY-OS-SETUP.exe" -Wait -PassThru -ArgumentList `
    "/VERYSILENT", "/SUPPRESSMSGBOXES", "/TASKS=desktopicon,autostart", "/LOG=$out\kurulum.log"
Check ($p.ExitCode -eq 0) "kurulum"
Check (Test-Path "$app\AllyOS.exe") "uygulama dosyasi"
Check (Test-Path "$([Environment]::GetFolderPath('Desktop'))\ALLY OS.lnk") "masaustu kisayolu"
Check ((Get-ItemProperty $run).AllyOS -like "*AllyOS.exe*") "otomatik baslatma kaydi"

$p = Start-Process "$app\AllyOS.exe" -ArgumentList "--selftest", "`"$out`"" -PassThru
$done = $p.WaitForExit(120000)
if (Test-Path "$out\selftest-error.txt") { Get-Content "$out\selftest-error.txt" }
Check ($done -and $p.ExitCode -eq 0) "butun ekranlar aciliyor"
Check ((Get-ChildItem "$out\*.png").Count -ge 16) "ekran goruntuleri"

$p = Start-Process "$app\AllyOS.exe" -PassThru
Start-Sleep 15
Check (-not $p.HasExited) "normal acilis 15 saniye calisiyor"
Copy-Item "$env:LOCALAPPDATA\AllyOS\allyos.log" $out -ErrorAction SilentlyContinue
Check (-not (Select-String -Path "$out\allyos.log" -Pattern "ERROR unhandled" -Quiet -ErrorAction SilentlyContinue)) "acilista yakalanmamis hata yok"

# Uninstall while the app is still running.
$u = Start-Process "$app\unins000.exe" -ArgumentList "/VERYSILENT", "/SUPPRESSMSGBOXES", "/LOG=$out\kaldirma.log" -PassThru -Wait
Start-Sleep 10
Check ($p.HasExited) "kaldirma uygulamayi kapatti"
Check (-not (Test-Path "$app\AllyOS.exe")) "dosyalar kaldirildi"
Check ($null -eq (Get-ItemProperty $run -ErrorAction SilentlyContinue).AllyOS) "baslangic kaydi silindi"
