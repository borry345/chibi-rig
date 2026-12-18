using ChibiRig.Authoring;
using SkiaSharp;

namespace ChibiRig.Tests;

public class EditorDocumentTests
{
    /// <summary>head 아래로 체인 2개가 달린 초록 띠(메시) + 손(조각, 바꿔 끼우기)이 있는 캐릭터.</summary>
    private static EditorDocument Doc(string folder = "unused")
    {
        var c = new ChibiCharacter { Name = "t", CanvasWidth = 400, CanvasHeight = 400 };
        c.Bones.Add(new Bone { Name = "root", Parent = null, PivotX = 50, PivotY = 380 });
        c.Bones.Add(new Bone { Name = "head", Parent = "root", PivotX = 50, PivotY = 50 });
        c.Bones.Add(new Bone { Name = "hair_t_c_1", Parent = "head", PivotX = 50, PivotY = 100, Tip = (50, 200) });
        c.Bones.Add(new Bone { Name = "hair_t_c_2", Parent = "hair_t_c_1", PivotX = 50, PivotY = 200, Tip = (50, 300) });
        c.Attachments["strip"] = TestArt.Region("strip", "head", 40, 60, 20, 240, SKColors.Lime);
        c.Attachments["hand"] = TestArt.Region("hand", "root", 100, 100, 8, 8, SKColors.Yellow);
        c.Attachments["hand/fist"] = TestArt.Region("hand/fist", "root", 100, 100, 6, 6, SKColors.Orange);
        c.Slots.Add(new Slot { Name = "hand", Attachment = "hand" });
        c.Slots.Add(new Slot { Name = "strip", Attachment = "strip" });
        c.Swaps["hand"] = new() { ["default"] = new() { ["hand"] = "hand" }, ["fist"] = new() { ["hand"] = "hand/fist" } };
        MeshAuthoring.MakeMesh(c, "strip", "head", [["hair_t_c_1", "hair_t_c_2"]], 20);
        c.Validate();
        return new EditorDocument(folder, c);
    }

    private static float W(BoneWeight[] ws, string bone) => ws.Where(w => w.Bone == bone).Sum(w => w.Weight);

    private static int VertexAt(Attachment a, float x, float y) =>
        Enumerable.Range(0, a.Vertices.Length / 2).First(k => a.Vertices[k * 2] == x && a.Vertices[k * 2 + 1] == y);

    [Fact]
    public void 뼈를_옮기면_앞_뼈의_끝점과_가중치가_따라오고_되돌릴_수_있어요()
    {
        var doc = Doc();
        int changes = 0;
        doc.Changed += () => changes++;
        var a = doc.Character.Attachments["strip"];
        int v = VertexAt(a, 40, 160);
        Assert.Equal(1f, W(a.Weights[v], "hair_t_c_1"), 4);

        doc.MoveBone("hair_t_c_2", 50, 160);
        var c = doc.Character;
        Assert.Equal((50f, 160f), c.Bones[c.BoneIndex("hair_t_c_1")].Tip);      // 붙어 있던 끝점
        Assert.Equal(0.5f, W(c.Attachments["strip"].Weights[v], "hair_t_c_2"), 4);
        Assert.True(doc.Dirty);
        Assert.Equal(1, changes);

        doc.Undo();
        c = doc.Character;
        Assert.Equal(200f, c.Bones[c.BoneIndex("hair_t_c_2")].PivotY);
        Assert.Equal(1f, W(c.Attachments["strip"].Weights[v], "hair_t_c_1"), 4);
        Assert.NotNull(c.Attachments["strip"].Texture);                         // 그림은 그대로 붙어 있어요
        doc.Redo();
        Assert.Equal(160f, doc.Character.Bones[doc.Character.BoneIndex("hair_t_c_2")].PivotY);
        Assert.False(doc.CanRedo);
    }

    [Fact]
    public void 끌기는_여러_번_고쳐도_되돌리기_한_번이에요()
    {
        var doc = Doc();
        doc.BeginChange();
        for (int i = 1; i <= 5; i++) doc.MoveBone("head", 50 + i, 50);
        doc.EndChange();
        Assert.Equal(55f, doc.Character.Bones[doc.Character.BoneIndex("head")].PivotX);
        doc.Undo();
        Assert.Equal(50f, doc.Character.Bones[doc.Character.BoneIndex("head")].PivotX);
        Assert.False(doc.CanUndo);

        doc.BeginChange();      // 아무것도 안 바꾸면 되돌리기에 안 쌓여요
        doc.EndChange();
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void 뼈_이름을_바꾸면_쓰는_곳이_모두_따라와요()
    {
        var doc = Doc();
        doc.NewAnimation("a");
        doc.SetBoneKey("a", "hair_t_c_2", BoneProp.Rotate, 0.5f, 10);
        doc.SetBlend("strip", "hair_t_c_2", 40);
        doc.RenameBone("hair_t_c_2", "hair_tail_c_2");

        var c = doc.Character;
        Assert.Equal(-1, c.BoneIndex("hair_t_c_2"));
        var gen = MeshAuthoring.ReadGen(c.Attachments["strip"]);
        Assert.Equal(["hair_t_c_1", "hair_tail_c_2"], gen.Chains.Single());
        Assert.Equal(40f, gen.Blend["hair_tail_c_2"]);
        Assert.DoesNotContain(c.Attachments["strip"].Weights.SelectMany(w => w), w => w.Bone == "hair_t_c_2");
        Assert.NotNull(c.Animations["a"].FindBoneTrack("hair_tail_c_2", BoneProp.Rotate));
        Assert.Throws<InvalidOperationException>(() => doc.RenameBone("head", "root"));
    }

    [Fact]
    public void 체인을_이어_붙이고_끝_뼈를_지울_수_있어요()
    {
        var doc = Doc();
        string added = doc.ExtendChain("hair_t_c_2");
        Assert.Equal("hair_t_c_3", added);
        var c = doc.Character;
        Assert.Equal((50f, 250f), (c.Bones[c.BoneIndex(added)].PivotX, c.Bones[c.BoneIndex(added)].PivotY));
        Assert.Equal((50f, 300f), c.Bones[c.BoneIndex(added)].Tip);
        Assert.Equal((50f, 250f), c.Bones[c.BoneIndex("hair_t_c_2")].Tip);
        Assert.Equal(3, MeshAuthoring.ReadGen(c.Attachments["strip"]).Chains.Single().Count);
        int v = VertexAt(c.Attachments["strip"], 40, 300);
        Assert.Equal(1f, W(c.Attachments["strip"].Weights[v], added), 4);

        doc.RemoveBone(added);
        c = doc.Character;
        Assert.Equal((50f, 300f), c.Bones[c.BoneIndex("hair_t_c_2")].Tip);      // 끝점을 물려받아요
        Assert.Equal(1f, W(c.Attachments["strip"].Weights[v], "hair_t_c_2"), 4);
    }

    [Fact]
    public void 지우면_안_되는_뼈는_거절하고_내용은_그대로예요()
    {
        var doc = Doc();
        string before = CharacterIO.ToJson(doc.Character);
        Assert.Throws<InvalidOperationException>(() => doc.RemoveBone("root"));
        Assert.Throws<InvalidOperationException>(() => doc.RemoveBone("hair_t_c_1"));   // 자식이 있음
        Assert.Throws<InvalidOperationException>(() => doc.RemoveBone("head"));         // 자식이 있음
        Assert.Throws<InvalidOperationException>(() => doc.SetParent("head", "hair_t_c_2")); // 자식을 부모로
        Assert.Equal(before, CharacterIO.ToJson(doc.Character));
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void 부모를_바꾸면_부모가_먼저_오게_다시_줄_세워요()
    {
        var doc = Doc();
        doc.AddBone("extra", "root", 10, 10);
        doc.SetParent("head", "extra");
        var names = doc.Character.Bones.Select(b => b.Name).ToList();
        Assert.True(names.IndexOf("extra") < names.IndexOf("head"));
        doc.Character.Validate();
    }

    [Fact]
    public void 조각과_메시를_오가고_간격과_폭을_바꿀_수_있어요()
    {
        var doc = Doc();
        int before = doc.Character.Attachments["strip"].Vertices.Length;
        doc.SetSpacing("strip", 10);
        Assert.True(doc.Character.Attachments["strip"].Vertices.Length > before);

        doc.SetBlend("strip", "hair_t_c_1", 0);
        var a = doc.Character.Attachments["strip"];
        Assert.Equal(1f, W(a.Weights[VertexAt(a, 40, 90)], "head"), 4);         // 폭 0 → 관절(100) 앞은 머리 100%
        doc.SetBlend("strip", "hair_t_c_1", null);                              // 처음 값으로
        a = doc.Character.Attachments["strip"];
        Assert.True(W(a.Weights[VertexAt(a, 40, 90)], "hair_t_c_1") > 0);

        doc.SetRegion("strip", "head");
        Assert.Equal(Attachment.Region, doc.Character.Attachments["strip"].Type);
        doc.SetMesh("strip", "head", [["hair_t_c_1"]]);
        Assert.Equal(Attachment.Mesh, doc.Character.Attachments["strip"].Type);
    }

    [Fact]
    public void 키를_넣고_바꾸고_옮기고_지워요()
    {
        var doc = Doc();
        doc.NewAnimation("a", 2);
        doc.SetBoneKey("a", "head", BoneProp.Rotate, 1.0f, 30);
        doc.SetBoneKey("a", "head", BoneProp.Rotate, 0f, 0, 0, Curve.Linear);
        doc.SetBoneKey("a", "head", BoneProp.Rotate, 1.0f, 45);                 // 같은 시각 → 값만 바뀜
        var track = doc.Character.Animations["a"].FindBoneTrack("head", BoneProp.Rotate)!;
        Assert.Equal([0f, 1f], track.Keys.Select(k => k.T));
        Assert.Equal(45f, track.Keys[1].X);
        Assert.Equal(CurveKind.Smooth, track.Keys[1].Curve.Kind);               // 새 키는 부드럽게
        Assert.Equal(22.5f, track.Sample(0.5f).X, 4);

        doc.MoveKey("a", track, 1.0f, 5f);                                      // 길이를 넘으면 끝으로
        Assert.Equal([0f, 2f], track.Keys.Select(k => k.T));

        doc.SetSwapKey("a", "hand", 0.5f, "fist");
        Assert.Equal("fist", doc.Character.Animations["a"].FindSwapTrack("hand")!.Sample(1));
        Assert.Throws<InvalidOperationException>(() => doc.SetSwapKey("a", "hand", 0.5f, "no_such"));

        doc.RemoveBoneKey("a", "head", BoneProp.Rotate, 0f);
        doc.RemoveBoneKey("a", "head", BoneProp.Rotate, 2f);
        Assert.Null(doc.Character.Animations["a"].FindBoneTrack("head", BoneProp.Rotate));  // 키가 없으면 트랙도 없어져요
        doc.RemoveSwapKey("a", "hand", 0.5f);
        Assert.Empty(doc.Character.Animations["a"].Tracks);

        doc.Undo();
        Assert.NotNull(doc.Character.Animations["a"].FindSwapTrack("hand"));    // 동작도 되돌려져요
    }

    [Fact]
    public void 저장하면_폴더에_쓰고_지운_동작_파일은_없애요()
    {
        string dir = TestArt.TempFolder();
        try
        {
            var doc = Doc(dir);
            doc.NewAnimation("keep");
            doc.NewAnimation("drop");
            doc.SetBoneKey("keep", "head", BoneProp.Rotate, 0, 5);
            doc.Save();
            Assert.False(doc.Dirty);
            Assert.True(File.Exists(Path.Combine(dir, "animations", "drop.json")));

            doc.DeleteAnimation("drop");
            doc.Save();
            Assert.False(File.Exists(Path.Combine(dir, "animations", "drop.json")));

            // 그림 파일이 없어도 읽히게 json 만 확인해요.
            var again = CharacterIO.Parse(File.ReadAllText(Path.Combine(dir, "character.json")));
            Assert.Equal(CharacterIO.ToJson(doc.Character), CharacterIO.ToJson(again));
            var keep = ChibiAnimation.Load(Path.Combine(dir, "animations", "keep.json"));
            Assert.Equal(5f, keep.FindBoneTrack("head", BoneProp.Rotate)!.Keys[0].X);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void 동작을_복제하면_같은_내용의_새_동작이_생겨요()
    {
        var c = TestArt.TinyCharacter();
        c.Animations["a"] = new ChibiAnimation { Name = "a", Duration = 1.5f, Loop = false };
        var doc = new EditorDocument("unused", c);
        doc.SetBoneKey("a", "arm", BoneProp.Rotate, 0.5f, 30);
        doc.SetOrderKey("a", "body", 0, OrderTrack.Front);
        doc.DuplicateAnimation("a", "b");
        var b = doc.Character.Animations["b"];
        Assert.Equal("b", b.Name);
        Assert.Equal(doc.Character.Animations["a"].ToJson().Replace("\"a\"", "\"b\""), b.ToJson());
        doc.SetBoneKey("b", "arm", BoneProp.Rotate, 0.5f, 60);   // 베낀 것을 고쳐도 원래 것은 그대로
        Assert.Equal(30, doc.Character.Animations["a"].FindBoneTrack("arm", BoneProp.Rotate)!.Keys[0].X);
        Assert.Throws<InvalidOperationException>(() => doc.DuplicateAnimation("a", "B"));
        Assert.Throws<InvalidOperationException>(() => doc.DuplicateAnimation("no_such", "c"));
    }

    [Fact]
    public void 칸의_그리는_순서를_옮기고_되돌릴_수_있어요()
    {
        var doc = new EditorDocument("unused", TestArt.TinyCharacter());
        doc.MoveSlot("body", 0);
        Assert.Equal(["body", "arm"], doc.Character.Slots.Select(s => s.Name));
        doc.MoveSlot("body", 99);   // 끝을 넘으면 맨 뒤
        Assert.Equal(["arm", "body"], doc.Character.Slots.Select(s => s.Name));
        doc.Undo();
        Assert.Equal(["body", "arm"], doc.Character.Slots.Select(s => s.Name));
        Assert.Throws<InvalidOperationException>(() => doc.MoveSlot("no_such", 0));
    }

    [Fact]
    public void 옆_패널_배치는_탭을_옮기고_저장했다_읽어도_같아요()
    {
        string[] ids = ["tree", "props", "swap", "common"];
        var l = DockLayout.Default(ids);
        Assert.Equal(["tree"], l.Top);
        Assert.Equal(["props", "swap", "common"], l.Bottom);
        Assert.Equal("props", l.ActiveBottom);

        l.Move("swap", true, int.MaxValue);          // 위 칸 끝으로
        Assert.Equal(["tree", "swap"], l.Top);
        Assert.Equal("swap", l.ActiveTop);
        l.Move("common", false, 0);                  // 같은 칸 안에서 맨 앞으로
        Assert.Equal(["common", "props"], l.Bottom);
        l.Move("common", false, 2);                  // 같은 칸의 끝으로
        Assert.Equal(["props", "common"], l.Bottom);
        l.Move("tree", false, 1);
        l.Move("swap", false, 0);                    // 위 칸이 비어도 돼요
        Assert.Empty(l.Top);
        Assert.Null(l.ActiveTop);
        Assert.Equal(["swap", "props", "tree", "common"], l.Bottom);

        l.Left = true;
        l.Width = 420;
        var back = DockLayout.FromJson(l.ToJson())!;
        Assert.True(back.Left);
        Assert.Equal(420, back.Width);
        Assert.Equal(l.Bottom, back.Bottom);

        // 옛 파일: 모르는 탭은 빼고 새 탭은 아래 칸에 넣어요. 깨진 파일은 null
        var old = DockLayout.FromJson("""{"top":["tree","gone","tree"],"bottom":["props"],"width":5,"split":3}""")!;
        old.Normalize(ids);
        Assert.Equal(["tree"], old.Top);
        Assert.Equal(["props", "swap", "common"], old.Bottom);
        Assert.Equal(230, old.Width);
        Assert.Equal(0.85, old.Split);
        Assert.Null(DockLayout.FromJson("{깨짐"));
    }

    [Fact]
    public void 고치고_되돌려도_클리핑은_남아요()
    {
        var doc = Doc();
        doc.Character.Slots[doc.Character.SlotIndex("hand")].Clip = "strip";
        doc.MoveBone("hair_t_c_2", 50, 160);
        Assert.Equal("strip", doc.Character.Slots[doc.Character.SlotIndex("hand")].Clip);
        doc.Undo();
        Assert.Equal("strip", doc.Character.Slots[doc.Character.SlotIndex("hand")].Clip);
        doc.Redo();
        Assert.Equal("strip", doc.Character.Slots[doc.Character.SlotIndex("hand")].Clip);
    }
}
