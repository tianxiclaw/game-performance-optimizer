using System.Collections.ObjectModel;
using System.Text.Json;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using GamePerfCenter.Core.Models;
using GamePerfCenter.Helpers;
using GamePerfCenter.Models;
using GamePerfCenter.Services;

namespace GamePerfCenter.Pages;

public sealed partial class ItemsPage : Page, IThemeAware, ILanguageAware
{
        private List<ProfileInfo> _profiles = new();
        private bool _loadingProfiles;
        private bool _loading = true;
        private bool? _twoRow;
        private bool? _short;

        public ObservableCollection<ItemInfo> View { get; } = new();

        public ItemsPage()
        {
            InitializeComponent();
            NavigationCacheMode = Microsoft.UI.Xaml.Navigation.NavigationCacheMode.Required;
            App.Services.State.Changed += OnStateChanged;
            Loaded += OnLoaded;
            Loaded += (_, _) => ApplyDensity(ActualWidth, ActualHeight);
            // 行模板按需实例化，且会被回收复用；每次换内容时按当前语言刷新其中的静态文案。
            ItemsList.ContainerContentChanging += (_, e) =>
            {
                if (!e.InRecycleQueue && e.ItemContainer is DependencyObject container)
                    Localization.Apply(container);
            };
            SizeChanged += (_, e) => ApplyDensity(e.NewSize.Width, e.NewSize.Height);
            Responsive.Watch(this, 640, narrow =>
                ViewCountText.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible);
        }
}
