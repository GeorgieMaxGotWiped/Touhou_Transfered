using System.IO;
using Godot;
using TouhouTransfered.Core.Items;

namespace TouhouTransfered.Game.Assets;

/// <summary>
/// 物品表（`assets/data/items.json`）的唯一入口。
///
/// 这张表由 `tools/export_items.py` 从源版 `systems/item_system.py` 整表导出，
/// 所以 C# 侧不重复写物品定义。读取走 Godot 的 FileAccess —— 导出成 exe 后
/// 资源在 pck 里，`System.IO` 读不到；编辑器里再退回磁盘路径。
/// </summary>
public static class ItemData
{
    private const string ResPath = "res://assets/data/items.json";

    private static ItemCatalog? _catalog;

    public static ItemCatalog Catalog => _catalog ??= Load();

    /// <summary>供对拍等「换个文件跑一遍」的场景用。</summary>
    public static void Override(ItemCatalog catalog) => _catalog = catalog;

    private static ItemCatalog Load()
    {
        string json = Godot.FileAccess.GetFileAsString(ResPath);

        if (string.IsNullOrWhiteSpace(json))
        {
            string disk = AssetLibrary.Path("data/items.json");
            if (System.IO.File.Exists(disk))
                json = System.IO.File.ReadAllText(disk);
        }

        if (string.IsNullOrWhiteSpace(json))
            throw new FileNotFoundException(
                $"物品表缺失：{ResPath}（跑 tools/export_items.py 生成）");

        return ItemCatalog.Parse(json);
    }
}
