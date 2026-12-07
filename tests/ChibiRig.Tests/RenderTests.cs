using SkiaSharp;

namespace ChibiRig.Tests;

public class RenderTests
{
    private static SKBitmap Render(ChibiCharacter c, ChibiPose pose, bool flip = false) =>
        ChibiRenderer.RenderToBitmap(c, pose, c.CanvasWidth, c.CanvasHeight, flip);

    [Fact]
    public void 기본_자세는_원래_그림과_같아요()
    {
        var c = TestArt.TinyCharacter();
        using var bmp = Render(c, ChibiPose.Setup(c));
        Assert.Equal(SKColors.Red, bmp.GetPixel(20, 20));     // body 왼쪽 위
        Assert.Equal(SKColors.Red, bmp.GetPixel(39, 49));     // body 오른쪽 아래
        Assert.Equal(SKColors.Blue, bmp.GetPixel(40, 24));    // arm
        Assert.Equal(SKColors.Blue, bmp.GetPixel(55, 29));
        Assert.Equal(0, bmp.GetPixel(19, 20).Alpha);          // 바깥은 투명
        Assert.Equal(0, bmp.GetPixel(56, 26).Alpha);
        Assert.Equal(0, bmp.GetPixel(40, 30).Alpha);
    }

    [Fact]
    public void 앞_칸이_뒤_칸을_가려요()
    {
        var c = TestArt.TinyCharacter();
        // arm 을 body 위로 옮겨 겹치게 해요.
        var pose = ChibiPose.Setup(c);
        pose.Bones[c.BoneIndex("arm")].Tx = -10;
        using var bmp = Render(c, pose);
        Assert.Equal(SKColors.Blue, bmp.GetPixel(35, 26));
    }

    [Fact]
    public void 뼈를_돌리면_조각이_돌아요()
    {
        var c = TestArt.TinyCharacter();
        var pose = ChibiPose.Setup(c);
        pose.Bones[c.BoneIndex("arm")].Rotate = 90; // 기준점 (40,27): 오른쪽으로 뻗은 팔이 아래로
        using var bmp = Render(c, pose);
        Assert.Equal(0, bmp.GetPixel(52, 27).Alpha);          // 원래 자리는 비고
        Assert.Equal(SKColors.Blue, bmp.GetPixel(40, 38));    // 아래쪽에 생겨요
    }

    [Fact]
    public void 좌우_반전은_root_x_를_축으로_뒤집어요()
    {
        var c = TestArt.TinyCharacter(); // root x = 30
        using var bmp = Render(c, ChibiPose.Setup(c), flip: true);
        // arm (40..55, 24..29) → x' = 60 − x → 5..20
        Assert.Equal(SKColors.Blue, bmp.GetPixel(10, 26));
        Assert.Equal(0, bmp.GetPixel(50, 26).Alpha);
        // body: 픽셀 20..39 → 뒤집어도 20..39 (가운데가 30 이라서)
        Assert.Equal(SKColors.Red, bmp.GetPixel(20, 40));
        Assert.Equal(SKColors.Red, bmp.GetPixel(39, 40));
        Assert.Equal(0, bmp.GetPixel(41, 40).Alpha);
    }

    [Fact]
    public void 같은_입력은_같은_픽셀이에요()
    {
        var c = TestArt.TinyCharacter();
        var pose = ChibiPose.Setup(c);
        pose.Bones[c.BoneIndex("body")].Rotate = 17.5f;
        pose.Bones[c.BoneIndex("arm")].Rotate = -33f;
        using var a = Render(c, pose);
        using var b = Render(c, pose);
        Assert.True(a.GetPixelSpan().SequenceEqual(b.GetPixelSpan()));
    }

    [Fact]
    public void 빈_칸과_모르는_종류는_안_그려요()
    {
        var c = TestArt.TinyCharacter();
        var pose = ChibiPose.Setup(c);
        pose.SlotAttachments[c.SlotIndex("arm")] = null;
        c.Attachments["weird"] = new Attachment { Name = "weird", Type = "sprite-sheet" };
        pose.SlotAttachments[c.SlotIndex("body")] = "weird";
        using var bmp = Render(c, pose);
        Assert.Equal(0, bmp.GetPixel(45, 26).Alpha);
        Assert.Equal(0, bmp.GetPixel(30, 30).Alpha);
    }

    [Fact]
    public void 메시는_가중치대로_점을_섞어요()
    {
        // 세로로 긴 초록 띠(8×40)를 위쪽 뼈 a 와 아래쪽 뼈 b 에 묶어요. b 를 오른쪽으로 20 옮기면 아래쪽만 따라가요.
        var c = new ChibiCharacter { CanvasWidth = 64, CanvasHeight = 64 };
        c.Bones.Add(new Bone { Name = "a", Parent = null, PivotX = 14, PivotY = 10 });
        c.Bones.Add(new Bone { Name = "b", Parent = "a", PivotX = 14, PivotY = 50 });
        var strip = TestArt.Region("strip", "a", 10, 10, 8, 40, SKColors.Lime);
        var a = new[] { new BoneWeight("a", 1) };
        var b = new[] { new BoneWeight("b", 1) };
        c.Attachments["strip"] = new Attachment
        {
            Name = "strip", Type = Attachment.Mesh, Rect = strip.Rect, Texture = strip.Texture,
            Vertices = [10, 10, 18, 10, 18, 50, 10, 50],
            Triangles = [0, 1, 2, 0, 2, 3],
            Weights = [a, a, b, b],
        };
        c.Slots.Add(new Slot { Name = "strip", Attachment = "strip" });
        c.Validate();

        var pose = ChibiPose.Setup(c);
        pose.Bones[1].Tx = 20;
        using var bmp = ChibiRenderer.RenderToBitmap(c, pose, 64, 64);
        Assert.Equal(SKColors.Lime, bmp.GetPixel(14, 12));    // 위는 제자리
        Assert.Equal(SKColors.Lime, bmp.GetPixel(33, 48));    // 아래는 20 옮겨 감
        Assert.Equal(0, bmp.GetPixel(13, 48).Alpha);
    }
}
