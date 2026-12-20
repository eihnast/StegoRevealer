using SharpCompress.Common;
using SkiaSharp;
using StegoRevealer.StegoCore.ImageHandlerLib;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace StegoRevealer.Common;

public static class Tools
{
    public static string GetFormattedJson<T>(T obj, bool notIndented = false)
    {
        return JsonSerializer.Serialize(obj, new JsonSerializerOptions
        {
            WriteIndented = !notIndented,
            PropertyNamingPolicy = null,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,  // Убрать экранирование кириллицы в Unicode escaping
            Converters =
            {
                new JsonStringEnumConverter(),
                new LogMessageListConverter()
            },
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals  // Включает вывод NaN, Infinity
        });
    }

    private static readonly string TempRootPath = Path.Combine(Path.GetTempPath(), "StegoRevealer");
    private static readonly object _configPathLock = new object();

    public static string GetOrCreateLogsDirPath() => Directory.CreateDirectory(TempRootPath).FullName;

    public static string GetOrCreateTempDirPath()
    {
        // Временные файлы каждого экземпляра приложения храним отдельно
        string directory = Path.Combine(TempRootPath, "Files", Environment.ProcessId.ToString());
        return Directory.CreateDirectory(directory).FullName;
    }

    public static string GetOrCreateConfigurationDirPath()
    {
        string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StegoRevealer");
        return Directory.CreateDirectory(directory).FullName;
    }

    public static string GetConfigurationFilePath(string fileName)
    {
        lock (_configPathLock)
        {
            string path = Path.Combine(GetOrCreateConfigurationDirPath(), fileName);

            if (!File.Exists(path))
            {
                string oldDirectory = Path.GetTempPath();
                if (OperatingSystem.IsWindows())
                    oldDirectory = Directory.GetParent(oldDirectory)?.Parent?.FullName ?? oldDirectory;

                string oldPath = Path.Combine(oldDirectory, "StegoRevealer", fileName);
                if (File.Exists(oldPath))
                    File.Copy(oldPath, path, overwrite: false);
            }

            return path;
        }
    }

    public static string? CopyFileToTemp(string filePath, bool useGuid = false)
    {
        if (File.Exists(filePath))
        {
            string tempFileName = CreateTempFilenameWithoutExt(useGuid);
            string newPath = CreateTempPath(tempFileName + Path.GetExtension(filePath));

            try
            {
                File.Copy(filePath, newPath);
            }
            catch (Exception ex)
            {
                CommonLogger.LogError(ex.Message);
                return null;
            }

            return newPath;
        }

        return null;
    }

    public static string CreateTempFilenameWithoutExt(bool useGuid = false) =>
        useGuid ? Guid.NewGuid().ToString() : Path.GetFileNameWithoutExtension(Path.GetRandomFileName());
    public static string CreateTempPath(string fileName) => Path.Combine(GetOrCreateTempDirPath(), fileName);

    public static bool TryDeleteTempFile(string filePath)
    {
        if (File.Exists(filePath))
        {
            var dirName = Path.GetDirectoryName(filePath);
            var tempPath = GetOrCreateTempDirPath();

            if (IsPathsEquals(dirName, tempPath) || IsInFolder(dirName, tempPath))
            {
                try
                {
                    File.Delete(filePath);
                }
                catch (Exception ex)
                {
                    CommonLogger.LogError(ex.Message);
                    return false;
                }

                return true;
            }
        }

        return false;
    }

    public static bool TrySaveImageFromBytes(byte[] imageData, string imgPath)
    {
        using var skStream = new SKMemoryStream(imageData);
        using var codec = SKCodec.Create(skStream);

        if (codec is null)
            return false;

        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var skBitmap = new SKBitmap(info);

        if (codec.GetPixels(info, skBitmap.GetPixels()) != SKCodecResult.Success)
            return false;

        using var data = skBitmap.Encode(SKEncodedImageFormat.Png, 100);

        if (data is null)
            return false;

        using var output = File.Create(imgPath);
        data.SaveTo(output);


        return true;
    }

    public static bool IsPathsEquals(string? path1, string? path2)
    {
        if (string.IsNullOrEmpty(path1) || string.IsNullOrEmpty(path2))
            return path1 == path2;

        string normalizedPath1 = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path1));
        string normalizedPath2 = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path2));
        var comparisonType = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        return normalizedPath1.Equals(normalizedPath2, comparisonType);
    }

    public static bool IsInFolder(string? path, string? folderPath)
    {
        if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(folderPath))
            return false;

        string normalizedPath = Path.GetFullPath(path);
        string normalizedFolder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folderPath));
        if (!Path.EndsInDirectorySeparator(normalizedFolder))
            normalizedFolder += Path.DirectorySeparatorChar;

        var comparisonType = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return normalizedPath.StartsWith(normalizedFolder, comparisonType);
    }

    private static List<string> _tabChangeMethods = ["TurnToAnalyzer", "TurnToHider", "TurnToExtractor", "TurnToInfoPage", "TurnToSettingsPage"];
    public static bool IsActionWhileTabChanged()
    {
        // Костыль, который проверяет, что вызов действия пришёл изначально из-за изменения вкладки.
        // Проблема в том, что при смене вкладки Avalonia почему-то вызывает метод свойства Unchecked на ToggleButton.
        // (вероятно, баг, т.к. для CheckBox-ов Unchecked не вызывается при смене вкладки) - из-за этого выбор метода/способа сбрасывается

        var stackTrace = new StackTrace();
        bool isTabChanged = stackTrace.GetFrames().FirstOrDefault(
            frame => StringContainsAnyOfSubstring(frame.GetMethod()?.Name ?? string.Empty, _tabChangeMethods)) is not null;
        return isTabChanged;
    }

    public static bool StringContainsAnyOfSubstring(string str, IEnumerable<string> substrings)
    {
        if (substrings.Any(substring => str.Contains(substring, StringComparison.OrdinalIgnoreCase)))
            return true;
        return false;
    }

    public static int GetContainerFrequencyVolume(ImageHandler img) => (img.Height / 8) * (img.Width / 8);

    public static string AddColon(string str, bool withSpace = true) => str + ":" + (withSpace ? " " : "");

    public static string GetElapsedTime(long elapsedTime) => elapsedTime.ToString() + " " + Constants.ResultsDefaults.ElapsedTimeMeasure;

    public static string GetValueAsPercents(double? value) => value is null ? $"{null}" : string.Format("{0:P2}", value);
    public static string GetFormattedDouble(double? value) => value is null ? $"{null}" : string.Format("{0:f2}", value);
    public static string GetLongFormattedDouble(double? value) => value is null or double.NaN ? $"–" : (value == 0.0 ? "0,0" : string.Format("{0:F5}", value));

    public static string GetStartOfBase64(string base64String) => base64String.Length > 25 ? base64String[..25] : base64String;

    public static bool IsLocalPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;
        return Uri.TryCreate(path, UriKind.Absolute, out var uri) ? uri.IsFile : !path.Contains("://");
    }

    public static bool IsWebPath(string path)
    {
        return Uri.TryCreate(path, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }
}
