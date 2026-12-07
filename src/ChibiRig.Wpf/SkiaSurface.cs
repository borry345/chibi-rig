using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SkiaSharp;

namespace ChibiRig.Wpf;

/// <summary>
/// SkiaSharp 로 그리는 WPF 요소(CPU 그리기). 투명 창에서도 돼요.
/// 그림은 실제 픽셀 크기로 만들고, OnPaint 에는 WPF 단위(1/96 인치)로 맞춘 캔버스를 줘요.
/// </summary>
public class SkiaSurface : FrameworkElement
{
    /// <summary>화면 배율에 더 곱하는 배율. 편집기의 스크린샷 모드가 써요.</summary>
    public static double ExtraScale { get; set; } = 1;

    private WriteableBitmap? _bitmap;

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 1 || h < 1) return;

        double dpi = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        double scale = dpi * ExtraScale;
        int pw = Math.Max(1, (int)Math.Ceiling(w * scale)), ph = Math.Max(1, (int)Math.Ceiling(h * scale));
        if (_bitmap == null || _bitmap.PixelWidth != pw || _bitmap.PixelHeight != ph)
            _bitmap = new WriteableBitmap(pw, ph, 96 * scale, 96 * scale, PixelFormats.Pbgra32, null);

        _bitmap.Lock();
        var info = new SKImageInfo(pw, ph, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var surface = SKSurface.Create(info, _bitmap.BackBuffer, _bitmap.BackBufferStride))
        {
            var canvas = surface.Canvas;
            canvas.Clear(SKColors.Transparent);
            canvas.Scale((float)scale);
            OnPaint(canvas, (float)w, (float)h);
        }
        _bitmap.AddDirtyRect(new Int32Rect(0, 0, pw, ph));
        _bitmap.Unlock();
        dc.DrawImage(_bitmap, new Rect(0, 0, w, h));
    }

    /// <summary>width·height 는 WPF 단위.</summary>
    protected virtual void OnPaint(SKCanvas canvas, float width, float height)
    {
    }
}
