using System.Diagnostics;
using System.Globalization;
using GamePerfCenter.Core.Services;
using GamePerfCenter.Helpers;
using GamePerfCenter.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;
using Windows.ApplicationModel.DataTransfer;

namespace GamePerfCenter.Pages;

public sealed partial class SettingsPage : Page, IAppearanceAware
{
    private bool _loading;
    private bool _exporting;
    private string? _lastExportDir;
    private string? _installerPath;

    public SettingsPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Responsive.Watch(this, 900, ApplyWidth);
        // 材质卡片不再做上浮：悬浮只允许换底色，整屏保持同一套反馈。
        // MaterialTileStyle 用的就是 SoftButtonTemplate，自带中性遮罩。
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
        VersionText.Text = Localization.F("游戏性能优化中心 v{0}", AppPaths.Version);
        ElevationText.Text = Localization.T(App.RuntimeElevated
            ? "权限：管理员"
            : "权限：标准用户（只读模式，应用优化需要管理员权限）");
        EngineText.Text = DescribeEngineHost();
        _lastExportDir = App.Services.Settings.LastExportDir;
        // 记住上次导出目录，回到本页时直接把位置说清楚；“打开导出位置”始终可点。
        if (!string.IsNullOrWhiteSpace(_lastExportDir) && Directory.Exists(_lastExportDir))
        {
            ExportStatus.Text = Localization.T("上次导出位置") + "：" + _lastExportDir;
            ToolTipService.SetToolTip(ExportStatus, _lastExportDir);
        }
        RefreshInstallerInfo();
        AutoCheckUpdateToggle.IsOn = App.Services.Settings.AutoCheckUpdate;
    }

    /// <summary>发布目录里会随便携目录附带安装包；界面只负责定位，不负责下载。</summary>
    private void RefreshInstallerInfo()
    {
        _installerPath = FindInstaller();
        if (_installerPath is not null)
        {
            InstallerText.Text = Localization.F("安装包：{0}", Path.GetFileName(_installerPath));
            ToolTipService.SetToolTip(InstallerText, _installerPath);
            OpenInstallerButton.IsEnabled = true;
        }
        else
        {
            InstallerText.Text = Localization.T("未找到安装包（随发布目录提供）");
            ToolTipService.SetToolTip(InstallerText, null);
            OpenInstallerButton.IsEnabled = false;
        }
    }

    private static string? FindInstaller()
    {
        try
        {
            var dir = AppPaths.BaseDir;
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;
            return Directory.GetFiles(dir, "GamePerfCenter_v*_setup.exe")
                .OrderByDescending(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    /// <summary>设置页展示实际使用的引擎宿主，便于用户确认是否还在回退已弃用的 5.1。</summary>
    private static string DescribeEngineHost()
    {
        var host = GamePerfCenter.Core.Infrastructure.PowerShellHost.Executable;
        if (host is null) return Localization.T("界面框架 WinUI 3（Windows App SDK） · 未找到 PowerShell 引擎");
        var name = GamePerfCenter.Core.Infrastructure.PowerShellHost.IsPowerShell7(host)
            ? "PowerShell 7"
            : Localization.T("Windows PowerShell 5.1（已弃用）");
        return Localization.F("界面框架 WinUI 3（Windows App SDK） · 引擎 {0}", name);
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
                highContrast ? Localization.T("高对比度开启时停用窗口材质")
                : MaterialMicaOption.IsEnabled ? Localization.T("使用 Windows 11 云母背景") : Localization.T("当前系统不支持云母材质"));
            ToolTipService.SetToolTip(MaterialMicaAltOption,
                highContrast ? Localization.T("高对比度开启时停用窗口材质")
                : MaterialMicaAltOption.IsEnabled ? Localization.T("Mica Alt：比云母更深的底色，文字与卡片对比更稳") : Localization.T("当前系统不支持云母材质"));
            ToolTipService.SetToolTip(MaterialGlassOption,
                highContrast ? Localization.T("高对比度开启时停用窗口材质")
                : MaterialGlassOption.IsEnabled ? Localization.T("使用系统亚克力与高光层模拟液态玻璃") : Localization.T("当前系统不支持液态玻璃"));
            TraySwitch.IsOn = settings.MinimizeToTray;
            DriverNotifySwitch.IsOn = settings.NotifyDriver;
            ElevationSwitch.IsOn = settings.RequestElevation;
            ReduceMotionSwitch.IsOn = settings.ReduceMotion;
            var keep = BackupPolicy.NormalizeKeep(settings.BackupKeep);
            foreach (var option in BackupKeepBox.Items.OfType<ComboBoxItem>())
            {
                if (option.Tag is string tag && tag == keep.ToString()) { BackupKeepBox.SelectedItem = option; break; }
            }
            MotionStateText.Text = Motion.Describe(settings.ReduceMotion);
            HighContrastText.Text = highContrast
                ? Localization.T("已开启：界面改用 Windows 系统色，窗口材质停用。")
                : Localization.T("跟随 Windows 高对比度设置；开启时使用系统色并停用窗口材质。");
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
        App.Shell?.RefreshTheme();
        ShowInfo("主题已切换",
            Localization.F("{0} 已应用。", Localization.T(ThemeService.DisplayName(theme))),
            InfoBarSeverity.Success);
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
        App.Shell?.RefreshMaterial();
        ShowInfo("材质已切换",
            Localization.F("{0} 已应用。", Localization.T(MaterialService.DisplayName(material))),
            InfoBarSeverity.Success);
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
        if (_loading || TraySwitch is null || DriverNotifySwitch is null || ElevationSwitch is null) return;
        var settings = App.Services.Settings;
        settings.MinimizeToTray = TraySwitch.IsOn;
        settings.NotifyDriver = DriverNotifySwitch.IsOn;

        var elevationChanged = settings.RequestElevation != ElevationSwitch.IsOn;
        settings.RequestElevation = ElevationSwitch.IsOn;
        Save();

        // 提权开关只影响下一次启动，当场说清楚，避免用户以为要重启界面才生效。
        if (elevationChanged)
        {
            ShowInfo("已保存提权设置",
                ElevationSwitch.IsOn
                    ? "下次启动会弹出 UAC 请求管理员权限。"
                    : "下次启动将以标准用户进入只读模式，不再弹出 UAC。",
                InfoBarSeverity.Success);
        }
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
            reduce ? "已关闭界面动效，数值与列表直接跳到最终状态。" : "已启用界面动效：Dock 图标悬浮放大、按下回弹与数值滚动。",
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
        ExportStatus.Text = Localization.T("正在导出，请稍候…");
        try
        {
            var (count, bytes) = await PortableExportService.ExportAsync(targetPath);
            _lastExportDir = Path.GetDirectoryName(targetPath) ?? "";
            App.Services.Settings.LastExportDir = _lastExportDir;
            App.Services.Settings.Save();
            ExportStatus.Text = Localization.F("已导出 {0} 个文件（{1} MB）：{2}",
                count, (bytes / 1024.0 / 1024.0).ToString("0.0"), targetPath);
            ToolTipService.SetToolTip(ExportStatus, targetPath);
            ShowInfo("导出完成", "便携包已生成，可以直接发送给他人。", InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            ExportStatus.Text = Localization.F("导出失败：{0}", ex.Message);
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
        var fileName = Localization.F("游戏性能优化中心_v{0}_便携版", AppPaths.Version);
        if (App.Shell is null) return DesktopExportPath(fileName);

        try
        {
            var picker = new FileSavePicker(App.Shell!.AppWindowId)
            {
                SuggestedStartLocation = PickerLocationId.Desktop,
                SuggestedFileName = fileName,
                DefaultFileExtension = ".zip",
                CommitButtonText = Localization.T("保存")
            };
            picker.FileTypeChoices.Add(Localization.T("ZIP 压缩包"), new List<string> { ".zip" });

            var result = await picker.PickSaveFileAsync();
            return string.IsNullOrWhiteSpace(result?.Path) ? null : result.Path;
        }
        catch (Exception ex)
        {
            AppLog.Write("打开便携包保存对话框失败: " + ex.Message);
            var fallback = DesktopExportPath(fileName);
            ShowInfo("无法打开保存对话框", Localization.F("已改为导出到桌面：{0}", fallback), InfoBarSeverity.Warning);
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

    private void OpenInstaller_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_installerPath) && File.Exists(_installerPath))
            FileExplorerService.Reveal(_installerPath);
    }

    private void OpenData_Click(object sender, RoutedEventArgs e) => OpenFolder(AppPaths.DataDir);

    private void OpenBackup_Click(object sender, RoutedEventArgs e) => OpenFolder(AppPaths.BackupDir);

    private static void OpenFolder(string path)
    {
        try
        {
            FileExplorerService.OpenFolder(path);
        }
        catch (Exception ex)
        {
            AppLog.Write($"打开目录失败（{path}）: " + ex.Message);
        }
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

    private void AutoCheckUpdate_Toggled(object sender, RoutedEventArgs e)
    {
        var value = AutoCheckUpdateToggle.IsOn;
        if (App.Services.Settings.AutoCheckUpdate == value) return;
        App.Services.Settings.AutoCheckUpdate = value;
        App.Services.Settings.Save();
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
                ShowInfo("检查更新失败",
                    "GitHub Releases 没有返回发布信息。请稍后重试，或打开项目主页手动查看。",
                    InfoBarSeverity.Warning);
                return;
            }

            // 只有真正拿到发布信息才算一次成功检查；失败提示里用它给出“上次成功”的参照。
            App.Services.Settings.LastUpdateCheckUtc = DateTime.UtcNow.ToString("O");
            App.Services.Settings.Save();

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
            AppLog.Write("检查更新失败: " + ex);
            // raw .NET 异常对用户没有指导意义：按类型给出能照着做的下一步，并附上次成功时间。
            var reason = ex switch
            {
                TaskCanceledException => Localization.T("请求超时：当前网络访问 GitHub 过慢，请稍后再试。"),
                HttpRequestException => Localization.T(
                    "网络不可达或被代理拦截。请确认浏览器能打开 github.com；公司或校园网络可能需要代理。"),
                _ => Localization.T("请稍后重试；如果持续失败，可以打开项目主页手动查看 Releases。")
            };
            var last = DescribeLastUpdateCheck();
            ShowInfo("检查更新失败",
                string.IsNullOrEmpty(last) ? reason : reason + " " + last,
                InfoBarSeverity.Error);
        }
        finally
        {
            CheckUpdateButton.IsEnabled = true;
        }
    }

    /// <summary>最近一次成功检查更新的本地时间；从未成功过时返回空串，不虚构时间。</summary>
    private static string DescribeLastUpdateCheck()
    {
        var text = App.Services.Settings.LastUpdateCheckUtc;
        if (!DateTime.TryParse(text, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out var at)) return "";
        return Localization.F("上次成功检查：{0}。", at.ToLocalTime().ToString("yyyy/M/d HH:mm"));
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
            Title = Localization.T("恢复默认设置"),
            Content = new TextBlock
            {
                Text = Localization.T("将外观与行为设置恢复为默认值（深色主题、深空材质、关闭托盘、开启驱动提醒、启动时请求管理员权限、关闭减弱动效）。\n\n备份、日志与游戏库不会受影响。"),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 22
            },
            PrimaryButtonText = Localization.T("恢复默认"),
            CloseButtonText = Localization.T("取消"),
            DefaultButton = ContentDialogButton.Close
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

        var settings = App.Services.Settings;
        settings.Theme = "dark";
        settings.Material = "deep";
        settings.MinimizeToTray = false;
        settings.NotifyDriver = true;
        settings.RequestElevation = true;
        settings.ReduceMotion = false;
        Motion.Configure(false);
        Save();
        LoadIntoUi();
        App.Shell?.RefreshTheme();
        ShowInfo("已恢复默认设置", "外观与行为设置已重置。", InfoBarSeverity.Success);
    }

    private void ShowInfo(string title, string message, InfoBarSeverity severity)
        => InfoBarPresenter.Show(PageInfo,
            Localization.T(title), Localization.T(message), severity);

    // 顶栏也能切换主题；回到本页时同步单选项，避免界面显示与已保存设置不一致。
        public void OnAppearanceChanged(AppearanceChange change) => LoadIntoUi();

    /// <summary>系统高对比度可能在窗口失焦期间变化，窗口激活时由外壳通知本页重读状态。</summary>
    public void OnAccessibilityChanged() => LoadIntoUi();
}
