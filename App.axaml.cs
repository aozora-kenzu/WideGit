using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using WideGit.Services;
using WideGit.ViewModels;
using WideGit.Views;

namespace WideGit;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var settings = SettingsService.Load();
            desktop.MainWindow = new MainWindow(settings)
            {
                DataContext = new MainViewModel(settings),
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
