using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using GamePerfCenter.Services;

namespace GamePerfCenter.Helpers;

/// <summary>
/// 代码里需要按主题取 token 时使用。ThemeDictionaries 在合并字典内，
/// 不能直接从 Application.Resources 取，否则会拿到 null 或透明色。
/// </summary>
public static class ThemeResources
{
    public static Brush Get(string key)
    {
        // 高对比度优先于深/浅色：系统换主题时 XAML 里的 ThemeResource 会自动切换，
        // 代码侧取色必须走同一本字典，否则会出现半套系统色、半套品牌色。
        var themeKey = ThemeService.IsHighContrast
            ? "HighContrast"
            : ThemeService.IsDark ? "Default" : "Light";
        return Find(Application.Current.Resources, themeKey, key)
               ?? new SolidColorBrush(Colors.Transparent);
    }

    private static Brush? Find(ResourceDictionary dictionary, string themeKey, string key)
    {
        try
        {
            if (dictionary.ThemeDictionaries.TryGetValue(themeKey, out var entry) &&
                entry is ResourceDictionary themed &&
                themed.TryGetValue(key, out var value) && value is Brush brush)
                return brush;

            foreach (var merged in dictionary.MergedDictionaries)
            {
                var found = Find(merged, themeKey, key);
                if (found is not null) return found;
            }
        }
        catch
        {
            // 主题资源字典尚未合并时无法覆盖画刷，保持系统默认色即可。
        }
        return null;
    }
}
