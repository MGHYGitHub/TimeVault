# 时光备份 TimeVault

> 轻量、便捷、快速的 Windows 自动备份工具。

| 项目 | 信息 |
| --- | --- |
| 当前版本 | 0.1.0 |
| 作者 | MGHYGitHub |
| 平台 | Windows 10 / Windows 11（64 位） |
| 技术栈 | C#、.NET 10、WPF、Windows Forms 托盘组件 |
| 许可证 | [MIT](LICENSE) |

TimeVault 面向个人与小型团队的日常文件保护：将单个文件或整个文件夹按计划保存为可恢复的版本，并提供压缩、清理、回收站、恢复、日志和界面锁定能力。

## 功能一览

- 单文件、整个目录备份。
- 手动执行，或按分钟、小时、天数、每日固定时刻、每隔 N 天固定时刻执行。
- 完整时间版本、镜像同步、增量备份、差异同步模式。
- 保存多个历史版本；支持保留数量、按日期、按容量自动清理。
- 自动清理先移动到 TimeVault 回收站，可恢复或永久删除。
- 可将完整时间版本压缩为 ZIP，提供快速、均衡、最大压缩档位。
- 多文件并行复制、重试、可选 SHA-256 完整性校验。
- 对未改变文件优先尝试硬链接复用，以减少复制和占用空间；失败时自动退回普通复制。
- 版本恢复、历史记录、操作日志和托盘通知。
- 批量选择计划、批量立即备份、快速打开源目录/备份目录。
- 导入/导出备份计划。
- 可配置全局默认备份目录，也可针对每个计划单独设置目录。
- 主密码用于锁定管理界面；界面锁定后自动备份和清理仍会继续执行。

## 使用前须知

1. 备份目的地不能放在源文件夹内部，否则会产生自我递归备份。
2. 自动备份需要 TimeVault 保持运行。关闭主窗口会进入系统托盘并继续工作；在托盘菜单中选择“退出”才会停止。
3. 镜像同步会令备份端与源端一致，源文件被删除后，目标中的对应文件也可能被删除。重要数据建议使用“完整时间版本”。
4. ZIP 压缩目前仅用于完整时间版本。高压缩会明显提高 CPU 占用和完成时间。
5. 主密码保护的是软件管理界面，不加密备份文件本身，也不替代磁盘加密或权限管理。

## 快速使用

1. 打开程序，点击“新建备份”。
2. 选择需要备份的文件或文件夹。
3. 选择备份位置，建议与源数据位于不同磁盘或不同设备。
4. 选择备份模式与执行计划；重要数据建议先使用完整时间版本。
5. 根据需要设置保留版本数、自动清理、压缩和校验。
6. 保存计划后，可以点击“立即备份”进行第一次验证。
7. 在“版本历史”中选择一个版本恢复到新的文件夹，先检查文件再替换原文件。

## 运行环境（使用者）

### 从源码构建后的普通发布包

当前发布方式为 framework-dependent（依赖运行环境）部署。目标电脑需要：

- Windows 10 或 Windows 11，64 位。
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)（Windows x64）。

解压发布包后，请保留同一目录中的全部文件：`TimeVault.exe`、`TimeVault.dll`、`TimeVault.deps.json`、`TimeVault.runtimeconfig.json`。双击 `TimeVault.exe` 启动。

### 本机配置数据

计划、版本历史、日志和主密码验证信息保存在当前 Windows 用户目录：

```text
%LOCALAPPDATA%\TimeVault\data.json
```

该文件不会随发布包复制。主密码不以明文写入，采用随机盐值和 PBKDF2-SHA256（200,000 次迭代）保存验证值。请注意：计划路径和日志仍是本机 JSON 数据，若电脑由多人共用，应配合 Windows 用户账户、文件权限或全盘加密使用。

## 开发环境搭建

### 前置条件

- Windows 10 / 11 x64。
- .NET 10 SDK。
- Visual Studio 2022（建议安装“使用 .NET 的桌面开发”工作负载），或 Visual Studio Code + C# Dev Kit。
- Git。

本项目仅使用 .NET 自带库，没有第三方 NuGet 运行时依赖。

### 克隆、还原与运行

```powershell
git clone <你的 GitHub 仓库地址>
cd TimeVault
dotnet restore
dotnet build
dotnet run
```

如果首次还原失败，请确认网络可以访问 NuGet，并已安装 .NET 10 SDK。Windows Forms 仅用于文件选择窗口和系统托盘，主界面为 WPF。

### 发布

```powershell
dotnet publish -c Release -o publish\TimeVault
```

发布目录中不包含 `.cs` 源文件或 `.pdb` 调试符号。请将整个目录作为发布包，不要只复制一个 EXE。

### 生成 Windows 安装包

项目包含 [installer/TimeVault.iss](installer/TimeVault.iss) 安装脚本，使用 [Inno Setup 6](https://jrsoftware.org/isinfo.php) 生成标准 Windows 安装程序。

1. 安装 Inno Setup 6。
2. 先执行上面的 `dotnet publish -c Release -o publish\TimeVault`。
3. 在 VS Code 终端执行：

```powershell
& 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe' .\installer\TimeVault.iss
```

4. 安装程序将生成在 `installer-output\TimeVault-Setup-0.1.0.exe`。

该安装包会创建开始菜单快捷方式、可选桌面快捷方式及卸载项。当前采用每用户安装，不要求管理员权限；目标电脑仍需安装 .NET 10 Desktop Runtime。

如需生成无需安装 .NET Runtime 的单文件版本，可在具备网络访问的开发环境中执行：

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o publish\TimeVault-Standalone
```

单文件只是分发形式，不是源代码加密。若开源项目需要降低逆向门槛，请使用受信任的 .NET 混淆工具，并在发布前完成完整恢复测试。

## 代码架构

```text
TimeVault/
├── App.xaml / App.xaml.cs              # WPF 应用入口
├── MainWindow.xaml / .cs               # 主界面、导航、计划编排、定时调度
├── TaskEditorWindow.xaml / .cs         # 计划创建与编辑窗口
├── BackupService.cs                    # 复制、压缩、恢复、清理、回收站核心逻辑
├── BackupTask.cs                       # 计划模型、模式与定时枚举
├── BackupVersion.cs                    # 历史版本模型
├── DataStore.cs                        # 本机 JSON 持久化、计划导入导出、密码验证
├── TrayService.cs                      # 系统托盘、显示/锁定/退出、通知
├── MasterPasswordDialog.cs             # 主密码设置与解锁对话框
├── LogEntry.cs                         # 日志模型
└── Assets/                             # 应用图标资源
```

### 当前数据流

```text
用户界面 / 托盘
       │
       ▼
MainWindow（计划调度、状态显示、界面锁）
       │
       ├──── DataStore（%LOCALAPPDATA% 的 JSON）
       │
       └──── BackupService
              ├── 备份复制 / 可选硬链接复用 / 校验
              ├── ZIP 压缩
              ├── 历史版本恢复
              └── 清理与回收站
```

## 架构审查与优化建议

### 优先级 P0：可靠性

1. **增加备份清单（manifest）与事务目录。** 当前通过文件大小、修改时间及目录顺序判断变化与版本链。建议每个版本生成含文件相对路径、大小、时间、哈希、前置版本 ID 的清单，并先写入临时目录，校验后再原子改名为正式版本。这样可避免突然断电或中断后留下不完整版本。
2. **重新设计增量与差异备份索引。** 现有增量、差异模式适合基础场景，但在长期版本链、大量删除和任意历史版本恢复时，效率与可验证性不足。建议引入“基准全量 + 增量链”的明确关系、链完整性检查和一键合并/合成全量版本。
3. **实现单计划并发控制和跨进程锁。** 当前窗口内避免了重复运行，但如果程序被重复启动、目标盘被同时使用，仍可能出现冲突。建议使用命名 Mutex、计划级 SemaphoreSlim、锁文件和明确的“正在执行”状态。
4. **将错误分级并结构化记录。** 日志宜加入任务 ID、操作 ID、异常类型、耗时、文件计数、字节数及可重试标记；避免只保存显示文本。

### 优先级 P1：性能与可维护性

1. **改为流式枚举文件。** 当前大文件夹会先将 `EnumerateFiles` 全部 `ToList()`，数十万文件时会提高内存压力。可使用生产者/消费者队列，边枚举边复制，并限制队列长度。
2. **节流进度通知。** 并行复制时每个文件都上报进度，可能造成 WPF UI 消息队列压力。建议按时间间隔（例如 100 ms）或固定百分比刷新。
3. **拆分 MainWindow.cs。** 主窗口目前同时负责界面、调度、数据保存、恢复和批量操作。建议分为 `SchedulerService`、`PlanService`、`VersionService`、`NotificationService`，并引入 MVVM（ViewModel + ICommand + 数据绑定）。
4. **补齐自动化测试。** 至少应覆盖：路径防递归、增量链恢复、差异恢复、ZIP 恢复、清理规则、回收站恢复、取消与重试、密码验证和迁移旧数据。
5. **校验文件元数据的稳定性。** 仅按长度和修改时间判断会漏掉少数“长度和时间相同但内容变化”的情况。可提供快速哈希、完整 SHA-256、或按策略抽样验证。

### 优先级 P2：产品能力

1. 使用 Windows Task Scheduler 或 Windows Service 支持用户注销后仍按时执行。服务应遵循 Windows 权限模型，不应尝试阻止用户通过任务管理器结束进程。
2. 添加排除规则、包含规则、文件类型过滤、软链接/长路径策略和不可访问文件汇总。
3. 添加备份前后脚本、网络共享盘凭据、安全移除磁盘检测和目标盘空间预检查。
4. 实现备份内容加密（例如 AES-GCM），并提供密钥恢复策略。界面主密码不应直接当作备份加密密钥。
5. 提供健康检查：定期抽样恢复、容量预测、备份过期提醒和失败重试队列。

## 安全说明

- TimeVault 当前的主密码只防止未授权人员操作软件界面；它不加密源文件、备份文件或本机配置。
- 不建议在唯一一块硬盘上保存唯一备份。建议至少遵循 3-2-1 原则：3 份数据、2 种介质、1 份异地。
- 恢复前请先恢复到新的空目录并进行检查，确认无误后再覆盖正式文件。

## 贡献

欢迎提交 Issue 和 Pull Request。提交功能前，请说明使用场景、风险、测试步骤；涉及删除、清理或恢复逻辑的修改，需要附带测试证明。

## 作者

**MGHYGitHub**
