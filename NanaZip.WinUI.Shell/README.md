# NanaZip.WinUI.Shell（阶段 0 空壳工程）

WinUI 3 重构的可行性验证工程。目标：**免安装 + 非打包自包含 + 稀疏包身份 + 零改动驱动经典引擎**。

## 范围（阶段 0）

- WinUI 3 单窗口空壳，按 `Documents/WinUI3Design/design-mockup.html` 的最终方案实现：
  无侧边栏；标题栏齿轮；地址行（后退/上级/面包屑/搜索）；命令栏；空状态（快速动作 + 拖放）；
  状态栏。空状态不记录任何历史。
- `WindowsPackageType=None` + `WindowsAppSDKSelfContained=true`：编译输出即免安装目录。
- `Identity/NanaZip.Pkg.appxmanifest` + `SparsePackageRegistrar`：首次运行注册稀疏包，
  保住 Win11 新式右键菜单（ShellExtension 的 IExplorerCommand 零改动）。
- `Interop/EngineLauncher.cs`：以 7-Zip 命令行契约驱动经典引擎（与右键菜单同一契约），
  冒烟流程 = 生成样本 → `a -t7z` 压缩 → `t` 验证 → `l -slt` 列表回填。

## 构建与运行

```powershell
cd NanaZip.WinUI.Shell
dotnet build -c Release -m:4
```

产物：`bin\x64\Release\net8.0-windows10.0.19041.0\win-x64\`（自包含目录，可整个拷走）。

运行前置：引擎可执行文件（`NanaZip.Universal.Console.exe`）需要与本工程输出同目录，
或设置环境变量 `NANAZIP_ENGINE` 指向其路径。原生引擎构建：

```powershell
& "C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\amd64\MSBuild.exe" `
  "NanaZip.Universal\NanaZip.Universal.Console.vcxproj" /t:Restore;Build `
  /p:Configuration=Release /p:Platform=x64 /m:4 /v:minimal
```

## 决策记录

- 语言：阶段 0 用 C# 快速验证部署链路；生产语言决策（C++/WinRT 推荐）见
  `Documents/WinUI3Design` 与评估页。壳 UI 层为脚手架，可替换。
- 稀疏包会出现在系统「已安装应用」列表（条目：NanaZip Shell Identity）。
- 关闭窗口时也会尝试注册稀疏包（幂等）。

## 已知边界（阶段 0 不做）

- 不接压缩/解压对话框（阶段 1-2）。
- 不实现真列表虚拟化与列排序（阶段 3）。
- 稀疏包注册需在真实桌面会话运行时验证；自动化环境只验证代码路径。

## Msixvc 组件说明（Insider build 28000 环境限制）

MSIXVC 是 GDK（Microsoft Game Development Kit）的 PC 游戏打包格式
（.msixvc）。本机 Insider 部署栈在暂存稀疏包时要求"Msixvc 支持服务"，
缺失时报错："打开 Msixvc 程序包失败。请检查是否安装了 Msixvc 支持服务。"

安装途径（任选其一）：

1. Microsoft Store 安装「游戏服务」（Gaming Services）：
   ```powershell
   start ms-windows-store://pdp/?ProductId=9MWPM2CNI089
   ```
2. 安装 Microsoft GDK（含 MSIXVC 支持组件）。
3. 最稳妥：在零售版 Win11 23H2/24H2 上验证（标准部署栈无此要求）。

装好后重跑：`tools\register-sparse.ps1 <app-folder>`，或在应用里点
标题栏齿轮 → 「注册稀疏包身份」。

## 阶段 0 验证结果（2026-12-17）

| 验证项 | 结果 |
|---|---|
| WinUI 3 非打包自包含构建 | ok 需用 VS MSBuild（dotnet CLI 缺 PriGen/AppxPackage 任务），Platform 须显式 x64 |
| 免安装启动 | ok 解压目录直接运行（pid 存活验证），无引导器、Mica 生效 |
| 原生引擎零改动 | ok Console CLI 构建成功；`a -t7z` 压缩 + `t` 测试通过（140 KB → 285 B） |
| 经典 GUI 引擎（NanaZip.exe） | ok 与全依赖链（Core/Codecs/ZS/Modern/K7Base/K7User）同批构建成功 |
| 稀疏包注册 | warn 代码/清单/脚本就绪；本机部署服务缺 Msixvc 支持服务（事件日志 497），需在正常桌面运行 `tools/register-sparse.ps1` 或应用内齿轮按钮验证 |

构建产物：`Output\Binaries\Release\x64\`（引擎全套 + 编解码器）与
`Output\Binaries\Release\x64\net8.0-windows10.0.19041.0\`（壳，自包含目录）。
