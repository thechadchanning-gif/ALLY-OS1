# Used by the build server; end users never run this.
param([string]$Version = "1.0.0", [string]$UpdateRepo = "")
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

dotnet publish src\AllyOS\AllyOS.csproj -c Release -r win-x64 --self-contained true -o publish `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none `
    -p:Version=$Version -p:UpdateRepo=$UpdateRepo
if ($LASTEXITCODE -ne 0) { throw "Derleme başarısız." }

$iscc = Get-ChildItem "${env:ProgramFiles(x86)}\Inno Setup *\ISCC.exe", "$env:ProgramFiles\Inno Setup *\ISCC.exe" -ErrorAction SilentlyContinue |
    Sort-Object FullName | Select-Object -Last 1
if (-not $iscc) { throw "Inno Setup bulunamadı." }
& $iscc.FullName /DAppVersion=$Version installer\AllyOS.iss
if ($LASTEXITCODE -ne 0) { throw "Installer oluşturulamadı." }
