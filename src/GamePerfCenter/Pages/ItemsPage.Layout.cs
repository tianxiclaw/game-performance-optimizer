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

/// <summary>优化项页布局：按窗口宽度在一行与两行之间切换。</summary>
public sealed partial class ItemsPage
{

        /// <summary>
        /// 窄窗口把筛选条折成两行，保证搜索框不会被下拉框挤成 0 宽；
        /// 矮窗口收紧内外边距并隐藏重复的状态计数，把高度留给列表本身。
        /// </summary>
        private void ApplyDensity(double width, double height)
        {
            if (width <= 0 || height <= 0) return;

            var twoRow = width < 780;
            if (_twoRow != twoRow)
            {
                _twoRow = twoRow;
                if (twoRow)
                {
                    Grid.SetRow(SearchBox, 0);
                    Grid.SetColumn(SearchBox, 0);
                    Grid.SetColumnSpan(SearchBox, 4);

                    Grid.SetRow(CategoryBox, 1);
                    Grid.SetColumn(CategoryBox, 0);
                    Grid.SetRow(RiskBox, 1);
                    Grid.SetColumn(RiskBox, 1);
                    Grid.SetRow(ProfileGroup, 1);
                    Grid.SetColumn(ProfileGroup, 2);

                    CategoryBox.Margin = new Thickness(0, 8, 0, 0);
                    RiskBox.Margin = new Thickness(0, 8, 0, 0);
                    ProfileGroup.Margin = new Thickness(0, 8, 0, 0);

                    Grid.SetRow(StatusRow, 2);

                    FilterGrid.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
                    FilterGrid.ColumnDefinitions[1].Width = new GridLength(1, GridUnitType.Star);
                    FilterGrid.ColumnDefinitions[2].Width = new GridLength(1.2, GridUnitType.Star);

                    CategoryBox.MinWidth = 0;
                    RiskBox.MinWidth = 0;
                    ProfileBox.MinWidth = 0;
                }
                else
                {
                    Grid.SetRow(SearchBox, 0);
                    Grid.SetColumn(SearchBox, 0);
                    Grid.SetColumnSpan(SearchBox, 1);

                    Grid.SetRow(CategoryBox, 0);
                    Grid.SetColumn(CategoryBox, 1);
                    Grid.SetRow(RiskBox, 0);
                    Grid.SetColumn(RiskBox, 2);
                    Grid.SetRow(ProfileGroup, 0);
                    Grid.SetColumn(ProfileGroup, 3);

                    CategoryBox.Margin = new Thickness(0);
                    RiskBox.Margin = new Thickness(0);
                    ProfileGroup.Margin = new Thickness(0);

                    Grid.SetRow(StatusRow, 1);

                    FilterGrid.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
                    FilterGrid.ColumnDefinitions[1].Width = GridLength.Auto;
                    FilterGrid.ColumnDefinitions[2].Width = GridLength.Auto;

                    CategoryBox.MinWidth = 132;
                    RiskBox.MinWidth = 120;
                    ProfileBox.MinWidth = 128;
                }
            }

            var shortHeight = height < 520;
            if (_short == shortHeight) return;
            _short = shortHeight;

            RootGrid.Padding = shortHeight ? new Thickness(14, 10, 14, 10) : new Thickness(24, 18, 24, 18);
            RootGrid.RowSpacing = shortHeight ? 6 : 10;

            FilterPanel.Padding = shortHeight ? new Thickness(12, 8, 12, 8) : new Thickness(14, 12, 14, 12);
            StatusRow.Visibility = shortHeight ? Visibility.Collapsed : Visibility.Visible;

            ListPanel.Padding = shortHeight ? new Thickness(12, 8, 12, 4) : new Thickness(14, 10, 14, 6);
            ActionPanel.Padding = shortHeight ? new Thickness(12, 6, 12, 6) : new Thickness(14, 10, 14, 10);
            ActionHint.Visibility = shortHeight ? Visibility.Collapsed : Visibility.Visible;
        }

}
