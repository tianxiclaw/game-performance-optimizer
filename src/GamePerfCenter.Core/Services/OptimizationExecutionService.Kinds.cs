using System.Globalization;
using System.Text.Json;
using GamePerfCenter.Core.Infrastructure;
using GamePerfCenter.Core.Models;

namespace GamePerfCenter.Core.Services;

public sealed partial class OptimizationExecutionService
{
    /// <summary>
    /// 一种 Kind 的完整行为：应用、还原、回读、判定、预览与重启提示集中在一个条目里。
    /// 新增优化类型只改这里，不再同时维护五个 switch 和一份手写清单。
    /// </summary>
    private sealed record KindHandler
    {
        /// <summary>为 null 表示该 Kind 只能用于还原旧备份，不能从界面应用。</summary>
        public Func<OptimizationItem, OptimizationContext, bool, OptimizationBackupRecord>? Execute { get; init; }
        public Action<OptimizationBackupRecord>? Restore { get; init; }
        public Func<OptimizationBackupRecord, string?>? Inspect { get; init; }
        public Func<OptimizationItem, OptimizationBackupRecord, bool> Satisfied { get; init; } = (_, _) => false;
        public Func<OptimizationItem, OptimizationBackupRecord, string> Current { get; init; } =
            (_, r) => FormatValue(r.OV, r.OE ?? false);
        public bool Reboot { get; init; }
    }

    private Dictionary<string, KindHandler> BuildHandlers() => new(StringComparer.Ordinal)
    {
        ["reg"] = new KindHandler
        {
            Execute = (item, context, write) =>
            {
                var path = Require(item.P, "注册表路径");
                var name = Require(item.V, "注册表值名");
                var type = item.VT ?? "DWord";
                var original = ReadValue(path, name);
                if (write) WriteValue(path, name, item.TargetValue, type);
                return Record(item, "reg", r =>
                {
                    r.P = path; r.V = name; r.VT = type;
                    r.OV = ToElement(original.Value); r.OE = original.Exists;
                });
            },
            Restore = r =>
            {
                var path = r.GetString("P", "Path") ?? throw new InvalidOperationException("备份缺少路径");
                var name = r.GetString("V", "Name", "Value") ?? throw new InvalidOperationException("备份缺少值名");
                RestoreRegistryValue(path, name, r.GetString("VT") ?? "DWord", r.GetElement("OV"), r.OE ?? false);
            },
            Inspect = r =>
            {
                var path = r.GetString("P", "Path");
                var name = r.GetString("V", "Name", "Value");
                if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(name)) return null;
                return CheckRegistry(path!, name!, r.GetString("VT") ?? "DWord", r.GetElement("OV"), r.OE ?? false);
            },
            Satisfied = (item, record) => ValueMatches(record.OV, item.TargetValue, item.VT)
        },

        ["reg2"] = new KindHandler
        {
            Execute = (item, context, write) =>
            {
                var path = Require(item.P, "注册表路径");
                var name = Require(item.V, "注册表值名");
                var name2 = Require(item.V2, "第二个注册表值名");
                var type = item.VT ?? "DWord";
                var original = ReadValue(path, name);
                var original2 = ReadValue(path, name2);
                if (write)
                {
                    WriteValue(path, name, item.TargetValue, type);
                    try
                    {
                        WriteValue(path, name2, item.TargetValue2, type);
                    }
                    catch
                    {
                        // 第二个值写入失败时回滚第一个，避免留下没有备份记录的部分修改。
                        try { RestoreRegistryValue(path, name, type, ToElement(original.Value), original.Exists); }
                        catch (Exception rollbackEx)
                        {
                            CoreDiagnostics.Log($"回滚注册表值失败 {path}\\{name}: {rollbackEx.Message}");
                        }
                        throw;
                    }
                }
                return Record(item, "reg2", r =>
                {
                    r.P = path; r.V = name; r.V2 = name2; r.VT = type;
                    r.OV = ToElement(original.Value); r.OV2 = ToElement(original2.Value);
                    r.OE = original.Exists; r.OE2 = original2.Exists;
                });
            },
            Restore = r =>
            {
                var path = r.GetString("P", "Path") ?? throw new InvalidOperationException("备份缺少路径");
                var name = r.GetString("V", "Name");
                var name2 = r.GetString("V2", "Name2");
                var type = r.GetString("VT") ?? "DWord";
                if (!string.IsNullOrWhiteSpace(name))
                    RestoreRegistryValue(path, name, type, r.GetElement("OV"), r.OE ?? false);
                if (!string.IsNullOrWhiteSpace(name2))
                    RestoreRegistryValue(path, name2, type, r.GetElement("OV2"), r.OE2 ?? false);
            },
            Inspect = r =>
            {
                var path = r.GetString("P", "Path");
                if (string.IsNullOrWhiteSpace(path)) return null;
                var type = r.GetString("VT") ?? "DWord";
                var first = r.GetString("V", "Name");
                if (!string.IsNullOrWhiteSpace(first))
                {
                    var diff = CheckRegistry(path!, first!, type, r.GetElement("OV"), r.OE ?? false);
                    if (diff is not null) return diff;
                }
                var second = r.GetString("V2", "Name2");
                if (!string.IsNullOrWhiteSpace(second))
                    return CheckRegistry(path!, second!, type, r.GetElement("OV2"), r.OE2 ?? false);
                return null;
            },
            Satisfied = (item, record) =>
                ValueMatches(record.OV, item.TargetValue, item.VT) &&
                ValueMatches(record.OV2, item.TargetValue2, item.VT),
            Current = (item, record) =>
                $"{FormatValue(record.OV, record.OE ?? false)} / " +
                $"{item.V2}={FormatValue(record.OV2, record.OE2 ?? false)}"
        },

        ["regdel"] = new KindHandler
        {
            Execute = (item, context, write) =>
            {
                var path = Require(item.P, "注册表路径");
                var name = Require(item.V, "注册表值名");
                var original = ReadValue(path, name);
                if (write && original.Exists) DeleteValue(path, name);
                return Record(item, "regdel", r =>
                {
                    r.P = path; r.V = name;
                    r.OV = ToElement(original.Value); r.OE = original.Exists;
                });
            },
            Restore = r =>
            {
                var path = r.GetString("P", "Path");
                var name = r.GetString("V", "Name");
                if (!string.IsNullOrWhiteSpace(path) && !string.IsNullOrWhiteSpace(name) &&
                    (r.OE ?? false) && r.OV is not null)
                    WriteValue(path, name, r.GetElement("OV"), "DWord");
            },
            Inspect = r =>
            {
                // 只有“原本存在”的才写回，其余情况还原不会动它，因此没有可校验项。
                if (!(r.OE ?? false) || r.OV is null) return null;
                var path = r.GetString("P", "Path");
                var name = r.GetString("V", "Name");
                return string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(name)
                    ? null
                    : CheckRegistry(path!, name!, null, r.GetElement("OV"), true);
            },
            Satisfied = (item, record) => !(record.OE ?? false),
            Current = (item, record) =>
                (record.OE ?? false) ? $"残留值={JsonValue.ToString(record.OV)}" : "已移除"
        },

        ["drr"] = new KindHandler
        {
            Execute = (item, context, write) =>
            {
                const string path = GraphicsDrivers;
                const string name = "DrrMigrationControl";
                var original = ReadValue(path, name);
                if (write) WriteUInt32(path, name, item.TargetUInt32 ?? 0);
                return Record(item, "drr", r =>
                {
                    r.P = path; r.OV = ToElement(original.Value); r.OE = original.Exists;
                });
            },
            Restore = r =>
            {
                var path = r.GetString("P", "Path") ?? GraphicsDrivers;
                RestoreRegistryValue(path, "DrrMigrationControl", "DWord", r.GetElement("OV"), r.OE ?? false);
            },
            Inspect = r => CheckRegistry(r.GetString("P", "Path") ?? GraphicsDrivers, "DrrMigrationControl",
                "DWord", r.GetElement("OV"), r.OE ?? false),
            Satisfied = (item, record) =>
                (JsonValue.ToUInt32(record.OV) ?? 0) == (item.TargetUInt32 ?? 0),
            Reboot = true
        },

        ["pnpclean"] = new KindHandler
        {
            Execute = (item, context, write) =>
            {
                const string path = PnpCleanPath;
                const string name = "Autorun";
                var original = ReadValue(path, name);
                if (write) WriteUInt32(path, name, item.TargetUInt32 ?? 0);
                return Record(item, "pnpclean", r =>
                {
                    r.P = path; r.OV = ToElement(original.Value); r.OE = original.Exists;
                });
            },
            Restore = r =>
            {
                var path = r.GetString("P", "Path") ?? PnpCleanPath;
                RestoreRegistryValue(path, "Autorun", "DWord", r.GetElement("OV"), r.OE ?? false);
            },
            Inspect = r => CheckRegistry(r.GetString("P", "Path") ?? PnpCleanPath, "Autorun",
                "DWord", r.GetElement("OV"), r.OE ?? false),
            Satisfied = (item, record) =>
                (JsonValue.ToUInt32(record.OV) ?? 0) == (item.TargetUInt32 ?? 0),
            Reboot = true
        },

        ["svc"] = new KindHandler
        {
            Execute = (item, context, write) =>
            {
                var services = item.SV.Where(s => !string.IsNullOrWhiteSpace(s)).ToArray();
                if (services.Length == 0) throw new InvalidOperationException("服务列表为空");
                var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var service in services)
                {
                    var start = ReadValue($@"HKLM:\SYSTEM\CurrentControlSet\Services\{service}", "Start");
                    map[service] = (start.Exists ? start.AsUInt32() : 3).ToString(CultureInfo.InvariantCulture);
                    if (write)
                    {
                        try { PowerShellRunner.Execute("sc.exe", new[] { "stop", service }, TimeSpan.FromSeconds(20)); }
                        catch (Exception ex) { CoreDiagnostics.Log($"停止服务失败 {service}: {ex.Message}"); }
                    }
                }

                if (write)
                {
                    var target = StartValue(item.TargetText);
                    try
                    {
                        foreach (var service in services)
                            WriteUInt32($@"HKLM:\SYSTEM\CurrentControlSet\Services\{service}", "Start", target);
                    }
                    catch
                    {
                        // 写入失败时恢复启动类型，并重新启动之前处于自动/系统启动的服务。
                        foreach (var (service, previous) in map)
                        {
                            try
                            {
                                WriteUInt32($@"HKLM:\SYSTEM\CurrentControlSet\Services\{service}",
                                    "Start", StartValue(previous));
                            }
                            catch (Exception rollbackEx)
                            {
                                CoreDiagnostics.Log($"恢复服务启动类型失败 {service}: {rollbackEx.Message}");
                            }
                            if (StartValue(previous) <= 2)
                            {
                                try
                                {
                                    PowerShellRunner.Execute("sc.exe", new[] { "start", service },
                                        TimeSpan.FromSeconds(20));
                                }
                                catch (Exception startEx)
                                {
                                    CoreDiagnostics.Log($"重新启动服务失败 {service}: {startEx.Message}");
                                }
                            }
                        }
                        throw;
                    }
                }

                return Record(item, "svc", r => r.SV = ToElement(map));
            },
            Restore = r =>
            {
                var map = ReadServiceMap(r.GetElement("SV", "Services"));
                foreach (var (service, value) in map)
                {
                    var start = StartValue(value);
                    // 旧备份曾把 DiagTrack 记为 Disabled；禁用会导致系统 UI 卡顿，必须拦截。
                    if (string.Equals(service, "DiagTrack", StringComparison.OrdinalIgnoreCase) && start == 4)
                        continue;
                    WriteUInt32($@"HKLM:\SYSTEM\CurrentControlSet\Services\{service}", "Start", start);
                }
            },
            Inspect = r =>
            {
                var map = ReadServiceMap(r.GetElement("SV", "Services"));
                foreach (var (service, value) in map)
                {
                    var want = StartValue(value);
                    // 与 Restore 一致：旧备份里的 DiagTrack=4 会被拦截，不校验。
                    if (string.Equals(service, "DiagTrack", StringComparison.OrdinalIgnoreCase) && want == 4)
                        continue;
                    var got = ReadValue($@"HKLM:\SYSTEM\CurrentControlSet\Services\{service}", "Start").AsUInt32();
                    if (got != want) return $"{service} 的 Start 期望 {want}，实际 {got}";
                }
                return null;
            },
            Satisfied = (item, record) =>
            {
                var map = ReadServiceMap(record.SV);
                if (map.Count == 0) return false;
                var target = item.TargetText ?? "Manual";
                return string.Equals(target, "Disabled", StringComparison.OrdinalIgnoreCase)
                    ? map.Values.All(v => StartValue(v) == 4)
                    : map.Values.All(v => StartValue(v) != 2);
            },
            Current = (item, record) =>
            {
                var map = ReadServiceMap(record.SV);
                var manual = map.Values.Count(v => StartValue(v) == 3);
                return $"{manual}/{map.Count} 个服务为手动启动";
            }
        },

        ["svcquota"] = new KindHandler
        {
            Restore = r =>
            {
                var map = ReadServiceMap(r.GetElement("SV", "Services"));
                foreach (var (service, _) in map)
                {
                    try
                    {
                        DeleteValue($@"HKLM:\SYSTEM\CurrentControlSet\Services\{service}", "Priority");
                        DeleteValue($@"HKLM:\SYSTEM\CurrentControlSet\Services\{service}", "DelayedAutoStart");
                    }
                    catch (Exception ex)
                    {
                        CoreDiagnostics.Log($"清理服务配额残留失败 {service}: {ex.Message}");
                    }
                    try
                    {
                        PowerShellRunner.Execute("schtasks.exe",
                            new[] { "/Delete", "/TN", $"SvcQuota_{service}", "/F" }, TimeSpan.FromSeconds(20));
                    }
                    catch (Exception ex)
                    {
                        CoreDiagnostics.Log($"删除服务配额计划任务失败 {service}: {ex.Message}");
                    }
                }
            },
            Inspect = r =>
            {
                var map = ReadServiceMap(r.GetElement("SV", "Services"));
                foreach (var (service, _) in map)
                {
                    var key = $@"HKLM:\SYSTEM\CurrentControlSet\Services\{service}";
                    if (ReadValue(key, "Priority").Exists) return $"{service} 的 Priority 仍存在";
                    if (ReadValue(key, "DelayedAutoStart").Exists) return $"{service} 的 DelayedAutoStart 仍存在";
                }
                return null;
            }
        },

        ["power"] = new KindHandler
        {
            Execute = (item, context, write) =>
            {
                var sub = Require(item.SK, "电源子组");
                var setting = Require(item.SE, "电源设置项");
                var (queryOk, ac, dc) = PowerCfg.QueryValue(sub, setting);
                if (!queryOk) throw new InvalidOperationException("powercfg 读不到该电源项");
                if (write)
                {
                    PowerCfg.SetValue(sub, setting,
                        item.AC is null ? null : unchecked((uint)item.AC.Value),
                        item.DC is null ? null : unchecked((uint)item.DC.Value));
                }
                return Record(item, "power", r =>
                {
                    r.Sub = PowerCfg.Resolve(sub); r.Set = PowerCfg.Resolve(setting);
                    r.OAC = ToElement(ac); r.ODC = ToElement(dc);
                });
            },
            Restore = r =>
            {
                var sub = r.GetString("Sub", "SK");
                var setting = r.GetString("Set", "SE");
                if (string.IsNullOrWhiteSpace(sub) || string.IsNullOrWhiteSpace(setting)) return;
                PowerCfg.SetValue(sub, setting,
                    JsonValue.ToUInt32(r.GetElement("OAC")),
                    JsonValue.ToUInt32(r.GetElement("ODC")));
            },
            Inspect = r =>
            {
                var sub = r.GetString("Sub", "SK");
                var setting = r.GetString("Set", "SE");
                if (string.IsNullOrWhiteSpace(sub) || string.IsNullOrWhiteSpace(setting)) return null;
                var query = PowerCfg.QueryValue(sub!, setting!);
                if (!query.Ok) return null; // 读不到时不误报，避免把“查不了”当成“没还原”。
                var wantAc = JsonValue.ToUInt32(r.GetElement("OAC"));
                var wantDc = JsonValue.ToUInt32(r.GetElement("ODC"));
                if (wantAc is not null && query.Ac != wantAc)
                    return $"电源设置 {setting} 交流值期望 {wantAc}，实际 {query.Ac}";
                if (wantDc is not null && query.Dc != wantDc)
                    return $"电源设置 {setting} 电池值期望 {wantDc}，实际 {query.Dc}";
                return null;
            },
            Satisfied = (item, record) =>
            {
                var ac = JsonValue.ToUInt32(record.OAC);
                var dc = JsonValue.ToUInt32(record.ODC);
                return ac is not null && dc is not null &&
                       ac == (uint?)item.AC && dc == (uint?)item.DC;
            },
            Current = (item, record) =>
                $"AC={JsonValue.ToUInt32(record.OAC)?.ToString() ?? "?"}/DC=" +
                $"{JsonValue.ToUInt32(record.ODC)?.ToString() ?? "?"}"
        },

        ["scheme"] = new KindHandler
        {
            Execute = (item, context, write) =>
            {
                var active = PowerCfg.GetActiveScheme() ?? throw new InvalidOperationException("无法读取当前电源方案");
                var target = PowerCfg.Resolve(Require(item.TG, "目标电源方案"));
                var already = string.Equals(active, target, StringComparison.OrdinalIgnoreCase);
                string? newGuid = null;
                if (write && !already)
                {
                    var guid = target;
                    if (!PowerCfg.SchemeExists(target)) guid = PowerCfg.DuplicateScheme(target);
                    PowerCfg.SetActive(guid);
                    var now = PowerCfg.GetActiveScheme();
                    if (!string.Equals(now, guid, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException($"校验不一致: 期望 {guid}, 实际 {now}");
                    newGuid = guid;
                }
                return Record(item, "scheme", r =>
                {
                    r.OG = active; r.NG = newGuid; r.UC = already;
                });
            },
            Restore = r =>
            {
                if (!(r.UC ?? false) && !string.IsNullOrWhiteSpace(r.OG))
                    PowerCfg.SetActive(r.OG!);
            },
            Inspect = r =>
            {
                if ((r.UC ?? false) || string.IsNullOrWhiteSpace(r.OG)) return null;
                var active = PowerCfg.GetActiveScheme();
                return string.Equals(active, r.OG, StringComparison.OrdinalIgnoreCase)
                    ? null
                    : $"活动电源方案期望 {r.OG}，实际 {active ?? "未知"}";
            },
            Satisfied = (item, record) => record.UC ?? false,
            Current = (item, record) => (record.UC ?? false) ? "已是目标方案" : "当前方案"
        },

        ["display"] = new KindHandler
        {
            Execute = (item, context, write) =>
            {
                var device = Require(item.DID, "显示器设备名");
                var current = DisplaySettings.GetRefreshRate(device) ?? item.RR ?? 0;
                var target = item.MR ?? item.RR ?? current;
                if (write) DisplaySettings.ChangeRefreshRate(device, target);
                return Record(item, "display", r =>
                {
                    r.DID = device; r.DN = item.DN;
                    r.RR = ToElement(current); r.MR = ToElement(target);
                    r.W = ToElement(item.W); r.H = ToElement(item.H);
                });
            },
            Restore = r =>
            {
                var device = r.GetString("DID");
                var refresh = JsonValue.ToInt32(r.GetElement("RR")) ?? 0;
                if (!string.IsNullOrWhiteSpace(device) && refresh > 0)
                    DisplaySettings.ChangeRefreshRate(device, refresh);
            },
            Inspect = r =>
            {
                var device = r.GetString("DID");
                var want = JsonValue.ToInt32(r.GetElement("RR"));
                if (string.IsNullOrWhiteSpace(device) || want is null or <= 0) return null;
                var got = DisplaySettings.GetRefreshRate(device!);
                return got is null || got == want ? null : $"刷新率期望 {want}Hz，实际 {got}Hz";
            },
            Satisfied = (item, record) => (JsonValue.ToInt32(record.RR) ?? 0) >= (item.MR ?? 0),
            Current = (item, record) => $"当前{JsonValue.ToInt32(record.RR) ?? 0}Hz/最高{item.MR ?? 0}Hz"
        },

        ["gpupref"] = new KindHandler
        {
            Execute = (item, context, write) =>
            {
                var path = context.GpuPreferencesPath ?? _gpuPreferencesPath;
                var original = ReadValue(path, DwmExe);
                if (write) WriteValue(path, DwmExe, ToElement("GpuPreference=2"), "String");
                return Record(item, "gpupref", r =>
                {
                    r.Exe = DwmExe; r.OV = ToElement(original.Value); r.OE = original.Exists;
                });
            },
            Restore = r =>
            {
                var exe = r.GetString("Exe");
                if (string.IsNullOrWhiteSpace(exe)) return;
                var path = _gpuPreferencesPath;
                var value = JsonValue.ToString(r.GetElement("OV"));
                if (r.OE ?? false)
                {
                    if (!string.IsNullOrEmpty(value))
                        WriteValue(path, exe, ToElement(value), "String");
                }
                else
                {
                    DeleteValue(path, exe);
                }
            },
            Inspect = r =>
            {
                var exe = r.GetString("Exe");
                return string.IsNullOrWhiteSpace(exe)
                    ? null
                    : CheckRegistry(_gpuPreferencesPath, exe!, "String", r.GetElement("OV"), r.OE ?? false);
            },
            Satisfied = (item, record) =>
                (JsonValue.ToString(record.OV) ?? "").Contains("GpuPreference=2", StringComparison.OrdinalIgnoreCase)
        },

        ["intelpnp"] = new KindHandler
        {
            Execute = (item, context, write) =>
            {
                var path = context.IntelKey ?? throw new InvalidOperationException("无法定位 Intel 核显子键");
                return ApplyBitMask(item, "intelpnp", path, "PnPCapabilities", item.BM ?? PnpPowerBits, write);
            },
            Restore = r => RestoreBitMask(r, "PnPCapabilities"),
            Inspect = r => CheckBitMask(r, "PnPCapabilities"),
            Satisfied = (item, record) =>
                ((JsonValue.ToUInt32(record.OV) ?? 0) & (item.BM ?? PnpPowerBits)) != 0,
            Current = (item, record) => $"PnP={JsonValue.ToUInt32(record.OV) ?? 0}",
            Reboot = true
        },

        ["gpupnp"] = new KindHandler
        {
            Execute = (item, context, write) =>
            {
                var path = Require(item.SK, "独显子键路径");
                return ApplyBitMask(item, "gpupnp", path, "PnPCapabilities", item.BM ?? PnpPowerBits, write);
            },
            Restore = r => RestoreBitMask(r, "PnPCapabilities"),
            Inspect = r => CheckBitMask(r, "PnPCapabilities"),
            Satisfied = (item, record) =>
                ((JsonValue.ToUInt32(record.OV) ?? 0) & (item.BM ?? PnpPowerBits)) != 0,
            Current = (item, record) => $"PnP={JsonValue.ToUInt32(record.OV) ?? 0}",
            Reboot = true
        },

        ["intelftc"] = new KindHandler
        {
            Execute = (item, context, write) =>
            {
                var path = context.IntelKey ?? throw new InvalidOperationException("无法定位 Intel 核显子键");
                return ApplyBitMask(item, "intelftc", path, "FeatureTestControl", item.BM ?? 0, write);
            },
            Restore = r => RestoreBitMask(r, "FeatureTestControl"),
            Inspect = r => CheckBitMask(r, "FeatureTestControl"),
            Satisfied = (item, record) =>
                ((JsonValue.ToUInt32(record.OV) ?? 0) & (item.BM ?? 0)) != 0,
            Current = (item, record) => $"FTC=0x{(JsonValue.ToUInt32(record.OV) ?? 0):X8}"
        },

        ["inteldpst"] = new KindHandler
        {
            Restore = r => ClearBit(r, "FeatureTestControl", DpstBit),
            Inspect = r => CheckClearBit(r, "FeatureTestControl", DpstBit)
        },

        ["intelpsr"] = new KindHandler
        {
            Restore = r => ClearBit(r, "FeatureTestControl", PsrBit),
            Inspect = r => CheckClearBit(r, "FeatureTestControl", PsrBit)
        },

        ["inteldps"] = new KindHandler
        {
            Execute = (item, context, write) =>
            {
                var path = context.IntelKey ?? throw new InvalidOperationException("无法定位 Intel 核显子键");
                var original = ReadValue(path, "DisplayPowerSavings");
                if (write) WriteUInt32(path, "DisplayPowerSavings", 0);
                return Record(item, "inteldps", r =>
                {
                    r.SK = path; r.OV = ToElement(original.Value); r.OE = original.Exists;
                });
            },
            Restore = r =>
            {
                var path = r.GetString("SK", "SubKey");
                if (string.IsNullOrWhiteSpace(path)) return;
                RestoreRegistryValue(path!, "DisplayPowerSavings", "DWord", r.GetElement("OV"), r.OE ?? false);
            },
            Inspect = r =>
            {
                var path = r.GetString("SK", "SubKey");
                return string.IsNullOrWhiteSpace(path)
                    ? null
                    : CheckRegistry(path!, "DisplayPowerSavings", "DWord", r.GetElement("OV"), r.OE ?? false);
            },
            Satisfied = (item, record) => (record.OE ?? false) && (JsonValue.ToUInt32(record.OV) ?? 1) == 0,
            Current = (item, record) =>
                (record.OE ?? false) ? $"DPS={JsonValue.ToUInt32(record.OV) ?? 0}" : "未设置(驱动默认)",
            Reboot = true
        },

        ["tdrdelay"] = new KindHandler
        {
            Execute = (item, context, write) =>
            {
                const string path = GraphicsDrivers;
                var original = ReadValue(path, "TdrDelay");
                if (write) WriteUInt32(path, "TdrDelay", item.TargetUInt32 ?? 8);
                return Record(item, "tdrdelay", r =>
                {
                    r.P = path; r.OV = ToElement(original.Value); r.OE = original.Exists;
                });
            },
            Restore = r =>
            {
                var path = r.GetString("P", "Path") ?? GraphicsDrivers;
                RestoreRegistryValue(path, "TdrDelay", "DWord", r.GetElement("OV"), r.OE ?? false);
            },
            Inspect = r => CheckRegistry(r.GetString("P", "Path") ?? GraphicsDrivers, "TdrDelay",
                "DWord", r.GetElement("OV"), r.OE ?? false),
            Satisfied = (item, record) =>
                (JsonValue.ToUInt32(record.OV) ?? 0) >= (item.TargetUInt32 ?? 8),
            Current = (item, record) =>
                (record.OE ?? false) ? $"TDR={JsonValue.ToUInt32(record.OV) ?? 0}秒" : "未设置(默认2秒)",
            Reboot = true
        },

        ["nic"] = new KindHandler
        {
            Execute = (item, context, write) =>
            {
                var adapter = Require(item.A, "网卡名");
                var keyword = Require(item.K, "网卡属性名");
                var value = ReadNicValue(adapter, keyword)
                            ?? throw new InvalidOperationException($"网卡不支持该属性（{keyword}）");
                if (write) WriteNicValue(adapter, keyword, item.TargetValue);
                return Record(item, "nic", r =>
                {
                    r.A = adapter; r.K = keyword; r.OV = value; r.OE = true;
                });
            },
            Restore = r =>
            {
                var adapter = r.GetString("A", "Adapter");
                var keyword = r.GetString("K", "Keyword");
                var value = r.GetElement("OV");
                if (string.IsNullOrWhiteSpace(adapter) || string.IsNullOrWhiteSpace(keyword) || value is null)
                    return;
                WriteNicValue(adapter!, keyword!, value);
            },
            Inspect = r =>
            {
                var adapter = r.GetString("A", "Adapter");
                var keyword = r.GetString("K", "Keyword");
                if (string.IsNullOrWhiteSpace(adapter) || string.IsNullOrWhiteSpace(keyword)) return null;
                var got = ReadNicValue(adapter!, keyword!);
                var expected = r.GetElement("OV");
                var same = expected is null ? got is null : ValueMatches(got, expected, null);
                return same ? null : $"{keyword} 与备份原值不一致";
            },
            Satisfied = (item, record) =>
                string.Equals(JsonValue.ToString(record.OV), item.TargetText, StringComparison.OrdinalIgnoreCase),
            Current = (item, record) => JsonValue.ToString(record.OV) ?? "未设置"
        },

        ["nicpower"] = new KindHandler
        {
            Execute = (item, context, write) =>
            {
                var adapter = Require(item.A, "网卡名");
                var resolved = ResolveNicPower(adapter);
                if (!resolved.Supported)
                    throw new InvalidOperationException("该网卡不支持省电设置（无注册表键且无电源管理接口）");
                if (write)
                {
                    var target = item.TargetUInt32 ?? 24;
                    WriteNicPower(adapter, resolved, target);
                }
                return Record(item, "nicpower", r =>
                {
                    r.A = adapter; r.R = resolved.Path;
                    r.OV = ToElement(resolved.Value); r.OE = resolved.Exists;
                });
            },
            Restore = r =>
            {
                var adapter = r.GetString("A", "Adapter");
                var path = r.GetString("R", "RegPath");
                var value = JsonValue.ToUInt32(r.GetElement("OV")) ?? 0;
                if (!string.IsNullOrWhiteSpace(path))
                {
                    if (value == 0) DeleteValue(path!, "PnPCapabilities");
                    else WriteUInt32(path!, "PnPCapabilities", value);
                }
                else if (!string.IsNullOrWhiteSpace(adapter))
                {
                    var resolved = ResolveNicPower(adapter!);
                    if (resolved.Supported) WriteNicPower(adapter!, resolved, value);
                }
            },
            Inspect = r =>
            {
                var value = JsonValue.ToUInt32(r.GetElement("OV")) ?? 0;
                var path = r.GetString("R", "RegPath");
                if (string.IsNullOrWhiteSpace(path))
                {
                    var adapter = r.GetString("A", "Adapter");
                    if (string.IsNullOrWhiteSpace(adapter)) return null;
                    var resolved = ResolveNicPower(adapter!);
                    if (!resolved.Supported || string.IsNullOrWhiteSpace(resolved.Path)) return null;
                    path = resolved.Path;
                }
                var actual = ReadValue(path!, "PnPCapabilities");
                var ok = value == 0
                    ? !actual.Exists
                    : actual.Exists && actual.AsUInt32() == value;
                return ok
                    ? null
                    : $"PnPCapabilities 期望 {(value == 0 ? "缺失" : value.ToString(CultureInfo.InvariantCulture))}，" +
                      $"实际 {(actual.Exists ? actual.AsUInt32().ToString(CultureInfo.InvariantCulture) : "缺失")}";
            },
            Satisfied = (item, record) =>
                (JsonValue.ToUInt32(record.OV) ?? 0) == (item.TargetUInt32 ?? 24),
            Current = (item, record) => $"PnPCapabilities={JsonValue.ToUInt32(record.OV) ?? 0}",
            Reboot = true
        }
    };

    private KindHandler? FindHandler(string? kind) =>
        _handlers.TryGetValue(kind ?? "", out var handler) ? handler : null;
}
