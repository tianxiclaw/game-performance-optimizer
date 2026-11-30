# Fix Report - 只读横幅压住页头 / 快照缓存永久失效

日期：2026-11-30
版本：26.5（不升版本）

## Bug 1：只读横幅与页面标题重叠

### 现象

标准用户启动（或 `--no-elevate`）时，顶部“当前以标准用户运行”横幅出现后，页面内容整体上移，
页面标题与横幅文字叠在一起。离屏截图与真实窗口均可复现。

### 根因

`MainWindow.AnimateFrameIn()` 直接对 `ContentFrame` 的 `visual.Offset` 做动画并在完成回调里
`visual.Offset = Vector3.Zero`。WinUI 中元素的位置由布局托管，手动改写 `Offset` 会接管布局偏移：
动画结束后页面被固定在内容区第一行（y=48），而横幅占据 Row 0 后页面本应在 y=106。
此前 Row 0/1 为空，问题潜伏；只读横幅上线后暴露。

验证方式：`--dump-layout` 输出显示 `ContentFrame` 的 `TransformToVisual` y=48，
而布局槽位 y=58、行高 58/0/615 —— 位置与槽位不一致，确认是 Offset 接管。

### 修复

改走组合位移属性：`ElementCompositionPreview.SetIsTranslationEnabled(ContentFrame, true)`，
动画与归零都使用 `"Translation"`，不再触碰 `Offset`。保留原有 240ms 淡入 + 上移 + 轻微缩放的观感。
修复后 dump：`ContentFrame: y=106`、`ReadOnlyBar: y=60 h=46 row=0`，截图确认各占一行。

## Bug 2：引擎快照版本永久不一致，快照缓存每次启动被丢弃

### 现象

`data/winui.log` 每次快照后出现 `引擎版本与界面版本不一致: engine=v5.0, app=26.5`；
`last-snapshot.json` 永远只写不读——`TryLoadCachedSnapshot` 要求 `snap.Version == AppPaths.Version`，
版本不符即丢弃，首屏“上次状态秒开”失效。

### 根因

`engine.ps1` 的 `Get-TxSnapshot` 把 `Version` 写死为脚本内部版本 `'v5.0'`，
而应用侧用程序集版本 `26.5` 做握手与缓存校验。两条版本线永远不可能相等。

### 修复

快照 `Version` 改为 `$script:AppVersion`（与应用同源，发布时同步维护）；
脚本内容变化仍由 `EngineHash`（engine.ps1 的 SHA256）兜底，缓存不会因换脚本而错用旧数据。
修复后：缓存写入 `"Version":"26.5"`，日志不再出现版本不一致；`EngineHash` 机制保持不变。

## 尝试记录

| 尝试 | 结果 | 说明 |
| --- | --- | --- |
| 用 `--dump-layout` 对照槽位与 TransformToVisual | 成功 | 定位到 Offset 接管布局，而非截图伪影 |
| 改回布局属性（Margin/Canvas.Top）做转场 | 未采用 | 会造成布局抖动，且转场应由合成层完成 |
| 让应用接受 v5.0 | 未采用 | 握手失去意义，旧引擎脚本无法被发现 |

## 检查清单

- [x] 已对比官方文档：WinUI 3 `ElementCompositionPreview` / `Visual.Offset` 与布局的关系
- [x] 已检查模块：MainWindow 转场、只读横幅布局、AppState 快照缓存、engine.ps1 快照输出
- [x] 性能检查：转场仍为单次合成动画，无额外布局计算；缓存恢复路径只做一次版本与哈希比较
- [x] 回归：构建 0 警告 0 错误；115 项测试全通过；`--lang-audit` 10 页 0 残留；
      发布件设置页/启动页截图核对；二次启动激活、硬链接便携包、冒烟清理均已实测

## 经验教训

1. 合成动画只动 `Opacity / Translation / Scale / Rotation`，不要动 `Offset`——那是布局的地盘。
2. 同一语义的版本号只允许有一个来源；引擎与应用握手应比“同一字段”，而不是各自维护一套版本线。
3. 缓存校验失败要能解释“为什么”，否则像这次一样静默失效很久才被发现。
