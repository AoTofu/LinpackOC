<div align="center">

[English](README.md) &nbsp;·&nbsp; **日本語** &nbsp;·&nbsp; [简体中文](README.zh-CN.md)

<br>

<img src="docs/images/hero-ja.png" alt="Linpack OC：ワンクリックで LINPACK を1回だけ実行し、OC の安定性を判定" width="100%">

<br><br>

[![Release](https://img.shields.io/github/v/release/AoTofu/LinpackOC?style=flat-square&label=release&labelColor=0b1020&color=2563eb)](https://github.com/AoTofu/LinpackOC/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/AoTofu/LinpackOC/total?style=flat-square&label=downloads&labelColor=0b1020&color=0891b2)](https://github.com/AoTofu/LinpackOC/releases)
[![Platform](https://img.shields.io/badge/Windows-10%20%7C%2011%20x64-7c3aed?style=flat-square&labelColor=0b1020)](#動作環境)
[![License](https://img.shields.io/github/license/AoTofu/LinpackOC?style=flat-square&labelColor=0b1020&color=334155)](LICENSE)

<br>

<a href="https://github.com/AoTofu/LinpackOC/releases/latest"><img src="docs/images/download-ja.png" alt="Windows 版をダウンロード" width="414"></a>

<sub>無料 &nbsp;·&nbsp; アカウント不要 &nbsp;·&nbsp; 管理者権限不要 &nbsp;·&nbsp; インターネットへの送信なし</sub>

</div>

<br>

## Linpack OC とは

OC や Curve Optimizer の調整では、何時間もストレステストを回すのが普通です。Linpack OC は、その前に**数秒で最初の答え**を出すためのツールです。OpenBLAS で大きな連立方程式（LINPACK）を全コアで**1回だけ**解き、続けて同じ小さな問題を**1コアずつ**最高ブーストクロックで解いて、すべての答えをビット単位で照合します。標準モードなら約10秒で終わります。

メモリーの調整用に、公式の **[PYPrime 2.2](#pyprimeメモリーの速さ)** を実行するタブもあります。

<table>
<tr>
<td width="33%" valign="top">

**ワンクリック、1回だけ**<br>
<sub>繰り返しもタイマーもありません。押せば数秒で判定が出ます。</sub>

</td>
<td width="33%" valign="top">

**ビット単位で照合**<br>
<sub>安定した CPU は毎回まったく同じ答えを出します。結果に表れないほど小さな計算ミスも見逃しません。</sub>

</td>
<td width="33%" valign="top">

**弱いコアを特定**<br>
<sub>全コアに同じ問題を1コアずつ解かせます。答えが違うコアが、設定を緩めるべきコアです。</sub>

</td>
</tr>
<tr>
<td valign="top">

**リアルタイム表示**<br>
<sub>テスト中の GFLOPS、全コアのクロック、CPU パッケージ電力をグラフで表示します。</sub>

</td>
<td valign="top">

**PC が落ちても記録**<br>
<sub>テスト中にフリーズや再起動が起きると、次に開いたとき、どの計算中に落ちたかを表示して記録します。</sub>

</td>
<td valign="top">

**ハードウェアエラーも確認**<br>
<sub>テスト中に Windows が記録した CPU・メモリーの訂正エラー（WHEA）を数えます。</sub>

</td>
</tr>
</table>

<br>

## 使いかた

<img src="docs/images/steps-ja.png" alt="ダウンロード、インストール、テストの3ステップ" width="100%">

1. **ダウンロード**：[最新のリリース](https://github.com/AoTofu/LinpackOC/releases/latest)から `LinpackOC-Setup-x.y.z.exe` をダウンロードします。
2. **インストール**：ファイルを開き、使用許諾に同意して「次へ」を押します。自分のユーザーだけに入るので、管理者権限は要りません。.NET と Windows App SDK は同梱しているので、ほかに入れるものはありません。
3. **テスト**：スタートメニューかデスクトップから **Linpack OC** を開き、モードを選んで **テスト開始** を押します。

> [!NOTE]
> インストーラーにはまだコード署名がないため、**「Windows によって PC が保護されました」** と表示されることがあります。**詳細情報** を押してから **実行** を選んでください。リリースページの `.sha256` ファイルで、ダウンロードしたファイルが本物か確かめられます。

> [!IMPORTANT]
> このテストは CPU とメモリーに最大の負荷をかけます。OC 設定が不安定だと PC がフリーズしたり再起動したりするので、**作業中のファイルは保存してから**実行してください。温度は表示しないので、冷却に不安がある場合は別のツールで確認してください。

<br>

## 画面の見かた

<img src="docs/images/screen-guide.png" alt="メイン画面の各部の説明" width="100%">

| | 表示 | 内容 |
|:-:|---|---|
| **1** | 判定 | **エラーは見つかりませんでした**（緑）、**不安定**（赤）、**要確認**（黄） |
| **2** | 4つのチェック | 計算精度・コア間の一致・再現性・ハードウェアエラー（[判定のしくみ](#判定のしくみ)） |
| **3** | GFLOPS | 全コアで解いたときの演算性能と、このモードの**自己ベスト** |
| **4** | モード | クイック・標準・高負荷（[テストモード](#テストモード)） |
| **5** | テスト開始 | 開始ボタンと、結果と一緒に記録される OC 設定のメモ（例：`CO -20、5600MHz`） |
| **6** | グラフ | 演算性能・クロック・CPU 電力の推移 |
| **7** | コア別チェック | コアごとの結果。**一致** か **不一致** か |
| **8** | スコアの推移 | これまでの結果。× は不安定だった回。行を右クリックするとコピーや削除ができます |

<br>

## 不安定なときの表示

<img src="docs/images/unstable.png" alt="不安定な結果の例：コア 3 だけ答えが違う" width="100%">

この例では、コア 3 だけがほかの7コアと違う答えを出したので、判定が赤の **不安定：エラーを検出しました** になっています。Curve Optimizer のオフセットなど、そのコアの設定が攻めすぎているときの典型的な表示です。そのコアの設定を1段階緩めて、もう一度テストしてください。**結果をコピー** を押すと、掲示板などに貼れるテキストで結果をコピーできます。

<br>

## PYPrime（メモリーの速さ）

<img src="docs/images/pyprime.png" alt="PYPrime タブの実行結果：平均タイムと、すべて VALID の判定" width="100%">

画面上部の **PYPrime（メモリーの速さ）** タブに切り替えると、メモリーのクロックやタイミングの調整でよく使われるベンチマーク [PYPrime 2.2](https://github.com/mbntr/PYPrime-2.x) を実行できます。公式の PYPrime 2.2 をそのまま実行するので、タイムはほかの人が公開しているスコアとそのまま比べられます。**タイムは小さいほど速い**です。

- 1コアだけで動きます。Windows が最も速いと判定しているコア（Ryzen の「星付きコア」、Intel のハイブリッド CPU では P コア）に固定し、PYPrime の作者が勧めるとおり優先度「高」で実行します。
- 毎回、見つけた最大の素数が正しいかを確かめます。**INVALID**、PYPrime の異常終了やハング、テスト中の WHEA ハードウェアエラーがあれば「不安定」です。
- スコアは PYPrime 自身の計算方法（平均から標準偏差1つ分以内の回の平均）で出します。
- PYPrime の実行中はセンサーを読みません。動いているコアのクロックを読もうとすると、ベンチマークが遅くなるためです。

| モード | サイズ × 回数 | メモリー | 目安の時間* |
|---|---|---|---|
| **クイック** | 1B × 3 | 128 MB | 約10秒 |
| **標準** | 2B × 7 | 256 MB | 約45秒。PYPrime の既定の設定で、スコアを比べるときはこれを使います |
| **高負荷** | 32B × 1 | 4.1 GB | 数分 |

| 表示 | 意味 |
|---|---|
| 計算結果 | すべての回で正しい素数が見つかったか |
| タイムのばらつき | 各回のタイムの差。±2% を超えると、ほかのアプリの負荷が混ざっているので「要確認」になります |
| 実行コア | ベンチマークを実行したコア |

<br>

## 判定のしくみ

| チェック | 合格の条件 | 意味 |
|---|---|---|
| **計算精度** | HPL の正規化残差が 16 未満 | 解いた答えを元の式に戻して誤差を測ります。誤差が大きければ、CPU かメモリーが計算を間違えています。 |
| **コア間の一致** | すべてのコアの答えがビット単位で同じ | 同じ問題を各コアが最高クロックで1コアずつ解きます。答えが違うコアは、そのコア単体で不安定です。 |
| **再現性** | 過去の結果と完全に一致 | 初回は基準として記録し、2回目からはビット単位で照合します。残差に表れない小さなミスも見つけます。 |
| **ハードウェアエラー** | テスト中に CPU・メモリーの WHEA エラーがない | 訂正エラーが出ているのは、ハードウェアが限界に近いサインです。PCIe のエラーはグラフィックボードや SSD が原因のことが多いため、参考表示にとどめます。 |

計算プログラムの異常終了やハング、PC 自体が落ちた場合も「不安定」と判定します。

<br>

## テストモード

| モード | 行列サイズ | 必要な空きメモリー | 目安の時間* |
|---|---|---|---|
| **クイック** | N = 10,000 | 1.8 GB | 約5秒 |
| **標準** | N = 20,000 | 4.2 GB | 約10秒 |
| **高負荷** | N = 30,000 | 8.2 GB | 約25秒 |

<sub>* 最近の8コアのデスクトップ PC の場合。2回目からは、その PC での結果をもとに所要時間を表示します。</sub>

<br>

## よくある質問

<details>
<summary><b>合格なら OC は安定していると言えますか？</b></summary>
<br>
それだけでは言えません。Linpack OC は、明らかに不安定な設定を数秒で見つけて調整を速く回すための簡易テストです。普段使いの設定に決める前には、いつもの長時間のストレステストも行ってください。
</details>

<details>
<summary><b>温度が表示されないのはなぜですか？</b></summary>
<br>
Windows で CPU 温度を読むにはカーネルドライバーが必要ですが、Linpack OC はあえてドライバーを入れていません。冷却が心配な場合は、監視ツールと一緒に使ってください。
</details>

<details>
<summary><b>セキュリティソフトに検出されました。</b></summary>
<br>
全コアに最大負荷をかけるプログラムは、ヒューリスティック検査で疑われることがあります。このリポジトリの Releases ページからだけダウンロードし、SHA-256 を <code>.sha256</code> ファイルと見比べてください。<code>linpack-engine.exe</code> が隔離されると、アプリに「計算プログラムが見つかりません」と表示されます。
</details>

<details>
<summary><b>テスト中に PC が再起動しました。</b></summary>
<br>
それもひとつの結果で、その設定は安定していません。次に Linpack OC を開くと、どの計算中（例：「コア 2 の計算中」）に落ちたかを表示し、不安定として記録します。
</details>

<details>
<summary><b>データの保存先と、アンインストールの方法は？</b></summary>
<br>
履歴と設定は <code>%LOCALAPPDATA%\LinpackOC</code> に保存され、PC の外には出ません。アンインストールは <b>設定 &gt; アプリ</b> から行えます。そのとき、履歴を残すかどうかを尋ねます。
</details>

<br>

## 動作環境

- Windows 10 バージョン 1809 以降、または Windows 11（x64）
- 選んだモードに必要な空きメモリー（上の表）
- ほかには何も要りません（.NET ランタイムと Windows App SDK はインストーラーに同梱）

## ソースからビルドする

Visual Studio 2022 以降（C++ によるデスクトップ開発）、.NET 10 SDK、[Inno Setup 6](https://jrsoftware.org/isinfo.php) が必要です。

```powershell
git clone https://github.com/AoTofu/LinpackOC.git
cd LinpackOC
.\build.ps1        # エンジン → アプリ → インストーラー（dist\ に出力）
```

公式の OpenBLAS 0.3.34 と PYPrime 2.2 は自動でダウンロードし、ハッシュを照合します。新しいバージョンを出すときの手順や配布の注意は [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) にまとめています。

| フォルダ | 中身 |
|---|---|
| `app/` | WinUI 3 アプリ（C#、.NET 10） |
| `engine/` | 計算エンジン（C）。別プロセスで動くので、計算が落ちてもアプリは落ちません |
| `installer/` | Inno Setup スクリプトと使用許諾契約書 |
| `licenses/` | OpenBLAS と LAPACK のライセンス原文 |

## ライセンス

ソースコードは [MIT License](LICENSE) で公開しています。インストーラーには OpenBLAS（BSD 3-Clause）、LAPACK（修正 BSD）、.NET ランタイム（MIT）、Windows App SDK（Microsoft ソフトウェア ライセンス条項）、Jaakko P. さんの PYPrime 2.2（MIT）とそれに含まれる Python 3.8 ランタイム（PSF ライセンス）・libffi（MIT）が含まれ、それぞれのライセンス表示は `THIRD-PARTY-NOTICES.txt` としてインストールされます。

本ソフトウェアは無保証で提供されます。負荷テストによって PC が落ちたりデータが失われたりすることがあります。自己責任でお使いください。
