using SkiaSharp;

namespace ChibiRig;

/// <summary>
/// 캐릭터 하나를 재생해요. 난수·시계·전역 상태를 쓰지 않아서 같은 입력 + 같은 시각 = 같은 그림이에요.
/// 순서: 동작(타임라인) → 앱이 한 SetSwap → 공통 동작.
/// </summary>
public sealed class ChibiPlayer
{
    private readonly Dictionary<string, string> _appSwaps = [];
    private double _animationStart;

    public ChibiCharacter Character { get; }
    public CommonMotions? Common { get; set; }

    /// <summary>재생기 전체 시각 T(초). 동작이 되감기거나 바뀌어도 계속 흘러요.</summary>
    public double Time { get; private set; }
    public ChibiAnimation? Animation { get; private set; }
    public bool FacingRight { get; set; }
    /// <summary>거짓이면 공통 동작을 전부 꺼요.</summary>
    public bool CommonEnabled { get; set; } = true;
    /// <summary>눈꺼풀 뼈가 있는 캐릭터가 깜빡이는 방식. 뼈가 없는 캐릭터는 늘 그림만 바꿔 끼워요.</summary>
    public BlinkStyle BlinkStyle { get; set; } = BlinkStyle.LidAndImage;

    public ChibiPlayer(ChibiCharacter character, CommonMotions? common = null)
    {
        Character = character;
        Common = common;
    }

    /// <summary>캐릭터의 동작을 이름으로 틀어요. 동작 시각은 0 부터, 전체 시각은 그대로.</summary>
    public void Play(string name)
    {
        if (!Character.Animations.TryGetValue(name, out var a))
            throw new KeyNotFoundException($"동작 '{name}' 이 없어요.");
        Play(a);
    }

    public void Play(ChibiAnimation animation)
    {
        Animation = animation;
        _animationStart = Time;
    }

    /// <summary>동작 없음 = 기본 자세 + 공통 동작.</summary>
    public void Stop() => Animation = null;

    public void Update(double deltaSeconds) => Time += deltaSeconds;

    /// <summary>편집기·시험용: T = time, 동작도 0 초에 시작한 것으로 쳐요.</summary>
    public void Seek(double time)
    {
        Time = time;
        _animationStart = 0;
    }

    /// <summary>편집기용: 전체 시각과 동작 시각을 따로 정해요(동작을 되감아 보면서 공통 동작은 이어지게).</summary>
    public void Seek(double time, double animationTime)
    {
        Time = time;
        _animationStart = time - animationTime;
    }

    /// <summary>지금 동작 시각(반복이면 되감긴 값).</summary>
    public float AnimationTime => Animation?.LocalTime(Time - _animationStart) ?? 0;

    /// <summary>동작과 상관없이 앱이 직접 바꿔 끼워요. value 가 null 이면 풀어요.</summary>
    public void SetSwap(string swap, string? value)
    {
        if (value == null)
        {
            _appSwaps.Remove(swap);
            return;
        }
        if (!Character.Swaps.TryGetValue(swap, out var values) || !values.ContainsKey(value))
            throw new KeyNotFoundException($"바꿔 끼우기 '{swap}={value}' 가 없어요.");
        _appSwaps[swap] = value;
    }

    /// <summary>지금 시각의 자세를 구해요.</summary>
    public ChibiPose ComputePose()
    {
        var pose = ChibiPose.Setup(Character);
        ApplyTo(pose);
        return pose;
    }

    public void ApplyTo(ChibiPose pose)
    {
        var c = Character;
        pose.Reset(c);

        // ① 칸의 처음 그림(Reset) → ② 동작
        if (Animation is { } anim)
        {
            float t = AnimationTime;
            Dictionary<int, string>? moves = null;
            List<(string Swap, string Value)>? parts = null;
            foreach (var track in anim.Tracks)
            {
                if (track is BoneTrack bt)
                {
                    int bi = c.BoneIndex(bt.Bone);
                    if (bi < 0 || bt.Keys.Count == 0) continue;
                    var (x, y) = bt.Sample(t);
                    ref var bp = ref pose.Bones[bi];
                    switch (bt.Prop)
                    {
                        case BoneProp.Rotate: bp.Rotate = x; break;
                        case BoneProp.Translate: bp.Tx = x; bp.Ty = y; break;
                        case BoneProp.Scale: bp.Sx = x; bp.Sy = y; break;
                    }
                }
                else if (track is SwapTrack st && st.Sample(t) is { } value)
                {
                    // 파츠 묶음(이름에 점)은 트랙 순서와 상관없이 다른 묶음 뒤에 적용해요.
                    if (st.Swap.Contains('.')) (parts ??= []).Add((st.Swap, value));
                    else ApplySwap(pose, st.Swap, value, null);
                }
                else if (track is OrderTrack ot && ot.Sample(t) is { } order && order != OrderTrack.Default)
                {
                    int si = c.SlotIndex(ot.Slot);
                    if (si >= 0) (moves ??= [])[si] = order;
                }
            }
            if (parts != null)
                foreach (var (swap, value) in parts) ApplySwap(pose, swap, value, null);
            if (moves != null) pose.ApplyOrder(c, moves);
        }

        // ③ 앱이 한 SetSwap
        foreach (var (swap, value) in _appSwaps)
            if (!swap.Contains('.')) ApplySwap(pose, swap, value, null);
        foreach (var (swap, value) in _appSwaps)
            if (swap.Contains('.')) ApplySwap(pose, swap, value, null);

        // ④ 공통 동작: 회전·이동은 더하고 크기는 곱해요. pulse 는 칸을 덮어써요.
        if (!CommonEnabled || Common == null) return;
        foreach (var motion in Common.Motions)
        {
            if (Animation?.CommonOff.Contains(motion.Name) == true) continue;
            float scale = 1;
            if (c.Common.TryGetValue(motion.Name, out var setting))
            {
                if (!setting.Enabled) continue;
                scale = setting.Scale;
            }

            if (motion is WaveMotion wave)
            {
                for (int i = 0; i < c.Bones.Count; i++)
                {
                    string name = c.Bones[i].Name;
                    if (!wave.Matches(name)) continue;
                    var (x, y) = wave.Value(Time, WaveMotion.ChainIndex(name), scale);
                    ref var bp = ref pose.Bones[i];
                    switch (wave.Prop)
                    {
                        case BoneProp.Rotate: bp.Rotate += x; break;
                        case BoneProp.Translate: bp.Tx += x; bp.Ty += y; break;
                        case BoneProp.Scale: bp.Sx *= x; bp.Sy *= y; break;
                    }
                }
            }
            else if (motion is PulseMotion pulse)
            {
                // 눈꺼풀 뼈가 있으면 눈꺼풀로, 없으면 그림만 바꿔 끼워요.
                bool lids = false, swap;
                if (pulse.Lid is { } lid)
                {
                    float factor = pulse.LidFactor(Time);
                    for (int i = 0; i < c.Bones.Count; i++)
                    {
                        if (!lid.Matches(c.Bones[i].Name)) continue;
                        lids = true;
                        pose.Bones[i].Sy *= factor;
                    }
                    swap = lids ? BlinkStyle == BlinkStyle.LidAndImage && factor < lid.SwapBelow : pulse.Active(Time);
                }
                else swap = pulse.Active(Time);
                if (swap && c.Roles.TryGetValue(pulse.Role, out var role))
                    ApplySwap(pose, role.Swap, role.Value, role.Slots);
            }
        }
    }

    private void ApplySwap(ChibiPose pose, string swap, string value, List<string>? onlySlots)
    {
        if (!Character.Swaps.TryGetValue(swap, out var values) || !values.TryGetValue(value, out var map)) return;
        foreach (var (slot, attachment) in map)
        {
            if (onlySlots != null && !onlySlots.Contains(slot)) continue;
            int si = Character.SlotIndex(slot);
            if (si >= 0) pose.SlotAttachments[si] = attachment;
        }
    }

    /// <summary>지금 시각의 그림을 그려요. 캔버스 전체가 dest 에 맞게.</summary>
    public void Draw(SKCanvas canvas, SKRect dest) =>
        ChibiRenderer.Draw(canvas, Character, ComputePose(), dest, FacingRight);
}
