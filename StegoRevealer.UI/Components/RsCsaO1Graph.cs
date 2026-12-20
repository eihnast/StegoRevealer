using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SkiaSharp;
using StegoRevealer.UI.Tools;
using static StegoRevealer.UI.ViewModels.AdditionalInfoWindowViewModels.JointDecisionInfoViewModel;

namespace StegoRevealer.UI.Components;

public class RsCsaO1Graph : Control
{
    private double? _rsValue = null;
    private double? _csaValue = null;

    public RsCsaO1Graph()
    {
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public void SetPoint(double rs, double csa)
    {
        _rsValue = rs;
        _csaValue = csa;
        InvalidateVisual();  // Перерисовать компонент
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var width = Bounds.Width;
        var height = Bounds.Height;

        using var skSurface = SKSurface.Create(new SKImageInfo((int)width, (int)height));
        if (skSurface is null)
            return;

        var canvas = skSurface.Canvas;
        canvas.Clear(SKColors.Transparent);
        var textColor = CommonTools.MapToSkiaColor(CommonTools.GetBrush("SrSecondaryText").Color);
        var graphBackground = CommonTools.MapToSkiaColor(CommonTools.GetBrush("SrJointBackground").Color);
        var emptyZoneColor = CommonTools.MapToSkiaColor(CommonTools.GetBrush("SrJointEmpty").Color);

        float margin = 30;
        float left = 56;
        float plotWidth = (float)width - left - 12;
        float plotHeight = (float)height - 2 * margin;

        const double maxCsa = 2;
        const double maxRs = 6;
        float MapX(double x) => (float)(x / maxCsa * plotWidth) + left;
        float MapY(double y) => (float)(y / maxRs * plotHeight) + margin;

        void DrawZone(SKPoint[] points, SKColor color, string label, float textMarginY = 0, SKColor? textColor = null, bool drawCircuit = true)
        {
            using var builder = new SKPathBuilder();
            builder.MoveTo(points[0]);
            for (int i = 1; i < points.Length; i++)
                builder.LineTo(points[i]);

            builder.Close();
            using var path = builder.Detach();

            // Заливка
            using var fillPaint = new SKPaint
            {
                Color = color,
                Style = SKPaintStyle.Fill,
                IsAntialias = true
            };

            canvas.DrawPath(path, fillPaint);

            // Контур
            if (drawCircuit)
            {
                using var outlinePaint = new SKPaint
                {
                    Color = SKColors.Black,
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = 1.5f,
                    IsAntialias = true
                };
                canvas.DrawPath(path, outlinePaint);
            }

            // Подпись - по центру тяжести (центроид)
            float cx = 0, cy = 0;
            foreach (var p in points)
            {
                cx += p.X;
                cy += p.Y;
            }
            cx /= points.Length;
            cy /= points.Length;

            // Подпись
            using var font = new SKFont
            {
                Size = 16,
                Edging = SKFontEdging.Antialias
            };
            using var paint = new SKPaint
            {
                Color = textColor ?? SKColors.Black,
                IsAntialias = true
            };
            canvas.DrawText(label, cx, cy + textMarginY, SKTextAlign.Center, font, paint);
        }

        // Заливка схемы
        var o0 = new SKPoint[] { new SKPoint(MapX(0), MapY(0)), new SKPoint(MapX(maxCsa), MapY(0)), new SKPoint(MapX(maxCsa), MapY(maxRs)), new SKPoint(MapX(0), MapY(maxRs)) };
        DrawZone(o0, graphBackground, "");

        // Зоны. X - CSA, Y - RS.
        var o1 = new SKPoint[] { new SKPoint(MapX(0), MapY(0)), new SKPoint(MapX(O1CsaMax), MapY(0)), new SKPoint(MapX(O1CsaMax), MapY(O1RsMax)), new SKPoint(MapX(0), MapY(O1RsMax)) };
        DrawZone(o1, emptyZoneColor, "O.1");

        // Подписи осей
        using var largeFont = new SKFont
        {
            Size = 16,
            ScaleX = 1.5f,
            Embolden = true,
            Edging = SKFontEdging.Antialias
        };
        using var smallFont = new SKFont
        {
            Size = 14,
            ScaleX = 1.0f,
            Embolden = false,
            Edging = SKFontEdging.Antialias
        };
        using var largeTextPaint = new SKPaint
        {
            Color = textColor,
            IsAntialias = true
        };
        using var smallTextPaint = new SKPaint
        {
            Color = textColor,
            IsAntialias = true
        };

        canvas.DrawText("CSA (%)", left + plotWidth / 3, margin - 10, SKTextAlign.Center, largeFont, largeTextPaint);
        canvas.Save();
        canvas.RotateDegrees(-90, left - 12, margin + plotHeight / 2);
        canvas.DrawText("RS (%)", left - 12, margin + plotHeight / 2, SKTextAlign.Center, largeFont, largeTextPaint);
        canvas.Restore();

        // Подписи значений на осях
        canvas.DrawText(O1RsMax.ToString("F4"), left - 6, MapY(O1RsMax) + 4, SKTextAlign.Right, smallFont, smallTextPaint);
        canvas.DrawText(O1CsaMax.ToString("F4"), MapX(O1CsaMax), margin - 10, SKTextAlign.Center, smallFont, smallTextPaint);

        // Отрисовка заданной точки, если она установлена
        if (_rsValue.HasValue && _csaValue.HasValue)
        {
            float x = MapX(_csaValue.Value);
            float y = MapY(_rsValue.Value);

            // Нарисовать саму точку (красный круг)
            using var pointPaint = new SKPaint
            {
                Color = SKColors.Red,
                Style = SKPaintStyle.Fill,
                IsAntialias = true
            };
            canvas.DrawCircle(x, y, 4, pointPaint);
        }

        // Вставка на Avalonia DrawingContext
        using var snapshot = skSurface.Snapshot();
        using var skiaImage = snapshot.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = skiaImage.AsStream();
        using var bitmap = new Avalonia.Media.Imaging.Bitmap(stream);
        var destRect = new Rect(0, 0, Bounds.Width, Bounds.Height);
        var sourceRect = new Rect(0, 0, bitmap.PixelSize.Width, bitmap.PixelSize.Height);
        context.DrawImage(bitmap, sourceRect, destRect);
    }
}
