using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SkiaSharp;
using StegoRevealer.UI.Tools;
using System;
using static StegoRevealer.UI.ViewModels.AdditionalInfoWindowViewModels.JointDecisionInfoViewModel;

namespace StegoRevealer.UI.Components;

public class RsCsaGraph : Control
{
    private double? _rsValue = null;
    private double? _csaValue = null;

    public RsCsaGraph()
    {
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch;
    }

    public void SetPoint(double rs, double csa)
    {
        _rsValue = rs;
        _csaValue = csa;
        InvalidateVisual();  // Перерисовать компонент
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var w = double.IsNaN(Width) ? availableSize.Width : Width;
        var h = double.IsNaN(Height) ? availableSize.Height : Height;

        if (double.IsInfinity(w) && double.IsInfinity(h))
        {
            var s = 200; // дефолт
            s = (int)Math.Clamp(s, Math.Max(MinWidth, MinHeight), Math.Min(MaxWidth, MaxHeight));
            return new Size(s, s);
        }

        if (double.IsInfinity(w)) w = h;
        if (double.IsInfinity(h)) h = w;

        var side = Math.Min(w, h);

        var minSide = Math.Max(MinWidth, MinHeight);
        var maxSide = Math.Min(MaxWidth, MaxHeight);
        if (double.IsInfinity(maxSide)) maxSide = double.MaxValue;

        side = Math.Clamp(side, minSide, maxSide);

        return new Size(side, side);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var side = Math.Min(finalSize.Width, finalSize.Height);

        var minSide = Math.Max(MinWidth, MinHeight);
        var maxSide = Math.Min(MaxWidth, MaxHeight);
        if (double.IsInfinity(maxSide)) maxSide = double.MaxValue;

        side = Math.Clamp(side, minSide, maxSide);

        return new Size(side, side);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var width = Bounds.Width;
        var height = Bounds.Height;
        var minSize = Math.Min(width, height);
        width = minSize;
        height = minSize;

        using var skSurface = SKSurface.Create(new SKImageInfo((int)width, (int)height));
        if (skSurface is null)
            return;

        var canvas = skSurface.Canvas;
        canvas.Clear(SKColors.Transparent);
        var textColor = CommonTools.MapToSkiaColor(CommonTools.GetBrush("SrSecondaryText").Color);
        var graphBackground = CommonTools.MapToSkiaColor(CommonTools.GetBrush("SrJointBackground").Color);
        var emptyZoneColor = CommonTools.MapToSkiaColor(CommonTools.GetBrush("SrJointEmpty").Color);

        float margin = 40;
        float plotWidth = (float)width - 2 * margin;
        float plotHeight = (float)height - 2 * margin;

        float MapX(double x) => (float)(x / 100.0 * plotWidth) + margin;
        float MapY(double y) => (float)(y / 100.0 * plotHeight) + margin;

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

        // Пунктирные линии
        void DashedLine(float x1, float y1, float x2, float y2)
        {
            using var dashEffect = SKPathEffect.CreateDash(new float[] { 8, 8 }, 0);
            using var paint = new SKPaint
            {
                Color = SKColors.Black,
                PathEffect = dashEffect,
                StrokeWidth = 2,
                Style = SKPaintStyle.Stroke
            };
            canvas.DrawLine(x1, y1, x2, y2, paint);
        }

        // Заливка схемы
        var o0 = new SKPoint[] { new SKPoint(MapX(0), MapY(0)), new SKPoint(MapX(100), MapY(0)), new SKPoint(MapX(100), MapY(100)), new SKPoint(MapX(0), MapY(100)) };
        DrawZone(o0, graphBackground, "");

        // Пунктирные линии
        DashedLine(MapX(30), MapY(O1RsMax), MapX(100), MapY(O1RsMax));
        DashedLine(MapX(0), MapY(30), MapX(100), MapY(30));
        DashedLine(MapX(0), MapY(80), MapX(100), MapY(80));
        DashedLine(MapX(95), MapY(0), MapX(95), MapY(100));

        // Зоны. X - CSA, Y - RS.
        var o1Real = new SKPoint[] { new SKPoint(MapX(0), MapY(0)), new SKPoint(MapX(O1CsaMax), MapY(0)), new SKPoint(MapX(O1CsaMax), MapY(O1RsMax)), new SKPoint(MapX(0), MapY(O1RsMax)) };
        var o2 = new SKPoint[] { new SKPoint(MapX(0), MapY(0)), new SKPoint(MapX(O1CsaMax), MapY(0)), new SKPoint(MapX(10), MapY(30)), new SKPoint(MapX(0), MapY(30)) };
        var o3 = new SKPoint[] { new SKPoint(MapX(O1CsaMax), MapY(0)), new SKPoint(MapX(30), MapY(0)), new SKPoint(MapX(30), MapY(30)) };
        var o4 = new SKPoint[] { new SKPoint(MapX(0), MapY(30)), new SKPoint(MapX(30), MapY(30)), new SKPoint(MapX(30), MapY(80)), new SKPoint(MapX(0), MapY(80)) };
        var o5 = new SKPoint[] { new SKPoint(MapX(0), MapY(80)), new SKPoint(MapX(30), MapY(80)), new SKPoint(MapX(30), MapY(100)), new SKPoint(MapX(0), MapY(100)) };
        var o6 = new SKPoint[] { new SKPoint(MapX(95), MapY(0)), new SKPoint(MapX(100), MapY(0)), new SKPoint(MapX(100), MapY(30)), new SKPoint(MapX(95), MapY(30)) };
        var o7 = new SKPoint[] { new SKPoint(MapX(95), MapY(80)), new SKPoint(MapX(100), MapY(80)), new SKPoint(MapX(100), MapY(100)), new SKPoint(MapX(95), MapY(100)) };

        DrawZone(o2, SKColors.LightBlue, "O.2", 15);
        DrawZone(o3, SKColors.LightGreen, "O.3");
        DrawZone(o4, SKColors.LightBlue, "O.4");
        DrawZone(o5, SKColors.LightBlue, "O.5");
        DrawZone(o6, SKColors.LightGreen, "O.6");
        DrawZone(o7, SKColors.LightBlue, "O.7");
        DrawZone(o1Real, emptyZoneColor, "");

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

        canvas.DrawText("CSA (%)", margin + plotWidth / 2, margin - 10, SKTextAlign.Center, largeFont, largeTextPaint);
        canvas.Save();
        canvas.RotateDegrees(-90, margin - 10, margin + plotHeight / 2);
        canvas.DrawText("RS (%)", margin - 10, margin + plotHeight / 2, SKTextAlign.Right, largeFont, largeTextPaint);
        canvas.Restore();

        // Подписи значений на осях
        canvas.DrawText("30", margin - 15, MapY(30) + 3, SKTextAlign.Right, smallFont, smallTextPaint);
        canvas.DrawText("80", margin - 15, MapY(80) + 3, SKTextAlign.Right, smallFont, smallTextPaint);
        canvas.DrawText("100", margin - 15, MapY(100) + 3, SKTextAlign.Right, smallFont, smallTextPaint);
        canvas.DrawText("O.1", MapX(O1CsaMax / 2), margin - 10, SKTextAlign.Center, smallFont, smallTextPaint);
        canvas.DrawText("30", MapX(30), margin - 10, SKTextAlign.Center, smallFont, smallTextPaint);
        canvas.DrawText("100", MapX(100), margin - 10, SKTextAlign.Center, smallFont, smallTextPaint);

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
        var destRect = new Rect(0, 0, width, height);
        var sourceRect = new Rect(0, 0, bitmap.PixelSize.Width, bitmap.PixelSize.Height);
        context.DrawImage(bitmap, sourceRect, destRect);
    }
}
