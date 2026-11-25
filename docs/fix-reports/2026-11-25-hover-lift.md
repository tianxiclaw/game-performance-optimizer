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

---

# 第二轮修复（同日）：悬停没反应、偶发错位

## Bug 描述

上一轮发布后用户反馈优化项列表的行悬停"没反应，偶然有反应的时候呈现错位"。

## 问题根因

- **内容在指针下方移动**：行内容上移 6 DIP 后，XAML 会重新做命中判定，指针可能落在行的下边缘之外，触发 `PointerExited`；内容落回原位又重新 `PointerEntered`。日志里能看到同一行在同一秒内成对出现 enter/exit，动画永远来不及收敛，观感就是"没反应"。
- **停下来时偏离中轴**：偶尔动画跑完，内容整体上移，行基线、复选框和分隔线不再对齐，看起来就是"错位"。
- 结论：在可滚动的列表行里，任何会改变命中结果的位移都不稳定，行级悬停不该移动内容。

## 尝试记录

### 尝试 1：保留上浮，加临时日志定位
- 结果：诊断有效，方案否定
- 原因：日志确认 enter/exit 成对抖动均为内容位移引起；关闭动画后只剩真实进出，抖动消失，但同时也没有任何视觉反馈。

### 尝试 2：离屏渲染悬停态逐像素核对
- 结果：确认错位形态
- 原因：`--shot --hover-row=1` 生成的截图里，悬停行底色存在，但标题、ID、状态、按钮整体上移 6 DIP，与相邻行不对齐。

### 尝试 3：改成"只换底色、不移动内容"
- 结果：成功
- 原因：换背景不改变命中区和布局，不再产生抖动；底色叠在原有背景之上，深浅两套主题都能与前后的行区分开。

## 最终方案

- `Motion.AttachRowHover` 由"抬起行内容"改为"切换行容器背景"，不做任何位移与动画（减少动效时该反馈依然保留）。
- 悬停底色为主题 token `RowHoverBrush`（深色 / 浅色 / 高对比度三套 ThemeDictionaries），代码侧用 `ThemeResources.Get` 读取，不在组件里写死颜色；四个列表页共用同一实现，命中区落在模板根 Grid 或 `DataRowStyle` Border 上。
- 进入时记录原始背景（本地值 / 样式值分开处理），退出时原样还原；还原后若仍为空则补透明画刷，避免该行失去命中测试。
- 列表虚拟化复用行时，`Unloaded` 解绑事件并还原背景。
- 新增 `Motion.SetRowHover` 供离屏截图与自动化检查直接切换悬停外观；`HoverLift` 保留给设置页材质卡片这类不参与列表布局的控件。

## 验证

- 离屏渲染：`--shot --page=items --hover-row=1`（深色 / 浅色各一次）——悬停行出现明显底色，标题、ID、状态、按钮与相邻行完全对齐，不再上移。
- 实机指针：把指针移入列表行后截图，指针所在行出现底色且行内排版不动；移出后底色消失，无残留。
- 构建 0 警告 0 错误；单元测试 107 项全部通过。
- 语言审计：十个页面 0 leftover / 0 untranslated，退出码 0。

## 经验教训

- 悬停反馈优先用"颜色 / 描边 / 阴影"这类不改变几何的方式；一旦改变命中区域，指针事件就会反过来驱动动画，形成自激抖动。
- 判断"没反应"要先分清是没触发、还是触发了又被撤销；成对的 enter/exit 日志就是自激的证据。
- 列表行有虚拟化与重排，任何依赖元素位置的反馈都必须假设元素随时会被复用或移动。

## 第三轮修复（同日）：把写死颜色收回 token

### 问题

第一轮"只换底色"在 C# 里直接写了 `#1FFFFFFF` / `#18000000` / 透明色三个画刷，违反项目 UI 规范"颜色只从 token 取，组件里禁止出现裸 hex；缺 token 先补 token"。另外用 `ActualTheme` 自行判断深浅，高对比度会落回品牌色。

### 处理

- `Styles/Theme.xaml`：在 Default / Light / HighContrast 三套 ThemeDictionaries 各增加 `RowHoverBrush`，高对比度走 `SystemColorHighlightColor`。
- `Helpers/Motion.cs`：删除三个写死颜色的静态画刷，悬停时改为 `ThemeResources.Get("RowHoverBrush")`；透明兜底改用 `Microsoft.UI.Colors.Transparent`。
- 主题来源统一走 `ThemeService`（经 `ThemeResources`），与页面其它 token 一致。

### 验证

- 离屏渲染（深色 / 浅色，`--hover-row=1`）：悬停行底色出现，标题、ID、状态、按钮与相邻行对齐，无位移。
- 构建 0 警告 0 错误；单元测试 107 项通过；语言审计十页 0 leftover / 0 untranslated，退出码 0。

### 教训

- 修视觉缺陷时，先确认项目是否已有 token；没有就补 token，不要在代码里临时造颜色，否则下一轮主题适配还要再改一遍。
