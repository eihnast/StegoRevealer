using System;
using StegoRevealer.Common;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Threading;
using StegoRevealer.UI.Tools;
using StegoRevealer.UI.ViewModels.MainWindowViewModels;

namespace StegoRevealer.UI.Views.MainWindowViews;

public partial class ApiLauncherView : UserControl
{
    private ApiLauncherViewModel _vm = null!;
    private bool _logScrollPending;

    public ApiLauncherView()
    {
        InitializeComponent();

        base.Loaded += ApiLauncherView_Loaded;
        LogsTb.PropertyChanged += LogsTb_PropertyChanged;
    }

    private void ApiLauncherView_Loaded(object? sender, RoutedEventArgs e)
    {
        _vm = CommonTools.GetViewModel<ApiLauncherViewModel>(this.DataContext);

        if (_vm.IsApiLaunched)
            BindLaunchBtnStopText();
        else
            BindLaunchBtnStartText();

        QueueLogScroll();
    }

    private async void LaunchApiBtn_Click(object sender, RoutedEventArgs e)
    {
        LaunchApiBtn.IsEnabled = false;
        LoadingOverlay.IsVisible = true;

        try
        {
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Render);

            if (_vm.IsApiLaunched)
                await _vm.StopApi();
            else
                await _vm.LaunchApi();
        }
        catch (Exception ex)
        {
            CommonLogger.LogError($"API operation failed: {ex.Message}");
        }
        finally
        {
            if (_vm.IsApiLaunched)
                BindLaunchBtnStopText();
            else
                BindLaunchBtnStartText();

            LoadingOverlay.IsVisible = false;
            LaunchApiBtn.IsEnabled = true;
        }
    }

    private void RemoveLaunchBtnBinding() => BindingOperations.GetBindingExpressionBase(LaunchApiBtn, Button.ContentProperty)?.Dispose();
    private void BindLaunchBtnStartText()
    {
        RemoveLaunchBtnBinding();
        LaunchApiBtn.Bind(Button.ContentProperty, new Binding
        {
            Source = _vm,
            Path = "L[ApiLauncherTab.LaunchBtn.Start]",
            Mode = BindingMode.TwoWay
        });
    }
    private void BindLaunchBtnStopText()
    {
        RemoveLaunchBtnBinding();
        LaunchApiBtn.Bind(Button.ContentProperty, new Binding
        {
            Source = _vm,
            Path = "L[ApiLauncherTab.LaunchBtn.Stop]",
            Mode = BindingMode.TwoWay
        });
    }

    private void LogsTb_PropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == TextBlock.TextProperty)
            QueueLogScroll();
    }

    private void QueueLogScroll()
    {
        if (!IsLoaded || _logScrollPending)
            return;

        _logScrollPending = true;
        Dispatcher.UIThread.Post(() =>
        {
            _logScrollPending = false;
            if (IsLoaded)
                LogsScrollViewer.ScrollToEnd();
        }, DispatcherPriority.Background);
    }
}
