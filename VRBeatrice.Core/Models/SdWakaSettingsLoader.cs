using System.Text.Json;
using System.Text.Json.Serialization;

namespace VRBeatrice.Core.Models;

internal static class SdWakaSettingsLoader
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static string SettingsPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "VRBeatrice",
            "sd_waka_settings.json");

    public static IReadOnlyList<SdWakaModel> LoadModels()
    {
        if (!File.Exists(SettingsPath))
            return Array.Empty<SdWakaModel>();

        try
        {
            var json = File.ReadAllText(SettingsPath);
            var file = JsonSerializer.Deserialize<SdWakaSettingsFile>(json, JsonOptions);
            if (file?.Models is null)
                return Array.Empty<SdWakaModel>();

            return file.Models
                .Where(m => !string.IsNullOrWhiteSpace(m.Name))
                .Select(m => new SdWakaModel(m.Name.Trim(), m.OriginalSlot))
                .OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception ex)
        {
            Console.WriteLine("Failed to load sd_waka_settings.json: {0}", ex.Message);
            return Array.Empty<SdWakaModel>();
        }
    }

    public static bool TryAddModel(string name, int originalSlot)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;

        try
        {
            SdWakaSettingsFile file;
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                file = JsonSerializer.Deserialize<SdWakaSettingsFile>(json, JsonOptions) ?? new SdWakaSettingsFile();
            }
            else
            {
                file = new SdWakaSettingsFile();
            }

            file.Models ??= new List<SdWakaModelEntry>();
            file.Models.RemoveAll(m => m.OriginalSlot == originalSlot);
            file.Models.Add(new SdWakaModelEntry
            {
                Name = name.Trim(),
                OriginalSlot = originalSlot,
            });

            var dir = Path.GetDirectoryName(SettingsPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            var outJson = JsonSerializer.Serialize(
                file,
                new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(SettingsPath, outJson);
            Console.WriteLine("Added model '{0}' at slot {1} in {2}", name.Trim(), originalSlot, SettingsPath);
            return true;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Failed to save sd_waka_settings.json: {0}", ex.Message);
            return false;
        }
    }

    public static int AllocateNextSlot(IReadOnlyList<SdWakaModel> existing)
    {
        var used = existing.Select(m => m.OriginalSlot).ToHashSet();
        for (var slot = 0; slot < 10_000; slot++)
        {
            if (!used.Contains(slot))
                return slot;
        }

        return existing.Count == 0 ? 0 : existing.Max(m => m.OriginalSlot) + 1;
    }

    private sealed class SdWakaSettingsFile
    {
        public List<SdWakaModelEntry>? Models { get; set; }
    }

    private sealed class SdWakaModelEntry
    {
        public string Name { get; set; } = string.Empty;

        [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
        public int OriginalSlot { get; set; }
    }
}
