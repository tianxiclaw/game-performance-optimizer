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

/// <summary>优化项预设方案：载入与保存。</summary>
public sealed partial class ItemsPage
{

        private async void LoadProfile_Click(object sender, RoutedEventArgs e)
        {
            if (ProfileBox.SelectedItem is not ProfileInfo profile)
            {
                ShowInfo("请选择方案", "下拉框中没有可载入的预设方案。", InfoBarSeverity.Warning);
                return;
            }
            var ids = profile.Ids ?? new List<string>();
            foreach (var item in App.Services.State.Items)
                item.Selected = item.Id is not null && ids.Contains(item.Id);
            UpdateSelectionSummary();
            ShowInfo("方案已载入", Localization.F("已载入「{0}」，共勾选 {1} 项。",
                    profile.Name, App.Services.State.Items.Count(i => i.Selected)),
                InfoBarSeverity.Success);
            await Task.CompletedTask;
        }


        private async void SaveProfile_Click(object sender, RoutedEventArgs e)
        {
            var selected = App.Services.State.Items.Where(i => i.Selected).ToList();
            if (selected.Count == 0)
            {
                ShowInfo("没有选中项", "请先勾选要保存的优化项。", InfoBarSeverity.Warning);
                return;
            }
            var box = new TextBox { PlaceholderText = Localization.T("例如：我的竞技配置"), MinWidth = 320 };
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = Localization.T("保存自定义方案"),
                Content = box,
                PrimaryButtonText = Localization.T("保存"),
                CloseButtonText = Localization.T("取消"),
                DefaultButton = ContentDialogButton.Primary
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
            var name = box.Text?.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                ShowInfo("名称不能为空", "请输入方案名称。", InfoBarSeverity.Warning);
                return;
            }
            try
            {
                await App.Services.Commands.SaveProfileAsync(name, selected.Select(i => i.Id!));
                await LoadProfilesAsync();
                ShowInfo("方案已保存", Localization.F("「{0}」包含 {1} 项，已保存到本机 profiles.json。",
                        name, selected.Count),
                    InfoBarSeverity.Success);
            }
            catch (Exception ex)
            {
                ShowInfo("保存失败", ex.Message, InfoBarSeverity.Error);
            }
        }

}
