using SkiaSharp;

namespace ChibiRig;

/// <summary>그림 하나를 그리기 좋게 풀어 둔 것. 조각도 네모 메시로 만들어 같은 길로 그려요.</summary>
internal sealed class CompiledMesh
{
    public required float[] Positions;      // 기본 자세 캔버스 좌표 (x, y 쌍)
    public required SKPoint[] TexCoords;    // 그림의 픽셀 좌표
    public required ushort[] Indices;
    public required int[] WeightStart;      // 점 i 의 가중치는 [WeightStart[i], WeightStart[i+1])
    public required int[] WeightBone;
    public required float[] WeightValue;
    public SKShader? Shader;

    public static CompiledMesh? Build(ChibiCharacter c, Attachment a)
    {
        float[] positions;
        ushort[] indices;
        BoneWeight[][] weights;
        if (a.Type == Attachment.Region)
        {
            var r = a.Rect;
            positions = [r.X, r.Y, r.X + r.W, r.Y, r.X + r.W, r.Y + r.H, r.X, r.Y + r.H];
            indices = [0, 1, 2, 0, 2, 3];
            var w = new[] { new BoneWeight(a.Bone!, 1f) };
            weights = [w, w, w, w];
        }
        else if (a.Type == Attachment.Mesh)
        {
            positions = a.Vertices;
            indices = a.Triangles;
            weights = a.Weights;
        }
        else
        {
            return null; // 모르는 종류는 건너뛰어요
        }

        int n = positions.Length / 2;
        var tex = new SKPoint[n];
        var start = new int[n + 1];
        var bones = new List<int>();
        var values = new List<float>();
        for (int i = 0; i < n; i++)
        {
            tex[i] = new SKPoint(positions[i * 2] - a.Rect.X, positions[i * 2 + 1] - a.Rect.Y);
            start[i] = bones.Count;
            foreach (var bw in weights[i])
            {
                bones.Add(c.BoneIndex(bw.Bone));
                values.Add(bw.Weight);
            }
        }
        start[n] = bones.Count;
        return new CompiledMesh
        {
            Positions = positions,
            TexCoords = tex,
            Indices = indices,
            WeightStart = start,
            WeightBone = [.. bones],
            WeightValue = [.. values],
        };
    }
}

public static class ChibiRenderer
{
    private static readonly SKSamplingOptions Sampling = new(SKFilterMode.Linear);

    /// <summary>캐릭터 캔버스 좌표 → 화면 좌표. 캔버스 전체가 dest 안에 비율을 지켜 가운데로 들어가요.</summary>
    public static SKMatrix ViewMatrix(ChibiCharacter c, SKRect dest, bool facingRight = false)
    {
        float scale = Math.Min(dest.Width / c.CanvasWidth, dest.Height / c.CanvasHeight);
        float ox = dest.Left + (dest.Width - c.CanvasWidth * scale) / 2f;
        float oy = dest.Top + (dest.Height - c.CanvasHeight * scale) / 2f;
        var m = SKMatrix.CreateScaleTranslation(scale, scale, ox, oy);
        if (facingRight)
        {
            // 축: 기본 자세의 root(첫 뼈) 기준점 x.  x → 2·x0 − x
            float x0 = c.Bones.Count > 0 ? c.Bones[0].PivotX : c.CanvasWidth / 2f;
            m = m.PreConcat(SKMatrix.CreateScaleTranslation(-1, 1, 2 * x0, 0));
        }
        return m;
    }

    /// <summary>그림의 점들이 지금 자세에서 가는 자리(캔버스 좌표). 조각은 네 귀퉁이.</summary>
    public static SKPoint[] DeformedPoints(ChibiCharacter c, Attachment a, Affine2[] skin)
    {
        a.Compiled ??= CompiledMesh.Build(c, a);
        var m = a.Compiled;
        if (m == null) return [];
        int n = m.TexCoords.Length;
        var pts = new SKPoint[n];
        for (int i = 0; i < n; i++)
        {
            float x = m.Positions[i * 2], y = m.Positions[i * 2 + 1];
            float rx = 0, ry = 0;
            for (int k = m.WeightStart[i]; k < m.WeightStart[i + 1]; k++)
            {
                var (tx, ty) = skin[m.WeightBone[k]].Apply(x, y);
                rx += tx * m.WeightValue[k];
                ry += ty * m.WeightValue[k];
            }
            pts[i] = new SKPoint(rx, ry);
        }
        return pts;
    }

    /// <summary>그림의 삼각형 번호(점 3개씩).</summary>
    public static ushort[] TriangleIndices(ChibiCharacter c, Attachment a)
    {
        a.Compiled ??= CompiledMesh.Build(c, a);
        return a.Compiled?.Indices ?? [];
    }

    /// <summary>자세를 캔버스에 그려요.</summary>
    public static void Draw(SKCanvas canvas, ChibiCharacter c, ChibiPose pose, SKRect dest, bool facingRight = false)
    {
        var skin = Skeleton.ComputeSkinning(c, pose);
        canvas.Save();
        canvas.Concat(ViewMatrix(c, dest, facingRight));

        using var paint = new SKPaint();
        using var maskLayer = new SKPaint { BlendMode = SKBlendMode.DstIn };
        for (int o = pose.DrawOrder.Length - 1; o >= 0; o--) // 뒤 → 앞
        {
            int s = pose.DrawOrder[o];
            if (Prepare(c, pose, skin, s) is not { } own) continue;
            if (c.Slots[s].Clip is not { } clip)
            {
                DrawMesh(canvas, own.Mesh, own.Points, paint);
                continue;
            }
            // 클리핑: 마스크 칸에 지금 끼워진 그림이 있는 곳에서만 그려요. 마스크가 비면 안 그려요. (DESIGN.md 21장)
            int ms = c.SlotIndex(clip);
            if (ms < 0 || Prepare(c, pose, skin, ms) is not { } mask) continue;
            var area = SKRect.Intersect(Bounds(own.Points), Bounds(mask.Points));
            if (area.IsEmpty) continue;
            area.Inflate(1, 1);
            canvas.SaveLayer(area, null);
            DrawMesh(canvas, own.Mesh, own.Points, paint);
            // 마스크를 따로 그린 뒤 "겹친 곳만 남기기"로 합쳐요. 마스크 그림 바깥(삼각형이 없는 곳)도 같이 지워져요.
            canvas.SaveLayer(area, maskLayer);
            DrawMesh(canvas, mask.Mesh, mask.Points, paint);
            canvas.Restore();
            canvas.Restore();
        }
        canvas.Restore();
    }

    /// <summary>칸에 지금 끼워진 그림과 그 점들의 자리. 그릴 것이 없으면 null.</summary>
    private static (CompiledMesh Mesh, SKPoint[] Points)? Prepare(ChibiCharacter c, ChibiPose pose, Affine2[] skin, int slot)
    {
        string? name = pose.SlotAttachments[slot];
        if (name == null || !c.Attachments.TryGetValue(name, out var a) || a.Texture == null) return null;
        var pts = DeformedPoints(c, a, skin);
        var m = a.Compiled;
        if (m == null) return null;
        // rect 의 크기가 그림 파일의 크기와 다르면 그림을 rect 에 맞춰 늘리거나 줄여요(한 그림을 여러 크기로 나눠 쓰기).
        // flip 이면 rect 안에서 좌우로 뒤집어요.
        if (m.Shader == null)
        {
            float sx = a.Rect.W / a.Texture.Width, sy = a.Rect.H / a.Texture.Height;
            var local = a.Flip ? new SKMatrix(-sx, 0, a.Rect.W, 0, sy, 0, 0, 0, 1) : SKMatrix.CreateScale(sx, sy);
            m.Shader = a.Texture.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, Sampling, local);
        }
        return (m, pts);
    }

    private static void DrawMesh(SKCanvas canvas, CompiledMesh m, SKPoint[] pts, SKPaint paint)
    {
        using var vertices = SKVertices.CreateCopy(SKVertexMode.Triangles, pts, m.TexCoords, null, m.Indices);
        paint.Shader = m.Shader;
        canvas.DrawVertices(vertices, SKBlendMode.Modulate, paint);
        paint.Shader = null;
    }

    private static SKRect Bounds(SKPoint[] pts)
    {
        float l = float.MaxValue, t = float.MaxValue, r = float.MinValue, b = float.MinValue;
        foreach (var p in pts)
        {
            l = Math.Min(l, p.X); t = Math.Min(t, p.Y); r = Math.Max(r, p.X); b = Math.Max(b, p.Y);
        }
        return pts.Length == 0 ? SKRect.Empty : new SKRect(l, t, r, b);
    }

    /// <summary>투명 바탕의 그림으로 그려요(PNG 저장·시험용).</summary>
    public static SKBitmap RenderToBitmap(ChibiCharacter c, ChibiPose pose, int width, int height, bool facingRight = false)
    {
        var bmp = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.Transparent);
        Draw(canvas, c, pose, new SKRect(0, 0, width, height), facingRight);
        return bmp;
    }

    public static void SavePng(SKBitmap bmp, string path)
    {
        using var image = SKImage.FromBitmap(bmp);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var fs = File.Create(path);
        data.SaveTo(fs);
    }
}
