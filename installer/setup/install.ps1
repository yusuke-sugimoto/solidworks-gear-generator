param([switch]$Elevated)
$ErrorActionPreference = 'Stop'
$guid = '{B8E0A3C5-6F0D-4B7E-9C52-3D1F7A64E9B2}'
$name = '歯車ジェネレーター'
$src = Join-Path (Split-Path -Parent $PSScriptRoot) 'app'
$dst = Join-Path $env:ProgramFiles 'GearGen'
$regasm = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\RegAsm.exe'

if ($Elevated) {
    # 管理者として実行される部分: ファイルのコピーと、SOLIDWORKS へのアドイン登録
    try {
        New-Item -ItemType Directory -Force $dst | Out-Null
        Copy-Item (Join-Path $src '*') $dst -Recurse -Force
        # ダウンロードした ZIP の「ブロック」が残っていると、SOLIDWORKS がアドインを読み込めない
        Get-ChildItem $dst -Recurse -File | Unblock-File
        # 署名なし DLL の警告は動作に影響しないので表示しない
        $p = Start-Process $regasm -ArgumentList "`"$dst\GearGen.AddIn.dll`"", '/codebase', '/nologo', '/silent' -Wait -PassThru -WindowStyle Hidden
        if ($p.ExitCode -ne 0) { throw "アドインを登録できませんでした（RegAsm $($p.ExitCode)）。" }
        $key = "HKLM:\SOFTWARE\SolidWorks\AddIns\$guid"
        New-Item $key -Force | Out-Null
        New-ItemProperty $key -Name '(default)' -Value 1 -PropertyType DWord -Force | Out-Null
        New-ItemProperty $key -Name 'Title' -Value $name -PropertyType String -Force | Out-Null
        New-ItemProperty $key -Name 'Description' -Value '歯車・遊星歯車セットを作成します' -PropertyType String -Force | Out-Null
        exit 0
    }
    catch { Write-Host "エラー: $($_.Exception.Message)" -ForegroundColor Red; Read-Host 'Enter キーで閉じます'; exit 1 }
}

Write-Host "$name をインストールします。"
if (-not (Test-Path (Join-Path $src 'GearGen.AddIn.dll'))) { Write-Host 'ファイルが足りません。ZIP をすべて展開してから実行してください。' -ForegroundColor Red; exit 1 }
if (-not (Test-Path $regasm)) { Write-Host '.NET Framework 4.8（64 ビット）が見つかりません。' -ForegroundColor Red; exit 1 }
if (-not (Test-Path 'HKLM:\SOFTWARE\SolidWorks')) { Write-Host 'SOLIDWORKS が見つかりません。' -ForegroundColor Red; exit 1 }
if (Get-Process SLDWORKS, GearGen -ErrorAction SilentlyContinue) { Write-Host 'SOLIDWORKS と歯車ジェネレーターを終了してから、もう一度実行してください。' -ForegroundColor Yellow; exit 1 }

Write-Host '管理者の確認画面が出たら「はい」を選んでください。'
try { $p = Start-Process powershell -Verb RunAs -Wait -PassThru -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Elevated" }
catch { Write-Host 'キャンセルされました。何も変更していません。' -ForegroundColor Yellow; exit 1 }
if ($p.ExitCode -ne 0) { Write-Host 'インストールできませんでした。' -ForegroundColor Red; exit 1 }

# 起動時に読み込む設定（ユーザーごと）
$start = "HKCU:\Software\SolidWorks\AddInsStartup\$guid"
New-Item $start -Force | Out-Null
New-ItemProperty $start -Name '(default)' -Value 1 -PropertyType DWord -Force | Out-Null

Write-Host ''
Write-Host 'インストールしました。SOLIDWORKS を起動すると「ツール」メニューに「歯車ジェネレーター」が出ます。' -ForegroundColor Green
Write-Host '部品かアセンブリを開くと、リボンに「歯車」タブも出ます。'
exit 0
