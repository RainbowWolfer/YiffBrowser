<div align="center">

<img src="Source/YiffBrowser.Resources/Icons/App/AppIcon.png" alt="Yiff Browser Logo" width="112" height="112" />

# Yiff Browser

**一个围绕键盘操作设计的 Windows 桌面客户端，用来浏览 E621、E926、E6AI、Floofgens 和 Blep.art。**

*[E621 Browser for UWP](https://github.com/RainbowWolfer/E621-Browser-For-UWP) 的同作者续作，用 .NET 10 和 WPF 从头重写。*

[English](README.md) | 简体中文

[![CI](https://github.com/RainbowWolfer/YiffBrowser/actions/workflows/ci.yml/badge.svg)](https://github.com/RainbowWolfer/YiffBrowser/actions/workflows/ci.yml)
[![Latest Release](https://img.shields.io/github/v/release/RainbowWolfer/YiffBrowser?include_prereleases&style=flat-square)](https://github.com/RainbowWolfer/YiffBrowser/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/RainbowWolfer/YiffBrowser/total?style=flat-square)](https://github.com/RainbowWolfer/YiffBrowser/releases)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20(x64%20%7C%20ARM64)-0078D6?style=flat-square&logo=windows)](https://github.com/RainbowWolfer/YiffBrowser/releases)
[![.NET](https://img.shields.io/badge/.NET-10.0%20WPF-512BD4?style=flat-square&logo=dotnet)](https://dotnet.microsoft.com/)
[![License](https://img.shields.io/github/license/RainbowWolfer/YiffBrowser?style=flat-square)](LICENSE)

[官网](https://rainbowwolfer.github.io/YiffBrowser/) · [下载](https://github.com/RainbowWolfer/YiffBrowser/releases/latest) · [社区讨论](https://github.com/RainbowWolfer/YiffBrowser/discussions) · [反馈 Bug](https://github.com/RainbowWolfer/YiffBrowser/issues/new?template=bug_report.yml) · [功能建议](https://github.com/RainbowWolfer/YiffBrowser/issues/new?template=feature_request.yml) · [更新日志](CHANGELOG.md)

</div>

---

## 界面预览

<p align="center">
  <img src="docs/images/posts-grid.png" alt="带彩色标签组的帖子列表" width="900" />
  <br />
  <sub><b>标签页与标签组</b>：同时开很多个搜索，用颜色分组，不用的组可以折叠起来。</sub>
</p>

<p align="center">
  <img src="docs/images/post-detail.png" alt="帖子详情页：缩略图条、标签与配色" width="900" />
  <br />
  <sub><b>帖子详情</b>：左边是标签，中间是图片，右边是描述、评论和关联帖子。</sub>
</p>

<p align="center">
  <img src="docs/images/shortcut-cheatsheet.png" alt="快捷键速查面板" width="900" />
  <br />
  <sub><b>快捷键速查</b>：按 <code>F1</code> 查看全部快捷键。每个操作可以设两个按键，全部都能改。</sub>
</p>

---

## 支持的站点

每个站点在自己的窗口里打开，各自有独立的标签页、书签、标签规则和收藏夹，可以几个站点并排开着用。任务栏图标可以合并显示，也可以按站点分开。

| 站点 | 域名 | 说明 |
| --- | --- | --- |
| **E621** | `e621.net` | 下文所有功能，另外还有图集（Pools）、合集（Sets）、评论、关系图和账号黑名单同步 |
| **E926** | `e926.net` | 全年龄窗口：所有搜索都强制加上 `rating:s` |
| **E6AI** | `e6ai.net` | 浏览、标签规则、下载和收藏夹，与 E621 相同 |
| **Floofgens** | `floofgens.net` | 浏览、标签规则、下载和收藏夹 |
| **Blep.art** | `blep.art` | 浏览、标签规则、下载和收藏夹 |

> 想支持别的站点？欢迎到 [Discussions](https://github.com/RainbowWolfer/YiffBrowser/discussions) 提出或投票。

---

## 功能

- **一只手就能操作**
  - `WASD` 移动，`E` 打开，`Q` 返回，`F` 打开右键菜单，`C` 下载，`V` 多选，`Z` / `X` 翻页（看图时旋转，看视频时快退快进）。
  - `F9` 或 `` ` `` 一键模糊窗口，`F11` 全屏，`F1` 查看全部快捷键。所有快捷键都能改，有冲突时会提示。
- **像浏览器一样的标签页**
  - 标签栏可以放在窗口任意一边，标签能按颜色分组，鼠标悬停可以预览。`Ctrl+Shift+O` 一次看到所有标签页。
  - `Ctrl+Tab` 切换最近用过的标签，`Ctrl+1..9` 直接跳转，`Ctrl+Shift+T` 恢复刚关掉的标签。
- **黑名单与高亮**
  - 规则支持 `AND`、`OR`、`NOT`、括号和元标签，可以用来隐藏帖子，也可以给帖子打上彩色徽章。
  - 可以按站点隐藏单个帖子：在搜索结果里不再出现，但在收藏夹、关联帖子和用 `id:` 直接打开时仍然能看到。
- **下载**
  - 可以下载选中的帖子、当前页、一段页码范围，或者整个图集 / 合集。文件可以按作者或搜索标签自动分文件夹，下载过的帖子会有标记。
- **看图与视频**
  - 调整窗口大小时，看图器会保持当前的缩放和位置。内置翻译注释（`N`）、幻灯片（`T`）和图片配色提取。
  - 视频用内置 FFmpeg 播放，支持硬件解码、逐帧、循环、倒放和进度条预览。图片、GIF 和视频当前帧都能复制到剪贴板。
  - 内存和磁盘缓存大小可以调，也能看到每个站点用了多少流量。
- **账号（可选）**
  - 不登录也能正常使用。填入用户名和 API Key 后可以收藏、投票、发评论，以及同步黑名单。
- **其他**
  - 收藏夹保存在本机，不需要账号。
  - 站点维护时（HTTP `502 / 503 / 520+`）会显示提示，并自动重连。
  - 设置可以导出和导入（合并或覆盖）。导出的文件不会包含密码、API Key、代理账号密码和账号名。
  - 支持触屏：在看图器和关系图里可以双指缩放、拖动平移。
  - 界面语言：English、简体中文、Русский、Bahasa Melayu。

---

## 常用快捷键

| 操作 | 默认按键 / 备用按键 |
| --- | --- |
| 移动 | `W` `A` `S` `D` / 方向键 |
| 打开 · 返回 · 右键菜单 | `E` (`Enter`) · `Q` (`鼠标后退键`) · `F` (`Menu`) |
| 在内容、标签、详情之间切换焦点 | `Tab` / `Shift+Tab` |
| 下载 · 多选模式 · 选中当前卡片 | `C` · `V` · `Space` |
| 上一页 / 下一页（或旋转 / 快进快退） | `Z` / `X` |
| 描述 / 评论 / 关系 | `4` / `5` / `6`（或 `Shift+Q` / `Shift+E`） |
| 最近标签 · 全部标签 | `Ctrl+Tab` · `Ctrl+Shift+O` |
| 模糊窗口 · 全屏 · 快捷键速查 | `F9` (`` ` ``) · `F11` · `F1` (`?`) |

---

## 下载

### 系统要求
- Windows 10（19041 及以上）或 Windows 11，**x64** 或 **ARM64** 都可以。

### 该下哪个文件？
每个 [Release](https://github.com/RainbowWolfer/YiffBrowser/releases/latest) 都有 8 个包，按下面三个问题选：

1. **x64 还是 ARM64？** 绝大多数电脑是 x64（`Win64`）。骁龙电脑（比如 Surface Pro 11）选 `ARM64`。
2. **安装版还是便携版？** 安装版装到 `C:\Program Files\RainbowWolfer\Yiff Browser\`（也可以只装到当前用户目录），带开始菜单入口和卸载程序。便携版解压到哪都能运行，所有数据都存在 `YiffBrowser.exe` 旁边的 `UserData` 文件夹里。
3. **框架依赖还是自包含？** 框架依赖版体积更小，但需要 [.NET 10 桌面运行时](https://dotnet.microsoft.com/download/dotnet/10.0)：安装版会自动帮你装，便携版需要自己装。自包含版已经带了运行时，不需要额外安装。

| 文件 | 说明 |
| --- | --- |
| `YiffBrowser_V*_Win64_Installer.exe` | x64 安装版，框架依赖（**大多数人选这个**） |
| `YiffBrowser_V*_Win64_Portable.zip` | x64 便携版，框架依赖 |
| `YiffBrowser_V*_Win64_SelfContained_Installer.exe` | x64 安装版，自包含 |
| `YiffBrowser_V*_Win64_SelfContained_Portable.zip` | x64 便携版，自包含 |
| `YiffBrowser_V*_ARM64_*` | ARM64 版，同样是这四种 |

> [!NOTE]
> **关于 Windows SmartScreen 提示**：本项目没有购买商业代码签名证书，所以第一次运行时 Windows 可能会提示 *“Windows 已保护你的电脑”*，点 **“更多信息 → 仍要运行”** 即可。所有发行文件都由 GitHub Actions 从公开源码自动编译，可以用 `SHA256SUMS.txt` 校验。

---

## 关于这个项目

- **为什么重写**：Yiff Browser 是 [E621 Browser for UWP](https://github.com/RainbowWolfer/E621-Browser-For-UWP) 的替代品。离开 UWP 之后，才能做到多站点独立窗口、不受沙盒限制的 FFmpeg 视频播放、完整的标签页管理和 ARM64 原生支持。
- **个人项目**：这是按我自己每天浏览的习惯做的软件，开源出来给习惯相近的人用。功能取舍会优先考虑我自己的使用体验和能投入的维护时间。
- **开发方式**：项目最初完全手写，现在也会配合 AI 编程助手。架构和交互由我来定，代码有严格的风格规范、零警告构建和 200 多个单元测试把关。*（这里说的只是写代码的方式。软件本身只是浏览客户端，没有任何 AI 生成图片的功能。）*

---

## 从源码构建

### 环境要求
- Windows 10（19041+）或 Windows 11
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- 可选：Visual Studio 2026 或 JetBrains Rider
- 可选（打安装包用）：[Inno Setup 7](https://jrsoftware.org/isinfo.php)

### 编译与测试

```powershell
git clone https://github.com/RainbowWolfer/YiffBrowser.git
cd YiffBrowser

# nuget.config 已配置 ./Nugets 本地包源，会自动使用
dotnet restore YiffBrowser.slnx
dotnet build YiffBrowser.slnx -c Release

dotnet test YiffBrowser.slnx -c Release
```

### 打包脚本

- `Scripts\Build Release Matrix.bat`：一次生成全部 8 个发行包、`SHA256SUMS.txt` 和发布说明（GitHub Actions 发版用的就是这个脚本）。
- `Scripts\Publish Win64.bat`：发布单个构建到 `bin\Publish\<RID>`。默认是框架依赖版，可选参数：`--rid win-arm64`、`--self-contained`、`--version`、`--output`。
- `Scripts\Publish Single EXE.bat`：自包含单文件版，支持 `win-x64` 和 `win-arm64`（`FFmpeg\` 文件夹需要和 exe 放在一起）。
- `Installer\Build Installer.bat`：用 Inno Setup 7 把发布目录打成安装包，可选参数：`--arch`、`--self-contained`、`--input-dir`、`--version`。

---

## 参与贡献与安全反馈

欢迎提交 Bug 报告、性能改进和翻译。提交前请先阅读 [CONTRIBUTING.md](CONTRIBUTING.md)、[行为准则](CODE_OF_CONDUCT.md) 和 [SECURITY.md](SECURITY.md)。

---

## 免责声明

Yiff Browser 是独立的第三方客户端，本身不托管、不创作、也不分发任何作品，所有内容都通过各站点的公开 API 直接获取。使用者需要自行遵守各站点的服务条款和所在地区的法律法规。

---

## 开源协议

[MIT License](LICENSE)
