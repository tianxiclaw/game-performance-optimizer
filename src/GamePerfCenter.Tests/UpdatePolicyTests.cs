using GamePerfCenter.Core.Services;
using static GamePerfCenter.Tests.Harness;

namespace GamePerfCenter.Tests;

/// <summary>启动自动检查更新的节流与去重策略。</summary>
internal static class UpdatePolicyTests
{
    internal static void Run()
    {
        var now = new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);

        // 从未检查过：应该查
        Check("更新 从未检查过应自动查", UpdatePolicy.ShouldAutoCheck("", now));
        Check("更新 空字符串视为从未检查", UpdatePolicy.ShouldAutoCheck("   ", now));

        // 时间戳坏掉时宁可多查一次，不要永远不查
        Check("更新 时间戳无法解析时仍要查", UpdatePolicy.ShouldAutoCheck("not-a-date", now));

        // 刚查过：节流窗口内不查
        var justNow = now.AddMinutes(-5).ToString("O");
        Check("更新 五分钟前查过则跳过", !UpdatePolicy.ShouldAutoCheck(justNow, now));

        // 边界：刚好 24 小时应该查，差一分钟不查
        var exactly = now.AddHours(-24).ToString("O");
        Check("更新 满 24 小时应自动查", UpdatePolicy.ShouldAutoCheck(exactly, now));
        var almost = now.AddHours(-24).AddMinutes(1).ToString("O");
        Check("更新 差一分钟不查", !UpdatePolicy.ShouldAutoCheck(almost, now));

        // 时钟被往回调（未来时间戳）也要能查，否则会永久跳过
        var future = now.AddDays(3).ToString("O");
        Check("更新 时钟回拨后仍要查", UpdatePolicy.ShouldAutoCheck(future, now));

        // 忽略版本：同一版本不再提示，更高版本重新提示
        Check("更新 无忽略记录时提示", UpdatePolicy.ShouldNotify("v26.6", ""));
        Check("更新 忽略同一版本后不再提示", !UpdatePolicy.ShouldNotify("v26.6", "v26.6"));
        Check("更新 出现更高版本时重新提示", UpdatePolicy.ShouldNotify("v26.7", "v26.6"));
        Check("更新 忽略的版本更高时不回退提示", !UpdatePolicy.ShouldNotify("v26.5", "v26.6"));
        Check("更新 无最新版本时不提示", !UpdatePolicy.ShouldNotify("", "v26.6"));
        Check("更新 v 前缀与无前缀等价", !UpdatePolicy.ShouldNotify("26.6", "v26.6"));
    }
}
