# NanaZip.WinUI.Shell 工具脚本

WinUI 3 新壳的构建、部署、安装与诊断脚本。所有脚本都已提交到仓库，
拷贝到哪里都能跑（安装类脚本按**自身所在目录**定位，不写死路径）。

## 日常使用

| 脚本 | 在哪跑 | 作用 |
|---|---|---|
| `deploy.ps1` | 仓库 | 把构建产物装配成自包含部署目录 `Deploy\NanaZipShell`，并生成签名好的 `NanaZip.Pkg.msix` + 证书 + 安装器 |
| `install.ps1` | **部署目录内** | 一键安装：校验证书 → 移除旧注册 → `Add-AppxPackage -ExternalLocation <当前目录>`；`-RestartExplorer` 顺带刷新菜单 |
| `uninstall.ps1` | 部署目录内 | 完整卸载：包身份 + 文件关联（44 种格式的 OpenWithProgids/ProgID/Capabilities/默认应用）+ 开发证书 + 占用进程；加 `-All` 连部署目录一起删 |
| `pack-sparse.ps1` | 仓库 | 构建侧打包：`makeappx` + `signtool` 生成 `NanaZip.Pkg.msix`，`-AppFolder <目录>` 可指向任意目录 |
| `make-package-logos.py` | 仓库 | 从 `Assets\NanaZip.ico` 的 256px 母版生成包图标（44/150/50） |

## 排障

| 脚本 | 作用 |
|---|---|
| `fix-menu.ps1` | 右键菜单注册的一键恢复：先试松散清单 API，再走签名安装，失败时按错误码给建议 |
| `register-sparse.ps1` | 松散清单注册（`AddPackageByUriAsync`）。**部分 Insider 版本上返回 0x80070057，已不可用** |
| `register-sparse-signed.ps1` | 签名 + `Add-AppxPackage -ExternalLocation` 的完整流程（开发机排障用） |

## 典型流程

```powershell
# 改完代码
& "<VS>\MSBuild\Current\Bin\amd64\MSBuild.exe" "NanaZip.WinUI.Shell\NanaZip.WinUI.Shell.csproj" `
    /t:Build /p:Configuration=Release /p:Platform=x64 /m:4
pwsh -File NanaZip.WinUI.Shell\tools\deploy.ps1
powershell -ExecutionPolicy Bypass -File Deploy\NanaZipShell\install.ps1 -RestartExplorer

# 搬目录
powershell -ExecutionPolicy Bypass -File <旧目录>\uninstall.ps1
#   剪切目录到新位置
powershell -ExecutionPolicy Bypass -File <新目录>\install.ps1
```

## 注意事项

- 证书必须进 **本地计算机** 的 `TrustedPeople`（部署服务以 SYSTEM 身份验签），
  用户级存储无效。`install.ps1` 会检查并提示管理员命令。
- 稀疏包在 `C:\Program Files\WindowsApps` 下只有约 20 KB 的清单存根，
  程序本体始终留在部署目录。
- 只构建不 `deploy.ps1` 的话，右键菜单跑的还是部署目录里的旧副本。
## 一键回归：ui-test.ps1

```powershell
# 全量（无头 + 三套 UI 自动化，约 3 分钟，会接管鼠标键盘）
powershell -ExecutionPolicy Bypass -File ui-test.ps1

# 只跑无头检查（不弹窗口，10 秒内）
powershell -ExecutionPolicy Bypass -File ui-test.ps1 -Mode fast

# 只跑 UI 自动化
powershell -ExecutionPolicy Bypass -File ui-test.ps1 -Mode ui
```

| 步骤 | 内容 |
|---|---|
| 无头自测 | `NanaZip.exe --selftest`（61 项：引擎/参数/导航/拆分合并/密码缓存…） |
| 设置与关联层 | `NanaZip.SettingsTest`（18 项：经典配置读写、文件关联） |
| UI 主流程 | `NanaZip.WinUI.Shell.UiTest`（33 项：冒烟、进度窗口、导航、对话框、设置、关于） |
| 列表行为 | `NanaZip.OpenProbe`（目录合成、中文名、内层压缩包、右键菜单） |
| 新功能 | `NanaZip.FeatureProbe`（新列、15 个菜单项、Ctrl+A/I、F7 新建、高级选项、自动刷新） |

- 结果同时写入 `NanaZip.WinUI.Shell\UiTestResults\<时间戳>\ui-test.log`
- 任何一步失败 → 退出码 1，可直接放进 CI
- 默认会先结束残留的 `NanaZip` 进程；不想动进程时加 `-KeepRunning`