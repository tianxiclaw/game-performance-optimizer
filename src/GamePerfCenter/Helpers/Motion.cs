using System.Diagnostics;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.UI;
using Windows.UI.ViewManagement;
using System.Numerics;

namespace GamePerfCenter.Helpers;

/// <summary>
/// 动效统一入口：系统关闭动画时全部降级为直接切换。
/// 工具类界面只做状态表达，不做入场编排。
/// </summary>
public static class Motion
{
    /// <summary>应用内动效开关，由“减弱动效”设置决定，与 Windows 系统动画开关解耦。</summary>
    public static bool Enabled { get; private set; } = true;

    /// <summary>Windows 的“动画效果”开关，仅用于诊断与提示，不再直接停用应用内反馈。</summary>
    public static bool SystemEnabled { get; private set; } = Detect();

    /// <summary>重新读取系统开关；应用内动效只由用户自己的“减弱动效”设置控制。</summary>
    public static void Configure(bool reduceMotion)
    {
        SystemEnabled = Detect();
        Enabled = !reduceMotion;
    }

    private static bool Detect()
    {
        try { return new UISettings().AnimationsEnabled; }
        catch { return true; }
    }

    /// <summary>设置页展示用的状态说明。</summary>
    public static string Describe(bool reduceMotion)
        => reduceMotion
            ? "已关闭：数值与列表直接呈现最终状态。"
            : SystemEnabled
                ? "已启用：控件悬浮放大与按下回弹。"
                : "已启用：Windows 的“动画效果”处于关闭状态，本应用的控件反馈仍然生效。";

    /// <summary>
    /// 图标悬浮反馈：以图标中心为原点放大。只动画 Scale，不碰 Offset / 布局，
    /// 因此缩放结束后一定会回到原尺寸与原位置，不会与 XAML 布局互相覆盖。
    /// </summary>
    public static void IconHover(FrameworkElement? element, bool hover, float scale = 1.2f)
    {
        if (!Enabled || element is null) return;
        try
        {
            var visual = ElementCompositionPreview.GetElementVisual(element);
            if (element.ActualWidth <= 0 || element.ActualHeight <= 0) return;
            var compositor = visual.Compositor;
            visual.CenterPoint = new Vector3((float)element.ActualWidth / 2f, (float)element.ActualHeight / 2f, 0);

            var state = States.GetOrCreateValue(element);
            var token = ++state.Token;
            var ease = compositor.CreateCubicBezierEasingFunction(new Vector2(0.2f, 0f), new Vector2(0f, 1f));
            var duration = TimeSpan.FromMilliseconds(hover ? 180 : 130);

            var target = hover ? scale : 1f;
            // 从当前动画值起步，快速进出时平滑反向，而不是跳变。
            var from = visual.Scale.X;

            var anim = compositor.CreateVector3KeyFrameAnimation();
            anim.InsertKeyFrame(0f, new Vector3(from, from, 1f));
            anim.InsertKeyFrame(1f, new Vector3(target, target, 1f), ease);
            anim.Duration = duration;

            var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
            batch.Completed += (_, _) =>
            {
                // 快速进出时旧批次会晚一步完成，只允许最后一次写入基础值。
                if (state.Token != token) return;
                try
                {
                    visual.StopAnimation("Scale");
                    visual.Scale = new Vector3(target, target, 1f);
                }
                catch { }
            };

            visual.StartAnimation("Scale", anim);
            batch.End();
        }
        catch { }
    }

    /// <summary>按下反馈：缩到 90%，松开回到悬浮尺寸。</summary>
    public static void IconPress(FrameworkElement? element, bool pressed, float hoverScale = 1.2f)
    {
        if (!Enabled || element is null) return;
        try
        {
            var visual = ElementCompositionPreview.GetElementVisual(element);
            if (element.ActualWidth <= 0 || element.ActualHeight <= 0) return;
            var compositor = visual.Compositor;
            visual.CenterPoint = new Vector3((float)element.ActualWidth / 2f, (float)element.ActualHeight / 2f, 0);

            var state = States.GetOrCreateValue(element);
            var token = ++state.Token;
            var ease = compositor.CreateCubicBezierEasingFunction(new Vector2(0.2f, 0f), new Vector2(0f, 1f));
            var target = pressed ? 0.9f : hoverScale;
            var from = visual.Scale.X;

            var anim = compositor.CreateVector3KeyFrameAnimation();
            anim.InsertKeyFrame(0f, new Vector3(from, from, 1f));
            anim.InsertKeyFrame(1f, new Vector3(target, target, 1f), ease);
            anim.Duration = TimeSpan.FromMilliseconds(pressed ? 80 : 140);

            var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
            batch.Completed += (_, _) =>
            {
                if (state.Token != token) return;
                try
                {
                    visual.StopAnimation("Scale");
                    visual.Scale = new Vector3(target, target, 1f);
                }
                catch { }
            };

            visual.StartAnimation("Scale", anim);
            batch.End();
        }
        catch { }
    }

    /// <summary>
    /// 卡片式按钮的悬停上浮。用 RenderTransform 而不是 Composition 的 Offset：
    /// Offset 归布局管理，ListView 复用到行、以及滚动和重排时会被写回基准，
    /// 表现就是“设置成功但界面没有动”。平移变换只影响绘制与命中，不参与布局。
    /// </summary>
    public static void HoverLift(FrameworkElement? element, bool hover, double distance = 6d)
    {
        if (element is null) return;
        try
        {
            if (element.RenderTransform is not TranslateTransform lift)
            {
                lift = new TranslateTransform();
                element.RenderTransform = lift;
            }

            if (!Enabled)
            {
                lift.Y = 0;
                return;
            }

            // 不设 From：新动画从当前动画值起步，快速进出时平滑反向。
            var anim = new DoubleAnimation
            {
                To = hover ? -distance : 0d,
                Duration = TimeSpan.FromMilliseconds(hover ? 180 : 140),
                EasingFunction = EaseOut,
                EnableDependentAnimation = true
            };
            Storyboard.SetTarget(anim, lift);
            Storyboard.SetTargetProperty(anim, "Y");

            var story = new Storyboard();
            story.Children.Add(anim);
            story.Begin();
        }
        catch { }
    }

    private static readonly CubicEase EaseOut = new() { EasingMode = EasingMode.EaseOut };

    private sealed class HoverState
    {
        public int Token;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FrameworkElement, HoverState> States = new();

    /// <summary>
    /// 列表行的悬停反馈：只换背景，不移动内容。
    /// 早先版本把行内容上移 6 DIP。内容在指针下方移动会让 XAML 重新判定命中目标，
    /// 指针进出事件反复触发，动画永远停不下来，表现就是“没反应”；偶尔停下来的时候，
    /// 内容又偏离行中轴，看起来就是“错位”。换背景不改命中区、不改布局，
    /// 既不会抖，也不会破坏行内排版。列表虚拟化会复用行元素，卸载时还原背景。
    /// </summary>
    public static void AttachRowHover(FrameworkElement? rowBody)
    {
        if (rowBody is null) return;
        var hitArea = VisualTreeHelper.GetParent(rowBody) as FrameworkElement ?? rowBody;
        if (RowHooks.TryGetValue(hitArea, out _)) return;

        var hook = new RowHoverHook(hitArea);
        RowHooks.Add(hitArea, hook);
        // 行内的按钮与勾选框会自己处理指针事件，这里必须连已处理的事件一起监听。
        hitArea.AddHandler(UIElement.PointerEnteredEvent, hook.Entered, handledEventsToo: true);
        hitArea.AddHandler(UIElement.PointerExitedEvent, hook.Exited, handledEventsToo: true);
        hitArea.Unloaded += hook.Unloaded;
    }

    /// <summary>离屏截图与自动化检查用：不经过指针事件，直接切换某一行的悬停外观。</summary>
    public static void SetRowHover(FrameworkElement? rowBody, bool hover)
    {
        if (rowBody is null) return;
        var hitArea = VisualTreeHelper.GetParent(rowBody) as FrameworkElement ?? rowBody;
        if (!RowHooks.TryGetValue(hitArea, out var hook)) return;
        if (hover) hook.ApplyHover();
        else hook.ApplyRestore();
    }

    private sealed class RowHoverHook
    {
        private readonly Brush? _originalBackground;
        private readonly bool _originalIsLocal;
        private bool _hoverOn;

        public RowHoverHook(FrameworkElement hitArea)
        {
            HitArea = hitArea;
            Entered = OnEntered;
            Exited = OnExited;
            Unloaded = OnUnloaded;
            // 记录原始背景：样式给出的值要用 ClearValue 还原，本地值原样写回。
            var local = ReadBackgroundLocal(hitArea);
            _originalIsLocal = !Equals(local, DependencyProperty.UnsetValue);
            _originalBackground = local as Brush ?? ReadBackground(hitArea);
        }

        public FrameworkElement HitArea { get; }
        public PointerEventHandler Entered { get; }
        public PointerEventHandler Exited { get; }
        public RoutedEventHandler Unloaded { get; }

        private void OnEntered(object sender, PointerRoutedEventArgs e) => ApplyHover();

        private void OnExited(object sender, PointerRoutedEventArgs e) => ApplyRestore();

        public void ApplyHover()
        {
            _hoverOn = true;
            WriteBackground(HitArea, HitArea.ActualTheme == ElementTheme.Light ? LightRowHover : DarkRowHover);
        }

        public void ApplyRestore()
        {
            if (!_hoverOn) return;
            _hoverOn = false;
            if (_originalIsLocal && _originalBackground is not null) WriteBackground(HitArea, _originalBackground);
            else if (!_originalIsLocal) ClearBackground(HitArea);
            // 还原后仍为空说明原本就没有背景，此时必须补一个透明画刷，
            // 否则这一行会失去命中测试，再也不会触发指针事件。
            if (ReadBackground(HitArea) is null) WriteBackground(HitArea, TransparentBrush);
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            HitArea.RemoveHandler(UIElement.PointerEnteredEvent, Entered);
            HitArea.RemoveHandler(UIElement.PointerExitedEvent, Exited);
            HitArea.Unloaded -= Unloaded;
            RowHooks.Remove(HitArea);
            ApplyRestore();
        }
    }

    private static object ReadBackgroundLocal(FrameworkElement element) => element switch
    {
        Panel panel => panel.ReadLocalValue(Panel.BackgroundProperty),
        Border border => border.ReadLocalValue(Border.BackgroundProperty),
        Control control => control.ReadLocalValue(Control.BackgroundProperty),
        _ => DependencyProperty.UnsetValue
    };

    private static Brush? ReadBackground(FrameworkElement element) => element switch
    {
        Panel panel => panel.Background,
        Border border => border.Background,
        Control control => control.Background,
        _ => null
    };

    private static void WriteBackground(FrameworkElement element, Brush brush)
    {
        switch (element)
        {
            case Panel panel: panel.Background = brush; break;
            case Border border: border.Background = brush; break;
            case Control control: control.Background = brush; break;
        }
    }

    private static void ClearBackground(FrameworkElement element)
    {
        switch (element)
        {
            case Panel panel: panel.ClearValue(Panel.BackgroundProperty); break;
            case Border border: border.ClearValue(Border.BackgroundProperty); break;
            case Control control: control.ClearValue(Control.BackgroundProperty); break;
        }
    }

    // 悬停底色用半透明画刷叠在原有背景之上：深色主题提亮，浅色主题压暗，
    // 两种主题下都能与前后的行区分开。
    private static readonly SolidColorBrush DarkRowHover = new(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush LightRowHover = new(Color.FromArgb(0x18, 0x00, 0x00, 0x00));
    private static readonly SolidColorBrush TransparentBrush = new(Color.FromArgb(0x00, 0x00, 0x00, 0x00));
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FrameworkElement, RowHoverHook> RowHooks = new();

    /// <summary>
    /// 透明度 + 垂直位移的入场，200ms 以内，只用于容器出现。
    /// 位移围绕元素当前的布局槽位做相对偏移：Offset 是 XAML 布局写入的坐标，
    /// 不能假设它是 0。动画结束后只 StopAnimation 交还布局值，
    /// 否则行内展开的详情会跳回父容器左上角，压住上一行。
    /// </summary>
    public static void FadeSlideIn(UIElement element, double fromY = 8, int milliseconds = 190)
    {
        if (!Enabled || element is null) return;
        try
        {
            var visual = ElementCompositionPreview.GetElementVisual(element);
            var compositor = visual.Compositor;
            // XAML 已经给出的布局坐标，动画只在这个坐标上叠加一个小的入场位移。
            var baseOffset = visual.Offset;
            var startOffset = new Vector3(baseOffset.X, baseOffset.Y + (float)fromY, baseOffset.Z);
            visual.Opacity = 0f;

            var ease = compositor.CreateCubicBezierEasingFunction(new Vector2(0.2f, 0f), new Vector2(0f, 1f));
            var duration = TimeSpan.FromMilliseconds(milliseconds);

            var fade = compositor.CreateScalarKeyFrameAnimation();
            fade.InsertKeyFrame(0f, 0f);
            fade.InsertKeyFrame(1f, 1f, ease);
            fade.Duration = duration;

            var slide = compositor.CreateVector3KeyFrameAnimation();
            slide.InsertKeyFrame(0f, startOffset);
            slide.InsertKeyFrame(1f, baseOffset, ease);
            slide.Duration = duration;

            var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
            visual.StartAnimation("Opacity", fade);
            visual.StartAnimation("Offset", slide);
            batch.Completed += (_, _) =>
            {
                try
                {
                    // 不清零 Offset：停掉动画后由 XAML 的布局坐标接管，元素回到自己的槽位。
                    visual.StopAnimation("Opacity");
                    visual.StopAnimation("Offset");
                    visual.Opacity = 1f;
                }
                catch { }
            };
            batch.End();
        }
        catch { }
    }
}

/// <summary>
/// 数值滚动：把上一位显示值平滑过渡到新值，300ms 内完成。
/// 同一个 TextBlock 复用同一实例，避免定时器叠加。
/// </summary>
public sealed class NumberRoll
{
    private const int DurationMs = 300;
    private readonly TextBlock _target;
    private readonly DispatcherQueueTimer _timer;
    private double _from;
    private double _to;
    private string _format = "0";
    private string _suffix = "";
    private long _started;
    private bool _initialized;

    public NumberRoll(TextBlock target)
    {
        _target = target;
        _timer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        // 30fps 对数字滚动已经足够顺滑，比 60fps 少一半格式化与布局开销。
        _timer.Interval = TimeSpan.FromMilliseconds(33);
        _timer.IsRepeating = true;
        _timer.Tick += (_, _) => Step();
    }

    public void To(double value, string format = "0", string suffix = "")
    {
        if (!Motion.Enabled)
        {
            _initialized = true;
            _from = _to = value;
            _format = format;
            _suffix = suffix;
            _target.Text = value.ToString(format) + suffix;
            return;
        }

        // 采样噪声级别的变化不值得重新起一段动画；未在滚动时也直接跳过，
        // 避免 250ms 一次的刷新反复创建 300ms 动画。首次赋值仍保留 0→当前值 的滚动。
        if (_initialized && Math.Abs(value - _to) < 0.05 && format == _format && suffix == _suffix) return;

        _initialized = true;
        _from = _to;
        _to = value;
        _format = format;
        _suffix = suffix;
        _started = Stopwatch.GetTimestamp();
        if (!_timer.IsRunning) _timer.Start();
    }

    /// <summary>非数值状态（例如“—”），直接改写文本并让下次滚动从当前值开始。</summary>
    public void SetLiteral(string text)
    {
        _timer.Stop();
        _initialized = false;
        _from = _to = 0;
        if (_target.Text != text) _target.Text = text;
    }

    private void Step()
    {
        var elapsed = (Stopwatch.GetTimestamp() - _started) * 1000.0 / Stopwatch.Frequency;
        var t = Math.Clamp(elapsed / DurationMs, 0d, 1d);
        var eased = 1 - Math.Pow(1 - t, 3);
        var current = _from + (_to - _from) * eased;
        // 整数格式下相邻帧常常落在同一显示值，重复赋值会让文本重新排版。
        var text = current.ToString(_format) + _suffix;
        if (_target.Text != text) _target.Text = text;

        if (t < 1) return;
        _timer.Stop();
        _from = _to;
        var final = _to.ToString(_format) + _suffix;
        if (_target.Text != final) _target.Text = final;
    }
}
