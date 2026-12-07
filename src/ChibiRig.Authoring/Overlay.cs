using SkiaSharp;

namespace ChibiRig.Authoring;

/// <summary>그림 위에 겹쳐 그리는 것: 메시 격자, 가중치 색, 뼈. 편집기와 확인 이미지가 같이 써요.</summary>
public static class Overlay
{
    private static IEnumerable<Attachment> ShownMeshes(ChibiCharacter c, ChibiPose pose, string? only)
    {
        for (int s = c.Slots.Count - 1; s >= 0; s--)
        {
            string? name = pose.SlotAttachments[s];
            if (name == null || (only != null && name != only)) continue;
            if (c.Attachments.TryGetValue(name, out var a) && a.Type == Attachment.Mesh) yield return a;
        }
    }

    /// <summary>메시의 삼각형 선.</summary>
    public static void DrawMesh(SKCanvas canvas, ChibiCharacter c, ChibiPose pose, SKRect dest, bool facingRight = false, string? only = null)
    {
        var view = ChibiRenderer.ViewMatrix(c, dest, facingRight);
        var skin = Skeleton.ComputeSkinning(c, pose);
        using var paint = new SKPaint { Color = new SKColor(255, 255, 255, 150), IsAntialias = true, StrokeWidth = 1, Style = SKPaintStyle.Stroke };
        foreach (var a in ShownMeshes(c, pose, only))
        {
            var pts = view.MapPoints(ChibiRenderer.DeformedPoints(c, a, skin));
            var idx = ChibiRenderer.TriangleIndices(c, a);
            using var path = new SKPath();
            for (int i = 0; i < idx.Length; i += 3)
            {
                path.MoveTo(pts[idx[i]]);
                path.LineTo(pts[idx[i + 1]]);
                path.LineTo(pts[idx[i + 2]]);
                path.Close();
            }
            canvas.DrawPath(path, paint);
        }
    }

    /// <summary>뼈 하나의 영향(가중치)을 색으로: 진할수록 그 뼈를 많이 따라가요.</summary>
    public static void DrawWeights(SKCanvas canvas, ChibiCharacter c, ChibiPose pose, SKRect dest, string bone, bool facingRight = false, string? only = null)
    {
        var view = ChibiRenderer.ViewMatrix(c, dest, facingRight);
        var skin = Skeleton.ComputeSkinning(c, pose);
        using var paint = new SKPaint { Color = SKColors.White };
        foreach (var a in ShownMeshes(c, pose, only))
        {
            var pts = view.MapPoints(ChibiRenderer.DeformedPoints(c, a, skin));
            var colors = new SKColor[pts.Length];
            for (int i = 0; i < pts.Length; i++)
            {
                float w = 0;
                foreach (var bw in a.Weights[i])
                    if (bw.Bone == bone) w = bw.Weight;
                colors[i] = new SKColor(255, 60, 40, (byte)(w * 200));
            }
            using var vertices = SKVertices.CreateCopy(SKVertexMode.Triangles, pts, null, colors, ChibiRenderer.TriangleIndices(c, a));
            canvas.DrawVertices(vertices, SKBlendMode.Dst, paint);
        }
    }

    /// <summary>뼈: 기준점 동그라미와 끝점(없으면 부모 쪽)으로 가는 선.</summary>
    public static void DrawBones(SKCanvas canvas, ChibiCharacter c, ChibiPose pose, SKRect dest, bool facingRight = false, string? selected = null,
        IReadOnlySet<string>? hidden = null)
    {
        var view = ChibiRenderer.ViewMatrix(c, dest, facingRight);
        var skin = Skeleton.ComputeSkinning(c, pose);
        using var line = new SKPaint { IsAntialias = true, StrokeWidth = 2, Style = SKPaintStyle.Stroke };
        using var fill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        using var edge = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f, Color = SKColors.Black };

        for (int i = 0; i < c.Bones.Count; i++)
        {
            var b = c.Bones[i];
            if (hidden?.Contains(b.Name) == true) continue;
            var color = b.Name == selected ? new SKColor(255, 220, 0) : BoneColor(b.Name);
            var (px, py) = skin[i].Apply(b.PivotX, b.PivotY);
            var p = view.MapPoint(new SKPoint(px, py));
            line.Color = color;
            if (b.Tip is { } tip)
            {
                var (tx, ty) = skin[i].Apply(tip.X, tip.Y);
                canvas.DrawLine(p, view.MapPoint(new SKPoint(tx, ty)), line);
            }
            else if (b.Parent != null)
            {
                int pi = c.BoneIndex(b.Parent);
                var (qx, qy) = skin[pi].Apply(c.Bones[pi].PivotX, c.Bones[pi].PivotY);
                line.Color = color.WithAlpha(110);
                canvas.DrawLine(p, view.MapPoint(new SKPoint(qx, qy)), line);
            }
            fill.Color = color;
            float r = b.Name == selected ? 6 : 4;
            canvas.DrawCircle(p, r, fill);
            canvas.DrawCircle(p, r, edge);
        }
    }

    public static SKColor BoneColor(string name) =>
        name.StartsWith("hair_") ? new SKColor(80, 200, 255) :
        name.StartsWith("cloth_") ? new SKColor(255, 140, 220) :
        new SKColor(120, 255, 140);
}
