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
# 必须用 VS 的 MSBuild（dotnet CLI 缺 PRIgen/AppxPackage 任务），仓库根执行
& "C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\amd64\MSBuild.exe" `
  "NanaZip.WinUI.Shell\NanaZip.WinUI.Shell.csproj" /t:Restore;Build `
  /p:Configuration=Release /p:Platform=x64 /m:4 /v:minimal
```

产物：`Output\Binaries\Release\x64\net8.0-windows10.0.19041.0\`（自包含目录，可整个拷走）。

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

## 稀疏包身份与 Win11 右键菜单（2026-12-18 打通）

- 注册：`tools\register-sparse.ps1`，成功后重启一次 Explorer。
- **package identity 的 PRI 陷阱**：有包身份后 WinUI/XAML 按 MSIX 约定在包根找
  `resources.pri`，而 `WindowsPackageType=None` 的 PRIGen 只产出
  `NanaZip.WinUI.Shell.pri`。缺 `resources.pri` 时窗口一启动就 0xc000027b
  （stowed XAML parse exception 0x802b000a，Application.Start 内）。
  工程里加了 MSBuild Target `CopyProjectPriForSparsePackage`：Build 后把
  `<AssemblyName>.pri` 复制为 `resources.pri`，两个文件名并存，非打包运行不受影响。
  背景：WindowsAppSDK #6375 / #6376。
- ShellExtension 在 dllhost（有包身份）里 `GetModuleDirPrefix()` 会给出坏路径，
  故改用 `Package.Current.InstalledLocation` 作为基准目录（`GetShellBaseDir()`）。
- 验证（FlaUI UIA 右键探针 `UiTest\CtxProbe`，`NanaZip.CtxProbe.exe --invoke`）：
  Win11 新式右键菜单出现带 NanaZip 图标的 “NanaZip Preview” 分组 -> 子菜单
  Add to archive... / Add to "x.7z" / Add to "x.zip" / CRC-32 / CRC-64 / SHA-1 /
  SHA-256 / *；点 Add to archive... 能拉起 WinUI 壳的「新建压缩包」对话框。

## 唯一入口：NanaZip.exe

壳的 AssemblyName 就是 `NanaZip`，构建产物是 `NanaZip.exe`——用户双击、文件关联、
右键菜单（ShellExtension）全部指向它。经典 7-Zip 文件管理器的 `NanaZip.exe`
不再随包分发（`tools\deploy.ps1` 会把它从引擎目录里排除），源码仍保留在
`NanaZip.UI.Classic`，需要时单独构建即可。
## 稀疏包注册排障（2026-12-18 复现记录）

注册方式：`tools\register-sparse.ps1` →
`PackageManager.AddPackageByUriAsync(AppxManifest.xml, { AllowUnsigned, ExternalLocationUri })`，
用 **Windows PowerShell 5.1** 执行。成功时的关键条件：

1. 清单文件名必须是 `AppxManifest.xml`（构建已直接产出）；
2. 清单必须是 **UTF-8 带 BOM**（`Set-Content` 会丢 BOM，改完要补回来）；
3. `desktop4/com` 扩展挂在 Application 级 `Extensions` 下，并声明 `rescap:runFullTrust`；
4. 机器需要 msixvc 暂存组件（安装 Microsoft Store 的「游戏服务」即 GamingServices）。

排障工具：`UiTest\PkgProbe`（以包身份打印实际的外部位置与文件存在性）。
早期的 `SparseRegistrar` / `probe-sparse.ps1` / `diagnose-sparse.ps1` 已在
2026-12-21 清理，相关结论都写进了 `Documents/WinUI3Design` 与本文件。

2026-12-18 下午出现过一次全环境失败：任何松散清单（包括微软最小模板）
`AddPackageByUriAsync` / `Add-AppxPackage -Stage` 都同步抛 `0x80070057 参数错误`，
而普通 MSIX（App Installer 更新）正常 —— 说明是 msixvc 暂存会话卡死，
重启系统（或管理员重启 GamingServices）后即可恢复。
没有包身份时右键菜单仍走 `Interop\ShellRegistration.cs` 注册的 HKCU 经典菜单项。
### 2026-12-18 起可用的注册方式（签名 + 机器级信任）

本机 Insider 28000 上松散清单 API（`AddPackageByUriAsync`）返回 `0x80070057`，
已不可用；改用**自签名 .msix + ExternalLocation**：

1. 一次性（管理员）把开发证书导入机器存储：
   ```
   certutil -addstore TrustedPeople "NanaZip.WinUI.Shell\tools\NanaZipDev.cer"
   ```
   部署服务以 SYSTEM 身份校验签名，只信任 `LocalMachine` 存储，用户级的无效。
2. 跑 `tools\fix-menu.ps1`：attempt 1 会失败（API 坏），attempt 2 会用
   `register-sparse-signed.ps1` 打包 → 签名 → `Add-AppxPackage -Path <msix> -ExternalLocation <应用目录>`。
3. 成功后 `Get-AppxPackage NanaZip.Pkg` 的 `InstallLocation` 指向
   `C:\Program Files\WindowsApps\NanaZip.Pkg_...`，但那只是 **5 KB 的清单存根**
   （AppxManifest/BlockMap/Signature），可执行文件仍在原目录（外部位置），
   实测以包身份启动时进程路径仍是 `D:\...\NanaZip.exe`。
4. 重启一次资源管理器，Win11 右键菜单即出现带图标的 NanaZip 分组。
## 安装位置（重要）

- **构建产物**：`Output\Binaries\Release\x64\net8.0-windows10.0.19041.0\`
- **安装/分发副本**：`Deploy\NanaZipShell\`（由 `tools\deploy.ps1` 从构建产物装配）

稀疏包现在注册到 **`Deploy\NanaZipShell`**：右键菜单拉起的进程路径实测就是
`D:\app\build_all_app\NanaZip\Deploy\NanaZipShell\NanaZip.exe`。
`register-sparse-signed.ps1` 与 `fix-menu.ps1` 的默认目录也已改成它。

改了代码后的正确顺序：`MSBuild 构建` → `tools\deploy.ps1` → `tools\fix-menu.ps1`（重装包）。
只构建不重新部署的话，右键菜单跑的还是 Deploy 里的旧副本。
## 一键安装：install.ps1（自定位，可随目录搬家）

`tools\deploy.ps1` 会把下面这些一并放进部署目录：

```
NanaZip.exe            壳
AppxManifest.xml       包清单
NanaZip.Pkg.msix       已签名的身份包（21 KB，只含清单+图标）
NanaZipDev.cer         开发证书公钥
install.ps1            一键安装器
```

**安装**（目录在哪都行，脚本按自己所在目录定位）：

```powershell
powershell -ExecutionPolicy Bypass -File install.ps1
```

它依次做：定位目录 → 校验证书是否被本地计算机信任（未信任则提示管理员命令）
→ 移除旧注册 → `Add-AppxPackage -ExternalLocation <当前目录>` → 打印结果。
可选 `-RestartExplorer` 同时刷新右键菜单。

**搬家**：整个目录剪切到新位置后，在新位置跑一次 `install.ps1` 即可（旧注册会被自动移除）。
构建侧配套：`tools\pack-sparse.ps1 -AppFolder <目录>` 负责重新打包+签名。
## 文件关联（设置 → 文件关联）

`Interop\FileAssociationService.cs` 负责把 NanaZip 注册成压缩包处理程序，全部写 HKCU，无需管理员：

- **ProgID**：`NanaZip.Archive`，带 `DefaultIcon`、`shell\open\command`（`--open "%1"`）、`Application` 段；
- **Capabilities**：`HKCU\Software\NanaZip\Capabilities\FileAssociations` + `RegisteredApplications`，
  让 NanaZip 出现在 Windows「默认应用」列表里；
- **OpenWithProgids**：勾选的每个扩展名都写入，出现在右键「打开方式」里；
- 老式默认值只在为空或本来就是 NanaZip 时才写，**不会抢占 WinRAR 等已有默认**；
- 注册后调用 `SHChangeNotify(SHCNE_ASSOCCHANGED)` 让资源管理器立即刷新。

44 种格式分「推荐（22）」和「其它（22）」两组，设置页可全选推荐/全选/全不选、注册、移除。

⚠️ Windows 10/11 的默认程序由 `UserChoice` 哈希保护，**任何程序都无法静默设为默认**：
注册只保证出现在「打开方式」和「默认应用」里，真正设为默认要在系统设置里点一下
（设置页有「打开“默认应用”」按钮直达）。