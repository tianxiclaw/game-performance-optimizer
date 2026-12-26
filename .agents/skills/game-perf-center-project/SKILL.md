---
name: game-perf-center-project
description: GamePerfCenter（游戏性能优化中心）项目工作手册：构建/测试/发布命令、源码门禁、版本与产物规则、目录结构、硬约束与交付流程。在 D:\GamePerfCenter 仓库内做代码改动、Bug 修复、界面调整、新增优化项、发布或提交前使用。
---

# GamePerfCenter 项目工作手册

WinUI 3 桌面工具（.NET 10，x64 / ARM64），面向 Windows 游戏性能优化。用户是产品方本人，不做编程，所有改动由助手完成。

> 本文件是仓库内副本，随项目演进更新。事实以仓库实测为准，
> 与平台目录下的同名 Skill 冲突时以本文件为准。

## 硬约束（动手前先读）

1. **版本唯一源** `Directory.Build.props` → `AppVersion`（写这份时为 `26.6`）。
   规则：年份 + 年内序号；缺陷修复与视觉调整不升版本，新增功能才升。
   三处必须一致：`installer\*.iss` 的 `MyAppVersion`、`engine.ps1` 的 `$script:AppVersion`，门禁会查。
2. **液态玻璃材质不动**：`src\GamePerfCenter\Styles\Theme.xaml` 定义、`MainWindow.Chrome.cs` 应用
   （MicaTint / MicaSheen / GlassTint / GlassSheen）。`docs\design\lumen-style-alignment.md` 明示"一律不动"；
   材质不可用时回退 `deep`。
3. **性能模式守护不能删**：`Core\Services\PerformanceGuardService.cs` + `PerformanceGuardScript.cs`。
4. **界面不常驻提权**：`docs\adr\0001-elevation-and-engine-boundary.md`。写操作收口 Core；标准用户只读并显示横幅。
5. **主链路禁止回退 PowerShell 引擎**（门禁会查）。
6. **不 push**：本地 commit 已授权；push / Release / 任何对外可见动作必须先得到用户明确同意。
   注意：发版用的 tag 推送与 Release 创建同样是"对外可见动作"，需要明确授权。
7. **删除与终止进程分级**：
   - 删除文件/目录是红线：先征得同意，优先回收站，不做彻底删除。
   - 受保护进程（tac、qoder、XLSmart、天禧）绝对禁止终止，不得用 kill / taskkill / Stop-Process / pkill 触碰。
   - 用户业务进程、来源不明的进程、系统服务与硬件厂商服务：先确认再动。
   - **我方为验证/调试自行启动的临时进程**（挂起的 PowerShell、探针 exe、采集工具及其子进程）：
     可直接收尾关闭，无需逐次请示；关闭前核对命令行、父进程与可执行路径，
     确认不属于上面两类，关闭后记录 PID 与原因。

## 命令

工作目录 `D:\GamePerfCenter`，shell 用 Git Bash。

```bash
# 构建
DOTNET_ROOT='C:\Users\Lenovo\.dotnet' /c/Users/Lenovo/.dotnet/dotnet.exe build GamePerfCenter.sln -c Release -p:Platform=x64 -v:minimal

# 测试（自研 runner，退出码 0/1，写这份时为 166 项）
/c/Users/Lenovo/.dotnet/dotnet.exe run --project src/GamePerfCenter.Tests -c Release -p:Platform=x64 --no-build

# 发布（构建 + 测试 + UI 冒烟 → release\GamePerfCenter）
powershell -NoProfile -ExecutionPolicy Bypass -File ./scripts/publish.ps1 -Force

# 单独跑 UI 冒烟
powershell -NoProfile -ExecutionPolicy Bypass -File ./scripts/ui-smoke.ps1 --shot

# 语言审计（需桌面会话，10 页中→英→中，结果在 data\lang-audit.log）
./release/GamePerfCenter/GamePerfCenter.exe --lang-audit --no-elevate
```

- SDK：`global.json` 锁 `10.0.100` + `rollForward: latestFeature`。
- `publish.ps1` 常用参数：`-Version -Runtime win-x64|win-arm64 -OutputDir -Dotnet -SkipWinUI -SkipCli
  -SkipTests -SkipUiSmoke -SkipInstaller -NoZip -Force -Sign -PfxPath ...`。
  调试可用 Skip，交付前必须完整跑一次 `-Force`。
- 产物：`release\GamePerfCenter\`（含 `GamePerfCenter_v<版本>_portable.zip`、`GamePerfCenter_CLI_v<版本>_win-x64.zip`）；
  中间目录 `dist\build`。
- 安装包：`installer\GamePerfCenter.iss` / `GamePerfCenter-arm64.iss`，publish 自动调用
  Inno Setup 6.3+（ISCC.exe）编译，产物 `GamePerfCenter_v<版本>_setup.exe`；
  未安装 Inno Setup 时警告跳过，`-SkipInstaller` 可显式跳过。
  中文语言文件随仓库：`installer\Languages\ChineseSimplified.isl`。
- **Bash 工具的 timeout 上限是 600000ms**，`publish.ps1 -Force` 必须按这个上限给足，
  否则会在安装包编译阶段被截断，留下一半产物。

## 源码门禁

入口 `src\GamePerfCenter.Tests\Program.cs`，分六组：CoreLogic / EngineReply / UpdatePolicy / Guard / RepoGate。
改代码前先判断会不会撞上：

| 门禁 | 要求 |
|---|---|
| Kind 一致性 | 引擎 Kind 与 Core `BuildHandlers()` 表一一对应（实测 20 个处理器） |
| 引擎元数据 | 引擎输出的中文 Category / Group / Name / Target / Description / Value 必须有英文映射 |
| 引擎回退 | 主链路不得回退 PowerShell 引擎 |
| 文案词表 | XAML / 代码 / 提示条 / UI 属性赋值中的中文必须进 `Services\Localization*.cs`（9 个分部 + 主文件） |
| 语言分支 | 禁止手写 `Localization.IsEnglish` 分支，统一走 `T()` / `F()` |
| InfoBar | `IsOpen` 只允许 `InfoBarPresenter` 修改；XAML 不得默认展开 |
| 可访问性 | 图标按钮必须有 `AutomationProperties.Name` |
| 版本一致 | `installer\*.iss`、`engine.ps1` 的版本 = `Directory.Build.props` |
| 编码 | 所有 `.ps1` 必须 UTF-8 BOM |

涉及文案时**先加词表再改界面**，否则测试必失败。

## 结构

- `src\GamePerfCenter` — WinUI 3 界面（`net10.0-windows10.0.19041.0`，自包含）
- `src\GamePerfCenter.Core` — 内核：执行 / 备份还原 / 驱动 / 守护
- `src\GamePerfCenter.Cli` — `gpc` 单文件 CLI
- `src\GamePerfCenter.Tests` — 功能测试 + 源码级门禁
- `engine.ps1` — 引擎：硬件探测、目录生成（`-Catalog`）、快照、诊断（全文 ~4370 行）
- `src\GamePerfCenter\engine-bridge.ps1` — 常驻 JSON-over-stdin/stdout 桥
- 优化项定义：`engine.ps1` 里的 `AO @{...}` 调用，实测 38 处、散布在 1094–1203 行附近，
  **不是独立块**，夹在网络 / GPU / 服务等段落之间。新增项要看清当前所在分段。
  上一版手册写的"约 1063–1203 行的 AO 块"不准确，已按实测更正。
- 每 Kind 执行器：`Core\Services\OptimizationExecutionService.Kinds.cs`
  （`BuildHandlers()` 返回 `Dictionary<string, KindHandler>`，每项含 Execute / Restore / Inspect / Satisfied）
- 应用后回读：`OptimizationExecutionService.Verify()`；还原校验 `RestoreVerification.cs`
- 实时指标：`Services\LiveMetricsService.cs`（250ms CPU/RAM/网卡，GPU 走 PDH
  `\GPU Engine(*)\Utilization Percentage`）

## 改动流程

1. 读文件再改。界面改动先看 `docs\design\lumen-style-alignment.md`，术语看 `GLOSSARY.md`（含禁用词）。
2. 小步改，改完立即构建。
3. 跑测试；界面改动加跑 `ui-smoke.ps1`，双语改动加跑 `--lang-audit`。
4. 行为或缺陷修复写 `docs\fix-reports\YYYY-MM-DD-<slug>.md`（Bug 描述 / 根因 / 尝试 / 最终方案 / 检查清单 / 经验）。
5. 交付用 `publish.ps1 -Force`，然后 `send_user_file` 交付 zip。
6. 提交：中文信息，`fix:` / `refactor:` / `feat:` / `ci:` / `test:` 前缀，沿用现有风格。

## 发版（需明确授权后才做）

1. 升 `Directory.Build.props` 的 `AppVersion`，同步两个 `.iss` 与 `engine.ps1`（`.
   .ps1` 保存为 UTF-8 BOM）。
2. 按提交历史重写 `.github\release-notes.md`，不要沿用上一版正文
   （历史上 v26.5 的正文误抄成了 v26.2 的内容）。
3. 本地完整跑 `publish.ps1 -Force` 产出三件套。
4. 提交 → 推送 main → 打 annotated tag 并推送，触发 `.github\workflows\release.yml`。
5. CI 由 `push tags v*` 触发，用仓库内置 `secrets.GITHUB_TOKEN`，
   **与操作者本机 GitHub 登录状态无关**，不需要手动登录。
   job 日志需要仓库管理员权限（匿名访问 403），但 `check-runs/<job_id>/annotations`
   端点匿名可读，失败时从这里拿具体 FAIL 行。
6. 删远端 tag 再重推可以让同版本重新发布一遍；Release 会随 tag 删除而消失。

## 常见坑

- 中文硬编码被门禁拦下时只给行号，按行号回查词表键。
- `.ps1` 存成 UTF-8 无 BOM 会在 CI 编码门禁失败；用 Python 批量改文件时容易丢 BOM。
- `publish.ps1` 默认跑测试和 UI 冒烟，任一失败即中止。
- UI 冒烟按颜色数判定渲染（≥24 色），纯色或黑屏会失败。
- 新增优化项必须同时实现 Execute 与 Restore，并过 `Verify()` 回读；引擎与 Core 两套路径要同步。
- 备份/还原是产品承诺，任何写入都必须有对应还原路径。
- **CI 环境与桌面会话的差异**：`WScript.Shell` 建 `.lnk`、`SHFileOperation` 回收站这类
  COM/shell 调用在没有桌面会话的 runner 上会失败。测试里遇到这类依赖要按"环境限制"处理，
  不要把它固化成产品缺陷；也别反过来为了过 CI 去改产品逻辑。
- **CI 不等于本地**：`release.yml` 是独立实现，`publish.ps1` 有的步骤它不一定有
  （曾漏掉 CLI 包）。改发布流程要两边对照。
- `--shot` 模式退出后 `MainWindow.Status.cs` 的 250ms 指标定时器未停止，
  会导致进程空转、普通会话关不掉。已知遗留项。

## 相关技能

- 界面规范与审查：`game-perf-ui-design`
- 优化项机理与证据：`game-perf-optimization-evidence`
- 效果验证：`game-perf-measurement-protocol`
- Bug 流程：`bug-reflection`
- 发版流程：`github-publish-workflow`
