using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.VisualTree;
using StegoRevealer.Common;
using StegoRevealer.UI.Tools;
using StegoRevealer.UI.ViewModels;
using StegoRevealer.UI.Windows;
using System.Globalization;

namespace StegoRevealer.UI;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        Window.PointerPressedEvent.AddClassHandler<Window>(Window_PointerPressed, RoutingStrategies.Tunnel);
    }

    private static void Window_PointerPressed(Window window, PointerPressedEventArgs e)
    {
        // Сбрасываем фокус при нажатии на свободное место окна
        if (e.Source is not Visual source || !e.GetCurrentPoint(window).Properties.IsLeftButtonPressed)
            return;

        for (Visual? element = source; element is not null && element != window; element = element.GetVisualParent())
        {
            if (element is InputElement { Focusable: true })
                return;
        }

        window.FocusManager?.Focus(null);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        CommonLogger.LogInfo($"App version: {CommonTools.GetAppVersion()}");
        CommonLogger.LogInfo("Setting localization");
        string langCode = Configurator.Settings.Language;
        if (string.IsNullOrEmpty(langCode) || !Constants.Languages.ContainsKey(langCode))
            langCode = "ru-RU";
        CultureInfo.CurrentUICulture = new CultureInfo(langCode);
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture;

        CommonLogger.LogInfo("Creating App logic");
        var mainWindowVm = new MainWindowViewModel();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            CommonLogger.LogInfo("Creating main window");

            var mainWindow = new MainWindow { DataContext = mainWindowVm };
            desktop.MainWindow = mainWindow;
            mainWindowVm.MainWindow = mainWindow;
        }

        base.OnFrameworkInitializationCompleted();
        CommonLogger.LogInfo("Initialization completed");
    }
}