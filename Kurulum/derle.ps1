# Pivot dağıtım paketini hazırlar. Kullanım (proje klasöründe):  powershell -ExecutionPolicy Bypass -File Kurulum\derle.ps1
# Çıktı: Dagitim\PivotKurulum.exe (kurulum) ve Dagitim\Pivot.exe (kurmadan çalışan tek dosya)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$dist = Join-Path $root 'Dagitim'
$tek  = Join-Path $dist '_tek'
$env:Path = [Environment]::GetEnvironmentVariable('Path','Machine') + ';' + [Environment]::GetEnvironmentVariable('Path','User')

# 1) Tek dosya, .NET gerektirmeyen Pivot.exe (win-x64, self-contained, sıkıştırılmış)
if (Test-Path $tek) { Remove-Item $tek -Recurse -Force }
dotnet publish (Join-Path $root 'Pivot.csproj') -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none -o $tek -nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish başarısız' }

# 2) Kurulum programı: .NET Framework 4.x derleyicisi (her Windows'ta var), Pivot.exe içine gömülür
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$common = @('/nologo', '/target:winexe', '/optimize+', '/platform:anycpu',
    "/win32icon:$(Join-Path $root 'Assets\app.ico')", "/win32manifest:$(Join-Path $PSScriptRoot 'kurulum.manifest')",
    '/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll')
$kaldir = Join-Path $tek 'Kaldir.exe'
& $csc @common "/out:$kaldir" (Join-Path $PSScriptRoot 'PivotKurulum.cs')
if ($LASTEXITCODE -ne 0) { throw 'Kaldir.exe derlenemedi' }
& $csc @common "/out:$(Join-Path $dist 'PivotKurulum.exe')" `
    "/resource:$(Join-Path $tek 'Pivot.exe'),Pivot.exe" "/resource:$kaldir,Kaldir.exe" `
    (Join-Path $PSScriptRoot 'PivotKurulum.cs')
if ($LASTEXITCODE -ne 0) { throw 'Kurulum derlenemedi' }

Copy-Item (Join-Path $tek 'Pivot.exe') (Join-Path $dist 'Pivot.exe') -Force
Remove-Item $tek -Recurse -Force
Get-ChildItem $dist -File | ForEach-Object { '{0,-20} {1,8:N1} MB' -f $_.Name, ($_.Length / 1MB) }
