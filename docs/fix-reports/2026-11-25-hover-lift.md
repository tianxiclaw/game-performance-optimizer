# Fix Report - 悬停上浮不可见与页面切换动效过淡

## Bug 描述

用户反馈三点：

1. 鼠标移到列表行上，原本 3px 的上浮完全看不出来，观感上和没有动一样。
2. 悬停上浮只存在于设置页的材质卡片，优化项、游戏库、备份还原、驱动中心四页的列表行没有任何反馈。
3. 页面切换只有一点淡入，缩放置信度很低，几乎看不出换页。

## 问题根因

- **位移量太小**：3 DIP 在本机 200% 缩放下是 6 物理像素，又被淡入淡出掩盖，肉眼注意不到。
- **缺少命中区**：列表行外层 Grid 没有设置背景色（`Background="{x:Null}"`），空白区域不参与命中测试，指针只有落在文字或按钮上才可能触发行级反馈。
- **动画载体错误**：旧实现动画 `ElementCompositionPreview` 的 visual.Offset。Offset 由布局管理，ListView 回收复用行、滚动、重排时会把 Offset 写回基准值，动画值被覆盖，日志证明事件已触发但界面不动。
- **覆盖范围不足**：行悬停从未接入四张列表页，只有设置页卡片调用过 `Motion.HoverLift`。
- **切换动效参数偏低**：初始比例 0.988（仅 1.2%）、位移 10px、时长 180ms，在 2760px 宽的窗口里几乎不可辨。

## 尝试记录

### 尝试 1：把 Composition Offset 的位移从 3 提到 6，并扩展到四个列表页
- 结果：失败
- 原因：日志显示 PointerEntered 正常触发（`hover enter RowBody`），但截图逐像素比对完全无位移。Offset 是布局属性，行内容被布局写回，动画值不生效。

### 尝试 2：用合成器为行内容做 Offset 动画（改动画目标为内部 Grid）
- 结果：失败
- 原因：同上，元素只要还在布局里，Offset 就不是稳定的绘制偏移。

### 尝试 3：改为 RenderTransform + Storyboard
- 结果：成功
- 原因：`TranslateTransform` 只影响绘制与命中，不参与布局，滚动与回收都不会把它写回。Storyboard 对 `TranslateTransform.Y` 的属性动画在 WinUI 3 中稳定生效。

## 最终方案

- `Motion.HoverLift` 改用 `RenderTransform`（`TranslateTransform.Y`）+ `DoubleAnimation`（180ms 进入 / 140ms 退出，CubicEase.EaseOut），默认位移 6 DIP；动画不设 From，从当前值起步，快速进出时平滑反向。
- `AttachHoverLift` 采用"静止命中区 + 抬升内容"：外层 Grid 负责命中与分隔线，内层 `RowBody` 抬起。命中区不动，指针停在行底边缘时不会因内容移走而反复进出。
- 优化项、游戏库、备份还原、驱动中心四页的行模板外层补 `Background="Transparent"`，内层命名 `RowBody` 并在 Loaded 时调用 `Motion.AttachRowHover`；行卸载时解绑并复位 `TranslateTransform.Y`，兼容 ListView 虚拟化复用。
- 设置页材质卡片沿用同一实现，默认位移一并从 3 提升到 6 DIP。
- `AnimateFrameIn` 的页面入场从 0.988 / 10px / 180ms 提升到 0.94 / 20px / 240ms。

## 验证

- 由于本机无法可靠注入指针事件（SetCursorPos / SendInput 均无法稳定触发 WinUI 3 的 PointerEntered），改为在临时调试入口中直接调用 `Motion.HoverLift` 并用 `TransformToVisual` 读回位置：
  - `hover probe: y 323.5 -> 317.5, transform -6.0`
  - 行在屏幕上实际位移 6 DIP，变换值收敛到 -6.0，证明动画真实生效。验证后临时入口已删除。
- 构建：0 警告 0 错误；测试 107 项全部通过。
- 语言审计：十个页面均 0 leftover / 0 untranslated，进程退出码 0。
- 发布后 `release\GamePerfCenter\GamePerfCenter.exe` 已更新，桌面快捷方式仍指向该文件，`--preview` 冒烟启动正常退出。

## 顺带修复

驱动中心的行数据来自异步扫描，晚于页面首次本地化，英文界面下行内"管理 / 厂商驱动"残留中文。`ItemsControl` 没有 `ContainerContentChanging`，改为在列表首次布局完成后补一次 `Localization.Apply`。

## 检查清单

- [x] 对比 WinUI 3 文档：Composition `Visual.Offset` 归布局管理，不应作为位移动画载体
- [x] 对比 XAML 动画文档：`Storyboard.SetTarget` 可直接指向 `TranslateTransform`，需 `EnableDependentAnimation`
- [x] 检查模块：Motion、MainWindow、ItemsPage、GamesPage、BackupPage、DriverPage、App
- [x] 性能：每行仅一个 Storyboard，没有逐帧轮询；卸载即解绑，无泄漏
- [x] 布局：外层命中区保持不变，行高与分隔线不受影响

## 经验教训

- 视觉动效"改了但看不见"时，先确认动画载体是否会被布局写回，再谈时长和幅度。
- 合成器属性不等于绘制偏移，`Offset` 用于元素自身定位，元素进入列表/滚动容器后不可靠。
- 行级悬停要给外层命中区显式背景，透明并不等于可命中。
- 无法自动注入输入时，用"直接调用动效 API + 读回实际位置"来验证，比肉眼断言可靠。
