using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using GamePerfCenter.Core.Services;
using GamePerfCenter.Models;
using GamePerfCenter.Services;
using GamePerfCenter.Helpers;

namespace GamePerfCenter.Pages;

public sealed partial class OverviewPage : Page, IThemeAware, ILanguageAware
{
    private bool? _gpuWasAvailable;
    private string _lastStamp = "";
    private readonly NumberRoll _cpuRoll;
    private readonly NumberRoll _gpuRoll;
    private readonly NumberRoll _ramRoll;
    private int _pulsePhase;
    private MainWindow? _shell;
    private readonly PerformanceGuardService _guard = new();
    private bool _guardLoading;
    /// <summary>主按钮当前是“一键应用”还是“查看待优化项”，由推荐项数量决定。</summary>
    private bool _applyMode;

    public OverviewPage()
    {
        InitializeComponent();
        _cpuRoll = new NumberRoll(CpuValue);
        _gpuRoll = new NumberRoll(GpuValue);
        _ramRoll = new NumberRoll(RamValue);
        NavigationCacheMode = Microsoft.UI.Xaml.Navigation.NavigationCacheMode.Required;
        App.Services.State.Changed += OnStateChanged;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        // 两条阈值线、同一套布局决策：先量当前宽度再选档位，避免两个回调互相覆盖。
        Responsive.Watch(this, 1180, _ => ApplyLayout());
        Responsive.Watch(this, 720, _ => ApplyLayout());
    }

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

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        RefreshUi();
        InitializeGuard();
        SubscribeMetrics();
        if (_shell?.LatestMetrics is { } latest) OnMetrics(latest);
        _ = EnsureDataAsync();
    }

    /// <summary>
    /// 已启用的守护自动升级为内置通用脚本；EnsureScript 内部按内容比较，一致时不写盘。
    /// 旧进程继续运行到注销，下次启动时会按联想 ITS / Windows 电源计划自动选择。
    /// </summary>
    private void InitializeGuard()
    {
        var status = _guard.Detect();
        if (status.State != PerformanceGuardState.NotInstalled)
            _guard.EnsureScript(out _);
        RefreshGuardUi();
    }

    private PerformanceGuardStatus RefreshGuardUi()
    {
        var status = _guard.Detect();
        _guardLoading = true;
        GuardToggle.IsOn = status.State == PerformanceGuardState.Enabled;
        _guardLoading = false;

        var provider = DescribeProvider(status.Provider);
        GuardStateText.Text = Localization.T(status switch
        {
            { State: PerformanceGuardState.Enabled, Running: true } => "守护运行中",
            { State: PerformanceGuardState.Enabled } => "已启用，等待启动",
            { State: PerformanceGuardState.Disabled, Running: true } => "已停用 · 当前会话仍在运行",
            { State: PerformanceGuardState.Disabled } => "已停用",
            _ => "未启用"
        });

        if (status.State == PerformanceGuardState.NotInstalled)
        {
            GuardDetailText.Text = Localization.T("插电时自动保持性能模式，无需管理员权限");
        }
        else if (status.LastHeartbeat is { } beat)
        {
            GuardDetailText.Text = Localization.F("{0} · 心跳 {1}", provider, beat.ToString("M/d HH:mm"));
        }
        else
        {
            GuardDetailText.Text = Localization.F("{0} · 等待首次心跳", provider);
        }

        GuardDot.Fill = ThemeResources.Get(status.Running
            ? "OkBrush"
            : status.State == PerformanceGuardState.Enabled ? "WarnBrush" : "SubTextBrush");
        var tip = status.LogPath;
        if (!string.IsNullOrWhiteSpace(status.LastLine)) tip += "\n" + status.LastLine;
        ToolTipService.SetToolTip(GuardDetailText, tip);
        return status;
    }

    private static string DescribeProvider(string provider)
        => provider == PerformanceGuardService.ProviderLenovo
            ? Localization.T("联想 ITS 极客模式")
            : Localization.T("Windows 最佳性能模式");

    private async void GuardToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_guardLoading) return;

        if (GuardToggle.IsOn)
        {
            if (!_guard.Enable(out var error))
            {
                ShowAction("启用守护失败", error, InfoBarSeverity.Error);
                RefreshGuardUi();
                return;
            }

            if (_guard.IsRunning())
            {
                ShowAction("已启用性能模式守护", "守护进程已在运行。", InfoBarSeverity.Success);
            }
            else
            {
                var started = _guard.Start(out var startError);
                if (started) await Task.Delay(1200);
                if (!started)
                    ShowAction("启动守护失败", startError, InfoBarSeverity.Error);
                else if (_guard.IsRunning())
                    ShowAction("已启用性能模式守护", "守护进程已启动，插电时会自动切换并保持性能模式。",
                        InfoBarSeverity.Success);
                else
                    ShowAction("已启用性能模式守护", "开机启动项已写入，但守护进程尚未运行；请重新登录或查看日志。",
                        InfoBarSeverity.Warning);
            }
        }
        else
        {
            if (!_guard.Disable(out var error))
            {
                ShowAction("停用守护失败", error, InfoBarSeverity.Error);
                RefreshGuardUi();
                return;
            }
            ShowAction("已停用性能模式守护", "开机启动项已撤销；当前会话仍在运行的守护进程会在注销后结束。",
                InfoBarSeverity.Success);
        }
        RefreshGuardUi();
    }

    private async void GuardManage_Click(object sender, RoutedEventArgs e)
    {
        var status = RefreshGuardUi();
        var provider = DescribeProvider(status.Provider);
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock
        {
            Text = GuardStateText.Text,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        });
        panel.Children.Add(new TextBlock
        {
            Text = Localization.F("当前提供方：{0}", provider),
            Opacity = 0.82,
            TextWrapping = TextWrapping.Wrap
        });
        panel.Children.Add(new TextBlock
        {
            Text = status.LastHeartbeat is { } beat
                ? Localization.F("最近心跳：{0}", beat.ToString("yyyy/M/d HH:mm"))
                : Localization.T("暂无心跳记录"),
            Opacity = 0.75
        });
        if (!string.IsNullOrWhiteSpace(status.LastLine))
        {
            panel.Children.Add(new TextBlock
            {
                Text = Localization.F("日志：{0}", status.LastLine),
                Opacity = 0.7,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap
            });
        }
        panel.Children.Add(new TextBlock
        {
            Text = Localization.T("自动选择：检测到联想 ITS 时使用极客模式；其他品牌（惠普、戴尔、华硕等）使用 Windows 最佳性能模式。不需要管理员权限。"),
            Opacity = 0.7,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0)
        });

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = Localization.T("性能模式守护"),
            Content = new ScrollViewer
            {
                Content = panel,
                MaxHeight = 340,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            },
            PrimaryButtonText = Localization.T("结束守护进程"),
            SecondaryButtonText = Localization.T("移除启动项"),
            CloseButtonText = Localization.T("关闭"),
            DefaultButton = ContentDialogButton.Close,
            IsPrimaryButtonEnabled = status.Running,
            IsSecondaryButtonEnabled = status.State != PerformanceGuardState.NotInstalled
        };

        var choice = await dialog.ShowAsync();
        if (choice == ContentDialogResult.Primary)
            await ConfirmStopGuardAsync();
        else if (choice == ContentDialogResult.Secondary)
            await ConfirmRemoveGuardAsync();
        RefreshGuardUi();
    }

    private async Task ConfirmStopGuardAsync()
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
        if (!string.IsNullOrEmpty(error))
            ShowAction("结束进程失败", error, InfoBarSeverity.Error);
        else if (count == 0)
            ShowAction("没有找到运行中的守护进程", "守护进程可能已经退出。", InfoBarSeverity.Informational);
        else
            ShowAction("已结束守护进程", Localization.F("已结束 {0} 个守护进程。", count), InfoBarSeverity.Success);
    }

    private async Task ConfirmRemoveGuardAsync()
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
            ShowAction("移除失败", error, InfoBarSeverity.Error);
            return;
        }
        ShowAction("已移除启动项", "快捷方式已移入回收站；脚本与日志保留，可随时重新启用。",
            InfoBarSeverity.Success);
    }

    /// <summary>
    /// LIVE 呼吸点：跟随采样节拍更新透明度，不启动常驻动画。
    /// 常驻动画会让窗口以 60fps 持续出帧，仅这一颗 6px 圆点就要多花约 9% 单核 CPU。
    /// </summary>
    private void TickPulse()
    {
        if (!Motion.Enabled)
        {
            if (LivePulseDot.Opacity != 1) LivePulseDot.Opacity = 1;
            return;
        }
        _pulsePhase = (_pulsePhase + 1) % 8;
        var angle = 2 * Math.PI * _pulsePhase / 8;
        LivePulseDot.Opacity = 0.55 + 0.45 * (0.5 + 0.5 * Math.Cos(angle));
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        UnsubscribeMetrics();
        LivePulseDot.Opacity = 1;
    }

    private void SubscribeMetrics()
    {
        if (App.MainWindow is not MainWindow shell) return;
        _shell = shell;
        shell.MetricsUpdated -= OnMetrics;
        shell.MetricsUpdated += OnMetrics;
    }

    private void UnsubscribeMetrics()
    {
        if (_shell is not null) _shell.MetricsUpdated -= OnMetrics;
        _shell = null;
    }

    private void OnStateChanged()
    {
        DispatcherQueue.TryEnqueue(RefreshUi);
    }

    private async Task EnsureDataAsync()
    {
        try { await App.Services.State.EnsureSnapshotAsync(); }
        catch (Exception ex) { ShowAction("状态读取失败", ex.Message, InfoBarSeverity.Error); }
        RefreshUi();
    }

    private void RefreshUi()
    {
        var snap = App.Services.State.Snapshot;
        if (snap is null)
        {
            StatusHeadline.Text = Localization.T("正在读取本机状态...");
            StatusDetail.Text = string.IsNullOrWhiteSpace(App.Services.State.StatusText)
                ? Localization.T("正在采集硬件与优化项状态，通常需要几秒。")
                : App.Services.State.StatusText;
            PendingCount.Text = "--";
            StatusRing.Value = 0;
            AppliedText.Text = Localization.T("已生效 -- 项");
            PendingList.ItemsSource = null;
            PendingList.Visibility = Visibility.Collapsed;
            PendingEmpty.Text = Localization.T("正在读取待处理项...");
            PendingEmpty.Visibility = Visibility.Visible;
            PendingMore.Visibility = Visibility.Collapsed;
            RebootText.Text = Localization.T("重启状态：读取中");
            SecurityText.Text = Localization.T("正在检查...");
            LastApplyText.Text = Localization.T("正在读取优化记录...");
            ApplyRecommendedButton.Content = Localization.T("一键优化推荐项");
            ApplyRecommendedButton.IsEnabled = false;
            PreviewButton.IsEnabled = false;
            _applyMode = false;
            MachineLine.Text = Localization.T("正在读取设备...");
            CpuFactValue.Text = Localization.T("读取中...");
            CpuFactSub.Text = "CPU";
            GpuFactValue.Text = Localization.T("读取中...");
            GpuFactSub.Text = "GPU";
            RamFactValue.Text = Localization.T("读取中...");
            RamFactSub.Text = "RAM";
            DisplayFactValue.Text = Localization.T("读取中...");
            DisplayFactSub.Text = Localization.T("显示输出");
            return;
        }

        var recommended = GetRecommendedIds();
        var s = snap.Summary;
        PendingCount.Text = s.Pending.ToString();
        UpdateCompletion(s.Applied, s.Pending, s.Total, s.NotApplicable, s.Checking);
        UpdatePendingList(s.Pending);

        StatusHeadline.Text = Localization.T(s.Pending == 0
            ? "整体状态良好"
            : "还有可优化空间");
        StatusDetail.Text = s.Pending == 0
            ? Localization.T("推荐项都已生效，可以放心开游戏。")
            : recommended.Count > 0
                ? Localization.F("其中 {0} 项低风险推荐，点一下就能应用，应用前自动备份。", recommended.Count)
                : Localization.F("共 {0} 项待处理，部分项目需要确认后再决定。", s.Pending);

        // 有低风险推荐才给“一键优化”；否则主按钮转为“查看待优化项”，不留死路。
        _applyMode = recommended.Count > 0;
        PreviewButton.Visibility = _applyMode ? Visibility.Visible : Visibility.Collapsed;
        if (_applyMode)
        {
            ApplyRecommendedButton.Content = Localization.F("一键优化 {0} 项", recommended.Count);
            ApplyRecommendedButton.IsEnabled = true;
            ToolTipService.SetToolTip(ApplyRecommendedButton, Localization.T("应用全部低风险推荐项，应用前自动备份原值"));
        }
        else if (s.Pending > 0)
        {
            ApplyRecommendedButton.Content = Localization.F("查看这 {0} 项", s.Pending);
            ApplyRecommendedButton.IsEnabled = true;
            ToolTipService.SetToolTip(ApplyRecommendedButton, Localization.T("打开优化项列表，逐项确认后再应用"));
        }
        else
        {
            ApplyRecommendedButton.Content = Localization.T("全部已优化");
            ApplyRecommendedButton.IsEnabled = false;
            ToolTipService.SetToolTip(ApplyRecommendedButton, Localization.T("当前没有待优化项"));
        }

        RebootText.Text = Localization.T(snap.PendingReboot?.Pending == true
            ? "重启状态：等待重启后生效"
            : "重启状态：无需重启");
        var issues = snap.Diagnostics.Count(d =>
            d.Group is "安全" or "存储" && d.Level is "Red" or "Yellow");
        SecurityText.Text = issues == 0
            ? Localization.T("未发现需要处理的异常。")
            : Localization.F("有 {0} 项提示，建议查看诊断报告。", issues);

        var machine = string.IsNullOrWhiteSpace(snap.Machine) ? "本机" : snap.Machine;
        MachineLine.Text = Localization.F("{0} · {1}", machine, Localization.T(snap.IsLaptop ? "笔记本" : "台式机"));

        // 左侧只保留四件用户真正关心的事：处理器、显卡、内存、显示器。
        var cpu = snap.Diagnostics.FirstOrDefault(d => d.Group == "系统" && d.Name == "CPU");
        var cpuFact = SplitFact(cpu?.Value, "处理器");
        CpuFactValue.Text = FriendlyName(cpuFact.Main);
        CpuFactSub.Text = cpuFact.Sub;
        ToolTipService.SetToolTip(CpuFactValue, cpuFact.Main);

        var gpu = snap.Gpus
            .Where(g => !g.Basic && !g.Virtual)
            .OrderByDescending(g => g.Dedicated)
            .FirstOrDefault();
        if (gpu is not null && !string.IsNullOrWhiteSpace(gpu.Name))
        {
            GpuFactValue.Text = FriendlyName(gpu.Name);
            ToolTipService.SetToolTip(GpuFactValue, gpu.Name);
            var kind = Localization.T(gpu.Dedicated ? "独立显卡" : "集成显卡");
            var vram = gpu.VRAM is > 0
                ? Localization.F("{0} GB 显存", (gpu.VRAM.Value / 1073741824.0).ToString("0.#"))
                : Localization.T("共享内存");
            GpuFactSub.Text = $"{kind} · {vram}";
        }
        else
        {
            GpuFactValue.Text = Localization.T("未识别到显卡");
            GpuFactSub.Text = "GPU";
        }

        var ram = snap.Diagnostics.FirstOrDefault(d => d.Group == "系统" && d.Name == "内存");
        var ramFact = SplitFact(ram?.Value, "内存");
        RamFactValue.Text = ramFact.Main;
        var freq = snap.Diagnostics.FirstOrDefault(d => d.Group == "系统" && d.Name == "内存频率");
        RamFactSub.Text = freq is null ? ramFact.Sub : MemorySpeed(freq.Value, ramFact.Sub);

        var display = snap.Displays.FirstOrDefault();
        if (display is not null && display.Width > 0 && display.Height > 0)
        {
            DisplayFactValue.Text = $"{display.Width} × {display.Height}";
            var hz = display.Refresh > 0 ? $"{display.Refresh} Hz" : Localization.T("刷新率未知");
            if (display.MaxRefresh > display.Refresh && display.Refresh > 0)
                hz += Localization.F(" · 最高 {0} Hz", display.MaxRefresh);
            DisplayFactSub.Text = hz;
        }
        else
        {
            DisplayFactValue.Text = Localization.T("未检测到显示器");
            DisplayFactSub.Text = Localization.T("显示输出");
        }

        var gpus = snap.Gpus.Where(g => !g.Basic && !g.Virtual)
            .Select(g => g.Name)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .ToList();
        ToolTipService.SetToolTip(LiveStamp, gpus.Count > 0
            ? Localization.T("显示设备 · ") + string.Join(" + ", gpus)
            : Localization.T("未识别到显示设备"));

        LastApplyText.Text = snap.LastApply is null
            ? Localization.T("还没有优化记录。")
            : Localization.F("{0} 项优化 · {1}", snap.LastApply.Items.Count, ShortTime(snap.LastApply.Time));

        var pendingReboot = snap.PendingReboot;
        if (pendingReboot?.Pending == true)
            PendingBar.Message = Localization.F("检测到系统等待重启：{0}。部分优化需要重启后才会生效。",
                string.Join(Localization.IsEnglish ? ", " : "、", pendingReboot.Reasons));
        InfoBarPresenter.SetOpen(PendingBar, pendingReboot?.Pending == true);
    }

    /// <summary>诊断值形如“32.0 GB | 2 根”，拆成主值与说明两部分。</summary>
    private static (string Main, string Sub) SplitFact(string? value, string fallbackSub)
    {
        var text = (value ?? "").Trim();
        if (text.Length == 0) return (Localization.T("未检测到"), fallbackSub);
        var parts = text.Split('|', 2, StringSplitOptions.TrimEntries);
        return parts.Length == 2 ? (parts[0], parts[1]) : (text, fallbackSub);
    }

    /// <summary>去掉“(R)/(TM)”与显存括注，让硬件名在窄卡片里保持一行。</summary>
    private static string FriendlyName(string? name)
    {
        var text = (name ?? "").Trim();
        if (text.Length == 0) return "";
        text = System.Text.RegularExpressions.Regex.Replace(text, @"\((?:R|TM)\)", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        text = System.Text.RegularExpressions.Regex.Replace(text, @"\s*\([^)]*\d+\s*GB[^)]*\)", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        text = System.Text.RegularExpressions.Regex.Replace(text, @"\s{2,}", " ");
        return text.Trim();
    }

    /// <summary>“配置 8533 MT/s / 标称 8533 MT/s”只保留运行频率。</summary>
    private static string MemorySpeed(string? value, string fallback)
    {
        var match = System.Text.RegularExpressions.Regex.Match(value ?? "", @"配置\s*(\d+)\s*MT/s");
        return match.Success ? $"{match.Groups[1].Value} MT/s" : fallback;
    }

    /// <summary>圆环与中间的数字读同一个量：还有多少项没处理。
    /// 早先圆环画完成度、数字写待优化数，两个指标叠在一个图形里，读者不知道该信哪个。</summary>
    private void UpdateCompletion(int applied, int pending, int total, int notApplicable, int checking)
    {
        var effective = Math.Max(0, total - notApplicable);
        var fraction = effective > 0 ? Math.Clamp((double)pending / effective, 0d, 1d) : 0d;
        StatusRing.Value = fraction * 100;

        var line = effective > 0
            ? Localization.F("已生效 {0} / {1} 项", applied, effective)
            : Localization.T("已生效 -- 项");
        if (checking > 0) line += " · " + Localization.F("{0} 项检测中", checking);
        AppliedText.Text = line;
        ToolTipService.SetToolTip(StatusRing, effective > 0
            ? Localization.F("待优化占比 {0}", fraction.ToString("P0"))
            : Localization.T("待优化占比：正在读取本机状态"));
    }

    /// <summary>把待处理项按风险从低到高列出来，最多 5 行；再多就只报数量。</summary>
    private void UpdatePendingList(int pending)
    {
        if (pending <= 0)
        {
            PendingList.ItemsSource = null;
            PendingList.Visibility = Visibility.Collapsed;
            PendingEmpty.Text = Localization.T("没有待处理的优化项。");
            PendingEmpty.Visibility = Visibility.Visible;
            PendingMore.Visibility = Visibility.Collapsed;
            return;
        }

        var items = App.Services.State.Items
            .Where(i => i.Status is "no" or "checking")
            .OrderBy(i => RiskRank(i.Risk))
            .ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        if (items.Count == 0)
        {
            PendingList.ItemsSource = null;
            PendingList.Visibility = Visibility.Collapsed;
            PendingEmpty.Text = Localization.F("打开优化项列表查看这 {0} 项。", pending);
            PendingEmpty.Visibility = Visibility.Visible;
            PendingMore.Visibility = Visibility.Collapsed;
            return;
        }

        const int limit = 5;
        PendingList.ItemsSource = items.Take(limit).ToList();
        PendingList.Visibility = Visibility.Visible;
        PendingEmpty.Visibility = Visibility.Collapsed;

        var more = items.Count - Math.Min(items.Count, limit);
        PendingMore.Text = more > 0 ? Localization.F("还有 {0} 项", more) : "";
        PendingMore.Visibility = more > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static int RiskRank(string? risk) => risk switch
    {
        "low" => 0,
        "mid" => 1,
        "high" => 2,
        _ => 3
    };

    private void OnMetrics(LiveMetrics m)
    {
        TickPulse();
        _cpuRoll.To(m.Cpu);
        CpuBarScale.ScaleX = GaugeScale(m.Cpu);

        var gpuAvailable = App.Services.Metrics.GpuAvailable;
        if (gpuAvailable) _gpuRoll.To(m.Gpu);
        else _gpuRoll.SetLiteral("—");
        if (_gpuWasAvailable != gpuAvailable)
        {
            _gpuWasAvailable = gpuAvailable;
            GpuRingLabel.Text = Localization.T(gpuAvailable ? "显卡 3D 负载" : "GPU 数据不可用");
        }
        GpuBarScale.ScaleX = GaugeScale(gpuAvailable ? m.Gpu : 0);

        _ramRoll.To(m.RamPercent, "0");
        RamBarScale.ScaleX = GaugeScale(m.RamPercent);
        RamHint.Text = Localization.F("{0} / {1} GB 已用", m.RamUsedGb.ToString("0.0"), m.RamTotalGb.ToString("0.0"));

        NetValue.Text = "↓ " + FormatRate(m.NetDownKbps);
        NetHint.Text = "↑ " + FormatRate(m.NetUpKbps);
        var stamp = Localization.F("更新于 {0}", DateTime.Now.ToString("HH:mm:ss"));
        if (stamp != _lastStamp)
        {
            _lastStamp = stamp;
            LiveStamp.Text = stamp;
        }
    }

    private static double GaugeScale(double value) => Math.Clamp(value, 0, 100) / 100.0;

    private static string FormatRate(double kbps)
    {
        if (kbps >= 1024) return $"{kbps / 1024:0.0} MB/s";
        return $"{kbps:0} KB/s";
    }

    /// <summary>上次应用时间只保留“月-日 时:分”，完整时间在备份页可查。</summary>
    private static string ShortTime(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "时间未知";
        var text = value.Replace('T', ' ');
        return text.Length >= 16 && text[4] == '-' ? text.Substring(5, 11) : text;
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            ShowAction("正在刷新", "重新读取硬件与优化项状态...", InfoBarSeverity.Informational);
            await App.Services.State.EnsureSnapshotAsync(force: true);
            ShowAction("刷新完成", "硬件与优化项状态已更新。", InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            ShowAction("刷新失败", ex.Message, InfoBarSeverity.Error);
        }
    }

    private void OpenItems_Click(object sender, RoutedEventArgs e)
    {
        if (App.MainWindow is MainWindow main) main.NavigateTo("items");
    }

    private List<string> GetRecommendedIds()
    {
        return App.Services.State.Items
            .Where(i => i.Risk == "low" && i.Status is "no" or "checking")
            .Select(i => i.Id)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id!)
            .ToList();
    }

    private async void ApplyRecommended_Click(object sender, RoutedEventArgs e)
    {
        // 没有低风险推荐时，主按钮是“查看待优化项”，直接跳到列表逐项确认。
        if (!_applyMode)
        {
            if (App.MainWindow is MainWindow main) main.NavigateTo("items");
            return;
        }
        var ids = GetRecommendedIds();
        if (ids.Count == 0)
        {
            ShowAction("无需优化", "当前没有处于待优化状态的低风险项目。", InfoBarSeverity.Success);
            return;
        }
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = Localization.T("应用推荐优化"),
            Content = new TextBlock
            {
                Text = Localization.F("将应用 {0} 项低风险优化。\n\n应用前会自动生成 JSON 原值备份与 .reg 快照，可在「备份还原」中撤销。", ids.Count),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 22
            },
            PrimaryButtonText = Localization.F("应用 {0} 项", ids.Count),
            CloseButtonText = Localization.T("取消"),
            DefaultButton = ContentDialogButton.Primary
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        await RunApplyAsync(ids, dryRun: false);
    }

    private async void Preview_Click(object sender, RoutedEventArgs e)
    {
        var ids = GetRecommendedIds();
        if (ids.Count == 0)
        {
            ShowAction("无需预览", "当前没有处于待优化状态的低风险项目。", InfoBarSeverity.Informational);
            return;
        }
        await RunApplyAsync(ids, dryRun: true);
    }

    private async Task RunApplyAsync(List<string> ids, bool dryRun)
    {
        try
        {
            InfoBarPresenter.SetOpen(ActionInfo, false);
            var result = await App.Services.State.ApplyAsync(ids, dryRun);
            if (dryRun)
            {
                await ShowPreviewAsync(result);
            }
            else
            {
                var msg = Localization.F("成功 {0} 项 · 失败 {1} 项", result.Ok, result.Fail);
                if (!string.IsNullOrWhiteSpace(result.Backup)) msg += "\n" + Localization.F("备份：{0}", result.Backup);
                if (result.Verifications.Count > 0)
                {
                    var verified = result.Verifications.Count(v => v.Ok);
                    msg += "\n" + Localization.F("回读校验：{0}/{1} 项一致",
                        verified, result.Verifications.Count);
                    if (result.Verifications.FirstOrDefault(v => !v.Ok) is { } mismatch)
                        msg += "\n" + Localization.F("回读不一致：{0}（期望 {1}，实际 {2}）",
                            mismatch.Name ?? mismatch.Id ?? "", mismatch.Expected ?? "", mismatch.Actual ?? "");
                }
                ShowAction(result.Fail == 0 ? "优化已应用" : "部分项目失败", msg,
                    result.Fail == 0 ? InfoBarSeverity.Success : InfoBarSeverity.Warning);
                await App.Services.State.EnsureSnapshotAsync(force: true);
            }
        }
        catch (Exception ex)
        {
            ShowAction("操作失败", ex.Message, InfoBarSeverity.Error);
        }
    }

    private async Task ShowPreviewAsync(ApplyResult result)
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
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
            });
            foreach (var item in result.Preview)
            {
                var row = new StackPanel { Spacing = 2, Margin = new Thickness(0, 2, 0, 6) };
                row.Children.Add(new TextBlock { Text = item.Name, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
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
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = Localization.T("变更预览"),
            Content = new ScrollViewer
            {
                Content = panel,
                MaxHeight = 460,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            },
            CloseButtonText = Localization.T("关闭")
        };
        await dialog.ShowAsync();
    }

    private void ShowAction(string title, string message, InfoBarSeverity severity)
        => InfoBarPresenter.Show(ActionInfo,
            Localization.T(title), Localization.T(message), severity);

    /// <summary>关闭后彻底折叠，避免空 InfoBar 在首屏占一条高度。</summary>
    private void ActionInfo_Closed(InfoBar sender, InfoBarClosedEventArgs args)
        => ActionInfo.Visibility = Visibility.Collapsed;

    private void OpenBackup_Click(object sender, RoutedEventArgs e)
    {
        if (App.MainWindow is MainWindow main) main.NavigateTo("backup");
    }

    private void OpenDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        if (App.MainWindow is MainWindow main) main.NavigateTo("diagnostics");
    }

    public void OnThemeChanged()
    {
        // 概览全部使用主题资源绑定；切主题时不需要重建任何列表。
        RefreshUi();
        RefreshGuardUi();
    }

    public void OnLanguageChanged()
    {
        RefreshUi();
        RefreshGuardUi();
    }
}
