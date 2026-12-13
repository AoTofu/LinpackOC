# 開発・リリースの手順

## ビルド

必要なもの: Visual Studio 2022 以降（C++ によるデスクトップ開発）、.NET 10 SDK、Inno Setup 6

```powershell
.\build.ps1                  # OpenBLAS の取得 → エンジン → アプリ → インストーラー
.\build.ps1 -SkipEngine      # engine\linpack-engine.exe を作り直さない
```

出力は `dist\LinpackOC-Setup-<バージョン>.exe` と、その SHA-256 を書いた `.sha256` ファイルです。

- `engine\libopenblas.dll` がなければ、公式の OpenBLAS 0.3.34 リリースからダウンロードし、ハッシュを照合します。
- `engine\pyprime\` がなければ、公式の PYPrime 2.2 Windows 版をダウンロードし、ハッシュを照合して必要なファイルだけを取り出します（numpy は使わないので入れません。各回の平均はアプリが PYPrime と同じ式で計算します）。
- `THIRD-PARTY-NOTICES.txt` は、同梱するコンポーネントのライセンス原文から毎回作り直します（リポジトリには入れません）。

## 新しいバージョンを出すとき

1. `app\LinpackOC.csproj` の `<Version>` を上げる（エンジンとインストーラーの番号もここから取られます）
2. `.\build.ps1`
3. GitHub でリリースを作り、`dist\` のインストーラーと `.sha256` を添付する
   ```powershell
   gh release create v1.0.1 dist\LinpackOC-Setup-1.0.1.exe dist\LinpackOC-Setup-1.0.1.exe.sha256 --title "Linpack OC 1.0.1" --notes "..."
   ```
4. README のダウンロードボタンの画像（`docs/images/download-*.png`）にあるバージョン表記を更新する

注意:

- `installer\LinpackOC.iss` の `AppId` は**絶対に変えない**（変えると上書き更新ではなく別アプリ扱いになります）。
- エンジンの行列生成やハッシュの計算を変えたら、`engine.c` の `FORMAT` を上げる（古い結果との照合で誤って「不一致」にならないように）。

## テスト用のオプション

アプリに次の引数を付けて起動できます。`--light` と `--fault` の結果は履歴に記録されません。

| 引数 | 動作 |
|---|---|
| `--run` | 起動と同時にテストを始める |
| `--light` | ごく小さな問題（N=4000）で動作だけ確認する |
| `--fault big\|small\|coreN\|crash` | 計算ミスや異常終了をわざと起こし、判定を確かめる |
| `--dark` | ダークテーマで表示する |
| `--prime` | PYPrime のタブで起動する（`--run` と組み合わせると PYPrime を始める。`--light` なら 32M × 3 回） |
| `--no-record` | 結果を履歴に記録しない |

## 配布の注意

- **コード署名**: 署名のないインストーラーは、ダウンロード直後に SmartScreen の警告が出ます。セキュリティソフトに誤検知されることも増えます。コード署名証明書があれば、次のように実行するとアプリ・エンジン・インストーラー・アンインストーラーに署名します。
  ```powershell
  .\build.ps1 -SignThumbprint <証明書の拇印>
  ```
  個人なら Azure Artifact Signing（旧 Trusted Signing）などが比較的安価です。
- **誤検知への備え**: リリースのたびに VirusTotal で確認し、誤検知されたら各社の誤検知報告フォームに送ってください。
- **ライセンス**: OpenBLAS（BSD 3-Clause）と LAPACK の著作権表示は `THIRD-PARTY-NOTICES.txt` に入ってインストールされます。Windows App SDK の再配布条件（利用者に Microsoft を保護する条項への同意を求めること）は、インストーラーの使用許諾契約書（`installer\eula-ja.txt`）で満たしています。

## インストーラーの動作

- 既定では管理者権限なしで、ユーザーごとに `%LOCALAPPDATA%\Programs\LinpackOC` へインストールします（ダイアログで「すべてのユーザー」も選べます）。
- アプリが起動中なら、閉じるよう求めてから上書きします。
- アンインストール時、テスト履歴（`%LOCALAPPDATA%\LinpackOC`）を消すかどうかを尋ねます。既定は「残す」で、サイレント実行でも残します。
- サイレントインストール: `LinpackOC-Setup-x.y.z.exe /VERYSILENT /SUPPRESSMSGBOXES /CURRENTUSER /TASKS=desktopicon`

## データの保存先

`%LOCALAPPDATA%\LinpackOC`

| ファイル | 中身 |
|---|---|
| `history.json` | テスト履歴（最大1000件） |
| `settings.json` | 選んだモードと、初回の注意を確認したかどうか |
| `running.json` | テスト中だけ存在。PC が落ちたことを次回起動時に見つけるため |
| `error.log` | アプリ自体が異常終了したときの記録（不具合報告用） |

## README の画像

`docs/images/` の画像は、HTML で組んだデザインを Edge のヘッドレスモードで PNG に書き出したものです。アプリの画面は実機のスクリーンショットです。
