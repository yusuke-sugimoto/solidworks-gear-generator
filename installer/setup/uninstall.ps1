param([switch]$Elevated)
$ErrorActionPreference = 'Stop'
$guid = '{B8E0A3C5-6F0D-4B7E-9C52-3D1F7A64E9B2}'
$dst = Join-Path $env:ProgramFiles 'GearGen'
$regasm = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\RegAsm.exe'

if ($Elevated) {
    try {
        $dll = Join-Path $dst 'GearGen.AddIn.dll'
        if (Test-Path $dll) { Start-Process $regasm -ArgumentList "`"$dll`"", '/unregister', '/nologo', '/silent' -Wait -WindowStyle Hidden }
        if (Test-Path "HKLM:\SOFTWARE\SolidWorks\AddIns\$guid") { Remove-Item "HKLM:\SOFTWARE\SolidWorks\AddIns\$guid" -Recurse }
        # このツールが入れたファイルだけを消す
        foreach ($f in 'GearGen.exe', 'GearGen.exe.config', 'GearGen.AddIn.dll') { $q = Join-Path $dst $f; if (Test-Path $q) { Remove-Item $q -Force } }
        foreach ($n in 20, 32, 40, 64, 96, 128) { $q = Join-Path $dst "icons\gear$n.png"; if (Test-Path $q) { Remove-Item $q -Force } }
        foreach ($d in (Join-Path $dst 'icons'), $dst) { if ((Test-Path $d) -and -not (Get-ChildItem $d -Force)) { Remove-Item $d } }
        exit 0
    }
    catch { Write-Host "エラー: $($_.Exception.Message)" -ForegroundColor Red; Read-Host 'Enter キーで閉じます'; exit 1 }
}

if (Get-Process SLDWORKS, GearGen -ErrorAction SilentlyContinue) { Write-Host 'SOLIDWORKS と歯車ジェネレーターを終了してから、もう一度実行してください。' -ForegroundColor Yellow; exit 1 }
Write-Host '管理者の確認画面が出たら「はい」を選んでください。'
try { $p = Start-Process powershell -Verb RunAs -Wait -PassThru -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Elevated" }
catch { Write-Host 'キャンセルされました。何も変更していません。' -ForegroundColor Yellow; exit 1 }
if ($p.ExitCode -ne 0) { Write-Host 'アンインストールできませんでした。' -ForegroundColor Red; exit 1 }
$start = "HKCU:\Software\SolidWorks\AddInsStartup\$guid"
if (Test-Path $start) { Remove-Item $start -Recurse }
Write-Host 'アンインストールしました。作成した歯車のファイルはそのまま残っています。' -ForegroundColor Green
exit 0
