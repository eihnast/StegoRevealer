namespace StegoRevealer.StegoCore.AnalysisMethods.SamplePairAnalysis;

/// <summary>
/// Выбор версии реализации метода
/// </summary>
public enum SpaVersion
{
    /// <summary>
    /// С перекрытием соседних пикселей: (0,1), (1,2), (2,3), ...
    /// Доступен анализ по диагоналям, если выключен UseDoubleDirection.
    /// Доступен выбор только одного горизонтального или вертикального направления.
    /// </summary>
    Original,


    /// <summary>
    /// Реализация из StegExpose.
    /// Без перекрытия соседних пикселей: (0,1), (2,3), (4,5), ...
    /// Всегда выполняет оба прохода: горизонталь и вертикаль.
    /// </summary>
    StegExpose
}
