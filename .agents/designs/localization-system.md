# Yiff Browser 多语言系统（Localization）架构设计方案

> 本文档沉淀自 `/grill-me` 需求对齐结论，用于指导 Yiff Browser 多语言系统分阶段落地。文档置于 `.agents/designs/` 下，不混入对外官网目录 `docs/`。

---

## 1. 背景与已拍板设计决策（Decision Log）

当前工程已存在部分本地化基础（`Source/YiffBrowser.Strings` 占位 `.resx`、`EnumDisplayService`、`App.GetCultureInfo()` 钩子），但全仓约 **57 个 XAML**、**297 个非测试 C# 文件**与 **18 个枚举文件**仍以硬编码英文为主。经对齐，确认以下 8 项核心设计决策：

| # | 决策维度 | 最终拍板方案 | 关键理由 |
| :- | :--- | :--- | :--- |
| 1 | 切换体验 | **运行时零重启热切换** | 切换语言后，所有已打开的多站点窗口（`E621MainWindow`）、常驻标签页（`PersistentTabContentHost`）、模态/非模态对话框、系统托盘菜单（`SystemTrayContextMenu`）、快捷键提示（`ShortcutUI` / `ShortcutCheatSheetOverlay`）与枚举下拉框即时刷新，不打断下载任务或大量已开页签。 |
| 2 | 设置页交互 | **实时热预览 + Cancel 回滚** | 在 `AppSettingsDialog` 下拉框选中新语言时全软件立刻实时切换预览（试玩 Furry 语或检查伪本地化排版直观高效）；点 `Confirm` 正式落盘到 `AppSettings.json` 并纳入 `SettingsPackageService` 导入导出，点 `Cancel` / `Esc` / 关闭窗口无感回滚至原语言。 |
| 3 | 默认策略与首批语言 | **跟随系统（`auto`），基准 `en`，首批 `en` + `zh-Hans`** | 默认持久化标识 `"auto"`（`FollowSystem`）。基准语言（Source of Truth）为 `en`。系统为 `zh-*`（含 `zh-CN`、`zh-SG`、`zh-TW`、`zh-HK`、`zh-Hant`）统一匹配到 `zh-Hans`，其余系统语言回退 `en`。任意语言包缺词时逐级回退 `en`，永不显示空白或抛异常。 |
| 4 | 资源格式与强类型 | **JSON 语言包 + Roslyn Source Generator** | 放弃 `.resx` 卫星程序集（规避冗长 XML Git 冲突，以及 `PublishSingleFile=true` 单文件发布时在 exe 同级散落 `zh-Hans/` 等子目录）。复用 `Source/YiffBrowser.Strings` 嵌入 JSON，配套增量源生成器从 `en.json` 编译期生成强类型 `LocKeys` 常量，兼顾社区翻译友好与编译期拼写校验。 |
| 5 | 加载机制 | **内嵌 + 外置双支持** | 内置 JSON 以 `EmbeddedResource` 嵌入程序集，单文件 EXE 零外部依赖。启动及刷新列表时自动扫描 `AppFolderConfig.DataFolder/Languages/*.json`（自动兼容标准 `%LocalAppData%\RainbowWolfer\YiffBrowser\Data\Languages` 与便携模式 `UserData\Data\Languages`）：同 `code` 作为局部覆盖补丁合并，新 `code` 读取 `$meta` 自动注册进下拉框，免编译即放即用。 |
| 6 | 彩蛋语言 | **Furry 融合彩蛋语言（`furry`），下拉框直接可见** | 显示名 `Paw & Fur (OwO / Woof~)`。采用「`furry.json` 手工精调高频梗词库 + `FurryTextTransformer` 确定性叫声/OwO 融合转译算法兜底」双层架构，把动物叫声前缀/尾音与可读兽圈黑话融为一套，既有梗又能日常看懂使用，且新增 UI 自动 100% 覆盖、零维护负担。 |
| 7 | 布局压测 | **伪本地化语言（`qps-ploc`），下拉框底部直接可见** | 显示名 `Pseudo-Locale [Developer / Stress Test]`。基于 `en` 实时生成拉丁重音变体 + 约 35% 长度膨胀 + 首尾边界标记（如 `[!! Ŝëŧŧîñĝš ～～ !!]`），用于一站式揪出漏网硬编码英文与固定宽度截断/挤压问题。 |
| 8 | 术语尺度与检索 | **Booru 专有词中英对照 + 按键帽保英文 + 双语检索** | 通用桌面 UI 自然中文化；Booru 圈核心术语保留中英对照或英文（如 `图集 (Pools)`、`合集 (Sets)`、`分级：安全 (Safe) / 存疑 (Questionable) / 露骨 (Explicit)`、紧凑角标保持 `Safe / Questionable / Explicit` 或 `S / Q / E`、`DText`）。查询语法、文件名宏、品牌/站点名、物理按键帽、NLog 日志不翻译。快捷键搜索等本地过滤框同时匹配当前语言与 `en` 基准英文。 |

---

## 2. 总体架构与工程职责划分

### 2.1 分层与数据流

```mermaid
flowchart TD
    subgraph Assets["语言包资产"]
        BuiltIn["内置 JSON (EmbeddedResource): en / zh-Hans / furry"]
        External["外置 JSON (Data/Languages/*.json): 覆盖补丁或社区语言"]
    end

    subgraph Gen["编译期"]
        SG["YiffBrowser.Strings.Generator (IIncrementalGenerator)"]
        Keys["LocKeys.g.cs (顶层扁平静态常量)"]
        BuiltIn -->|"en.json 作为 AdditionalFiles"| SG --> Keys
    end

    subgraph Runtime["运行时底座 (YiffBrowser.BaseFramework.Localization)"]
        Svc["LocalizationService (回退链 / 外置合并 / HandyControl 同步)"]
        Furry["FurryTextTransformer (手工词库 + 确定性融合算法)"]
        Pseudo["PseudoLocalizer (重音 + 35% 膨胀 + 边界标记)"]
        Fmt["LocFormatter (命名/位置参数 + 轻量复数)"]
        Src["TranslationSource (单例 INotifyPropertyChanged)"]
        Ext["XAML 扩展: Tr / TrFmt / EnumItems / EnumText"]
    end

    BuiltIn --> Svc
    External --> Svc
    Svc --> Furry
    Svc --> Pseudo
    Svc --> Fmt
    Svc --> Src
    Src --> Ext

    subgraph Consumers["业务消费层"]
        Views["多站点窗口 / 常驻页签 / Popup / 弹窗"]
        Tray["SystemTrayContextMenu"]
        EnumSvc["EnumDisplayService & LocalizedEnumItem"]
        SC["ShortcutRegistry & ShortcutUI & 双语搜索"]
        HC["HandyControl (ConfigHelper.SetLang)"]
    end

    Ext --> Views
    Ext --> Tray
    Svc --> EnumSvc
    Svc --> SC
    Svc --> HC
```

### 2.2 工程与目录规划

| 工程 / 目录 | 职责说明 |
| :--- | :--- |
| `Source/YiffBrowser.Strings/Locales/` | 存放内置 JSON：`en.json`（唯一基准）、`zh-Hans.json`、`furry.json`（均为 `EmbeddedResource`，`en.json` 同时标为 `AdditionalFiles` 供源生成器读取）。完成后移除旧 `AppStrings.*.resx`、`AppStrings.Designer.cs` 及根目录 `ResXManager.config.xml`。 |
| `Source/YiffBrowser.Strings.Generator/` | 新增轻量 Roslyn 增量源生成器（`netstandard2.0`，零运行时依赖），仅作为 `Analyzer` 引用进 `YiffBrowser.Strings.csproj`。编译期展平 `en.json` 并生成 `LocKeys.g.cs`。 |
| `Source/YiffBrowser.BaseFramework/Localization/` | 新增核心本地化模块：<br>• `AppLanguageCodes.cs`（`auto`、`en`、`zh-Hans`、`furry`、`qps-ploc` 常量）<br>• `LanguageDescriptor.cs`（语言下拉元数据模型）<br>• `ILocalizationService.cs` & `LocalizationService.cs`<br>• `TranslationSource.cs`（单例绑定源，暴露 `this[string key]` 与 `int Version`）<br>• `LocFormatter.cs`（占位符替换与轻量复数解析）<br>• `ProtectedTokenScanner.cs`（Furry 与伪本地化共用的 Token 保护分词器）<br>• `FurryTextTransformer.cs` & `PseudoLocalizer.cs`<br>• `TrExtension.cs`、`TrFmtExtension.cs`、`EnumItemsExtension.cs`、`EnumTextExtension.cs` |
| `Source/YiffBrowser.BaseFramework/Services/EnumDisplayService.cs` | 改造为 `LocalizedEnumDisplayManager : EnumDisplayManagerBase`，统一按 `Enum.<Type>.<Member>` 读取 `ILocalizationService`。 |
| `Source/Tests/YiffBrowser.E621.Tests/LocalizationIntegrityTests.cs` | 新增 6 项自动化单测守卫，确保后续迭代不缺词、不破坏占位符、枚举与快捷键全覆盖。 |

> **WPF `{x:Static}` 关键设计取舍**：WPF 原生 XAML 访问嵌套静态类时必须写成 `{x:Static str:LocKeys+Settings.Title}`，不仅可读性差还容易触发设计器报错。因此 `YiffBrowser.Strings.Generator` 统一生成**顶层扁平静态常量**（`.` 替换为 `_`）：
>
> ```csharp
> // 由 en.json 自动生成（LocKeys.g.cs）
> namespace YiffBrowser.Strings;
>
> public static class LocKeys {
> 	public const string Common_Confirm = "Common.Confirm";
> 	public const string Settings_General_Title = "Settings.General.Title";
> 	public const string Settings_General_Language_Title = "Settings.General.Language.Title";
> }
> ```
>
> 业务 XAML 既可使用编译期强类型写法 `{loc:Tr Key={x:Static str:LocKeys.Settings_General_Title}}`，也可使用简洁字面量写法 `{loc:Tr Settings.General.Title}`（配合单元测试兜底校验字面量有效性）。

---

## 3. JSON 语言包规范、Key 命名体系与复数/参数格式化

### 3.1 JSON 文件格式示例

顶层包含保留节点 `"$meta"`（不参与词条展平）；其余节点支持按模块层级嵌套，加载器在内存中以 `.` 拼接展平为 `Dictionary<string, string>(StringComparer.Ordinal)` 实现 `O(1)` 查找。

**`en.json`（基准语言）**
```json
{
  "$meta": {
    "code": "en",
    "nativeName": "English",
    "englishName": "English",
    "author": "RainbowWolfer",
    "isRightToLeft": false
  },
  "Common": {
    "OK": "OK",
    "Confirm": "Confirm",
    "Cancel": "Cancel",
    "Close": "Close",
    "Retry": "Retry"
  },
  "Settings": {
    "General": {
      "Title": "General",
      "Language": {
        "Title": "Language",
        "Hint": "Preview changes live. Cancel reverts to your previous language.",
        "FollowSystem": "Follow system ({0})",
        "OpenFolder": "Open Languages Folder"
      }
    },
    "Shortcuts": {
      "ConflictBanner": "{count, plural, one {# shortcut action has conflicting bindings within overlapping scopes.} other {# shortcut actions have conflicting bindings within overlapping scopes.}}"
    }
  },
  "Enum": {
    "AppThemeMode": {
      "FollowSystem": "Follow system",
      "Dark": "Dark",
      "Light": "Light"
    }
  }
}
```

**`zh-Hans.json`（简体中文，与 `en.json` 100% 键对齐）**
```json
{
  "$meta": {
    "code": "zh-Hans",
    "nativeName": "简体中文",
    "englishName": "Chinese (Simplified)",
    "author": "RainbowWolfer",
    "isRightToLeft": false
  },
  "Common": {
    "OK": "确定",
    "Confirm": "确认",
    "Cancel": "取消",
    "Close": "关闭",
    "Retry": "重试"
  },
  "Settings": {
    "General": {
      "Title": "常规",
      "Language": {
        "Title": "界面语言",
        "Hint": "切换时即时预览效果，点击取消可恢复原语言。",
        "FollowSystem": "跟随系统 ({0})",
        "OpenFolder": "打开语言包目录"
      }
    },
    "Shortcuts": {
      "ConflictBanner": "{count} 个快捷键动作在重叠作用域内存在键位冲突。"
    }
  },
  "Enum": {
    "AppThemeMode": {
      "FollowSystem": "跟随系统",
      "Dark": "深色",
      "Light": "浅色"
    }
  }
}
```

**`furry.json`（手工精调覆盖子集，其余由算法自动兜底）**
```json
{
  "$meta": {
    "code": "furry",
    "nativeName": "Paw & Fur (OwO / Woof~)",
    "englishName": "Furry (Easter Egg)",
    "author": "RainbowWolfer",
    "isRightToLeft": false
  },
  "Common": {
    "OK": "Yip! (OK)",
    "Confirm": "Awoo! (Confirm)",
    "Cancel": "*ears droop* Cancel"
  },
  "Settings": {
    "General": {
      "Title": "Den Basics",
      "Language": {
        "Title": "Speak / Bark",
        "FollowSystem": "Follow Pack ({0})"
      }
    }
  }
}
```

**外置社区语言包（`Data/Languages/ja.json`）**
- 只需与 `en.json` 相同的 `$meta` 与任意子集嵌套键即可生效。
- 若 `code` 与内置语言相同（例如用户在 `Data/Languages/zh-Hans.json` 放入 5 条自定义覆盖词条），加载器会以内置 `zh-Hans.json` 为底座叠加覆盖，**无需复制整份文件**。
- 若外置 JSON 解析失败或缺失 `$meta.code`，记录 Warning 日志并安全跳过，绝不阻断应用启动。

### 3.2 Key 分域命名规范

| 前缀域 | 归属范围与说明 | 示例 |
| :--- | :--- | :--- |
| `Common.*` | 通用按钮、动词、状态词 | `Common.Confirm`、`Common.Cancel`、`Common.Loading`、`Common.All` |
| `Dialog.*` | 通用弹窗标题、退出确认、文件过滤器 | `Dialog.Exit.Message`、`Dialog.FileFilter.Json` |
| `Tray.*` | 系统托盘右键菜单 | `Tray.ShowWindow`、`Tray.DisableTrayIcon`、`Tray.Exit` |
| `Settings.*` | 设置页各分页（`General`、`Shortcuts`、`Browsing`、`Video`、`Download`、`Storage`、`Network`、`About`、`Playground`、`Package`） | `Settings.Download.FileNaming.Preview` |
| `Enum.<EnumType>.<Member>` | 全部 UI 展示枚举（18 个枚举文件） | `Enum.SortBy.Score`、`Enum.DownloadItemState.Downloading` |
| `Shortcut.Scope.<Scope>` | 快捷键作用域名称 | `Shortcut.Scope.PostsGrid` |
| `Shortcut.Action.<ActionId>.Title` / `.Desc` | 直接与 `ShortcutActions` 常量 ID 对齐 | `Shortcut.Action.Global.BossKey.Title` |
| `Download.*` / `Cache.*` / `SiteStatus.*` | 通用下载队列、缓存管理与维护提示 | `SiteStatus.MaintenanceCountdown` |
| `E621.*` | 业务模块分域（`Window`、`Rail`、`StatusBar`、`Tabs`、`Overview`、`Search`、`Posts`、`Detail`、`Image`、`Video`、`Relations`、`Tags`、`Pools`、`Bookmarks`、`Collections`、`History`、`ClosedTabs`、`Account`、`Stats`、`Holiday`） | `E621.Posts.EmptyHint`、`E621.Detail.Tabs.Relations` |

### 3.3 参数占位符与轻量单复数机制

`LocFormatter` 手写约 60~100 行零额外依赖扫描解析器，同时兼容以下写法：

1. **命名参数（C# 推荐，便于不同语序调整）**：`Loc.Format(key, ("count", n), ("site", name))`
2. **位置参数（兼容 XAML `MultiBinding`）**：`Loc.Format(key, arg0, arg1)`
3. **内联轻量复数表达式**：`{arg, plural, one {# item} other {# items}}`（其中 `#` 会替换为当前数值，按当前语言格式化）：
   - 英文可精确写出 `1 post` / `5 posts`、`1 more click...` / `2 more clicks...`。
   - 中文直接写 `已选择 {count} 个帖子` 或 `{0} 个帖子`，完全兼容无需多余分支。
   - 若未来社区贡献俄语等复杂复数语言，只需在 `LocFormatter` 内补充对应语言的复数规则函数（`zero / one / few / many / other`）即可平滑扩展，无需更换 JSON 格式或引入庞大 ICU 依赖。
4. **异常容错**：若外置语言包占位符拼写错误，捕获异常并回退到 `en` 基准词条格式化，同时在 Debug 下输出 Warning 日志。

---

## 4. Furry 融合彩蛋语言（`furry`）与伪本地化（`qps-ploc`）算法设计

两者共用同一套 **`ProtectedTokenScanner` 分词管线**，确保任何算法转译都绝不会破坏格式化占位符、技术语法或宏定义。

### 4.1 不可变保护 Token（Protected Spans）

扫描器按顺序提取并锁定以下片段，原样透传不参与词根替换、OwO 化或重音映射：

- **格式化占位符**：`{0}`、`{count}`、`{value:N0}`；对于 `{count, plural, one {...} other {...}}`，锁定复数语法外壳与 `#`，仅递归转译分支内部的自然语言文字。
- **文件名尖括号宏**：`<id>`、`<artist>`、`<md5>`、`<rating>` 等。
- **环境变量、路径与 URL**：`%LocalAppData%\...`、`https://...`、`AppSettings.json`。
- **白名单专有词与单位**：`Yiff Browser`、`E621`、`E926`、`Floofgens`、`Blep.art`、`DText`、`HTTP`、`JSON`、`ZIP`、`GIF`、`FFmpeg`、`RAM`、`MB`、`GB`、`FPS`、`Ctrl`、`Shift`、`Alt` 等。

### 4.2 Furry 融合语言（`furry`）双层策略

#### 第一层：`furry.json` 手工灵魂词库（约 150~200 个核心高频词条）
优先命中 `furry.json`，保持核心入口既有兽圈气质又清晰易懂：

| Key / 语义 | `en` 原文 | `furry.json` 精调文案 |
| :--- | :--- | :--- |
| `Common.Confirm` | `Confirm` | `Awoo! (Confirm)` |
| `Common.Cancel` | `Cancel` | `*ears droop* Cancel` |
| `Common.OK` | `OK` | `Yip! (OK)` |
| `Common.Save` | `Save` | `Stow Safely *pat*` |
| `Settings.General.Title` | `General` | `Den Basics` |
| `Settings.Title` | `Settings` | `Pawferences` |
| `Shortcut.Action.Global.BossKey.Title` | `Quick Blur / Boss Key` | `*Hides Under Tail!*` |
| `E621.Posts.Download` | `Download` | `Fetch! *tail wag*` |
| `E621.Bookmarks.Title` | `Bookmarks` | `Secret Stash` |
| `E621.History.Title` | `Search History` | `Old Scent Trail` |

#### 第二层：`FurryTextTransformer` 确定性算法兜底
对未在 `furry.json` 覆盖的词条（包括未来新增功能），基于 `en` 文本与 **`FNV-1a(key)` 固定种子**执行转换（保证同一 Key 每次渲染结果 100% 稳定，不随机闪烁）：

1. **可读兽圈词根替换表**（保留大小写形态）：
   - `folder / directory -> den`、`file -> shiny`、`post / posts -> artie / arties`
   - `tag / tags -> scent / scents`、`user / account -> floof / pack ID`
   - `search -> sniff`、`error / failed -> ouchie`、`cache -> hoard`
   - `loading -> sniffing...`、`favorite / favorites -> shiny fav / shiny favs`
2. **温和 OwO 语音萌化**（仅作用于未被保护且长度 ≥ 5 的普通英文词，控制强度确保仍能一眼认出原词）：
   - `r / l -> w`（限制每词最多替换 1~2 处，避开专有名词）
   - `n([aeiou]) -> ny$1`、`th` 在词尾轻度保留或适度软化
3. **按词数分级的动物叫声注入**（防止撑爆紧凑 UI）：
   - **短标签（≤ 2 词，按钮/表头/页签）**：仅做词根替换与轻微萌化，最多追加极短 `~` 或无尾音。
   - **中短标题/提示（3~5 词）**：按种子约 40% 概率追加 ` OwO`、` *purr*` 或 `~`。
   - **完整描述/空状态/弹窗正文（≥ 6 词）**：按种子组合叫声前缀（`Woof! `、`Meow~ `、`Awoo~ `、`Yip! `、`Chirp~ `）与动作尾音（` *tail wag*`、` *ear twitch*`、` *boop*`、` *purr*`）。

### 4.3 伪本地化（`qps-ploc`）生成策略

对 `en` 基准词条执行实时算法变换：

1. **拉丁重音替换**：将非保护区的 ASCII 字母映射为易读重音变体（如 `A→Ä`、`a→ä`、`E→Ë`、`e→ë`、`I→Ï`、`i→ï`、`O→Ö`、`o→ö`、`U→Ü`、`u→ü`、`S→Š`、`s→š`、`C→Ç`、`c→ç`、`N→Ñ`、`n→ñ` 等）。
2. **长度膨胀（+35%）**：按可见自然语言净长度追加约 `35%` 的扩展符（`～`，每 6 字符插入一个空格便于 `TextWrapping` 正常折行测试）。
3. **边界包裹**：首尾统一加 `[!! ` 与 ` !!]`，例如 `Settings` → `[!! Šëŧŧîñĝš ～～ !!]`。
4. **巡检价值**：
   - 视觉上出现任何**没有 `[!! ... !!]` 包裹的纯英文文本**，即说明该处仍是硬编码漏网之鱼。
   - 出现省略号截断、文字溢出边框或按钮重叠，即说明该容器宽度/换行需要改为自适应布局。

---

## 5. WPF 热切换实现细则与本仓避坑方案

### 5.1 静态文案绑定 `{loc:Tr ...}`

- `TrExtension` 继承 `MarkupExtension`，返回一个标准 `Binding`：
  ```csharp
  return new Binding($"[{Key}]") {
  	Source = TranslationSource.Instance,
  	Mode = BindingMode.OneWay,
  	FallbackValue = Fallback ?? Key,
  };
  ```
- **跨 `PopupRoot` 与系统托盘天然有效**：`SystemTrayContextMenu`、`ContextMenu` 及各类 `<Popup>` 拥有独立 `PresentationSource`，不在主窗口可视树上。但 `{loc:Tr}` 的 `Source` 直接指向全局单例 `TranslationSource.Instance`（不依赖 `DataContext` 或 `RelativeSource` 向上查找），因此语言切换发出一次 `PropertyChanged("Item[]")` 后，**所有窗口、常驻页签、Popup 与托盘菜单会 100% 同步刷新**。
- 可同时支持 `Key` 位置参数（`{loc:Tr Settings.General.Title}`）和强类型写法（`{loc:Tr Key={x:Static str:LocKeys.Settings_General_Title}}`）。

### 5.2 带动态参数的 XAML 文本 `{loc:TrFmt ...}`

- `TrFmtExtension` 构建 `MultiBinding`：
  - `Bindings[0]` 固定绑定 `TranslationSource.Instance.Version`（整数版本号，每次切语言自增）；
  - `Bindings[1..N]` 依次绑定业务属性 `Arg0`、`Arg1`、`Arg2`、`Arg3`。
- 其 `IMultiValueConverter` 忽略 `values[0]`，将 `values[1..]` 传给 `LocalizationService.Instance.Format(Key, args)`，保证语言切换和业务数值变更任一发生时均实时重算文本。

### 5.3 枚举显示与 `ComboBox` 热切换改造

当前仓库在 `AppSettingsDialog.xaml`、`SearchPanel.xaml`、`DownloadDialog.xaml`、`PostsView.xaml` 中共有 14 处静态 `wpf:EnumBindingMarkup` / `EnumDisplayConverter` 调用，XAML 初始化时一次性把枚举转为字符串，**不会**随语言热切换更新。改造方案如下：

1. **改造 `EnumDisplayService`**：
   - 不再继承读取 `.resx` 的 `EnumDisplayManagerWPF`，改为自定义 `LocalizedEnumDisplayManager : EnumDisplayManagerBase`。
   - 统一按 `Enum.<EnumTypeName>.<MemberName>` 查询 `ILocalizationService`（未命中时回退枚举 `[Description]` 或 `ToString()`）。
   - 保留现有 `enumValue.GetEnumDisplay()` 扩展方法与 `EnumDisplayConverter` 接口兼容。
2. **新增 `{loc:EnumItems EnumType=..., AllowNull=..., NullKey=...}`**：
   - 返回 `IReadOnlyList<LocalizedEnumItem>`。
   - `LocalizedEnumItem` 实现 `INotifyPropertyChanged`，暴露 `object? Value` 与动态属性 `string Display`（并重写 `ToString()` 返回 `Display`），在 `LocalizationService` 切换语言时原地触发 `OnPropertyChanged(nameof(Display))`（走弱事件订阅或由 `LocalizationService` 维护弱引用刷新）。
   - 这样 `<hc:ComboBox>` **不需要清空重建 `ItemsSource`、`SelectedValue` 不会闪烁或置空**，下拉列表文字与当前选中项文字直接就地刷新，且继续无缝兼容 `wpf:EnumBindingExtension.SelectedEnum`！
3. **新增 `{loc:EnumText Value={Binding State}}`**：
   - 用于 `DownloadDialog.xaml`、`PostsView.xaml` 等只读单值枚举展示，底层走 `MultiBinding` 联动 `TranslationSource.Version`，替代原本不会随语言刷新的静态 `EnumDisplayConverter`。

### 5.4 快捷键系统无缝本地化与双语搜索

- **`ShortcutActionDefinition`**：保留原有英文 `Title`、`Description` 属性作为编译期默认基准与英文检索源，新增扩展/计算属性 `GetLocalizedTitle()` / `GetLocalizedDescription()`（按 `Shortcut.Action.<Id>.Title` / `.Desc` 查询）。
- **`ShortcutScope`**：按 `Shortcut.Scope.<ScopeName>` 查询本地化显示名。
- **`ShortcutUI`（零调用方结构改造）**：
  - `ShortcutUI.ToolTipPrefix` 本身是 `DependencyProperty`。当 XAML 写成 `sc:ShortcutUI.ToolTipPrefix="{loc:Tr ...}"` 时，语言切换更新绑定值会自动触发 `OnToolTipPropertyChanged` → `RefreshToolTip`，实时拼出 `本地化提示 (Ctrl+Shift+W)`。
  - 物理按键帽（如 `Space`、`Ctrl`、`Mouse4`）保持紧凑英文原样。
  - `ShortcutUI` 同时以弱引用方式响应 `LanguageChanged` 兜底刷新。
- **双语检索**：升级 `AppSettingsDialogViewModel.RefreshFilteredShortcuts()`，搜索关键词同时匹配当前激活语言的 `Title / Description / ScopeName` **以及** 原始英文 `Definition.Title / Definition.Description`，保证中文、Furry 语或伪本地化模式下搜 `boss`、`download` 或 `下载` 均可命中。

### 5.5 对话框按钮、HandyControl、托盘与文件过滤器

- **`DialogViewModelOk` / `DialogViewModelOkCancel`**：`ConfirmDialogCommand`（`OK` / `Confirm`）与 `CancelDialogCommand`（`Cancel`）初始化时读取 `Common.OK` / `Common.Confirm` / `Common.Cancel`，并通过弱事件订阅 `LanguageChanged` 动态更新 `Content`，**避免关闭的弹窗被单例事件永久持有导致内存泄漏**。
- **HandyControl 同步**：切换语言时同步调用 `HandyControl.Tools.ConfigHelper.Instance.SetLang(hcLang)`：
  - `zh-Hans` → `"zh-cn"`；
  - `en`、`furry`、`qps-ploc` → `"en"`。
  - 同步刷新 HandyControl 内置 `MessageBox` 按钮（如 `确定/取消`、`是/否`）、`Pagination` 与控件自带右键菜单。
- **`StaticStrings.cs`**：将 `FileFilter_JsonFile`、`FileFilter_ZipFile`、`FileFilter_ImageFile`、`FileFilter_AllFile` 从 `static readonly string` 改为动态只读属性（`=> ...`），每次打开系统文件对话框时按当前语言实时构建过滤器文本。
- **`App.AskExit()`**：将硬编码退出确认文本迁移至 `Dialog.Exit.Message` / `Dialog.Exit.Title`。

### 5.6 `CultureInfo`、中文字体排印与本仓红线防护

1. **严禁污染数值/协议格式化文化**：
   - 切换语言时**仅更新 `CultureInfo.DefaultThreadCurrentUICulture`**（供 UI 资源与 HandyControl 使用）。
   - **绝不**将 `DefaultThreadCurrentCulture` 切为带逗号小数点等区域；所有 HTTP Query、JSON 序列化、坐标/尺寸解析与 NLog 日志继续保持 `CultureInfo.InvariantCulture`。
2. **消除 WPF 中文回退宋体（SimSun）陷阱**：
   - 语言切换及 `WindowBase` 创建时，同步设置窗口 `Language = XmlLanguage.GetLanguage(isChinese ? "zh-CN" : "en-US")`。
   - 排查全仓显式指定 `FontFamily="Cascadia Mono, Consolas"` 但实际承载自然语言文字的控件（如 `Theme.xaml` 中的 `Comment.JoinedSummaryText` 等），补充 `, Microsoft YaHei UI, Segoe UI` 回退字体栈，防止中文退化为模糊宋体。
3. **偶数字号阶梯与弹性布局**：
   - 所有新增/修改的 `FontSize`（含 `<icons:IconView/>`）严格遵循正偶整数阶梯（`10 / 12 / 14 / 16 / 18 / 20 / 24 / 28`），受 `TypographyRuleTests` 守卫。
   - 重点松绑固定宽度高风险控件（以 `qps-ploc` 伪本地化巡检结果为准）：如 `AppSettingsDialog.xaml` 左侧导航列 `Width="168"` → `Width="Auto" MinWidth="168" MaxWidth="220"`、设置项右侧 `ComboBox Width="180"` → `MinWidth="180"`、紧凑按钮优先使用 `MinWidth` + `Padding`。
4. **线程安全与弱事件红线**：
   - 语言切换入口统一检查 `Application.Current.Dispatcher.CheckAccess()`，非 UI 线程一律使用 `_ = Dispatcher.BeginInvoke(...)`，**严禁**在 `Loaded` / `Resize` 链路调用同步 `Dispatcher.Invoke`。
   - 遵循本仓 `AGENTS.md`：K&R 同行左花括号、Tab 缩进 + CRLF、显式类型（禁用 `var`）、0 警告 0 错误。

---

## 6. 设置模型、设置页交互与配置包导入导出

### 6.1 模型与配置包

- **`AppSettingsModel`** 新增属性（缺省兼容旧 `AppSettings.json`）：
  ```csharp
  public string Language { get; set; } = AppLanguageCodes.Auto;
  ```
- **`SettingsPackageService.CopyGeneralSettings`**：同步复制并归一化 `Language`（为空或未知且非外置已注册代码时回落为 `AppLanguageCodes.Auto`）。

### 6.2 `AppSettingsDialog` 语言设置行设计

位置：`General` 分页 → `APPEARANCE` 分组内（与 `Theme` 紧邻）。下拉项顺序如下：

1. `Follow system (<Resolved NativeName>)`（`auto`，动态显示解析目标，如 `跟随系统 (简体中文)`）
2. `English`（`en`）
3. `简体中文 (Chinese Simplified)`（`zh-Hans`）
4. *(动态插入 `Data/Languages/*.json` 扫描到的其他外置语言包，按 `nativeName` 排序)*
5. `Paw & Fur (OwO / Woof~)`（`furry`）
6. `Pseudo-Locale [Developer / Stress Test]`（`qps-ploc`）

右侧/下方附带轻量的「打开语言包目录（Open Languages Folder）」辅助按钮，点击后确保 `AppFolderConfig.DataFolder/Languages` 目录存在并打开资源管理器，方便社区译者调试。

### 6.3 实时热预览 + Cancel 回滚状态机

```mermaid
stateDiagram-v2
    [*] --> DialogOpened: "记录 initialLanguage = appSettingsService.Model.Language"
    DialogOpened --> Previewing: "用户在下拉框切换 SelectedLanguage"
    Previewing --> Previewing: "再次切换 -> ApplyLanguage(selected, persist: false)"
    Previewing --> Confirmed: "点击 Confirm -> OnConfirmed()"
    Previewing --> Reverted: "点击 Cancel / Esc / 关闭窗口 -> OnWindowClosed()"
    Confirmed --> [*]: "写入 AppSettings.json 并发布 AppSettingsChangedEvent"
    Reverted --> [*]: "ApplyLanguage(initialLanguage, persist: false) 无感恢复"
```

- 在 `AppSettingsDialogViewModel` 中维护 `private string initialLanguage` 与 `private bool isLanguageCommitted`。
- `SelectedLanguage` setter 触发 `localizationService.ApplyLanguage(value, persist: false)` 即时热预览。
- `OnConfirmed()` 置位 `isLanguageCommitted = true` 并随 `Model` 一并落盘。
- `OnWindowClosed()` 若 `!isLanguageCommitted` 且当前语言 ≠ `initialLanguage`，调用 `localizationService.ApplyLanguage(initialLanguage, persist: false)` 自动回滚。

---

## 7. 自动化单测守卫（`LocalizationIntegrityTests`）

在 `Source/Tests/YiffBrowser.E621.Tests` 中建立 6 项硬性门禁测试，防止后续功能开发遗漏翻译或引入运行时异常：

1. **JSON 语法与展平唯一性**：解析所有内置 `Locales/*.json`，断言 `$meta.code` 合法、展平后无重复 Key、无空白/纯空格无效值。
2. **正式语言包键集合对齐**：`zh-Hans.json` 的 Key 集合与 `en.json` **100% 相等**（既不缺翻也不留幽灵 Key）；`furry.json` 允许作为子集，但不得包含 `en.json` 中不存在的幽灵 Key。
3. **占位符与宏一致性**：校验所有语言包（含 `furry.json`）每个词条内的 `{placeholder}` 集合（含复数参数名）与 `<macro>` 集合同 `en.json` 完全一致，杜绝丢参或格式异常。
4. **UI 枚举全覆盖**：反射扫描 `YiffBrowser.BaseFramework.Enums` 与 `YiffBrowser.E621.Enums` 下全部 UI 展示枚举成员，断言 `en.json` 与 `zh-Hans.json` 均已定义 `Enum.<EnumName>.<MemberName>`。
5. **快捷键注册表全覆盖**：遍历 `ShortcutRegistry.All` 与 `ShortcutScope` 全枚举值，断言对应 `.Title`、`.Desc` 及 Scope 词条在 `en.json` 与 `zh-Hans.json` 中 100% 存在。
6. **Furry 与伪本地化全量压测**：对 `en.json` 全部词条运行 `FurryTextTransformer` 和 `PseudoLocalizer`，断言：①无异常且非空；②同一 Key 重复调用结果 100% 确定性一致；③所有 `{placeholder}` 与 `<macro>` 原样保留未被篡改。

---

## 8. 分阶段落地路线图（5 个原子交付阶段）

全仓按依赖自底向上拆分为 5 个独立阶段。每阶段完成后必须满足：**0 警告 0 错误构建**、**单测 100% 通过**、**Surface 靶机/本机双 WPF MCP 实测 0 绑定错误与截图目视验收**，并独立提交本地 commit：

| 阶段 | 交付范围 | 核心验收点 |
| :--- | :--- | :--- |
| **Phase 1：底座与设置页闭环** | `YiffBrowser.Strings` JSON 化 + `YiffBrowser.Strings.Generator` 源生成器 + `LocalizationService` / `TranslationSource` / `LocFormatter` + `ProtectedTokenScanner` / `FurryTextTransformer` / `PseudoLocalizer` + `Tr / TrFmt / EnumItems / EnumText` + HandyControl 联动 + `AppSettingsModel.Language` & `SettingsPackageService` + **`AppSettingsDialog` 全页多语言化及实时预览/回滚** + `LocalizationIntegrityTests` 基础门禁 | 在设置页丝滑热切换 `auto / en / zh-Hans / furry / qps-ploc`，验证 `Cancel` 自动回滚、外置 `Data/Languages/*.json` 覆盖生效与单文件构建无卫星 DLL 散落。 |
| **Phase 2：通用框架与快捷键全量** | `DialogViewModelOk/OkCancel` 弱事件按钮 + 18 个枚举全迁移 + `ShortcutRegistry` 全部动作与 `ShortcutCheatSheetOverlay` + 双语搜索 + `DownloadDialog` + `SettingsPackageDialog` + `SystemTrayContextMenu` + `StaticStrings` + `App.AskExit()` | 所有通用弹窗、托盘菜单、下载状态枚举与快捷键速查表热切换同步刷新，中文下搜 `boss` / `老板键` 均命中。 |
| **Phase 3：主窗口与浏览主链路** | `E621MainWindow`、`E621MainView`、`MainRailView`、`MainStatusBarView`、`PostTabControlView`、`TabOverviewView`、`SearchView`、`SearchPanel`、`PostsView` 及右键菜单 | 切语言时多站点多窗口与常驻页签零闪烁同步刷新，排序/分级/文件类型筛选下拉框不丢失选中项。 |
| **Phase 4：详情页、播放器与停靠面板** | `PostDetailView`、`PostDetailDockView`、`PostHeaderSimpleInfoView`、`ImageDisplayer`、`VideoDisplayer`、`RelationsGraphView`、`TagsManagementPanel`、`PoolsPanel`、`BookmarkPaneView`、`SearchHistoryPanel`、`ClosedTabsPanel`、`LocalCollectionDialogs` | 视频播放器 `FlyleafHost` 热切语言不断流、不丢画面；关系图谱与停靠面板无硬编码残留。 |
| **Phase 5：收尾、伪本地化压测与规则同步** | `UserView`、`UserLogin`、`SessionStatsWindow`、`WelcomeInLanguages` 提示语（问候语本体保留原样）；开启 `qps-ploc` 遍历所有窗口与弹窗排查硬编码漏网之鱼和截断/挤压布局并修复；移除旧 `AppStrings.*.resx` 与 `ResXManager.config.xml`；同步更新 `AGENTS.md` 与 `.agents/skills/`（`reference-enum-display`、`add-view`、`add-dialog`、`review-rules`） | `qps-ploc` 下主界面与全部高频弹窗无明显纯英文残留、无文字裁切；`LocalizationIntegrityTests` 与 `TypographyRuleTests` 全绿。 |
