using ChibiRig.Authoring;
using SkiaSharp;

namespace ChibiRig.Tests;

/// <summary>공용 표정·손을 캐릭터에 넣기. (DESIGN.md 20장)</summary>
public class CommonPartsTests
{
    private static readonly SKColor BrowColor = new(200, 40, 60);

    /// <summary>얼굴 칸과 왼손만 있는 캐릭터(눈동자 칸 이름은 irides_2_*). 그림 파일도 폴더에 써요.</summary>
    private static EditorDocument Doc(out string dir, bool face = true)
    {
        dir = TestArt.TempFolder();
        var c = new ChibiCharacter { Name = "t", CanvasWidth = 400, CanvasHeight = 400 };
        c.Bones.Add(new Bone { Name = "root", Parent = null, PivotX = 200, PivotY = 380 });
        c.Bones.Add(new Bone { Name = "head", Parent = "root", PivotX = 200, PivotY = 200 });
        c.Bones.Add(new Bone { Name = "forearm_l", Parent = "root", PivotX = 100, PivotY = 250 });
        c.Bones.Add(new Bone { Name = "hand_l", Parent = "forearm_l", PivotX = 90, PivotY = 300 });
        void Add(string name, string bone, int x, int y, int w, int h, SKColor color)
        {
            c.Slots.Add(new Slot { Name = name, Attachment = name });
            c.Attachments[name] = TestArt.Region(name, bone, x, y, w, h, color);
        }
        Add("hand_l", "hand_l", 70, 295, 30, 30, SKColors.Beige);
        if (face)
        {
            Add("eyelash_l", "head", 140, 150, 40, 20, SKColors.Black);
            Add("eyelash_r", "head", 220, 150, 40, 20, SKColors.Black);
            Add("irides_2_l", "head", 150, 155, 20, 30, SKColors.Red);
            Add("irides_2_r", "head", 230, 155, 20, 30, SKColors.Red);
            Add("eyewhite_l", "head", 140, 150, 40, 40, SKColors.White);   // 가운데 (160, 170)
            Add("eyewhite_r", "head", 220, 150, 40, 40, SKColors.White);   // 가운데 (240, 170)
            Add("eyebrow_l", "head", 140, 120, 40, 10, BrowColor);
            Add("eyebrow_r", "head", 220, 120, 40, 10, BrowColor);
            Add("mouth", "head", 190, 210, 20, 10, SKColors.Pink);         // 가운데 (200, 215)
        }
        Add("face", "head", 100, 80, 200, 200, SKColors.Bisque);
        c.Validate();
        foreach (var a in c.Attachments.Values)
        {
            using var bmp = TestArt.Rect((int)a.Rect.W, (int)a.Rect.H, 0, 0, (int)a.Rect.W, (int)a.Rect.H,
                a.Name.StartsWith("eyebrow") ? BrowColor : SKColors.Gray);
            TestArt.SavePng(bmp, Path.Combine(dir, a.Image));
        }
        return new EditorDocument(dir, c);
    }

    [Fact]
    public void 공용_표정과_손이_들어_있어요()
    {
        Assert.Equal(13, CommonParts.Values["face"].Count);
        Assert.Equal(12, CommonParts.Values["hand_l"].Count);
        Assert.Equal(12, CommonParts.Values["hand_r"].Count);
        Assert.Contains("smile", CommonParts.Values["face"]);
        Assert.Contains("fist_palm", CommonParts.Values["hand_l"]);
        Assert.Contains("fist_back", CommonParts.Values["hand_l"]);
        Assert.DoesNotContain("default", CommonParts.Values["face"]);
        Assert.True(CommonParts.ImageCount > 40);
    }

    [Fact]
    public void 넣으면_묶음과_칸과_깜빡임_역할이_생기고_평소_그림은_캐릭터_것이에요()
    {
        var doc = Doc(out string dir);
        var r = doc.AddCommonParts();
        var c = doc.Character;

        Assert.Equal(13 + 12, r.Values);
        Assert.Single(r.Skipped);                                   // 오른손은 칸이 없어서 건너뜀
        Assert.Contains("hand_r", r.Skipped[0]);
        Assert.False(c.Swaps.ContainsKey("hand_r"));

        var face = c.Swaps["face"];
        Assert.Equal("mouth", face["default"]["mouth"]);
        Assert.Equal("irides_2_l", face["default"]["irides_2_l"]);
        Assert.Null(face["smile"]["irides_2_l"]);                   // 웃을 때 눈동자는 안 그림
        Assert.Null(face["smile"]["irides_2_r"]);
        Assert.Equal("irides_2_l", face["ah"]["irides_2_l"]);       // 입만 바뀌는 표정은 눈이 그대로
        Assert.Equal("eyelash_l", face["ah"]["eyelash_l"]);
        Assert.Equal("face/ah/mouth", face["ah"]["mouth"]);
        Assert.Equal("hand_l/fist_palm", c.Swaps["hand_l"]["fist_palm"]["hand_l"]);
        Assert.Equal("hand_l", c.Swaps["hand_l"]["default"]["hand_l"]);

        // 덧붙는 표시의 칸: anger 는 맨 앞, 나머지는 face 바로 앞에 sweat · tears · blush
        Assert.Equal("anger", c.Slots[0].Name);
        int fi = c.SlotIndex("face");
        Assert.Equal(["sweat", "tears", "blush"], c.Slots.Skip(fi - 3).Take(3).Select(s => s.Name));
        Assert.Null(face["default"]["blush"]);

        Assert.Equal("calm", c.Roles["eyes_closed"].Value);
        Assert.Contains("irides_2_l", c.Roles["eyes_closed"].Slots);
        Assert.True(c.Swaps.ContainsKey("face.eyes"));
        Assert.True(c.Swaps.ContainsKey("face.mouth"));
        Assert.DoesNotContain(c.Swaps.Keys, k => k.StartsWith("face.irides"));

        foreach (var a in c.Attachments.Values) Assert.True(File.Exists(Path.Combine(dir, a.Image)), a.Image);
        Assert.Equal("head", c.Attachments["face/smile/mouth"].Bone);
        Assert.Equal("head", c.Attachments["face/smile/blush"].Bone);
        Assert.Equal("hand_l", c.Attachments["hand_l/fist_palm"].Bone);
    }

    [Fact]
    public void 자리는_캐릭터의_평소_그림에_맞춰요()
    {
        var doc = Doc(out _);
        doc.AddCommonParts();
        var c = doc.Character;
        // 두 캐릭터에서 (그림 가운데 − 기준 자리)가 같아야 해요. 미쿠 값: 웃는 입 (538,415,33,29) 기준 (551.5,438),
        // 주먹 (372,608,71,53) 기준 (423.8,620.8). 옮기는 양은 픽셀로 반올림해요.
        var mouth = c.Attachments["face/smile/mouth"].Rect;
        Assert.Equal(538 + MathF.Round(200 - 551.5f), mouth.X);
        Assert.Equal(415 + MathF.Round(215 - 438f), mouth.Y);
        Assert.Equal(33, mouth.W);
        var fist = c.Attachments["hand_l/fist_palm"].Rect;
        Assert.Equal(372 + MathF.Round(90 - 423.8f), fist.X);
        Assert.Equal(608 + MathF.Round(300 - 620.8f), fist.Y);
        // 눈은 그쪽 흰자 가운데 기준: 미쿠 (498.5, 387.5) → 여기 (160, 170)
        var lash = c.Attachments["face/calm/eyelash_l"].Rect;
        Assert.Equal(462 + MathF.Round(160 - 498.5f), lash.X);
        Assert.Equal(376 + MathF.Round(170 - 387.5f), lash.Y);
    }

    [Fact]
    public void 눈썹은_캐릭터의_눈썹_색으로_칠해요()
    {
        var doc = Doc(out string dir);
        doc.AddCommonParts();
        using var bmp = ImageTools.DecodeUnpremul(Path.Combine(dir, doc.Character.Attachments["face/smile/eyebrow_l"].Image));
        var px = bmp.GetPixelSpan();
        List<byte> r = [], g = [], b = [];
        for (int i = 0; i < bmp.Width * bmp.Height; i++)
        {
            if (px[i * 4 + 3] <= 200) continue;
            r.Add(px[i * 4]);
            g.Add(px[i * 4 + 1]);
            b.Add(px[i * 4 + 2]);
        }
        r.Sort();
        g.Sort();
        b.Sort();
        Assert.NotEmpty(r);
        Assert.InRange(r[r.Count / 2], BrowColor.Red - 2, BrowColor.Red + 2);
        Assert.InRange(g[g.Count / 2], BrowColor.Green - 2, BrowColor.Green + 2);
        Assert.InRange(b[b.Count / 2], BrowColor.Blue - 2, BrowColor.Blue + 2);
    }

    [Fact]
    public void 이미_있는_값은_그대로_두고_두_번째에는_아무것도_안_해요()
    {
        var doc = Doc(out _);
        var c = doc.Character;
        c.Attachments["mine"] = TestArt.Region("mine", "hand_l", 0, 0, 4, 4, SKColors.Green);
        c.Swaps["hand_l"] = new()
        {
            ["default"] = new() { ["hand_l"] = "hand_l" },
            ["fist_palm"] = new() { ["hand_l"] = "mine" },
        };

        var r = doc.AddCommonParts();
        Assert.Equal(13 + 11, r.Values);
        Assert.Equal("mine", c.Swaps["hand_l"]["fist_palm"]["hand_l"]);
        Assert.False(c.Attachments.ContainsKey("hand_l/fist_palm"));
        Assert.Equal("hand_l/open", c.Swaps["hand_l"]["open"]["hand_l"]);

        int undo = 0;
        while (doc.CanUndo) { doc.Undo(); undo++; }
        Assert.Equal(1, undo);                                       // 한 번에 되돌려요
        doc.Redo();
        Assert.Equal(0, doc.AddCommonParts().Values);
    }

    [Fact]
    public void 되돌린_뒤_다시_넣어도_같은_파일을_써요()
    {
        var doc = Doc(out string dir);
        doc.AddCommonParts();
        doc.Undo();
        Assert.False(doc.Character.Swaps.ContainsKey("face"));
        doc.AddCommonParts();
        Assert.Equal("images/face/smile/mouth.png", doc.Character.Attachments["face/smile/mouth"].Image);
        Assert.Empty(Directory.GetFiles(dir, "*~*", SearchOption.AllDirectories));
    }

    [Fact]
    public void 얼굴_칸이_없으면_표정을_건너뛰고_까닭을_알려요()
    {
        var doc = Doc(out _, face: false);
        var r = doc.AddCommonParts();
        Assert.Equal(12, r.Values);
        Assert.False(doc.Character.Swaps.ContainsKey("face"));
        Assert.Contains(r.Skipped, s => s.Contains("표정") && s.Contains("mouth"));
    }
}
