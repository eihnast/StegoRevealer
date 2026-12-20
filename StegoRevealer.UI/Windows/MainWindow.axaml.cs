using System;
using Avalonia.Threading;
using System.Collections.Generic;
using Avalonia.Controls;
using StegoRevealer.Common;
using StegoRevealer.UI.Tools;
using StegoRevealer.UI.ViewModels;

namespace StegoRevealer.UI.Windows;

public partial class MainWindow : Window
{
    private MainWindowViewModel _vm = null!;
    private List<Button> _headerButtons = null!;

    public MainWindow()
    {
        InitializeComponent();
        this.Loaded += MainWindow_Loaded;
        this.Closing += MainWindow_Closing;
    }

    private void MainWindow_Loaded(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _vm = CommonTools.GetViewModel<MainWindowViewModel>(this.DataContext);

        _headerButtons = new List<Button> { AnalyzerBtn, HiderBtn, ExtractorBtn, AboutBtn, SettingsBtn, ApiLauncherBtn };
        UpdateHeaderBtnSelection(AnalyzerBtn);
        _vm.TurnToAnalyzer();
    }

    private bool _closing = false;
    private bool _canClose = false;

    private async void MainWindow_Closing(object? sender, WindowClosingEventArgs e)
    {
        if (_canClose)
            return;

        e.Cancel = true;  // Отменяем текущую попытку закрытия, т.е. ещё не можем закрыть

        if (_closing)  // Если уже запустили действия закрытия - игнорируем
            return;
        _closing = true;
        IsEnabled = false;

        try
        {
            if (_vm is not null)
                await _vm.StopBackgroundOperations();
        }
        catch (Exception ex)
        {
            CommonLogger.LogError($"Error while stopping background operations: {ex.Message}");
        }
        finally
        {
            Configurator.SaveConfig();
            TempManager.Instance.DeleteImageHandlers();
            TempManager.Instance.DeleteTempImages();
            TempManager.Instance.DeleteTempFiles();

            _canClose = true;
            Dispatcher.UIThread.Post(Close);  // Вызовет этот же обработчик, теперь с _canClose = true
        }
    }

    private void UpdateHeaderBtnSelection(Button selectedBtn)
    {
        foreach (var btn in _headerButtons)
            btn.Classes.Set("selected", btn == selectedBtn);
    }

    private void AnalyzerBtn_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        UpdateHeaderBtnSelection(AnalyzerBtn);
        _vm.TurnToAnalyzer();
    }
    private void HiderBtn_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        UpdateHeaderBtnSelection(HiderBtn);
        _vm.TurnToHider();
    }
    private void ExtractorBtn_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        UpdateHeaderBtnSelection(ExtractorBtn);
        _vm.TurnToExtractor();
    }
    private void AboutBtn_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        UpdateHeaderBtnSelection(AboutBtn);
        _vm.TurnToInfoPage();
    }
    private void SettingsBtn_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        UpdateHeaderBtnSelection(SettingsBtn);
        _vm.TurnToSettingsPage();
    }
    private void ApiLauncherBtn_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        UpdateHeaderBtnSelection(ApiLauncherBtn);
        _vm.TurnToApiLauncher();
    }
}