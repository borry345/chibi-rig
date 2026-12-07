using ChibiRig.Authoring;
using SkiaSharp;

namespace ChibiRig.Tests;

/// <summary>final_v2 꼴의 작은 폴더를 만들어 불러오기를 시험해요.</summary>
public class ImportTests : IDisposable
{
    private const int W = 64, H = 64;
    private readonly string _src = TestArt.TempFolder();
    private readonly string _dst = Path.Combine(TestArt.TempFolder(), "mini");

    public void Dispose()
    {
        Directory.Delete(_src, true);
        Directory.Delete(Path.GetDirectoryName(_dst)!, true);
    }

    private void Png(string relative, int x, int y, int w, int h, SKColor color)
    {
        using var bmp = TestArt.Rect(W, H, x, y, w, h, color);
        TestArt.SavePng(bmp, Path.Combine(_src, relative));
    }

    private void Empty(string relative) => Png(relative, 0, 0, 0, 0, SKColors.Transparent);

    private FinalV2Importer.Result ImportMini(bool meshes = false)
    {
        // 앞 → 뒤: 손, 앞머리, 속눈썹, 입, 얼굴, 몸, 꼬리 1, 꼬리 2
        Png("layers/00_hand_l.png", 10, 40, 4, 4, SKColors.Yellow);
        Png("layers/01_front_hair.png", 20, 8, 20, 6, SKColors.Cyan);
        Png("layers/02_eyelash-l.png", 24, 18, 4, 2, SKColors.Black);
        Png("layers/03_mouth.png", 28, 24, 4, 2, SKColors.Red);
        Png("layers/04_face.png", 20, 12, 20, 16, SKColors.Beige);
        Png("layers/05_body.png", 22, 28, 16, 30, SKColors.Gray);
        Png("layers/06_tail_1.png", 44, 10, 6, 10, SKColors.Blue);
        Png("layers/07_tail_2.png", 44, 20, 6, 12, SKColors.Navy);

        Png("variants/tails_whole/tail_left.png", 44, 10, 6, 22, SKColors.Blue);
        Png("variants/hands/hand_default_l.png", 10, 40, 4, 4, SKColors.Yellow);
        Png("variants/hands/hand_fist_l.png", 10, 40, 3, 3, SKColors.Orange);
        Png("variants/expressions/calm/eyelash-l.png", 24, 19, 4, 1, SKColors.Black);
        Png("variants/expressions/calm/mouth.png", 28, 24, 4, 1, SKColors.Red);
        Png("variants/expressions/smile/mouth.png", 27, 24, 6, 2, SKColors.Red);
        Empty("variants/expressions/smile/eyelash-l.png");
        Png("variants/expressions/smile/blush.png", 22, 22, 3, 2, SKColors.Pink);
        Png("variants/expressions/angry/anger.png", 36, 8, 4, 4, SKColors.Red);
        Png("variants/expressions/angry/sweat.png", 38, 14, 2, 3, SKColors.Blue);

        File.WriteAllText(Path.Combine(_src, "rig.json"), """
        {
          "canvas": [64, 64],
          "layers_front_to_back": [
            {"name": "hand_l", "file": "layers/00_hand_l.png", "bone": "body"},
            {"name": "front_hair", "file": "layers/01_front_hair.png", "bone": "head"},
            {"name": "eyelash-l", "file": "layers/02_eyelash-l.png", "bone": "head"},
            {"name": "mouth", "file": "layers/03_mouth.png", "bone": "head"},
            {"name": "face", "file": "layers/04_face.png", "bone": "head"},
            {"name": "body", "file": "layers/05_body.png", "bone": "body"},
            {"name": "tail 1", "file": "layers/06_tail_1.png", "bone": "tail_left_root"},
            {"name": "tail-1", "file": "layers/07_tail_2.png", "bone": "tail_left_mid"}
          ],
          "bones": {
            "tail_left_mid": {"parent": "tail_left_root", "pivot": [47, 20]},
            "tail_left_root": {"parent": "head", "pivot": [47, 10]},
            "head": {"parent": "body", "pivot": [30, 28]},
            "body": {"parent": null, "pivot": [31, 40]}
          },
          "slots": {
            "tails": {"default": "split", "whole": {"left": "variants/tails_whole/tail_left.png"}},
            "hand_l": {"layer": "hand_l", "swap": {
              "default": "variants/hands/hand_default_l.png",
              "fist": "variants/hands/hand_fist_l.png"}},
            "face": {"layers": ["eyelash-l", "mouth"], "swap": {
              "sleeping": {"eyelash-l": "variants/expressions/calm/eyelash-l.png", "mouth": "layers/03_mouth.png"},
              "calm": {"eyelash-l": "variants/expressions/calm/eyelash-l.png", "mouth": "variants/expressions/calm/mouth.png"},
              "smile": {"eyelash-l": "variants/expressions/smile/eyelash-l.png", "mouth": "variants/expressions/smile/mouth.png",
                        "blush": "variants/expressions/smile/blush.png"},
              "angry": {"anger": "variants/expressions/angry/anger.png", "sweat": "variants/expressions/angry/sweat.png"}
            }, "extras_place": {"blush": "right in front of face"}}
          }
        }
        """);
        return FinalV2Importer.Import(_src, _dst, meshes);
    }

    [Fact]
    public void 칸_순서와_이름을_맞게_만들어요()
    {
        var r = ImportMini();
        var c = r.Character;
        // anger 는 맨 앞, sweat·blush 는 face 바로 앞(뒤에서 앞으로 blush → sweat)
        Assert.Equal(
            ["anger", "hand_l", "front_hair", "eyelash_l", "mouth", "sweat", "blush", "face", "body", "tail_1", "tail_1_2"],
            c.Slots.Select(s => s.Name));
        Assert.Contains(r.Warnings, w => w.Contains("tail_1_2"));
        Assert.Null(c.Slots[c.SlotIndex("blush")].Attachment);
        Assert.Equal("head", c.Attachments["face/smile/blush"].Bone);
    }

    [Fact]
    public void 뼈_이름을_바꾸고_root_를_더해요()
    {
        var c = ImportMini().Character;
        Assert.Equal(["root", "body", "head", "hair_tail_l_1", "hair_tail_l_2"], c.Bones.Select(b => b.Name));
        Assert.Equal("root", c.Bones[c.BoneIndex("body")].Parent);
        Assert.Equal("hair_tail_l_1", c.Bones[c.BoneIndex("hair_tail_l_2")].Parent);
        // root: x = body 기준점 x, y = 그림의 맨 아래 (body 가 28+30 = 58 까지)
        Assert.Equal((31f, 58f), (c.Bones[0].PivotX, c.Bones[0].PivotY));
        Assert.Equal("hair_tail_l_1", c.Attachments["tail_1"].Bone);
    }

    [Fact]
    public void 그림을_범위로_잘라_저장해요()
    {
        var c = ImportMini().Character;
        // 손: (10,40) 4×4 + 여백 2
        Assert.Equal(new RectF(8, 38, 8, 8), c.Attachments["hand_l"].Rect);
        using var bmp = SKBitmap.Decode(Path.Combine(_dst, "images", "hand_l.png"));
        Assert.Equal((8, 8), (bmp.Width, bmp.Height));
        Assert.Equal(SKColors.Yellow, bmp.GetPixel(2, 2));
        Assert.Equal(0, bmp.GetPixel(1, 1).Alpha);
    }

    [Fact]
    public void 바꿔_끼우기_묶음을_만들어요()
    {
        var c = ImportMini().Character;

        // 손: default 는 기본 그림, 따로 파일을 만들지 않아요.
        Assert.Equal("hand_l", c.Swaps["hand_l"]["default"]["hand_l"]);
        Assert.Equal("hand_l/fist", c.Swaps["hand_l"]["fist"]["hand_l"]);
        Assert.False(c.Attachments.ContainsKey("hand_l/default"));

        var face = c.Swaps["face"];
        Assert.Equal("eyelash_l", face["default"]["eyelash_l"]);
        Assert.Null(face["default"]["blush"]);
        // 빈 그림은 null
        Assert.Null(face["smile"]["eyelash_l"]);
        Assert.Equal("face/smile/blush", face["smile"]["blush"]);
        Assert.Null(face["smile"]["anger"]);
        // 그 표정에 없는 칸은 null(숨김)
        Assert.Null(face["angry"]["mouth"]);
        Assert.Equal("face/angry/anger", face["angry"]["anger"]);
        // 빌려 쓰는 파일은 주인 이름의 그림 하나를 같이 써요(먼저 나와도).
        Assert.Equal("face/calm/eyelash_l", face["sleeping"]["eyelash_l"]);
        Assert.Equal("mouth", face["sleeping"]["mouth"]);
        Assert.False(c.Attachments.ContainsKey("face/sleeping/eyelash_l"));

        Assert.Equal("calm", c.Roles["eyes_closed"].Value);
        Assert.Equal(["eyelash_l"], c.Roles["eyes_closed"].Slots);
    }

    [Fact]
    public void 체인_뼈의_끝점을_정해요()
    {
        var c = ImportMini().Character;
        // 1번의 끝점 = 2번의 기준점
        Assert.Equal((47f, 20f), c.Bones[c.BoneIndex("hair_tail_l_1")].Tip);
        // 마지막 뼈(기준점 (47,20))의 끝점 = 그 조각(44..49, 20..31)에서 가장 먼 픽셀의 가운데
        var tip = c.Bones[c.BoneIndex("hair_tail_l_2")].Tip!.Value;
        Assert.Equal(31.5f, tip.Y);
        Assert.Contains(tip.X, new[] { 44.5f, 49.5f });
    }

    [Fact]
    public void 안_자른_그림이_있으면_조각_대신_메시_하나로_넣어요()
    {
        var c = ImportMini(meshes: true).Character;
        Assert.DoesNotContain(c.Slots, s => s.Name is "tail_1" or "tail_1_2");
        Assert.False(c.Attachments.ContainsKey("tail_1"));
        Assert.False(File.Exists(Path.Combine(_dst, "images", "tail_1.png")));
        // 자리는 대신한 조각 가운데 가장 앞 조각의 자리 (body 다음)
        var names = c.Slots.Select(s => s.Name).ToList();
        Assert.Equal(names.IndexOf("body") + 1, names.IndexOf("hair_tail_l"));

        var a = c.Attachments["hair_tail_l"];
        Assert.Equal(Attachment.Mesh, a.Type);
        var gen = MeshAuthoring.ReadGen(a);
        Assert.Equal("head", gen.Parent);
        Assert.Equal(["hair_tail_l_1", "hair_tail_l_2"], gen.Chains.Single());
    }

    [Fact]
    public void 앞머리는_체인_뼈를_만들어_메시로_넣어요()
    {
        var c = ImportMini(meshes: true).Character;
        var a = c.Attachments["front_hair"];
        Assert.Equal(Attachment.Mesh, a.Type);
        // 앞머리 그림 (20..39, 8..13): 가운데 x = 30, 위에서 1/3·2/3
        var b1 = c.Bones[c.BoneIndex("hair_front_c_1")];
        var b2 = c.Bones[c.BoneIndex("hair_front_c_2")];
        Assert.Equal("head", b1.Parent);
        Assert.Equal("hair_front_c_1", b2.Parent);
        Assert.Equal((30f, 10f), (b1.PivotX, b1.PivotY));
        Assert.Equal((30f, 12f), (b2.PivotX, b2.PivotY));
        Assert.Equal((30f, 14f), b2.Tip);
    }

    [Fact]
    public void 메시로_불러와도_기본_자세는_원래_그림과_같아요()
    {
        ImportMini(meshes: true);
        var c = CharacterIO.Load(_dst);
        using var bmp = ChibiRenderer.RenderToBitmap(c, ChibiPose.Setup(c), W, H);
        Assert.Equal(SKColors.Cyan, bmp.GetPixel(25, 12));
        Assert.Equal(SKColors.Cyan, bmp.GetPixel(39, 8));
        Assert.Equal(0, bmp.GetPixel(40, 8).Alpha);
        Assert.Equal(SKColors.Blue, bmp.GetPixel(46, 25));    // 안 자른 꼬리
        Assert.Equal(SKColors.Blue, bmp.GetPixel(49, 31));
        Assert.Equal(0, bmp.GetPixel(46, 32).Alpha);
    }

    [Fact]
    public void 저장한_폴더를_다시_읽어_그리면_원래_그림과_같아요()
    {
        ImportMini();
        var c = CharacterIO.Load(_dst);
        using var bmp = ChibiRenderer.RenderToBitmap(c, ChibiPose.Setup(c), W, H);
        Assert.Equal(SKColors.Yellow, bmp.GetPixel(11, 41));  // 손
        Assert.Equal(SKColors.Cyan, bmp.GetPixel(25, 12));    // 앞머리가 얼굴(12~) 위를 가려요
        Assert.Equal(SKColors.Beige, bmp.GetPixel(21, 20));   // 얼굴
        Assert.Equal(SKColors.Black, bmp.GetPixel(25, 18));   // 속눈썹
        Assert.Equal(SKColors.Navy, bmp.GetPixel(46, 25));    // 꼬리 2
        Assert.Equal(0, bmp.GetPixel(2, 2).Alpha);
    }
}
