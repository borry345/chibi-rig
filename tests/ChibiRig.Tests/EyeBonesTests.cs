using ChibiRig.Authoring;
using SkiaSharp;

namespace ChibiRig.Tests;

/// <summary>눈꺼풀·눈동자 뼈 만들기. (DESIGN.md 21-2)</summary>
public class EyeBonesTests
{
    private static readonly SKColor Lash = SKColors.Black, White = SKColors.White, Iris = SKColors.Blue, Closed = SKColors.Gray;

    private static Attachment Art(string folder, string name, int x, int y, int w, int h, SKColor color, Func<int, int, bool> opaque)
    {
        var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        bmp.Erase(SKColors.Transparent);
        for (int yy = 0; yy < h; yy++)
            for (int xx = 0; xx < w; xx++)
                if (opaque(xx, yy)) bmp.SetPixel(xx, yy, color);
        TestArt.SavePng(bmp, Path.Combine(folder, "images", name + ".png"));
        return new Attachment
        {
            Name = name, Type = Attachment.Region, Image = $"images/{name}.png",
            Rect = new RectF(x, y, w, h), Bone = "head", Texture = SKImage.FromBitmap(bmp),
        };
    }

    /// <summary>
    /// 64×64 캔버스의 왼쪽 눈 하나.
    /// 속눈썹 (10,10) 30×24: 윗선 띠는 위 6줄(y 10~16), 옆선은 왼쪽 4칸이 끝까지.
    /// 흰자 (12,14) 26×20, 눈동자 (20,16) 10×16, 감은 눈 그림 (10,27) 30×6 → 감은 선 y = 30. 띠의 아랫가 y = 16 → 내려올 거리 14.
    /// </summary>
    private static (ChibiCharacter C, string Folder) Eye(bool withIris = true)
    {
        string folder = TestArt.TempFolder();
        var c = new ChibiCharacter { Name = "eye", CanvasWidth = 64, CanvasHeight = 64 };
        c.Bones.Add(new Bone { Name = "root", Parent = null, PivotX = 32, PivotY = 60 });
        c.Bones.Add(new Bone { Name = "head", Parent = "root", PivotX = 32, PivotY = 40 });
        c.Attachments["eyelash_l"] = Art(folder, "eyelash_l", 10, 10, 30, 24, Lash, (x, y) => y < 6 || x < 4);
        c.Attachments["eyewhite_l"] = Art(folder, "eyewhite_l", 12, 14, 26, 20, White, (_, _) => true);
        c.Attachments["closed_l"] = Art(folder, "closed_l", 10, 27, 30, 6, Closed, (_, _) => true);
        c.Slots.Add(new Slot { Name = "eyelash_l", Attachment = "eyelash_l" });
        if (withIris)
        {
            c.Attachments["irides_l"] = Art(folder, "irides_l", 20, 16, 10, 16, Iris, (_, _) => true);
            c.Slots.Add(new Slot { Name = "irides_l", Attachment = "irides_l" });
        }
        c.Slots.Add(new Slot { Name = "eyewhite_l", Attachment = "eyewhite_l" });
        var open = new Dictionary<string, string?> { ["eyelash_l"] = "eyelash_l", ["eyewhite_l"] = "eyewhite_l" };
        var shut = new Dictionary<string, string?> { ["eyelash_l"] = "closed_l", ["eyewhite_l"] = null };
        if (withIris)
        {
            open["irides_l"] = "irides_l";
            shut["irides_l"] = null;
        }
        c.Swaps["face"] = new() { ["default"] = open, ["calm"] = shut };
        c.Roles["eyes_closed"] = new SwapRole { Swap = "face", Value = "calm", Slots = { "eyelash_l", "irides_l", "eyewhite_l" } };
        c.Validate();
        return (c, folder);
    }

    private static SKBitmap Render(ChibiCharacter c, float lid, float gazeX = 0)
    {
        var pose = ChibiPose.Setup(c);
        pose.Bones[c.BoneIndex("eyelid_l")].Sy = lid;
        pose.Bones[c.BoneIndex("iris_l")].Tx = gazeX;
        return ChibiRenderer.RenderToBitmap(c, pose, c.CanvasWidth, c.CanvasHeight);
    }

    [Fact]
    public void 뼈를_만들고_흰자와_눈동자를_옮겨_붙여요()
    {
        var (c, folder) = Eye();
        var r = EyeBones.Add(c, folder);
        Assert.Equal(1, r.Made);
        Assert.Empty(r.Skipped);
        c.Validate();

        var lid = c.Bones[c.BoneIndex("eyelid_l")];
        Assert.Equal("head", lid.Parent);
        Assert.Equal(30f, lid.PivotY);                                   // 감은 눈 그림의 세로 가운데
        Assert.Equal(25f, lid.PivotX);                                   // 흰자의 가로 가운데
        var iris = c.Bones[c.BoneIndex("iris_l")];
        Assert.Equal((25f, 24f), (iris.PivotX, iris.PivotY));

        Assert.Equal("eyelid_l", c.Attachments["eyewhite_l"].Bone);
        Assert.Equal("iris_l", c.Attachments["irides_l"].Bone);
        Assert.Equal("eyewhite_l", c.Slots[c.SlotIndex("irides_l")].Clip);
        Assert.Equal(Attachment.Mesh, c.Attachments["eyelash_l"].Type);
        Assert.True(MeshAuthoring.ReadGen(c.Attachments["eyelash_l"]).Manual);
        Assert.Equal("head", c.Attachments["closed_l"].Bone);            // 바꿔 끼우는 눈 그림은 그대로
        Assert.Equal(2, c.SaveVersion);                                  // clip 을 쓰니 판 2
    }

    [Fact]
    public void 뜬_눈은_전과_같은_그림이에요()
    {
        var (before, _) = Eye();
        using var a = ChibiRenderer.RenderToBitmap(before, ChibiPose.Setup(before), 64, 64);
        var (c, folder) = Eye();
        EyeBones.Add(c, folder);
        using var b = Render(c, 1);
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
                Assert.Equal(a.GetPixel(x, y), b.GetPixel(x, y));
    }

    [Fact]
    public void 반쯤_감으면_윗선이_굵기를_지킨_채_내려오고_눈동자는_안_눌려요()
    {
        var (c, folder) = Eye();
        EyeBones.Add(c, folder);
        using var bmp = Render(c, 0.5f);
        // 띠: y 10~16 → 7 내려와 17~23
        Assert.Equal(0, bmp.GetPixel(25, 13).Alpha);          // 원래 띠 자리는 비어요(흰자도 내려감)
        Assert.Equal(0, bmp.GetPixel(25, 15).Alpha);
        Assert.Equal(Lash, bmp.GetPixel(25, 18));
        Assert.Equal(Lash, bmp.GetPixel(25, 21));
        // 흰자: 감은 선 30 을 향해 반으로 → y 22~32. 눈동자는 그 안에서만 보이고 모양은 그대로(가로 20~30).
        Assert.Equal(Iris, bmp.GetPixel(25, 26));
        Assert.Equal(White, bmp.GetPixel(15, 26));
        Assert.Equal(White, bmp.GetPixel(34, 26));
        Assert.Equal(White, bmp.GetPixel(15, 31));            // 눈동자(원래 y 16~32)가 없는 아래쪽
        Assert.Equal(0, bmp.GetPixel(25, 33).Alpha);          // 흰자 아래(원래 y 32~34)는 닫혔어요
    }

    [Fact]
    public void 다_감으면_흰자와_눈동자가_사라지고_윗선이_감은_선에_닿아요()
    {
        var (c, folder) = Eye();
        EyeBones.Add(c, folder);
        using var bmp = Render(c, 0f);
        Assert.Equal(Lash, bmp.GetPixel(25, 26));             // 띠: y 24~30
        Assert.Equal(Lash, bmp.GetPixel(25, 28));
        for (int y = 10; y < 23; y++) Assert.Equal(0, bmp.GetPixel(25, y).Alpha);
        for (int y = 31; y < 40; y++)
            for (int x = 8; x < 42; x++)
                Assert.Equal(0, bmp.GetPixel(x, y).Alpha);    // 감은 선 아래에는 아무것도 없어요
    }

    [Fact]
    public void 눈동자를_옮기면_흰자_밖은_잘려요()
    {
        var (c, folder) = Eye();
        EyeBones.Add(c, folder);
        using var bmp = Render(c, 1, gazeX: 12);              // 눈동자 x 32~42, 흰자는 38 까지
        Assert.Equal(Iris, bmp.GetPixel(36, 26));
        Assert.Equal(0, bmp.GetPixel(40, 26).Alpha);
        Assert.Equal(White, bmp.GetPixel(25, 26));            // 원래 자리는 흰자
    }

    [Fact]
    public void 눈_그림을_바꿔_끼우는_표정은_눈꺼풀_뼈를_안_따라가요()
    {
        var (c, folder) = Eye();
        EyeBones.Add(c, folder);
        var pose = ChibiPose.Setup(c);
        foreach (var (slot, att) in c.Swaps["face"]["calm"]) pose.SlotAttachments[c.SlotIndex(slot)] = att;
        pose.Bones[c.BoneIndex("eyelid_l")].Sy = 0.3f;
        using var bmp = ChibiRenderer.RenderToBitmap(c, pose, 64, 64);
        Assert.Equal(Closed, bmp.GetPixel(25, 28));
        Assert.Equal(Closed, bmp.GetPixel(25, 31));
        Assert.Equal(0, bmp.GetPixel(25, 20).Alpha);          // 흰자가 비면 눈동자도 안 그려요
    }

    [Fact]
    public void 두_번_돌려도_같고_저장하고_다시_읽어도_같아요()
    {
        var (c, folder) = Eye();
        EyeBones.Add(c, folder);
        string json = CharacterIO.ToJson(c);
        Assert.Equal(0, EyeBones.Add(c, folder).Made);
        Assert.Equal(json, CharacterIO.ToJson(c));
        Assert.Equal(json, CharacterIO.ToJson(CharacterIO.Parse(json)));
    }

    [Fact]
    public void 눈_칸이_모자라면_건너뛰고_까닭을_알려요()
    {
        var (c, folder) = Eye(withIris: false);
        string json = CharacterIO.ToJson(c);
        var r = EyeBones.Add(c, folder);
        Assert.Equal(0, r.Made);
        Assert.Single(r.Skipped);
        Assert.Equal(json, CharacterIO.ToJson(c));            // 아무것도 안 바꿔요

        var none = TestArt.TinyCharacter();                    // 눈 칸이 아예 없으면 조용히
        var r2 = EyeBones.Add(none, folder);
        Assert.Equal(0, r2.Made);
        Assert.Empty(r2.Skipped);
    }

    [Fact]
    public void 가중치는_띠가_똑같이_내려오게_나눠요()
    {
        // 감은 선 100, 내려올 거리 20. 점 높이 40 → 0.5, 높이 20 → 1, 높이 5 → 1, 감은 선 아래 → 1
        var w = EyeBones.Weights([0, 60, 0, 80, 0, 95, 0, 110], 100, 20, "lid", "head");
        Assert.Equal(0.5f, w[0].Single(x => x.Bone == "lid").Weight, 4);
        Assert.Equal(0.5f, w[0].Single(x => x.Bone == "head").Weight, 4);
        Assert.Equal([new BoneWeight("lid", 1)], w[1]);
        Assert.Equal([new BoneWeight("lid", 1)], w[2]);
        Assert.Equal([new BoneWeight("lid", 1)], w[3]);
    }
}
