---
name: verify-yiffbrowser
description: >-
  Build, unit-test, and live-verify YiffBrowser UI changes safely using wpfbuddy-mcp and wpf-visual-tree
  without losing the user's multi-window restored tabs in AppProfile.json. Use whenever UI, XAML, shortcut,
  fullscreen, or media playback code in YiffBrowser is modified and needs end-to-end verification.
---

# YiffBrowser 安全构建与双 MCP 真机验证流程

在修改 `YiffBrowser` 的界面、快捷键、全屏或媒体播放代码后，按以下步骤完成无损闭环验证。

## 1. 备份会话并优雅关闭运行中的实例
用户通常同时开着多个站点窗口（E621 / E926 / Floofgens / Blep.art）和十几个标签页，状态存储在 `%LOCALAPPDATA%\RainbowWolfer\YiffBrowser\Data\AppProfile.json`。

1. **备份 `AppProfile.json`**（若后续测试会增删页签、收藏夹、隐藏列表或黑名单）：
   ```powershell
   $profile = "$env:LOCALAPPDATA\RainbowWolfer\YiffBrowser\Data\AppProfile.json"
   if (Test-Path $profile) { Copy-Item $profile "$profile.verify.bak" -Force }
   ```
2. **停止旧进程释放编译文件锁**：
   ```powershell
   Get-Process -Name "YiffBrowser" -ErrorAction SilentlyContinue | Stop-Process -Force
   ```
   *(注：先备份 `AppProfile.json` 再强杀可防止逐个 `CloseMainWindow()` 时只把最后关闭的单个窗口记入 `OpenModules`，从而完整保留用户原本的多窗口状态；若无需回滚且只希望正常刷盘，再使用优雅退出。)*

## 2. 零警告构建与全量单元测试
```powershell
dotnet build Source\YiffBrowser\YiffBrowser.csproj -c Debug --nologo
if ($LASTEXITCODE -eq 0) {
    dotnet test YiffBrowser.slnx -c Debug --nologo --verbosity minimal
}
```
- 必须确保 **0 个警告、0 个错误** 且全部 xUnit 单测 **100% 通过**。

## 3. 启动 Debug 实例并附加双 WPF MCP
1. 调用 `wpfbuddy-mcp` 的 `wpf_launch_app`：
   - `executablePath`: `c:\Users\RainbowWolfer\source\repos\YiffBrowser\Source\YiffBrowser\bin\Debug\net10.0-windows10.0.19041.0\YiffBrowser.exe`
   - `workingDirectory`: `c:\Users\RainbowWolfer\source\repos\YiffBrowser\Source\YiffBrowser\bin\Debug\net10.0-windows10.0.19041.0`
2. 使用返回的 `processId` 调用 `wpf-visual-tree` 的 `wpf_attach`（Debug 构建已在 `App.Mcp.cs` 内预置探针，无需 `auto_inject`）。

## 4. 真机交互、零绑定错误与视觉自检
1. **触发目标路径**：用 `wpf_find_elements`（优先按 `text` + `type_name` + `visible_only: true` 精确查找，避免整树 dump）、`wpf_click_element`、`wpf_send_keys` 实测新功能。
2. **检查 WPF 绑定错误**：调用 `wpf_get_binding_errors`，必须确保 `count == 0`。
3. **截图并用 `read_file` 视觉检查**：
   - 普通纯 WPF 局部控件：可用 `wpf_capture_screenshot`（`element_handle` + `mode: "render"`）。
   - **涉及 `FlyleafHost` 视频画面、已打开的 `ContextMenu` 或 `<Popup>` 弹窗**：必须使用 `mode: "screen"` 捕获真实屏幕像素。
   - **涉及 `FlyleafHost` 全屏/显隐变更**：用 Win32 `EnumChildWindows` + `IsWindowVisible` 确认 `Surface` 与 `Overlay` 子窗口保持 `vis = True`（`WS_VISIBLE` 未丢失）且无多余泄漏的子 HWND。
   - **涉及剪贴板图像复制**：用 `powershell -STA -NoProfile` 调用 `[System.Windows.Clipboard]::ContainsImage()` 校验实际像素尺寸。

## 5. 清理测试痕迹并交还运行态
- 若测试过程中添加了临时隐藏帖子、临时收藏夹或临时标签页，在 UI 中撤销/关闭，或停止进程后从 `$profile.verify.bak` 还原并删除 `.verify.bak` 后重新启动最新 `YiffBrowser.exe`。
- 保持最新编译通过的 `YiffBrowser.exe` 处于运行状态，方便用户直接上手体验。
