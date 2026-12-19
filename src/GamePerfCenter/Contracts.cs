namespace GamePerfCenter;

/// <summary>界面上会影响页面呈现的两类变化。</summary>
public enum AppearanceChange
{
    /// <summary>主题或材质切换，依赖主题资源的画刷需要重新取色。</summary>
    Theme,

    /// <summary>界面语言切换，代码里拼出来的文案与计数需要重新生成。</summary>
    Language
}

/// <summary>
/// 页面需要跟随主题或语言刷新时实现本接口。
/// 纯 XAML 绑定主题资源的页面不需要实现——没实现就是真的没有额外工作要做。
/// </summary>
public interface IAppearanceAware
{
    void OnAppearanceChanged(AppearanceChange change);
}
