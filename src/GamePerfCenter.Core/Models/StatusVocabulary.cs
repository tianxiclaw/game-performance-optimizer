namespace GamePerfCenter.Core.Models;

/// <summary>
/// 优化项状态与风险的唯一解码口。
/// 引擎只输出短字符串（ok / no / checking / na、low / med / high），
/// 界面、CLI 与统计都必须经这里取值，避免各自维护一套判定与文案 key。
/// </summary>
public static class OptimizationStatus
{
    public const string Applied = "ok";
    public const string Pending = "no";
    public const string Checking = "checking";
    public const string NotApplicable = "na";

    public static string Normalize(string? status) => status?.Trim().ToLowerInvariant() switch
    {
        "ok" or "applied" => Applied,
        "no" or "pending" => Pending,
        "checking" => Checking,
        "na" or "n/a" or "notapplicable" => NotApplicable,
        _ => status?.Trim().ToLowerInvariant() ?? ""
    };

    public static bool IsApplied(string? status) => Normalize(status) == Applied;
    public static bool IsPending(string? status) => Normalize(status) == Pending;
    /// <summary>需要用户关注或等待：待优化 + 检测中。</summary>
    public static bool IsActionable(string? status) => Normalize(status) is Pending or Checking;

    /// <summary>状态对应的中文词条 key，交给 Localization 按当前语言渲染。</summary>
    public static string TextKey(string? status) => Normalize(status) switch
    {
        Applied => "已生效",
        Pending => "待优化",
        Checking => "检测中",
        _ => "不适用"
    };

    /// <summary>历史目录里中风险写作 med，入口处统一成 mid。</summary>
    public static string NormalizeRisk(string? risk) => risk?.Trim().ToLowerInvariant() switch
    {
        "med" or "medium" => "mid",
        "low" => "low",
        "mid" => "mid",
        "high" => "high",
        _ => risk?.Trim().ToLowerInvariant() ?? ""
    };

    public static bool IsLowRisk(string? risk) => NormalizeRisk(risk) == "low";
    public static bool IsHighRisk(string? risk) => NormalizeRisk(risk) == "high";

    public static int RiskRank(string? risk) => NormalizeRisk(risk) switch
    {
        "low" => 0,
        "mid" => 1,
        "high" => 2,
        _ => 3
    };

    public static string RiskTextKey(string? risk) => NormalizeRisk(risk) switch
    {
        "low" => "低风险",
        "mid" => "中风险",
        "high" => "高风险",
        _ => "未知风险"
    };

    /// <summary>低风险且仍待处理：一键优化与“选择推荐项”共用同一条判定。</summary>
    public static bool IsRecommended(string? risk, string? status)
        => IsLowRisk(risk) && IsActionable(status);

    public static OptimizationCounts Count(IEnumerable<string?> statuses)
    {
        var total = 0;
        var applied = 0;
        var pending = 0;
        var notApplicable = 0;
        var checking = 0;
        foreach (var raw in statuses)
        {
            total++;
            switch (Normalize(raw))
            {
                case Applied: applied++; break;
                case Pending: pending++; break;
                case Checking: checking++; break;
                case NotApplicable: notApplicable++; break;
            }
        }
        return new OptimizationCounts(total, applied, pending, notApplicable, checking);
    }
}

public readonly record struct OptimizationCounts(
    int Total, int Applied, int Pending, int NotApplicable, int Checking)
{
    public int Actionable => Pending + Checking;
}

/// <summary>诊断严重度的唯一解码口。引擎用 Green / Yellow / Red / Gray 书写。</summary>
public static class DiagnosticLevel
{
    public static string Normalize(string? level) => level?.Trim().ToLowerInvariant() switch
    {
        "ok" or "green" or "good" => "ok",
        "warn" or "warning" or "yellow" => "warn",
        "bad" or "red" or "error" => "bad",
        "info" or "blue" or "cyan" => "info",
        _ => level?.Trim().ToLowerInvariant() ?? ""
    };

    public static bool IsOk(string? level) => Normalize(level) == "ok";
    public static bool IsWarn(string? level) => Normalize(level) == "warn";
    public static bool IsBad(string? level) => Normalize(level) == "bad";

    public static string TextKey(string? level) => Normalize(level) switch
    {
        "ok" => "正常",
        "warn" => "注意",
        "bad" => "警告",
        "info" => "信息",
        _ => ""
    };
}
