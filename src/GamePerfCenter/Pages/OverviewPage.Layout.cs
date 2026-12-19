using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using GamePerfCenter.Core.Models;
using GamePerfCenter.Core.Services;
using GamePerfCenter.Models;
using GamePerfCenter.Services;
using GamePerfCenter.Helpers;

namespace GamePerfCenter.Pages;

/// <summary>概览页布局：按窗口宽度在宽屏三列、中等两列、窄屏纵向之间切换。</summary>
public sealed partial class OverviewPage
{

        /// <summary>宽屏三列、中等两列、窄屏纵向堆叠；实时资源卡始终整行铺开。</summary>
        private void ApplyLayout()
        {
            var width = ActualWidth;
            if (width < 720) ApplyStacked();
            else if (width < 1180) ApplyTwoColumn();
            else ApplyThreeColumn();
        }


        private void ApplyTwoColumn()
        {
            HeroGrid.ColumnDefinitions[0].Width = new GridLength(320);
            HeroGrid.ColumnDefinitions[1].Width = new GridLength(1, GridUnitType.Star);
            HeroGrid.ColumnDefinitions[2].Width = new GridLength(0);
            HeroGrid.RowSpacing = 16;
            // 零宽的第三列仍会占一份列间距，右边缘会短 16px；改用外边距保证与其它卡片齐平。
            HeroGrid.ColumnSpacing = 0;
            HardwareCard.Margin = new Thickness(0);
            StatusCard.Margin = new Thickness(16, 0, 0, 0);
            ResourceCard.Margin = new Thickness(0);

            Grid.SetRow(HardwareCard, 0);
            Grid.SetColumn(HardwareCard, 0);
            Grid.SetColumnSpan(HardwareCard, 1);

            Grid.SetRow(StatusCard, 0);
            Grid.SetColumn(StatusCard, 1);
            Grid.SetColumnSpan(StatusCard, 1);

            Grid.SetRow(ResourceCard, 1);
            Grid.SetColumn(ResourceCard, 0);
            Grid.SetColumnSpan(ResourceCard, 2);

            ApplyGaugeStrip();
            ApplyBottomTwoColumn();
        }


        /// <summary>窗口窄到状态卡放不下一行标题时改为纵向堆叠，避免中文被拆成孤字。</summary>
        private void ApplyStacked()
        {
            HeroGrid.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
            HeroGrid.ColumnDefinitions[1].Width = new GridLength(0);
            HeroGrid.ColumnDefinitions[2].Width = new GridLength(0);
            HeroGrid.ColumnSpacing = 0;
            HeroGrid.RowSpacing = 16;
            HardwareCard.Margin = new Thickness(0);
            StatusCard.Margin = new Thickness(0);
            ResourceCard.Margin = new Thickness(0);

            PlaceCard(HardwareCard, 0);
            PlaceCard(StatusCard, 1);
            PlaceCard(ResourceCard, 2);

            ApplyGaugeStrip();
            ApplyBottomStacked();
        }


        private void ApplyThreeColumn()
        {
            HeroGrid.ColumnDefinitions[0].Width = new GridLength(300);
            HeroGrid.ColumnDefinitions[1].Width = new GridLength(1, GridUnitType.Star);
            HeroGrid.ColumnDefinitions[2].Width = new GridLength(290);
            HeroGrid.ColumnSpacing = 16;
            // 宽屏只用第 0 行；空行间距会白白撑高整块，所以关掉。
            HeroGrid.RowSpacing = 0;
            HardwareCard.Margin = new Thickness(0);
            StatusCard.Margin = new Thickness(0);
            ResourceCard.Margin = new Thickness(0);

            Grid.SetRow(HardwareCard, 0);
            Grid.SetColumn(HardwareCard, 0);
            Grid.SetColumnSpan(HardwareCard, 1);
            Grid.SetRow(StatusCard, 0);
            Grid.SetColumn(StatusCard, 1);
            Grid.SetColumnSpan(StatusCard, 1);
            Grid.SetRow(ResourceCard, 0);
            Grid.SetColumn(ResourceCard, 2);
            Grid.SetColumnSpan(ResourceCard, 1);

            GaugeGrid.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
            GaugeGrid.ColumnDefinitions[1].Width = new GridLength(0);
            GaugeGrid.ColumnDefinitions[2].Width = new GridLength(0);
            GaugeGrid.ColumnDefinitions[3].Width = new GridLength(0);
            // 零宽列之间仍会算列间距，宽屏必须清零，否则卡片右侧被白白吃掉宽度。
            GaugeGrid.ColumnSpacing = 0;
            GaugeGrid.RowDefinitions[1].Height = GridLength.Auto;
            GaugeGrid.RowDefinitions[2].Height = GridLength.Auto;
            GaugeGrid.RowDefinitions[3].Height = GridLength.Auto;
            PlaceGauge(CpuGauge, 0, 0);
            PlaceGauge(GpuGauge, 1, 0);
            PlaceGauge(RamGauge, 2, 0);
            PlaceGauge(NetGauge, 3, 0);
            SetGaugeGaps(16);
            ApplyBottomThreeColumn();
        }


        private static void PlaceCard(FrameworkElement card, int row)
        {
            Grid.SetRow(card, row);
            Grid.SetColumn(card, 0);
            Grid.SetColumnSpan(card, 3);
        }


        /// <summary>资源卡整行铺开，四项改为并排四列，保持与宽屏一致的读数距离。</summary>
        private void ApplyGaugeStrip()
        {
            for (var i = 0; i < 4; i++)
                GaugeGrid.ColumnDefinitions[i].Width = new GridLength(1, GridUnitType.Star);
            GaugeGrid.ColumnSpacing = 24;
            GaugeGrid.RowDefinitions[1].Height = new GridLength(0);
            GaugeGrid.RowDefinitions[2].Height = new GridLength(0);
            GaugeGrid.RowDefinitions[3].Height = new GridLength(0);
            PlaceGauge(CpuGauge, 0, 0);
            PlaceGauge(GpuGauge, 0, 1);
            PlaceGauge(RamGauge, 0, 2);
            PlaceGauge(NetGauge, 0, 3);
            SetGaugeGaps(0);
        }


        /// <summary>宽屏四项上下排列，需要行间留白；窄屏并排时不再加底部外边距。</summary>
        private void SetGaugeGaps(double gap)
        {
            CpuGauge.Margin = new Thickness(0, 0, 0, gap);
            GpuGauge.Margin = new Thickness(0, 0, 0, gap);
            RamGauge.Margin = new Thickness(0, 0, 0, gap);
        }


        private static void PlaceGauge(FrameworkElement gauge, int row, int column)
        {
            Grid.SetRow(gauge, row);
            Grid.SetColumn(gauge, column);
            Grid.SetColumnSpan(gauge, 1);
        }


        /// <summary>宽屏底部三卡并排：上次优化、性能模式守护、安全与存储。</summary>
        private void ApplyBottomThreeColumn()
        {
            for (var i = 0; i < 3; i++)
                BottomGrid.ColumnDefinitions[i].Width = new GridLength(1, GridUnitType.Star);
            BottomGrid.ColumnSpacing = 14;
            BottomGrid.RowSpacing = 0;
            LastApplyCard.Margin = new Thickness(0);
            PlaceBottom(LastApplyCard, 0, 0, 1);
            PlaceBottom(GuardCard, 0, 1, 1);
            PlaceBottom(SecurityCard, 0, 2, 1);
        }


        /// <summary>中等宽度两列：守护与上次优化并排，安全卡整行放到下一行。</summary>
        private void ApplyBottomTwoColumn()
        {
            BottomGrid.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
            BottomGrid.ColumnDefinitions[1].Width = new GridLength(1, GridUnitType.Star);
            BottomGrid.ColumnDefinitions[2].Width = new GridLength(0);
            // 第三列宽度为 0，但列间距仍会占位；改用外边距保持卡片等宽。
            BottomGrid.ColumnSpacing = 0;
            BottomGrid.RowSpacing = 14;
            LastApplyCard.Margin = new Thickness(0, 0, 14, 0);
            PlaceBottom(LastApplyCard, 0, 0, 1);
            PlaceBottom(GuardCard, 0, 1, 1);
            PlaceBottom(SecurityCard, 1, 0, 2);
        }


        /// <summary>窄窗口底部三卡纵向堆叠。</summary>
        private void ApplyBottomStacked()
        {
            BottomGrid.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
            BottomGrid.ColumnDefinitions[1].Width = new GridLength(0);
            BottomGrid.ColumnDefinitions[2].Width = new GridLength(0);
            BottomGrid.ColumnSpacing = 0;
            BottomGrid.RowSpacing = 14;
            LastApplyCard.Margin = new Thickness(0);
            PlaceBottom(LastApplyCard, 0, 0, 3);
            PlaceBottom(GuardCard, 1, 0, 3);
            PlaceBottom(SecurityCard, 2, 0, 3);
        }


        private static void PlaceBottom(FrameworkElement card, int row, int column, int columnSpan)
        {
            Grid.SetRow(card, row);
            Grid.SetColumn(card, column);
            Grid.SetColumnSpan(card, columnSpan);
        }

}
