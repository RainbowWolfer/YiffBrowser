---
name: verify-yiffbrowser
description: >-
  Build, unit-test, and live-verify YiffBrowser UI changes safely using surface-wpfbuddy / surface-visual-tree
  via Z:\Apps\YiffBrowser when the LAN Surface test bench (WolferSurface) is online, falling back to local
  wpfbuddy-mcp / wpf-visual-tree with AppProfile.json backup when offline. Use whenever UI, XAML, shortcut,
  fullscreen, or media playback code in YiffBrowser is modified and needs end-to-end verification.
---

# YiffBrowser 安全构建与双 MCP 真机验证流程（靶机优先）

在修改 `YiffBrowser` 的界面、快捷键、全屏或媒体播放代码后，按以下步骤完成无损闭环验证。

## 1. 零警告构建与全量单元测试门禁

- 若局域网 Surface 靶机在线（`Test-Path Z:\Apps` 为 `True`）且本机无 Debug 实例锁住 `bin\Debug\net10.0-windows10.0.19041.0`，**不要关闭主力机日常运行中的 `YiffBrowser`**，直接执行构建与测试。
- 若本机旧 Debug 实例锁住编译输出，或需要回退到路径 B 本机测试，先按路径 B 备份 `%LOCALAPPDATA%\RainbowWolfer\YiffBrowser\Data\AppProfile.json` 再停止旧进程。

```powershell
dotnet build Source\YiffBrowser\YiffBrowser.csproj -c Debug --nologo
if ($LASTEXITCODE -eq 0) {
	dotnet test YiffBrowser.slnx -c Debug --blame-hang-timeout 10s --nologo --verbosity minimal
}
```
- 必须确保 **0 个警告、0 个错误** 且全部 xUnit 单测 **100% 通过**（务必保留 `--blame-hang-timeout 10s` 防止 STA 测试死锁挂起；新增 WPF 测试窗口/`Popup` 必须经 `WpfTestApplicationHost.CloakWindow` / `CloakPopup` 包装，禁止在测试中调用 `Activate()` 抢占主力机前台焦点）。

## 2. 启动 Debug 实例并附加双 WPF MCP

先检测靶机状态：`Test-Path Z:\Apps`

### 路径 A（首选）：Surface 远程靶机零干扰验证（`Z:\Apps` 在线）
1. **停止靶机旧测试实例**（绝不触碰主力机进程与主力机 `AppProfile.json`）：
   - 调用 `surface-wpfbuddy` 的 `wpf_kill_app`，或执行：
     ```powershell
     ssh -o BatchMode=yes R-Wolfer@192.168.31.44 "taskkill /IM YiffBrowser.exe /F 2>nul & exit /b 0"
     ```
2. **增量同步 Debug 产物到 `Z:\Apps\YiffBrowser`**：
   ```powershell
   robocopy "bin\Debug\net10.0-windows10.0.19041.0" "Z:\Apps\YiffBrowser" /MIR /MT:8 /NFL /NDL /NJH /NJS
   ```
   *(注：`robocopy` 退出码 `0..7` 均为成功，仅 `>= 8` 代表出错。)*
3. **远端启动并附加双 MCP**：
   - 调用 `surface-wpfbuddy` 的 `wpf_launch_app`：
     - `executablePath`: `"Z:\\Apps\\YiffBrowser\\YiffBrowser.exe"`
     - `workingDirectory`: `"Z:\\Apps\\YiffBrowser"`
   - 使用返回的 `processId` 调用 `surface-visual-tree` 的 `wpf_attach`（Debug 构建已在 `App.Mcp.cs` 内预置探针，无需 `auto_inject`）。

### 路径 B（回退）：主力机本地安全验证（靶机离线或用户指定本机）
1. **备份多窗口会话**（用户通常开着 E621 / E926 / Floofgens / Blep.art 多个窗口和十几个标签页，状态位于 `%LOCALAPPDATA%\RainbowWolfer\YiffBrowser\Data\AppProfile.json`）：
   ```powershell
   $profile = "$env:LOCALAPPDATA\RainbowWolfer\YiffBrowser\Data\AppProfile.json"
   if (Test-Path $profile) { Copy-Item $profile "$profile.verify.bak" -Force }
   ```
2. **停止旧进程释放文件锁**：
   ```powershell
   Get-Process -Name "YiffBrowser" -ErrorAction SilentlyContinue | Stop-Process -Force
   ```
   *(注：先备份 `AppProfile.json` 再强杀可防止逐个 `CloseMainWindow()` 时只把最后关闭的单个窗口记入 `OpenModules`，从而完整保留用户原本的多窗口状态。)*
3. **本机启动并附加双 MCP**：
   - 调用 `wpfbuddy-mcp` 的 `wpf_launch_app`：
     - `executablePath`: `<repo-root>\bin\Debug\net10.0-windows10.0.19041.0\YiffBrowser.exe`
     - `workingDirectory`: `<repo-root>\bin\Debug\net10.0-windows10.0.19041.0`
   - 使用返回的 `processId` 调用 `wpf-visual-tree` 的 `wpf_attach`（无需 `auto_inject`）。

## 3. 真机交互、零绑定错误与视觉自检（双路径通用）
1. **触发目标路径**：用 `wpf_find_elements`（优先按 `text` + `type_name` + `visible_only: true` 精确查找，避免整树 dump）、`wpf_click_element`、`wpf_send_keys` 实测新功能。
2. **检查 WPF 绑定错误**：调用 `wpf_get_binding_errors`，必须确保 `count == 0`。
3. **截图并用 `read_file` 视觉检查**：
   - 普通纯 WPF 局部控件：可用 `wpf_capture_screenshot`（`element_handle` + `mode: "render"`）。
   - **涉及 `FlyleafHost` 视频画面、已打开的 `ContextMenu` 或 `<Popup>` 弹窗**：必须先调用 `wpf_focus_window` 确保窗口处于前台焦点，再使用 `mode: "screen"` 捕获真实屏幕像素（否则 `wpf-visual-tree` 会报失去前台焦点中止）。
   - **涉及 `FlyleafHost` 全屏/显隐变更**：用 Win32 `EnumChildWindows` + `IsWindowVisible` 确认 `Surface` 与 `Overlay` 子窗口保持 `vis = True`（`WS_VISIBLE` 未丢失）且无多余泄漏的子 HWND（路径 A 下需在靶机桌面会话 `SessionId = 1` 检查）。
   - **涉及触屏与手势改动**：使用 `surface-visual-tree`（或本机 `wpf-visual-tree`）的 `wpf_touch_gesture`（`tap`、`long_press`、`swipe`、`pinch`、`rotate`）实测触屏滚动（`PanningMode`）、拖拽防抖阈值与双指捏合缩放（`ImageViewer` / `RelationsGraphView`）。`MAX.MCP.WpfVisualTreeInspector 0.21.1+` 与 `wpf_focus_window` 已内置后台前台锁自置顶，若因靶机息屏/锁屏被拦截，须在报告中注明并结合 STA 单测锁定不变量。
   - **涉及剪贴板图像复制**：用 `powershell -STA -NoProfile` 调用 `[System.Windows.Clipboard]::ContainsImage()` 校验实际像素尺寸（路径 A 下须在靶机 `SessionId = 1` 执行，切勿误查主力机剪贴板）。

## 4. 清理测试痕迹并交还运行态
- **路径 A（Surface 靶机）**：测试完成后按需清理靶机临时脏数据，可保持最新 `YiffBrowser.exe` 在靶机运行方便目视确认；全程无需重启或恢复主力机会话。
- **路径 B（主力机回退）**：若测试过程中添加了临时隐藏帖子、临时收藏夹或临时标签页，在 UI 中撤销/关闭，或停止进程后从 `$profile.verify.bak` 还原并删除 `.verify.bak`，最后重新启动最新 `YiffBrowser.exe` 交还用户。

## 5. 本地自动 Commit 收口（严禁 Push）
- 当零警告构建、全量单测与双 MCP 真机验收全部通过后，核对 `git status --short` 与 `git diff --stat`（确认无临时测试文件、构建垃圾或敏感信息），将本次任务的变更暂存并在本地自动执行 `git commit`。
- Commit Message 必须使用**简洁地道的英文**（首行祈使句概括核心改动，多模块/复杂变更可空一行附一段简短英文说明，与仓库既有提交历史风格一致）。
- **严禁执行 `git push`**，除非用户在当前对话中明确要求推送。
