// 无外部依赖的功能测试：覆盖 Core 纯逻辑、守护脚本与仓库级源码门禁。
// 运行：dotnet run --project src/GamePerfCenter.Tests -c Release
// 约定：退出码 0 表示全部通过，1 表示存在失败。

using GamePerfCenter.Tests;

Harness.Reset();
CoreLogicTests.Run();
EngineReplyTests.Run();
UpdatePolicyTests.Run();
GuardTests.Run();
RepoGateTests.Run();

Console.WriteLine($"通过 {Harness.Passed} 项，失败 {Harness.Failed.Count} 项。");
if (Harness.Failed.Count == 0) return 0;

foreach (var failure in Harness.Failed) Console.WriteLine("FAIL " + failure);
return 1;
