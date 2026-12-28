# Yiff Browser 项目规则（AGENTS.md）

## 1. 项目定位与协作约定
- **项目简介**：基于 **.NET 10 + C# 14 + WPF + HandyControl + FlyleafLib** 的现代化多站点图片/视频桌面浏览器，支持 **E621、E926、Floofgens、Blep.art** 多窗口独立或合并任务栏浏览（`E6AI` 站点已于 2026-11 关站，`ModuleType.E6AI` 仅为兼容旧会话保留，入口已隐藏且不再恢复窗口，宣传文案不再提及；作者：`RainbowWolfer`，安装包默认路径规范：`C:\Program Files\RainbowWolfer\Yiff Browser\`）。
- **语言与沟通习惯**：
  - 与用户交流、方案讨论、总结汇报、规则文档**统一使用简洁清晰的中文**；涉及设计取舍或存在多套方案时，先给出推荐方案与清晰对比（善用 `/grill-me` 风格对齐需求），确认后再动手。
  - 软件 **UI 界面文案、Toast 提示、日志、代码标识符与注释、Git Commit Message 保持地道英文**（多语言 JSON 语言包位于 `Source/YiffBrowser.Strings/Locales/{en,zh-Hans,furry}.json`，以 `en.json` 为唯一基准，运行时支持 `auto / en / zh-Hans / furry / qps-ploc` 零重启热切换及 `Data/Languages/*.json` 外置覆盖/社区语言包）。
  - 公开文档、Issue/PR 模板及对外展示截图保持 **SFW（Safe For Work）**。
- **对外文案与官网**：修改 `docs/`（GitHub Pages）、README、CHANGELOG 或撰写推广 / 收录文案前，先加载 `maintain-docs-site` Skill（统一的多站点定位、去 AI 味规则、发版同步清单）。

---

## 2. 工程架构与模块职责
解决方案入口为根目录 `YiffBrowser.slnx`，使用本地包源 `./Nugets`（`nuget.config`）解析 `RW.Common`、`RW.Common.WPF`、`RW.Base.WPF`、`RW.Icons` 及 Debug 专用 MCP 探针包：

- `Source/YiffBrowser`：启动壳层、单进程多窗口生命周期、托盘菜单（`SystemTrayContextMenu`）、Debug 双 WPF MCP 探针启动与销毁（`App.Mcp.cs`，**仅 `#if DEBUG` 编译引入**，严禁打入 `Release` 产物）。
- `Source/YiffBrowser.BaseFramework`：跨站点通用底座
  - `Localization/`：`LocalizationService`（`en` / `zh-Hans` / `furry` / `qps-ploc` 零重启热切换、外置 `Data/Languages/*.json` 合并、HandyControl 语言同步）、`TranslationSource`、`LocFormatter`（命名/位置参数 + 内联复数）、`FurryTextTransformer`、`PseudoLocalizer`、`DataGridLocalization`（`DataGrid.Custom` 自动重算热切换后的 `Auto` 列宽）、`Tr / TrFmt / EnumItems / EnumText` XAML 扩展。
  - `Controls/`：`WindowBase`（固定窗口模板 + 原子级 Win32 全屏切换）、`ImageViewer`（窗口/容器尺寸变化时按视口模式自适应缩放与中心锚点保持）、`ShortcutCaptureBox`、`ShortcutCheatSheetOverlay`。
  - `Shortcuts/`：`ShortcutActions`（全量动作 ID 与默认主/副双键位注册表）、`ShortcutService`（重绑定、清除、双键位、冲突检测、重置）、`LeftHandNavigationHelper`（左手单手焦点移动与菜单导航辅助）。
  - `Services/`：`BitmapCacheService` & `VideoCacheService`（带加载阶段 `CacheLoadingStage`、实时字节大小与可配置内存 LRU 上限的二级缓存）、`NetworkTrafficService`（实时速率与分类流量统计）、`SiteStatusService`（HTTP 502/503/520+ 站点维护识别与自动重连倒计时）、`AppSettingsService`、`AppProfileService`、`SettingsPackageService`（支持 `MergeDeduplicate` 与 `Replace` 的全量设置/列表导入导出与隐私脱敏）。
- `Source/Modules/YiffBrowser.E621`：多站点核心业务模块（通过 `ModuleType` 区分站点）
  - **站点路由特殊规则**：`E926` 搜索与数据请求走 `e621.net` API Host 并强制合并 `rating:s` 安全分级标签；`E621`、`Floofgens`（`floofgens.net`）、`BlepArt`（`blep.art`）直连各自 API Host（已退役的 `E6AI` 由 `ModuleTypeExtensions.IsRetired()` / `ActiveModules` 统一拦截，严禁重新暴露入口）。
  - **核心业务功能**：浏览器式彩色可折叠标签组（`TabControlEx` 四方向停靠 + 悬停预览 + 拖拽归组 + Overview 视图）、`Ctrl+Tab` MRU 最近访问切换面板与 `Ctrl+1..9` 直达、页签原地 `Edit Tags` 弹窗、支持布尔条件表达式（与/或/非/括号/元标签）的 `TagMatcher` AST 黑名单与高亮徽章（`HighlightBadgeControl`）及云端同步（含进度锁定与一键撤销 Pull）、本地收藏夹（`LocalCollectionService`）、按站点持久化隐藏指定帖子（`HiddenPostsService`，在普通网格/翻页中强制隐藏，在 `Collection`、`Relations` 及单贴 `id:12345` 标签页中自动放行）、原图/GIF/视频当前帧复制到剪贴板（`PostImageClipboardHelper`）。
- `Source/YiffBrowser.Strings` & `Source/YiffBrowser.Strings.Generator`：内嵌 JSON 语言包（`Locales/en.json`、`zh-Hans.json`、`furry.json`）及编译期增量源生成器（从 `en.json` 生成顶层扁平强类型 `LocKeys` 常量）；已全面移除旧版 `.resx` 与 `ResXManager.config.xml`。
- `Source/YiffBrowser.Resources`：通过 T4 模板生成强类型图标与图片资源（`Icons/App` 与 `Icons/Sites` 分目录管理，图标优先采用纯净无多余外框描边的 SVG 并与 `RW.Icons` 视觉规范统一）。
- `Source/YiffBrowser.Redist`：内置 FFmpeg 原生运行库。
- `Source/Tests/YiffBrowser.E621.Tests`：xUnit 单元测试集（改完功能必须同步补充单测并确保 100% 通过）。
- `Scripts/` & `Installer/`：`Publish Win64.bat`、`Publish Single EXE.bat`、`Installer/Build Installer.bat`（修改版本号时须保持 `Directory.Build.props` 与 Inno Setup `.iss` 脚本同步）。

---

## 3. C# / XAML 代码风格铁律（严格遵循 `.editorconfig`）
1. **Tab 缩进 + CRLF**：所有 `.cs` 与 `.xaml` 一律使用 **Tab（宽度 4）** 缩进，`CRLF` 换行。
2. **左花括号同行（K&R 风格，非 C# 默认 Allman）**：
   - `csharp_new_line_before_open_brace = none`：`class`、方法、`if / else / try / catch / finally / foreach / switch` 的 `{` **必须写在同一行末尾**，严禁另起一行。
   - 命名空间一律使用文件级声明（`namespace Foo.Bar;`），`using` 置于 `namespace` 之外。
3. **显式类型优先（禁用 `var`）**：
   - `csharp_style_var_* = false`：局部变量与循环变量**一律写出显式类型**（结合目标类型 `new(...)` 与 C# 集合表达式 `[]`），不要写 `var`；成员访问不加冗余 `this.`。
4. **0 警告 / 0 错误门禁**：
   - 构建必须保持 **0 Warnings, 0 Errors**。在 `async` 方法中调用火后即忘的 `Dispatcher.BeginInvoke(...)` 时，必须写成 `_ = Dispatcher.BeginInvoke(...)` 消除 `CS4014` 警告。

---

## 4. 交互体验与数据安全设计准则
1. **左手单手全键盘操作一等公民**：
   - 核心交互围绕左手单手设计：`WASD` 上下左右（方向键为副键位）、`E` 确认/展开、`Q` 返回、`F` 打开右键菜单、`C` 下载、`V` 选中。
   - 详情页 `Tab` 键焦点按**视觉左 → 中 → 右**循环（`Shift+Tab` 为右 → 中 → 左）；左侧标签列表到顶再按 `W` 进入搜索框，按 `Esc` 退回列表；右侧 `Description / Comments / Relations` 支持 `4 / 5 / 6` 或 `Shift+Q / Shift+E` 切页，进入焦点后内部支持 `WASD / E / F` 翻阅评论与点击关系卡片。
   - **任何新增快捷键**必须注册到 `ShortcutActions.cs`，通过 `ShortcutUI` 接入动态提示，并确保 `ShortcutSystemTests` 零键位冲突测试通过。
2. **拒绝“AI 味”碎片化 UI，坚持样式收敛、偶数字号阶梯与交互闭环**：
   - 严禁在多个 XAML 里复制粘贴近似的圆角卡片/徽章模板——统一收敛到共享控件或 `Theme.xaml` / `FrameworkTheme.xaml` 样式，保证改一处全局生效。
   - **偶数字号阶梯铁律**：所有 XAML（特性、`<Setter Property="FontSize">`、资源）与 C#（含 `DTextView` 动态缩放）中的 `FontSize`（及 `<icons:IconView FontSize="..."/>`）**必须为正偶整数**（标准阶梯：`10 / 12 / 14 / 16 / 18 / 20 / 24 / 28`），**严禁**使用 `10.5 / 11.5 / 13.5` 等小数字号或 `11 / 13 / 15 / 17 / 19` 等奇数字号（由 `TypographyRuleTests` 单测强制门禁校验）。
   - 交互细节必须严丝合缝：自定义列表项/按钮必须有清晰的 `MouseOver` 与 `Pressed` 反馈；鼠标按下后移出元素再松开不得误判点击或导致外部 Popup 意外关闭；分页跳转后列表 `ScrollViewer` 必须回到顶部；网络异步操作（如云端黑名单 Push/Pull、异步复制大图）期间必须展示进度/Toast 并锁定并发编辑。
3. **Surface Pro 触屏与键鼠体验并重**：
   - 图片查看器（`ImageViewer`）与关系画布（`RelationsGraphView`）等视口控件须支持触屏双指捏合缩放与平移；滚动容器须显式配置适配方向的 `ScrollViewer.PanningMode`（及 `Stylus.IsFlicksEnabled="False"`）。
   - 分栏 `GridSplitter` 与页签关闭等高频小控件须保证充足透明触控热区（≥10~12 DIP 分割热区），核心操作不得仅依赖纯鼠标悬停或中键点击而无触屏可达路径。
4. **保护用户多窗口会话与隐私红线**：
   - 用户日常同时开启多个站点窗口与大量标签页，状态保存在 `%LOCALAPPDATA%\RainbowWolfer\YiffBrowser\Data\AppProfile.json`。
   - 修改 `AppProfileModel` / `ModuleSessionState` 必须严格向后兼容，**绝不能导致用户已打开的标签页丢失**；新增延迟防抖落盘的服务必须接入 `E621SessionFlush.FlushAll()` 确保退出时不丢数据。
   - `SettingsPackageService` 导出设置包时，**严禁包含密码、API Key、代理密码、`SyncedUser` 等敏感隐私字段**。

---

## 5. WPF / HandyControl / Flyleaf 必守避坑清单
1. **严禁在 UI / Loaded / Resize 链路使用同步 `Dispatcher.Invoke`**：
   - 窗口缩放（`HwndTarget.OnResize`）或可视树 `BroadcastLoadedEvent` 期间 WPF 会挂起 Dispatcher，此时调用非 `Send` 优先级的 `Dispatcher.Invoke` 会触发嵌套 `PushFrame` 直接崩溃（`InvalidOperationException: 暂停调度程序处理时，无法执行此操作`）。一律使用 `CheckAccess()` 判断后直接执行，或使用 `_ = Dispatcher.BeginInvoke(...)`。
2. **严禁运行时动态修改 `Window.ResizeMode`**：
   - WPF 默认 `Window` 样式对 `ResizeMode == CanResizeWithGrip` 带有模板触发器，运行时切换 `ResizeMode` 会**替换整个 `Window.Template` 并卸载重建整窗所有控件**（引发明显卡顿、状态重置及视频断流）。`WindowBaseStyle` 已锁定固定 `ControlTemplate`，全屏切换必须走 `WindowBase.SetFullScreen` 的 Win32 `WINDOWPLACEMENT` + `GWL_STYLE` + 单次 `SetWindowPos(..., SWP_FRAMECHANGED)` 原子路径。
3. **Flyleaf `FlyleafHost` 原生子窗口（`Surface` & `Overlay`）规范**：
   - `FlyleafHost` 使用独立的 Win32 子窗口承载 D3D 视频画面（`Surface`）与 WPF 叠加层（`Overlay`）：
     - `VideoDisplayer` 中 `ShowSurface()` 与 `HideSurface()` 必须严格成对对称调用，否则会出现“声音继续播放但视频画面消失”。
     - 键盘与鼠标侧键转发钩子必须对 `Surface` 与 `Overlay` **分别独立追踪挂载**，并监听 `SurfaceCreated` / `OverlayCreated`。
     - 视频当前帧截图直接调用 `Player.TakeSnapshotToBitmapSource()`；通过 MCP 截取含视频画面或已展开 Popup/右键菜单的截图时，必须指定 `mode='screen'`（`render` 模式无法捕获子 HWND 与独立 Popup）。
4. **WPF `<Popup>`（`PopupRoot`）隧道事件断层**：
   - 当键盘焦点位于 `<Popup>` 内部（如搜索框弹窗、Edit Tags 弹窗）时，`PopupRoot` 属于独立 `PresentationSource`，主窗口的隧道事件 `Window.PreviewKeyDown` **不会触发**。全局热键（如 `F11` 全屏）依赖 `E621ShortcutDispatcher` 中跨 `PresentationSource` 的冒泡 `Window_KeyDown` 以及 `WindowBase.OnKeyDown` 兜底，切勿移除。
5. **严禁在 `<Style>` 内的 `<ContextMenu>` 上直接挂载事件特性**：
   - 在 `<Style><Setter Property="ContextMenu">` 内对 `ContextMenu` 或 `MenuItem` 写 `Opened="..."` / `Click="..."` 会导致 XAML 编译或运行时实例化报错；必须改用宿主元素上的 `<EventSetter Event="ContextMenuOpening">` 或 `wpf:CommandProxy` 命令绑定。
6. **严禁硬编码 `IsIndeterminate="True"` 或回退 HandyControl 默认 `ProgressBar` 模板**：
   - HandyControl 原生 `ProgressBar` 模板动画化 `RenderTransformOrigin`（带 `AffectsArrange`，每帧触发整棵 `PersistentTabContentHost` 常驻树重排与 UIA 遍历）且缺少 `RemoveStoryboard` 导致永久时钟泄漏。`FrameworkTheme.xaml` 已全局覆写 `ProgressBarBaseStyle` / `ProgressBarFlat` / `ProgressBar.Custom`（纯 `TranslateTransform` + `IsIndeterminate && IsVisible` `MultiTrigger` 配对 `RemoveStoryboard`），切勿移除。
   - 业务侧 `ProgressBar` / `CircleProgressBar` 必须绑定活跃加载布尔属性（通过 `ProgressBarExtension.Progress` 驱动的控件由 `CustomInitialize.cs` 按 `IsVisible` 自动启停）；未虚拟化的 `PostCardControl` 在 `NotStarted` 态必须保持 `IsInViewport == True` 门控，严禁对视口外卡片开启无限动画。
7. **严禁在后台线程访问 DevExpress `DispatcherService` / `GetService<T>()` 或 `BindableBase.GetProperty`**：
   - DevExpress `ViewModelBase.GetService<T>()`（包括 `DispatcherService`）底层通过 XAML 附加的 `ServiceBase`（`DependencyObject`）读取 `AssociatedObject`，在 `ConfigureAwait(false)` 网络回调线程或后台事件（如 `SiteStatusService.StatusChanged`、`DownloadIndexService.IndexChanged`）中访问会直接触发 `DependencyObject.VerifyAccess()` 抛 `InvalidOperationException: 调用线程无法访问此对象，因为另一个线程拥有该对象`；切回 UI 线程一律使用 `Application.Current?.Dispatcher`（或构造期在 `DispatcherSynchronizationContext` 下捕获的 `Dispatcher`），全局状态事件总线须对每个订阅者独立 `try/catch` 隔离。
8. **图标使用规范（`RW.Icons 2.0.0`）与终端环境注意事项**：
   - 统一使用 `RW.Icons 2.0.0` 原生控件 `<icons:IconView Icon="..."/>`（`xmlns:icons="http://schemas.rainbowwolfer.com/icons"`，由 `FrameworkTheme.xaml` 的 `IconViewBaseStyle` 统一设为默认 `16px` + `PrimaryTextBrush`、`IconSize="Auto"` 自动命中多光学像素网格）、`<bf:HorizontalIconText IconName="..."/>` 或菜单项 `bf:IconExtension.Icon="..."`（内建 `IconView`，`16px`）。**禁止**重新引入 `IconText`、旧 `MarkupExtensions` 或手写 Unicode 字形。
   - Fluent 图标统一使用带后缀的枚举名（默认 `*_Regular`，实心 `*_Filled`，彩色 `*_Color`，极细 `*_Light`）；自有自定义图标（`Block`、`BlueLight`、`CaretSolidUp`、`DateTime`、`DeveloperTools`、`Empty`、`EyeOpen`、`FavoriteList`、`FlashOn`、`Manage`）保持无后缀原名。使用前须在 `RW.Icons` 枚举中核实名称存在，禁止凭猜测填写。
   - 持久化与导入兼容：`FluentGlyphMap.FromGlyph` 负责将旧版 Unicode 字形、v1 无后缀 Fluent 枚举名以及 `PersonFilled` / `HeartFilled` 兼容映射至 `2.0.0` 正式枚举，切勿移除。
   - 本机终端为 **Windows PowerShell 5.1**：禁止使用 `&&` / `||`、禁止假定 `grep / head / tail`、`Get-ChildItem` 递归限深用 `-Depth`（无 `-MaxDepth`）；在命令行校验 Windows 剪贴板图片时必须用 `powershell -STA`。
9. **触屏拖拽防抖与 `TabControlEx` 唯一选中态规范**：
   - 凡挂载 `dd:DragDrop.IsDragSource="True"` 的列表/树/页签，必须显式设置 `dd:DragDrop.MinimumHorizontalDragDistance` 与 `MinimumVerticalDragDistance`（≥10 DIP），并在需要激活落点项的 DropHandler 中显式对齐 `SelectedItem`。
   - `TabControlEx` 必须维持 `SyncContainerSelectionStates()` 全容器唯一 `Selector.IsSelectedProperty` 同步，严禁回退依赖原生 `Selector` 在 `ObservableCollection.Move` + 触屏焦点下的隐式状态同步。
10. **多语言本地化（i18n）与热切换规范**：
   - 所有新增/修改的 UI 文本必须接入 `Locales/en.json` 与 `zh-Hans.json`（键与占位符 100% 对齐，`furry.json` 可按需精调，严禁幽灵键，由 `LocalizationIntegrityTests` 强制门禁）。
   - XAML 使用 `{loc:Tr Key={x:Static str:LocKeys...}}`、`{loc:TrFmt ...}`（`Arg0..Arg3` 必须为 `BindingBase`，禁止传字面量）、`{loc:EnumItems ...}`、`{loc:EnumText ...}`；C# 监听热切换统一用 `WeakEventManager<ILocalizationService, LanguageChangedEventArgs>`。
   - **严禁**修改 `CultureInfo.DefaultThreadCurrentCulture`（仅允许切换 `DefaultThreadCurrentUICulture`）；使用 `Cascadia Mono, Consolas` 展示可能含中文的文案时必须追加 `, Microsoft YaHei UI, Segoe UI` 回退字体栈，防止退化为宋体。

---

## 6. 构建、测试与真机闭环流程
每次完成功能或修复 Bug 后，按以下标准闭环交付（详见 `.agents/skills/verify-yiffbrowser/SKILL.md`）：
1. **靶机优先、保护主力机会话**：
   - 当局域网靶机 `WolferSurface` 在线（`Test-Path Z:\Apps` 为 `True`）时，**切勿关闭主力机日常运行中的正式版 `YiffBrowser`**；只在编译目录被本机旧 Debug 实例锁定时才处理该 Debug 进程。
   - 若靶机离线回退本机测试，编译前须先备份 `AppProfile.json` 再停止旧进程。
2. **构建与单测门禁**（注意 `YiffBrowser.csproj` 输出目录为仓库根目录 `bin\Debug\net10.0-windows10.0.19041.0\`）：
   - `dotnet build Source\YiffBrowser\YiffBrowser.csproj -c Debug --nologo`（**0 警告、0 错误**）
   - `dotnet test YiffBrowser.slnx -c Debug --blame-hang-timeout 10s --nologo --verbosity minimal`（**100% 通过**；新增 WPF 测试窗口/弹窗必须经 `WpfTestApplicationHost.CloakWindow` / `CloakPopup` 包装并禁调 `Window.Activate()`，确保零闪窗、零抢前台焦点）
3. **双 WPF MCP 真机实测**：
   - **首选路径（Surface 靶机在线）**：先停靶机旧 `YiffBrowser` 实例，用 `robocopy` 将 `bin\Debug\net10.0-windows10.0.19041.0` 增量同步至 `Z:\Apps\YiffBrowser`，通过 `surface-wpfbuddy` 启动并由 `surface-visual-tree` 附加进程完成交互、触屏手势实测（`wpf_touch_gesture`）、`0` 绑定错误校验与截图目视检查（`mode='screen'` 前先 `wpf_focus_window`），全程零抢占主力机键鼠焦点。
   - **回退路径（Surface 靶机离线）**：先备份主力机 `AppProfile.json`，用本机 `wpfbuddy-mcp` 与 `wpf-visual-tree` 实测，验证完毕后清理脏数据/恢复会话并保持最新版运行交还用户。
4. **本地自动提交（严禁自动 Push）**：
   - 每次独立功能或修复在完成 **0 警告构建、100% 单元测试与真机实测验收** 后，AI 应直接在本地执行 `git commit` 收口变更（提交前核对 `git status` 与 `git diff`，严禁混入临时文件或敏感信息；Commit Message 保持简洁地道的英文，首行祈使句概括核心变更，复杂改动可空一行补充简短英文说明）。
   - **严禁自动执行 `git push`**（仅在用户明确要求推送时才可执行）。
