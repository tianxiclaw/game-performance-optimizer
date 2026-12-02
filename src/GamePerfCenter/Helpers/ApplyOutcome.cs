using System.Text;
using GamePerfCenter.Core.Models;
using GamePerfCenter.Services;

namespace GamePerfCenter.Helpers;

/// <summary>
/// Core 应用结果的展示视图：只做文案拼接，不复制结果字段。
/// 优化项页与概览页共用同一份消息，避免两边对备份、还原点与回读证据各说各话。
/// </summary>
internal static class ApplyOutcome
{
    public static string Message(OptimizationApplyResult result)
    {
        var sb = new StringBuilder(Localization.F("成功 {0} 项 · 失败 {1} 项", result.Ok, result.Fail));

        if (!string.IsNullOrWhiteSpace(result.Backup))
            sb.Append('\n').Append(Localization.F("备份：{0}", result.Backup));
        if (!string.IsNullOrWhiteSpace(result.RegDir))
            sb.Append('\n').Append(Localization.F(".reg 快照：{0}", result.RegDir));
        if (result.RestorePointCreated)
            sb.Append('\n').Append(Localization.T("已创建系统还原点。"));
        else if (!string.IsNullOrWhiteSpace(result.RestorePointMessage))
            sb.Append('\n').Append(Localization.F("还原点未创建：{0}", result.RestorePointMessage));

        if (result.Verifications.Count > 0)
        {
            var verified = result.Verifications.Count(v => v.Ok);
            sb.Append('\n').Append(Localization.F("回读校验：{0}/{1} 项一致",
                verified, result.Verifications.Count));
            if (result.Verifications.FirstOrDefault(v => !v.Ok) is { } mismatch)
            {
                sb.Append('\n').Append(Localization.F("回读不一致：{0}（期望 {1}，实际 {2}）",
                    mismatch.Name ?? mismatch.Id ?? "", mismatch.Expected ?? "", mismatch.Actual ?? ""));
            }
        }

        return sb.ToString();
    }
}
