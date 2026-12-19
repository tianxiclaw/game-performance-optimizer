namespace GamePerfCenter.Tests;

/// <summary>自研断言计数器：不引入测试框架依赖，失败只累计不中断，最后统一退出码。</summary>
internal static class Harness
{
    private static readonly List<string> Failures = new();
    private static int _passed;

    internal static IReadOnlyList<string> Failed => Failures;
    internal static int Passed => _passed;

    internal static void Reset()
    {
        Failures.Clear();
        _passed = 0;
    }

    internal static void Check(string name, bool ok, string? detail = null)
    {
        if (ok)
        {
            _passed++;
            return;
        }
        Failures.Add(detail is null ? name : $"{name} -> {detail}");
    }

    internal static void Equal<T>(string name, T expected, T actual)
        => Check(name, EqualityComparer<T>.Default.Equals(expected, actual),
            $"expected={expected}, actual={actual}");
}
