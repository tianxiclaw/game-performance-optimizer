namespace GamePerfCenter.Core.Services;

/// <summary>备份保留策略：只提供可选项与归一化，实际删除仍由界面确认后执行。</summary>
public static class BackupPolicy
{
    public const int DefaultKeep = 10;

    /// <summary>设置页允许的保留份数；超出范围时回退默认值。</summary>
    public static readonly int[] KeepOptions = { 5, 10, 20, 30 };

    public static int NormalizeKeep(int value)
        => KeepOptions.Contains(value) ? value : DefaultKeep;
}