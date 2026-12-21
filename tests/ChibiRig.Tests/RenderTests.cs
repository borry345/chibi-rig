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

    [Fact]
    public void 클리핑은_마스크_칸의_그림이_있는_곳에서만_그려요()
    {
        var c = TestArt.TinyCharacter();
        c.Slots[c.SlotIndex("arm")].Clip = "body";   // 팔을 몸통으로 잘라요
        var pose = ChibiPose.Setup(c);
        pose.Bones[c.BoneIndex("arm")].Tx = -10;     // 팔 x 30..46, 몸통 x 20..40
        using var bmp = Render(c, pose);
        Assert.Equal(SKColors.Blue, bmp.GetPixel(35, 26));   // 몸통 안: 그려요
        Assert.Equal(0, bmp.GetPixel(43, 26).Alpha);         // 몸통 밖: 잘려요
        Assert.Equal(0, bmp.GetPixel(40, 26).Alpha);         // 몸통 바로 옆 한 줄도 남지 않아요
        for (int x = 40; x < 48; x++)
            for (int y = 22; y < 32; y++)
                Assert.Equal(0, bmp.GetPixel(x, y).Alpha);
        Assert.Equal(SKColors.Red, bmp.GetPixel(25, 40));    // 마스크 칸은 평소대로

        c.Slots[c.SlotIndex("arm")].Clip = null;
        using var plain = Render(c, pose);
        Assert.Equal(SKColors.Blue, plain.GetPixel(43, 26)); // 안 자르면 그려져요
    }

    [Fact]
    public void 마스크가_움직이면_잘리는_곳도_같이_움직여요()
    {
        var c = TestArt.TinyCharacter();
        c.Slots[c.SlotIndex("arm")].Clip = "body";
        var pose = ChibiPose.Setup(c);
        pose.Bones[c.BoneIndex("body")].Tx = 10;     // 몸통 x 30..50, 팔도 따라가 x 50..66 → 겹치는 곳이 없어요
        pose.Bones[c.BoneIndex("arm")].Tx = -10;     // 팔 x 40..56 → 40..50 만 남아요
        using var bmp = Render(c, pose);
        Assert.Equal(SKColors.Blue, bmp.GetPixel(45, 26));
        Assert.Equal(0, bmp.GetPixel(53, 26).Alpha);
    }

    [Fact]
    public void 마스크_칸이_비면_잘리는_칸은_안_그려요()
    {
        var c = TestArt.TinyCharacter();
        c.Slots[c.SlotIndex("arm")].Clip = "body";
        var pose = ChibiPose.Setup(c);
        pose.Bones[c.BoneIndex("arm")].Tx = -10;
        pose.SlotAttachments[c.SlotIndex("body")] = null;
        using var bmp = Render(c, pose);
        Assert.Equal(0, bmp.GetPixel(35, 26).Alpha);
    }

    /// <summary>왼쪽 반은 초록, 오른쪽 반은 노랑인 작은 그림(4×2)을 arm 에 끼워요. rect 는 16×6 그대로예요.</summary>
    private static ChibiCharacter TwoToneArm(bool flip)
    {
        var c = TestArt.TinyCharacter();
        using var bmp = new SKBitmap(new SKImageInfo(4, 2, SKColorType.Rgba8888, SKAlphaType.Premul));
        bmp.Erase(SKColors.Lime);
        for (int y = 0; y < 2; y++)
            for (int x = 2; x < 4; x++)
                bmp.SetPixel(x, y, SKColors.Yellow);
        var a = c.Attachments["arm"];
        a.Texture = SKImage.FromBitmap(bmp);
        a.Flip = flip;
        a.Invalidate();
        return c;
    }

    [Fact]
    public void rect_크기가_그림과_다르면_rect_에_맞춰_늘려요()
    {
        var c = TwoToneArm(flip: false);
        using var bmp = Render(c, ChibiPose.Setup(c));
        Assert.Equal(SKColors.Lime, bmp.GetPixel(42, 26));      // 왼쪽 반
        Assert.Equal(SKColors.Yellow, bmp.GetPixel(53, 26));    // 오른쪽 반 (늘리지 않으면 그림 밖)
        Assert.Equal(SKColors.Yellow, bmp.GetPixel(53, 29));    // 아래쪽까지
    }

    [Fact]
    public void flip_이면_rect_안에서_좌우로_뒤집어_그려요()
    {
        var c = TwoToneArm(flip: true);
        using var bmp = Render(c, ChibiPose.Setup(c));
        Assert.Equal(SKColors.Yellow, bmp.GetPixel(42, 26));
        Assert.Equal(SKColors.Lime, bmp.GetPixel(53, 26));
        Assert.Equal(SKColors.Red, bmp.GetPixel(39, 26));       // rect 밖(body)은 그대로
    }
}
