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

public sealed partial class GamesPage : Page, IThemeAware
{
        private const double PreviewWidth = 292;
        private readonly List<GameInfo> _all = new();
        private readonly ObservableCollection<GameInfo> _view = new();
        private GameInfo? _selected;
        private string? _detailKey;
        private bool _loaded;
        private bool _syncingSelection;
        private bool _narrow;
        private bool? _short;
        private bool _loadingFilters;
        private bool _loading = true;
        private Microsoft.UI.Dispatching.DispatcherQueueTimer? _hoverTimer;
        private FrameworkElement? _hoverRow;
        private GameInfo? _hoverGame;

        public GamesPage()
        {
            InitializeComponent();
            GameList.ItemsSource = _view;
            InitFilters();
            ApplyFilter();
            Loaded += OnLoaded;
            Loaded += (_, _) => ApplyDensity(ActualHeight);
            SizeChanged += (_, e) => ApplyDensity(e.NewSize.Height);
            Responsive.Watch(this, 920, ApplyWidth);

            _hoverTimer = DispatcherQueue.CreateTimer();
            _hoverTimer.Interval = TimeSpan.FromMilliseconds(360);
            _hoverTimer.IsRepeating = false;
            _hoverTimer.Tick += (_, _) => ShowHoverPreview();
            GameList.AddHandler(UIElement.PointerMovedEvent,
                new PointerEventHandler(GameList_PointerMoved), true);
            GameList.AddHandler(UIElement.PointerExitedEvent,
                new PointerEventHandler(GameList_PointerExited), true);
            GameList.PointerWheelChanged += (_, _) => HideHoverPreview();
            Unloaded += (_, _) => HideHoverPreview();
        }
}
