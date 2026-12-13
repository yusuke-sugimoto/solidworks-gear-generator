# 歯車ジェネレーター for SOLIDWORKS ／ SOLIDWORKS Gear Generator

**日本語** ｜ [English](README.en.md)

SOLIDWORKS（ソリッドワークス）で、平歯車・はすば歯車（ヘリカルギア）・うち歯車（内歯車・インターナルギア）・遊星歯車（プラネタリーギア）セットを自動で作図する、無料のツールです。
歯形は点をつないだ近似ではなく、インボリュートとトロコイドの数式（方程式駆動曲線）で描きます。作った 3D モデルは、3D プリンターやロボコンの歯車設計にも使えます。

*Free and open-source involute gear generator for SOLIDWORKS: spur, helical, internal and planetary gear sets. See [README.en.md](README.en.md).*

![遊星歯車セット](docs/planetary.png)

## できること

- 外歯車・うち歯車、平歯車・はすば歯車（右／左ねじれ）・山歯歯車（ヘリングボーン）
- 転位、バックラッシュ、歯元 R、切り下げ（外歯車は、工具で削ったときと同じ形になります）
- 遊星歯車セット
  - 歯数と減速比のどれかを変えると、残りを自動で計算（値ごとに「固定」できます）
  - 組み立てられない組み合わせは、作る前に検出
  - 部品ファイル 3 つと、配置済みのアセンブリを出力し、干渉チェックまで実行
- スケッチはすべて完全拘束

![はすば・遊星 4 個](docs/planetary-helical.png)

## 動作環境

- Windows 64 ビット、.NET Framework 4.8（Windows 11 には標準で入っています）
- SOLIDWORKS（使いたいエディションを各自でご用意ください）
  - 試したのは **SOLIDWORKS for Makers の Windows 版**（Design Professional for Makers 2027 SP0、3DEXPERIENCE R2027x）だけです。
  - ほかのエディションやバージョンは試していません。動いた・動かなかったの報告は歓迎しますが、義務ではありません。
  - ブラウザー版（xDesign など）では使えません。
  - for Makers の[公式 FAQ](https://www.solidworks.com/solution/solidworks-makers/3dexperience-solidworks-makers) には、サードパーティ製アドインとは互換性がないと書かれています。試した環境では動きましたが、メーカーのサポートは期待できません。アドインを入れず、`GearGen.exe` を直接起動しても使えます。

## インストール

1. [Releases](https://github.com/yusuke-sugimoto/solidworks-gear-generator/releases/latest) から ZIP をダウンロードし、**すべて展開**します。
2. SOLIDWORKS を終了します。
3. `install.bat` をダブルクリックし、管理者の確認画面で「はい」を選びます。
4. SOLIDWORKS を起動すると、「ツール」メニューに「歯車ジェネレーター」が出ます。部品かアセンブリを開くと、リボンに「歯車」タブも出ます。

署名のないソフトなので、Windows の警告が出ることがあります。気になる場合は、ソースを確認して自分でビルドしてください。

メニューに出ないときは、「ツール」→「アドイン」で「歯車ジェネレーター」にチェックを入れてください。
消すときは `uninstall.bat` を実行します。作った歯車のファイルは残ります。

## 使うときの注意

- **作成前に、開いているファイルを保存してください。** 外部から SOLIDWORKS を操作するため、開発中に SOLIDWORKS が落ちたことがあります（対策後は連続 40 回の作成に成功しています）。
- 作成中は SOLIDWORKS を操作しないでください。ほかのソフトは使えます。
- 遊星歯車セットの部品は「固定」で配置します。動かすときは、太陽歯車と遊星歯車を「非固定」にして合致を付けてください。キャリアは作りません。
- バックラッシュ `j` は、噛み合う 2 枚の合計です。1 枚あたりの歯厚を `j/2` ずつ薄くします。
- うち歯車の歯元は、歯面と歯底円に接する円弧です（工具で削った形ではありません）。
- 強度計算はしていません。実際に使う前に、ご自身で確認してください。

## ビルド

.NET SDK と、SOLIDWORKS（API の参照 DLL を使います）が必要です。

```powershell
# 配布用 ZIP を dist に作成
powershell -ExecutionPolicy Bypass -File pack.ps1

# 歯形の数値テスト（SOLIDWORKS 不要）
dotnet run -c Release --project GearGen.Tests\GearGen.Tests.csproj
```

SOLIDWORKS の場所が違うときは、`-SwApi "...\SOLIDWORKS\api\redist"` を付けて `pack.ps1` を実行してください。

| フォルダー | 内容 |
|---|---|
| `GearGen` | 本体（画面、歯形の計算、SOLIDWORKS の操作） |
| `GearGen.AddIn` | SOLIDWORKS に本体を開くボタンを追加するアドイン |
| `GearGen.Tests` | 工具での創成を数値で再現し、歯形の式と照合するテスト |
| `installer` | インストーラー |

## ライセンス

[GNU GPL v3](LICENSE) またはそれ以降の版です。SOLIDWORKS と組み合わせて配布できるように、[追加の許可](LICENSE-EXCEPTION.md)を付けています。

- 使うのも、改造も、商用利用も自由です。作者への連絡や報告は要りません。
- このツールや改造版、組み込んだソフトを**配布するときは、受け取る人に同じライセンスでソースコードも提供してください。**
- このツールで作った歯車のモデルには、GPL はかかりません。自由に使ってください。
- 無保証です。

## その他

個人が作った非公式のツールで、Dassault Systèmes とは関係ありません。SOLIDWORKS は同社の商標です。
SOLIDWORKS 本体や、作ったファイルの利用範囲は、お使いのエディションの利用条件に従ってください。
コードの大部分は、AI（Claude）との共同作業で書いています。
