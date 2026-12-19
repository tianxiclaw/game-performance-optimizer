namespace GamePerfCenter.Services;

/// <summary>界面词表：备份与还原。中文为键，英文为值。</summary>
public static partial class Localization
{
    private static void AddEnglishBackup(Dictionary<string, string> map)
    {
        // 备份页
        map["备份时间线"] = "Backup timeline";
        map["按时间倒序排列，选择任意一份恢复"] = "Newest first; pick one to restore";
        map["还没有备份记录"] = "No backups yet";
        map["应用任意优化项后会自动生成备份"] = "A backup is created after each optimization is applied";
        map["最近一次应用"] = "Last applied";
        map["暂无记录"] = "No records";
        map["应用优化后这里会显示本次改动数量与结果。"] = "After applying, the change count and result appear here.";
        map["备份文件：--"] = "Backup file: --";
        map["安全说明"] = "Safety notes";
        map["备份只包含本应用改动过的注册表值、服务启动类型与电源计划等原值，不复制个人文件。"] = "Backups contain only the original registry values, service start types and power plans that this app changed; personal files are never copied.";
        map["恢复前会再次校验项目归属，避免误写无关系统设置。"] = "Ownership is re-checked before restoring so unrelated system settings are never touched.";
        map["创建还原点"] = "Create restore point";
        map["恢复全部"] = "Restore all";
        map["定位"] = "Locate";
        map["恢复"] = "Restore";
        map["调用系统还原点功能，耗时较长"] = "Uses Windows System Restore; can take a while";
        map["把所有已记录项目恢复为原值"] = "Restore every recorded item to its original value";
        map["将把 {0} 的 {1} 条记录恢复为原值。\n\n部分项目可能需要重启后生效。"] = "Will restore the {1} record(s) from {0} to their original values.\n\nSome items may need a reboot.";
        map["在资源管理器中选中该备份文件夹"] = "Select this backup folder in Explorer";
        map["把该时间点记录的原值写回系统"] = "Write the original values from this backup back to the system";
        map["清理旧备份"] = "Clean up old backups";
        map["删除最早的备份，保留最近 10 份"] = "Delete the oldest backups, keeping the latest 10";
        map["删除最早的备份，保留最近 {0} 份"] = "Delete the oldest backups, keeping the latest {0}";
        map["备份保留数量"] = "Backups to keep";
        map["清理旧备份时保留最近几份；不会自动删除"] = "How many backups cleanup keeps; nothing is deleted automatically";
        map["5 份"] = "5";
        map["10 份"] = "10";
        map["20 份"] = "20";
        map["30 份"] = "30";
        map["已保存备份保留数量"] = "Backup retention saved";
        map["清理旧备份时将保留最近 {0} 份。"] = "Cleanup will keep the latest {0} backups.";
        map["删除"] = "Delete";
        map["删除这份备份，删除后无法恢复"] = "Delete this backup permanently";
        map["无需清理"] = "Nothing to clean up";
        map["已删除备份"] = "Backups deleted";
        map["部分备份未能删除"] = "Some backups could not be deleted";
        // 备份与还原
        map["应用优化后这里会显示本次改动数量与结果。"] = "After applying optimizations, this shows the change count and result.";
        map["备份文件：--"] = "Backup file: --";
        map["本次处理 {0} 项，失败 {1} 项"] = "Processed {0}, {1} failed";
        map["备份文件：{0}"] = "Backup file: {0}";
        map["未生成"] = "Not created";
        map["清理旧备份？"] = "Clean up old backups?";
        map["将删除最早的 {0} 份备份，保留最近 {1} 份。\n\n删除后无法用这些时间点恢复，系统当前设置不受影响。"] = "The oldest {0} backups will be deleted, keeping the most recent {1}.\n\nThese points can no longer be used to restore, but current system settings are unaffected.";
        map["删除这份备份？"] = "Delete this backup?";
        map["将删除 {0} 的备份文件。\n\n删除后无法用该时间点恢复，系统当前设置不受影响。"] = "The backup from {0} will be deleted.\n\nThat point can no longer be used to restore, but current system settings are unaffected.";
        map["恢复这份备份？"] = "Restore this backup?";
        map["恢复全部改动？"] = "Restore all changes?";
        map["将按备份记录把所有已应用的优化项恢复为原值。\n\n此操作会影响注册表、服务与电源设置，建议先关闭正在运行的游戏。"] = "All applied optimizations will be restored to their original values from the backup records.\n\nThis affects registry, services and power settings; close any running games first.";
        map["全部恢复"] = "Restore all";
        map["创建系统还原点？"] = "Create a system restore point?";
        map["将通过系统还原点功能记录当前系统状态，通常需要 1-3 分钟。\n\n若系统已关闭保护，可能创建失败。"] = "The current system state will be recorded through System Restore; this usually takes 1-3 minutes.\n\nIf system protection is off, it may fail.";
        map["创建"] = "Create";
        map["已删除 {0} 份备份。"] = "Deleted {0} backups.";
        map["已删除 {0} 份，{1} 份失败，请查看运行日志。"] = "Deleted {0}; {1} failed. Check the runtime log.";
        map["还原点已创建"] = "Restore point created";
        map["未能创建还原点"] = "Could not create a restore point";
        map["系统已记录当前状态。"] = "The current system state has been recorded.";
        map["成功恢复 {0} 项。"] = "Restored {0} items.";
        map["成功 {0} 项，失败 {1} 项，请查看运行日志。"] = "Restored {0}; {1} failed. Check the runtime log.";
    }
}
