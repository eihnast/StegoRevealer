using Avalonia.Media.Imaging;
using ReactiveUI;
using StegoRevealer.StegoCore.ImageHandlerLib;
using StegoRevealer.UI.Tools;
using StegoRevealer.UI.Tools.MvvmTools;
using System.Reactive;

namespace StegoRevealer.UI.ViewModels.BaseViewModels;

/// <summary>
/// Общая часть вкладок стегоанализа, встраивания и извлечения
/// </summary>
public abstract class ImageTabViewModelBase : MainWindowViewModelBaseChild
{
    protected ImageTabViewModelBase(MainWindowViewModel rootViewModel, InstancesListAccessor viewModelsList) : base(rootViewModel, viewModelsList) { }

    [Experimental]
    protected ImageTabViewModelBase() : base() { }


    /// <summary>
    /// Текущее выбранное изображение
    /// </summary>
    public ImageHandler? CurrentImage
    {
        get => _currentImage;
        set
        {
            this.RaiseAndSetIfChanged(ref _currentImage, value);
            var image = value?.GetScImage();
            ImageFormatName = image?.SourceFormat.ToString().ToUpperInvariant() ?? string.Empty;
            HasAlphaChannel = image?.SourceHasAlpha ?? false;
            IsGrayscale = image is not null && CheckGrayscale(image);
        }
    }
    private ImageHandler? _currentImage;

    public string ImageFormatName
    {
        get => _imageFormatName;
        private set => this.RaiseAndSetIfChanged(ref _imageFormatName, value);
    }
    private string _imageFormatName = string.Empty;

    public bool HasAlphaChannel
    {
        get => _hasAlphaChannel;
        private set => this.RaiseAndSetIfChanged(ref _hasAlphaChannel, value);
    }
    private bool _hasAlphaChannel;

    public bool IsGrayscale
    {
        get => _isGrayscale;
        private set => this.RaiseAndSetIfChanged(ref _isGrayscale, value);
    }
    private bool _isGrayscale;

    // Чёрно-белое изображение может быть сохранено и в RGB
    private static bool CheckGrayscale(ScImage image)
    {
        for (int y = 0; y < image.Height; y++)
        {
            foreach (var pixel in image.GetPixelRow(y))
            {
                if (pixel.Red != pixel.Green || pixel.Red != pixel.Blue)
                    return false;
            }
        }

        return true;
    }


    // Отображаемое на форме изображение

    /// <summary>
    /// Обработчик текущего отображаемого изображения (может не соответствовать изначально выбранному)
    /// </summary>
    public ImageHandler? DrawnImage
    {
        get => _drawnImage;
        set
        {
            _drawnImage = value;
            if (_drawnImage is not null)
                DrawnImageSource = CommonTools.GetAvaloniaBitmapFromImageHandler(_drawnImage);
            else
                DrawnImageSource = null;
        }
    }
    private ImageHandler? _drawnImage;

    /// <summary>
    /// Источник текущего отображаемого изображения
    /// </summary>
    public Bitmap? DrawnImageSource
    {
        get => _drawnImageSource;
        private set
        {
            var previous = _drawnImageSource;
            this.RaiseAndSetIfChanged(ref _drawnImageSource, value);

            // Удаляем старое
            if (!ReferenceEquals(previous, value))
                previous?.Dispose();
        }
    }
    private Bitmap? _drawnImageSource;  // Источник для отображения
}
