---
name: maintain-docs-site
description: >-
  Update YiffBrowser's public-facing text: the GitHub Pages site (docs/), README.md / README_zh.md,
  CHANGELOG.md, GitHub repo description, AlternativeTo listing and the legacy E621-Browser-For-UWP banner.
  Covers positioning, plain-language copy rules, release-time sync checklist and page verification.
  Use when editing any of these, preparing a release, or writing promo / listing copy.
---

# YiffBrowser 对外文案与官网维护

## 1. 定位（所有对外文本统一）
- 一句话定位：**A multi-site desktop browser for E621, E926, Floofgens and Blep.art**（中文：多站点 Windows 桌面浏览器）。
- 7 个板块分量均等，顺序固定：每个站点一个窗口 → 标签页与标签组 → 下载管理 → 专注浏览与播放 → 过滤与高亮 → 个性化 → 键盘、鼠标与触屏；最后用“其他”收尾（不登录可用、代理、便携、剪贴板、维护自动重连、设置导出脱敏）。
- 键盘只是其中一个板块，**不要**写成 keyboard-first / 围绕键盘设计。
- 已退役站点（目前是 `E6AI`，见 `ModuleTypeExtensions.IsRetired()`）不出现在任何宣传文本里。

## 2. 文案规则（去 AI 味）
- 用户能得到什么，而不是用了什么技术：禁止 `AST-powered`、`atomic`、`2-tier`、`viewport-preserving`、`Browser-Grade`、`seamless / effortless / snappy`，中文禁止“精心打磨、丝滑、N 大站点、高性能”等形容词堆砌。
- 标题用 sentence case（`Supported sites`），不写口号式 Title Case；少用 em dash（—）和加粗。
- 同类条目不要套同一个句式（反例：“Native integration with…”连写五遍）。
- **不主动自证清白**：不写 “all screenshots are SFW”“safe for work” 这类话，只要截图本身是 SFW 就行。
- 技术栈（.NET 10 / WPF）放到 FAQ、徽章或开发相关章节，不放首屏。
- 每条功能描述写之前先去代码核实（域名、快捷键、选项枚举等），不确定就不写。

## 3. 视觉规则（docs/styles.css）
- 主色用 E621 窗口的蓝 `#2589F5`（文字用浅一档、按钮用深一档保证对比度），不要用紫青渐变、渐变文字或大面积径向光晕。
- 标题图标：细线条单色 SVG（`.h-icon`，描边用 `var(--accent)`），直接放在 `h2` / `h3` 左侧；**不要**套带底色的方框图标卡片。
- 功能区用文字栅格加分隔线，站点用列表；截图是最强的素材，首屏给整宽。
- 下载表格在 520～1440px 任意宽度都不能出现横向滚动条（按钮只显示“图标 + 体积”，屏幕阅读器用的 `Download` 文字放在 `.visually-hidden` 里）。

## 4. 发版同步清单（每次打 tag 前后）
1. `CHANGELOG.md`：把 `[Unreleased]` 改成 `[x.y.z] - YYYY-MM-DD`，再新建一个空的 `[Unreleased]`。
2. `docs/index.html`：更新 JSON-LD 里的 `softwareVersion`、Hero 的静态 `vX.Y.Z` 链接和文案、8 个下载链接的文件名与体积（以 Release API 为准）、发布日期那一行。`docs/app.js` 运行时会覆盖这些值，但爬虫看到的是静态值。
3. `docs/sitemap.xml`：更新 `<lastmod>`。
4. README（中英文）：包矩阵、系统要求、打包脚本有变化时同步。
5. 体积以 `https://api.github.com/repos/RainbowWolfer/YiffBrowser/releases/latest` 为准（本机直连受限时走 `--socks5-hostname 127.0.0.1:10808`）。
6. `docs/index.html` 里的 `google-site-verification` 和 `msvalidate.01` 两行 meta 永远不能删。

## 5. 验证命令（PowerShell 5.1）
- **整页截图**：
  `msedge --headless=new --disable-gpu --hide-scrollbars --allow-file-access-from-files --window-size=1440,4300 --screenshot=<out.png> file:///.../docs/index.html`
- **手机宽度**：headless 窗口小于约 500px 会被强制放宽，所以要写一个外壳页，用 `<iframe style="width:390px">` 套住 `index.html`，再按 520px 宽度截图。
- **溢出检测**：把 `index.html` 复制到 scratch，CSS 改成绝对路径，注入脚本，把每个 `.table-wrapper` 的 `scrollWidth/clientWidth` 写进 `body[data-m]`；对每个宽度分别执行 `--dump-dom --virtual-time-budget=3000` 并比对两个值。
- **JS 语法**：`node --check docs\app.js`。
- **GitHub README 预览**：POST `https://api.github.com/markdown`，参数 `{"text":..., "mode":"markdown"}`（**不要用 `gfm`**，它会把换行渲染成 `<br>`）；返回的 HTML 套上 `github-markdown-css` 暗色主题，用带 `--proxy-server=socks5://127.0.0.1:10808` 的 Edge 截图（要用 `Start-Process -Wait`）。
- 编码：`docs/*` 与 `CHANGELOG.md` 用 UTF-8 无 BOM + CRLF；`README*.md` 保持现在的 LF。

## 6. 外部平台（需要用户自己在网页上操作，只提供文案）
- **GitHub 仓库 Description**：`A multi-site Windows desktop browser for E621, E926, Floofgens and Blep.art: a window per site, tabs, a download manager and a built-in video player.`
- **AlternativeTo**：描述按第 1 节的定位写；Features 只勾确实有的；不要付费加速审核；图标上传 `AppIcon.png`（SVG 链接可能拉取失败）。
- **老仓库 E621-Browser-For-UWP**：顶部放 Yiff Browser 横幅（图标、“不再维护”、下载 / 官网 / 源码三个按钮、截图）；Microsoft Store 一节写 “removed from the Microsoft Store”，不写 “taken down by Microsoft”。
- 本机那份老仓库不是 git 仓库，本机也没有 `gh`，所以外部平台和老仓库都只能出文案、做预览，让用户自己粘贴。
