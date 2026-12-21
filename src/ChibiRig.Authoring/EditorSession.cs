using SkiaSharp;

namespace ChibiRig.Authoring;

public enum EditorMode { Setup, Animate }

public enum EditorTool { Rotate, Translate, Scale, Create, Weights }

/// <summary>손잡이의 어느 곳을 잡았나.</summary>
public enum HandlePart { None, AxisX, AxisY, Tip }

/// <summary>키 단추의 상태: 없음(초록) · 키 있음(빨강) · 바꿨는데 아직 키 안 넣음(주황).</summary>
public enum KeyState { None, Keyed, Changed }

[Flags]
public enum SessionChange
{
    Pose = 1,
    Selection = 2,
    Structure = 4,
    Time = 8,
    Mode = 16,
    All = 31,
}

/// <summary>트랙 하나를 이름으로 가리켜요(되돌리기를 해도 그대로 쓸 수 있게).</summary>
public readonly record struct TrackRef(string? Bone, BoneProp Prop, string? Swap, string? Order = null)
{
    public static TrackRef OfOrder(string slot) => new(null, default, null, slot);

    public static TrackRef OfBone(string bone, BoneProp prop) => new(bone, prop, null);
    public static TrackRef OfSwap(string swap) => new(null, default, swap);

    public static TrackRef? Of(Track t) => t switch
    {
        BoneTrack b => OfBone(b.Bone, b.Prop),
        SwapTrack s => OfSwap(s.Swap),
        OrderTrack o => OfOrder(o.Slot),
        _ => null,
    };

    public Track? Find(ChibiAnimation a) => Order != null ? a.FindOrderTrack(Order) : Swap != null ? a.FindSwapTrack(Swap) : a.FindBoneTrack(Bone!, Prop);
}

public readonly record struct KeyRef(TrackRef Track, float T);

/// <summary>복사해 둔 키 하나. Offset = 복사한 키들 중 맨 앞 키부터의 시간.</summary>
public sealed record KeyClip(TrackRef Track, float Offset, BoneKey Bone, string? SwapValue);

/// <summary>고른 뼈에 뜨는 손잡이. 자리·방향은 캐릭터 캔버스 좌표, 크기는 <see cref="EditorSession"/> 의 상수(화면 픽셀).</summary>
public sealed record HandleInfo(
    EditorTool Tool, float X, float Y, (float X, float Y) AxisX, (float X, float Y) AxisY, float Angle, (float X, float Y)? Tip);

/// <summary>
/// 화면 없이 돌아가는 "편집기의 상태와 조작". 모드·도구·고른 것·시각을 쥐고,
/// 캔버스 좌표로 받은 마우스 조작과 키 명령을 <see cref="EditorDocument"/> 조작으로 바꿔요. (DESIGN.md 12장)
/// </summary>
public sealed class EditorSession
{
    // 손잡이·판정 크기(화면 픽셀)
    public const float RingRadius = 44, AxisLength = 58, HandleSize = 9, TipRadius = 7;
    public const float ClickSlop = 4, BoneHitRadius = 10, BoneLineHit = 5;
    public const double TimeStep = 0.05;

    private readonly Dictionary<string, BonePose> _test = [];
    private readonly Dictionary<(string Bone, BoneProp Prop), (float X, float Y)> _pending = [];
    private readonly Dictionary<string, string> _pendingSwaps = [];
    private readonly Dictionary<string, string> _swapPreview = [];
    private readonly HashSet<KeyRef> _keys = [];
    private readonly Dictionary<SKImage, MeshAuthoring.AlphaMask> _masks = [];
    private List<KeyClip> _clipboard = [];
    private HashSet<string> _knownAnimations = [];

    public EditorDocument Doc { get; }
    public CommonMotions? Common { get; }
    public ChibiCharacter Character => Doc.Character;

    public EditorMode Mode { get; private set; } = EditorMode.Setup;
    public EditorTool Tool { get; private set; } = EditorTool.Rotate;
    public string? Bone { get; private set; }
    public string? Slot { get; private set; }
    public string? AnimationName { get; private set; }
    public double Time { get; private set; }
    /// <summary>공통 동작이 쓰는 시각. 재생하는 동안 동작이 되감겨도 계속 흘러요.</summary>
    public double CommonClock { get; private set; }
    public bool Playing { get; private set; }
    public bool AutoKey { get; set; } = true;
    public bool ShowCommon { get; set; } = true;
    /// <summary>미리보기의 깜빡임 방식. 앱이 고르는 값이라 캐릭터에는 저장하지 않아요. (DESIGN.md 21-3)</summary>
    public BlinkStyle BlinkStyle { get; set; } = BlinkStyle.LidAndImage;
    public bool ShowBones { get; set; } = true;
    /// <summary>화면 1픽셀이 캔버스 좌표로 얼마인가(확대하면 작아져요). 손잡이·판정 크기에 써요.</summary>
    public float PixelSize { get; set; } = 1;

    public HashSet<string> HiddenBones { get; } = [];
    public HashSet<string> HiddenSlots { get; } = [];
    public IReadOnlyCollection<KeyRef> SelectedKeys => _keys;
    public bool HasClipboard => _clipboard.Count > 0;
    public bool HasTestPose => _test.Count > 0;
    /// <summary>끄는 중인가(끄는 동안에는 화면이 가벼운 것만 다시 그려요).</summary>
    public bool Dragging => _dragging || _created != null || _painting;

    /// <summary>가중치 붓: 반지름(캔버스 픽셀)과 한 번 지나갈 때 더하는 양(0~1).</summary>
    public float BrushRadius { get; set; } = 40;
    public float BrushStrength { get; set; } = 0.3f;

    public event Action<SessionChange>? Changed;

    public EditorSession(EditorDocument doc, CommonMotions? common = null)
    {
        Doc = doc;
        Common = common;
        AnimationName = doc.Character.Animations.Keys.Order(StringComparer.Ordinal).FirstOrDefault();
        _knownAnimations = [.. doc.Character.Animations.Keys];
        doc.Changed += OnDocChanged;
    }

    private void Raise(SessionChange what) => Changed?.Invoke(what);

    private void OnDocChanged()
    {
        var c = Character;
        if (Bone != null && c.BoneIndex(Bone) < 0) Bone = null;
        if (Slot != null && c.SlotIndex(Slot) < 0) Slot = null;
        if (AnimationName == null || !c.Animations.ContainsKey(AnimationName))
        {
            // 이름만 바뀐 동작이면(전에 없던 이름이 하나 생김) 그것을 따라가요.
            var added = c.Animations.Keys.Where(k => !_knownAnimations.Contains(k)).ToList();
            AnimationName = added.Count == 1 && AnimationName != null ? added[0] : c.Animations.Keys.Order(StringComparer.Ordinal).FirstOrDefault();
        }
        _knownAnimations = [.. c.Animations.Keys];
        foreach (string b in _test.Keys.Where(b => c.BoneIndex(b) < 0).ToList()) _test.Remove(b);
        foreach (var k in _pending.Keys.Where(k => c.BoneIndex(k.Bone) < 0).ToList()) _pending.Remove(k);
        var a = Animation;
        _keys.RemoveWhere(k => a == null || !HasKey(a, k));
        Raise(Dragging ? SessionChange.Pose : SessionChange.All);
    }

    private static bool HasKey(ChibiAnimation a, KeyRef k) => k.Track.Find(a) switch
    {
        BoneTrack b => b.Keys.Any(o => Math.Abs(o.T - k.T) < EditorDocument.KeyEpsilon),
        StepTrack s => s.Keys.Any(o => Math.Abs(o.T - k.T) < EditorDocument.KeyEpsilon),
        _ => false,
    };

    // ───────────────────────── 모드·도구·고르기 ─────────────────────────

    public ChibiAnimation? Animation =>
        AnimationName != null && Character.Animations.TryGetValue(AnimationName, out var a) ? a : null;

    public void SetMode(EditorMode mode)
    {
        if (Mode == mode) return;
        Mode = mode;
        Playing = false;
        _pending.Clear();
        _pendingSwaps.Clear();
        if (mode == EditorMode.Animate && Tool is EditorTool.Create or EditorTool.Weights) Tool = EditorTool.Rotate;
        Raise(SessionChange.All);
    }

    public void SetTool(EditorTool tool)
    {
        if (tool is EditorTool.Create or EditorTool.Weights && Mode != EditorMode.Setup) return;
        if (Tool == tool) return;
        Tool = tool;
        Raise(SessionChange.Mode | SessionChange.Pose);
    }

    /// <summary>뼈를 골라요. 고른 그림은 풀려요.</summary>
    public void SelectBone(string? bone)
    {
        if (bone != null && Character.BoneIndex(bone) < 0) bone = null;
        bool keepSlot = Painting; // 가중치 도구에서는 칠할 메시(그림)를 그대로 두고 뼈만 바꿔요
        if (Bone == bone && (Slot == null || keepSlot)) return;
        Bone = bone;
        if (!keepSlot) Slot = null;
        Raise(SessionChange.Selection | SessionChange.Pose);
    }

    /// <summary>그림(칸)을 골라요. 그 그림이 붙은 뼈도 같이 골라져요.</summary>
    public void SelectSlot(string? slot)
    {
        if (slot != null && Character.SlotIndex(slot) < 0) slot = null;
        if (slot == null)
        {
            if (Slot == null) return;
            Slot = null;
        }
        else
        {
            Slot = slot;
            if (!Painting || Bone == null) Bone = BoneOfSlot(slot);
        }
        Raise(SessionChange.Selection | SessionChange.Pose);
    }

    public void ClearSelection()
    {
        if (Bone == null && Slot == null) return;
        Bone = null;
        Slot = null;
        Raise(SessionChange.Selection | SessionChange.Pose);
    }

    public void SelectAnimation(string? name)
    {
        AnimationName = name != null && Character.Animations.ContainsKey(name) ? name : null;
        Time = 0;
        CommonClock = 0;
        Playing = false;
        _pending.Clear();
        _pendingSwaps.Clear();
        _keys.Clear();
        Raise(SessionChange.All);
    }

    public void ToggleBoneHidden(string bone)
    {
        if (!HiddenBones.Remove(bone)) HiddenBones.Add(bone);
        Raise(SessionChange.Structure | SessionChange.Pose);
    }

    public void ToggleSlotHidden(string slot)
    {
        if (!HiddenSlots.Remove(slot)) HiddenSlots.Add(slot);
        Raise(SessionChange.Structure | SessionChange.Pose);
    }

    /// <summary>칸에 지금 보이는 그림 이름(숨긴 것도 쳐요).</summary>
    public string? ShownAttachment(string slot)
    {
        int i = Character.SlotIndex(slot);
        return i < 0 ? null : CurrentPose().SlotAttachments[i];
    }

    private static string? BoneOfAttachment(Attachment a) =>
        a.Type == Attachment.Mesh ? MeshAuthoring.ReadGen(a).Parent : a.Bone;

    /// <summary>트리에서 칸이 달릴 뼈: 처음 그림의 뼈, 빈 칸이면 바꿔 끼울 수 있는 첫 그림의 뼈, 그것도 없으면 뿌리.</summary>
    public string BoneOfSlot(string slot)
    {
        var c = Character;
        int si = c.SlotIndex(slot);
        string? name = si >= 0 ? c.Slots[si].Attachment : null;
        name ??= c.Swaps.Values.SelectMany(v => v.Values)
            .Select(map => map.GetValueOrDefault(slot)).FirstOrDefault(n => n != null);
        if (name != null && c.Attachments.TryGetValue(name, out var a) && BoneOfAttachment(a) is { } bone && c.BoneIndex(bone) >= 0)
            return bone;
        return c.Bones[0].Name;
    }

    // ───────────────────────── 자세 ─────────────────────────

    /// <summary>설정 모드에서 시험 자세를 보여 주는 중인가(이동·뼈 만들기 도구일 때는 기본 자세).</summary>
    public bool TestPoseShown => Mode == EditorMode.Setup && Tool is EditorTool.Rotate or EditorTool.Scale;

    private float KeyT => MathF.Round((float)Time, 3);

    private static (float X, float Y) Default(BoneProp prop) => prop == BoneProp.Scale ? (1f, 1f) : (0f, 0f);

    private (float X, float Y) Sampled(string bone, BoneProp prop) =>
        Animation?.FindBoneTrack(bone, prop) is { Keys.Count: > 0 } t ? t.Sample(KeyT) : Default(prop);

    /// <summary>지금 화면에 보일 자세(숨긴 그림은 빼지 않은 것).</summary>
    public ChibiPose CurrentPose()
    {
        var c = Character;
        if (Mode == EditorMode.Setup)
        {
            var setup = ChibiPose.Setup(c);
            foreach (var (swap, value) in _swapPreview.OrderBy(kv => kv.Key.Contains('.'))) // 파츠 묶음은 나중에
            {
                if (!c.Swaps.TryGetValue(swap, out var values) || !values.TryGetValue(value, out var map)) continue;
                foreach (var (slot, attachment) in map)
                    if (c.SlotIndex(slot) is >= 0 and var si) setup.SlotAttachments[si] = attachment;
            }
            if (TestPoseShown)
                foreach (var (bone, value) in _test)
                    if (c.BoneIndex(bone) is >= 0 and var bi) setup.Bones[bi] = value;
            return setup;
        }

        var player = new ChibiPlayer(c, Common) { CommonEnabled = ShowCommon, BlinkStyle = BlinkStyle };
        if (Animation is { } anim) player.Play(anim);
        player.Seek(CommonClock, Time);
        foreach (var (swap, value) in _pendingSwaps)
            if (c.Swaps.TryGetValue(swap, out var values) && values.ContainsKey(value)) player.SetSwap(swap, value);
        var pose = player.ComputePose();
        foreach (var ((bone, prop), v) in _pending)
        {
            int bi = c.BoneIndex(bone);
            if (bi < 0) continue;
            var (bx, by) = Sampled(bone, prop);
            ref var bp = ref pose.Bones[bi];
            switch (prop)
            {
                case BoneProp.Rotate: bp.Rotate += v.X - bx; break;
                case BoneProp.Translate: bp.Tx += v.X - bx; bp.Ty += v.Y - by; break;
                default:
                    if (bx != 0) bp.Sx *= v.X / bx;
                    if (by != 0) bp.Sy *= v.Y / by;
                    break;
            }
        }
        return pose;
    }

    /// <summary>캔버스에 그릴 자세: 숨긴 그림을 뺀 것.</summary>
    public ChibiPose DrawPose()
    {
        var pose = CurrentPose();
        var c = Character;
        foreach (string slot in HiddenSlots)
            if (c.SlotIndex(slot) is >= 0 and var si) pose.SlotAttachments[si] = null;
        return pose;
    }

    /// <summary>가중치 도구를 쓰는 중인가.</summary>
    public bool Painting => Mode == EditorMode.Setup && Tool == EditorTool.Weights;

    /// <summary>가중치를 칠할 메시: 고른 그림(칸)에 지금 보이는 그림이 메시일 때 그 이름.</summary>
    public string? PaintTarget =>
        Slot != null && ShownAttachment(Slot) is { } att && Character.Attachments.TryGetValue(att, out var a) && a.Type == Attachment.Mesh ? att : null;

    public void ClearTestPose()
    {
        if (_test.Count == 0) return;
        _test.Clear();
        Raise(SessionChange.Pose);
    }

    // ───────────────────────── 값과 키 ─────────────────────────

    /// <summary>
    /// 도구 막대에 보이는 값. 설정 모드: 회전·크기 = 시험 자세, 이동 = 기준점. 애니메이트 모드: 지금 시각의 값.
    /// </summary>
    public (float X, float Y) Value(string bone, BoneProp prop)
    {
        if (Mode == EditorMode.Setup)
        {
            int bi = Character.BoneIndex(bone);
            if (bi < 0) return Default(prop);
            var b = Character.Bones[bi];
            var t = _test.GetValueOrDefault(bone, BonePose.Identity);
            return prop switch
            {
                BoneProp.Rotate => (t.Rotate, 0),
                BoneProp.Translate => (b.PivotX, b.PivotY),
                _ => (t.Sx, t.Sy),
            };
        }
        return _pending.TryGetValue((bone, prop), out var v) ? v : Sampled(bone, prop);
    }

    public void SetValue(string bone, BoneProp prop, float x, float y = 0)
    {
        if (Character.BoneIndex(bone) < 0) return;
        if (Mode == EditorMode.Setup)
        {
            if (prop == BoneProp.Translate)
            {
                Doc.MoveBone(bone, x, y);
                return;
            }
            var t = _test.GetValueOrDefault(bone, BonePose.Identity);
            if (prop == BoneProp.Rotate) t.Rotate = x;
            else (t.Sx, t.Sy) = (x, y);
            _test[bone] = t;
            Raise(SessionChange.Pose);
            return;
        }
        if (AnimationName == null || Animation == null) return;
        if (AutoKey)
        {
            _pending.Remove((bone, prop));
            Doc.SetBoneKey(AnimationName, bone, prop, KeyT, x, y);
        }
        else
        {
            _pending[(bone, prop)] = (x, y);
            Raise(SessionChange.Pose);
        }
    }

    public KeyState KeyStateOf(string bone, BoneProp prop)
    {
        if (_pending.ContainsKey((bone, prop))) return KeyState.Changed;
        return Animation != null && HasKey(Animation, new KeyRef(TrackRef.OfBone(bone, prop), KeyT)) ? KeyState.Keyed : KeyState.None;
    }

    /// <summary>키 단추: 키가 없거나 주황이면 지금 값으로 키를 넣고, 빨강이면 그 키를 지워요.</summary>
    public void ToggleKey(string bone, BoneProp prop)
    {
        if (Mode != EditorMode.Animate || AnimationName == null || Animation == null) return;
        var state = KeyStateOf(bone, prop);
        if (state == KeyState.Keyed)
        {
            Doc.RemoveBoneKey(AnimationName, bone, prop, KeyT);
            return;
        }
        var v = Value(bone, prop);
        _pending.Remove((bone, prop));
        Doc.SetBoneKey(AnimationName, bone, prop, KeyT, v.X, v.Y);
    }

    /// <summary>K: 고른 뼈의 주황 값을 모두 키로. 주황이 없으면 지금 도구의 값을 키로.</summary>
    public void KeySelected()
    {
        if (Mode != EditorMode.Animate || Bone == null || AnimationName == null || Animation == null) return;
        string bone = Bone;
        var props = _pending.Keys.Where(k => k.Bone == bone).Select(k => k.Prop).ToList();
        if (props.Count == 0) props.Add(ToolProp);
        Doc.BeginChange();
        try
        {
            foreach (var prop in props)
            {
                var v = Value(bone, prop);
                _pending.Remove((bone, prop));
                Doc.SetBoneKey(AnimationName, bone, prop, KeyT, v.X, v.Y);
            }
        }
        finally
        {
            Doc.EndChange();
        }
    }

    private BoneProp ToolProp => Tool switch
    {
        EditorTool.Translate => BoneProp.Translate,
        EditorTool.Scale => BoneProp.Scale,
        _ => BoneProp.Rotate,
    };

    /// <summary>바꿔 끼우기 묶음의 지금 값. 설정 모드는 미리 보기 값.</summary>
    public string? SwapValue(string swap)
    {
        if (Mode == EditorMode.Setup) return _swapPreview.GetValueOrDefault(swap);
        return _pendingSwaps.TryGetValue(swap, out string? v) ? v : Animation?.FindSwapTrack(swap)?.Sample(KeyT);
    }

    public void SetSwap(string swap, string value)
    {
        if (!Character.Swaps.TryGetValue(swap, out var values) || !values.ContainsKey(value)) return;
        if (Mode == EditorMode.Setup)
        {
            _swapPreview[swap] = value;
            Raise(SessionChange.Pose | SessionChange.Selection);
            return;
        }
        if (AnimationName == null || Animation == null) return;
        if (AutoKey)
        {
            _pendingSwaps.Remove(swap);
            Doc.SetSwapKey(AnimationName, swap, KeyT, value);
        }
        else
        {
            _pendingSwaps[swap] = value;
            Raise(SessionChange.Pose | SessionChange.Selection);
        }
    }

    public KeyState SwapKeyState(string swap)
    {
        if (_pendingSwaps.ContainsKey(swap)) return KeyState.Changed;
        return Animation != null && HasKey(Animation, new KeyRef(TrackRef.OfSwap(swap), KeyT)) ? KeyState.Keyed : KeyState.None;
    }

    public void ToggleSwapKey(string swap)
    {
        if (Mode != EditorMode.Animate || AnimationName == null || Animation == null) return;
        if (SwapKeyState(swap) == KeyState.Keyed)
        {
            Doc.RemoveSwapKey(AnimationName, swap, KeyT);
            return;
        }
        string? value = SwapValue(swap) ?? Character.Swaps.GetValueOrDefault(swap)?.Keys.FirstOrDefault();
        if (value == null) return;
        _pendingSwaps.Remove(swap);
        Doc.SetSwapKey(AnimationName, swap, KeyT, value);
    }

    // ───────────────────────── 시각·재생 ─────────────────────────

    public void SetTime(double t)
    {
        double max = Animation?.Duration ?? 0;
        Time = Math.Clamp(t, 0, max);
        if (!Playing) CommonClock = Time;
        _pending.Clear();
        _pendingSwaps.Clear();
        Raise(SessionChange.Time | SessionChange.Pose);
    }

    public void StepTime(int steps) => Scrub(Math.Round(Time / TimeStep) * TimeStep + steps * TimeStep);

    /// <summary>사람이 시각을 옮김(재생을 멈춰요).</summary>
    public void Scrub(double t)
    {
        Playing = false;
        SetTime(t);
    }

    public void TogglePlay()
    {
        if (Animation is not { } a) return;
        Playing = !Playing;
        if (Playing)
        {
            _pending.Clear();
            _pendingSwaps.Clear();
            if (!a.Loop && Time >= a.Duration) Time = 0;
        }
        Raise(SessionChange.Time | SessionChange.Pose | SessionChange.Selection);
    }

    /// <summary>재생 중이면 시각을 흘려요. 화면이 프레임마다 불러요.</summary>
    public bool Advance(double dt)
    {
        if (!Playing || Animation is not { } a) return false;
        Time += dt;
        CommonClock += dt;
        bool ended = false;
        if (Time >= a.Duration)
        {
            if (a.Loop) Time %= a.Duration;
            else
            {
                Time = a.Duration;
                Playing = false;
                ended = true;
            }
        }
        Raise(ended ? SessionChange.Time | SessionChange.Pose | SessionChange.Selection : SessionChange.Time | SessionChange.Pose);
        return true;
    }

    private IEnumerable<float> AllKeyTimes() =>
        Animation?.Tracks.SelectMany(t => t switch
        {
            BoneTrack b => b.Keys.Select(k => k.T),
            StepTrack s => s.Keys.Select(k => k.T),
            _ => [],
        }) ?? [];

    /// <summary>앞(-1)·뒤(+1) 키의 시각으로 가요.</summary>
    public void JumpKey(int direction)
    {
        float now = KeyT;
        var times = AllKeyTimes().ToList();
        float? target = direction > 0
            ? times.Where(t => t > now + EditorDocument.KeyEpsilon).Cast<float?>().Min()
            : times.Where(t => t < now - EditorDocument.KeyEpsilon).Cast<float?>().Max();
        if (target is { } to) Scrub(to);
    }

    // ───────────────────────── 타임라인의 키 ─────────────────────────

    /// <summary>타임라인의 행(키가 있는 트랙)들.</summary>
    public List<TrackRef> Rows() =>
        Animation?.Tracks.Select(TrackRef.Of).Where(r => r != null).Select(r => r!.Value).ToList() ?? [];

    public static IEnumerable<float> KeyTimes(Track? t) => t switch
    {
        BoneTrack b => b.Keys.Select(k => k.T),
        StepTrack s => s.Keys.Select(k => k.T),
        _ => [],
    };

    /// <summary>키 고르기. add = Ctrl(더하거나 빼기). 하나만 고르면 그 키의 뼈가 고른 뼈가 돼요.</summary>
    public void SelectKey(KeyRef key, bool add = false)
    {
        if (add)
        {
            if (!_keys.Remove(key)) _keys.Add(key);
        }
        else
        {
            _keys.Clear();
            _keys.Add(key);
            if (key.Track.Bone is { } bone && Character.BoneIndex(bone) >= 0)
            {
                Bone = bone;
                Slot = null;
            }
        }
        Raise(SessionChange.Selection | SessionChange.Pose);
    }

    /// <summary>행 이름을 누름: 뼈 행이면 그 뼈를, 그리는 순서 행이면 그 그림을 골라요.</summary>
    public void SelectRow(TrackRef row)
    {
        if (row.Bone != null) SelectBone(row.Bone);
        else if (row.Order != null) SelectSlot(row.Order);
    }

    /// <summary>행을 to 번째 행 자리로 옮겨요(to = 행 개수면 맨 아래).</summary>
    public void MoveRow(TrackRef row, int to)
    {
        if (AnimationName == null || Animation is not { } a) return;
        var rows = Rows();
        int from = rows.IndexOf(row);
        if (from < 0) return;
        to = Math.Clamp(to, 0, rows.Count);
        if (to == from || to == from + 1) return;
        var track = row.Find(a);
        var before = to < rows.Count ? rows[to].Find(a) : null;
        if (track != null) Doc.MoveTrack(AnimationName, track, before);
    }

    /// <summary>행의 시각 t 에 키를 넣어요(값은 그 시각에 보이던 값). 넣은 키가 골라지고 시각도 거기로 가요.</summary>
    public void AddKeyAt(TrackRef row, double t)
    {
        if (Mode != EditorMode.Animate || AnimationName == null || Animation is not { } a) return;
        float kt = MathF.Round((float)Math.Clamp(t, 0, a.Duration), 3);
        var key = new KeyRef(row, kt);
        if (!HasKey(a, key))
        {
            switch (row.Find(a))
            {
                case BoneTrack bt:
                    var (x, y) = bt.Sample(kt);
                    var curve = bt.Keys.LastOrDefault(k => k.T <= kt, bt.Keys[0]).Curve;
                    Doc.SetBoneKey(AnimationName, bt.Bone, bt.Prop, kt, x, y, curve);
                    break;
                case SwapTrack st when st.Sample(kt) is { } v:
                    Doc.SetSwapKey(AnimationName, st.Swap, kt, v);
                    break;
                case OrderTrack ot:
                    Doc.SetOrderKey(AnimationName, ot.Slot, kt, ot.Sample(kt) ?? OrderTrack.Default);
                    break;
                default:
                    return;
            }
        }
        Scrub(kt);
        SelectKey(key);
    }

    // ───────────────────────── 좌우 뒤집기 ─────────────────────────

    /// <summary>
    /// 뼈와 자식 뼈에 붙은 그림(조각)이 기본 자세에서 기운 각도(도). 기준점을 지나는 축으로 접었을 때
    /// 그림이 가장 많이 겹치는 각도예요. 뒤집을 때 회전에 이 각도의 두 배를 더하면 팔다리가 제자리에 있어요.
    /// </summary>
    public float RestLean(string bone)
    {
        var c = Character;
        int bi = c.BoneIndex(bone);
        if (bi < 0) return 0;
        var bones = new HashSet<string> { bone };
        foreach (var b in c.Bones)
            if (b.Parent != null && bones.Contains(b.Parent)) bones.Add(b.Name);
        float px = c.Bones[bi].PivotX, py = c.Bones[bi].PivotY;
        // 불투명한 픽셀을 2px 격자로 모아요(기준점에서 잰 자리)
        const int Cell = 2;
        var cells = new HashSet<(int, int)>();
        double sx = 0, sy = 0;
        foreach (var slot in c.Slots)
        {
            if (slot.Attachment == null || !c.Attachments.TryGetValue(slot.Attachment, out var a)) continue;
            if (a.Type != Attachment.Region || a.Bone == null || !bones.Contains(a.Bone) || a.Texture == null) continue;
            if (!_masks.TryGetValue(a.Texture, out var mask)) _masks[a.Texture] = mask = MeshAuthoring.AlphaMask.From(a.Texture);
            for (int y = 0; y < mask.Height; y += Cell)
                for (int x = 0; x < mask.Width; x += Cell)
                {
                    if (!mask.Opaque(x, y)) continue;
                    float qx = a.Rect.X + ((a.Flip ? mask.Width - 1 - x : x) + 0.5f) * a.Rect.W / mask.Width - px, qy = a.Rect.Y + (y + 0.5f) * a.Rect.H / mask.Height - py;
                    if (cells.Add(((int)MathF.Floor(qx / Cell), (int)MathF.Floor(qy / Cell)))) { sx += qx; sy += qy; }
                }
        }
        if (cells.Count == 0) return 0;
        // 무게중심 쪽에서 시작해 둘레 ±20° 를 1° 씩 훑어요
        double start = Math.Atan2(-sx, sy) * 180 / Math.PI;
        float best = (float)start;
        int bestHits = -1;
        for (int k = -20; k <= 20; k++)
        {
            float lean = (float)Math.Round(start) + k;
            var m = Affine2.Rotation(lean) * Affine2.Scaling(-1, 1) * Affine2.Rotation(-lean);
            int hits = 0;
            foreach (var (cx, cy) in cells)
            {
                var (mx, my) = m.Apply((cx + 0.5f) * Cell, (cy + 0.5f) * Cell);
                if (cells.Contains(((int)MathF.Floor(mx / Cell), (int)MathF.Floor(my / Cell)))) hits++;
            }
            if (hits > bestHits || (hits == bestHits && Math.Abs(lean - start) < Math.Abs(best - start))) (best, bestHits) = (lean, hits);
        }
        return best;
    }

    /// <summary>지금 시각에 뼈가 좌우로 뒤집혀 있나(크기 X 가 음수).</summary>
    public bool IsFlipped(string bone) => Value(bone, BoneProp.Scale).X < 0;

    /// <summary>
    /// 지금 시각부터 뼈를 좌우로 뒤집어요(이미 뒤집혀 있으면 되돌려요). 크기 키(계단)와, 팔다리가 제자리에 있게 보정한 회전 키를 넣어요.
    /// 뒤집기 전 자세는 그대로 두려고 앞쪽에 지키는 키를 넣어요. 되돌리기 한 번.
    /// </summary>
    public void ToggleFlip(string bone)
    {
        if (Mode != EditorMode.Animate || AnimationName == null || Animation is not { } a || Character.BoneIndex(bone) < 0) return;
        string an = AnimationName;
        float t = KeyT;
        var scale = Value(bone, BoneProp.Scale);
        var rot = Value(bone, BoneProp.Rotate);
        float lean = RestLean(bone);
        float delta = (scale.X >= 0 ? 2 : -2) * lean;
        float newRot = MathF.Round(rot.X + delta, 2);
        _pending.Remove((bone, BoneProp.Scale));
        _pending.Remove((bone, BoneProp.Rotate));
        Doc.BeginChange();
        try
        {
            if (t > 0)
            {
                // 뒤집기 전 구간이 그대로 보이게 지키는 키
                var st = a.FindBoneTrack(bone, BoneProp.Scale);
                if (st == null || st.Keys.Count == 0 || st.Keys[0].T > 0) Doc.SetBoneKey(an, bone, BoneProp.Scale, 0, scale.X, scale.Y, Curve.Step);
                st = a.FindBoneTrack(bone, BoneProp.Scale)!;
                var prev = st.Keys.Last(k => k.T < t);
                Doc.SetBoneKey(an, bone, BoneProp.Scale, prev.T, prev.X, prev.Y, Curve.Step);
                var rt = a.FindBoneTrack(bone, BoneProp.Rotate);
                if (rt == null || rt.Keys.Count == 0 || rt.Keys[0].T > 0) Doc.SetBoneKey(an, bone, BoneProp.Rotate, 0, rot.X);
                float before = MathF.Round(t - 0.001f, 3);
                float held = a.FindBoneTrack(bone, BoneProp.Rotate)!.Sample(before).X;
                Doc.SetBoneKey(an, bone, BoneProp.Rotate, before, held, 0, Curve.Step);
            }
            // 뒤의 회전 키도 같은 만큼 옮겨요(다음에 뒤집기가 바뀌는 곳 앞까지). 안 그러면 뒤로 갈수록 팔다리가 딴 데로 가요.
            float until = a.FindBoneTrack(bone, BoneProp.Scale)?.Keys.Where(k => k.T > t + EditorDocument.KeyEpsilon).Select(k => (float?)k.T).FirstOrDefault() ?? float.MaxValue;
            foreach (var k in a.FindBoneTrack(bone, BoneProp.Rotate)?.Keys.Where(k => k.T > t + EditorDocument.KeyEpsilon && k.T < until - 0.0015f).ToList() ?? [])
                Doc.SetBoneKey(an, bone, BoneProp.Rotate, k.T, MathF.Round(k.X + delta, 2), 0, k.Curve);
            Doc.SetBoneKey(an, bone, BoneProp.Scale, t, -scale.X, scale.Y, Curve.Step);
            Doc.SetBoneKey(an, bone, BoneProp.Rotate, t, newRot);
        }
        finally
        {
            Doc.EndChange();
        }
    }

    // ───────────────────────── 그림 더하기 ─────────────────────────

    /// <summary>"그림 더하기"가 바꿀 칸: 묶음의 칸이 하나면 그 칸, 여럿이면 고른 그림의 칸(묶음에 없으면 null).</summary>
    public string? AddImageSlot(string swap)
    {
        var slots = EditorDocument.SwapSlots(Character, swap);
        if (slots.Count == 0) return Character.SlotIndex(swap) >= 0 ? swap : null; // 묶음이 아직 없는 칸
        if (slots.Count == 1) return slots[0];
        return Slot != null && slots.Contains(Slot) ? Slot : null;
    }

    /// <summary>
    /// 묶음에 새 값(그림 파일)을 더해요. 애니메이트 모드에서는 지금 시각에 그 값의 키도 넣고(되돌리기 한 번),
    /// 설정 모드에서는 그 값을 미리 보기로 골라요.
    /// </summary>
    public void AddImage(string swap, string value, string file)
    {
        string slot = AddImageSlot(swap) ?? throw new InvalidOperationException("바꿀 그림을 캔버스에서 먼저 골라요.");
        var c = Character;
        var pose = CurrentPose();
        var shown = EditorDocument.SwapSlots(c, swap).Append(slot).Distinct().Where(s => c.SlotIndex(s) >= 0)
            .ToDictionary(s => s, s => pose.SlotAttachments[c.SlotIndex(s)]);
        bool key = Mode == EditorMode.Animate && AnimationName != null && Animation != null;
        Doc.BeginChange();
        try
        {
            Doc.AddSwapValue(swap, value, slot, file, shown);
            if (key)
            {
                _pendingSwaps.Remove(swap);
                Doc.SetSwapKey(AnimationName!, swap, KeyT, value);
            }
        }
        finally
        {
            Doc.EndChange();
        }
        if (!key)
        {
            _swapPreview[swap] = value;
            Raise(SessionChange.Pose | SessionChange.Selection);
        }
    }

    // ───────────────────────── 그리는 순서 ─────────────────────────

    /// <summary>칸의 지금 시각 순서 값(키가 없으면 default).</summary>
    public string OrderValue(string slot) => Animation?.FindOrderTrack(slot)?.Sample(KeyT) ?? OrderTrack.Default;

    public KeyState OrderKeyState(string slot) =>
        Animation != null && HasKey(Animation, new KeyRef(TrackRef.OfOrder(slot), KeyT)) ? KeyState.Keyed : KeyState.None;

    /// <summary>지금 시각에 순서 키를 넣어요(자동 키와 상관없이 바로).</summary>
    public void SetOrder(string slot, string value)
    {
        if (Mode != EditorMode.Animate || AnimationName == null || Animation == null) return;
        Doc.SetOrderKey(AnimationName, slot, KeyT, value);
    }

    public void ToggleOrderKey(string slot)
    {
        if (Mode != EditorMode.Animate || AnimationName == null || Animation == null) return;
        if (OrderKeyState(slot) == KeyState.Keyed) Doc.RemoveOrderKey(AnimationName, slot, KeyT);
        else Doc.SetOrderKey(AnimationName, slot, KeyT, OrderValue(slot));
    }

    /// <summary>뼈와 그 자식 뼈들에 붙은, 지금 보이는 그림의 칸들.</summary>
    public List<string> SlotsUnder(string bone)
    {
        var c = Character;
        var bones = new HashSet<string> { bone };
        foreach (var b in c.Bones)
            if (b.Parent != null && bones.Contains(b.Parent)) bones.Add(b.Name);
        var pose = CurrentPose();
        var result = new List<string>();
        for (int i = 0; i < c.Slots.Count; i++)
            if (pose.SlotAttachments[i] != null && bones.Contains(BoneOfSlot(c.Slots[i].Name))) result.Add(c.Slots[i].Name);
        return result;
    }

    /// <summary>뼈와 자식 뼈의 그림 모두에 지금 시각의 순서 키를 넣어요(되돌리기 한 번).</summary>
    public void SetOrderUnder(string bone, string value)
    {
        if (Mode != EditorMode.Animate || AnimationName == null || Animation is not { } a) return;
        Doc.BeginChange();
        try
        {
            foreach (string slot in SlotsUnder(bone))
            {
                // 원래 자리로 돌릴 때, 순서를 바꾼 적이 없는 칸에는 키를 만들지 않아요.
                if (value == OrderTrack.Default && a.FindOrderTrack(slot) == null) continue;
                Doc.SetOrderKey(AnimationName, slot, KeyT, value);
            }
        }
        finally
        {
            Doc.EndChange();
        }
    }

    /// <summary>지금 그려지는 순서(앞 → 뒤)의 칸 이름. 설정 모드는 캐릭터의 칸 순서, 애니메이트 모드는 지금 시각의 순서 키까지 넣은 것.</summary>
    public List<string> OrderList()
    {
        var c = Character;
        var pose = ChibiPose.Setup(c);
        if (Mode == EditorMode.Animate && Animation != null)
        {
            var moves = new Dictionary<int, string>();
            for (int i = 0; i < c.Slots.Count; i++)
            {
                string v = OrderValue(c.Slots[i].Name);
                if (v != OrderTrack.Default) moves[i] = v;
            }
            pose.ApplyOrder(c, moves);
        }
        return pose.DrawOrder.Select(i => c.Slots[i].Name).ToList();
    }

    /// <summary>
    /// 칸을 <see cref="OrderList"/> 의 index 번째 자리로 옮겨요(그 칸을 뺀 목록에서 센 자리. 0 = 맨 앞).
    /// 설정 모드는 캐릭터의 칸 순서를, 애니메이트 모드는 지금 시각의 순서 키를 바꿔요(놓은 자리 바로 아래 칸의 above, 맨 아래면 back).
    /// 이 칸이나 아래 칸에 붙어 있던 다른 칸들은 보이는 순서가 남게 바로 뒤 칸에 다시 붙여요. 되돌리기 한 번.
    /// </summary>
    public void MoveOrder(string slot, int index)
    {
        var list = OrderList();
        int from = list.IndexOf(slot);
        if (from < 0) return;
        list.RemoveAt(from);
        index = Math.Clamp(index, 0, list.Count);
        if (index == from) return;
        if (Mode == EditorMode.Setup)
        {
            Doc.MoveSlot(slot, index);
            return;
        }
        if (AnimationName == null || Animation == null) return;
        string? below = index < list.Count ? list[index] : null;
        var values = list.ToDictionary(n => n, OrderValue);
        list.Insert(index, slot);
        Doc.BeginChange();
        try
        {
            for (int i = 0; i < list.Count; i++)
            {
                string x = list[i];
                if (x == slot) continue;
                string v = values[x];
                bool follows = v == OrderTrack.AbovePrefix + slot;
                bool shares = below != null && v == OrderTrack.AbovePrefix + below;
                if (!follows && !shares) continue;
                string value = i + 1 < list.Count ? OrderTrack.AbovePrefix + list[i + 1] : OrderTrack.Back;
                if (value != v) Doc.SetOrderKey(AnimationName, x, KeyT, value);
            }
            Doc.SetOrderKey(AnimationName, slot, KeyT, below != null ? OrderTrack.AbovePrefix + below : OrderTrack.Back);
        }
        finally
        {
            Doc.EndChange();
        }
    }

    /// <summary>지금 시각에 옮겨져 있는 칸을 모두 원래 자리로 돌려요(되돌리기 한 번).</summary>
    public void ResetOrders()
    {
        if (Mode != EditorMode.Animate || AnimationName == null || Animation == null) return;
        Doc.BeginChange();
        try
        {
            foreach (var slot in Character.Slots)
                if (OrderValue(slot.Name) != OrderTrack.Default) Doc.SetOrderKey(AnimationName, slot.Name, KeyT, OrderTrack.Default);
        }
        finally
        {
            Doc.EndChange();
        }
    }

    public void SelectKeys(IEnumerable<KeyRef> keys, bool add = false)
    {
        if (!add) _keys.Clear();
        foreach (var k in keys) _keys.Add(k);
        Raise(SessionChange.Selection);
    }

    public void ClearKeys()
    {
        if (_keys.Count == 0) return;
        _keys.Clear();
        Raise(SessionChange.Selection);
    }

    public void MoveSelectedKeys(float delta)
    {
        if (AnimationName == null || _keys.Count == 0 || Math.Abs(delta) < EditorDocument.KeyEpsilon) return;
        var old = _keys.ToList();
        _keys.Clear();
        var moved = Doc.MoveKeys(AnimationName, old, delta);
        foreach (var k in moved) _keys.Add(k);
        Raise(SessionChange.Selection);
    }

    /// <summary>고른 키 가운데 가장 앞 키의 시각(고른 키가 없으면 null).</summary>
    public float? SelectedKeyTime => _keys.Count > 0 ? _keys.Min(k => k.T) : null;

    /// <summary>
    /// 시각 칸에 숫자로 적은 시각(DESIGN.md 12.10). 고른 키가 있으면 가장 앞 키가 그 시각에 오게 고른 키를 같은 만큼 옮기고,
    /// 없으면 시각만 옮겨요. 0.05초 눈금에 맞추지 않아요(0.001초까지).
    /// </summary>
    public void TypeTime(double t)
    {
        if (Animation is not { } a) return;
        t = Math.Clamp(Math.Round(t, 3), 0, a.Duration);
        if (SelectedKeyTime is { } first)
        {
            MoveSelectedKeys((float)(t - first));
            t = SelectedKeyTime ?? t;
        }
        Scrub(t);
    }

    public void DeleteSelectedKeys()
    {
        if (AnimationName == null || _keys.Count == 0) return;
        var old = _keys.ToList();
        _keys.Clear();
        Doc.RemoveKeys(AnimationName, old);
    }

    public void CopyKeys()
    {
        if (Animation is not { } a || _keys.Count == 0) return;
        float first = _keys.Min(k => k.T);
        var clips = new List<KeyClip>();
        foreach (var k in _keys)
        {
            if (k.Track.Find(a) is BoneTrack bt)
            {
                int i = bt.Keys.FindIndex(o => Math.Abs(o.T - k.T) < EditorDocument.KeyEpsilon);
                if (i >= 0) clips.Add(new KeyClip(k.Track, k.T - first, bt.Keys[i], null));
            }
            else if (k.Track.Find(a) is StepTrack st)
            {
                int i = st.Keys.FindIndex(o => Math.Abs(o.T - k.T) < EditorDocument.KeyEpsilon);
                if (i >= 0) clips.Add(new KeyClip(k.Track, k.T - first, default, st.Keys[i].Value));
            }
        }
        _clipboard = clips;
    }

    /// <summary>복사한 키를 지금 시각을 맨 앞으로 삼아 붙여요. 붙인 키가 골라져요.</summary>
    public void PasteKeys()
    {
        if (AnimationName == null || Animation == null || _clipboard.Count == 0) return;
        _keys.Clear();
        var pasted = Doc.PasteKeys(AnimationName, _clipboard, KeyT);
        foreach (var k in pasted) _keys.Add(k);
        Raise(SessionChange.Selection);
    }

    // ───────────────────────── 손잡이·맞았는지 ─────────────────────────

    private static (float X, float Y) Normalize(float x, float y)
    {
        float len = MathF.Sqrt(x * x + y * y);
        return len < 1e-6f ? (1, 0) : (x / len, y / len);
    }

    /// <summary>고른 뼈에 뜨는 손잡이. 없으면 null.</summary>
    public HandleInfo? Handles()
    {
        var c = Character;
        if (Bone == null || Tool is EditorTool.Create or EditorTool.Weights) return null;
        if (Mode == EditorMode.Animate && Animation == null) return null;
        int bi = c.BoneIndex(Bone);
        if (bi < 0) return null;
        var b = c.Bones[bi];
        var skin = Skeleton.ComputeSkinning(c, CurrentPose());
        var (x, y) = skin[bi].Apply(b.PivotX, b.PivotY);
        var own = skin[bi];
        float angle = MathF.Atan2(own.B, own.A) * 180 / MathF.PI;
        (float, float) ax = (1, 0), ay = (0, 1);
        (float X, float Y)? tip = null;
        if (Tool == EditorTool.Scale)
        {
            ax = Normalize(own.A, own.B);
            ay = Normalize(own.C, own.D);
        }
        else if (Tool == EditorTool.Translate && Mode == EditorMode.Animate && b.Parent != null)
        {
            var parent = skin[c.BoneIndex(b.Parent)];
            ax = Normalize(parent.A, parent.B);
            ay = Normalize(parent.C, parent.D);
        }
        if (Tool == EditorTool.Translate && Mode == EditorMode.Setup) tip = b.Tip;
        return new HandleInfo(Tool, x, y, ax, ay, angle, tip);
    }

    private static float Dist(float ax, float ay, float bx, float by) => MathF.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));

    private static float DistToSegment(float px, float py, float ax, float ay, float bx, float by)
    {
        float dx = bx - ax, dy = by - ay, len2 = dx * dx + dy * dy;
        float u = len2 < 1e-9f ? 0 : Math.Clamp(((px - ax) * dx + (py - ay) * dy) / len2, 0, 1);
        return Dist(px, py, ax + dx * u, ay + dy * u);
    }

    /// <summary>손잡이의 어느 곳에 닿았나(이동의 화살표, 크기의 막대, 끝점).</summary>
    public HandlePart HitHandle(float x, float y)
    {
        if (Handles() is not { } h || h.Tool == EditorTool.Rotate) return HandlePart.None;
        float px = PixelSize;
        if (h.Tip is { } tip && Dist(x, y, tip.X, tip.Y) <= (TipRadius + 2) * px) return HandlePart.Tip;
        float len = AxisLength * px, near = 7 * px, skip = 10 * px;
        // 가운데 가까이는 "자유롭게"로 남겨 둬요.
        if (Dist(x, y, h.X, h.Y) <= skip) return HandlePart.None;
        if (DistToSegment(x, y, h.X, h.Y, h.X + h.AxisX.X * len, h.Y + h.AxisX.Y * len) <= near) return HandlePart.AxisX;
        if (DistToSegment(x, y, h.X, h.Y, h.X + h.AxisY.X * len, h.Y + h.AxisY.Y * len) <= near) return HandlePart.AxisY;
        return HandlePart.None;
    }

    /// <summary>그 자리의 뼈: 기준점(가까운 것 먼저), 없으면 뼈 막대. 숨긴 뼈는 빼요.</summary>
    public string? HitBone(float x, float y)
    {
        if (!ShowBones) return null;
        var c = Character;
        var skin = Skeleton.ComputeSkinning(c, CurrentPose());
        string? best = null;
        float bestD = BoneHitRadius * PixelSize;
        for (int i = 0; i < c.Bones.Count; i++)
        {
            var b = c.Bones[i];
            if (HiddenBones.Contains(b.Name)) continue;
            var (px, py) = skin[i].Apply(b.PivotX, b.PivotY);
            float d = Dist(x, y, px, py);
            if (d < bestD || (d <= bestD + 0.5f * PixelSize && b.Name == Bone && d <= BoneHitRadius * PixelSize))
            {
                bestD = d;
                best = b.Name;
            }
        }
        if (best != null) return best;
        bestD = BoneLineHit * PixelSize;
        for (int i = 0; i < c.Bones.Count; i++)
        {
            var b = c.Bones[i];
            if (b.Tip is not { } tip || HiddenBones.Contains(b.Name)) continue;
            var (px, py) = skin[i].Apply(b.PivotX, b.PivotY);
            var (tx, ty) = skin[i].Apply(tip.X, tip.Y);
            float d = DistToSegment(x, y, px, py, tx, ty);
            if (d < bestD)
            {
                bestD = d;
                best = b.Name;
            }
        }
        return best;
    }

    private bool Opaque(Attachment a, float baseX, float baseY)
    {
        var r = a.Rect;
        if (baseX < r.X || baseY < r.Y || baseX >= r.X + r.W || baseY >= r.Y + r.H) return false;
        if (a.Texture == null) return true;
        if (!_masks.TryGetValue(a.Texture, out var mask)) _masks[a.Texture] = mask = MeshAuthoring.AlphaMask.From(a.Texture);
        int ix = Math.Clamp((int)((baseX - r.X) / r.W * mask.Width), 0, mask.Width - 1);
        if (a.Flip) ix = mask.Width - 1 - ix;
        int iy = Math.Clamp((int)((baseY - r.Y) / r.H * mask.Height), 0, mask.Height - 1);
        return mask.Alpha[iy * mask.Width + ix] > 16;
    }

    /// <summary>그 자리에 보이는 그림의 칸(앞에 그려진 것 먼저, 비치는 픽셀은 지나가요).</summary>
    public string? HitSlot(float x, float y)
    {
        var c = Character;
        var pose = DrawPose();
        var skin = Skeleton.ComputeSkinning(c, pose);
        foreach (int s in pose.DrawOrder)
        {
            string? name = pose.SlotAttachments[s];
            if (name == null || !c.Attachments.TryGetValue(name, out var a)) continue;
            var pts = ChibiRenderer.DeformedPoints(c, a, skin);
            var idx = ChibiRenderer.TriangleIndices(c, a);
            float[] basePos = a.Type == Attachment.Mesh
                ? a.Vertices
                : [a.Rect.X, a.Rect.Y, a.Rect.X + a.Rect.W, a.Rect.Y, a.Rect.X + a.Rect.W, a.Rect.Y + a.Rect.H, a.Rect.X, a.Rect.Y + a.Rect.H];
            if (basePos.Length != pts.Length * 2) continue;
            for (int i = 0; i + 2 < idx.Length; i += 3)
            {
                var p0 = pts[idx[i]];
                var p1 = pts[idx[i + 1]];
                var p2 = pts[idx[i + 2]];
                float det = (p1.Y - p2.Y) * (p0.X - p2.X) + (p2.X - p1.X) * (p0.Y - p2.Y);
                if (Math.Abs(det) < 1e-9f) continue;
                float u = ((p1.Y - p2.Y) * (x - p2.X) + (p2.X - p1.X) * (y - p2.Y)) / det;
                float v = ((p2.Y - p0.Y) * (x - p2.X) + (p0.X - p2.X) * (y - p2.Y)) / det;
                float w = 1 - u - v;
                if (u < 0 || v < 0 || w < 0) continue;
                float bx = u * basePos[idx[i] * 2] + v * basePos[idx[i + 1] * 2] + w * basePos[idx[i + 2] * 2];
                float by = u * basePos[idx[i] * 2 + 1] + v * basePos[idx[i + 1] * 2 + 1] + w * basePos[idx[i + 2] * 2 + 1];
                if (Opaque(a, bx, by)) return c.Slots[s].Name;
            }
        }
        return null;
    }

    // ───────────────────────── 마우스 (왼쪽 단추, 캔버스 좌표) ─────────────────────────

    private bool _down, _dragging, _painting, _erase;
    private float _stampX, _stampY;
    private float _startX, _startY;
    private string? _dragBone, _created;
    private HandlePart _part;
    private (float X, float Y) _startValue, _startTip, _center, _axisX, _axisY;
    private Affine2 _parent;

    private bool CanUseTool => Mode == EditorMode.Setup || Animation != null;

    public void PointerDown(float x, float y, bool shift = false)
    {
        _down = true;
        _dragging = false;
        _painting = false;
        _erase = shift;
        (_startX, _startY) = (x, y);
        _created = null;
        if (Painting) return;
        if (Mode == EditorMode.Setup && Tool == EditorTool.Create)
        {
            var c = Character;
            string parent = Bone ?? c.Bones[0].Name;
            int n = 1;
            while (c.BoneIndex($"bone_{n}") >= 0) n++;
            Doc.BeginChange();
            _created = $"bone_{n}";
            Doc.AddBone(_created, parent, MathF.Round(x, 1), MathF.Round(y, 1));
            return;
        }
        _part = HitHandle(x, y);
        _dragBone = Bone ?? HitBone(x, y);
    }

    public void PointerMove(float x, float y, bool shift = false)
    {
        if (!_down) return;
        if (Painting)
        {
            if (PaintTarget == null || Bone == null) return;
            if (!_painting)
            {
                if (Dist(x, y, _startX, _startY) < ClickSlop * PixelSize) return;
                _painting = true;
                Doc.BeginChange();
                Stamp(_startX, _startY);
            }
            if (Dist(x, y, _stampX, _stampY) >= BrushRadius * 0.25f) Stamp(x, y);
            return;
        }
        if (_created != null)
        {
            if (Dist(x, y, _startX, _startY) > ClickSlop * PixelSize) Doc.MoveTip(_created, MathF.Round(x, 1), MathF.Round(y, 1));
            return;
        }
        if (!_dragging)
        {
            if (Dist(x, y, _startX, _startY) < ClickSlop * PixelSize || _dragBone == null || !CanUseTool) return;
            BeginDrag(_dragBone);
        }
        ApplyDrag(_dragBone!, x, y, shift);
    }

    public void PointerUp(float x, float y)
    {
        if (!_down) return;
        _down = false;
        if (_painting)
        {
            _painting = false;
            Doc.EndChange();
            Raise(SessionChange.All);
            return;
        }
        if (Painting)
        {
            // 끌지 않고 뗌: 뼈 위면 칠할 뼈를 고르고, 칠하는 메시 위면 붓 한 번, 다른 그림 위면 그 그림을 골라요.
            if (HitBone(x, y) is { } paintBone) SelectBone(paintBone);
            else if (Bone != null && StampHits(x, y).Count > 0)
            {
                Doc.BeginChange();
                Stamp(x, y);
                Doc.EndChange();
                Raise(SessionChange.All);
            }
            else if (HitSlot(x, y) is { } other) SelectSlot(other);
            return;
        }
        if (_created != null)
        {
            string name = _created;
            _created = null;
            Doc.EndChange();
            SelectBone(name);
            Raise(SessionChange.All);
            return;
        }
        if (_dragging)
        {
            _dragging = false;
            Doc.EndChange();
            Raise(SessionChange.All);
            return;
        }
        // 끌지 않고 뗌 = 고르기
        if (HitBone(x, y) is { } bone) SelectBone(bone);
        else if (HitSlot(x, y) is { } slot) SelectSlot(slot);
        else ClearSelection();
    }

    /// <summary>붓 안에 든 점과 더할 양(가운데가 가장 세고 가장자리로 갈수록 약해요).</summary>
    private List<(int Vertex, float Amount)> StampHits(float x, float y)
    {
        var hits = new List<(int, float)>();
        if (PaintTarget is not { } att) return hits;
        var a = Character.Attachments[att];
        float r = MathF.Max(1, BrushRadius);
        for (int v = 0; v < a.Vertices.Length / 2; v++)
        {
            float d = Dist(x, y, a.Vertices[v * 2], a.Vertices[v * 2 + 1]);
            if (d > r) continue;
            float fall = 1 - d / r * (d / r);
            hits.Add((v, BrushStrength * fall * (_erase ? -1 : 1)));
        }
        return hits;
    }

    private void Stamp(float x, float y)
    {
        (_stampX, _stampY) = (x, y);
        var hits = StampHits(x, y);
        if (hits.Count > 0 && Bone != null && PaintTarget is { } att) Doc.PaintWeights(att, Bone, hits);
    }

    private void BeginDrag(string bone)
    {
        var c = Character;
        if (Bone != bone) SelectBone(bone);
        Playing = false;
        int bi = c.BoneIndex(bone);
        var b = c.Bones[bi];
        var skin = Skeleton.ComputeSkinning(c, CurrentPose());
        _center = skin[bi].Apply(b.PivotX, b.PivotY);
        _parent = b.Parent != null ? skin[c.BoneIndex(b.Parent)] : Affine2.Identity;
        _axisX = Normalize(skin[bi].A, skin[bi].B);
        _axisY = Normalize(skin[bi].C, skin[bi].D);
        _startValue = Value(bone, ToolProp);
        _startTip = b.Tip ?? default;
        if (_part == HandlePart.Tip && b.Tip == null) _part = HandlePart.None;
        _dragging = true;
        Doc.BeginChange();
    }

    private void ApplyDrag(string bone, float x, float y, bool shift)
    {
        float dx = x - _startX, dy = y - _startY;
        switch (Tool)
        {
            case EditorTool.Rotate:
            {
                if (Dist(x, y, _center.X, _center.Y) < 2 * PixelSize) return;
                double a0 = Math.Atan2(_startY - _center.Y, _startX - _center.X), a1 = Math.Atan2(y - _center.Y, x - _center.X);
                double delta = (a1 - a0) * 180 / Math.PI;
                while (delta > 180) delta -= 360;
                while (delta < -180) delta += 360;
                float value = _startValue.X + (float)delta;
                value = shift ? MathF.Round(value / 15) * 15 : MathF.Round(value, 1);
                SetValue(bone, BoneProp.Rotate, value);
                break;
            }
            case EditorTool.Translate when Mode == EditorMode.Setup:
            {
                if (_part == HandlePart.Tip)
                {
                    Doc.MoveTip(bone, MathF.Round(_startTip.X + dx, 1), MathF.Round(_startTip.Y + dy, 1));
                    break;
                }
                (dx, dy) = Constrain(dx, dy, shift);
                Doc.MoveBone(bone, MathF.Round(_startValue.X + dx, 1), MathF.Round(_startValue.Y + dy, 1));
                break;
            }
            case EditorTool.Translate:
            {
                // 화면에서 움직인 만큼을 부모 뼈의 축으로 바꿔요(저장되는 이동 X, Y 가 그 축이라서).
                float det = _parent.A * _parent.D - _parent.B * _parent.C;
                float lx = dx, ly = dy;
                if (Math.Abs(det) > 1e-9f)
                {
                    lx = (_parent.D * dx - _parent.C * dy) / det;
                    ly = (-_parent.B * dx + _parent.A * dy) / det;
                }
                (lx, ly) = Constrain(lx, ly, shift);
                SetValue(bone, BoneProp.Translate, MathF.Round(_startValue.X + lx, 1), MathF.Round(_startValue.Y + ly, 1));
                break;
            }
            case EditorTool.Scale:
            {
                float sx = _startValue.X, sy = _startValue.Y;
                if (_part == HandlePart.AxisX) sx += (dx * _axisX.X + dy * _axisX.Y) / 100;
                else if (_part == HandlePart.AxisY) sy += (dx * _axisY.X + dy * _axisY.Y) / 100;
                else
                {
                    float k = (dx - dy) / 100; // 오른쪽·위로 끌면 커져요
                    sx += k;
                    sy += k;
                }
                SetValue(bone, BoneProp.Scale, MathF.Round(Math.Max(0.05f, sx), 2), MathF.Round(Math.Max(0.05f, sy), 2));
                break;
            }
        }
    }

    private (float X, float Y) Constrain(float x, float y, bool shift)
    {
        if (_part == HandlePart.AxisX) return (x, 0);
        if (_part == HandlePart.AxisY) return (0, y);
        if (shift) return Math.Abs(x) >= Math.Abs(y) ? (x, 0) : (0, y);
        return (x, y);
    }
}
