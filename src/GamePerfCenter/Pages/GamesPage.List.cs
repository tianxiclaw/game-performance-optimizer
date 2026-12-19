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

/// <summary>游戏库列表：加载、筛选、选中与详情面板。</summary>
public sealed partial class GamesPage
{

        private void DetailBack_Click(object sender, RoutedEventArgs e)
        {
            _selected = null;
            _syncingSelection = true;
            GameList.SelectedItem = null;
            _syncingSelection = false;
            UpdateDetail(null);
            UpdateNarrowVisibility();
        }


        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (_loaded) return;
            _loaded = true;
            await LoadAsync(false);
        }


        private async Task LoadAsync(bool force)
        {
            var keepExe = _selected?.Exe;
            _loading = true;
            ApplyFilter();
            try
            {
                App.Services.State.SetStatus(force ? "正在扫描游戏库..." : "正在读取游戏库...");
                var games = await App.Services.Commands.GetGamesAsync(force);
                _all.Clear();
                _all.AddRange(games);
                InitFilters();
                _loading = false;
                ApplyFilter(keepExe);
                _ = LoadIconsAsync();
            }
            catch (Exception ex)
            {
                _loading = false;
                ApplyFilter(keepExe);
                ShowInfo("读取游戏库失败", ex.Message, InfoBarSeverity.Error);
            }
            finally
            {
                App.Services.State.SetStatus("就绪");
            }
        }


        /// <summary>来源筛选项按当前库动态生成；方案状态是固定三档。</summary>
        private void InitFilters()
        {
            _loadingFilters = true;
            try
            {
                var keepSource = (SourceBox.SelectedItem as ComboBoxItem)?.Tag as string;
                var keepProfile = (ProfileFilterBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "all";

                SourceBox.Items.Clear();
                SourceBox.Items.Add(new ComboBoxItem { Content = Localization.T("全部来源"), Tag = null });
                foreach (var label in _all.Select(g => g.SourceText)
                             .Where(s => !string.IsNullOrWhiteSpace(s))
                             .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s))
                    SourceBox.Items.Add(new ComboBoxItem { Content = label, Tag = label });
                SourceBox.SelectedIndex = 0;
                if (keepSource is not null)
                {
                    for (var i = 1; i < SourceBox.Items.Count; i++)
                    {
                        if (SourceBox.Items[i] is ComboBoxItem { Tag: string tag } &&
                            string.Equals(tag, keepSource, StringComparison.OrdinalIgnoreCase))
                        {
                            SourceBox.SelectedIndex = i;
                            break;
                        }
                    }
                }

                if (ProfileFilterBox.Items.Count == 0)
                {
                    ProfileFilterBox.Items.Add(new ComboBoxItem { Content = Localization.T("全部游戏"), Tag = "all" });
                    ProfileFilterBox.Items.Add(new ComboBoxItem { Content = Localization.T("已有方案"), Tag = "saved" });
                    ProfileFilterBox.Items.Add(new ComboBoxItem { Content = Localization.T("未配置方案"), Tag = "none" });
                }
                ProfileFilterBox.SelectedIndex = 0;
                for (var i = 0; i < ProfileFilterBox.Items.Count; i++)
                {
                    if (ProfileFilterBox.Items[i] is ComboBoxItem { Tag: string tag } &&
                        string.Equals(tag, keepProfile, StringComparison.OrdinalIgnoreCase))
                    {
                        ProfileFilterBox.SelectedIndex = i;
                        break;
                    }
                }
            }
            finally
            {
                _loadingFilters = false;
            }
        }


        private void Filter_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loadingFilters) return;
            ApplyFilter();
        }


        private void ApplyFilter(string? keepExe = null)
        {
            HideHoverPreview();
            keepExe ??= _selected?.Exe;
            var keyword = SearchBox.Text?.Trim() ?? "";
            var source = (SourceBox.SelectedItem as ComboBoxItem)?.Tag as string;
            var profileFilter = (ProfileFilterBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "all";
            _view.Clear();
            foreach (var game in _all)
            {
                if (GameFiltering.Matches(game, keyword, source, profileFilter)) _view.Add(game);
            }
            CountText.Text = _loading
                ? Localization.T("正在读取...")
                : Localization.F("{0} / {1} 个游戏", _view.Count, _all.Count);
            EmptyHint.Visibility = _view.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            EmptyTitle.Text = _loading
                ? Localization.T("正在读取游戏库")
                : _all.Count == 0
                    ? Localization.T("没有检测到游戏")
                    : Localization.T("没有匹配的游戏");
            EmptyDetail.Text = _loading
                ? Localization.T("正在扫描 Steam / Epic / WeGame / Xbox 安装目录，通常需要几秒。")
                : _all.Count == 0
                    ? Localization.T("支持 Steam / Epic / WeGame / Xbox；也可以手动选择任意 exe。")
                    : Localization.T("换个关键词或筛选条件，或点“重新扫描”。");

            var target = keepExe is null
                ? null
                : _view.FirstOrDefault(g => string.Equals(g.Exe, keepExe, StringComparison.OrdinalIgnoreCase));
            var narrowNow = _narrow || (ActualWidth > 0 && ActualWidth < 920);
            if (!narrowNow) target ??= _view.FirstOrDefault();

            _syncingSelection = true;
            GameList.SelectedItem = target;
            _syncingSelection = false;
            _selected = target;
            UpdateDetail(target);
        }


        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();


        private async void Scan_Click(object sender, RoutedEventArgs e) => await LoadAsync(true);


        private void GameList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_syncingSelection) return;
            HideHoverPreview();
            _selected = GameList.SelectedItem as GameInfo;
            UpdateDetail(_selected);
        }


        private async void EditProfile_Click(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is not GameInfo game) return;
            SelectGame(game);
            await EditProfileAsync(game);
        }


        private async void Row_DoubleTapped(object sender, Microsoft.UI.Xaml.Input.DoubleTappedRoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is not GameInfo game) return;
            SelectGame(game);
            await EditProfileAsync(game);
        }


        private void SelectGame(GameInfo game)
        {
            _syncingSelection = true;
            GameList.SelectedItem = game;
            _syncingSelection = false;
            _selected = game;
            UpdateDetail(game);
        }


        private async void DetailLaunch_Click(object sender, RoutedEventArgs e)
        {
            if (_selected is { } game) await LaunchGameAsync(game);
        }


        private async void DetailEdit_Click(object sender, RoutedEventArgs e)
        {
            if (_selected is { } game) await EditProfileAsync(game);
        }


        private async void DetailRemove_Click(object sender, RoutedEventArgs e)
        {
            if (_selected is { } game) await RemoveManualGame(game);
        }


        private void DetailFolder_Click(object sender, RoutedEventArgs e)
        {
            if (_selected?.Exe is not { Length: > 0 } exe) return;
            try
            {
                FileExplorerService.Reveal(exe);
            }
            catch (Exception ex)
            {
                ShowInfo("打开目录失败", ex.Message, InfoBarSeverity.Error);
            }
        }


        /// <summary>右侧详情只做展示与动作，所有字段来自当前选中项。</summary>
        private void UpdateDetail(GameInfo? game)
        {
            var has = game is not null;
            DetailContent.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
            DetailEmpty.Visibility = has ? Visibility.Collapsed : Visibility.Visible;
            if (!has)
            {
                DetailLaunchButton.IsEnabled = false;
                DetailEditButton.IsEnabled = false;
                DetailFolderButton.IsEnabled = false;
                DetailRemoveButton.Visibility = Visibility.Collapsed;
                UpdateNarrowVisibility();
                return;
            }

            var name = string.IsNullOrWhiteSpace(game!.Name) ? Localization.T("未命名游戏") : game.Name;
            ApplyDetailIcon(game);
            DetailName.Text = name;
            DetailSource.Text = game.SourceText;
            DetailState.Text = game.StateText;
            DetailState.Foreground = ThemeResources.Get(game.Exists ? "OkBrush" : "DangerBrush");
            DetailManualPill.Visibility = game.Manual ? Visibility.Visible : Visibility.Collapsed;
            DetailPath.Text = string.IsNullOrWhiteSpace(game.Exe)
                ? Localization.T("未记录可执行文件路径")
                : game.Exe;
            DetailProfileText.Text = game.ProfileText;
            DetailProfileHint.Text = game.Profile?.HasSaved == true
                ? Localization.T("点击「编辑方案」调整 CPU 优先级、亲和性、全屏与启动参数。")
                : Localization.T("点击「编辑方案」为该游戏单独设置亲和性、优先级与启动参数。");
            DetailPriorityFact.Text = game.Profile?.Priority switch
            {
                "High" => Localization.T("高"),
                "AboveNormal" => Localization.T("高于正常"),
                _ => Localization.T("默认")
            };
            DetailAffinityFact.Text = game.Profile?.Affinity == "Physical"
                ? Localization.T("仅物理核心")
                : Localization.T("全部核心");
            DetailFsFact.Text = game.Profile?.FsOff == true ? Localization.T("开启") : Localization.T("关闭");
            DetailGpuFact.Text = game.Profile?.GpuHigh == true ? Localization.T("开启") : Localization.T("关闭");
            DetailAdminFact.Text = game.Profile?.RunAsAdmin == true ? Localization.T("开启") : Localization.T("关闭");
            DetailArgsLine.Text = string.IsNullOrWhiteSpace(game.Profile?.Args)
                ? Localization.T("启动参数：无")
                : Localization.F("启动参数：{0}", game.Profile!.Args);

            DetailLaunchButton.IsEnabled = game.Exists;
            DetailEditButton.IsEnabled = true;
            DetailFolderButton.IsEnabled = !string.IsNullOrWhiteSpace(game.Exe) && game.Exists;
            DetailRemoveButton.Visibility = game.Manual ? Visibility.Visible : Visibility.Collapsed;
            UpdateNarrowVisibility();

            // 切换到另一款游戏时给详情一次安静的重置动画；同一游戏刷新不重复播放。
            var key = game.Exe ?? game.Name;
            if (key != _detailKey)
            {
                _detailKey = key;
                Motion.FadeSlideIn(DetailContent, 10, 200);
            }
        }

}
