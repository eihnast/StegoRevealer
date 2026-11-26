using System.Text.Json.Serialization;

namespace StegoRevealer.StegoCore.AnalysisMethods.KochZhaoAnalysis;

/// <summary>
/// Способ поиска ступенчатой области в последовательности разниц коэффициентов ДКП
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<KzhaSearchMethod>))]
public enum KzhaSearchMethod
{
    /// <summary>
    /// Использует медиану трёх значений, поиск повышенных участков и проверку фона
    /// </summary>
    Hybrid = 0,

    /// <summary>
    /// Оригинальный метод поиска (расчёт разностей и поиск уровня, выше которого находятся ровно два перепада)
    /// </summary>
    Original = 1,

    /// <summary>
    /// Метод из StegAnalyzer (отсечка по высоте и поиск самого длинного непрерывного участка)
    /// </summary>
    StegAnalyzer = 2
}
