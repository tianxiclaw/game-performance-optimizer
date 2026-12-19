using System.Collections.ObjectModel;
using System.Text.Json;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using GamePerfCenter.Core.Models;
using GamePerfCenter.Helpers;
using GamePerfCenter.Models;
using GamePerfCenter.Services;

namespace GamePerfCenter.Pages;

/// <summary>优化项行右键菜单与命中测试。</summary>
public sealed partial class ItemsPage
{

        private ItemInfo? _contextItem;

        private MenuFlyout? _rowMenu;


        /// <summary>右键菜单复用行内操作，避免为每个功能再开一个入口。</summary>
        private void Row_RightTapped(object sender, RightTappedRoutedEventArgs e)
        {
            var row = sender as FrameworkElement;
            var item = row?.DataContext as ItemInfo;
            if (item is null && FindRowContainer(e.OriginalSource as DependencyObject) is { } container)
                item = ItemsList.ItemFromContainer(container) as ItemInfo;
            if (row is null || item is null) return;
            _contextItem = item;
            _rowMenu ??= BuildRowMenu();
            // 菜单是复用的，每次打开按当前语言刷新文案，切换语言后不会留旧文本。
            if (_rowMenu.Items[0] is MenuFlyoutItem expand)
                expand.Text = Localization.T(item.IsExpanded ? "收起详情" : "查看详情");
            if (_rowMenu.Items[1] is MenuFlyoutItem apply)
                apply.Text = Localization.T("应用此项");
            if (_rowMenu.Items[3] is MenuFlyoutItem copy)
                copy.Text = Localization.T("复制 ID");
            _rowMenu.ShowAt(row, new FlyoutShowOptions { Position = e.GetPosition(row) });
            e.Handled = true;
        }


        private MenuFlyout BuildRowMenu()
        {
            var expand = new MenuFlyoutItem { Text = Localization.T("查看详情"), Icon = new FontIcon { Glyph = "\uE70D" } };
            expand.Click += (_, _) => { if (_contextItem is { } item) ToggleExpanded(item); };

            var apply = new MenuFlyoutItem { Text = Localization.T("应用此项"), Icon = new FontIcon { Glyph = "\uE768" } };
            apply.Click += (_, _) => { if (_contextItem is { } item) _ = ApplyItemAsync(item); };

            var copy = new MenuFlyoutItem { Text = Localization.T("复制 ID") };
            copy.Click += (_, _) => { if (_contextItem is { } item) CopyItemId(item); };

            var menu = new MenuFlyout();
            menu.Items.Add(expand);
            menu.Items.Add(apply);
            menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(copy);
            return menu;
        }


        /// <summary>按钮、勾选框与已展开的详情区域不参与整行展开。</summary>
        private static bool IsInteractiveSource(DependencyObject? source)
        {
            for (var i = 0; i < 12 && source is not null; i++)
            {
                if (source is Button or CheckBox or TextBox) return true;
                if (source is FrameworkElement { Tag: "ItemDetail" }) return true;
                source = VisualTreeHelper.GetParent(source);
            }
            return false;
        }


        /// <summary>从命中的子元素向上找所属行容器，不依赖 DataContext 是否传播。</summary>
        private static ListViewItem? FindRowContainer(DependencyObject? source)
        {
            for (var i = 0; i < 16 && source is not null; i++)
            {
                if (source is ListViewItem item) return item;
                source = VisualTreeHelper.GetParent(source);
            }
            return null;
        }


        private static T? FindDescendant<T>(DependencyObject root, Func<T, bool>? match = null)
            where T : DependencyObject
        {
            var count = VisualTreeHelper.GetChildrenCount(root);
            for (var i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is T typed && (match is null || match(typed))) return typed;
                var found = FindDescendant(child, match);
                if (found is not null) return found;
            }
            return null;
        }

}
