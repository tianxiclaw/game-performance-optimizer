using System.Text.Json;
using GamePerfCenter.Core.Models;
using static GamePerfCenter.Tests.Harness;

namespace GamePerfCenter.Tests;

/// <summary>引擎回执解析：两种 Ok 形态、消息回退与计数字段。</summary>
internal static class EngineReplyTests
{
    internal static void Run()
    {
        // 游戏类命令：Ok 是布尔
        var okBool = EngineReply.Parse(JsonDocument.Parse("""{"Ok":true,"Message":"已启动"}""").RootElement);
        Check("回执 布尔 Ok 成功", okBool.Ok);
        Equal("回执 读取 Message", "已启动", okBool.Message);

        var failed = EngineReply.Parse(JsonDocument.Parse("""{"Ok":false,"Message":"找不到游戏"}""").RootElement);
        Check("回执 布尔 Ok 失败", !failed.Ok);
        Equal("回执 失败消息", "找不到游戏", failed.Message);

        // 还原类命令：Ok 是成功计数，成败看 Fail
        var counted = EngineReply.Parse(JsonDocument.Parse(
            """{"Ok":7,"Fail":0,"File":"backup_1.json","Records":7}""").RootElement);
        Check("回执 计数形态且无失败视为成功", counted.Ok);
        Equal("回执 读取成功计数", 7, counted["Ok"]);
        Equal("回执 读取记录数", 7, counted["Records"]);

        var partial = EngineReply.Parse(JsonDocument.Parse("""{"Ok":3,"Fail":2}""").RootElement);
        Check("回执 计数形态有失败则判失败", !partial.Ok);
        Equal("回执 读取失败计数", 2, partial["Fail"]);

        // 缺字段与异常形状
        var noOk = EngineReply.Parse(JsonDocument.Parse("""{"Records":1}""").RootElement);
        Check("回执 缺 Ok 字段按成功处理", noOk.Ok);
        Equal("回执 缺计数字段读作 0", 0, noOk["Fail"]);

        Check("回执 非对象按成功处理", EngineReply.Parse(JsonDocument.Parse("""[]""").RootElement).Ok);

        // 消息回退顺序：Message 优先，其次 Error / Detail
        var fallback = EngineReply.Parse(JsonDocument.Parse("""{"Error":"磁盘只读"}""").RootElement);
        Equal("回执 Message 缺失时回退 Error", "磁盘只读", fallback.Message);

        // 字符串形态的数字也要能读
        var stringy = EngineReply.Parse(JsonDocument.Parse("""{"Ok":"5","Fail":"0"}""").RootElement);
        Check("回执 字符串数字判成功", stringy.Ok);
        Equal("回执 字符串数字可读", 5, stringy["Ok"]);
    }
}
