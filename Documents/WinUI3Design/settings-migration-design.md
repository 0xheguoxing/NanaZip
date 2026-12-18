# NanaZip 设置项迁移设计方案（经典版 → WinUI 3 壳）

目标：把经典 NanaZip 里"用户可设置"的项全部搬到 WinUI 壳，**行为逻辑仍由原引擎读取**，
壳只负责"读/写同一份注册表 + 提供 WinUI 界面"，内核零改动。

---

## 1. 原版设置项盘点

所有配置都在 `HKCU\Software\NanaZip\` 下（`ZipRegistry.cpp` 的 `kCuPrefix`），
布尔项用 `CBoolPair`（`Val` + `Def` 两个 DWORD；`Def=1` 表示"沿用默认值"，
此时值名不会写进注册表）。这是迁移时最容易踩的坑。

### 1.1 `HKCU\Software\NanaZip\Options` —— 右键菜单（`CContextMenuInfo`）

| 值名 | 类型 | 默认 | 含义 |
|---|---|---|---|
| `ContextMenu` | DWORD 位掩码 | 全开 | 每个右键命令的开关（见 1.5） |
| `CascadedMenu` | BoolPair | true | 级联子菜单（`NanaZip ▸`） |
| `MenuIcons` | BoolPair | false | 菜单项显示图标 |
| `ElimDupExtract` | BoolPair | true | 解压时消除多余的根目录 |
| `WriteZoneIdExtract` | DWORD | 策略值 | 解压时传播 Zone.Id（4 种策略） |
| `ExtractOnOpen` | BoolPair | false | 打开压缩包时自动解压（NanaZip 扩展） |

### 1.2 `...\Extraction` —— 解压默认值

| 值名 | 类型 | 含义 |
|---|---|---|
| `OverwriteMode` | DWORD 0..3 | 覆盖策略（全部询问/覆盖/跳过/重命名） |
| `ElimDup` | BoolPair | 消除根目录重复 |
| `SplitDest` | BoolPair | 分割文件解到独立目录 |
| `Security` | BoolPair | 恢复 NTFS 权限 |
| `ShowPassword` | BoolPair | 解压对话框明文显示密码 |
| `OpenFolderAfterExtract` | BoolPair | 完成后打开目标文件夹 |
| `PathHistory` / `ExtractMode` | 内部 | 历史与模式（不在 UI 暴露） |

### 1.3 `...\Compression` —— 压缩默认值

| 值名 | 类型 | 含义 |
|---|---|---|
| `Level` | DWORD 0..9 | 压缩级别 |
| `Method` / `Options` | String | 压缩算法与参数串（`-mx9 -m0=...`） |
| `Dictionary` / `Order` / `BlockSize` / `NumThreads` | DWORD | 参数细调 |
| `EncryptHeaders` | BoolPair | 加密文件名（7z 头加密） |
| `ShowPassword` | BoolPair | 明文显示密码 |
| `Security` / `AltStreams` / `HardLinks` / `SymLinks` | BoolPair | 属性保留策略 |
| `PreserveATime` / `TimePrec` / `MTime` / `ATime` / `CTime` | BoolPair/DWORD | 时间戳保留与精度 |
| `SetArcMTime` | BoolPair | 设置压缩包自身修改时间 |

### 1.4 `...\FM` —— 文件管理器（经典列表外观与外部工具）

| 值名 | 类型 | 含义 | 在 WinUI 里的对应 |
|---|---|---|---|
| `ShowDots` | BoolPair | 显示 `..` 项 | 用"上级"按钮取代，**不迁移**（说明保留） |
| `ShowRealFileIcons` | BoolPair | 显示真实文件图标 | 列表行图标（可迁移） |
| `FullRow` | BoolPair | 整行选中 | ListView 已是整行（固定开，只读展示） |
| `ShowGrid` | BoolPair | 网格线 | → 行分隔线开关 |
| `SingleClick` | BoolPair | 单击打开 | → 双击/单击打开切换 |
| `AlternativeSelection` | BoolPair | 扩展选择模式 | 不适用，标灰说明 |
| `ShowSystemMenu` | BoolPair | 系统菜单 | 不适用（WinUI 窗口） |
| `Lang` | String | 界面语言文件 | → 壳的 MRT 语言偏好 + 经典版语言 |
| `Viewer` / `Editor` / `Diff` | String | 外部程序路径 | 直接迁移（预览/编辑/比较） |
| `WorkDirPath` (+ 仅可移动磁盘) | String/Bool | 临时工作目录 | 直接迁移 |
| 大内存页 | Bool | 需要管理员权限 | 只读展示 + 说明 |

### 1.5 右键菜单命令位（`ContextMenu` 位掩码）

`Open`、`Test`、`Extract`、`ExtractHere`、`ExtractHereSmart`、`ExtractTo`、
`Compress`、`CompressTo7z`、`CompressToZip`、`CompressEmail`、
`CompressTo7zEmail`、`CompressToZipEmail`、`CRC32/CRC64/SHA1/SHA256/HashAll`，
以及"针对哪些目标类型出现"（`*` / `Directory` / `Directory\Background` / `Drive`，
来自清单 `desktop4/5/10:ItemType`）。

### 1.6 系统级（不在 HKCU 的普通值里）

- **文件关联**：`HKCU\Software\Classes\...\OpenWithProgids` + 系统默认应用
- **稀疏包身份 / Shell 扩展**：包注册状态（现在的"注册稀疏包身份"按钮）
- **语言资源**：MSIX `Resources` / MRT

---

## 2. 迁移原则

1. **存储位置不变**：WinUI 设置页读写的仍是 `HKCU\Software\NanaZip\*`，
   经典引擎、ShellExtension、命令行引擎读到的是同一份配置。
   （不引入第二套 `settings.json` 作为权威源；如需缓存只做只读镜像。）
2. **只做界面**：设置页只"写注册表"，如何生效继续由原引擎读取 —— 零内核改动。
3. **BoolPair 语义必须原样实现**：`Def=1` 时删值而不是写值，否则"恢复默认"会失真。
4. **默认值只有一份**：默认常量从 `ZipRegistry.cpp` 对齐，UI 里不重复硬编码。
5. **能迁移的就迁移，不能的显式说明**：经典 FM 独有的交互（`..`、扩展选择）在 WinUI
   里没有等价物，标灰 + 一行说明，而不是删掉让用户找不到。

---

## 3. 新设置窗口信息架构

WinUI 3 设置窗口（独立窗口，1200×760 可缩放）改成 **左侧 NavigationView + 右侧滚动卡片**，
四个板块：

### 3.1 常规
- 主题（浅色/深色/跟随系统）— 已有
- Mica 背景 — 已有
- 界面语言（MRT + 经典 `Lang`）
- 启动行为：打开时解压（`ExtractOnOpen`）

### 3.2 右键菜单
- 目标类型矩阵：文件 / 文件夹 / 文件夹背景 / 驱动器 × 命令勾选（1.5）
- 级联子菜单、菜单图标、消除根目录重复、Zone.Id 传播策略
- 一键"恢复默认"
- 底部：`ShellExtension 自检`（DLL 是否可加载、CLSID 是否注册）

### 3.3 压缩与解压
- 压缩：默认格式、级别、字典/线程、加密头、属性保留（安全/备用流/硬链接/符号链接）、时间戳
- 解压：覆盖策略、消除重复、NTFS 权限、完成后打开文件夹、密码明文
- 两项都提供"恢复默认"

### 3.4 系统集成
- 文件关联（注册/修复/打开系统默认应用页）
- 稀疏包身份（状态 + 注册/注销）
- 外部工具：查看器 / 编辑器 / 比较工具路径
- 工作目录（含"仅可移动磁盘"）
- 经典列表外观映射项（真实图标、网格线、单击打开）

---

## 4. 数据层设计（`Interop/ClassicSettings.cs`）

```
ClassicSettings                // 强类型门面
├── RegistryKey  (Open/Create/Read*String/BoolPair/UInt32/DeleteValue)
├── BoolPair     (record struct: Val, Def)  ← 严格按 ZipRegistry 语义
├── ContextMenuOptions    (Flags, Cascaded, MenuIcons, ElimDup, WriteZone, ExtractOnOpen)
├── ExtractionOptions     (OverwriteMode, ElimDup, SplitDest, Security, ShowPassword, OpenFolder)
├── CompressionOptions    (Level, Method, EncryptHeaders, ...)
└── FileManagerOptions    (ShowRealFileIcons, ShowGrid, SingleClick, Lang, Viewer, Editor, Diff, WorkDirPath)
```

- `Load()` 一次性读全量；`Save(changed)` 只写有变化的键，`Def=true` 时 `DeleteValue`。
- 写完后 `SendMessage(HWND_BROADCAST, WM_SETTINGCHANGE)`，让 ShellExtension/资源管理器
  重新读取右键配置（经典版就是这么刷新菜单的）。
- 单元测试：对 `ZipRegistry.cpp` 的语义做对照（写→读→删值回默认）。

---

## 5. 交互与视觉规范

- 卡片分组（`Expander`），每项一行：标题 + 说明（12px 次要色）+ 右侧控件（ToggleSwitch/ComboBox/按钮）
- 危险项（注销身份、清空关联）用红色次要按钮 + 二次确认
- 需要管理员的项（大内存页）只读并给"了解详情"链接
- 即时生效（无"应用"按钮），每板块底部"恢复默认"
- 全部文案走 `x:Uid`（resw 双语），设置项说明也要进 resw

---

## 6. 分阶段实施（每阶段一个 PR）

| 阶段 | 内容 | 价值 |
|---|---|---|
| P1 | 数据层 + 设置窗口骨架（NavigationView）+ 常规板块 + 右键菜单勾选矩阵 | 最高：右键菜单可自定义，用户最想要 |
| P2 | 压缩/解压默认值板块（接 `\Compression`、`\Extraction`） | 高：直接决定压缩对话框默认值 |
| P3 | 系统集成板块（关联/稀疏包/外部工具/工作目录）+ 列表外观映射 | 中 |
| P4 | 一致性验证：WinUI 写 → 经典版读 → 回读比对；UiTest 增加设置页步骤 | 保证不跑偏 |

---

## 7. 风险与对策

| 风险 | 对策 |
|---|---|
| BoolPair `Def` 位写错导致"恢复默认"失效 | 单元测试对照经典语义；只在 `Def` 变化时删值 |
| `ContextMenu` 位掩码与 ShellExtension 版本不一致 | 位定义集中到一个常量类，和 `NanaZip.ShellExtension.cpp` 的 `CommandID` 对齐 |
| 经典 FM 选项在 WinUI 无等价物 | 标灰 + 说明（`ShowDots`/`AlternativeSelection`/`ShowSystemMenu`） |
| 语言切换影响两套 UI（MRT vs `Lang`） | 一个下拉同时写两处，并提示需重启 |
| 大内存页需管理员 | 只读展示，不做提权 |
| 设置写入后资源管理器不刷新菜单 | 写 `WM_SETTINGCHANGE` 广播，必要时提示重启资源管理器 |

---

## 8. 待确认的取舍（需要你拍板）

1. **经典 FM 专属项**（显示 `..`、扩展选择、显示系统菜单）：标灰说明，还是干脆不出现？
2. **语言下拉**：现在壳只有中/英两份 resw，是否需要同时管理经典引擎的 20+ 语言文件？
3. **要不要"导入/导出配置"**（`.reg` 或 JSON）：原版没有，属于新增功能。