<div align="center">

[English](README.md) &nbsp;·&nbsp; [日本語](README.ja.md) &nbsp;·&nbsp; **简体中文**

<br>

<img src="docs/images/hero-zh.png" alt="Linpack OC：一键运行一次 LINPACK，快速判断超频是否稳定" width="100%">

<br><br>

[![Release](https://img.shields.io/github/v/release/AoTofu/LinpackOC?style=flat-square&label=release&labelColor=0b1020&color=2563eb)](https://github.com/AoTofu/LinpackOC/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/AoTofu/LinpackOC/total?style=flat-square&label=downloads&labelColor=0b1020&color=0891b2)](https://github.com/AoTofu/LinpackOC/releases)
[![Platform](https://img.shields.io/badge/Windows-10%20%7C%2011%20x64-7c3aed?style=flat-square&labelColor=0b1020)](#系统要求)
[![License](https://img.shields.io/github/license/AoTofu/LinpackOC?style=flat-square&labelColor=0b1020&color=334155)](LICENSE)

<br>

<a href="https://github.com/AoTofu/LinpackOC/releases/latest"><img src="docs/images/download-zh.png" alt="下载 Windows 版" width="414"></a>

<sub>免费 &nbsp;·&nbsp; 无需账号 &nbsp;·&nbsp; 无需管理员权限 &nbsp;·&nbsp; 不向网络发送任何数据</sub>

</div>

<br>

## 简介

调整超频或 Curve Optimizer 时，通常要跑好几个小时的压力测试。Linpack OC 能先在**几秒钟内**给出第一个答案：它用 OpenBLAS 在所有核心上**只解一次**大型 LINPACK 方程组，再让**每个核心单独**以最高加速频率解同一个小问题，并对所有结果进行逐位比对。标准模式大约 10 秒即可完成。

另有一个标签页可运行官方的 **[PYPrime 2.2](#pyprime内存延迟基准测试)**，用于调整内存。

<table>
<tr>
<td width="33%" valign="top">

**一键运行，只解一次**<br>
<sub>没有循环，也没有计时器。点击开始，几秒钟后就能看到判定。</sub>

</td>
<td width="33%" valign="top">

**逐位比对**<br>
<sub>稳定的 CPU 每次都会算出完全相同的结果，连不足以改变结果的微小错误也能发现。</sub>

</td>
<td width="33%" valign="top">

**找出不稳定的核心**<br>
<sub>每个核心单独解同一个问题，结果不同的那个核心就是需要放宽设置的核心。</sub>

</td>
</tr>
<tr>
<td valign="top">

**实时显示**<br>
<sub>测试过程中实时显示 GFLOPS、全核心频率和 CPU 封装功耗。</sub>

</td>
<td valign="top">

**死机也有记录**<br>
<sub>如果测试中电脑卡死或重启，下次打开时会显示在哪个阶段出的问题，并记录下来。</sub>

</td>
<td valign="top">

**检查硬件错误**<br>
<sub>读取 Windows 在测试期间记录的 CPU 和内存已纠正错误（WHEA）。</sub>

</td>
</tr>
</table>

<br>

## 快速上手

<img src="docs/images/steps-zh.png" alt="三个步骤：下载、安装、测试" width="100%">

1. **下载**：从[最新版本](https://github.com/AoTofu/LinpackOC/releases/latest)下载 `LinpackOC-Setup-x.y.z.exe`。
2. **安装**：运行该文件，同意许可协议并点击“下一步”。程序只安装到当前用户，无需管理员权限。.NET 和 Windows App SDK 已经打包在内，不需要另外安装任何东西。
3. **测试**：从开始菜单或桌面打开 **Linpack OC**，选择模式后点击 **テスト開始**（开始测试）。

> [!NOTE]
> 安装程序目前还没有代码签名，Windows SmartScreen 可能会显示 **“Windows 已保护你的电脑”**。请点击 **更多信息**，再点击 **仍要运行**。可以用发布页面上的 `.sha256` 文件核对下载的文件。

> [!IMPORTANT]
> 测试会让 CPU 和内存满负载运行。超频不稳定时电脑可能卡死或重启，**请先保存正在进行的工作**。本软件不显示温度，如果担心散热，请同时用其他工具监控温度。

<br>

## 界面说明

目前软件界面为日语。下表对照了界面上的每个部分。

<img src="docs/images/screen-guide.png" alt="主界面各部分的标注说明" width="100%">

| | 界面中的文字 | 含义 |
|:-:|---|---|
| **1** | エラーは見つかりませんでした / 不安定 / 要確認 | 判定：**未发现错误**（绿色）、**不稳定**（红色）、**需要复查**（黄色） |
| **2** | 計算精度 · コア間の一致 · 再現性 · ハードウェアエラー | 四项检查：**计算精度**、**核心间一致**、**可重复性**、**硬件错误**（见[判定方式](#判定方式)） |
| **3** | GFLOPS · 自己ベスト | 全核心求解的性能，以及该模式下的**个人最佳** |
| **4** | クイック · 標準 · 高負荷 | 测试模式：**快速**、**标准**、**高负载**（见[测试模式](#测试模式)） |
| **5** | テスト開始 · OC設定のメモ | **开始测试**按钮，以及随结果一起保存的备注（例如 `CO -20, 5600 MHz`） |
| **6** | 演算性能 · クロック · CPU電力 | 实时图表：**性能**、**频率**、**CPU 功耗** |
| **7** | コア別チェック | **逐核心检查**：一致 = 结果一致，不一致 = 结果不同 |
| **8** | スコアの推移 | **成绩记录**，× 表示不稳定的一次。右键点击某一行可以复制或删除 |

<br>

## 不稳定时的显示

<img src="docs/images/unstable.png" alt="不稳定结果示例：核心 3 与其他核心结果不同" width="100%">

在这个例子中，核心 3 算出的结果与其他七个核心不同，所以判定变成红色的 **不安定：エラーを検出しました**（不稳定：检测到错误）。这通常说明该核心的设置（例如 Curve Optimizer 偏移）过于激进。请把该核心的设置放宽一档后再测一次。点击 **結果をコピー**（复制结果）可以把结果以纯文本复制到剪贴板，方便发到论坛。

<br>

## PYPrime：内存延迟基准测试

<img src="docs/images/pyprime.png" alt="PYPrime 标签页的运行结果：平均时间，全部 VALID" width="100%">

切换到顶部的 **PYPrime（メモリーの速さ）** 标签页，即可运行常用于调整内存频率和时序的基准测试 [PYPrime 2.2](https://github.com/mbntr/PYPrime-2.x)。本软件直接运行未经修改的官方 PYPrime 2.2，因此成绩可以与他人公布的分数直接比较。**时间越短越快。**

- 只使用一个核心：Windows 判定为最快的核心（Ryzen 的“星标核心”，Intel 混合架构 CPU 的 P 核），并按 PYPrime 作者的建议以“高”优先级运行。
- 每次运行都会检查找到的最大质数是否正确。出现 **INVALID**、程序崩溃或卡住、测试期间出现 WHEA 硬件错误时，判定为不稳定。
- 成绩采用 PYPrime 自己的算法：取落在平均值一个标准差范围内的各次结果的平均值。
- PYPrime 运行期间软件不读取任何传感器，因为读取正在工作的核心的频率会拖慢基准测试。

| 模式 | 规模 × 次数 | 内存 | 参考时间* |
|---|---|---|---|
| **快速** · クイック | 1B × 3 | 128 MB | 约 10 秒 |
| **标准** · 標準 | 2B × 7 | 256 MB | 约 45 秒。PYPrime 的默认设置，比较成绩时请使用此模式 |
| **高负载** · 高負荷 | 32B × 1 | 4.1 GB | 数分钟 |

| 界面中的文字 | 含义 |
|---|---|
| 計算結果 · すべて VALID | **计算结果**：每次都找到了正确的质数 |
| タイムのばらつき | **各次时间的波动**。超过 ±2% 时判定为“需要复查”，说明有其他程序占用了电脑 |
| 実行コア | 运行基准测试的**核心** |
| 平均タイム・小さいほど速い | **平均时间**，越短越快 |

<br>

## 判定方式

| 检查项 | 通过条件 | 说明 |
|---|---|---|
| **计算精度**<br><sub>計算精度</sub> | HPL 归一化残差小于 16 | 把解代回原方程测量误差。误差大说明 CPU 或内存算错了。 |
| **核心间一致**<br><sub>コア間の一致</sub> | 所有核心的结果逐位相同 | 每个核心以最高频率单独求解同一个问题。结果不同的核心本身就不稳定。 |
| **可重复性**<br><sub>再現性</sub> | 与以往的结果完全一致 | 第一次运行时记录基准，之后逐位比对。能发现残差体现不出的微小错误。 |
| **硬件错误**<br><sub>ハードウェアエラー</sub> | 测试期间没有 CPU 或内存的 WHEA 错误 | 出现已纠正错误说明硬件已接近极限。PCIe 错误通常来自显卡或固态硬盘，只作参考显示。 |

如果计算程序崩溃、卡住，或者整台电脑宕机，同样判定为不稳定。

<br>

## 测试模式

| 模式 | 矩阵规模 | 所需可用内存 | 参考时间* |
|---|---|---|---|
| **快速** · クイック | N = 10,000 | 1.8 GB | 约 5 秒 |
| **标准** · 標準 | N = 20,000 | 4.2 GB | 约 10 秒 |
| **高负载** · 高負荷 | N = 30,000 | 8.2 GB | 约 25 秒 |

<sub>* 以较新的 8 核台式机为例。第一次运行后，软件会根据这台电脑的实际结果估算时间。</sub>

<br>

## 常见问题

<details>
<summary><b>通过测试就代表超频稳定吗？</b></summary>
<br>
仅凭这一点还不能下结论。Linpack OC 是快速筛查工具，擅长在几秒钟内发现明显不稳定的设置，帮助你更快地反复调整。在确定日常使用的设置之前，仍请运行你平时使用的长时间压力测试。
</details>

<details>
<summary><b>为什么不显示温度？</b></summary>
<br>
在 Windows 上读取 CPU 温度需要内核驱动，Linpack OC 刻意不安装驱动。如果担心散热，请配合监控工具一起使用。
</details>

<details>
<summary><b>杀毒软件报毒了。</b></summary>
<br>
让所有核心满负载运行的程序有时会被启发式扫描误判。请只从本仓库的 Releases 页面下载，并用 <code>.sha256</code> 文件核对 SHA-256。如果 <code>linpack-engine.exe</code> 被隔离，软件会提示找不到计算程序。
</details>

<details>
<summary><b>测试时电脑重启了。</b></summary>
<br>
这本身就是结果：当前设置不稳定。再次打开 Linpack OC 时，它会显示电脑是在哪个阶段宕机的（例如“核心 2 计算中”），并把这一次记录为不稳定。
</details>

<details>
<summary><b>数据保存在哪里？如何卸载？</b></summary>
<br>
记录和设置保存在 <code>%LOCALAPPDATA%\LinpackOC</code>，不会离开你的电脑。可以在 <b>设置 &gt; 应用</b> 中卸载，卸载时会询问是否保留记录。
</details>

<br>

## 系统要求

- Windows 10 1809 或更高版本，或 Windows 11（x64）
- 所选模式需要的可用内存（见上表）
- 无需其他组件：安装程序已包含 .NET 运行时和 Windows App SDK

## 从源码构建

需要 Visual Studio 2022 或更高版本（含“使用 C++ 的桌面开发”）、.NET 10 SDK 和 [Inno Setup 6](https://jrsoftware.org/isinfo.php)。

```powershell
git clone https://github.com/AoTofu/LinpackOC.git
cd LinpackOC
.\build.ps1        # 计算引擎 -> 应用 -> 安装程序，输出到 dist\
```

脚本会自动下载官方 OpenBLAS 0.3.34 和 PYPrime 2.2 并校验哈希值。面向维护者的发布说明见 [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md)（日语）。

| 文件夹 | 内容 |
|---|---|
| `app/` | WinUI 3 应用（C#、.NET 10） |
| `engine/` | 计算引擎（C），在独立进程中运行，计算崩溃不会拖垮应用 |
| `installer/` | Inno Setup 脚本和许可协议 |
| `licenses/` | OpenBLAS 和 LAPACK 的许可证原文 |

## 许可证

源代码以 [MIT License](LICENSE) 发布。安装程序中还包含 OpenBLAS（BSD 3-Clause）、LAPACK（修改版 BSD）、.NET 运行时（MIT）、Windows App SDK（Microsoft 软件许可条款），以及 Jaakko P. 的 PYPrime 2.2（MIT）及其附带的 Python 3.8 运行时（PSF 许可证）和 libffi（MIT），相关声明会以 `THIRD-PARTY-NOTICES.txt` 的形式随软件安装。

本软件按“原样”提供，不附带任何担保。压力测试可能导致电脑崩溃和数据丢失，请自行承担风险。
