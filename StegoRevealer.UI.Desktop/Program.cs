using Avalonia;
using Avalonia.Media;
using ReactiveUI.Avalonia;
using StegoRevealer.Common;
using StegoRevealer.Common.ConsoleInterface;
using System;
using System.ComponentModel;
using System.Diagnostics;
using ALogger = Avalonia.Logging;

namespace StegoRevealer.UI.Desktop;

public static class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        bool isWindows = OperatingSystem.IsWindows();
        AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
        CommonLogger.LogInfo("Starting Stego Revealer App");

        if (args.Length > 0)
        {
            try
            {
                if (isWindows)
                    WinConsole.ConnectConsole();
                Environment.ExitCode = CommandLineParser.HandleCommand(args).GetAwaiter().GetResult();
            }
            finally
            {
                if (isWindows)
                {
                    Console.Out.Flush();
                    Console.Error.Flush();
                    WinConsole.DetachConsole();
                }
            }
            return;
        }

        if (isWindows)
        {
            try
            {
                using var process = Process.GetCurrentProcess();
                process.PriorityClass = ProcessPriorityClass.High;
            }
            catch (Win32Exception ex)
            {
                CommonLogger.LogWarning($"Не удалось повысить приоритет процесса: {ex.Message}");
            }
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    private static void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        var ex = e.ExceptionObject as Exception;
        CommonLogger.LogError(ex is null ? "Unknown error" : ex.Message + "\n" + ex.InnerException + "\n" + ex.StackTrace);

        if (e.IsTerminating)
        {
            // Unexpected termintaion actions
            Configurator.SaveConfig();
            TempManager.Instance.DeleteImageHandlers();
            TempManager.Instance.DeleteTempImages();
            TempManager.Instance.DeleteTempFiles();
            CommonLogger.LogError("Stego Revealer closed due to an error");
        }
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace(ALogger.LogEventLevel.Debug)
            .UseReactiveUI(rxui =>
            {
                // Optional: add custom registration here via rxui.WithRegistration(...)
            })
            .RegisterReactiveUIViewsFromEntryAssembly();

        if (OperatingSystem.IsLinux())
            builder.With(new FontManagerOptions { DefaultFamilyName = "fonts:Inter#Inter" });

        return builder;
    }
}
