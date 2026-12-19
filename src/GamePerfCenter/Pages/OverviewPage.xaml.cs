using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using GamePerfCenter.Core.Models;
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

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            RefreshUi();
            InitializeGuard();
            SubscribeMetrics();
            if (_shell?.LatestMetrics is { } latest) OnMetrics(latest);
            _ = EnsureDataAsync();
        }
}
