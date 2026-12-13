<div align="center">

**English** &nbsp;·&nbsp; [日本語](README.ja.md) &nbsp;·&nbsp; [简体中文](README.zh-CN.md)

<br>

<img src="docs/images/hero-en.png" alt="Linpack OC: one click, one LINPACK solve, a clear verdict on your overclock" width="100%">

<br><br>

[![Release](https://img.shields.io/github/v/release/AoTofu/LinpackOC?style=flat-square&label=release&labelColor=0b1020&color=2563eb)](https://github.com/AoTofu/LinpackOC/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/AoTofu/LinpackOC/total?style=flat-square&label=downloads&labelColor=0b1020&color=0891b2)](https://github.com/AoTofu/LinpackOC/releases)
[![Platform](https://img.shields.io/badge/Windows-10%20%7C%2011%20x64-7c3aed?style=flat-square&labelColor=0b1020)](#requirements)
[![License](https://img.shields.io/github/license/AoTofu/LinpackOC?style=flat-square&labelColor=0b1020&color=334155)](LICENSE)

<br>

<a href="https://github.com/AoTofu/LinpackOC/releases/latest"><img src="docs/images/download-en.png" alt="Download for Windows" width="414"></a>

<sub>Free &nbsp;·&nbsp; No account &nbsp;·&nbsp; No admin rights &nbsp;·&nbsp; Nothing is sent over the internet</sub>

</div>

<br>

## Why Linpack OC

Tuning an overclock or a Curve Optimizer offset usually means hours of stress tests. Linpack OC gives you a fast first answer instead: it solves **one** large LINPACK system on all cores with OpenBLAS, then the same small problem on **each core alone** at its highest boost clock, and checks every answer bit for bit. A standard run takes about 10 seconds.

For memory tuning, a second tab runs the official **[PYPrime 2.2](#pyprime-memory-latency-benchmark)** benchmark.

<table>
<tr>
<td width="33%" valign="top">

**One click, one solve**<br>
<sub>No loops, no timers. Press start and get a verdict in seconds, not hours.</sub>

</td>
<td width="33%" valign="top">

**Bit-exact verification**<br>
<sub>A stable CPU returns the exact same bits every time. Even an error too small to change the result is caught.</sub>

</td>
<td width="33%" valign="top">

**Finds the weak core**<br>
<sub>Every core solves the same problem alone. The one that disagrees is the one to back off.</sub>

</td>
</tr>
<tr>
<td valign="top">

**Live view**<br>
<sub>GFLOPS, all-core clock and CPU package power while the test runs.</sub>

</td>
<td valign="top">

**Crash-aware**<br>
<sub>If the PC freezes or reboots mid-test, the next launch tells you which stage it died in and records it.</sub>

</td>
<td valign="top">

**Hardware error check**<br>
<sub>Reads the corrected CPU and memory errors (WHEA) that Windows logged during the test.</sub>

</td>
</tr>
</table>

<br>

## Get started

<img src="docs/images/steps-en.png" alt="Three steps: download, install, test" width="100%">

1. **Download** `LinpackOC-Setup-x.y.z.exe` from the [latest release](https://github.com/AoTofu/LinpackOC/releases/latest).
2. **Install.** Run the file, accept the license and click Next. It installs for your user account only, so no administrator rights are needed. .NET and the Windows App SDK are bundled; there is nothing else to install.
3. **Test.** Open **Linpack OC** from the Start menu or desktop, pick a mode and press **テスト開始** (Start test).

> [!NOTE]
> The installer is not code-signed yet, so Windows SmartScreen may show **"Windows protected your PC"**. Click **More info**, then **Run anyway**. You can check the download against the `.sha256` file on the release page.

> [!IMPORTANT]
> The test puts maximum load on the CPU and memory. On an unstable overclock the PC can freeze or restart, so **save your work first**. Linpack OC does not read temperatures; if you are unsure about cooling, watch them with another tool.

<br>

## Reading the screen

The interface is in Japanese for now. This map covers every part of it.

<img src="docs/images/screen-guide.png" alt="Annotated screenshot of the main window" width="100%">

| | Label in the app | What it shows |
|:-:|---|---|
| **1** | エラーは見つかりませんでした / 不安定 / 要確認 | The verdict: **no errors found** (green), **unstable** (red) or **check again** (amber) |
| **2** | 計算精度 · コア間の一致 · 再現性 · ハードウェアエラー | The four checks: **accuracy**, **core agreement**, **repeatability**, **hardware errors** (see [How it decides](#how-it-decides)) |
| **3** | GFLOPS · 自己ベスト | Performance of the all-core solve, and your **personal best** for this mode |
| **4** | クイック · 標準 · 高負荷 | Test mode: **Quick**, **Standard**, **Heavy** (see [Test modes](#test-modes)) |
| **5** | テスト開始 · OC設定のメモ | **Start test** button and an optional note (for example `CO -20, 5600 MHz`) saved with the result |
| **6** | 演算性能 · クロック · CPU電力 | Live charts: **performance**, **clock**, **CPU power** |
| **7** | コア別チェック | **Per-core check**: 一致 = matches, 不一致 = mismatch |
| **8** | スコアの推移 | **Score history**; × marks unstable runs. Right-click a row to copy or delete it |

<br>

## What instability looks like

<img src="docs/images/unstable.png" alt="Example of an unstable result: core 3 disagrees with the other cores" width="100%">

Here core 3 returned a different answer from the other seven, so the verdict turns red: **不安定：エラーを検出しました** (unstable: errors detected). This is the typical sign of a per-core setting such as a Curve Optimizer offset that is too aggressive. Back that core off a step and test again. **結果をコピー** (Copy result) puts a plain-text summary on the clipboard, ready to paste into a forum post.

<br>

## PYPrime: memory latency benchmark

<img src="docs/images/pyprime.png" alt="The PYPrime tab after a run: average time, all runs valid" width="100%">

Switch to the **PYPrime（メモリーの速さ）** tab at the top to run [PYPrime 2.2](https://github.com/mbntr/PYPrime-2.x), a popular benchmark for tuning memory clocks and timings. Linpack OC runs the official, unmodified PYPrime 2.2 build, so your times can be compared directly with scores other people post. **Lower is better.**

- It runs on one core: the one Windows ranks fastest (the "starred" core on Ryzen, a P-core on Intel hybrid CPUs), at high priority, as the PYPrime author recommends.
- Every run checks that the largest prime found is correct. An **INVALID** run, a crash, a hang or a WHEA hardware error during the test counts as unstable.
- The score is PYPrime's own average: the mean of the runs within one standard deviation.
- While PYPrime runs, the app reads no sensors. Polling the clock of the busy core would slow the benchmark down.

| Mode | Size × runs | Memory | Typical time* |
|---|---|---|---|
| **Quick** · クイック | 1B × 3 | 128 MB | about 10 s |
| **Standard** · 標準 | 2B × 7 | 256 MB | about 45 s. PYPrime's default: use this to compare scores |
| **Heavy** · 高負荷 | 32B × 1 | 4.1 GB | a few minutes |

| Label in the app | Meaning |
|---|---|
| 計算結果 · すべて VALID | **Result**: every run found the correct prime |
| タイムのばらつき | **Run-to-run spread**. Above ±2% the verdict becomes *check again*: something else was using the PC |
| 実行コア | **Core used** for the benchmark |
| 平均タイム・小さいほど速い | **Average time**, lower is faster |

<br>

## How it decides

| Check | Passes when | Why it matters |
|---|---|---|
| **Accuracy**<br><sub>計算精度</sub> | The HPL scaled residual is below 16 | The solution is put back into the equations. A large error means the CPU or memory computed something wrong. |
| **Core agreement**<br><sub>コア間の一致</sub> | Every core returns bit-identical results | Each core solves the same problem alone at full boost. A core that disagrees is unstable on its own. |
| **Repeatability**<br><sub>再現性</sub> | The fingerprint matches your earlier runs | The first run records a baseline; later runs must match it exactly. Catches errors too small for the residual. |
| **Hardware errors**<br><sub>ハードウェアエラー</sub> | Windows logged no CPU or memory WHEA errors during the test | Corrected errors mean the hardware is already on the edge. PCIe errors are shown for reference only, since they usually come from the GPU or SSD. |

If the benchmark crashes, hangs, or the whole PC goes down, that also counts as unstable.

<br>

## Test modes

| Mode | Matrix size | Free memory needed | Typical time* |
|---|---|---|---|
| **Quick** · クイック | N = 10,000 | 1.8 GB | about 5 s |
| **Standard** · 標準 | N = 20,000 | 4.2 GB | about 10 s |
| **Heavy** · 高負荷 | N = 30,000 | 8.2 GB | about 25 s |

<sub>* On a modern 8-core desktop. After the first run, the app estimates the time from your own results.</sub>

<br>

## FAQ

<details>
<summary><b>Does a pass mean my overclock is stable?</b></summary>
<br>
Not on its own. Linpack OC is a quick screening tool: it is good at catching clearly unstable settings within seconds, so you can iterate faster. Before you rely on a setting for daily use, still run your usual long stress tests.
</details>

<details>
<summary><b>Why is temperature not shown?</b></summary>
<br>
Reading CPU temperature on Windows needs a kernel driver, which Linpack OC deliberately does not install. Use a monitoring tool alongside it if cooling is a concern.
</details>

<details>
<summary><b>My antivirus flagged the file.</b></summary>
<br>
A program that drives every core to full load can look suspicious to heuristic scanners. Download only from this repository's Releases page and compare the SHA-256 with the <code>.sha256</code> file. If your scanner quarantined <code>linpack-engine.exe</code>, the app will tell you it cannot find the engine.
</details>

<details>
<summary><b>My PC rebooted during a test.</b></summary>
<br>
That is a result too: the setting is not stable. When you open Linpack OC again, it shows the stage the PC went down in (for example "core 2") and records the run as unstable.
</details>

<details>
<summary><b>Where is my data, and how do I uninstall?</b></summary>
<br>
History and settings are stored in <code>%LOCALAPPDATA%\LinpackOC</code> and never leave your PC. Uninstall from <b>Settings &gt; Apps</b>; you will be asked whether to keep the history.
</details>

<br>

## Requirements

- Windows 10 version 1809 or later, or Windows 11 (x64)
- Free memory for the chosen mode (see above)
- Nothing else: the installer bundles the .NET runtime and the Windows App SDK

## Build from source

Needs Visual Studio 2022 or later with the C++ desktop workload, the .NET 10 SDK and [Inno Setup 6](https://jrsoftware.org/isinfo.php).

```powershell
git clone https://github.com/AoTofu/LinpackOC.git
cd LinpackOC
.\build.ps1        # engine -> app -> installer, output in dist\
```

The script downloads the official OpenBLAS 0.3.34 and PYPrime 2.2 builds and verifies their hashes. Release notes for maintainers are in [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) (Japanese).

| Folder | Contents |
|---|---|
| `app/` | WinUI 3 app (C#, .NET 10) |
| `engine/` | Benchmark engine (C), runs as a separate process so a crash cannot take the app down |
| `installer/` | Inno Setup script and license agreement |
| `licenses/` | OpenBLAS and LAPACK license texts |

## License

The source code is released under the [MIT License](LICENSE). The installer also contains OpenBLAS (BSD 3-Clause), LAPACK (modified BSD), the .NET runtime (MIT), the Windows App SDK (Microsoft Software License Terms) and PYPrime 2.2 by Jaakko P. (MIT) with its Python 3.8 runtime (PSF License) and libffi (MIT); their notices are installed as `THIRD-PARTY-NOTICES.txt`.

Linpack OC is provided as is, without warranty. Stress testing can crash your PC and cause data loss; use it at your own risk.
