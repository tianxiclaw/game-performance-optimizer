using System.Globalization;
using System.Text.Json;
using GamePerfCenter.Core.Infrastructure;
using GamePerfCenter.Core.Models;

namespace GamePerfCenter.Core.Services;

/// <summary>
/// 还原后的回读比对：把注册表的实际值与备份里的原值对照。
/// 只做纯比较，不读写系统，读值由调用方完成，便于单测。
/// </summary>
public static class RestoreVerification
{
    /// <summary>
    /// 比较一个注册表值。expectedExists=false 表示期望该值不存在。
    /// 返回 null 表示一致，否则返回可读的差异说明。
    /// </summary>
    public static string? CompareRegistry(string valueName, RegistryValueSnapshot actual,
        string? type, JsonElement? expected, bool expectedExists)
    {
        if (!expectedExists || expected is null)
            return actual.Exists ? $"{valueName} 仍存在（期望删除）" : null;

        if (string.Equals(type, "DWord", StringComparison.OrdinalIgnoreCase) ||
            expected.Value.ValueKind == JsonValueKind.Number)
        {
            var want = JsonValue.ToUInt32(expected) ?? 0;
            if (!actual.Exists) return $"{valueName} 缺失（期望 {want}）";
            var got = actual.AsUInt32();
            return want == got ? null : $"{valueName} 期望 {want}，实际 {got}";
        }

        var wantText = JsonValue.ToString(expected) ?? "";
        var gotText = actual.Exists ? ToText(actual.Value) : "";
        return string.Equals(wantText, gotText, StringComparison.OrdinalIgnoreCase)
            ? null
            : $"{valueName} 期望「{wantText}」，实际「{gotText}」";
    }

    private static string ToText(object? value) => value switch
    {
        null => "",
        string text => text,
        bool flag => flag ? "True" : "False",
        string[] lines => string.Join(" ", lines),
        byte[] bytes => Convert.ToHexString(bytes),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? ""
    };
}
