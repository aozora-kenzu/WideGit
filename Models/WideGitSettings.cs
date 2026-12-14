namespace WideGit.Models;

/// <summary>Pengaturan WideGit yang disimpan di settings.json portabel.</summary>
public sealed class WideGitSettings
{
    public string ScanRoot { get; set; } = string.Empty;

    public bool Depth1 { get; set; } = true;

    public bool SingleBranch { get; set; } = true;

    public string GitExePath { get; set; } = "git";

    public List<string> TrustedDirectories { get; set; } = new();

    public double? WindowWidth { get; set; }

    public double? WindowHeight { get; set; }

    public int? WindowX { get; set; }

    public int? WindowY { get; set; }

    public bool WindowMaximized { get; set; }
}
