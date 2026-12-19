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

/// <summary>游戏库动作：图标、方案编辑、启动与添加移除。</summary>
public sealed partial class GamesPage
{


        /// <summary>
        /// 图标按每台机器上的 exe 路径逐个读取，不依赖预置清单；
        /// 读取失败的项保持首字母，也不会因为一次失败反复访问同一路径。
        /// </summary>
        private async Task LoadIconsAsync()
        {
            foreach (var game in _all)
            {
                if (game.IconLoaded || string.IsNullOrWhiteSpace(game.Exe)) continue;
                var icon = await GameIconService.GetAsync(game.Exe);
                game.ApplyIcon(icon);
            }
        }


        private void ApplyDetailIcon(GameInfo game)
        {
            DetailIcon.Source = game.Icon;
            DetailIcon.Visibility = game.HasIcon ? Visibility.Visible : Visibility.Collapsed;
            DetailMonogram.Visibility = game.HasIcon ? Visibility.Collapsed : Visibility.Visible;
            DetailMonogram.Text = game.Initial;
            if (!game.IconLoaded && !string.IsNullOrWhiteSpace(game.Exe)) _ = LoadDetailIconAsync(game);
        }


        private async Task LoadDetailIconAsync(GameInfo game)
        {
            var icon = await GameIconService.GetAsync(game.Exe);
            game.ApplyIcon(icon);
            if (!ReferenceEquals(_selected, game)) return;
            DetailIcon.Source = icon;
            DetailIcon.Visibility = icon is null ? Visibility.Collapsed : Visibility.Visible;
            DetailMonogram.Visibility = icon is null ? Visibility.Visible : Visibility.Collapsed;
        }


        private void ApplyHoverIcon(GameInfo game)
        {
            HoverIcon.Source = game.Icon;
            HoverIcon.Visibility = game.HasIcon ? Visibility.Visible : Visibility.Collapsed;
            HoverInitial.Visibility = game.HasIcon ? Visibility.Collapsed : Visibility.Visible;
            HoverInitial.Text = game.Initial;
            if (!game.IconLoaded && !string.IsNullOrWhiteSpace(game.Exe)) _ = LoadHoverIconAsync(game);
        }


        private async Task LoadHoverIconAsync(GameInfo game)
        {
            var icon = await GameIconService.GetAsync(game.Exe);
            game.ApplyIcon(icon);
            if (!ReferenceEquals(_hoverGame, game) || HoverPreview.Visibility != Visibility.Visible) return;
            HoverIcon.Source = icon;
            HoverIcon.Visibility = icon is null ? Visibility.Collapsed : Visibility.Visible;
            HoverInitial.Visibility = icon is null ? Visibility.Visible : Visibility.Collapsed;
        }


        private async Task EditProfileAsync(GameInfo game)
        {
            var path = new TextBlock
            {
                Text = game.Exe ?? "",
                FontSize = 11,
                Opacity = 0.62,
                TextWrapping = TextWrapping.Wrap,
                MaxLines = 2,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            var state = new TextBlock
            {
                Text = game.Profile?.HasSaved == true
                    ? Localization.F("当前方案：{0}", game.ProfileText)
                    : Localization.T("尚未保存方案，当前使用默认启动策略。"),
                FontSize = 12,
                Opacity = 0.72,
                TextWrapping = TextWrapping.Wrap
            };

            var priority = new ComboBox { MinHeight = 34, HorizontalAlignment = HorizontalAlignment.Stretch };
            priority.Items.Add(Localization.T("默认（不调整）"));
            priority.Items.Add(Localization.T("高于正常"));
            priority.Items.Add(Localization.T("高"));
            priority.SelectedIndex = (game.Profile?.Priority) switch
            {
                "High" => 2,
                "AboveNormal" => 1,
                _ => 0
            };

            var affinity = new ComboBox { MinHeight = 34, HorizontalAlignment = HorizontalAlignment.Stretch };
            affinity.Items.Add(Localization.T("全部核心"));
            affinity.Items.Add(Localization.T("仅物理核心（每核保留 1 线程）"));
            affinity.SelectedIndex = game.Profile?.Affinity == "Physical" ? 1 : 0;

            var affinityHint = new TextBlock
            {
                FontSize = 11,
                Opacity = 0.55,
                TextWrapping = TextWrapping.Wrap,
                Visibility = Visibility.Collapsed
            };
            void UpdateAffinityHint()
            {
                if (affinity.SelectedIndex != 1)
                {
                    affinityHint.Visibility = Visibility.Collapsed;
                    return;
                }
                affinityHint.Text = CpuTopology.HasSmt
                    ? Localization.F("本机 {0} 核 {1} 线程：每个物理核心只保留一个线程。可能改善调度，也可能降低多线程性能。",
                        CpuTopology.PhysicalCores, CpuTopology.LogicalProcessors)
                    : Localization.F("本机 {0} 核 {1} 线程，没有超线程；此选项不会改变核心数量，建议保持“全部核心”。",
                        CpuTopology.PhysicalCores, CpuTopology.LogicalProcessors);
                affinityHint.Visibility = Visibility.Visible;
            }
            affinity.SelectionChanged += (_, _) => UpdateAffinityHint();
            UpdateAffinityHint();

            var fsOff = new CheckBox { Content = Localization.T("请求全屏独占（禁用全屏优化）"), IsChecked = game.Profile?.FsOff ?? false };
            var gpuHigh = new CheckBox { Content = Localization.T("为该游戏指定高性能 GPU"), IsChecked = game.Profile?.GpuHigh ?? false };
            var admin = new CheckBox { Content = Localization.T("以管理员身份启动"), IsChecked = game.Profile?.RunAsAdmin ?? false };
            var args = new TextBox { PlaceholderText = Localization.T("额外启动参数（可选）"), Text = game.Profile?.Args ?? "", MinHeight = 34 };

            var panel = new StackPanel { Spacing = 8, MinWidth = 420 };
            panel.Children.Add(path);
            panel.Children.Add(state);
            panel.Children.Add(new TextBlock { Text = Localization.T("CPU 优先级"), FontSize = 12, Opacity = 0.72 });
            panel.Children.Add(priority);
            panel.Children.Add(new TextBlock { Text = Localization.T("CPU 亲和性"), FontSize = 12, Opacity = 0.72 });
            panel.Children.Add(affinity);
            panel.Children.Add(affinityHint);
            panel.Children.Add(fsOff);
            panel.Children.Add(gpuHigh);
            panel.Children.Add(admin);
            panel.Children.Add(new TextBlock { Text = Localization.T("启动参数"), FontSize = 12, Opacity = 0.72 });
            panel.Children.Add(args);
            panel.Children.Add(new TextBlock
            {
                Text = Localization.T("方案仅对该游戏生效，可随时在“应用/还原”中恢复系统原值。"),
                FontSize = 11,
                Opacity = 0.55,
                TextWrapping = TextWrapping.Wrap
            });

            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = Localization.F("启动方案 · {0}",
                    string.IsNullOrWhiteSpace(game.Name) ? Localization.T("游戏") : game.Name),
                PrimaryButtonText = Localization.T("保存方案"),
                SecondaryButtonText = Localization.T("保存并应用"),
                CloseButtonText = Localization.T("取消"),
                DefaultButton = ContentDialogButton.Primary
            };

            var body = new StackPanel { Spacing = 8 };
            body.Children.Add(new ScrollViewer
            {
                Content = panel,
                MaxHeight = 340,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            });

            var removeRequested = false;
            if (game.Manual)
            {
                var remove = new Button
                {
                    Content = Localization.T("从游戏库移除"),
                    HorizontalAlignment = HorizontalAlignment.Stretch
                };
                // 只关闭当前弹窗。确认框要等 ShowAsync 返回后再弹，
                // 否则 WinUI 会报 “Only a single ContentDialog can be open at any time”。
                remove.Click += (_, _) =>
                {
                    removeRequested = true;
                    dialog.Hide();
                };
                // 放在滚动区外面，保证始终可见、可点击。
                body.Children.Add(remove);
            }
            dialog.Content = body;

            var result = await dialog.ShowAsync();
            if (removeRequested)
            {
                await RemoveManualGame(game);
                return;
            }
            if (result == ContentDialogResult.None) return;

            var profile = new GameProfile
            {
                Priority = priority.SelectedIndex switch { 1 => "AboveNormal", 2 => "High", _ => "Normal" },
                Affinity = affinity.SelectedIndex == 1 ? "Physical" : "All",
                FsOff = fsOff.IsChecked == true,
                GpuHigh = gpuHigh.IsChecked == true,
                RunAsAdmin = admin.IsChecked == true,
                Args = args.Text ?? "",
                HasSaved = true
            };

            try
            {
                App.Services.State.SetStatus("正在保存游戏方案...");
                await App.Services.Commands.SaveGameProfileAsync(game.Exe ?? "", profile);
                var applied = false;
                if (result == ContentDialogResult.Secondary)
                {
                    var appliedResult = await App.Services.Commands.ApplyGameProfileAsync(game.Exe ?? "", profile);
                    applied = !appliedResult.TryGetProperty("Ok", out var okEl) || okEl.ValueKind != JsonValueKind.False;
                }
                ShowInfo("方案已保存", applied
                    ? Localization.F("{0} 的方案已保存并应用到系统。", game.Name)
                    : Localization.F("{0} 的方案已保存，点击“启动”时自动生效。", game.Name),
                    InfoBarSeverity.Success);
                await LoadAsync(false);
            }
            catch (Exception ex)
            {
                ShowInfo("保存方案失败", ex.Message, InfoBarSeverity.Error);
            }
            finally
            {
                App.Services.State.SetStatus("就绪");
            }
        }


        private async void Start_Click(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is GameInfo game) await LaunchGameAsync(game);
        }


        private async Task LaunchGameAsync(GameInfo game)
        {
            try
            {
                App.Services.State.SetStatus("正在启动游戏...");
                var result = await App.Services.Commands.StartGameAsync(game.Exe ?? "", game.Profile);
                var ok = !result.TryGetProperty("Ok", out var okEl) || okEl.ValueKind != JsonValueKind.False;
                var message = result.TryGetProperty("Message", out var msg) ? msg.ToString() : "";
                ShowInfo(ok ? "已启动" : "启动失败",
                    string.IsNullOrEmpty(message)
                        ? Localization.F("{0} 已交给系统启动。", game.Name)
                        : message,
                    ok ? InfoBarSeverity.Success : InfoBarSeverity.Error);
            }
            catch (Exception ex)
            {
                ShowInfo("启动失败", ex.Message, InfoBarSeverity.Error);
            }
            finally
            {
                App.Services.State.SetStatus("就绪");
            }
        }


        private async void AddGame_Click(object sender, RoutedEventArgs e)
        {
            var nameBox = new TextBox { PlaceholderText = Localization.T("游戏名称（可留空，自动使用文件名）"), MinHeight = 36 };
            var exeBox = new TextBox { PlaceholderText = Localization.T(@"例如 D:\Games\MyGame\MyGame.exe"), MinHeight = 36 };
            var browse = new Button { Content = Localization.T("浏览 exe..."), HorizontalAlignment = HorizontalAlignment.Left };
            var error = new TextBlock
            {
                Foreground = new SolidColorBrush(Colors.OrangeRed),
                TextWrapping = TextWrapping.Wrap,
                Visibility = Visibility.Collapsed,
                FontSize = 12
            };

            void SetError(string text)
            {
                error.Text = text;
                error.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
            }

            browse.Click += async (_, _) =>
            {
                try
                {
                    var picked = await PickExeAsync();
                    if (string.IsNullOrEmpty(picked)) return;
                    exeBox.Text = picked;
                    if (string.IsNullOrWhiteSpace(nameBox.Text))
                        nameBox.Text = Path.GetFileNameWithoutExtension(picked);
                    SetError("");
                }
                catch (Exception ex)
                {
                    SetError(Localization.F("无法打开文件对话框：{0}\n可以手动粘贴完整路径。", ex.Message));
                }
            };

            var panel = new StackPanel { Spacing = 10, MinWidth = 420 };
            panel.Children.Add(new TextBlock { Text = Localization.T("名称"), FontSize = 12, Opacity = 0.72 });
            panel.Children.Add(nameBox);
            panel.Children.Add(new TextBlock { Text = Localization.T("可执行文件"), FontSize = 12, Opacity = 0.72 });
            panel.Children.Add(exeBox);
            panel.Children.Add(browse);
            panel.Children.Add(new TextBlock
            {
                Text = Localization.T("Steam / Epic / WeGame 游戏会自动扫描，无需手动添加。"),
                FontSize = 12,
                Opacity = 0.62,
                TextWrapping = TextWrapping.Wrap
            });
            panel.Children.Add(error);

            var added = false;
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = Localization.T("手动添加游戏"),
                Content = new ScrollViewer
                {
                    Content = panel,
                    MaxHeight = 320,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto
                },
                PrimaryButtonText = Localization.T("添加"),
                CloseButtonText = Localization.T("取消"),
                DefaultButton = ContentDialogButton.Primary
            };

            dialog.PrimaryButtonClick += async (_, args) =>
            {
                var deferral = args.GetDeferral();
                try
                {
                    SetError("");
                    var exe = exeBox.Text?.Trim().Trim('"') ?? "";
                    if (string.IsNullOrEmpty(exe))
                    {
                        args.Cancel = true;
                        SetError(Localization.T("请填写或选择游戏 exe 路径。"));
                        return;
                    }
                    if (!File.Exists(exe))
                    {
                        args.Cancel = true;
                        SetError(Localization.F("找不到文件：{0}\n如果游戏位于映射网络驱动器，请改用完整的 UNC 路径。", exe));
                        return;
                    }

                    var name = nameBox.Text?.Trim() ?? "";
                    if (string.IsNullOrEmpty(name)) name = Path.GetFileNameWithoutExtension(exe);
                    await App.Services.Commands.AddGameAsync(name, exe);
                    added = true;
                }
                catch (Exception ex)
                {
                    args.Cancel = true;
                    SetError(Localization.F("添加失败：{0}", ex.Message));
                }
                finally
                {
                    deferral.Complete();
                }
            };

            await dialog.ShowAsync();
            if (!added) return;

            ShowInfo("已添加", "游戏已加入游戏库，可以点击“编辑”保存专属启动方案。", InfoBarSeverity.Success);
            await LoadAsync(false);
        }


        private async Task RemoveManualGame(GameInfo game)
        {
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = Localization.T("从游戏库移除"),
                Content = new TextBlock
                {
                    Text = Localization.F("仅移除“{0}”的库条目与启动方案，不会删除游戏文件。\n\n确定继续吗？", game.Name),
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 22
                },
                PrimaryButtonText = Localization.T("移除"),
                CloseButtonText = Localization.T("取消"),
                DefaultButton = ContentDialogButton.Close
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

            try
            {
                await App.Services.Commands.RemoveManualGameAsync(game.Exe ?? "");
                _selected = null;
                ShowInfo("已移除", Localization.F("{0} 已从游戏库移除。", game.Name), InfoBarSeverity.Success);
                await LoadAsync(false);
            }
            catch (Exception ex)
            {
                ShowInfo("移除失败", ex.Message, InfoBarSeverity.Error);
            }
        }


        private async Task<string?> PickExeAsync()
        {
            if (App.MainWindow is null) return null;
            var picker = new FileOpenPicker(App.MainWindow.AppWindow.Id)
            {
                SuggestedStartLocation = PickerLocationId.ComputerFolder,
                CommitButtonText = Localization.T("选择")
            };
            picker.FileTypeFilter.Add(".exe");
            var result = await picker.PickSingleFileAsync();
            return result?.Path;
        }


        private void ShowInfo(string title, string message, InfoBarSeverity severity)
            => InfoBarPresenter.Show(PageInfo,
                Localization.T(title), Localization.T(message), severity);


        public void OnThemeChanged() { }

}
