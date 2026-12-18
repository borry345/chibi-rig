using System.Globalization;
using ChibiRig;
using ChibiRig.Authoring;
using SkiaSharp;

// 명령줄: 불러오기와 PNG 그리기 (확인 이미지·시험용). DESIGN.md 13장.
Console.OutputEncoding = System.Text.Encoding.UTF8;
if (args.Length == 0)
{
    Console.WriteLine("쓰는 법:");
    Console.WriteLine("  import <final_v2 폴더> <캐릭터 폴더> [--no-mesh]");
    Console.WriteLine("  parts  <캐릭터 폴더>   (이미 불러온 캐릭터에 표정 파츠별 묶음을 만들어 저장)");
    Console.WriteLine("  hands  <캐릭터 폴더>   (이미 불러온 캐릭터에 손 뼈 hand_l/hand_r 를 만들어 저장)");
    Console.WriteLine("  eyes   <캐릭터 폴더>   (이미 불러온 캐릭터에 눈꺼풀·눈동자 뼈 eyelid_l/r, iris_l/r 를 만들어 저장)");
    Console.WriteLine("  motions <캐릭터 폴더> [--overwrite]   (공용 동작을 넣어요. 이미 있는 이름은 --overwrite 일 때만 바꿔요)");
    Console.WriteLine("  commonparts <캐릭터 폴더>   (공용 표정·손 그림을 넣어요. 이미 있는 값은 건드리지 않아요)");
    Console.WriteLine("  render <캐릭터 폴더> [그리기 옵션] --out a.png");
    Console.WriteLine("  sheet  <캐릭터 폴더> [그리기 옵션] --frames 8 [--duration 초] [--cols 열] --out sheet.png");
    Console.WriteLine("  bench  <캐릭터 폴더> [픽셀]");
    Console.WriteLine("그리기 옵션: --anim 이름  --t 초  --flip  --no-common  --blink lid|image  --swap 묶음=값  --pose 뼈=각도");
    Console.WriteLine("             --overlay mesh|bones|weights=뼈  --bg #색  --size 픽셀  --rules 규칙파일");
    return 1;
}

try
{
    switch (args[0])
    {
        case "import":
        {
            bool meshes = !args.Contains("--no-mesh");
            var r = FinalV2Importer.Import(args[1], args[2], meshes);
            var c = r.Character;
            int meshCount = c.Attachments.Values.Count(a => a.Type == Attachment.Mesh);
            Console.WriteLine($"불러옴: 뼈 {c.Bones.Count}, 칸 {c.Slots.Count}, 그림 {c.Attachments.Count}(메시 {meshCount}), 묶음 {c.Swaps.Count}");
            foreach (var w in r.Warnings) Console.WriteLine("경고: " + w);
            return 0;
        }
        case "parts":
        {
            var doc = EditorDocument.Open(args[1]);
            int made = SwapParts.Generate(doc.Character);
            doc.Save();
            Console.WriteLine($"파츠 묶음 {made}개: {string.Join(", ", doc.Character.Swaps.Keys.Where(k => k.Contains('.')))}");
            return 0;
        }
        case "hands":
        {
            var doc = EditorDocument.Open(args[1]);
            int made = HandBones.Add(doc.Character, args[1]);
            doc.Character.Validate();
            doc.Save();
            Console.WriteLine($"손 뼈 {made}개: " + string.Join(", ", doc.Character.Bones.Where(b => b.Name.StartsWith("hand_")).Select(b => $"{b.Name} ({b.PivotX}, {b.PivotY})")));
            return 0;
        }
        case "eyes":
        {
            var doc = EditorDocument.Open(args[1]);
            var r = EyeBones.Add(doc.Character, args[1]);
            if (r.Made > 0)
            {
                doc.Character.Validate();
                doc.Save();
            }
            Console.WriteLine(r.Made == 0
                ? "만들 눈 뼈가 없어요(이미 있거나 건너뜀)."
                : $"눈 {r.Made}쪽: " + string.Join(", ", doc.Character.Bones.Where(b => b.Name.StartsWith("eyelid_") || b.Name.StartsWith("iris_")).Select(b => $"{b.Name} ({b.PivotX}, {b.PivotY})")));
            foreach (string why in r.Skipped) Console.WriteLine(why);
            return 0;
        }
        case "motions":
        {
            var doc = EditorDocument.Open(args[1]);
            int added = doc.AddStockMotions(args.Contains("--overwrite"));
            doc.Save();
            Console.WriteLine($"공용 동작 {StockMotions.Names.Count}개 가운데 {added}개를 넣었어요. 캐릭터의 동작은 모두 {doc.Character.Animations.Count}개예요.");
            return 0;
        }
        case "commonparts":
        {
            var doc = EditorDocument.Open(args[1]);
            var r = doc.AddCommonParts();
            if (r.Values > 0) doc.Save();
            Console.WriteLine(r.Values == 0
                ? "넣을 공용 표정·손이 없어요(이미 다 있거나 건너뜀)."
                : $"공용 표정·손: 값 {r.Values}개, 그림 {r.Images}장을 넣었어요. 묶음: {string.Join(", ", doc.Character.Swaps.Keys)}");
            foreach (string why in r.Skipped) Console.WriteLine(why);
            return 0;
        }
        case "render":
        {
            var o = Options.Parse(args);
            using var bmp = o.Render(o.Time);
            ChibiRenderer.SavePng(bmp, o.Output);
            Console.WriteLine($"그림: {o.Output}");
            return 0;
        }
        case "sheet":
        {
            var o = Options.Parse(args);
            float duration = o.Duration ?? o.Animation?.Duration ?? 2;
            int cols = o.Cols ?? o.Frames;
            int rows = (o.Frames + cols - 1) / cols;
            const int label = 28;
            using var sheet = new SKBitmap(new SKImageInfo(o.Size * cols, (o.Size + label) * rows, SKColorType.Rgba8888, SKAlphaType.Premul));
            using (var canvas = new SKCanvas(sheet))
            {
                canvas.Clear(new SKColor(30, 30, 36));
                using var font = new SKFont(SKTypeface.FromFamilyName("Malgun Gothic"), 18);
                using var text = new SKPaint { Color = SKColors.White, IsAntialias = true };
                for (int i = 0; i < o.Frames; i++)
                {
                    double t = o.Time + duration * i / o.Frames;
                    using var frame = o.Render(t);
                    float x = i % cols * o.Size, y = i / cols * (o.Size + label);
                    canvas.DrawBitmap(frame, x, y + label);
                    canvas.DrawText($"{t.ToString("0.00", CultureInfo.InvariantCulture)}초", x + 6, y + 20, SKTextAlign.Left, font, text);
                }
            }
            ChibiRenderer.SavePng(sheet, o.Output);
            Console.WriteLine($"시트: {o.Output} ({o.Frames}장, {duration.ToString("0.##", CultureInfo.InvariantCulture)}초)");
            return 0;
        }
        case "bench":
        {
            // 그리기 속도 재기 (공통 동작을 켠 채로 자세 계산까지)
            var c = CharacterIO.Load(args[1]);
            int size = args.Length > 2 ? int.Parse(args[2]) : 512;
            var player = new ChibiPlayer(c, CommonMotions.LoadDefault());
            using var bmp = new SKBitmap(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
            using var canvas = new SKCanvas(bmp);
            var dest = new SKRect(0, 0, size, size);
            const int frames = 300;
            for (int i = 0; i < 20; i++) player.Draw(canvas, dest); // 준비
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < frames; i++)
            {
                player.Update(1 / 60.0);
                canvas.Clear(SKColors.Transparent);
                player.Draw(canvas, dest);
            }
            double ms = sw.Elapsed.TotalMilliseconds / frames;
            Console.WriteLine($"{size}px: 한 장에 {ms:F2} ms (초당 {1000 / ms:F0} 장)");
            return 0;
        }
        default:
            Console.Error.WriteLine($"모르는 명령: {args[0]}");
            return 1;
    }
}
catch (Exception e)
{
    Console.Error.WriteLine("실패: " + e.Message);
    return 1;
}

/// <summary>render·sheet 가 같이 쓰는 그리기 옵션.</summary>
internal sealed class Options
{
    public required ChibiCharacter Character;
    public required ChibiPlayer Player;
    public ChibiAnimation? Animation;
    public string Output = "";
    public double Time;
    public int Size;
    public int Frames = 8;
    public int? Cols;
    public float? Duration;
    public SKColor Background = SKColors.Transparent;
    public List<string> Overlays = [];
    public List<(int Bone, float Degrees)> Poses = [];

    public static Options Parse(string[] args)
    {
        var c = CharacterIO.Load(args[1]);
        foreach (var w in c.Warnings) Console.WriteLine("경고: " + w);
        var o = new Options { Character = c, Player = new ChibiPlayer(c), Size = Math.Max(c.CanvasWidth, c.CanvasHeight) };
        string? rules = null;
        bool common = true;
        for (int i = 2; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--anim":
                    o.Player.Play(args[++i]);
                    o.Animation = o.Player.Animation;
                    break;
                case "--t": o.Time = double.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--flip": o.Player.FacingRight = true; break;
                case "--no-common": common = false; break;
                case "--blink":
                    o.Player.BlinkStyle = args[++i] switch
                    {
                        "lid" => BlinkStyle.LidOnly,
                        "image" => BlinkStyle.LidAndImage,
                        var v => throw new ArgumentException($"--blink 는 lid 또는 image 예요: {v}"),
                    };
                    break;
                case "--rules": rules = args[++i]; break;
                case "--out": o.Output = args[++i]; break;
                case "--size": o.Size = int.Parse(args[++i]); break;
                case "--frames": o.Frames = int.Parse(args[++i]); break;
                case "--cols": o.Cols = int.Parse(args[++i]); break;
                case "--duration": o.Duration = float.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--bg": o.Background = SKColor.Parse(args[++i]); break;
                case "--overlay": o.Overlays.Add(args[++i]); break; // mesh | bones | weights=뼈
                case "--swap":
                {
                    var kv = args[++i].Split('=', 2);
                    o.Player.SetSwap(kv[0], kv[1]);
                    break;
                }
                case "--pose": // 뼈=각도 (시험 자세: 동작·공통 동작 위에 더해요)
                {
                    var kv = args[++i].Split('=', 2);
                    int bi = c.BoneIndex(kv[0]);
                    if (bi < 0) throw new ArgumentException($"뼈 '{kv[0]}' 가 없어요.");
                    o.Poses.Add((bi, float.Parse(kv[1], CultureInfo.InvariantCulture)));
                    break;
                }
                default: throw new ArgumentException($"모르는 옵션: {args[i]}");
            }
        }
        if (o.Output.Length == 0) throw new ArgumentException("--out 이 필요해요.");
        if (common) o.Player.Common = rules != null ? CommonMotions.Load(rules) : CommonMotions.LoadDefault();
        return o;
    }

    public SKBitmap Render(double time)
    {
        var c = Character;
        Player.Seek(time);
        var pose = Player.ComputePose();
        foreach (var (bone, degrees) in Poses) pose.Bones[bone].Rotate += degrees;

        var bmp = new SKBitmap(new SKImageInfo(Size, Size, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(bmp);
        var dest = new SKRect(0, 0, Size, Size);
        bool flip = Player.FacingRight;
        canvas.Clear(Background);
        ChibiRenderer.Draw(canvas, c, pose, dest, flip);
        foreach (var o in Overlays)
        {
            if (o == "mesh") Overlay.DrawMesh(canvas, c, pose, dest, flip);
            else if (o == "bones") Overlay.DrawBones(canvas, c, pose, dest, flip);
            else if (o.StartsWith("weights=")) Overlay.DrawWeights(canvas, c, pose, dest, o[8..], flip);
            else throw new ArgumentException($"모르는 겹쳐 그리기: {o}");
        }
        return bmp;
    }
}
