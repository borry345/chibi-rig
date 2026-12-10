using System.Text.Json.Nodes;
using SkiaSharp;

namespace ChibiRig.Authoring;

/// <summary>
/// 편집기가 여는 캐릭터 폴더 하나. 뼈·메시·동작을 고치는 일과 되돌리기를 여기서 해요.
/// 화면(WPF)과 떨어져 있어서 자동 시험을 할 수 있어요.
/// </summary>
public sealed class EditorDocument
{
    private sealed record Snapshot(string Character, Dictionary<string, string> Animations);

    private readonly Stack<Snapshot> _undo = new();
    private readonly Stack<Snapshot> _redo = new();
    private Snapshot? _pending;

    public string Folder { get; }
    public ChibiCharacter Character { get; private set; }
    /// <summary>저장하지 않은 바뀐 것이 있나.</summary>
    public bool Dirty { get; private set; }
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    /// <summary>내용이 바뀔 때마다(되돌리기 포함) 불려요.</summary>
    public event Action? Changed;

    public EditorDocument(string folder, ChibiCharacter character)
    {
        Folder = folder;
        Character = character;
    }

    public static EditorDocument Open(string folder) => new(folder, CharacterIO.Load(folder));

    public void Save()
    {
        CharacterIO.Save(Character, Folder);
        string dir = Path.Combine(Folder, CharacterIO.AnimationFolder);
        if (Directory.Exists(dir))
            foreach (string path in Directory.GetFiles(dir, "*.json"))
                if (!Character.Animations.ContainsKey(Path.GetFileNameWithoutExtension(path)))
                    File.Delete(path);
        foreach (var a in Character.Animations.Values) CharacterIO.SaveAnimation(a, Folder);
        Dirty = false;
        Changed?.Invoke();
    }

    // ───────────────────────── 되돌리기 ─────────────────────────

    private Snapshot Take() =>
        new(CharacterIO.ToJson(Character), Character.Animations.ToDictionary(kv => kv.Key, kv => kv.Value.ToJson()));

    private void Restore(Snapshot s)
    {
        var old = Character;
        var c = CharacterIO.Parse(s.Character);
        foreach (var a in c.Attachments.Values)
        {
            // 같은 파일이면 읽어 둔 그림을 그대로 쓰고, 더하거나 바꾼 그림이면 폴더에서 다시 읽어요.
            if (old.Attachments.TryGetValue(a.Name, out var prev) && prev.Image == a.Image) a.Texture = prev.Texture;
            else if (ImageFile(a.Image) is { } path && File.Exists(path)) a.Texture = LoadTexture(path);
        }
        foreach (var (name, json) in s.Animations) c.Animations[name] = ChibiAnimation.Parse(json);
        Character = c;
    }

    /// <summary>끌기처럼 여러 번 고치는 일의 시작. 끝나면 EndChange.</summary>
    public void BeginChange() => _pending ??= Take();

    public void EndChange()
    {
        if (_pending == null) return;
        var before = _pending;
        _pending = null;
        if (before.Character == CharacterIO.ToJson(Character) &&
            before.Animations.Count == Character.Animations.Count &&
            before.Animations.All(kv => Character.Animations.TryGetValue(kv.Key, out var a) && a.ToJson() == kv.Value))
            return; // 바뀐 것이 없어요
        _undo.Push(before);
        _redo.Clear();
        Dirty = true;
        Changed?.Invoke();
    }

    /// <summary>끌기 도중 화면을 다시 그리게 알려요.</summary>
    public void NotifyLive() => Changed?.Invoke();

    private void Do(Action change)
    {
        if (_pending != null)
        {
            change();
            Changed?.Invoke();
            return;
        }
        var before = Take();
        try
        {
            change();
            Character.Validate();
        }
        catch
        {
            Restore(before);
            throw;
        }
        _undo.Push(before);
        _redo.Clear();
        Dirty = true;
        Changed?.Invoke();
    }

    public void Undo()
    {
        if (_undo.Count == 0) return;
        _redo.Push(Take());
        Restore(_undo.Pop());
        Dirty = true;
        Changed?.Invoke();
    }

    public void Redo()
    {
        if (_redo.Count == 0) return;
        _undo.Push(Take());
        Restore(_redo.Pop());
        Dirty = true;
        Changed?.Invoke();
    }

    // ───────────────────────── 뼈 ─────────────────────────

    private Bone RequireBone(string name)
    {
        int i = Character.BoneIndex(name);
        return i >= 0 ? Character.Bones[i] : throw new InvalidOperationException($"뼈 '{name}' 가 없어요.");
    }

    private void RecomputeMeshesAround(params string[] bones)
    {
        var names = new HashSet<string>();
        foreach (string b in bones)
            foreach (string m in MeshAuthoring.MeshesUsingBone(Character, b)) names.Add(m);
        foreach (string m in names) MeshAuthoring.RecomputeWeights(Character, m);
    }

    /// <summary>뼈의 기준점을 옮겨요. 앞 뼈의 끝점이 여기 붙어 있었으면 같이 옮기고, 가중치를 다시 계산해요.</summary>
    public void MoveBone(string name, float x, float y) => Do(() =>
    {
        var b = RequireBone(name);
        var old = (b.PivotX, b.PivotY);
        if (b.Parent != null)
        {
            var p = RequireBone(b.Parent);
            if (p.Tip == old) p.Tip = (x, y);
        }
        b.PivotX = x;
        b.PivotY = y;
        RecomputeMeshesAround(name, b.Parent ?? name);
    });

    public void MoveTip(string name, float x, float y) => Do(() =>
    {
        RequireBone(name).Tip = (x, y);
        RecomputeMeshesAround(name);
    });

    public void AddBone(string name, string parent, float x, float y, (float X, float Y)? tip = null) => Do(() =>
    {
        if (name.Length == 0) throw new InvalidOperationException("뼈 이름이 비어 있어요.");
        if (Character.BoneIndex(name) >= 0) throw new InvalidOperationException($"뼈 '{name}' 가 이미 있어요.");
        RequireBone(parent);
        Character.Bones.Add(new Bone { Name = name, Parent = parent, PivotX = x, PivotY = y, Tip = tip });
    });

    /// <summary>체인의 마지막 뼈 뒤에 다음 번호 뼈를 이어 붙여요(끝점 자리에). 이 체인을 쓰는 메시에도 넣어요.</summary>
    public string ExtendChain(string lastBone)
    {
        var last = RequireBone(lastBone);
        int n = WaveMotion.ChainIndex(lastBone);
        int cut = lastBone.LastIndexOf('_');
        if (cut < 0 || !int.TryParse(lastBone[(cut + 1)..], out _))
            throw new InvalidOperationException("이름이 번호로 끝나는 체인 뼈가 아니에요.");
        string name = $"{lastBone[..cut]}_{n + 1}";
        Do(() =>
        {
            if (Character.BoneIndex(name) >= 0) throw new InvalidOperationException($"뼈 '{name}' 가 이미 있어요.");
            var tip = last.Tip ?? (last.PivotX, last.PivotY + 40);
            // 새 뼈는 마지막 뼈의 가운데부터 맡고, 끝점은 그대로 물려받아요.
            float mx = (last.PivotX + tip.X) / 2, my = (last.PivotY + tip.Y) / 2;
            Character.Bones.Add(new Bone { Name = name, Parent = lastBone, PivotX = mx, PivotY = my, Tip = tip });
            last.Tip = (mx, my);
            foreach (var a in Character.Attachments.Values)
            {
                if (a.Type != Attachment.Mesh) continue;
                var gen = MeshAuthoring.ReadGen(a);
                bool touched = false;
                foreach (var chain in gen.Chains)
                    if (chain.Count > 0 && chain[^1] == lastBone)
                    {
                        chain.Add(name);
                        touched = true;
                    }
                if (!touched) continue;
                MeshAuthoring.WriteGen(a, gen);
                MeshAuthoring.RecomputeWeights(Character, a.Name);
            }
        });
        return name;
    }

    public void RemoveBone(string name) => Do(() =>
    {
        var b = RequireBone(name);
        if (b.Parent == null) throw new InvalidOperationException("뿌리 뼈는 지울 수 없어요.");
        if (Character.Bones.Any(o => o.Parent == name)) throw new InvalidOperationException("자식 뼈가 있어서 지울 수 없어요. 자식부터 지우세요.");
        if (Character.Attachments.Values.Any(a => a.Type == Attachment.Region && a.Bone == name))
            throw new InvalidOperationException("이 뼈에 붙은 조각이 있어서 지울 수 없어요.");
        var parent = RequireBone(b.Parent);
        foreach (var a in Character.Attachments.Values)
        {
            if (a.Type != Attachment.Mesh) continue;
            var gen = MeshAuthoring.ReadGen(a);
            if (gen.Parent == name) throw new InvalidOperationException($"메시 '{a.Name}' 의 부모 뼈라서 지울 수 없어요.");
            bool touched = false;
            foreach (var chain in gen.Chains) touched |= chain.Remove(name);
            if (!touched) continue;
            gen.Chains.RemoveAll(ch => ch.Count == 0);
            gen.Blend.Remove(name);
            MeshAuthoring.WriteGen(a, gen);
        }
        // 체인의 끝을 지웠으면 앞 뼈가 그 끝점을 물려받아요.
        if (parent.Tip == (b.PivotX, b.PivotY) && b.Tip != null) parent.Tip = b.Tip;
        Character.Bones.Remove(b);
        foreach (var a in Character.Attachments.Values)
            if (a.Type == Attachment.Mesh) MeshAuthoring.RecomputeWeights(Character, a.Name);
        foreach (var anim in Character.Animations.Values)
            anim.Tracks.RemoveAll(t => t is BoneTrack bt && bt.Bone == name);
    });

    public void RenameBone(string oldName, string newName) => Do(() =>
    {
        if (oldName == newName) return;
        if (newName.Length == 0) throw new InvalidOperationException("뼈 이름이 비어 있어요.");
        if (Character.BoneIndex(newName) >= 0) throw new InvalidOperationException($"뼈 '{newName}' 가 이미 있어요.");
        int i = Character.BoneIndex(oldName);
        if (i < 0) throw new InvalidOperationException($"뼈 '{oldName}' 가 없어요.");
        var b = Character.Bones[i];
        Character.Bones[i] = new Bone { Name = newName, Parent = b.Parent, PivotX = b.PivotX, PivotY = b.PivotY, Tip = b.Tip };
        foreach (var o in Character.Bones)
            if (o.Parent == oldName) o.Parent = newName;
        foreach (var a in Character.Attachments.Values)
        {
            if (a.Bone == oldName) a.Bone = newName;
            if (a.Type != Attachment.Mesh) continue;
            for (int v = 0; v < a.Weights.Length; v++)
                for (int k = 0; k < a.Weights[v].Length; k++)
                    if (a.Weights[v][k].Bone == oldName) a.Weights[v][k] = new BoneWeight(newName, a.Weights[v][k].Weight);
            var gen = MeshAuthoring.ReadGen(a);
            if (gen.Parent == oldName) gen.Parent = newName;
            foreach (var chain in gen.Chains)
                for (int k = 0; k < chain.Count; k++)
                    if (chain[k] == oldName) chain[k] = newName;
            if (gen.Blend.Remove(oldName, out float w)) gen.Blend[newName] = w;
            MeshAuthoring.WriteGen(a, gen);
            a.Invalidate();
        }
        foreach (var anim in Character.Animations.Values)
        {
            for (int t = 0; t < anim.Tracks.Count; t++)
            {
                if (anim.Tracks[t] is not BoneTrack bt || bt.Bone != oldName) continue;
                var moved = new BoneTrack { Bone = newName, Prop = bt.Prop };
                moved.Keys.AddRange(bt.Keys);
                anim.Tracks[t] = moved;
            }
        }
    });

    public void SetParent(string name, string parent) => Do(() =>
    {
        var b = RequireBone(name);
        if (b.Parent == null) throw new InvalidOperationException("뿌리 뼈의 부모는 바꿀 수 없어요.");
        RequireBone(parent);
        for (string? p = parent; p != null; p = RequireBone(p).Parent)
            if (p == name) throw new InvalidOperationException("자기 자신이나 자식을 부모로 할 수 없어요.");
        b.Parent = parent;
        // 부모가 먼저 오게 다시 줄 세워요(원래 순서는 되도록 지켜요).
        var ordered = new List<Bone>();
        var placed = new HashSet<string>();
        var rest = Character.Bones.ToList();
        while (rest.Count > 0)
        {
            for (int i = 0; i < rest.Count; i++)
            {
                if (rest[i].Parent != null && !placed.Contains(rest[i].Parent!)) continue;
                placed.Add(rest[i].Name);
                ordered.Add(rest[i]);
                rest.RemoveAt(i--);
            }
        }
        Character.Bones.Clear();
        Character.Bones.AddRange(ordered);
        foreach (var a in Character.Attachments.Values) a.Invalidate();
    });

    // ───────────────────────── 그림 더하기·바꾸기 ─────────────────────────

    private const int ImagePadding = 2;

    private string? ImageFile(string image) =>
        image.Length == 0 ? null : Path.Combine(Folder, image.Replace('/', Path.DirectorySeparatorChar));

    private static SKImage LoadTexture(string path)
    {
        using var bmp = SKBitmap.Decode(path) ?? throw new InvalidDataException($"그림을 읽지 못했어요: {path}");
        return SKImage.FromBitmap(bmp);
    }

    /// <summary>
    /// PNG 를 캐릭터 폴더의 images/ 로 가져와요(투명한 가장자리는 잘라 냄). 캔버스와 같은 크기면 그려진 자리 그대로,
    /// 아니면 like 의 가운데(없으면 캔버스 가운데)에 맞춰요. 같은 이름의 파일은 덮어쓰지 않고 ~2, ~3 을 붙여요.
    /// </summary>
    private (string Image, RectF Rect, SKImage Texture) ImportImage(string file, string name, RectF? like)
    {
        using var bmp = ImageTools.DecodeUnpremul(file);
        var box = ImageTools.OpaqueBounds(bmp, 0) ?? throw new InvalidOperationException("그림이 전부 투명해요.");
        int x0 = Math.Max(0, box.X0 - ImagePadding), y0 = Math.Max(0, box.Y0 - ImagePadding);
        int x1 = Math.Min(bmp.Width - 1, box.X1 + ImagePadding), y1 = Math.Min(bmp.Height - 1, box.Y1 + ImagePadding);
        int w = x1 - x0 + 1, h = y1 - y0 + 1;
        float px, py;
        if (bmp.Width == Character.CanvasWidth && bmp.Height == Character.CanvasHeight) (px, py) = (x0, y0);
        else
        {
            float cx = like is { } r ? r.X + r.W / 2 : Character.CanvasWidth / 2f, cy = like is { } q ? q.Y + q.H / 2 : Character.CanvasHeight / 2f;
            (px, py) = (MathF.Round(cx - w / 2f), MathF.Round(cy - h / 2f));
        }
        string image = $"images/{name}.png";
        for (int n = 2; File.Exists(ImageFile(image)!); n++) image = $"images/{name}~{n}.png";
        string path = ImageFile(image)!;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var crop = ImageTools.Crop(bmp, x0, y0, w, h)) ImageTools.SavePng(crop, path);
        return (image, new RectF(px, py, w, h), LoadTexture(path));
    }

    /// <summary>묶음이 바꾸는 칸들(값들에 적힌 칸을 모두 모은 것).</summary>
    public static List<string> SwapSlots(ChibiCharacter c, string swap) =>
        c.Swaps.TryGetValue(swap, out var values) ? values.Values.SelectMany(m => m.Keys).Distinct().ToList() : [];

    private static void CheckName(string value)
    {
        if (value.Length == 0 || value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || value.Contains('~'))
            throw new InvalidOperationException("값 이름은 파일 이름으로 쓸 수 있어야 해요.");
    }

    /// <summary>
    /// 묶음에 새 값을 더해요: slot 칸에 file 의 그림이 들어가고, 묶음의 나머지 칸은 shown(지금 보이는 그림) 그대로예요.
    /// 묶음이 없고 이름이 칸 이름과 같으면 새로 만들어요(default = 처음 그림). 만든 그림 이름을 돌려줘요.
    /// </summary>
    public string AddSwapValue(string swap, string value, string slot, string file, IReadOnlyDictionary<string, string?>? shown = null)
    {
        string name = "";
        Do(() =>
        {
            var c = Character;
            CheckName(value);
            int si = c.SlotIndex(slot);
            if (si < 0) throw new InvalidOperationException($"칸 '{slot}' 이 없어요.");
            if (!c.Swaps.TryGetValue(swap, out var values))
            {
                if (swap != slot) throw new InvalidOperationException($"묶음 '{swap}' 이 없어요.");
                values = new() { ["default"] = new() { [slot] = c.Slots[si].Attachment } };
                c.Swaps[swap] = values;
            }
            if (values.ContainsKey(value)) throw new InvalidOperationException($"'{swap}' 에 값 '{value}' 가 이미 있어요.");
            var slots = SwapSlots(c, swap);
            if (!slots.Contains(slot)) throw new InvalidOperationException($"묶음 '{swap}' 은 칸 '{slot}' 을 바꾸지 않아요.");

            // 본뜰 그림: 그 칸에 지금 보이는 것 → 처음 그림 → 그 칸에 들어갈 수 있는 아무 그림
            string? likeName = shown != null && shown.TryGetValue(slot, out string? sv) && sv != null ? sv : c.Slots[si].Attachment;
            likeName ??= c.Swaps.Values.SelectMany(v => v.Values).Select(m => m.GetValueOrDefault(slot)).FirstOrDefault(n => n != null);
            var like = likeName != null ? c.Attachments.GetValueOrDefault(likeName) : null;
            string bone = like == null ? c.Bones[0].Name : like.Type == Attachment.Mesh ? MeshAuthoring.ReadGen(like).Parent : like.Bone!;

            name = slots.Count == 1 ? $"{swap}/{value}" : $"{swap}/{value}/{slot}";
            for (int n = 2; c.Attachments.ContainsKey(name); n++) name = (slots.Count == 1 ? $"{swap}/{value}" : $"{swap}/{value}/{slot}") + $"~{n}";
            var (image, rect, texture) = ImportImage(file, name, like?.Rect);
            c.Attachments[name] = new Attachment { Name = name, Type = Attachment.Region, Image = image, Rect = rect, Bone = bone, Texture = texture };

            var map = new Dictionary<string, string?>();
            foreach (string s in slots)
                map[s] = shown != null && shown.TryGetValue(s, out string? v) ? v : c.Slots[c.SlotIndex(s)].Attachment;
            map[slot] = name;
            values[value] = map;
        });
        return name;
    }

    /// <summary>그림의 PNG 를 다른 파일로 갈아 끼워요. 이 그림을 쓰는 모든 동작에 반영돼요. 메시는 같은 설정으로 다시 만들어요.</summary>
    public void ReplaceImage(string attachment, string file) => Do(() =>
    {
        if (!Character.Attachments.TryGetValue(attachment, out var a)) throw new InvalidOperationException($"그림 '{attachment}' 이 없어요.");
        var (image, rect, texture) = ImportImage(file, attachment, a.Rect);
        a.Image = image;
        a.Rect = rect;
        a.Texture = texture;
        if (a.Type == Attachment.Mesh)
        {
            var gen = MeshAuthoring.ReadGen(a);
            MeshAuthoring.MakeMesh(Character, attachment, gen.Parent, gen.Chains, gen.Spacing);
        }
        a.Invalidate();
    });

    // ───────────────────────── 그리는 순서 ─────────────────────────

    /// <summary>칸을 그리는 순서의 index 번째(0 = 맨 앞)로 옮겨요. 늘 그렇게 그려져요.</summary>
    public void MoveSlot(string slot, int index) => Do(() =>
    {
        int i = Character.SlotIndex(slot);
        if (i < 0) throw new InvalidOperationException($"칸 '{slot}' 이 없어요.");
        index = Math.Clamp(index, 0, Character.Slots.Count - 1);
        if (index == i) return;
        var s = Character.Slots[i];
        Character.Slots.RemoveAt(i);
        Character.Slots.Insert(index, s);
    });

    // ───────────────────────── 메시 ─────────────────────────

    public void SetMesh(string attachment, string parent, IEnumerable<IEnumerable<string>> chains, float? spacing = null) =>
        Do(() => MeshAuthoring.MakeMesh(Character, attachment, parent, chains, spacing));

    public void SetRegion(string attachment, string bone) => Do(() => MeshAuthoring.MakeRegion(Character, attachment, bone));

    public void SetSpacing(string attachment, float spacing) => Do(() => MeshAuthoring.SetSpacing(Character, attachment, spacing));

    public void SetBlend(string attachment, string bone, float? width) => Do(() => MeshAuthoring.SetBlend(Character, attachment, bone, width));

    /// <summary>가중치 칠하기(붓 한 번). 끌기 한 번을 되돌리기 한 번으로 묶으려면 BeginChange/EndChange 로 감싸요.</summary>
    public void PaintWeights(string attachment, string bone, IReadOnlyCollection<(int Vertex, float Amount)> hits) =>
        Do(() => MeshAuthoring.PaintWeights(Character, attachment, bone, hits));

    /// <summary>손으로 칠한 가중치를 버리고 규칙으로 다시 계산해요.</summary>
    public void ResetWeights(string attachment) => Do(() => MeshAuthoring.ResetWeights(Character, attachment));

    // ───────────────────────── 동작 ─────────────────────────

    public const float KeyEpsilon = 1e-4f;

    private ChibiAnimation RequireAnimation(string name) =>
        Character.Animations.TryGetValue(name, out var a) ? a : throw new InvalidOperationException($"동작 '{name}' 이 없어요.");

    public void NewAnimation(string name, float duration = 2, bool loop = true) => Do(() =>
    {
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new InvalidOperationException("동작 이름은 파일 이름으로 쓸 수 있어야 해요.");
        if (Character.Animations.ContainsKey(name)) throw new InvalidOperationException($"동작 '{name}' 이 이미 있어요.");
        Character.Animations[name] = new ChibiAnimation { Name = name, Duration = duration, Loop = loop };
    });

    /// <summary>동작을 새 이름으로 그대로 베껴요.</summary>
    public void DuplicateAnimation(string source, string name) => Do(() =>
    {
        var a = RequireAnimation(source);
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new InvalidOperationException("동작 이름은 파일 이름으로 쓸 수 있어야 해요.");
        if (Character.Animations.Keys.Any(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"동작 '{name}' 이 이미 있어요.");
        var copy = ChibiAnimation.Parse(a.ToJson());
        copy.Name = name;
        Character.Animations[name] = copy;
    });

    /// <summary>
    /// 편집기에 든 공용 동작을 넣어요. 같은 이름(대소문자 무시)이 이미 있으면 overwrite 일 때만 바꿔요.
    /// 넣거나 바꾼 개수를 돌려줘요. 한 번에 되돌릴 수 있어요. (DESIGN.md 19장)
    /// </summary>
    public int AddStockMotions(bool overwrite = false)
    {
        var add = new List<ChibiAnimation>();
        foreach (string name in StockMotions.Names)
        {
            string? existing = Character.Animations.Keys.FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase));
            if (existing != null && !overwrite) continue;
            add.Add(StockMotions.Load(name));
        }
        if (add.Count == 0) return 0;
        Do(() =>
        {
            foreach (var a in add)
            {
                foreach (string old in Character.Animations.Keys.Where(k => string.Equals(k, a.Name, StringComparison.OrdinalIgnoreCase)).ToList())
                    Character.Animations.Remove(old);
                Character.Animations[a.Name] = a;
            }
        });
        return add.Count;
    }

    /// <summary>
    /// 공용 표정·손 가운데 이 캐릭터에 없는 값을 넣어요(그림 파일은 바로 images/ 에 생겨요). 넣을 것이 없으면 아무것도 안 바꿔요.
    /// (DESIGN.md 20장)
    /// </summary>
    public CommonParts.Result AddCommonParts()
    {
        var (missing, skipped) = CommonParts.Check(Character);
        if (missing == 0) return new CommonParts.Result(0, 0, skipped);
        CommonParts.Result? result = null;
        Do(() => result = CommonParts.Apply(Character, Folder));
        return result!;
    }

    public void DeleteAnimation(string name) => Do(() =>
    {
        RequireAnimation(name);
        Character.Animations.Remove(name);
    });

    /// <summary>동작 이름(= 파일 이름)을 바꿔요. 저장할 때 옛 이름의 파일은 지워져요.</summary>
    public void RenameAnimation(string oldName, string newName) => Do(() =>
    {
        var a = RequireAnimation(oldName);
        if (oldName == newName) return;
        if (newName.Length == 0 || newName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new InvalidOperationException("동작 이름은 파일 이름으로 쓸 수 있어야 해요.");
        if (Character.Animations.Keys.Any(k => string.Equals(k, newName, StringComparison.OrdinalIgnoreCase) && k != oldName))
            throw new InvalidOperationException($"동작 '{newName}' 이 이미 있어요.");
        Character.Animations.Remove(oldName);
        a.Name = newName;
        Character.Animations[newName] = a;
    });

    public void SetAnimationInfo(string name, float duration, bool loop) => Do(() =>
    {
        var a = RequireAnimation(name);
        if (duration <= 0) throw new InvalidOperationException("길이는 0 보다 커야 해요.");
        a.Duration = duration;
        a.Loop = loop;
    });

    public void SetCommonOff(string name, string motion, bool off) => Do(() =>
    {
        var a = RequireAnimation(name);
        a.CommonOff.Remove(motion);
        if (off) a.CommonOff.Add(motion);
    });

    /// <summary>시각 t 에 뼈 키를 넣어요(있으면 값을 바꿔요). curve 가 없으면 있던 곡선(새 키는 부드럽게).</summary>
    public void SetBoneKey(string animation, string bone, BoneProp prop, float t, float x, float y = 0, Curve? curve = null) => Do(() =>
    {
        var a = RequireAnimation(animation);
        RequireBone(bone);
        var track = a.FindBoneTrack(bone, prop);
        if (track == null)
        {
            track = new BoneTrack { Bone = bone, Prop = prop };
            a.Tracks.Add(track);
        }
        int i = track.Keys.FindIndex(k => Math.Abs(k.T - t) < KeyEpsilon);
        var key = new BoneKey { T = t, X = x, Y = y, Curve = curve ?? (i >= 0 ? track.Keys[i].Curve : Curve.Smooth) };
        if (i >= 0) track.Keys[i] = key;
        else
        {
            track.Keys.Add(key);
            track.Keys.Sort((p, q) => p.T.CompareTo(q.T));
        }
    });

    public void RemoveBoneKey(string animation, string bone, BoneProp prop, float t) => Do(() =>
    {
        var a = RequireAnimation(animation);
        var track = a.FindBoneTrack(bone, prop);
        if (track == null) return;
        track.Keys.RemoveAll(k => Math.Abs(k.T - t) < KeyEpsilon);
        if (track.Keys.Count == 0) a.Tracks.Remove(track);
    });

    public void SetSwapKey(string animation, string swap, float t, string value) => Do(() =>
    {
        var a = RequireAnimation(animation);
        if (!Character.Swaps.TryGetValue(swap, out var values) || !values.ContainsKey(value))
            throw new InvalidOperationException($"바꿔 끼우기 '{swap}={value}' 가 없어요.");
        var track = a.FindSwapTrack(swap);
        if (track == null)
        {
            track = new SwapTrack { Swap = swap };
            a.Tracks.Add(track);
        }
        int i = track.Keys.FindIndex(k => Math.Abs(k.T - t) < KeyEpsilon);
        var key = new SwapKey { T = t, Value = value };
        if (i >= 0) track.Keys[i] = key;
        else
        {
            track.Keys.Add(key);
            track.Keys.Sort((p, q) => p.T.CompareTo(q.T));
        }
    });

    public void RemoveSwapKey(string animation, string swap, float t) => Do(() =>
    {
        var a = RequireAnimation(animation);
        var track = a.FindSwapTrack(swap);
        if (track == null) return;
        track.Keys.RemoveAll(k => Math.Abs(k.T - t) < KeyEpsilon);
        if (track.Keys.Count == 0) a.Tracks.Remove(track);
    });

    /// <summary>시각 t 부터 칸의 그리는 순서를 바꿔요. value: default · front · back · above:칸.</summary>
    public void SetOrderKey(string animation, string slot, float t, string value) => Do(() =>
    {
        var a = RequireAnimation(animation);
        if (Character.SlotIndex(slot) < 0) throw new InvalidOperationException($"칸 '{slot}' 이 없어요.");
        if (!OrderTrack.IsValue(value)) throw new InvalidOperationException($"그리는 순서 값 '{value}' 를 몰라요.");
        if (value.StartsWith(OrderTrack.AbovePrefix))
        {
            string target = value[OrderTrack.AbovePrefix.Length..];
            if (target == slot || Character.SlotIndex(target) < 0) throw new InvalidOperationException($"칸 '{target}' 앞으로는 옮길 수 없어요.");
        }
        var track = a.FindOrderTrack(slot);
        if (track == null)
        {
            track = new OrderTrack { Slot = slot };
            a.Tracks.Add(track);
        }
        int i = track.Keys.FindIndex(k => Math.Abs(k.T - t) < KeyEpsilon);
        var key = new SwapKey { T = t, Value = value };
        if (i >= 0) track.Keys[i] = key;
        else
        {
            track.Keys.Add(key);
            track.Keys.Sort((p, q) => p.T.CompareTo(q.T));
        }
    });

    public void RemoveOrderKey(string animation, string slot, float t) => Do(() =>
    {
        var a = RequireAnimation(animation);
        var track = a.FindOrderTrack(slot);
        if (track == null) return;
        track.Keys.RemoveAll(k => Math.Abs(k.T - t) < KeyEpsilon);
        if (track.Keys.Count == 0) a.Tracks.Remove(track);
    });

    /// <summary>트랙(타임라인의 행)을 다른 트랙 앞으로 옮겨요. before 가 null 이면 맨 끝으로. 재생 결과는 같아요.</summary>
    public void MoveTrack(string animation, Track track, Track? before) => Do(() =>
    {
        var a = RequireAnimation(animation);
        if (!a.Tracks.Contains(track) || (before != null && !a.Tracks.Contains(before)))
            throw new InvalidOperationException("이 동작의 트랙이 아니에요.");
        if (track == before) return;
        a.Tracks.Remove(track);
        if (before == null) a.Tracks.Add(track);
        else a.Tracks.Insert(a.Tracks.IndexOf(before), track);
    });

    /// <summary>트랙의 키 하나를 다른 시각으로 옮겨요. 그 시각에 이미 키가 있으면 덮어써요.</summary>
    public void MoveKey(string animation, Track track, float fromT, float toT) => Do(() =>
    {
        var a = RequireAnimation(animation);
        if (!a.Tracks.Contains(track)) throw new InvalidOperationException("이 동작의 트랙이 아니에요.");
        toT = Math.Clamp(toT, 0, a.Duration);
        if (Math.Abs(fromT - toT) < KeyEpsilon) return;
        if (track is BoneTrack bt)
        {
            int i = bt.Keys.FindIndex(k => Math.Abs(k.T - fromT) < KeyEpsilon);
            if (i < 0) return;
            var key = bt.Keys[i];
            bt.Keys.RemoveAt(i);
            bt.Keys.RemoveAll(k => Math.Abs(k.T - toT) < KeyEpsilon);
            key.T = toT;
            bt.Keys.Add(key);
            bt.Keys.Sort((p, q) => p.T.CompareTo(q.T));
        }
        else if (track is StepTrack st)
        {
            int i = st.Keys.FindIndex(k => Math.Abs(k.T - fromT) < KeyEpsilon);
            if (i < 0) return;
            var key = st.Keys[i];
            st.Keys.RemoveAt(i);
            st.Keys.RemoveAll(k => Math.Abs(k.T - toT) < KeyEpsilon);
            key.T = toT;
            st.Keys.Add(key);
            st.Keys.Sort((p, q) => p.T.CompareTo(q.T));
        }
    });

    /// <summary>키 여러 개를 같은 만큼 옮겨요(되돌리기 한 번). 0초~길이 안에 머물게 막고, 옮긴 뒤의 키들을 돌려줘요.</summary>
    public List<KeyRef> MoveKeys(string animation, IReadOnlyCollection<KeyRef> keys, float delta)
    {
        var moved = new List<KeyRef>();
        if (keys.Count == 0) return moved;
        Do(() =>
        {
            var a = RequireAnimation(animation);
            float lo = -keys.Min(k => k.T), hi = Math.Max(lo, a.Duration - keys.Max(k => k.T));
            delta = Math.Clamp(delta, lo, hi);
            foreach (var group in keys.GroupBy(k => k.Track))
            {
                bool Moving(float t) => group.Any(k => Math.Abs(k.T - t) < KeyEpsilon);
                static float To(float t, float d) => MathF.Round(t + d, 3);
                if (group.Key.Find(a) is BoneTrack bt)
                {
                    var taken = bt.Keys.Where(k => Moving(k.T)).ToList();
                    bt.Keys.RemoveAll(k => Moving(k.T));
                    foreach (var k in taken)
                    {
                        var key = k;
                        key.T = To(k.T, delta);
                        bt.Keys.RemoveAll(o => Math.Abs(o.T - key.T) < KeyEpsilon);
                        bt.Keys.Add(key);
                        moved.Add(new KeyRef(group.Key, key.T));
                    }
                    bt.Keys.Sort((p, q) => p.T.CompareTo(q.T));
                }
                else if (group.Key.Find(a) is StepTrack st)
                {
                    var taken = st.Keys.Where(k => Moving(k.T)).ToList();
                    st.Keys.RemoveAll(k => Moving(k.T));
                    foreach (var k in taken)
                    {
                        var key = k;
                        key.T = To(k.T, delta);
                        st.Keys.RemoveAll(o => Math.Abs(o.T - key.T) < KeyEpsilon);
                        st.Keys.Add(key);
                        moved.Add(new KeyRef(group.Key, key.T));
                    }
                    st.Keys.Sort((p, q) => p.T.CompareTo(q.T));
                }
            }
        });
        return moved;
    }

    /// <summary>키 여러 개를 지워요(되돌리기 한 번).</summary>
    public void RemoveKeys(string animation, IReadOnlyCollection<KeyRef> keys)
    {
        if (keys.Count == 0) return;
        Do(() =>
        {
            var a = RequireAnimation(animation);
            foreach (var k in keys)
            {
                var track = k.Track.Find(a);
                if (track is BoneTrack bt)
                {
                    bt.Keys.RemoveAll(o => Math.Abs(o.T - k.T) < KeyEpsilon);
                    if (bt.Keys.Count == 0) a.Tracks.Remove(bt);
                }
                else if (track is StepTrack st)
                {
                    st.Keys.RemoveAll(o => Math.Abs(o.T - k.T) < KeyEpsilon);
                    if (st.Keys.Count == 0) a.Tracks.Remove(st);
                }
            }
        });
    }

    /// <summary>복사해 둔 키를 시각 at 부터 붙여요(되돌리기 한 번). 없는 뼈·묶음과 길이를 넘는 키는 건너뛰어요.</summary>
    public List<KeyRef> PasteKeys(string animation, IReadOnlyCollection<KeyClip> clips, float at)
    {
        var pasted = new List<KeyRef>();
        if (clips.Count == 0) return pasted;
        BeginChange();
        try
        {
            var a = RequireAnimation(animation);
            foreach (var clip in clips)
            {
                float t = MathF.Round(at + clip.Offset, 3);
                if (t < 0 || t > a.Duration + KeyEpsilon) continue;
                if (clip.Track.Order is { } slot)
                {
                    if (clip.SwapValue == null || Character.SlotIndex(slot) < 0) continue;
                    SetOrderKey(animation, slot, t, clip.SwapValue);
                }
                else if (clip.Track.Swap is { } swap)
                {
                    if (clip.SwapValue == null || !Character.Swaps.TryGetValue(swap, out var values) || !values.ContainsKey(clip.SwapValue)) continue;
                    SetSwapKey(animation, swap, t, clip.SwapValue);
                }
                else
                {
                    if (Character.BoneIndex(clip.Track.Bone!) < 0) continue;
                    SetBoneKey(animation, clip.Track.Bone!, clip.Track.Prop, t, clip.Bone.X, clip.Bone.Y, clip.Bone.Curve);
                }
                pasted.Add(new KeyRef(clip.Track, t));
            }
        }
        finally
        {
            EndChange();
        }
        return pasted;
    }

    /// <summary>캐릭터별 공통 동작 켜고 끄기·세기.</summary>
    public void SetCommon(string motion, bool enabled, float scale) => Do(() =>
        Character.Common[motion] = new CommonSetting { Enabled = enabled, Scale = scale });
}
