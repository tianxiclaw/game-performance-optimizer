using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;
using Windows.Graphics;
using Windows.System;
using GamePerfCenter.Controls;
using GamePerfCenter.Helpers;
using GamePerfCenter.Models;
using GamePerfCenter.Pages;
using GamePerfCenter.Services;
using Rectangle = Microsoft.UI.Xaml.Shapes.Rectangle;
using Ellipse = Microsoft.UI.Xaml.Shapes.Ellipse;

namespace GamePerfCenter;

public sealed partial class MainWindow
{
    private void RegisterIconButtons(IEnumerable<Button> buttons)
    {
        foreach (var button in buttons)
        {
            if (!_iconButtons.Add(button)) continue;
            button.AddHandler(UIElement.PointerEnteredEvent,
                new PointerEventHandler(IconButton_PointerEntered), handledEventsToo: true);
            button.AddHandler(UIElement.PointerExitedEvent,
                new PointerEventHandler(IconButton_PointerExited), handledEventsToo: true);
            button.AddHandler(UIElement.PointerPressedEvent,
                new PointerEventHandler(IconButton_PointerPressed), handledEventsToo: true);
            button.AddHandler(UIElement.PointerReleasedEvent,
                new PointerEventHandler(IconButton_PointerReleased), handledEventsToo: true);
            button.AddHandler(UIElement.PointerCanceledEvent,
                new PointerEventHandler(IconButton_PointerCanceled), handledEventsToo: true);
            button.AddHandler(UIElement.PointerCaptureLostEvent,
                new PointerEventHandler(IconButton_PointerCanceled), handledEventsToo: true);
        }
    }

    private void SetIconHover(Button button, bool hover)
    {
        if (hover)
        {
            if (!_hoveredIcons.Add(button)) return;
            ApplyDockHover(button, true);
            // 形变只留给 Dock：内容区的悬浮反馈统一是底色变化，避免和 Dock 抢焦点。
            var scale = IconScaleFor(button);
            if (scale <= 1f) return;
            if (!_motionTraceLogged)
            {
                _motionTraceLogged = true;
                AppLog.Write($"动效生效: Dock 图标 1.00 -> {scale:0.00}，Windows 动画={(Motion.SystemEnabled ? "开" : "关")}");
            }
            Motion.IconHover(IconTarget(button), true, scale);
            return;
        }

        if (!_hoveredIcons.Remove(button)) return;
        ApplyDockHover(button, false);
        if (IconScaleFor(button) <= 1f) return;
        if (!_motionResetLogged)
        {
            _motionResetLogged = true;
            AppLog.Write("动效复位: Dock 图标 -> 1.00");
        }
        Motion.IconHover(IconTarget(button), false);
    }

    /// <summary>Dock 图标很小，只放大图标不够“可点”，额外给一层可见的底片。</summary>
    private void ApplyDockHover(Button button, bool hover)
    {
        // 命令面板按钮常驻强调底，不参与悬浮换底。
        if (ReferenceEquals(button, DockCommand)) return;
        if (!IsDockItem(button)) return;
        // 当前页保留强调底，悬浮时不再替换，避免选中状态闪烁。
        if (string.Equals(button.Tag as string, _currentTag, StringComparison.Ordinal)) return;
        button.Background = hover
            ? ThemeResources.Get("Surface2Brush")
            : new SolidColorBrush(Colors.Transparent);
    }

    private bool IsDockItem(Button button)
    {
        try { return ReferenceEquals(VisualTreeHelper.GetParent(button), DockItemsPanel); }
        catch { return false; }
    }

    private void IconButton_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        if (sender is Button button) SetIconHover(button, true);
    }

    private void IconButton_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (sender is Button button) SetIconHover(button, false);
    }

    private void IconButton_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (sender is Button button) Motion.IconPress(IconTarget(button), true, IconScaleFor(button));
    }

    private void IconButton_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (sender is Button button) Motion.IconPress(IconTarget(button), false, IconScaleFor(button));
    }

    private void IconButton_PointerCanceled(object sender, PointerRoutedEventArgs e)
    {
        if (sender is Button button) SetIconHover(button, button.IsPointerOver);
    }

    private void RootGrid_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_hoveredIcons.Count == 0) return;
        Button? hit = null;
        try
        {
            var point = e.GetCurrentPoint(RootGrid).Position;
            foreach (var element in VisualTreeHelper.FindElementsInHostCoordinates(point, RootGrid))
            {
                if (element is Button button && _iconButtons.Contains(button))
                {
                    hit = button;
                    break;
                }
            }
        }
        catch { }

        foreach (var button in _hoveredIcons.ToArray())
        {
            if (!ReferenceEquals(button, hit)) SetIconHover(button, false);
        }
        if (hit is not null) SetIconHover(hit, true);
    }

    private void RootGrid_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        ResetIconScales();
        HideDockHint();
    }

    private void ResetIconScales()
    {
        _hoveredIcons.Clear();
        foreach (var button in _iconButtons)
        {
            Motion.IconHover(IconTarget(button), false);
        }
        // 失焦或指针离开窗口时，Dock 的悬浮底片也要一起收回，避免永久亮着。
        foreach (var button in EnumerateDockItems())
        {
            ApplyDockHover(button, false);
        }
    }

    private void DockButton_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        if (sender is not Button button) return;
        var label = Localization.T(DockLabel(button));
        if (string.IsNullOrEmpty(label)) return;

        DockHintText.Text = label;
        DockHintHost.Visibility = Visibility.Visible;
        // 先让提示按内容完成一次布局，才能拿到真实宽度做居中；此前用 Measure 得到的是脏值。
        DockHintHost.UpdateLayout();
        var hintWidth = DockHintHost.ActualWidth > 0 ? DockHintHost.ActualWidth : 72;
        var origin = button.TransformToVisual(StatusBar)
            .TransformPoint(new Windows.Foundation.Point(0, 0));
        var x = origin.X + (button.ActualWidth - hintWidth) / 2;
        x = Math.Clamp(x, 8, Math.Max(8, StatusBar.ActualWidth - hintWidth - 8));
        DockHintHost.Margin = new Thickness(x, 0, 0, 0);
        AnimateOpacity(DockHintHost, 1, 120);
    }

    private void DockButton_PointerExited(object sender, PointerRoutedEventArgs e) => HideDockHint();

    private void HideDockHint()
    {
        if (DockHintHost.Visibility != Visibility.Visible) return;
        AnimateOpacity(DockHintHost, 0, 100, collapse: true);
    }

    private static void AnimateOpacity(UIElement element, double to, int milliseconds, bool collapse = false)
    {
        if (!Motion.Enabled)
        {
            element.Opacity = to;
            if (collapse) element.Visibility = Visibility.Collapsed;
            return;
        }
        var storyboard = new Storyboard();
        var animation = new DoubleAnimation
        {
            To = to,
            Duration = new Duration(TimeSpan.FromMilliseconds(milliseconds)),
            EnableDependentAnimation = true
        };
        Storyboard.SetTarget(animation, element);
        Storyboard.SetTargetProperty(animation, "Opacity");
        storyboard.Children.Add(animation);
        if (collapse)
        {
            storyboard.Completed += (_, _) =>
            {
                if (element.Opacity <= 0.01) element.Visibility = Visibility.Collapsed;
            };
        }
        storyboard.Begin();
    }
}
