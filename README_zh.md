<div align="center">

<img src="Source/YiffBrowser.Resources/Icons/App/AppIcon.png" alt="Yiff Browser Logo" width="112" height="112" />

# Yiff Browser

**面向 E621 与福瑞艺术站点的现代化 Windows WPF 桌面客户端。**

[English](README.md) | 简体中文

[![CI](https://github.com/RainbowWolfer/YiffBrowser/actions/workflows/ci.yml/badge.svg)](https://github.com/RainbowWolfer/YiffBrowser/actions/workflows/ci.yml)
[![Latest Release](https://img.shields.io/github/v/release/RainbowWolfer/YiffBrowser?include_prereleases&style=flat-square)](https://github.com/RainbowWolfer/YiffBrowser/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/RainbowWolfer/YiffBrowser/total?style=flat-square)](https://github.com/RainbowWolfer/YiffBrowser/releases)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20(x64)-0078D6?style=flat-square&logo=windows)](https://github.com/RainbowWolfer/YiffBrowser/releases)
[![.NET](https://img.shields.io/badge/.NET-10.0%20WPF-512BD4?style=flat-square&logo=dotnet)](https://dotnet.microsoft.com/)
[![License](https://img.shields.io/github/license/RainbowWolfer/YiffBrowser?style=flat-square)](LICENSE)

[下载最新版本](https://github.com/RainbowWolfer/YiffBrowser/releases/latest) · [反馈 Bug](https://github.com/RainbowWolfer/YiffBrowser/issues/new?template=bug_report.yml) · [功能建议](https://github.com/RainbowWolfer/YiffBrowser/issues/new?template=feature_request.yml) · [更新日志](CHANGELOG.md)

</div>

---

## 界面预览

<!--
  提示：将 SFW 截图或演示动图放到 docs/images/ 下，然后取消下面注释即可展示：
  <p align="center">
    <img src="docs/images/main-window.png" alt="Yiff Browser 主界面" width="850" />
  </p>
-->

> 界面截图与演示动图即将补充，欢迎直接前往 [Releases](https://github.com/RainbowWolfer/YiffBrowser/releases) 下载体验最新版本。

---

## 核心特性

- **浏览器级多标签体验**
  - 支持标签页分组、MRU 最近使用标签快速切换、数字键直达标签、鼠标侧键前进/后退。
  - 支持在搜索标签页内直接原地编辑标签条件，流畅不打断浏览。
- **强大的标签检索与过滤**
  - 支持布尔逻辑标签规则、高性能标签匹配、标签自动补全、云端标签列表同步以及隐藏帖子管理。
- **流畅的图片与视频浏览**
  - 窗口缩放时自动保持图片视口状态，支持全屏切换、详情面板全键盘导航以及一键媒体剪贴板操作。
  - 内置 FFmpeg 原生解码支持，开箱即播视频，无需额外安装解码器。
- **本地收藏与高度可定制**
  - 支持持久化本地收藏夹，方便离线整理作品。
  - 支持自定义快捷键、配置包导入/导出以及实时网络流量统计。
- **多语言界面**
  - 内置 **简体中文**、**English**、**Русский**、**Bahasa Melayu** 多语言支持。

---

## 支持站点与路线图

- [x] **E621** — 完整浏览、标签搜索、云端标签同步与媒体播放
- [ ] **E6AI** — 计划支持
- [ ] **FurAffinity** — 计划支持
- [ ] 更多站点集成（欢迎在 [Discussions](https://github.com/RainbowWolfer/YiffBrowser/discussions) 或 [Issues](https://github.com/RainbowWolfer/YiffBrowser/issues/new?template=feature_request.yml) 提交建议）

---

## 下载与安装

### 系统要求
- **操作系统**：Windows 10（19041 及以上）/ Windows 11（64 位 x64）
- **运行环境**：无需额外安装运行库，发行版均为**自包含构建**（已内置 .NET 10 运行时与 FFmpeg）。

### 安装包选择
前往 [Latest Release](https://github.com/RainbowWolfer/YiffBrowser/releases/latest) 下载：

| 发行包 | 说明 |
| --- | --- |
| `YiffBrowser_V*_Win64_Installer.exe` | 标准 Windows 安装程序（自动创建开始菜单快捷方式，支持卸载）。 |
| `YiffBrowser_V*_Win64_Portable.zip` | 绿色便携压缩包，解压后直接运行 `YiffBrowser.exe`。 |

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
dotnet test Source/Tests/YiffBrowser.E621.Tests/YiffBrowser.E621.Tests.csproj -c Release
```

### 打包脚本

- `scripts\Publish Win64.bat` — 发布自包含 Win64 便携目录（输出至 `bin\Publish\win-x64`）
- `scripts\Publish Single EXE.bat` — 发布单文件版（`FFmpeg\` 目录需与主程序同级保留）
- `Installer\Build Installer.bat` — 基于 `bin\Publish\win-x64` 编译 Inno Setup 安装包

---

## 参与贡献

欢迎提交 Bug 报告、功能建议、多语言翻译或 Pull Request！  
提交代码前请先阅读 [CONTRIBUTING.md](CONTRIBUTING.md)。

---

## 免责声明

Yiff Browser 是一款独立的开源第三方桌面客户端，本身不托管或分发任何作品与媒体内容；所有数据均通过各第三方站点公开 API 实时获取。使用者须自行遵守目标站点的服务条款及所在地区的相关年龄与内容法规。

---

## 开源协议

本项目基于 [MIT License](LICENSE) 开源。
