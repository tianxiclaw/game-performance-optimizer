# Fix Report - 安装器接入发布链

## 需求描述

用户提出「从便携包安装改成 NSIS 安装器安装」：希望交付正式安装包，而不是每次解压便携 zip。

## 问题根因

问题不是缺少安装器，而是安装器从未被编译、也不在发布链里：

1. `installer\GamePerfCenter.iss` / `GamePerfCenter-arm64.iss` 早已写好（双语、ARM64、桌面图标、用户数据保留），但 `publish.ps1` 只做版本号对齐，不调用 ISCC。
2. 本机没有安装任何 Inno Setup 编译器（标准路径与 PATH 均无 ISCC.exe）。
3. 脚本引用的 `compiler:Languages\ChineseSimplified.isl` 在 Inno Setup 官方安装中不存在（官方只带 29 种语言，不含中文），即使装了编译器也会编译失败。

## 方案判断

不换 NSIS。Inno Setup 与 NSIS 能力同级，现有 .iss 已覆盖全部安装需求，换框架等于重写，收益为零；Lumen 项目同样使用 Inno Setup，保持一套工具链。

真正要做的是三件事：装编译器、把语言文件纳入仓库、把编译接进 `publish.ps1`。

## 尝试记录

### 尝试 1：从 GitHub 官方仓库下载 ChineseSimplified.isl

- 结果：失败
- 原因：raw.githubusercontent.com 直连 60 秒超时，镜像方案未继续（用户中断）。

### 尝试 2：查找本机现有语言文件

- 结果：成功
- 位置：`C:\Users\Lenovo\Tianxi\lumen-files\installer\languages\ChineseSimplified.isl`（6.5.0+ 版，官方维护者翻译，21.5 KB）。
- 处理：复制到 `installer\Languages\` 并补 UTF-8 BOM，两个 .iss 改为相对路径引用，仓库自包含，不依赖编译器安装目录。

### 尝试 3：确认编译器安装状态

- 结果：winget 显示 Inno Setup 6.7.3 已安装（用户级），实际路径 `%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe`；此前只查了 Program Files，漏判。
- 版本 6.7.3 满足 ARM64 所需的 6.3+。

## 最终方案

1. `installer\Languages\ChineseSimplified.isl` 随仓库分发（UTF-8 BOM）。
2. 两个 .iss 的语言引用从 `compiler:Languages\...` 改为 `Languages\...`。
3. `publish.ps1` 新增 `-SkipInstaller` 参数与 `Resolve-Iscc`（依次查找 `INNO_SETUP_ISCC`、PATH、`%LOCALAPPDATA%`、Program Files）。
4. 发布时在 zip 打包后自动编译安装器：产物从 `dist\` 复制到发布目录；`-Sign` 时对安装包签名；找不到 ISCC 时警告跳过，不阻断发布。
5. 同步更新 `game-perf-center-project` 技能中的过时说明。

## 检查清单

- [x] 语法解析：`publish.ps1` Parser 检查通过。
- [x] 完整发布链：`publish.ps1 -SkipTests -SkipUiSmoke -Force` 退出码 0。
- [x] 产物：`release\GamePerfCenter\GamePerfCenter_v26.5_setup.exe`，134 MB，FileVersion/ProductVersion = 26.5，FileDescription = 游戏性能优化中心 安装程序。
- [x] 编码：`.ps1` 保持 UTF-8 BOM；`.isl` 带 BOM。
- [ ] 静默安装测试：安装器 `PrivilegesRequired=admin`，当前会话非管理员，无法自动完成，待用户双击验证。
- [ ] ARM64 安装包：需先执行 `publish.ps1 -Runtime win-arm64`，本次仅验证 x64。

## 经验教训

1. 查编译器不能只看 Program Files：winget 用户级安装落在 `%LOCALAPPDATA%\Programs`。
2. Inno Setup 官方包不含中文语言文件，脚本引用 `compiler:` 路径注定失败；第三方翻译随仓库分发才能跨机器复现。
3. 发布链的「有则编译、无则警告」比强制失败更适合本地与 CI 混用；交付前仍须确认安装包已生成。
