using GamePerfCenter.Core.Models;
using GamePerfCenter.Services;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace GamePerfCenter.Helpers;

/// <summary>变更预览对话框：两个入口共用同一份渲染，预览项直接来自 Core。</summary>
internal static class ApplyPreviewDialog
{
    public static async Task ShowAsync(XamlRoot? root, OptimizationApplyResult result)
    {
        var panel = new StackPanel { Spacing = 10 };
        if (result.Preview.Count == 0)
        {
            panel.Children.Add(new TextBlock
            {
                Text = Localization.T("所选项目均已处于推荐值，无需变更。"),
                TextWrapping = TextWrapping.Wrap
            });
        }
        else
        {
            panel.Children.Add(new TextBlock
            {
                Text = Localization.F("共 {0} 项将发生变更（预览不会写入系统）：", result.Preview.Count),
                TextWrapping = TextWrapping.Wrap,
                FontWeight = FontWeights.SemiBold
            });
            foreach (var item in result.Preview)
            {
                var row = new StackPanel { Spacing = 2, Margin = new Thickness(0, 2, 0, 6) };
                row.Children.Add(new TextBlock { Text = item.Name, FontWeight = FontWeights.SemiBold });
                row.Children.Add(new TextBlock
                {
                    Text = Localization.F(item.NeedsReboot
                            ? "当前：{0}  →  目标：{1}  · 需重启"
                            : "当前：{0}  →  目标：{1}", item.Current, item.Target),
                    Opacity = 0.78,
                    FontSize = 12.5,
                    TextWrapping = TextWrapping.Wrap
                });
                panel.Children.Add(row);
            }
        }

        await new ContentDialog
        {
            XamlRoot = root,
            Title = Localization.T("变更预览"),
            Content = new ScrollViewer
            {
                Content = panel,
                MaxHeight = 460,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            },
            CloseButtonText = Localization.T("关闭")
        }.ShowAsync();
    }
}
