using SkiaSharp;

namespace ChibiRig.Authoring;

/// <summary>그림을 원래 색 그대로(알파를 곱하지 않은 RGBA) 다루는 도구.</summary>
public static class ImageTools
{
    private static SKImageInfo Info(int w, int h) => new(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul);

    public static SKBitmap DecodeUnpremul(string path)
    {
        using var codec = SKCodec.Create(path) ?? throw new InvalidDataException($"그림을 읽지 못했어요: {path}");
        var bmp = new SKBitmap(Info(codec.Info.Width, codec.Info.Height));
        var r = codec.GetPixels(bmp.Info, bmp.GetPixels());
        if (r != SKCodecResult.Success)
        {
            bmp.Dispose();
            throw new InvalidDataException($"그림을 읽지 못했어요({r}): {path}");
        }
        return bmp;
    }

    public static SKBitmap DecodeUnpremul(byte[] png)
    {
        using var data = SKData.CreateCopy(png);
        using var codec = SKCodec.Create(data) ?? throw new InvalidDataException("그림을 읽지 못했어요.");
        var bmp = new SKBitmap(Info(codec.Info.Width, codec.Info.Height));
        var r = codec.GetPixels(bmp.Info, bmp.GetPixels());
        if (r != SKCodecResult.Success)
        {
            bmp.Dispose();
            throw new InvalidDataException($"그림을 읽지 못했어요({r}).");
        }
        return bmp;
    }

    /// <summary>알파 &gt; threshold 인 픽셀의 범위(끝 포함). 없으면 null.</summary>
    public static (int X0, int Y0, int X1, int Y1)? OpaqueBounds(SKBitmap bmp, int threshold)
    {
        var px = bmp.GetPixelSpan();
        int w = bmp.Width, h = bmp.Height, stride = bmp.RowBytes;
        int x0 = w, y0 = h, x1 = -1, y1 = -1;
        for (int y = 0; y < h; y++)
        {
            int row = y * stride;
            for (int x = 0; x < w; x++)
            {
                if (px[row + x * 4 + 3] <= threshold) continue;
                if (x < x0) x0 = x;
                if (x > x1) x1 = x;
                if (y < y0) y0 = y;
                if (y > y1) y1 = y;
            }
        }
        return x1 < 0 ? null : (x0, y0, x1, y1);
    }

    public static SKBitmap Crop(SKBitmap src, int x, int y, int w, int h)
    {
        var dst = new SKBitmap(Info(w, h));
        var s = src.GetPixelSpan();
        var d = dst.GetPixelSpan();
        for (int row = 0; row < h; row++)
            s.Slice((y + row) * src.RowBytes + x * 4, w * 4).CopyTo(d.Slice(row * dst.RowBytes, w * 4));
        return dst;
    }

    public static void SavePng(SKBitmap bmp, string path)
    {
        using var data = bmp.Encode(SKEncodedImageFormat.Png, 100);
        using var fs = File.Create(path);
        data.SaveTo(fs);
    }
}
