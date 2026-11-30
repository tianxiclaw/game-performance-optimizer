using System.IO.Pipes;
using System.Text;

namespace GamePerfCenter.Services;

/// <summary>
/// 二次启动的唤醒通道：后启动的进程发现已有实例时，通过命名管道
/// 请第一个实例把窗口带回前台，然后自行退出，不再“点了图标没反应”。
/// 管道名不带 Global\ 前缀，只在当前登录会话内可见。
/// </summary>
internal static class ActivationChannel
{
    internal const string DefaultPipeName = "GamePerfCenter.Activate";

    /// <summary>尝试通知已有实例；第一个实例可能仍在创建管道，按短间隔重试到超时。</summary>
    internal static bool TrySignalExisting(int timeoutMs = 2000, string pipeName = DefaultPipeName)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < deadline)
        {
            try
            {
                using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.Out);
                client.Connect(400);
                using var writer = new StreamWriter(client, new UTF8Encoding(false)) { AutoFlush = true };
                writer.WriteLine("activate");
                return true;
            }
            catch (Exception)
            {
                // 管道尚未就绪或对端刚好忙：短暂等待后重试，超时后由调用方按旧行为退出。
                Thread.Sleep(120);
            }
        }
        return false;
    }

    /// <summary>在后台线程监听唤醒消息；每次收到消息调用一次回调。</summary>
    internal static void StartListening(Action onActivate, string pipeName = DefaultPipeName)
    {
        var thread = new Thread(() =>
        {
            while (true)
            {
                try
                {
                    using var server = new NamedPipeServerStream(pipeName, PipeDirection.In, 1,
                        PipeTransmissionMode.Byte, PipeOptions.None);
                    server.WaitForConnection();
                    using var reader = new StreamReader(server, Encoding.UTF8);
                    if (string.Equals(reader.ReadLine(), "activate", StringComparison.Ordinal))
                        onActivate();
                }
                catch (Exception ex)
                {
                    AppLog.Write("激活通道异常: " + ex.Message);
                    Thread.Sleep(500);
                }
            }
        })
        {
            IsBackground = true,
            Name = "GamePerfCenter.ActivationPipe"
        };
        thread.Start();
    }
}
