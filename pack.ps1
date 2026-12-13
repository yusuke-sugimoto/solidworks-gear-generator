# 配布用 ZIP を dist フォルダーに作成する
param([string]$SwApi)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$opt = @('-c', 'Release', '--nologo', '-v', 'q'); if ($SwApi) { $opt += "-p:SwApi=$SwApi" }
foreach ($p in 'GearGen', 'GearGen.AddIn') {
    dotnet build (Join-Path $root "$p\$p.csproj") @opt
    if ($LASTEXITCODE -ne 0) { throw "$p をビルドできませんでした。" }
}
$ver = ([xml](Get-Content (Join-Path $root 'GearGen\GearGen.csproj') -Raw -Encoding UTF8)).SelectSingleNode('//Version').InnerText
$name = "GearGen-$ver"
$stage = Join-Path $root "dist\$name"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force "$stage\app\icons" | Out-Null
Copy-Item "$root\GearGen\bin\Release\net48\GearGen.exe", "$root\GearGen\bin\Release\net48\GearGen.exe.config", "$root\GearGen.AddIn\bin\Release\net48\GearGen.AddIn.dll" "$stage\app"
Copy-Item "$root\GearGen.AddIn\icons\*.png" "$stage\app\icons"
Copy-Item "$root\installer\*" $stage -Recurse
Copy-Item "$root\LICENSE" "$stage\LICENSE.txt"
Copy-Item "$root\LICENSE-EXCEPTION.md" $stage
Compress-Archive $stage "$root\dist\$name.zip" -Force
Write-Host "作成しました: dist\$name.zip"
