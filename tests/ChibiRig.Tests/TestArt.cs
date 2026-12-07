using SkiaSharp;

namespace ChibiRig.Tests;

/// <summary>시험용 그림을 코드로 만들어요(샘플 그림은 저장소에 없으니까요).</summary>
internal static class TestArt
{
    /// <summary>투명 바탕에 한 가지 색 네모가 있는 그림.</summary>
    public static SKBitmap Rect(int canvasW, int canvasH, int x, int y, int w, int h, SKColor color)
    {
        var bmp = new SKBitmap(new SKImageInfo(canvasW, canvasH, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        bmp.Erase(SKColors.Transparent);
        for (int yy = y; yy < y + h; yy++)
            for (int xx = x; xx < x + w; xx++)
                bmp.SetPixel(xx, yy, color);
        return bmp;
    }

    public static void SavePng(SKBitmap bmp, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var data = bmp.Encode(SKEncodedImageFormat.Png, 100);
        using var fs = File.Create(path);
        data.SaveTo(fs);
    }

    public static string TempFolder()
    {
        string dir = Path.Combine(Path.GetTempPath(), "chibi-rig-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>
    /// 64×64 캔버스의 작은 캐릭터: root → body → arm.
    /// body 는 빨간 네모(20,20)-(40,50), arm 은 파란 네모(40,24)-(56,30) 이고 body 앞에 있어요.
    /// </summary>
    public static ChibiCharacter TinyCharacter()
    {
        var c = new ChibiCharacter { Name = "tiny", CanvasWidth = 64, CanvasHeight = 64 };
        c.Bones.Add(new Bone { Name = "root", Parent = null, PivotX = 30, PivotY = 50 });
        c.Bones.Add(new Bone { Name = "body", Parent = "root", PivotX = 30, PivotY = 40 });
        c.Bones.Add(new Bone { Name = "arm", Parent = "body", PivotX = 40, PivotY = 27 });
        c.Slots.Add(new Slot { Name = "arm", Attachment = "arm" });
        c.Slots.Add(new Slot { Name = "body", Attachment = "body" });
        c.Attachments["arm"] = Region("arm", "arm", 40, 24, 16, 6, SKColors.Blue);
        c.Attachments["body"] = Region("body", "body", 20, 20, 20, 30, SKColors.Red);
        c.Validate();
        return c;
    }

    public static Attachment Region(string name, string bone, int x, int y, int w, int h, SKColor color)
    {
        using var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
        bmp.Erase(color);
        return new Attachment
        {
            Name = name, Type = Attachment.Region, Image = $"images/{name}.png",
            Rect = new RectF(x, y, w, h), Bone = bone, Texture = SKImage.FromBitmap(bmp),
        };
    }
}
