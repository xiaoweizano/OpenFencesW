using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeskFence.Core;

/// <summary>Fence 清单持久化(位置制下只存矩形与标题,图标布局由 Explorer 自己保存,见 ADR 0002)。</summary>
public sealed class FenceStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path;

    /// <param name="directory">存储目录;默认 %APPDATA%\DeskFence。</param>
    public FenceStore(string? directory = null)
    {
        directory ??= Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "DeskFence");
        _ = Directory.CreateDirectory(directory);
        _path = Path.Combine(directory, "fences.json");
    }

    public string FilePath => _path;

    /// <summary>加载 Fence 清单;文件不存在或损坏时返回空清单。</summary>
    public IReadOnlyList<Fence> Load()
    {
        if (!File.Exists(_path))
            return [];

        try
        {
            var loaded = JsonSerializer.Deserialize<List<Fence>>(File.ReadAllText(_path), JsonOptions);
            return loaded ?? [];
        }
        catch (JsonException)
        {
            // 配置损坏时不让应用起不来;备份坏文件并返回空
            try
            {
                File.Move(_path, _path + ".corrupt", overwrite: true);
            }
            catch (IOException)
            {
            }

            return [];
        }
    }

    public void Save(IReadOnlyList<Fence> fences) =>
        File.WriteAllText(_path, JsonSerializer.Serialize(fences, JsonOptions));
}
