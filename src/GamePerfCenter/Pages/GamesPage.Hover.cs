using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.Windows.Storage.Pickers;
using GamePerfCenter.Helpers;
using GamePerfCenter.Models;
using GamePerfCenter.Services;

namespace GamePerfCenter.Pages;

/// <summary>游戏库悬停预览与密度、宽度自适应。</summary>
public sealed partial class GamesPage
{

        /// <summary>
        /// 悬停按“游戏”去重：容器回收会反复触发指针事件，
        /// 每次进入都重置计时器的话预览永远不会出现。
        /// </summary>
        private void GameList_PointerMoved(object sender, PointerRoutedEventArgs e)
        {
            if (_narrow) return;
            var source = e.OriginalSource as DependencyObject;
            var row = FindRow(source);
            var game = row?.DataContext as GameInfo;
            if (game is null && FindRowContainer(source) is { } container &&
                GameList.ItemFromContainer(container) is GameInfo fallback)
            {
                row = container;
                game = fallback;
            }
            if (row is null || game is null)
            {
                HideHoverPreview();
                return;
            }
            if (string.Equals(game.Exe, _hoverGame?.Exe, StringComparison.OrdinalIgnoreCase)) return;
            _hoverGame = game;
            _hoverRow = row;
            _hoverTimer?.Stop();
            _hoverTimer?.Start();
        }


        private void GameList_PointerExited(object sender, PointerRoutedEventArgs e) => HideHoverPreview();


        private static FrameworkElement? FindRow(DependencyObject? source)
        {
            for (var i = 0; i < 12 && source is not null; i++)
            {
                if (source is FrameworkElement { DataContext: GameInfo } element) return element;
                source = VisualTreeHelper.GetParent(source);
            }
            return null;
        }


        private static ListViewItem? FindRowContainer(DependencyObject? source)
        {
            for (var i = 0; i < 16 && source is not null; i++)
            {
                if (source is ListViewItem item) return item;
                source = VisualTreeHelper.GetParent(source);
            }
            return null;
        }


        private void ShowHoverPreview()
        {
            if (_narrow || _hoverGame is not { } game || _hoverRow is not { IsLoaded: true } row) return;
            ApplyHoverIcon(game);
            HoverName.Text = string.IsNullOrWhiteSpace(game.Name) ? Localization.T("未命名游戏") : game.Name;
            HoverMeta.Text = $"{game.SourceText} · {game.StateText}";
            HoverProfile.Text = game.ProfileText;
            HoverPath.Text = string.IsNullOrWhiteSpace(game.Exe)
                ? Localization.T("未记录可执行文件路径")
                : game.Exe;

            HoverPreview.Visibility = Visibility.Visible;
            HoverPreview.Measure(new Windows.Foundation.Size(PreviewWidth, double.PositiveInfinity));
            var width = HoverPreview.DesiredSize.Width;
            var height = HoverPreview.DesiredSize.Height;
            try
            {
                var origin = row.TransformToVisual(HoverLayer).TransformPoint(new Windows.Foundation.Point(0, 0));
                var maxX = Math.Max(4, HoverLayer.ActualWidth - width - 4);
                var x = origin.X + row.ActualWidth + 10;
                if (x > maxX) x = origin.X - width - 10;
                x = Math.Clamp(x, 4, maxX);
                var y = Math.Clamp(origin.Y, 4, Math.Max(4, HoverLayer.ActualHeight - height - 4));
                Canvas.SetLeft(HoverPreview, x);
                Canvas.SetTop(HoverPreview, y);
            }
            catch (Exception ex)
            {
                AppLog.Write("悬停预览失败: " + ex.Message);
                HideHoverPreview();
            }
        }


        private void HideHoverPreview()
        {
            _hoverTimer?.Stop();
            _hoverGame = null;
            _hoverRow = null;
            HoverPreview.Visibility = Visibility.Collapsed;
        }


        /// <summary>矮窗口把详情面板的内边距与底部说明收掉，让游戏名留在首屏。</summary>
        private void ApplyDensity(double height)
        {
            if (height <= 0) return;
            var shortHeight = height < 520;
            if (_short == shortHeight) return;
            _short = shortHeight;

            DetailPanel.Padding = shortHeight ? new Thickness(16, 12, 16, 12) : new Thickness(24, 20, 24, 20);
            DetailBackButton.Margin = shortHeight ? new Thickness(0, 0, 0, 4) : new Thickness(0, 0, 0, 10);
            DetailFooterHint.Visibility = shortHeight ? Visibility.Collapsed : Visibility.Visible;
        }


        /// <summary>宽窗口左列表右详情；窄窗口选中后整页显示详情，并可返回列表。</summary>
        private void ApplyWidth(bool narrow)
        {
            _narrow = narrow;
            Grid.SetColumnSpan(LibraryCard, narrow ? 2 : 1);
            Grid.SetRow(LibraryCard, 0);
            Grid.SetColumn(LibraryCard, 0);
            LibraryColumn.Width = narrow
                ? new GridLength(1, GridUnitType.Star)
                : new GridLength(340);
            LibraryRow.Height = new GridLength(1, GridUnitType.Star);

            Grid.SetRow(DetailPanel, 0);
            Grid.SetColumn(DetailPanel, narrow ? 0 : 1);
            Grid.SetColumnSpan(DetailPanel, narrow ? 2 : 1);
            DetailRow.Height = new GridLength(0);
            UpdateNarrowVisibility();
        }


        private void UpdateNarrowVisibility()
        {
            var showDetail = _narrow && _selected is not null;
            LibraryCard.Visibility = showDetail ? Visibility.Collapsed : Visibility.Visible;
            DetailPanel.Visibility = !_narrow || showDetail ? Visibility.Visible : Visibility.Collapsed;
            DetailBackButton.Visibility = showDetail ? Visibility.Visible : Visibility.Collapsed;
        }

}
