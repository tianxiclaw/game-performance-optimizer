using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using GamePerfCenter.Core.Models;
using GamePerfCenter.Core.Services;
using GamePerfCenter.Models;
using GamePerfCenter.Services;
using GamePerfCenter.Helpers;

namespace GamePerfCenter.Pages;

/// <summary>概览页渲染：快照内容、待处理清单与实时指标。</summary>
public sealed partial class OverviewPage
{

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
            var snap = App.Services.Snapshots.Current;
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
            UpdatePendingList(s.Actionable);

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

            var machine = string.IsNullOrWhiteSpace(snap.Machine) ? Localization.T("本机") : snap.Machine;
            MachineLine.Text = Localization.F("{0} · {1}", machine, Localization.T(snap.IsLaptop ? "笔记本" : "台式机"));

            // 左侧只保留四件用户真正关心的事：处理器、显卡、内存、显示器。
            var cpu = snap.Diagnostics.FirstOrDefault(d => d.Group == "系统" && d.Name == "CPU");
            var cpuFact = SplitFact(cpu?.Value, Localization.T("处理器"));
            CpuFactValue.Text = FriendlyName(cpuFact.Main);
            CpuFactSub.Text = EngineTerms.Value(cpuFact.Sub, Localization.IsEnglish) ?? cpuFact.Sub;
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
            var ramFact = SplitFact(ram?.Value, Localization.T("内存"));
            RamFactValue.Text = ramFact.Main;
            var freq = snap.Diagnostics.FirstOrDefault(d => d.Group == "系统" && d.Name == "内存频率");
            RamFactSub.Text = freq is null
                ? EngineTerms.Value(ramFact.Sub, Localization.IsEnglish) ?? ramFact.Sub
                : MemorySpeed(freq.Value, ramFact.Sub);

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
                    string.Join(Localization.ListSeparator, pendingReboot.Reasons));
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
                .Where(i => OptimizationStatus.IsActionable(i.Status))
                .OrderBy(i => OptimizationStatus.RiskRank(i.Risk))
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
            if (string.IsNullOrWhiteSpace(value)) return Localization.T("时间未知");
            var text = value.Replace('T', ' ');
            return text.Length >= 16 && text[4] == '-' ? text.Substring(5, 11) : text;
        }

}
