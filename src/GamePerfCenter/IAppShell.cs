using Microsoft.UI;

namespace GamePerfCenter;

/// <summary>
/// 页面对外壳的全部要求：导航、外观刷新与实时指标订阅。
/// 页面只依赖这一层，不认识 MainWindow 本身，单个页面可以在没有外壳时被构造与渲染。
/// </summary>
public interface IAppShell
{
    /// <summary>跳到另一个页面（用导航标签，与 Dock 上的参数一致）。</summary>
    void NavigateTo(string tag);

    /// <summary>重新应用主题；设置页改完主题后请求外壳刷新。</summary>
    void RefreshTheme();

    /// <summary>重新应用窗口材质。</summary>
    void RefreshMaterial();

    /// <summary>实时指标采样。页面订阅后由外壳按 250ms 推送。</summary>
    event Action<Models.LiveMetrics>? MetricsUpdated;

    /// <summary>最近一次采样值；页面重建时用它立刻填上，不必等下一个 250ms。</summary>
    Models.LiveMetrics? LatestMetrics { get; }

    /// <summary>取窗口标识：文件选择器需要它把对话框挂到本窗口上。</summary>
    WindowId AppWindowId { get; }
}
