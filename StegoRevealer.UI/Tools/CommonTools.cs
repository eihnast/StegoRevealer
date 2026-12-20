using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using SkiaSharp;
using StegoRevealer.Common;
using StegoRevealer.StegoCore.AnalysisMethods;
using StegoRevealer.StegoCore.CommonLib.Exceptions;
using StegoRevealer.StegoCore.ImageHandlerLib;
using StegoRevealer.UI.Lib;

namespace StegoRevealer.UI.Tools;

public static class CommonTools
{
    public static WriteableBitmap GetWriteableBitmapFromImageHandler(ImageHandler image)
    {
        var writeableBitmap = new WriteableBitmap(new PixelSize(image.Width, image.Height), new Vector(96.0, 96.0), PixelFormat.Rgba8888, AlphaFormat.Unpremul);

        var imgBytes = GetImageBytes(image);
        using (var frameBuffer = writeableBitmap.Lock())
        {
            for (int y = 0; y < image.Height; y++)
                Marshal.Copy(imgBytes, y * image.Width * 4, frameBuffer.Address + y * frameBuffer.RowBytes, image.Width * 4);
        }

        return writeableBitmap;
    }

    public static Bitmap GetAvaloniaBitmapFromImageHandler(ImageHandler image)
    {
        using var skBitmap = image.GetScImage().CreateBitmap();
        if (skBitmap is null)
            throw new OperationException("Error while loading image");

        var bitmap = new Bitmap(
            PixelFormat.Rgba8888,
            AlphaFormat.Unpremul,
            skBitmap.GetPixels(),
            new PixelSize(skBitmap.Width, skBitmap.Height),
            new Vector(96.0, 96.0),
            skBitmap.RowBytes);
        return bitmap;
    }

    public static string ReplaceBadSymbols(string rawString, char symb = '�')
    {
        var symbolsArray = rawString.Select(c => IsBadSymbol(c) ? symb : c).ToArray();
        return new string(symbolsArray);
    }
    public static string FilterBadSymbols(string rawString, bool useSimpleFiltration = false)
    {
        string result = string.Empty;

        if (!useSimpleFiltration)
        {
            try
            {
                var filteringOptions = new TextSanitizer.Options()
                {
                    AllowTab = true,
                    KeepPrivateUse = false,
                    KeepVariationSelectors = false,
                    KeepBidiMarks = false,
                    CollapseSpaces = false,
                    NormalizeCRLFtoLF = true,
                    Normalization = System.Text.NormalizationForm.FormC
                };
                result = TextSanitizer.FilterBadSymbols(rawString, filteringOptions);
            }
            catch (Exception ex)
            {
                CommonLogger.LogError($"Error while text sanitization: {ex.Message}");
                result = rawString;
                useSimpleFiltration = true;
            }
        }

        if (useSimpleFiltration)
        {
            var symbolsArray = rawString.Where(c => !IsBadSymbol(c) && !c.Equals('�') && !c.Equals('޸')).ToArray();
            result = new string(symbolsArray);
        }

        return result;
    }

    private static char[] AllowedSymbols = new char[] { '\r', '\n' };
    public static bool IsBadSymbol(char c)
    {
        if (AllowedSymbols.Contains(c))
            return false;
        return char.IsControl(c);
    }

    public static IEnumerable<string> SplitByLength(string str, int maxLength)
    {
        for (int index = 0; index < str.Length; index += maxLength)
        {
            yield return str.Substring(index, Math.Min(maxLength, str.Length - index));
        }
    }

    public static byte[] GetImageBytes(string path)
    {
        var imageBytes = File.ReadAllBytes(path);
        return imageBytes;
    }

    public static byte[] GetImageBytes(ImageHandler image) => image.GetScImage().GetRgbaBytes();

    public static void TextInput_ValidationForInteger(object? sender, TextInputEventArgs e)
    {
        var tb = sender as TextBox;

        string newStr = e.Text ?? string.Empty;
        if (tb is not null)  // Проверяем целиком, иначе - только добавленное
            newStr = (tb.Text ?? string.Empty) + newStr;
        if (!int.TryParse(newStr, out int _))
            e.Handled = true;
    }

    public static void TextInput_ValidationForDouble(object? sender, TextInputEventArgs e)
    {
        var tb = sender as TextBox;

        string newStr = e.Text ?? string.Empty;
        if (tb is not null)  // Проверяем целиком, иначе - только добавленное
            newStr = (tb.Text ?? string.Empty) + newStr;
        if (!double.TryParse(newStr, out double _))
            e.Handled = true;
    }

    public static void PastingFromClipboardBlock(object? sender, RoutedEventArgs e) => e.Handled = true;

    public static SolidColorBrush GetBrush(string resourceName, SolidColorBrush? defaultBrush = null)
    {
        if (App.Current is { } app && app.TryGetResource(resourceName, app.ActualThemeVariant, out var resource))
        {
            var brush = resource as SolidColorBrush;
            if (brush is not null)
                return brush;
        }
        return defaultBrush ?? new SolidColorBrush();
    }

    public static T GetViewModel<T>(object? dataContext) where T : class
    {
        var viewModel = dataContext as T;
        if (viewModel is null)
        {
            StackFrame frame = new StackFrame(1);
            throw new OperationException($"Failed getting ViewModel '{typeof(T).Name}' for window/view '{frame.GetMethod()?.DeclaringType?.Name}'");
        }
        return viewModel;
    }

    public static void SetFields(string fieldName, bool value, params object[] objects)
    {
        foreach (var obj in objects)
            obj.GetType().GetProperty(fieldName)?.SetValue(obj, value);
    }

    /// <summary>
    /// Создаёт словарь с null-(default-)значениями указанного типа по методам стегоанализа
    /// </summary>
    public static Dictionary<AnalysisMethod, T?> CreateValuesByAnalysisMethodDictionary<T>()
    {
        var dict = new Dictionary<AnalysisMethod, T?>();
        foreach (AnalysisMethod method in Enum.GetValues(typeof(AnalysisMethod)))
            dict.Add(method, default);
        return dict;
    }

    private static List<Key> AllowedDigitKeys = new List<Key>() { Key.D0, Key.D1, Key.D2, Key.D3, Key.D4, Key.D5, Key.D6, Key.D7, Key.D8, Key.D9 };
    private const Key DoubleSeparatorKey = Key.OemComma;
    private const Key MinusKey = Key.OemMinus;
    private static List<char> AllowedDigitKeysChars = new List<char>() { '0', '1', '2', '3', '4', '5', '6', '7', '8', '9' };
    private const char DoubleSeparatorKeyChar = ',';
    private const char MinusKeyChar = '-';
    public static void FilterInput(TextBox textBox, KeyEventArgs e, FilterInputStrategy strategy)
    {
        if (strategy is FilterInputStrategy.AllowAll)
            return;

        if (strategy is FilterInputStrategy.AllowInteger or FilterInputStrategy.AllowDouble
            or FilterInputStrategy.AllowPositiveInteger or FilterInputStrategy.AllowPositiveDouble)
        {
            // Проверяем ввод числа
            if (!AllowedDigitKeys.Contains(e.Key))
            {
                // При вводе числа разрешён минус
                if (e.Key == MinusKey)
                {
                    if ((strategy is FilterInputStrategy.AllowInteger or FilterInputStrategy.AllowDouble)
                        && textBox.CaretIndex == 0 && (!textBox.Text?.Contains('-') ?? true))
                        return;
                }

                // При вводе числа разрешён ввод разделителя дробной части
                if (e.Key == DoubleSeparatorKey)
                {
                    if ((strategy is FilterInputStrategy.AllowDouble or FilterInputStrategy.AllowPositiveDouble)
                        && (textBox.CaretIndex > 0 && (!textBox.Text?.Contains(',') ?? true)))
                        return;
                }

                e.Handled = true;
            }
        }
    }
    public static void FilterInput(TextBox textBox, TextInputEventArgs e, FilterInputStrategy strategy)
    {
        if (strategy is FilterInputStrategy.AllowAll || e.Text is null)
            return;

        bool allAllowed = true;
        foreach (var c in e.Text)
        {
            if (strategy is FilterInputStrategy.AllowInteger or FilterInputStrategy.AllowDouble
                or FilterInputStrategy.AllowPositiveInteger or FilterInputStrategy.AllowPositiveDouble)
            {
                // Проверяем ввод числа
                if (!AllowedDigitKeysChars.Contains(c))
                {
                    // При вводе числа разрешён минус
                    if (c == MinusKeyChar)
                    {
                        if ((strategy is FilterInputStrategy.AllowInteger or FilterInputStrategy.AllowDouble)
                            && textBox.CaretIndex == 0 && (!textBox.Text?.Contains('-') ?? true))
                            continue;
                    }

                    // При вводе числа разрешён ввод разделителя дробной части
                    if (c == DoubleSeparatorKeyChar)
                    {
                        if ((strategy is FilterInputStrategy.AllowDouble or FilterInputStrategy.AllowPositiveDouble)
                            && (textBox.CaretIndex > 0 && (!textBox.Text?.Contains(',') ?? true)))
                            continue;
                    }

                    allAllowed = false;
                    break;
                }
            }
        }

        if (allAllowed)
            return;
        e.Handled = true;
    }
    public static void FilterInput(object? sender, KeyEventArgs e, FilterInputStrategy strategy)
    {
        var tb = sender as TextBox;
        if (tb is null)
            return;
        FilterInput(tb, e, strategy);
    }
    public static void FilterInput(object? sender, TextInputEventArgs e, FilterInputStrategy strategy)
    {
        var tb = sender as TextBox;
        if (tb is null)
            return;
        FilterInput(tb, e, strategy);
    }
    public async static Task FilterInput(object? sender, RoutedEventArgs e, FilterInputStrategy strategy)
    {
        var topLevel = TopLevel.GetTopLevel(sender as TextBox);
        if (topLevel?.Clipboard is not null)
        {
            string? text = await topLevel.Clipboard.TryGetTextAsync();
            if (!string.IsNullOrEmpty(text))
            {
                var args = new TextInputEventArgs()
                {
                    Source = sender,
                    Text = text,
                    Handled = false
                };
                FilterInput(sender, args, FilterInputStrategy.AllowPositiveDouble);
                if (args.Handled)
                    e.Handled = true;
                else
                    return;
            }
        }

        e.Handled = true;
    }

    public static SKColor MapToSkiaColor(Color color) =>
        new SKColor(color.R, color.G, color.B, color.A);

    public static void OpenExplorerFolder(string path)
    {
        if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
            return;

        try
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                Process.Start("explorer", path);
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                Process.Start("open", path);
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                Process.Start("xdg-open", path);
            }
            else
            {
                CommonLogger.LogError("Not supported OS for folder openin method");
            }
        }
        catch (Exception ex)
        {
            CommonLogger.LogError($"Can't open folder '{path}' because of error: {ex.Message}");
        }
    }

    public static async Task<string> ChooseSingleFile(Visual? window, IEnumerable<FilePickerFileType> fileTypes, string dialogTitle = "Выбор файла")
    {
        var topLevel = TopLevel.GetTopLevel(window);
        if (topLevel is null)
            return string.Empty;

        string path = string.Empty;
        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = dialogTitle,
            AllowMultiple = false,
            FileTypeFilter = fileTypes.ToArray()
        });

        if (files is not null && files.Count > 0)
            path = files[0].Path.LocalPath;
        return path;
    }

    public static string GetAppVersion()
    {
        var version = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version;
        return version?.ToString() ?? string.Empty;
    }
}
