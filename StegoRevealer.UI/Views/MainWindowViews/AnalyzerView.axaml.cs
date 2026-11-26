using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using StegoRevealer.Common;
using StegoRevealer.StegoCore.AnalysisMethods;
using StegoRevealer.StegoCore.AnalysisMethods.KochZhaoAnalysis;
using StegoRevealer.UI.Lib;
using StegoRevealer.UI.Tools;
using StegoRevealer.UI.ViewModels.MainWindowViewModels;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace StegoRevealer.UI.Views.MainWindowViews;

public partial class AnalyzerView : UserControl
{
    // Стандартные сообщения и заглушки
    private string MessageNotAnalyzed = Constants.ResultsDefaults.NotAnalyzed;
    private string MessageUnknown = Constants.ResultsDefaults.NoData;
    private string MessageNotFoundData = Constants.ResultsDefaults.NotFoundData;
    private string MessageNullElapsedTime = Constants.ResultsDefaults.NullElapsedTime + " " + Constants.ResultsDefaults.ElapsedTimeMeasure;
    private string IsHidingDecisionCannotBeCalculated = Constants.ResultsDefaults.IsHidingDecisionCannotBeCalculated;

    private static SolidColorBrush BadTextBrush = CommonTools.GetBrush("SrDarkRed");
    private static SolidColorBrush GoodTextBrush = CommonTools.GetBrush("SrDarkGreen");
    private static SolidColorBrush DefaultTextBrush = CommonTools.GetBrush("SrDefaultWhite");
    private static SolidColorBrush ErrorTextBrush = CommonTools.GetBrush("SrDefaultYellow");

    private AnalyzerViewModel _vm = null!;


    // Конструкторы и стартовые настройки
    public AnalyzerView()
    {
        InitializeComponent();
        base.Loaded += AnalyzerView_Loaded;
    }

    private void AnalyzerView_Loaded(object? sender, RoutedEventArgs e)
    {
        _vm = CommonTools.GetViewModel<AnalyzerViewModel>(this.DataContext);
        _vm.WindowResizeAction();  // Для изначальной установки MaxWidth и MaxHeight для изображения
        UpdateResults();

        MessageNotAnalyzed = _vm.L["AnalyzerTab.Results.NotAnalyzedResultLower"];
        MessageUnknown = _vm.L["AnalyzerTab.Results.NoDataLower"];
        MessageNotFoundData = _vm.L["AnalyzerTab.Results.NoHidingLower"];
        MessageNullElapsedTime = Constants.ResultsDefaults.NullElapsedTime + " " + _vm.L["Common.Ms"];
        IsHidingDecisionCannotBeCalculated = _vm.L["AnalyzerTab.Results.UndefinedResult"];

        SetImagePathText();

        // Установка текста блоков результатов
        AutoDetectionResultDesc.Text = Common.Tools.AddColon(_vm.L["AnalyzerTab.Results.ComplexMethodTitle"]);
        ChiFullnessDesc.Text = Common.Tools.AddColon(_vm.L["AnalyzerTab.Results.CsaMethodTitle"]);
        RsFullnessDesc.Text = Common.Tools.AddColon(_vm.L["AnalyzerTab.Results.RsMethodTitle"]);
        SpaFullnessDesc.Text = Common.Tools.AddColon(_vm.L["AnalyzerTab.Results.SpaMethodTitle"]);
        FanResultDesc.Text = Common.Tools.AddColon(_vm.L["AnalyzerTab.Results.FanMethodEstimation"]);
        ZcaResultDesc.Text = Common.Tools.AddColon(_vm.L["AnalyzerTab.Results.ZcaMethodTitle"]);
        KzhaIntervalFoundedDesc.Text = Common.Tools.AddColon(_vm.L["AnalyzerTab.Results.KzchaMethod.FoundInterval"]);
        KzhaBitsNumDesc.Text = Common.Tools.AddColon(_vm.L["AnalyzerTab.Results.KzchaMethod.BitsNum"]);
        KzhaSuspiciousIntervalDesc.Text = Common.Tools.AddColon(_vm.L["AnalyzerTab.Results.KzchaMethod.Indexes"]);
        KzhaThresholdDesc.Text = Common.Tools.AddColon(_vm.L["AnalyzerTab.Results.KzchaMethod.Threshold"]);
        KzhaCoeffsDesc.Text = Common.Tools.AddColon(_vm.L["AnalyzerTab.Results.KzchaMethod.Coeffs"]);
        KzhaExtractedDataLabel.Text = Common.Tools.AddColon(_vm.L["AnalyzerTab.Results.KzchaMethod.ExtractedData"]);
        StatResultsTitleName.Text = Common.Tools.AddColon(_vm.L["Methods.Stats"]);
        StatResultsNoise2Desc.Text = Common.Tools.AddColon(_vm.L["Stats.Noise"]);
        StatResultsSharpnessDesc.Text = Common.Tools.AddColon(_vm.L["Stats.Sharpness"]);
        StatResultsBlurDesc.Text = Common.Tools.AddColon(_vm.L["Stats.Blur"]);
        StatResultsContrastDesc.Text = Common.Tools.AddColon(_vm.L["Stats.Contrast"]);
        StatResultsEntropyShennonDesc.Text = Common.Tools.AddColon(_vm.L["Stats.Entropy.Shennon"]);
        StatResultsEntropyRenyiDesc.Text = Common.Tools.AddColon(_vm.L["Stats.Entropy.Renyi"]);
    }

    private async void LoadImageButton_Click(object sender, RoutedEventArgs e)
    {
        _vm.ResetResults();
        ResetResultsExpander();  // При попытке загрузке изображения в любом случае сбрасываем форму результатов
        ResetImagePathText();

        await _vm.TryLoadImage();
        SetImagePathText();
    }


    // Запуск стегоанализа
    private async void StartAnalysis_Click(object sender, RoutedEventArgs e)
    {
        StartAnalysis.IsEnabled = false;  // Блокириуем кнопку запуска СА
        LoadImageButton.IsEnabled = false;  // Блокируем кнопку выбора изображения
        MethodsExpander.IsEnabled = false;  // Блокируем всю панель выбора методов
        LoadingOverlay.IsVisible = true;

        try
        {
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Render);

            _vm.ResetResults();  // Сбрасываем результаты
            ResetResultsExpander();  // Сбрасываем форму результатов
            await _vm.StartAnalysis();  // Запускаем стегоанализ

            UpdateResults();  // Обновляем форму результатов
            _vm.IsMethodsOpened = false;  // Переключение экспандера
        }
        catch (Exception ex)
        {
            CommonLogger.LogError($"Operation failed: [{ex.GetType().Name}] {ex.Message}");
        }
        finally
        {
            LoadingOverlay.IsVisible = false;
            LoadImageButton.IsEnabled = true;  // Снимаем блокировку кнопки выбора изображения
            MethodsExpander.IsEnabled = true;  // Снимаем блокировку всей панели выбора методов
            StartAnalysis.IsEnabled = true;  // Снимаем блокировку кнопки запуска СА
        }
    }

    private void UpdateResults()
    {
        if (!_vm.HasResults)
            return;

        // Загрузка результатов
        var results = _vm.CurrentResults;
        if (results is null)
            return;

        // Вывод результатов на форму

        // ChiSqr
        if (IsMethodStateExecuted(results.MethodChiSqrState))
            ChiFullnessValue.Text = results.ChiSqrMessageRelativeVolume is double chiVolume
                ? Common.Tools.GetValueAsPercents(chiVolume)
                : _vm.L["AnalyzerTab.Results.NoDataLower"];
        else if (results.MethodChiSqrState is SaMethodExecutionState.FatalError)
            SetErroredResult(ChiFullnessValue, results.ChiSqrErrors);

        // RS
        if (IsMethodStateExecuted(results.MethodRsState))
            RsFullnessValue.Text = Common.Tools.GetValueAsPercents(Math.Min(1.0, results.RsMessageRelativeVolume));
        else if (results.MethodRsState is SaMethodExecutionState.FatalError)
            SetErroredResult(RsFullnessValue, results.RsErrors);

        // SPA
        if (IsMethodStateExecuted(results.MethodSpaState))
            SpaFullnessValue.Text = double.IsFinite(results.SpaMessageRelativeVolume)
                ? Common.Tools.GetValueAsPercents(Math.Min(1.0, results.SpaMessageRelativeVolume))
                : _vm.L["AnalyzerTab.Results.UndefinedResult"];
        else if (results.MethodSpaState is SaMethodExecutionState.FatalError)
            SetErroredResult(SpaFullnessValue, results.SpaErrors);

        // FAN
        if (IsMethodStateExecuted(results.MethodFanState))
        {
            FanResultValue.Foreground = results.IsFanHidingDetected ? BadTextBrush : GoodTextBrush;
            FanResultValue.Text = results.IsFanHidingDetected
                ? _vm.L["AnalyzerTab.Results.HidingDetected"]
                : _vm.L["AnalyzerTab.Results.HidingNotDetected"];
        }
        else if (results.MethodFanState is SaMethodExecutionState.FatalError)
            SetErroredResult(FanResultValue, results.FanErrors);

        // ZCA
        if (IsMethodStateExecuted(results.MethodZcaState))
        {
            string zcaHidingDetectedText = results.IsZcaHidingDetected ? _vm.L["AnalyzerTab.Results.HidingDetected"] : _vm.L["AnalyzerTab.Results.HidingNotDetected"];
            var zcaHidingDetectedTextBrush = results.IsZcaHidingDetected ? BadTextBrush : GoodTextBrush;
            ZcaResultValue.Foreground = zcaHidingDetectedTextBrush;
            ZcaResultValue.Text = zcaHidingDetectedText;
        }
        else if (results.MethodZcaState is SaMethodExecutionState.FatalError)
            SetErroredResult(ZcaResultValue, results.ZcaErrors);

        // Kzha
        if (IsMethodStateExecuted(results.MethodKzhaState))
        {
            KzhaIntervalFoundedValue.Text = results.KzhaSuspiciousIntervalIsFound
                ? _vm.L["AnalyzerTab.Results.HidingDetected"]
                : _vm.L["AnalyzerTab.Results.HidingNotDetected"];
            if (results.KzhaShortIntervalBits is int shortIntervalBits)
                ToolTip.SetTip(KzhaIntervalFoundedValue, string.Format(
                    _vm.L["AnalyzerTab.Results.KzchaMethod.ShortInterval"],
                    shortIntervalBits, KzhaResult.MinimumDetectedBits));
            else
                ResetToolTip(KzhaIntervalFoundedValue);

            if (results.KzhaSuspiciousIntervalIsFound)
            {
                KzhaBitsNumBlock.IsVisible = true;
                KzhaSuspiciousIntervalBlock.IsVisible = true;
                KzhaThresholdBlock.IsVisible = true;
                KzhaCoeffsBlock.IsVisible = true;
                KzhaExtractedDataBlock.IsVisible = true;

                if (results.KzhaMessageBitsVolume > 0.0)
                {
                    KzhaBitsNumBlock.IsEnabled = true;
                    KzhaBitsNumValue.Text = results.KzhaMessageBitsVolume.ToString();
                }

                if (results.KzhaThreshold > 0.0)
                {
                    KzhaThresholdBlock.IsEnabled = true;
                    KzhaThresholdValue.Text = Common.Tools.GetFormattedDouble(results.KzhaThreshold);
                }

                // Если порог или предполагаемое количество бит равно 0, то остальные данные явно неактуальны
                bool kzhaHasRealData = results.KzhaMessageBitsVolume > 0.0 && results.KzhaThreshold > 0.0;

                if (kzhaHasRealData && results.KzhaCoefficients is not null)
                {
                    KzhaCoeffsBlock.IsEnabled = true;
                    KzhaCoeffsValue.Text = results.KzhaCoefficients.Value.ToString();
                }

                if (kzhaHasRealData && results.KzhaSuspiciousInterval is not null)
                {
                    KzhaSuspiciousIntervalBlock.IsEnabled = true;
                    KzhaSuspiciousIntervalValue.Text =
                        $"[{results.KzhaSuspiciousInterval.Value.leftInd}, {results.KzhaSuspiciousInterval.Value.rightInd}]";
                }

                if (results.KzhaExtractedData is not null)
                {
                    KzhaExtractedDataBlock.IsEnabled = true;
                    KzhaExtractedDataLabelValue.IsVisible = false;
                    KzhaExtractedDataValue.IsVisible = true;
                    KzhaExtractedDataValue.Text = results.KzhaExtractedData;
                }
            }
        }
        else if (results.MethodKzhaState is SaMethodExecutionState.FatalError)
            SetErroredResult(KzhaIntervalFoundedValue, results.KzhaErrors);

        if (IsMethodStateExecuted(results.StatmCalcState))
        {
            // Statm
            StatResultsNoise2Value.Text = Common.Tools.GetLongFormattedDouble(results.StatmNoiseValue);
            StatResultsSharpnessValue.Text = Common.Tools.GetLongFormattedDouble(results.StatmSharpnessValue);
            StatResultsBlurValue.Text = Common.Tools.GetLongFormattedDouble(results.StatmBlurValue);
            StatResultsContrastValue.Text = Common.Tools.GetLongFormattedDouble(results.StatmContrastValue);
            StatResultsEntropyShennonValue.Text = Common.Tools.GetLongFormattedDouble(results.StatmEntropyShennonValue);
            StatResultsEntropyRenyiValue.Text = Common.Tools.GetLongFormattedDouble(results.StatmEntropyRenyiValue);
        }
        else if (results.StatmCalcState is SaMethodExecutionState.FatalError)
        {
            SetErroredResult(StatResultsNoise2Value, results.StatmErrors);
            SetErroredResult(StatResultsSharpnessValue, results.StatmErrors);
            SetErroredResult(StatResultsBlurValue, results.StatmErrors);
            SetErroredResult(StatResultsContrastValue, results.StatmErrors);
            SetErroredResult(StatResultsEntropyShennonValue, results.StatmErrors);
            SetErroredResult(StatResultsEntropyRenyiValue, results.StatmErrors);
        }


        // Затрачено времени
        ElapsedTimeValue.Text = Common.Tools.GetElapsedTime(results.ElapsedTime);


        // Вывод о наличии встраивания
        if (IsMethodStateExecuted(results.ComplexMethodState))
        {
            string hidingDecisionText = results.IsHidingDetected ? _vm.L["AnalyzerTab.Results.HidingDetected"] : _vm.L["AnalyzerTab.Results.HidingNotDetected"];
            var hidingDecisionTextBrush = results.IsHidingDetected ? BadTextBrush : GoodTextBrush;
            AutoDetectionResultValue.Foreground = hidingDecisionTextBrush;
            AutoDetectionResultValue.Text = hidingDecisionText;
        }
        else if (results.ComplexMethodState is SaMethodExecutionState.FatalError)
            SetErroredResult(AutoDetectionResultValue, results.ComplexMethodErrors);

        // Проверка доступа к методике формирования совместного вывода RS + CSA
        if ((results.MethodChiSqrState is SaMethodExecutionState.Executed or SaMethodExecutionState.WithErrors) &&
            (results.MethodRsState is SaMethodExecutionState.Executed or SaMethodExecutionState.WithErrors) &&
            results.ChiSqrMessageRelativeVolume.HasValue && double.IsFinite(results.RsMessageRelativeVolume))
        {
            JointDecisionOpenBtn.IsVisible = true;
        }
        else
        {
            JointDecisionOpenBtn.IsVisible = false;
        }
    }

    private static bool IsMethodStateExecuted(SaMethodExecutionState state) =>
        state == SaMethodExecutionState.Executed || state == SaMethodExecutionState.WithErrors;

    private void SetErroredResult(TextBlock tb, ILoggedAnalysisResult result) => SetErroredResult(tb, result.AsLog().GetErrors().Select(x => x.ToString()));
    private void SetErroredResult(TextBlock tb, IEnumerable<string> errors)
    {
        string error = string.Join("\n", errors);
        tb.Foreground = ErrorTextBrush;
        tb.Text = _vm.L["Common.WasError"];

        var tipText = new TextBlock
        {
            FontSize = 13,
            Text = error
        };

        var panel = new StackPanel();
        panel.Children.Add(tipText);

        var tooltip = new ToolTip
        {
            Content = panel
        };
        ToolTip.SetTip(tb, tooltip);
        ToolTip.SetPlacement(tb, PlacementMode.Pointer);
    }


    // Кнопки открытия параметров
    private async void MethodChiSqrParamsBtn_Click(object sender, RoutedEventArgs e) =>
        await _vm.OpenParametersWindow(AnalysisMethod.ChiSquare);
    private async void MethodRsParamsBtn_Click(object sender, RoutedEventArgs e) =>
        await _vm.OpenParametersWindow(AnalysisMethod.RegularSingular);
    private async void MethodSpaParamsBtn_Click(object sender, RoutedEventArgs e) =>
        await _vm.OpenParametersWindow(AnalysisMethod.Spa);
    private async void MethodFanParamsBtn_Click(object sender, RoutedEventArgs e) =>
        await _vm.OpenParametersWindow(AnalysisMethod.Fan);
    private async void MethodZcaParamsBtn_Click(object sender, RoutedEventArgs e) =>
        await _vm.OpenParametersWindow(AnalysisMethod.Zca);
    private async void MethodKzaParamsBtn_Click(object sender, RoutedEventArgs e) =>
        await _vm.OpenParametersWindow(AnalysisMethod.KochZhaoAnalysis);

    private async void JointDecisionOpenBtn_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
        await _vm.OpenJointDecisionWindow();


    // Настройки экспандеров (выбор методов и результатов)
    private void MethodsExpander_Expanded(object sender, RoutedEventArgs e)
    {
        ResultsExpander.ClearValue(RelativePanel.AlignTopWithProperty);
        RightPanelSeparator.ClearValue(RelativePanel.BelowProperty);
        RightPanelSeparator.SetValue(RelativePanel.AboveProperty, ResultsExpander);
        MethodsExpander.SetValue(RelativePanel.AlignBottomWithProperty, RightPanelSeparator);
    }
    private void ResultsExpander_Expanded(object sender, RoutedEventArgs e)
    {
        MethodsExpander.ClearValue(RelativePanel.AlignBottomWithProperty);
        RightPanelSeparator.ClearValue(RelativePanel.AboveProperty);
        RightPanelSeparator.SetValue(RelativePanel.BelowProperty, MethodsExpander);
        ResultsExpander.SetValue(RelativePanel.AlignTopWithProperty, RightPanelSeparator);
    }
    private void MethodsExpander_Collapsed(object sender, RoutedEventArgs e)
    {
        if (!_vm.HasResults)
            _vm.IsMethodsOpened = true;
    }
    private void ResultsExpander_Collapsed(object sender, RoutedEventArgs e)
    {
        // При текущей реализации действий на этот экшен не требуется
    }


    // Сброс результатов
    private void ResetResultsExpander()
    {
        // Переключение экспандера результатов
        _vm.IsMethodsOpened = true;

        // Сброс формы результатов
        CommonTools.SetFields("IsVisible", false,
            KzhaBitsNumBlock, KzhaSuspiciousIntervalBlock, KzhaThresholdBlock, KzhaCoeffsBlock, KzhaExtractedDataBlock, KzhaExtractedDataValue);

        ElapsedTimeValue.Text = MessageNullElapsedTime;

        KzhaExtractedDataValue.Text = string.Empty;
        KzhaExtractedDataLabelValue.Text = MessageNotFoundData;

        List<TextBlock> notAnalyzedTextTbs = [ChiFullnessValue, RsFullnessValue, SpaFullnessValue, ZcaResultValue, FanResultValue, KzhaIntervalFoundedValue,
                                              AutoDetectionResultValue];
        List<TextBlock> unknownTextTbs = [KzhaBitsNumValue, KzhaSuspiciousIntervalValue, KzhaThresholdValue, KzhaCoeffsValue, StatResultsNoise2Value,
                                          StatResultsSharpnessValue, StatResultsBlurValue, StatResultsContrastValue, StatResultsEntropyShennonValue,
                                          StatResultsEntropyRenyiValue];
        var resultValueTbs = notAnalyzedTextTbs.Concat(unknownTextTbs).Concat([KzhaExtractedDataLabelValue]);

        foreach (var tb in notAnalyzedTextTbs)
            ResetTextValueToMessageNotAnalyzed(tb);

        foreach (var tb in notAnalyzedTextTbs)
            ResetTextValueToMessageUnknown(tb);

        foreach (var tb in resultValueTbs)
            ResetTextForeground(tb);

        foreach (var tb in resultValueTbs)
            ResetToolTip(tb);
    }

    private static void ResetToolTip(TextBlock tb) => ToolTip.SetTip(tb, null);
    private static void ResetTextForeground(TextBlock tb) => tb.Foreground = DefaultTextBrush;
    private void ResetTextValueToMessageUnknown(TextBlock tb) => tb.Text = MessageUnknown;
    private void ResetTextValueToMessageNotAnalyzed(TextBlock tb) => tb.Text = MessageNotAnalyzed;

    private async void CopyAsTextBtn_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => await _vm.CopyResultsTextToClipboard();

    private async void CopyAsJsonBtn_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => await _vm.CopyResultsJsonToClipboard();

    private void SetImagePathText()
    {
        if (string.IsNullOrEmpty(_vm.ImagePath))
            ResetImagePathText();
        else
            BindImagePathText();
    }
    private void RemoveImagePathBinding() => BindingOperations.GetBindingExpressionBase(ImagePathLabel, TextBox.TextProperty)?.Dispose();
    private void ResetImagePathText()
    {
        RemoveImagePathBinding();
        ImagePathLabel.Bind(TextBox.TextProperty, new Binding
        {
            Source = _vm,
            Path = "L[Common.ImageNotSelected]",
            Mode = BindingMode.TwoWay
        });
    }
    private void BindImagePathText()
    {
        RemoveImagePathBinding();
        ImagePathLabel.Bind(TextBox.TextProperty, new Binding
        {
            Source = _vm,
            Path = "ImagePath",
            Mode = BindingMode.TwoWay
        });
    }

    private async void ShowKzhaHisto_Click(object? sender, RoutedEventArgs e) =>
        await _vm.OpenKzhaHistoWindow();
}
