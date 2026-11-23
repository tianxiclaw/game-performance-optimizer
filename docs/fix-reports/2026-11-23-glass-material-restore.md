# Fix Report - 液态玻璃材质被视觉层覆盖

## Bug 描述

用户已把窗口材质设为「液态玻璃」，但界面背景看起来不再是系统 Acrylic 的实时透光，而是被一层固定的青色调盖住，像是材质被改掉了。

## 问题根因

上一轮视觉强化在内容区最底层加了两块承载径向渐变的 `Border`（`BloomBrush` / `BloomSoftBrush`），本意是给深空底色一点景深。这两块是全幅、常驻的：

- 深空模式下确实更通透；
- 但液态玻璃 / 云母的背景来自系统合成层，`ContentFrame` 是透明的，全幅着色层直接叠在 Acrylic 之上，把随时间、随桌面变化的透光效果压成一块静态色。

`ApplyMaterial()` 只切换了 `RootGrid` 的 Tint、Sheen 与 `SystemBackdrop`，没有让柔光层给系统材质让位。

## 最终方案

- `BloomLayer` 收敛为一个有名字的容器，柔光只在 `material == "deep"` 时可见；
- 云母、云母 Alt、液态玻璃以及高对比度回退全部 `Collapsed`，系统材质完全裸露；
- 材质应用异常回退到深空时重新显示柔光，避免回退后又变成一张平板背景。

玻璃的 `GlassTintBrush`、`GlassSheenBrush` 与 `DesktopAcrylicBackdrop` 未做任何改动，仍是用户选择的那一套。

## 检查清单

- [x] 对比官方文档：`SystemBackdrop`（Mica/Acrylic）由系统合成，XAML 全幅不透明/半透明覆盖层会直接改变观感。
- [x] 检查模块：`MainWindow.Chrome.cs ApplyMaterial`、`MainWindow.xaml` 内容区层级、`Theme.xaml` 的 Bloom / Glass 画刷、`ThemeService.ApplyGlassSurfaces`。
- [x] 性能检查：非深空材质下柔光层 `Collapsed`，不再参与合成，反而更省。
- [x] 构建验证：Debug / Release x64 均为 `0 警告 0 错误`。
- [x] 运行时验证：
  - 调试实例（真实提权窗口）截图：桌面壁纸与窗口边缘透过窗口可见，无青色覆盖；
  - 离屏截图 `--material=glass` 与 `--material=deep` 对比：玻璃背景干净，深空仍保留柔光。

## 经验教训

- 系统材质类背景不是「纯色画布」，任何全幅叠加层都必须先问一句「它会不会盖住材质」。
- 视觉强化应挂在内容层而不是窗口最底层；窗口底层的拥有者只有材质本身。