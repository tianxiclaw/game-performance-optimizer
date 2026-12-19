using System.Collections.ObjectModel;
using System.Diagnostics;
using GamePerfCenter.Helpers;
using GamePerfCenter.Models;
using GamePerfCenter.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace GamePerfCenter.Pages;

public sealed partial class StartupPage : Page, IAppearanceAware
{
    private const int TopProcesses = 14;

    private readonly ObservableCollection<StartupEntry> _startup = new();
    private readonly ObservableCollection<BackgroundProc> _background = new();
    private bool _loaded;

    public StartupPage()
    {
        InitializeComponent();
        StartupList.ItemsSource = _startup;
        BackgroundList.ItemsSource = _background;
        Loaded += OnLoaded;
        // 窄窗口两张卡片改为上下排列，各自内部滚动。
        Responsive.Watch(this, 900, ApplyWidth);
    }

    private void ApplyWidth(bool narrow)
    {
        ContentGrid.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
        ContentGrid.ColumnDefinitions[1].Width = narrow
            ? new GridLength(0)
            : new GridLength(1, GridUnitType.Star);
        ContentGrid.RowDefinitions[0].Height = new GridLength(1, GridUnitType.Star);
        ContentGrid.RowDefinitions[1].Height = narrow
            ? new GridLength(1, GridUnitType.Star)
            : new GridLength(0);

        if (narrow)
        {
            Grid.SetRow(BackgroundCard, 1);
            Grid.SetColumn(BackgroundCard, 0);
            Grid.SetColumnSpan(BackgroundCard, 2);
        }
        else
        {
            Grid.SetRow(BackgroundCard, 0);
            Grid.SetColumn(BackgroundCard, 1);
            Grid.SetColumnSpan(BackgroundCard, 1);
        }

        // 卡片变窄后标题与右侧计数会挤在一起，只保留标题。
        BackgroundHint.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_loaded) return;
        _loaded = true;
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            App.Services.State.SetStatus("正在读取启动项与进程...");
            var startupTask = App.Services.Commands.GetStartupAsync();
            var backgroundTask = App.Services.Commands.GetBackgroundAsync(TopProcesses);
            await Task.WhenAll(startupTask, backgroundTask);

            _startup.Clear();
            foreach (var entry in await startupTask) _startup.Add(entry);

            _background.Clear();
            var procs = (await backgroundTask)
                .OrderByDescending(p => p.MemMB)
                .Take(TopProcesses)
                .ToList();
            var max = procs.Count > 0 ? Math.Max(1, procs[0].MemMB) : 1;
            foreach (var proc in procs)
            {
                proc.Share = Math.Clamp(proc.MemMB / max * 100, 1.5, 100);
                _background.Add(proc);
            }

            UpdateHints();
            StartupCountText.Text = _startup.Count.ToString();
            BackgroundCountText.Text = _background.Count.ToString();
            BackgroundTotalText.Text = FormatMemory(_background.Sum(p => p.MemMB));

            StartupEmpty.Visibility = _startup.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            BackgroundEmpty.Visibility = _background.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            ShowInfo("读取失败", ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            App.Services.State.SetStatus("就绪");
        }
    }

    private void UpdateHints()
    {
        StartupHint.Text = _startup.Count == 0 ? "" : Localization.F("{0} 项", _startup.Count);
        BackgroundHint.Text = _background.Count == 0 ? "" : Localization.F("共 {0} 个", _background.Count);
    }

    /// <summary>行内来源与进程状态在模型上按当前语言取值，切换语言后重建列表让 x:Bind 重新求值。</summary>
    public void OnAppearanceChanged(AppearanceChange change)
    {
        // 主题由 ThemeResource 绑定处理，这里只响应语言。
        if (change != AppearanceChange.Language) return;
        UpdateHints();
        var startup = _startup.ToList();
        _startup.Clear();
        foreach (var entry in startup) _startup.Add(entry);
        var background = _background.ToList();
        _background.Clear();
        foreach (var proc in background) _background.Add(proc);
    }

    private static string FormatMemory(double mb) =>
        mb >= 1024 ? $"{mb / 1024:0.0} GB" : $"{mb:0} MB";

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await LoadAsync();

    private void OpenTaskManager_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = "taskmgr.exe", UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowInfo("无法打开任务管理器", ex.Message, InfoBarSeverity.Error);
        }
    }

    private void OpenStartupFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var folder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            FileExplorerService.OpenFolder(folder);
        }
        catch (Exception ex)
        {
            ShowInfo("无法打开启动文件夹", ex.Message, InfoBarSeverity.Error);
        }
    }

    private void ShowInfo(string title, string message, InfoBarSeverity severity)
        => InfoBarPresenter.Show(PageInfo,
            Localization.T(title), Localization.T(message), severity);

}