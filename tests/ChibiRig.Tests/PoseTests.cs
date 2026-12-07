namespace ChibiRig.Tests;

public class PoseTests
{
    private static ChibiCharacter OneBone()
    {
        var c = new ChibiCharacter { CanvasWidth = 200, CanvasHeight = 200 };
        c.Bones.Add(new Bone { Name = "b", Parent = null, PivotX = 100, PivotY = 100 });
        return c;
    }

    private static void AssertPoint((float X, float Y) p, float x, float y)
    {
        Assert.Equal(x, p.X, 3);
        Assert.Equal(y, p.Y, 3);
    }

    [Fact]
    public void 기본_자세는_점을_안_옮겨요()
    {
        var c = TestArt.TinyCharacter();
        var skin = Skeleton.ComputeSkinning(c, ChibiPose.Setup(c));
        foreach (var m in skin) AssertPoint(m.Apply(12.5f, 34.25f), 12.5f, 34.25f);
    }

    // DESIGN.md 7장의 숫자 예
    [Fact]
    public void 회전_90도는_오른쪽_점을_아래로_보내요()
    {
        var c = OneBone();
        var pose = ChibiPose.Setup(c);
        pose.Bones[0].Rotate = 90;
        AssertPoint(Skeleton.ComputeSkinning(c, pose)[0].Apply(110, 100), 100, 110);
    }

    [Fact]
    public void 크기는_기준점에서_늘려요()
    {
        var c = OneBone();
        var pose = ChibiPose.Setup(c);
        pose.Bones[0].Sx = 2;
        AssertPoint(Skeleton.ComputeSkinning(c, pose)[0].Apply(110, 100), 120, 100);
    }

    [Fact]
    public void 이동은_그만큼_옮겨요()
    {
        var c = OneBone();
        var pose = ChibiPose.Setup(c);
        pose.Bones[0].Tx = 5;
        AssertPoint(Skeleton.ComputeSkinning(c, pose)[0].Apply(110, 100), 115, 100);
    }

    [Fact]
    public void 부모를_돌리면_자식도_부모_기준점을_중심으로_돌아요()
    {
        var c = TestArt.TinyCharacter(); // body 기준점 (30,40), arm 기준점 (40,27)
        var pose = ChibiPose.Setup(c);
        pose.Bones[c.BoneIndex("body")].Rotate = 90;
        var skin = Skeleton.ComputeSkinning(c, pose);
        // arm 기준점 (40,27): body 기준으로 (+10,−13) → 90° 돌면 (+13,+10) → (43,50)
        AssertPoint(skin[c.BoneIndex("arm")].Apply(40, 27), 43, 50);
    }

    [Fact]
    public void 자식_회전은_부모_회전_위에_얹혀요()
    {
        var c = TestArt.TinyCharacter();
        var pose = ChibiPose.Setup(c);
        pose.Bones[c.BoneIndex("body")].Rotate = 90;
        pose.Bones[c.BoneIndex("arm")].Rotate = 90;
        var skin = Skeleton.ComputeSkinning(c, pose);
        // arm 에 붙은 점 (50,27): arm 기준 (+10,0) → 합쳐 180° → (−10,0) → arm 기준점의 새 자리 (43,50) 에서 (33,50)
        AssertPoint(skin[c.BoneIndex("arm")].Apply(50, 27), 33, 50);
    }
}
