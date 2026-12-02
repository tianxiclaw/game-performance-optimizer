using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.Json;
using GamePerfCenter.Core.Models;
using GamePerfCenter.Helpers;
using GamePerfCenter.Models;
using GamePerfCenter.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace GamePerfCenter.Pages;

public sealed partial class BackupPage : Page, IThemeAware
{
    private static int KeepBackups =>
        GamePerfCenter.Core.Services.BackupPolicy.NormalizeKeep(App.Services.Settings.BackupKeep);
    private readonly ObservableCollection<OptimizationBackupInfo> _backups = new();
    private bool _loaded;

    public BackupPage()
    {
        InitializeComponent();
        BackupList.ItemsSource = _backups;
        Loaded += OnLoaded;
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
            var list = await App.Services.State.GetBackupsAsync();
            _backups.Clear();
            foreach (var backup in list) _backups.Add(backup);
            EmptyHint.Visibility = _backups.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ToolTipService.SetToolTip(CleanupButton,
                Localization.F("删除最早的备份，保留最近 {0} 份", KeepBackups));
            UpdateLastApply();
        }
        catch (Exception ex)
        {
            ShowInfo("读取备份失败", ex.Message, InfoBarSeverity.Error);
        }
    }

    private void UpdateLastApply()
    {
        var last = App.Services.Snapshots.Current?.LastApply;
        if (last is null || string.IsNullOrEmpty(last.Time))
        {
            LastApplyTime.Text = Localization.T("暂无记录");
            LastApplySummary.Text = Localization.T("应用优化后这里会显示本次改动数量与结果。");
            LastBackupName.Text = Localization.T("备份文件：--");
            return;
        }

        LastApplyTime.Text = last.Time;
        var errors = last.Errors?.Count ?? 0;
        LastApplySummary.Text = Localization.F("本次处理 {0} 项，失败 {1} 项", last.Items?.Count ?? 0, errors)
                                + (string.IsNullOrEmpty(last.Result) ? "" : $" · {last.Result}");
        // 失败原因（含回读不一致的期望/实际值）直接显示，避免用户只能翻日志。
        var firstError = last.Errors?.FirstOrDefault(e => !string.IsNullOrWhiteSpace(e.Message));
        if (firstError is not null) LastApplySummary.Text += "\n" + firstError.Message;
        LastBackupName.Text = Localization.F("备份文件：{0}",
            string.IsNullOrEmpty(last.Backup) ? Localization.T("未生成") : Path.GetFileName(last.Backup));
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await LoadAsync();

    private async void Cleanup_Click(object sender, RoutedEventArgs e)
    {
        var remove = _backups
            .OrderByDescending(b => b.Time, StringComparer.Ordinal)
            .Skip(KeepBackups)
            .ToList();
        if (remove.Count == 0)
        {
            ShowInfo("无需清理",
                Localization.F("当前 {0} 份备份，未超过保留数量 {1} 份。", _backups.Count, KeepBackups),
                InfoBarSeverity.Informational);
            return;
        }

        if (!await ConfirmAsync(Localization.T("清理旧备份？"),
                Localization.F("将删除最早的 {0} 份备份，保留最近 {1} 份。\n\n删除后无法用这些时间点恢复，系统当前设置不受影响。",
                    remove.Count, Math.Min(_backups.Count, KeepBackups)),
                Localization.T("删除"), Localization.T("取消"), ContentDialogButton.Close))
            return;

        await DeleteBackupsAsync(remove);
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not OptimizationBackupInfo backup) return;
        if (!await ConfirmAsync(Localization.T("删除这份备份？"),
                Localization.F("将删除 {0} 的备份文件。\n\n删除后无法用该时间点恢复，系统当前设置不受影响。", backup.Time),
                Localization.T("删除"), Localization.T("取消"), ContentDialogButton.Close))
            return;

        await DeleteBackupsAsync(new[] { backup });
    }

    private async Task DeleteBackupsAsync(IReadOnlyList<OptimizationBackupInfo> backups)
    {
        var deleted = 0;
        foreach (var backup in backups)
        {
            try
            {
                if (!string.IsNullOrEmpty(backup.Path) && await App.Services.State.DeleteBackupAsync(backup.Path))
                    deleted++;
            }
            catch (Exception ex)
            {
                AppLog.Write($"删除备份失败 {backup.Path}: {ex.Message}");
            }
        }

        var failed = backups.Count - deleted;
        ShowInfo(failed == 0 ? "已删除备份" : "部分备份未能删除",
            failed == 0
                ? Localization.F("已删除 {0} 份备份。", deleted)
                : Localization.F("已删除 {0} 份，{1} 份失败，请查看运行日志。", deleted, failed),
            failed == 0 ? InfoBarSeverity.Success : InfoBarSeverity.Warning);
        await LoadAsync();
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e) => OpenFolder(AppPaths.BackupDir);

    private void Reveal_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not OptimizationBackupInfo backup) return;
        try
        {
            if (!string.IsNullOrEmpty(backup.Path) && File.Exists(backup.Path))
                FileExplorerService.Reveal(backup.Path);
            else
                OpenFolder(AppPaths.BackupDir);
        }
        catch (Exception ex)
        {
            ShowInfo("无法定位备份", ex.Message, InfoBarSeverity.Error);
        }
    }

    private async void Restore_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not OptimizationBackupInfo backup) return;
        if (!await ConfirmAsync(Localization.T("恢复这份备份？"),
                Localization.F("将把 {0} 的 {1} 条记录恢复为原值。\n\n部分项目可能需要重启后生效。",
                    backup.Time, backup.Records),
                Localization.T("恢复"), Localization.T("取消"), ContentDialogButton.Close))
            return;

        try
        {
            App.Services.State.SetStatus("正在恢复备份...");
            var result = await App.Services.State.RestoreAsync(backup.Path);
            ShowInfo("恢复完成", Summarize(result), InfoBarSeverity.Success);
            await App.Services.State.EnsureSnapshotAsync(force: true);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            ShowInfo("恢复失败", ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            App.Services.State.SetStatus("就绪");
        }
    }

    private async void RestoreAll_Click(object sender, RoutedEventArgs e)
    {
        if (!await ConfirmAsync(Localization.T("恢复全部改动？"),
                Localization.T("将按备份记录把所有已应用的优化项恢复为原值。\n\n此操作会影响注册表、服务与电源设置，建议先关闭正在运行的游戏。"),
                Localization.T("全部恢复"), Localization.T("取消"), ContentDialogButton.Close))
            return;

        try
        {
            App.Services.State.SetStatus("正在恢复全部改动...");
            var result = await App.Services.State.RestoreAllAsync();
            ShowInfo("恢复完成", Summarize(result), InfoBarSeverity.Success);
            await App.Services.State.EnsureSnapshotAsync(force: true);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            ShowInfo("恢复失败", ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            App.Services.State.SetStatus("就绪");
        }
    }

    private async void RestorePoint_Click(object sender, RoutedEventArgs e)
    {
        if (!await ConfirmAsync(Localization.T("创建系统还原点？"),
                Localization.T("将通过系统还原点功能记录当前系统状态，通常需要 1-3 分钟。\n\n若系统已关闭保护，可能创建失败。"),
                Localization.T("创建"), Localization.T("取消"), ContentDialogButton.Close))
            return;

        try
        {
            App.Services.State.SetStatus("正在创建系统还原点...");
            var result = await App.Services.State.CreateRestorePointAsync();
            var ok = result.TryGetProperty("Ok", out var okEl) && okEl.ValueKind == JsonValueKind.True;
            var message = result.TryGetProperty("Message", out var msgEl) ? msgEl.ToString() : "";
            ShowInfo(ok ? "还原点已创建" : "未能创建还原点",
                string.IsNullOrEmpty(message) ? Localization.T("系统已记录当前状态。") : message,
                ok ? InfoBarSeverity.Success : InfoBarSeverity.Warning);
        }
        catch (Exception ex)
        {
            ShowInfo("创建还原点失败", ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            App.Services.State.SetStatus("就绪");
        }
    }

    private static string Summarize(JsonElement result)
    {
        var ok = ReadInt(result, "Ok");
        var fail = ReadInt(result, "Fail");
        return fail == 0
            ? Localization.F("成功恢复 {0} 项。", ok)
            : Localization.F("成功 {0} 项，失败 {1} 项，请查看运行日志。", ok, fail);
    }

    private static int ReadInt(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value)) return 0;
        if (value.ValueKind == JsonValueKind.Number) return value.TryGetInt32(out var n) ? n : 0;
        return int.TryParse(value.ToString(), out var parsed) ? parsed : 0;
    }

    private static void OpenFolder(string path)
    {
        try
        {
            FileExplorerService.OpenFolder(path);
        }
        catch (Exception ex)
        {
            AppLog.Write($"打开备份目录失败 {path}: {ex.Message}");
        }
    }

    private async Task<bool> ConfirmAsync(string title, string message, string primary, string close,
        ContentDialogButton defaultButton)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, LineHeight = 22 },
            PrimaryButtonText = primary,
            CloseButtonText = close,
            DefaultButton = defaultButton
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private void ShowInfo(string title, string message, InfoBarSeverity severity)
        => InfoBarPresenter.Show(PageInfo,
            Localization.T(title), Localization.T(message), severity);

    public void OnThemeChanged() { }
}
