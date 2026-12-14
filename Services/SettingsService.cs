using System.Text.Json;
using WideGit.Models;

namespace WideGit.Services;

/// <summary>
/// Pengaturan portabel: settings.json tinggal di samping exe, tidak di AppData.
/// File hilang atau rusak -> kembali ke default. Gagal simpan dilaporkan lewat return value.
/// </summary>
public static class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };

    public static string SettingsPath =>
        Path.Combine(AppContext.BaseDirectory, "settings.json");

    public static WideGitSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                var loaded = JsonSerializer.Deserialize<WideGitSettings>(json);
                if (loaded is not null)
                {
                    loaded.TrustedDirectories ??= new List<string>();
                    return loaded;
                }
            }
        }
        catch
        {
            // File settings rusak: pakai default.
        }

        return new WideGitSettings();
    }

    public static bool TrySave(WideGitSettings settings, out string? error)
    {
        var tempPath = SettingsPath + ".tmp";
        try
        {
            var directory = Path.GetDirectoryName(SettingsPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, SettingsPath, overwrite: true);
            error = null;
            return true;
        }
        catch (Exception ex)
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch
            {
                // Abaikan error saat membersihkan file sementara.
            }

            error = ex.Message;
            return false;
        }
    }
}
