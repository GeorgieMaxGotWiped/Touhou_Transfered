using Godot;

namespace TouhouTransfered.Game;

/// <summary>
/// 配置与存档落盘位置。对齐源版 settings.py 的 CONFIG_DIR：
///   • 编辑器内运行  → 工程根目录（相当于源码运行时的 BASE_DIR）
///   • 导出后的 exe  → exe 所在目录（相当于 PyInstaller 的 frozen 分支）
/// </summary>
public static class ConfigPaths
{
    public static string ConfigDirectory
    {
        get
        {
            if (OS.HasFeature("editor"))
                return ProjectSettings.GlobalizePath("res://");

            string exeDir = OS.GetExecutablePath().GetBaseDir();
            return string.IsNullOrEmpty(exeDir) ? "." : exeDir;
        }
    }

    public static string ConfigFile => System.IO.Path.Combine(ConfigDirectory, "config.json");

    public static string WarehouseFile => System.IO.Path.Combine(ConfigDirectory, "warehouse.json");
}
