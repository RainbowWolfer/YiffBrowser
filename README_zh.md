<div align="center">

<img src="Source/YiffBrowser.Resources/Icons/App/AppIcon.png" alt="Yiff Browser Logo" width="112" height="112" />

# Yiff Browser

**面向 E621、E926、E6AI、Floofgens 与 Blep.art 的高性能、全键盘友好型 Windows WPF 桌面浏览器。**

*由 [E621 Browser for UWP](https://github.com/RainbowWolfer/E621-Browser-For-UWP) 同作者基于 .NET 10 与现代 WPF 从零重构的桌面端续作。*

[English](README.md) | 简体中文

[![CI](https://github.com/RainbowWolfer/YiffBrowser/actions/workflows/ci.yml/badge.svg)](https://github.com/RainbowWolfer/YiffBrowser/actions/workflows/ci.yml)
[![Latest Release](https://img.shields.io/github/v/release/RainbowWolfer/YiffBrowser?include_prereleases&style=flat-square)](https://github.com/RainbowWolfer/YiffBrowser/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/RainbowWolfer/YiffBrowser/total?style=flat-square)](https://github.com/RainbowWolfer/YiffBrowser/releases)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20(x64)-0078D6?style=flat-square&logo=windows)](https://github.com/RainbowWolfer/YiffBrowser/releases)
[![.NET](https://img.shields.io/badge/.NET-10.0%20WPF-512BD4?style=flat-square&logo=dotnet)](https://dotnet.microsoft.com/)
[![License](https://img.shields.io/github/license/RainbowWolfer/YiffBrowser?style=flat-square)](LICENSE)

[下载最新版本](https://github.com/RainbowWolfer/YiffBrowser/releases/latest) · [社区讨论](https://github.com/RainbowWolfer/YiffBrowser/discussions) · [反馈 Bug](https://github.com/RainbowWolfer/YiffBrowser/issues/new?template=bug_report.yml) · [功能建议](https://github.com/RainbowWolfer/YiffBrowser/issues/new?template=feature_request.yml) · [更新日志](CHANGELOG.md)

</div>

---

## 界面预览

<p align="center">
  <img src="docs/images/posts-grid.png" alt="彩色标签组与多列瀑布流卡片浏览" width="900" />
  <br />
  <sub><b>浏览器式多标签工作区</b> —— 彩色可折叠标签组、自适应卡片网格、分级徽章与实时流量统计。</sub>
</p>

<p align="center">
  <img src="docs/images/post-detail.png" alt="三栏详情页、顶部胶片预览条、分类标签与配色提取" width="900" />
  <br />
  <sub><b>三栏沉浸详情页</b> —— 顶部胶片缩略图条、彩色分类标签、窗口缩放自适应视口保持与画面主色调提取。</sub>
</p>

<p align="center">
  <img src="docs/images/shortcut-cheatsheet.png" alt="实时快捷键速查遮罩面板" width="900" />
  <br />
  <sub><b>左手单手全键盘操作体系</b> —— 随时按 <code>F1</code> 呼出实时快捷键速查面板，支持主/副双键位自定义与冲突检测。</sub>
</p>

---

## 已支持站点

支持 **5 大站点同时开启独立窗口浏览**，每个站点拥有专属主题强调色、独立的持久会话页签、书签、标签规则与本地收藏夹（任务栏图标支持合并带角标或按站点独立显示）：

| 站点 | 域名 | 支持说明 |
| --- | --- | --- |
| **E621** | `e621.net` | 完整浏览、布尔标签规则、图集/合集（Pools & Sets）、评论、关系图谱、云端黑名单同步 |
| **E926** | `e926.net` | 独立 **SFW 全年龄锁定（强制 `rating:s`）** 安全浏览窗口 |
| **E6AI** | `e6ai.net` | 原生支持，独立页签会话、标签过滤、下载与本地收藏 |
| **Floofgens** | `floofgens.net` | 原生支持，专属紫罗兰主题配色 |
| **Blep.art** | `blep.art` | 原生支持，专属活力橙主题配色 |

> 希望支持其他站点？欢迎前往 [Discussions](https://github.com/RainbowWolfer/YiffBrowser/discussions) 提出或投票！

---

## 核心特性

- **左手单手全键盘操控体验**
  - 核心交互围绕左手单手精心打磨：`WASD` 移动焦点、`E` 确认打开、`Q` 返回、`F` 呼出右键菜单、`C` 一键下载、`V` 多选标记、`Z` / `X` 翻页（或图片旋转 / 视频快退快进）。
  - 内置 **老板键 / 一键模糊隐藏**（`F9` 或 `` ` ``）、无边框丝滑全屏（`F11`）以及实时 **快捷键速查遮罩**（`F1` / `?`），全动作支持双键位重绑定。
- **现代浏览器级多标签管理**
  - 标签栏支持 **上 / 下 / 左 / 右四方向停靠**、彩色可折叠标签组、标签悬停预览以及 **Tab Overview 鸟瞰视图**（`Ctrl+Shift+O`）。
  - 支持 `Ctrl+Tab` MRU 最近访问面板、`Ctrl+1..9` 直达页签、页签原地编辑搜索词、鼠标侧键前进/后退以及批量恢复最近关闭页签（`Ctrl+Shift+T`）。
- **AST 布尔标签引擎、高亮徽章与云端同步**
  - **黑名单**与自定义**高亮徽章**均支持完整布尔表达式（`AND`、`OR`、`NOT`、括号嵌套与元标签）。
  - 支持标签自动补全、按站点持久化**隐藏指定帖子**（普通列表中自动隐藏，收藏夹、关系页及单帖 `id:` 查询中自动放行），以及带一键撤销（Undo Pull）的云端黑名单同步。
- **流畅媒体查看、内置 FFmpeg 视频解码与二级缓存**
  - 图片查看器在窗口缩放时自动保持相对缩放倍率与中心锚点，支持图片翻译注释浮层（`N`）、幻灯片播放（`T`）与主色调色卡提取。
  - 基于**内置 FFmpeg** 的硬件加速视频播放（支持逐帧步进、循环、倒放、进度条预览，以及将原图 / GIF / 视频当前帧一键复制到系统剪贴板）。
  - 支持可配置内存 LRU 上限的**内存 + 磁盘二级媒体缓存**与分类实时网络流量监控。
- **本地收藏夹、断线韧性与隐私安全导出**
  - 支持跨会话持久化的离线**本地收藏夹**。
  - 自动识别 HTTP `502 / 503 / 520+` 站点维护状态并显示自动重连倒计时。
  - 支持全量设置与列表配置包导入/导出（合并去重或覆盖），导出时**自动剔除密码、API Key、代理密码与同步账号名等隐私字段**。
  - 多语言界面：内置 **简体中文**、**English**、**Русский**、**Bahasa Melayu**。

---

## 常用左手快捷键速览

| 操作 | 默认主键位 / 副键位 |
| --- | --- |
| 焦点移动 / 列表导航 | `W` `A` `S` `D` / 方向键 |
| 确认打开 · 返回上一级 · 右键菜单 | `E` (`Enter`) · `Q` (`鼠标后退侧键`) · `F` (`Menu`) |
| 跨区域切换焦点（主内容 ↔ 左侧标签 ↔ 右侧详情） | `Tab` / `Shift+Tab` |
| 快速下载 · 切换多选模式 · 勾选当前卡片 | `C` · `V` · `Space` |
| 上一页 / 下一页（图片旋转 / 视频快退快进） | `Z` / `X` |
| 详情页右侧切换（描述 / 评论 / 关系） | `4` / `5` / `6`（或 `Shift+Q` / `Shift+E`） |
| 最近使用页签切换 · 页签鸟瞰视图 | `Ctrl+Tab` · `Ctrl+Shift+O` |
| 老板键一键模糊隐藏 · 全屏切换 · 快捷键速查表 | `F9` (`` ` ``) · `F11` · `F1` (`?`) |

---

## 下载与安装

### 系统要求
- **操作系统**：Windows 10（19041 及以上）/ Windows 11（64 位 x64）
- **运行环境**：无需额外安装运行库，发行版均为**自包含构建**（已内置 .NET 10 运行时与 FFmpeg）。

### 安装包选择
前往 [Latest Release](https://github.com/RainbowWolfer/YiffBrowser/releases/latest) 下载：

| 发行包 | 说明 |
| --- | --- |
| `YiffBrowser_V*_Win64_Installer.exe` | 标准 Windows 安装程序（默认安装至 `C:\Program Files\RainbowWolfer\Yiff Browser\`，支持开始菜单快捷方式与干净卸载）。 |
| `YiffBrowser_V*_Win64_Portable.zip` | 绿色便携压缩包，解压到任意目录即可直接运行 `YiffBrowser.exe`。 |

> [!NOTE]
> **关于 Windows SmartScreen 拦截提示**：由于本项目是免费的个人独立开源软件，未购买商业代码签名证书，首次运行安装程序时 Windows 可能会弹出 *“Windows 已保护你的电脑”* 提示。点击 **“更多信息 → 仍要运行”** 即可。所有发行包均由 GitHub Actions 官方云端服务器从公开源码自动编译生成，并附带 `SHA256SUMS.txt` 供校验。

---

## 关于本项目与开发背景

- **E621 Browser for UWP 同作者续作**：本项目是同作者（`@RainbowWolfer`）早期作品 [E621 Browser for UWP](https://github.com/RainbowWolfer/E621-Browser-For-UWP) 的全新桌面端精神续作。告别陈旧的 UWP 沙盒限制后，采用 .NET 10 + WPF 实现了多站点独立窗口、原生 FFmpeg 视频流畅播、深度标签页管理等以前在 UWP 中难以施展的桌面体验。
- **个人自用驱动（Personal Passion Project）**：这首先是一个**“面向作者自己日常怎么舒服怎么来”**的个人兴趣项目，交互细节（如左手单手键盘流、多窗口会话防丢等）都源于作者自己的高频使用习惯，同时也开源出来分享给喜欢这套交互的朋友。功能规划与取舍会优先考虑作者自身的实际体验与维护精力。
- **开发方式说明**：项目早期由作者纯手写（手搓）搭建起步，后续逐步演进为结合 **AI 辅助编码**（半 Vibe-Coding）的开发模式——由作者把控架构设计、交互细节、严格的 `.editorconfig` 零警告代码规范与 200+ 项自动化单元测试，借助 AI 提升日常编码与迭代效率。*（注：此处仅指软件工程层面的 AI 辅助写代码，本软件本身仅作为纯粹的浏览客户端，不包含任何生成式 AI 绘图功能。）*

---

## 从源码构建

### 环境要求
- Windows 10 (19041+) 或 Windows 11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- 可选：Visual Studio 2022/2026 或 JetBrains Rider
- 可选（构建安装程序时）：[Inno Setup 6/7](https://jrsoftware.org/isinfo.php)

### 编译与测试

```powershell
git clone https://github.com/RainbowWolfer/YiffBrowser.git
cd YiffBrowser

# 还原依赖并编译（nuget.config 已自动配置 ./Nugets 本地包源）
dotnet restore YiffBrowser.slnx
dotnet build YiffBrowser.slnx -c Release

# 运行单元测试
dotnet test YiffBrowser.slnx -c Release
```

### 打包脚本

- `Scripts\Publish Win64.bat` — 发布自包含 Win64 便携目录（输出至 `bin\Publish\win-x64`）
- `Scripts\Publish Single EXE.bat` — 发布单文件版（`FFmpeg\` 目录需与主程序同级保留）
- `Installer\Build Installer.bat` — 基于 `bin\Publish\win-x64` 编译 Inno Setup 安装包

---

## 参与贡献与安全反馈

欢迎提交 Bug 报告、性能优化或多语言翻译！详情请参阅 [CONTRIBUTING.md](CONTRIBUTING.md)、[社区行为准则](CODE_OF_CONDUCT.md) 与 [SECURITY.md](SECURITY.md)。

---

## 免责声明

Yiff Browser 是一款独立的开源第三方桌面客户端，本身不托管、不生成、也不分发任何作品与媒体内容；所有数据均通过各第三方站点公开 API 实时获取。使用者须自行遵守目标站点的服务条款及所在地区的相关年龄与内容法规。

---

## 开源协议

本项目基于 [MIT License](LICENSE) 开源。
