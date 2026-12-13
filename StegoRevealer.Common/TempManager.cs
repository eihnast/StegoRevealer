using StegoRevealer.Common.Entities;
using StegoRevealer.StegoCore.ImageHandlerLib;

namespace StegoRevealer.Common;

public class TempManager
{
    private static TempManager? _instance;
    private static readonly object _lock = new object();
    public static TempManager Instance
    {
        get
        {
            lock (_lock)
            {
                _instance ??= new TempManager();
                return _instance;
            }
        }
    }

    private TempManager()
    {
    }

    private readonly object _tempFilesLock = new object();
    private readonly List<TempFile> _tempImages = new List<TempFile>();
    private readonly List<TempFile> _tempFiles = new List<TempFile>();
    private readonly List<ImageHandler> _openedHandlers = new List<ImageHandler>();

    public void RememberTempImage(string originalPath, string tempPath)
    {
        lock (_tempFilesLock)
            _tempImages.Add(new TempFile { OriginalPath = originalPath, TempPath = tempPath });
    }

    public void RememberTempFile(string originalPath, string tempPath)
    {
        lock (_tempFilesLock)
            _tempFiles.Add(new TempFile { OriginalPath = originalPath, TempPath = tempPath });
    }

    public string? GetOriginalImageByTemp(string tempImgName)
    {
        lock (_tempFilesLock)
            return _tempImages.FirstOrDefault(image => Path.GetFileNameWithoutExtension(image.TempPath).Equals(tempImgName, StringComparison.Ordinal))?.OriginalPath;
    }

    public string? GetOriginalFileByTemp(string tempFileName)
    {
        lock (_tempFilesLock)
            return _tempFiles.FirstOrDefault(file => Path.GetFileNameWithoutExtension(file.TempPath).Equals(tempFileName, StringComparison.Ordinal))?.OriginalPath;
    }

    public void RememberHandler(ImageHandler imageHandler)
    {
        lock (_tempFilesLock)
            _openedHandlers.Add(imageHandler);
    }

    public void ForgetHandler(ImageHandler imageHandler)
    {
        lock (_tempFilesLock)
            _openedHandlers.Remove(imageHandler);
    }

    public void DeleteTempImage(string path, ILoggerService? logger = null)
    {
        logger ??= CommonLogger.Instance;

        lock (_tempFilesLock)
        {
            if (_openedHandlers.Any(handler => Tools.IsPathsEquals(handler.ImgPath, path)))
                return;

            foreach (var image in _tempImages.Where(image => Tools.IsPathsEquals(image.TempPath, path)).ToArray())
            {
                try
                {
                    File.Delete(image.TempPath);
                    _tempImages.Remove(image);
                }
                catch (Exception ex)
                {
                    logger.Log(Constants.LogMessageType.Error, $"Error while deleting temp image '{image.TempPath}': {ex.Message}");
                }
            }
        }
    }

    public void DeleteTempImages(bool withRetry = true, bool onlyWithoutHandlers = false, bool writeToLog = true, ILoggerService? logger = null)
    {
        DeleteTrackedFiles(_tempImages, withRetry, onlyWithoutHandlers, writeToLog, logger ?? CommonLogger.Instance);
    }

    public void DeleteTempFiles(bool withRetry = true, bool writeToLog = true, ILoggerService? logger = null)
    {
        DeleteTrackedFiles(_tempFiles, withRetry, false, writeToLog, logger ?? CommonLogger.Instance);
    }

    private void DeleteTrackedFiles(List<TempFile> files, bool withRetry, bool onlyWithoutHandlers, bool writeToLog, ILoggerService logger)
    {
        lock (_tempFilesLock)
        {
            int attempts = withRetry ? 2 : 1;

            for (int attempt = 0; attempt < attempts; attempt++)
            {
                foreach (var file in files.ToArray())
                {
                    if (onlyWithoutHandlers && _openedHandlers.Any(handler => Tools.IsPathsEquals(handler.ImgPath, file.TempPath)))
                        continue;

                    try
                    {
                        File.Delete(file.TempPath);
                        files.Remove(file);
                    }
                    catch (Exception ex)
                    {
                        logger.Log(Constants.LogMessageType.Error, $"Error while deleting temp file '{file.TempPath}': {ex.Message}");
                    }
                }
            }
        }

        if (writeToLog)
            logger.Log(Constants.LogMessageType.Info, "Temp files cleanup completed");
    }

    public void DeleteImageHandlers(ILoggerService? logger = null)
    {
        logger ??= CommonLogger.Instance;

        ImageHandler[] handlers;

        // Т.к. CloseHandler может ждать окончания анализа, не общий lock
        lock (_tempFilesLock)
            handlers = _openedHandlers.ToArray();

        foreach (var handler in handlers)
        {
            try
            {
                handler.CloseHandler();
                ForgetHandler(handler);
            }
            catch (Exception ex)
            {
                logger.Log(Constants.LogMessageType.Error, $"Error while closing image handler: {ex.Message}");
            }
        }

        logger.Log(Constants.LogMessageType.Info, "Image handler cleanup completed");
    }
}
