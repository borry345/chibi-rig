namespace ChibiRig.Tests;

public class FormatTests
{
    private const string Sample = """
    {
      "format": "chibi-rig", "version": 1, "name": "t", "canvas": [64, 64],
      "bones": [
        {"name": "root", "parent": null, "pivot": [32, 60]},
        {"name": "hair_x_c_1", "parent": "root", "pivot": [32, 10], "tip": [32, 30]}
      ],
      "slots": [
        {"name": "a", "attachment": "a"},
        {"name": "m", "attachment": "m"},
        {"name": "extra", "attachment": null}
      ],
      "attachments": {
        "a": {"type": "region", "image": "images/a.png", "rect": [1, 2, 3, 4], "bone": "root"},
        "m": {"type": "mesh", "image": "images/m.png", "rect": [0, 0, 8, 8],
              "vertices": [[0, 0], [8, 0], [0, 8]], "triangles": [[0, 1, 2]],
              "weights": [[["root", 1]], [["root", 0.25], ["hair_x_c_1", 0.75]], [["hair_x_c_1", 1]]],
              "gen": {"spacing": 8}},
        "x": {"type": "region", "image": "images/x.png", "rect": [0, 0, 1, 1], "bone": "root"}
      },
      "swaps": {"g": {"default": {"a": "a", "extra": null}, "other": {"a": "x", "extra": "x"}}},
      "roles": {"eyes_closed": {"swap": "g", "value": "other", "slots": ["a"]}},
      "common": {"blink": false, "hair_sway": {"scale": 0.5}}
    }
    """;

    [Fact]
    public void 읽은_내용이_맞아요()
    {
        var c = CharacterIO.Parse(Sample);
        Assert.Equal((64, 64), (c.CanvasWidth, c.CanvasHeight));
        Assert.Equal(["root", "hair_x_c_1"], c.Bones.Select(b => b.Name));
        Assert.Equal((32f, 30f), c.Bones[1].Tip);
        Assert.Null(c.Slots[2].Attachment);
        Assert.Equal(new RectF(1, 2, 3, 4), c.Attachments["a"].Rect);
        var m = c.Attachments["m"];
        Assert.Equal(6, m.Vertices.Length);
        Assert.Equal(new ushort[] { 0, 1, 2 }, m.Triangles);
        Assert.Equal(new BoneWeight("hair_x_c_1", 0.75f), m.Weights[1][1]);
        Assert.Null(c.Swaps["g"]["default"]["extra"]);
        Assert.Equal("x", c.Swaps["g"]["other"]["a"]);
        Assert.Equal("other", c.Roles["eyes_closed"].Value);
        Assert.False(c.Common["blink"].Enabled);
        Assert.Equal(0.5f, c.Common["hair_sway"].Scale);
    }

    [Fact]
    public void 저장하고_다시_읽으면_같아요()
    {
        var first = CharacterIO.ToJson(CharacterIO.Parse(Sample));
        var second = CharacterIO.ToJson(CharacterIO.Parse(first));
        Assert.Equal(first, second);
        Assert.Contains("\"gen\"", first); // 다시 만들 때 쓰는 설정이 남아 있어요
    }

    [Fact]
    public void 뒤집어_그리는_그림을_쓰면_판_3으로_저장하고_다시_읽어요()
    {
        var c = CharacterIO.Parse(Sample);
        Assert.False(c.Attachments["a"].Flip);
        c.Attachments["a"].Flip = true;
        string json = CharacterIO.ToJson(c);
        Assert.Contains("\"version\": 3", json);
        Assert.Contains("\"flip\": true", json);
        var back = CharacterIO.Parse(json);
        Assert.True(back.Attachments["a"].Flip);
        Assert.False(back.Attachments["x"].Flip);
    }

    [Fact]
    public void 모르는_그림_종류는_건너뛰고_경고해요()
    {
        string json = Sample.Replace(
            "\"x\": {\"type\": \"region\"", "\"x\": {\"type\": \"sprite-sheet\", \"frames\": 4");
        var c = CharacterIO.Parse(json);
        Assert.Single(c.Warnings);
        Assert.Contains("sprite-sheet", c.Warnings[0]);
        Assert.Equal("sprite-sheet", c.Attachments["x"].Type);
    }

    [Fact]
    public void 더_새_판은_열지_않아요()
    {
        string json = Sample.Replace("\"version\": 1", $"\"version\": {ChibiCharacter.FormatVersion + 1}");
        Assert.Throws<InvalidDataException>(() => CharacterIO.Parse(json));
    }

    [Fact]
    public void 부모가_뒤에_오면_거절해요()
    {
        string json = Sample.Replace("\"parent\": null, \"pivot\": [32, 60]", "\"parent\": \"hair_x_c_1\", \"pivot\": [32, 60]");
        Assert.Throws<InvalidDataException>(() => CharacterIO.Parse(json));
    }

    [Fact]
    public void 클리핑을_쓰면_판_2로_저장하고_다시_읽어요()
    {
        Assert.Contains("\"version\": 1", CharacterIO.ToJson(CharacterIO.Parse(Sample)));   // 안 쓰면 그대로 1
        var c = CharacterIO.Parse(Sample);
        c.Slots[c.SlotIndex("a")].Clip = "m";
        string json = CharacterIO.ToJson(c);
        Assert.Contains("\"version\": 2", json);
        var again = CharacterIO.Parse(json);
        Assert.Equal("m", again.Slots[again.SlotIndex("a")].Clip);
        Assert.Null(again.Slots[again.SlotIndex("m")].Clip);
        Assert.Empty(again.Warnings);
    }

    [Theory]
    [InlineData("nothing")]   // 없는 칸
    [InlineData("a")]         // 자기 자신
    public void 잘못된_클리핑은_버리고_경고해요(string mask)
    {
        string json = Sample.Replace("{\"name\": \"a\", \"attachment\": \"a\"}", $"{{\"name\": \"a\", \"attachment\": \"a\", \"clip\": \"{mask}\"}}");
        var c = CharacterIO.Parse(json);
        Assert.Null(c.Slots[c.SlotIndex("a")].Clip);
        Assert.Single(c.Warnings);
    }

    [Fact]
    public void 겹_클리핑은_버리고_경고해요()
    {
        string json = Sample
            .Replace("{\"name\": \"a\", \"attachment\": \"a\"}", "{\"name\": \"a\", \"attachment\": \"a\", \"clip\": \"m\"}")
            .Replace("{\"name\": \"m\", \"attachment\": \"m\"}", "{\"name\": \"m\", \"attachment\": \"m\", \"clip\": \"extra\"}");
        var c = CharacterIO.Parse(json);
        Assert.Null(c.Slots[c.SlotIndex("a")].Clip);          // 마스크가 또 잘리는 칸이면 안 돼요
        Assert.Equal("extra", c.Slots[c.SlotIndex("m")].Clip);
    }
}
