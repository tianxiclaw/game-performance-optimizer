using System.Text.Json;

namespace GamePerfCenter.Core.Models;

/// <summary>
/// 引擎与内核的通用回执：成功与否、附带消息，以及若干计数字段。
/// 引擎返回的是一段 JSON，但这份形状不该漏到界面上——调用方只看这个类型。
/// </summary>
public sealed record EngineReply(bool Ok, string Message, IReadOnlyDictionary<string, int> Counts)
{
    private static readonly IReadOnlyDictionary<string, int> Empty =
        new Dictionary<string, int>(StringComparer.Ordinal);

    private static readonly EngineReply Success = new(true, "", Empty);

    private static readonly string[] MessageKeys = { "Message", "Error", "Detail" };

    /// <summary>读取某个计数字段；缺失或非数字时按 0 处理。</summary>
    public int this[string name] => Counts.TryGetValue(name, out var value) ? value : 0;

    /// <summary>
    /// 把引擎/内核的 JSON 回执解析成固定形状。
    /// 缺 Ok 字段视为成功，兼容不回 Ok 的旧命令。
    /// </summary>
    public static EngineReply Parse(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return Success;

        var ok = true;
        if (root.TryGetProperty("Ok", out var okElement))
        {
            // 「Ok」有两种含义：游戏类命令是布尔，还原类命令是成功计数。
            // 计数形态下成败由 Fail 决定，否则部分失败会被误报成成功。
            if (okElement.ValueKind == JsonValueKind.False) ok = false;
            else if (okElement.ValueKind == JsonValueKind.Number &&
                     root.TryGetProperty("Fail", out var failElement) &&
                     TryReadInt(failElement, out var failures)) ok = failures == 0;
        }

        var message = "";
        foreach (var key in MessageKeys)
        {
            if (!root.TryGetProperty(key, out var value) || value.ValueKind != JsonValueKind.String) continue;
            message = value.GetString() ?? "";
            if (message.Length > 0) break;
        }

        Dictionary<string, int>? counts = null;
        foreach (var property in root.EnumerateObject())
        {
            if (!TryReadInt(property.Value, out var number)) continue;
            counts ??= new Dictionary<string, int>(StringComparer.Ordinal);
            counts[property.Name] = number;
        }

        return new EngineReply(ok, message, counts ?? Empty);
    }

    private static bool TryReadInt(JsonElement element, out int value)
    {
        value = 0;
        return element.ValueKind switch
        {
            JsonValueKind.Number => element.TryGetInt32(out value),
            JsonValueKind.String => int.TryParse(element.GetString(), out value),
            _ => false
        };
    }
}
