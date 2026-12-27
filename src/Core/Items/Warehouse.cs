using System;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace TouhouTransfered.Core.Items;

/// <summary>
/// 本地仓库（源版 `systems/warehouse.py`）：跨远征持久化的物资存档。
/// 文件结构与源版 `ItemInventory.to_data()` 一致，源版与迁移版可以互相读。
///
/// 路径由调用方给（源版是 `cfg.WAREHOUSE_PATH`，即配置目录下的 warehouse.json），
/// Core 层不猜平台路径。
/// </summary>
public static class Warehouse
{
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        // 源版 json.dump(ensure_ascii=False)：中文物品名要原样写，不能变成 \uXXXX
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>读仓库；文件缺失或损坏时返回空仓库（源版同样只打一行日志）。</summary>
    public static ItemInventory Load(ItemCatalog catalog, string path)
    {
        if (!System.IO.File.Exists(path))
            return new ItemInventory(catalog);

        try
        {
            using JsonDocument doc = JsonDocument.Parse(System.IO.File.ReadAllText(path));
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
                return ItemInventory.FromData(catalog, doc.RootElement);
        }
        catch (Exception)
        {
            // 存档损坏不该让游戏起不来，按源版口径返回空仓库
        }

        return new ItemInventory(catalog);
    }

    /// <summary>写仓库；失败只打日志、不抛（源版同样吞掉 IO 异常）。</summary>
    public static bool Save(ItemInventory inventory, string path)
    {
        try
        {
            AtomicFile.WriteAllBytes(path, Serialize(inventory));
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// 按源版 `json.dump(..., ensure_ascii=False, indent=2)` 的**字节口径**序列化：
    ///
    ///   · 缩进 2 空格、键序 inventory → equipment → coins → reforges（见 `ToData`）；
    ///   · 中文/非 ASCII 原样写（`ensure_ascii=False`）；
    ///   · Python 用文本模式写文件，Windows 上 `\n` 会被翻译成 `\r\n`，而且
    ///     `json.dump` **不追加末尾换行** —— 这两点是之前和源版对不上的地方
    ///     （我们写的是 LF + 末尾 `\n`，同一个仓库两边来回读写会一直翻字节）。
    /// </summary>
    public static byte[] Serialize(ItemInventory inventory)
    {
        string json = JsonSerializer.Serialize(inventory.ToData(), WriteOptions);
        json = json.ReplaceLineEndings("\r\n");
        return System.Text.Encoding.UTF8.GetBytes(json);
    }
}
