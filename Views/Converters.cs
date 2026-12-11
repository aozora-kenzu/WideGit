using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
using WideGit.Models;

namespace WideGit.Views;

/// <summary>
/// Ubah RepoStatus jadi warna dot status (One Dark): Clean hijau, Dirty
/// oranye, Behind kuning, Ahead biru, Diverged/Error merah, Detached cyan,
/// NoCommits ungu, NoRemote/Unknown abu-abu redup. Satu arah saja.
/// </summary>
public sealed class StatusKindToBrushConverter : IValueConverter
{
    private static readonly IBrush CleanBrush = new SolidColorBrush(Color.Parse("#98c379"));
    private static readonly IBrush DirtyBrush = new SolidColorBrush(Color.Parse("#d19a66"));
    private static readonly IBrush BehindBrush = new SolidColorBrush(Color.Parse("#e5c07b"));
    private static readonly IBrush AheadBrush = new SolidColorBrush(Color.Parse("#61afef"));
    private static readonly IBrush DivergedBrush = new SolidColorBrush(Color.Parse("#e06c75"));
    private static readonly IBrush DetachedBrush = new SolidColorBrush(Color.Parse("#56b6c2"));
    private static readonly IBrush NoCommitsBrush = new SolidColorBrush(Color.Parse("#c678dd"));
    private static readonly IBrush ErrorBrush = new SolidColorBrush(Color.Parse("#e06c75"));
    private static readonly IBrush MutedBrush = new SolidColorBrush(Color.Parse("#5c6370"));

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value switch
        {
            RepoStatus.Clean => CleanBrush,
            RepoStatus.Dirty => DirtyBrush,
            RepoStatus.Behind => BehindBrush,
            RepoStatus.Ahead => AheadBrush,
            RepoStatus.Diverged => DivergedBrush,
            RepoStatus.Detached => DetachedBrush,
            RepoStatus.NoCommits => NoCommitsBrush,
            RepoStatus.Error => ErrorBrush,
            RepoStatus.NoRemote => MutedBrush,
            _ => MutedBrush,
        };

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("StatusKindToBrushConverter is one-way.");
}
