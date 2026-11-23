using System.Diagnostics;
using GamePerfCenter.Core.Services;
using GamePerfCenter.Helpers;
using GamePerfCenter.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;
using Windows.ApplicationModel.DataTransfer;

namespace GamePerfCenter.Pages;

public sealed partial class SettingsPage : Page, IThemeAware
{
    private readonly PerformanceGuardService _guard = new();
    private bool _loading;
    private bool _exporting;
    private string? _lastExportDir;

    public SettingsPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Responsive.Watch(this, 900, ApplyWidth);
    }

    private void ApplyWidth(bool narrow)
    {
        if (narrow)
        {
            Grid.SetColumn(LeftColumn, 0);
            Grid.SetColumnSpan(LeftColumn, 2);
            Grid.SetRow(LeftColumn, 0);

            Grid.SetColumn(RightColumn, 0);
            Grid.SetColumnSpan(RightColumn, 2);
            Grid.SetRow(RightColumn, 1);
            RightColumn.Margin = new Thickness(0, 16, 0, 0);
        }
        else
        {
            Grid.SetColumn(LeftColumn, 0);
            Grid.SetColumnSpan(LeftColumn, 1);
            Grid.SetRow(LeftColumn, 0);

            Grid.SetColumn(RightColumn, 1);
            Grid.SetColumnSpan(RightColumn, 1);
            Grid.SetRow(RightColumn, 0);
            RightColumn.Margin = new Thickness(0);
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        LoadIntoUi();
        BaseDirText.Text = AppPaths.BaseDir;
        ConfigPathText.Text = AppPaths.SettingsPath;
        ToolTipService.SetToolTip(BaseDirText, AppPaths.BaseDir);
        ToolTipService.SetToolTip(ConfigPathText, AppPaths.SettingsPath);
        VersionText.Text = $"游戏性能优化中心 v{AppPaths.Version}";
        ElevationText.Text = Localization.T(App.RuntimeElevated
            ? "权限：管理员"
            : "权限：标准用户（只读模式，应用优化需要管理员权限）");
        EngineText.Text = DescribeEngineHost();
        RefreshGuardStatus();
        _lastExportDir = App.Services.Settings.LastExportDir;
        // 记住上次导出目录，回到本页时直接把位置说清楚；“打开导出位置”始终可点。
        if (!string.IsNullOrWhiteSpace(_lastExportDir) && Directory.Exists(_lastExportDir))
        {
            ExportStatus.Text = Localization.T("上次导出位置") + "：" + _lastExportDir;
            ToolTipService.SetToolTip(ExportStatus, _lastExportDir);
        }
    }

    /// <summary>设置页展示实际使用的引擎宿主，便于用户确认是否还在回退已弃用的 5.1。</summary>
    private static string DescribeEngineHost()
    {
        var host = GamePerfCenter.Core.Infrastructure.PowerShellHost.Executable;
        if (host is null) return Localization.T("界面框架 WinUI 3（Windows App SDK） · 未找到 PowerShell 引擎");
        var name = GamePerfCenter.Core.Infrastructure.PowerShellHost.IsPowerShell7(host)
            ? "PowerShell 7"
            : "Windows PowerShell 5.1（已弃用）";
        return Localization.T($"界面框架 WinUI 3（Windows App SDK） · 引擎 {name}");
    }

    private void RefreshGuardStatus()
    {
        var status = _guard.Detect();
        GuardStateText.Text = Localization.T(status.State switch
        {
            PerformanceGuardState.Enabled => status.Running ? "已启用 · 守护运行中" : "已启用 · 守护未运行",
            PerformanceGuardState.Disabled => "已停用 · 不会随开机启动",
            _ => "未安装"
        });

        var detail = status.LastHeartbeat is { } beat
            ? Localization.F("最近心跳：{0}", beat.ToString("yyyy/M/d HH:mm"))
            : Localization.T("暂无心跳记录");
        if (!status.ScriptPresent)
            detail += "\n" + Localization.T("缺少守护脚本，启用后会在登录时报错。");
        else if (status.State == PerformanceGuardState.Enabled && !status.Running)
            detail += "\n" + Localization.T("开机启动项仍在，但当前会话没有运行守护进程；注销或重新登录后会启动。");
        if (!string.IsNullOrWhiteSpace(status.LastLine))
            detail += "\n" + Localization.F("日志：{0}", status.LastLine);
        GuardDetailText.Text = detail;
        ToolTipService.SetToolTip(GuardDetailText, status.LogPath);

        GuardEnableButton.IsEnabled = status.State != PerformanceGuardState.Enabled;
        GuardDisableButton.IsEnabled = status.State == PerformanceGuardState.Enabled;
        GuardStopButton.IsEnabled = status.Running;
        GuardRemoveButton.IsEnabled = status.State != PerformanceGuardState.NotInstalled;
    }

    private void GuardEnable_Click(object sender, RoutedEventArgs e)
    {
        if (!_guard.Enable(out var error))
        {
            ShowInfo("启用守护失败", error, InfoBarSeverity.Error);
            return;
        }
        RefreshGuardStatus();
        ShowInfo("已启用性能模式守护",
            _guard.IsRunning() ? "守护进程已在运行。" : "下次登录时自动运行；当前会话如需立即生效，请重新登录。",
            InfoBarSeverity.Success);
    }

    private void GuardDisable_Click(object sender, RoutedEventArgs e)
    {
        if (!_guard.Disable(out var error))
        {
            ShowInfo("停用守护失败", error, InfoBarSeverity.Error);
            return;
        }
        RefreshGuardStatus();
        ShowInfo("已停用性能模式守护",
            "开机启动项已撤销；当前会话里已在运行的守护进程会在注销后结束。",
            InfoBarSeverity.Success);
    }

    private async void GuardStop_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = Localization.T("结束守护进程"),
            Content = new TextBlock
            {
                Text = Localization.T("将结束当前登录会话里运行 pcm-mode-lock.ps1 的 PowerShell 进程。开机启动项不会被移除。"),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 22
            },
            PrimaryButtonText = Localization.T("结束进程"),
            CloseButtonText = Localization.T("取消"),
            DefaultButton = ContentDialogButton.Close
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

        var count = _guard.StopRunning(out var error);
        RefreshGuardStatus();
        if (!string.IsNullOrEmpty(error))
        {
            ShowInfo("结束进程失败", error, InfoBarSeverity.Error);
            return;
        }
        if (count == 0)
            ShowInfo("没有找到运行中的守护进程", "守护进程可能已经退出。", InfoBarSeverity.Informational);
        else
            ShowInfo("已结束守护进程", Localization.F("已结束 {0} 个守护进程。", count), InfoBarSeverity.Success);
    }

    private async void GuardRemove_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = Localization.T("移除性能模式守护"),
            Content = new TextBlock
            {
                Text = Localization.T("启动项快捷方式会被放入回收站；脚本与日志保留，可随时重新启用。"),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 22
            },
            PrimaryButtonText = Localization.T("移入回收站"),
            CloseButtonText = Localization.T("取消"),
            DefaultButton = ContentDialogButton.Close
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

        if (!_guard.Remove(out var error))
        {
            ShowInfo("移除失败", error, InfoBarSeverity.Error);
            return;
        }
        RefreshGuardStatus();
        ShowInfo("已移除启动项", "快捷方式已移入回收站；脚本与日志保留，可随时重新启用。",
            InfoBarSeverity.Success);
    }

    private void LoadIntoUi()
    {
        _loading = true;
        ThemeService.RefreshHighContrast();
        try
        {
            var settings = App.Services.Settings;
            DarkOption.IsChecked = settings.Theme == "dark";
            LightOption.IsChecked = settings.Theme == "light";
            SystemOption.IsChecked = settings.Theme == "system";
            var material = MaterialService.Normalize(settings.Material);
            var highContrast = ThemeService.IsHighContrast;
            var micaSupported = MaterialService.IsSupported("mica");
            var micaAltSupported = MaterialService.IsSupported("mica-alt");
            var glassSupported = MaterialService.IsSupported("glass");
            // 配置可能来自另一台机器；本机不支持时窗口已回退深空，选项也要显示真实状态。
            if ((material == "mica" && !micaSupported) ||
                (material == "mica-alt" && !micaAltSupported) ||
                (material == "glass" && !glassSupported))
                material = "deep";
            if (highContrast) material = "deep";
            UpdateMaterialTiles(material);
            MaterialMicaOption.IsEnabled = micaSupported && !highContrast;
            MaterialMicaAltOption.IsEnabled = micaAltSupported && !highContrast;
            MaterialGlassOption.IsEnabled = glassSupported && !highContrast;
            ToolTipService.SetToolTip(MaterialMicaOption,
                highContrast ? "高对比度开启时停用窗口材质"
                : MaterialMicaOption.IsEnabled ? "使用 Windows 11 云母背景" : "当前系统不支持云母材质");
            ToolTipService.SetToolTip(MaterialMicaAltOption,
                highContrast ? "高对比度开启时停用窗口材质"
                : MaterialMicaAltOption.IsEnabled ? "Mica Alt：比云母更深的底色，文字与卡片对比更稳" : "当前系统不支持云母材质");
            ToolTipService.SetToolTip(MaterialGlassOption,
                highContrast ? "高对比度开启时停用窗口材质"
                : MaterialGlassOption.IsEnabled ? "使用系统亚克力与高光层模拟液态玻璃" : "当前系统不支持液态玻璃");
            TraySwitch.IsOn = settings.MinimizeToTray;
            DriverNotifySwitch.IsOn = settings.NotifyDriver;
            ReduceMotionSwitch.IsOn = settings.ReduceMotion;
            var keep = BackupPolicy.NormalizeKeep(settings.BackupKeep);
            foreach (var option in BackupKeepBox.Items.OfType<ComboBoxItem>())
            {
                if (option.Tag is string tag && tag == keep.ToString()) { BackupKeepBox.SelectedItem = option; break; }
            }
            MotionStateText.Text = Motion.Describe(settings.ReduceMotion);
            HighContrastText.Text = highContrast
                ? "已开启：界面改用 Windows 系统色，窗口材质停用。"
                : "跟随 Windows 高对比度设置；开启时使用系统色并停用窗口材质。";
        }
        finally
        {
            _loading = false;
        }
    }

    private void BackupKeep_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (BackupKeepBox.SelectedItem is not ComboBoxItem option ||
            option.Tag is not string tag || !int.TryParse(tag, out var keep)) return;
        keep = BackupPolicy.NormalizeKeep(keep);
        if (App.Services.Settings.BackupKeep == keep) return;
        App.Services.Settings.BackupKeep = keep;
        Save();
        ShowInfo("已保存备份保留数量", Localization.F("清理旧备份时将保留最近 {0} 份。", keep),
            InfoBarSeverity.Success);
    }

    private void Theme_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var theme = ReferenceEquals(sender, LightOption) ? "light"
            : ReferenceEquals(sender, SystemOption) ? "system" : "dark";
        if (App.Services.Settings.Theme == theme) return;
        App.Services.Settings.Theme = theme;
        Save();
        if (App.MainWindow is MainWindow main) main.RefreshTheme();
        ShowInfo("主题已切换", ThemeService.DisplayName(theme) + " 已应用。", InfoBarSeverity.Success);
    }

    private void MaterialOption_Click(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not Button { Tag: string material }) return;
        if (App.Services.Settings.Material == material) return;

        if (ThemeService.IsHighContrast && material != "deep")
        {
            ShowInfo("高对比度已开启", "系统高对比度要求不透明高反差，窗口材质已停用。", InfoBarSeverity.Warning);
            UpdateMaterialTiles("deep");
            return;
        }

        if (!MaterialService.IsSupported(material))
        {
            ShowInfo("当前系统不支持", "云母、云母 Alt 与液态玻璃需要 Windows 11 的系统合成层，已保留当前材质。",
                InfoBarSeverity.Warning);
            UpdateMaterialTiles(App.Services.Settings.Material);
            return;
        }

        App.Services.Settings.Material = material;
        Save();
        UpdateMaterialTiles(material);
        if (App.MainWindow is MainWindow main) main.RefreshMaterial();
        ShowInfo("材质已切换", MaterialService.DisplayName(material) + " 已应用。", InfoBarSeverity.Success);
    }

    private void UpdateMaterialTiles(string material)
    {
        foreach (var (tile, tag) in new[]
                 {
                     (MaterialDeepOption, "deep"),
                     (MaterialMicaOption, "mica"),
                     (MaterialMicaAltOption, "mica-alt"),
                     (MaterialGlassOption, "glass")
                 })
        {
            var active = string.Equals(material, tag, StringComparison.Ordinal);
            tile.Background = ThemeResources.Get(active ? "AccentSoftBrush" : "Surface2Brush");
            tile.BorderBrush = ThemeResources.Get(active ? "AccentBrush" : "BorderBrush");
            tile.BorderThickness = new Thickness(active ? 1.5 : 1);
        }
    }

    private void Setting_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading || TraySwitch is null || DriverNotifySwitch is null) return;
        var settings = App.Services.Settings;
        settings.MinimizeToTray = TraySwitch.IsOn;
        settings.NotifyDriver = DriverNotifySwitch.IsOn;
        Save();
    }

    private void ReduceMotion_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var reduce = ReduceMotionSwitch.IsOn;
        App.Services.Settings.ReduceMotion = reduce;
        Motion.Configure(reduce);
        MotionStateText.Text = Motion.Describe(reduce);
        Save();
        ShowInfo("动效已更新",
            reduce ? "已关闭界面动效，数值与列表直接跳到最终状态。" : "已启用界面动效：控件悬浮放大、按下回弹与数值滚动。",
            InfoBarSeverity.Success);
    }

    private void OpenContrast_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "ms-settings:easeofaccess-highcontrast",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            ShowInfo("无法打开系统设置", ex.Message, InfoBarSeverity.Error);
        }
    }

    private void Save()
    {
        if (!App.Services.Settings.Save())
            ShowInfo("保存失败", "无法写入 gui-settings.json，请检查目录权限。", InfoBarSeverity.Warning);
    }

    private void OpenConfig_Click(object sender, RoutedEventArgs e) => OpenFolder(AppPaths.BaseDir);

    private void CopyPath_Click(object sender, RoutedEventArgs e)
    {
        var text = ReferenceEquals(sender, CopyConfigButton) ? AppPaths.SettingsPath : AppPaths.BaseDir;
        try
        {
            var package = new DataPackage();
            package.SetText(text);
            Clipboard.SetContent(package);
            Clipboard.Flush();
            ShowInfo("已复制路径", text, InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            ShowInfo("复制失败", ex.Message, InfoBarSeverity.Error);
        }
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        if (_exporting) return;

        var targetPath = await PickExportPathAsync();
        if (string.IsNullOrWhiteSpace(targetPath)) return;

        _exporting = true;
        ExportButton.IsEnabled = false;
        OpenExportButton.IsEnabled = false;
        ExportStatus.Text = "正在导出，请稍候…";
        try
        {
            var (count, bytes) = await PortableExportService.ExportAsync(targetPath);
            _lastExportDir = Path.GetDirectoryName(targetPath) ?? "";
            App.Services.Settings.LastExportDir = _lastExportDir;
            App.Services.Settings.Save();
            ExportStatus.Text = $"已导出 {count} 个文件（{bytes / 1024.0 / 1024.0:0.0} MB）：{targetPath}";
            ToolTipService.SetToolTip(ExportStatus, targetPath);
            ShowInfo("导出完成", "便携包已生成，可以直接发送给他人。", InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            ExportStatus.Text = "导出失败：" + ex.Message;
            ShowInfo("导出失败", ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            _exporting = false;
            ExportButton.IsEnabled = true;
            OpenExportButton.IsEnabled = true;
        }
    }

    // 程序以管理员权限运行，Windows.Storage.Pickers 在提权进程里不会弹出对话框，
    // 必须使用 Windows App SDK 1.8 提供的 Microsoft.Windows.Storage.Pickers。
    private async Task<string?> PickExportPathAsync()
    {
        var fileName = $"游戏性能优化中心_v{AppPaths.Version}_便携版";
        if (App.MainWindow is null) return DesktopExportPath(fileName);

        try
        {
            var picker = new FileSavePicker(App.MainWindow.AppWindow.Id)
            {
                SuggestedStartLocation = PickerLocationId.Desktop,
                SuggestedFileName = fileName,
                DefaultFileExtension = ".zip",
                CommitButtonText = "保存"
            };
            picker.FileTypeChoices.Add("ZIP 压缩包", new List<string> { ".zip" });

            var result = await picker.PickSaveFileAsync();
            return string.IsNullOrWhiteSpace(result?.Path) ? null : result.Path;
        }
        catch (Exception ex)
        {
            AppLog.Write("打开便携包保存对话框失败: " + ex.Message);
            var fallback = DesktopExportPath(fileName);
            ShowInfo("无法打开保存对话框", $"已改为导出到桌面：{fallback}", InfoBarSeverity.Warning);
            return fallback;
        }
    }

    private static string DesktopExportPath(string fileName)
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        return Path.Combine(desktop, fileName + ".zip");
    }

    private void OpenExport_Click(object sender, RoutedEventArgs e)
    {
        // 没有导出记录时也允许打开默认导出位置，不把入口锁在“本次会话已导出”后面。
        var folder = _lastExportDir;
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            folder = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (!string.IsNullOrEmpty(folder)) OpenFolder(folder);
    }

    private void OpenData_Click(object sender, RoutedEventArgs e) => OpenFolder(AppPaths.DataDir);

    private void OpenBackup_Click(object sender, RoutedEventArgs e) => OpenFolder(AppPaths.BackupDir);

    private static void OpenFolder(string path)
    {
        try
        {
            FileExplorerService.OpenFolder(path);
        }
        catch { }
    }

    private void OpenRepo_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "https://github.com/tianxiclaw/game-performance-optimizer",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            ShowInfo("无法打开主页", ex.Message, InfoBarSeverity.Error);
        }
    }

    private async void CheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdateButton.IsEnabled = false;
        ShowInfo("正在检查更新", "正在查询 GitHub Releases...", InfoBarSeverity.Informational);
        try
        {
            var result = await UpdateService.CheckAsync(App.Services.Http, AppPaths.Version);
            if (result.Release is not { } release)
            {
                ShowInfo("检查更新失败", "GitHub Releases 没有返回发布信息。", InfoBarSeverity.Warning);
                return;
            }

            if (!result.HasUpdate)
            {
                ShowInfo("已是最新版本",
                    Localization.F("当前 v{0} 已经是最新发布版本。", AppPaths.Version),
                    InfoBarSeverity.Success);
                return;
            }

            InfoBarPresenter.SetOpen(PageInfo, false);
            await ShowUpdateDialogAsync(release);
        }
        catch (Exception ex)
        {
            ShowInfo("检查更新失败", Localization.F("无法访问 GitHub Releases：{0}", ex.Message),
                InfoBarSeverity.Error);
        }
        finally
        {
            CheckUpdateButton.IsEnabled = true;
        }
    }

    /// <summary>发现新版本时展示版本号与发布说明，只提供下载入口，不在应用内自动安装。</summary>
    private async Task ShowUpdateDialogAsync(ReleaseInfo release)
    {
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(new TextBlock
        {
            Text = Localization.F("当前版本 v{0}，最新版本 v{1}。", AppPaths.Version, release.Tag),
            TextWrapping = TextWrapping.Wrap
        });
        if (release.PublishedAt is { } published)
        {
            panel.Children.Add(new TextBlock
            {
                Text = Localization.F("发布于 {0}", published.ToLocalTime().ToString("yyyy/M/d")),
                Opacity = 0.7
            });
        }
        panel.Children.Add(new TextBlock
        {
            Text = Localization.T("更新说明"),
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Margin = new Thickness(0, 6, 0, 0)
        });
        panel.Children.Add(new ScrollViewer
        {
            MaxHeight = 260,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(release.Notes) ? Localization.T("无更新说明。") : release.Notes,
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true
            }
        });

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = Localization.F("发现新版本 {0}", release.Tag),
            Content = panel,
            PrimaryButtonText = Localization.T("打开下载页"),
            CloseButtonText = Localization.T("稍后"),
            DefaultButton = ContentDialogButton.Primary
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = string.IsNullOrWhiteSpace(release.Url) ? UpdateService.LatestReleasePageUrl : release.Url,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                ShowInfo("无法打开下载页", ex.Message, InfoBarSeverity.Error);
            }
        }
    }

    private async void Reset_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "恢复默认设置",
            Content = new TextBlock
            {
                Text = "将外观与行为设置恢复为默认值（深色主题、深空材质、关闭托盘、开启驱动提醒、关闭减弱动效）。\n\n备份、日志与游戏库不会受影响。",
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 22
            },
            PrimaryButtonText = "恢复默认",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Close
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

        var settings = App.Services.Settings;
        settings.Theme = "dark";
        settings.Material = "deep";
        settings.MinimizeToTray = false;
        settings.NotifyDriver = true;
        settings.ReduceMotion = false;
        Motion.Configure(false);
        Save();
        LoadIntoUi();
        if (App.MainWindow is MainWindow main) main.RefreshTheme();
        ShowInfo("已恢复默认设置", "外观与行为设置已重置。", InfoBarSeverity.Success);
    }

    private void ShowInfo(string title, string message, InfoBarSeverity severity)
        => InfoBarPresenter.Show(PageInfo,
            Localization.T(title), Localization.T(message), severity);

    // 顶栏也能切换主题；回到本页时同步单选项，避免界面显示与已保存设置不一致。
    public void OnThemeChanged() => LoadIntoUi();

    /// <summary>系统高对比度可能在窗口失焦期间变化，窗口激活时由外壳通知本页重读状态。</summary>
    public void OnAccessibilityChanged() => LoadIntoUi();
}
