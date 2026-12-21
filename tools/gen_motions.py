"""공용 동작(examples/animations/*.json)을 만들어요. 쓰는 법: python tools/gen_motions.py examples/animations [이름 ...]

방향: 캐릭터는 보는 사람의 오른쪽을 봐요. 아래로 늘어진 팔다리에서 음수 회전 = 앞(오른쪽), 양수 = 뒤(왼쪽).
몸통은 양수 = 앞으로 숙임. 서 있는 그림은 두 발끝이 서로 안쪽을 봐요(정적인 자세). 움직이는 자세(걷기·앉기 등)에서는
오른쪽 다리(thigh_r)의 크기를 [-1, 1] 로 뒤집어 두 발끝이 앞(오른쪽)을 보게 해요. 뒤집은 뼈는 기울기가 거울처럼 바뀌고,
그 자식(shin_r)은 회전 방향이 반대예요.
"""
import json, os, sys

DEF = {"r": 0, "t": [0, 0], "s": [1, 1]}
PROP = {"r": "rotate", "t": "translate", "s": "scale"}


def split(k):
    if k.endswith(".t") or k.endswith(".s"):
        return k[:-2], k[-1]
    return k, "r"


def P(*ds):
    o = {}
    for d in ds:
        o.update(d)
    return o


def lids(v):
    """눈꺼풀(1 = 뜸, 0 = 감음). 눈꺼풀 뼈가 없는 캐릭터에서는 건너뛰어요."""
    return {"eyelid_l.s": [1, v], "eyelid_r.s": [1, v]}


def gaze(x, y):
    """시선(눈동자를 옮기는 px). +x = 화면 오른쪽, +y = 아래."""
    return {"iris_l.t": [x, y], "iris_r.t": [x, y]}


def eyes(lid=None, look=None):
    """자세 키와 다른 때에 움직이는 눈 트랙(anim 의 extra): lid = [(시각, 눈꺼풀)], look = [(시각, (x, y))]"""
    o = {}
    for sd in "lr":
        if lid:
            o[f"eyelid_{sd}.s"] = [(t, [1, v]) for t, v in lid]
        if look:
            o[f"iris_{sd}.t"] = [(t, list(v)) for t, v in look]
    return o


# 일하는 눈: 손 쪽 아래를 보고 눈꺼풀을 조금 내려요 [사용자 2026-12-21: 견본을 보고 모두 반영]
WORK_EYES = P(lids(0.85), gaze(5, 6))


def anim(name, dur, loop, frames, swaps=None, off=None, curve="smooth", orders=None, extra=None):
    keys = []
    for _, p in frames:
        for k in p:
            if k not in keys:
                keys.append(k)
    tracks = []
    for k in keys:
        bone, pr = split(k)
        ks = []
        # 좌우로 뒤집는 크기([-1, 1])는 사이를 잇지 않고 그 시각에 바로 바꿔요
        flip = pr == "s" and any(p.get(k, DEF[pr])[0] < 0 for _, p in frames)
        for i, (t, p) in enumerate(frames):
            v = p.get(k, DEF[pr])
            e = {"t": t, "v": v}
            if i < len(frames) - 1 and (curve != "linear" or flip):
                e["curve"] = "step" if flip else curve
            ks.append(e)
        # 값이 내내 같으면 키 하나로
        if all(e["v"] == ks[0]["v"] for e in ks):
            ks = [{"t": 0, "v": ks[0]["v"]}]
        tracks.append({"type": "bone", "bone": bone, "prop": PROP[pr], "keys": ks})
    # 자세 키와 따로 가는 뼈 트랙: 키 이름 → [(시각, 값)]
    for k, ks in (extra or {}).items():
        bone, pr = split(k)
        assert k not in keys, k
        tracks.append({"type": "bone", "bone": bone, "prop": PROP[pr],
                       "keys": [dict(t=t, v=v, **({"curve": "smooth"} if i < len(ks) - 1 else {})) for i, (t, v) in enumerate(ks)]})
    for g, ks in (swaps or {}).items():
        tracks.append({"type": "swap", "swap": g, "keys": [{"t": t, "v": v} for t, v in ks]})
    # 그리는 순서: 칸 → [(시각, default|front|back|above:칸)]
    for slot, ks in (orders or {}).items():
        tracks.append({"type": "order", "slot": slot, "keys": [{"t": t, "v": v} for t, v in ks]})
    d = {"format": "chibi-rig-animation", "version": 1, "name": name, "duration": dur, "loop": loop}
    if off:
        d["commonOff"] = off
    d["tracks"] = tracks
    return d


def dump(d):
    lines = ["{"]
    for k, v in d.items():
        if k == "tracks":
            continue
        lines.append('  %s: %s,' % (json.dumps(k), json.dumps(v, ensure_ascii=False)))
    lines.append('  "tracks": [')
    ts = []
    for tr in d["tracks"]:
        head = {k: v for k, v in tr.items() if k != "keys"}
        h = json.dumps(head)[:-1]
        ts.append("    " + h + ', "keys": [' + ", ".join(json.dumps(k) for k in tr["keys"]) + "]}")
    lines.append(",\n".join(ts))
    lines.append("  ]")
    lines.append("}")
    return "\n".join(lines) + "\n"


A = {}


def over(frames, **turn):
    """자세 키들을, 적어 준 뼈만 한 바퀴(±360도) 돌린 값으로 적은 것. 팔이 아래가 아니라 위로 돌아서 그 자세에 가게 할 때 써요.
    [사용자 2026-12-21: 팔의 자리를 바꿀 때 밑으로 돌리지 말고 위로] 그 뒤의 키도 끝까지 같은 식으로 적어요(보이는 자세는 같아요).
    그래서 동작의 마지막 값이 다음 동작의 첫 값과 360도 다를 수 있어요(예: 아래팔 -358.5 와 1.5). 재생기는 동작 사이를 섞지 않아서 괜찮아요."""
    return [(t, P(p, {k: round(p.get(k, 0) + v, 3) for k, v in turn.items()})) for t, p in frames]


FPS = 12          # 이펙트 그림(방망이 14장)을 넘기는 빠르기. bonk 가 여기에 맞춰요.
PET_FPS = 16      # 쓰다듬는 손 7장을 넘기는 빠르기(사용자, 2026-12-15). pet 이 여기에 맞춰요.


def f(n):
    return round(n / FPS, 3)


def pf(n):
    return round(n / PET_FPS, 4)


# ---------- 주먹 ----------
# 손 그림 이름은 _palm(손바닥 쪽이 보임)·_back(손등 쪽이 보임)으로 통일해요 [사용자 2026-12-21]: fist_palm·fist_back, mic_palm·mic_back, point_palm·point_back.
# 주먹 그림은 두 가지예요: fist_palm = 손바닥 쪽이 보임, fist_back = 손등 쪽이 보임. [사용자 2026-12-21]
# - 서 있는 자세와 비슷하면: 보는 사람 기준 왼팔(_l)은 손등, 오른팔(_r)은 손바닥.
#   다만 angry_m, annoyed 는 두 손 모두 손등이 더 자연스러워요 [사용자 2026-12-21].
# - 팔이 몸 안쪽으로 들어가면(내각. 허리에 얹기, 얼굴·입 앞) 손등, 몸 바깥으로 돌면(외각. 들기, 옆으로 뻗기) 손바닥.
# 재는 법: 위팔 + 아래팔 회전(_l 은 양수 = 바깥, _r 은 음수 = 바깥. 180도를 넘으면 한 바퀴 돌아 안쪽).

# ---------- 공통 자세 ----------
# 기본 그림에서 팔다리가 기울어진 각도(양수 = 왼쪽). 뒤집으면 기울기도 거울처럼 바뀌어요.
LEAN_TL, LEAN_TR, LEAN_AL = 7, -15, 16.5   # 미쿠 그림에 맞춰 잰 값
FLIP_LEG = {"thigh_r.s": [-1, 1]}
FLIP_ARM = {"upperarm_l.s": [-1, 1]}


def legs(tl, sl, tr, sr):
    """움직이는 자세의 다리. 각도는 세로에서 잰 것(허벅지 음수 = 앞, 정강이 양수 = 무릎을 굽힘).
    오른쪽 다리(thigh_r)를 뒤집어 두 발끝이 앞을 보게 해요."""
    return P(FLIP_LEG, {"thigh_l": tl - LEAN_TL, "shin_l": sl, "thigh_r": tr + LEAN_TR, "shin_r": -sr})


def near(u, fo):
    """가까운 팔(_l)을 좌우로 뒤집어 소매·손이 앞을 보게 해요(아래팔은 회전 방향이 반대: 양수 = 앞으로 굽힘)."""
    return P(FLIP_ARM, {"upperarm_l": u, "forearm_l": fo})


SKIRT = {"cloth_skirt_l_1": -12, "cloth_skirt_l_2": -6, "cloth_skirt_r_1": -14, "cloth_skirt_r_2": -8}
# 의자에 앉은 하체 (work, sit, sit_hum, stretch, play_piano 가 같이 씀): 허벅지는 앞으로 눕히고 정강이는 아래로
SEAT = P(legs(-83, 74, -78, 70), {"root.t": [0, 70]}, SKIRT)
# 키보드에 손 올린 팔 (앞으로 뻗음)
TYPE_ARMS = P(near(-8, 40), {"upperarm_r": -14, "forearm_r": -46})

# ---------- stand ----------
a = {"body": -1.2, "head": 1.0, "upperarm_l": 2.5, "upperarm_r": 1.5, "forearm_l": 1.5, "root.t": [-2, 0]}
b = {"body": 1.2, "head": -1.0, "upperarm_l": -1.5, "upperarm_r": -2.5, "forearm_r": -1.5, "root.t": [2, 0]}
# 4초에 한 번 옆을 힐끗 봐요
A["stand"] = anim("stand", 4.0, True, [(0, a), (2.0, b), (4.0, a)],
                  extra=eyes(look=[(0, (0, 0)), (2.6, (0, 0)), (2.8, (9, 1)), (3.4, (9, 1)), (3.6, (0, 0)), (4.0, (0, 0))]))
STAND0 = a


def stand_like(pose):
    """서 있는 자세를, pose 가 뒤집어 쓰는 팔다리만 뒤집은 채로 같은 자리에 오게 적은 것(이어 주는 동작의 서 있는 쪽 끝)."""
    o = dict(STAND0)
    if "thigh_r.s" in pose:
        o.update(FLIP_LEG)
        o["thigh_r"] = o.get("thigh_r", 0) + 2 * LEAN_TR
    if "upperarm_l.s" in pose:
        o.update(FLIP_ARM)
        o["upperarm_l"] = o.get("upperarm_l", 0) + 2 * LEAN_AL
        o["forearm_l"] = -o.get("forearm_l", 0)
    return o


# ---------- walk ----------
def walk():
    D = 0.8
    # 다리 한 바퀴(4점): 앞에 딛기 → 몸 아래 → 뒤로 밀기 → 들어서 앞으로
    TH = [-20, -2, 16, -4]
    SH = [0, 0, 12, 36]
    ARM = [10, 0, -10, 0]      # 팔은 같은 쪽 다리와 반대로
    BOB = [0, -6, 0, -6]       # 딛을 때 낮고 지나갈 때 높아요
    fr = []
    for i in range(9):
        j = i % 8
        def cyc(arr, ph):
            x = (j + ph) % 8
            if x % 2 == 0:
                return arr[x // 2]
            return (arr[x // 2] + arr[((x + 1) // 2) % 4]) / 2
        p = legs(cyc(TH, 0), cyc(SH, 0), cyc(TH, 4), cyc(SH, 4))
        p["upperarm_l"] = -16 + cyc(ARM, 0)
        p["forearm_l"] = -10 + cyc(ARM, 0) * 0.6
        p["upperarm_r"] = 14 + cyc(ARM, 4)
        p["forearm_r"] = -12 + cyc(ARM, 4) * 0.6
        p["root.t"] = [0, cyc(BOB, 0)]
        p["body"] = 3
        p["head"] = cyc([-1.5, 0, 1.5, 0], 0)
        fr.append((round(D * i / 8, 3), p))
    return anim("walk", D, True, fr)

A["walk"] = walk

# ---------- work ----------
a = P(SEAT, TYPE_ARMS, {"body": 4, "head": 3, "forearm_l": 36, "forearm_r": -50})
b = P(SEAT, TYPE_ARMS, {"body": 4, "head": 2, "forearm_l": 46, "forearm_r": -40})
A["work_sit"] = anim("work_sit", 0.5, True, [(0, P(a, WORK_EYES)), (0.25, P(b, WORK_EYES)), (0.5, P(a, WORK_EYES))])
WORK0 = a

# ---------- floor_work (바닥에 무릎을 모아 앉기) ----------
FLOOR = P(legs(-81, 138, -74, 132), {"root.t": [0, 176], "hair_tail_l_3": 10, "hair_tail_r_3": -10}, SKIRT)
FLOOR_ARMS = P(near(-6, 40), {"upperarm_r": -10})
a = P(FLOOR, FLOOR_ARMS, {"body": 5, "head": 4, "forearm_l": 34, "forearm_r": -44})
b = P(FLOOR, FLOOR_ARMS, {"body": 5, "head": 3, "forearm_l": 44, "forearm_r": -34})
A["work_floor"] = anim("work_floor", 0.5, True, [(0, P(a, WORK_EYES)), (0.25, P(b, WORK_EYES)), (0.5, P(a, WORK_EYES))])
FLOOR0 = a

# ---------- sit (두 손은 무릎 위) ----------
SIT_ARMS = P(near(-12, 8), {"upperarm_r": -6, "forearm_r": -6})
a = P(SEAT, SIT_ARMS, {"head": -2, "body": 1})
SIT0 = a
b = P(SEAT, SIT_ARMS, {"head": 2, "body": -1})
A["sit"] = anim("sit", 3.0, True, [(0, a), (1.5, b), (3.0, a)],
                extra=eyes(look=[(0, (0, 0)), (1.8, (0, 0)), (2.0, (-9, 1)), (2.5, (-9, 1)), (2.7, (0, 0)), (3.0, (0, 0))]))

# ---------- sleep ----------
SLEEP = {"root": -90, "root.t": [360, -220], "head": 4, "hair_tail_l_1": -14, "hair_tail_r_1": 14,
         "upperarm_l": 10, "forearm_l": 10, "upperarm_r": 6, "thigh_l": 6, "thigh_r": 8}
A["sleep"] = anim("sleep", 1.0, False, [(0, SLEEP)], swaps={"face": [(0, "sleeping")]}, off=["blink", "hair_sway"])

# ---------- react ----------
A["react"] = anim("react", 0.9, False, [
    (0, {}),
    (0.1, {"root.t": [0, 6], "body.s": [1.03, 0.96]}),
    (0.28, {"root.t": [0, -30], "body.s": [0.98, 1.03], "upperarm_l": 28, "upperarm_r": -28, "forearm_l": 12, "forearm_r": -12, "head": -4}),
    (0.46, {"root.t": [0, 0], "body.s": [1.03, 0.97], "upperarm_l": 18, "upperarm_r": -18, "forearm_l": 8, "forearm_r": -8, "head": -2}),
    (0.6, {"upperarm_l": 12, "upperarm_r": -12, "head": -2}),
    (0.9, {}),
], swaps={"face": [(0, "default"), (0.06, "surprised"), (0.78, "default")],
          "hand_l": [(0, "default"), (0.06, "open"), (0.78, "default")],
          "hand_r": [(0, "default"), (0.06, "open"), (0.78, "default")]}, off=["blink"])

# ---------- complete ----------
UP = {"upperarm_l": 112, "upperarm_r": -106, "forearm_l": 14, "forearm_r": -14}
A["complete"] = anim("complete", 1.8, False, [
    (0, {}),
    (0.12, {"root.t": [0, 8], "body.s": [1.03, 0.96], "upperarm_l": 10, "upperarm_r": -10}),
    (0.36, P(UP, {"root.t": [0, -34], "head": -3})),
    (0.56, P(UP, {"root.t": [0, 0], "body.s": [1.03, 0.97], "forearm_l": 4, "forearm_r": -4})),
    (0.8, P(UP, {"root.t": [0, -22], "head": 3})),
    (1.0, P(UP, {"root.t": [0, 0], "body.s": [1.02, 0.98]})),
    (1.4, P(UP, {"forearm_l": 6, "forearm_r": -6})),
    (1.8, {}),
], swaps={"face": [(0, "default"), (0.14, "pet"), (1.62, "default")],
          "hand_l": [(0, "default"), (0.14, "open"), (1.62, "default")],
          "hand_r": [(0, "default"), (0.14, "open"), (1.62, "default")]}, off=["blink"])

# ---------- complete2 (왼손은 허리, 오른손은 V 를 앞으로 내밈) ----------
HIP_L = {"upperarm_l": 22, "forearm_l": -66}
V0 = P(HIP_L, {"upperarm_r": -56, "forearm_r": -10, "body": -3, "head": -4})
A["complete_v"] = anim("complete_v", 1.8, False, [
    (0, {}),
    (0.12, {"root.t": [0, 8], "body.s": [1.03, 0.96], "upperarm_r": 12, "forearm_r": -30, "upperarm_l": 8}),
    (0.34, P(V0, {"root.t": [6, -24], "upperarm_r": -66, "forearm_r": -4})),
    (0.5, P(V0, {"root.t": [6, 0], "body.s": [1.03, 0.97]})),
    (0.66, P(V0, {"root.t": [6, 0]})),
    (1.0, P(V0, {"root.t": [6, 0], "head": -7, "forearm_r": -16})),
    (1.4, P(V0, {"root.t": [6, 0]})),
    (1.8, {}),
], swaps={"face": [(0, "default"), (0.14, "smile"), (1.62, "default")],
          "hand_l": [(0, "default"), (0.14, "fist_back"), (1.62, "default")],
          "hand_r": [(0, "default"), (0.14, "peace"), (1.62, "default")]}, off=["blink"])

# ---------- carried ----------
# 먼 쪽 팔(_r)은 원래 왼쪽 트윈테일·뒷머리보다 뒤에 그려요. 몸을 눕히는 동작에서는 그 머리카락에 가려져 이상해서
# [사용자 2026-12-14] 왼쪽 트윈테일 바로 앞으로 올려요(몸·다리보다는 뒤). 없는 칸은 건너뛰어요.
R_ARM = ["cloth_lower_r", "cloth_upper_r", "cloth_lower_r_joint_line", "hand_r", "forearm_r", "upperarm_r", "forearm_r_joint_line"]
R_ARM_UP = "above:hair_tail_l"
R_FORE = ["hand_r", "forearm_r", "cloth_lower_r"]      # 아래팔·손만 맨 앞으로 올릴 때 (위팔은 윗옷 뒤에 남아요)
# 등(뿌리에서 약 390 위)을 잡혀 앞으로 엎어진 채 매달려요. 뿌리를 돌리고 그만큼 옮겨 잡힌 자리가 제자리에 있게 해요.
def carried_pose(tilt, lag):
    import math
    r = math.radians(tilt)
    return P(legs(-28 - lag, 18, -29 - lag, 22), {      # thigh_r 은 가장 많이 갔을 때 -45
        "root": tilt, "root.t": [round(-390 * math.sin(r)), round(390 * math.cos(r) - 390 - 30)],
        "head": 8 + lag * 0.5,
        "upperarm_l": -78 - lag, "forearm_l": -8 - lag, "upperarm_r": -36 - lag, "forearm_r": -10 - lag,
        # 왼쪽 트윈테일은 머리를 뚫고 떨어지지 않게 덜 젖히고 끝으로 갈수록 말아요(사용자가 편집기로 잡은 첫 자세, 2026-12-15)
        "hair_tail_l_1": -15.3 - lag, "hair_tail_l_2": -23, "hair_tail_l_3": -12.6, "hair_tail_r_1": -34 - lag, "hair_tail_r_2": -12,
        "cloth_skirt_l_1": -10, "cloth_skirt_r_1": -10,
    })

A["carried"] = anim("carried", 1.6, True, [(0, carried_pose(50, 6)), (0.8, carried_pose(60, -6)), (1.6, carried_pose(50, 6))],
                    swaps={"face": [(0, "surprised")], "hand_l": [(0, "relax")], "hand_r": [(0, "relax")]}, off=["blink"],
                    orders={x: [(0, R_ARM_UP)] for x in R_ARM})

# ---------- question (물음표: 고개를 갸웃하며 어깨를 으쓱) ----------
a = {"head": -4, "body": -1}
b = {"head": -15, "body": -2, "upperarm_l": 16, "forearm_l": 58, "upperarm_r": -16, "forearm_r": -58,
     "upperarm_l.t": [0, -8], "upperarm_r.t": [0, -8]}
A["question"] = anim("question", 2.4, True, [(0, a), (0.35, b), (1.5, b), (1.85, a), (2.4, a)],
                     swaps={"face": [(0, "question")], "hand_l": [(0, "default"), (0.15, "open"), (1.7, "default")],
                            "hand_r": [(0, "default"), (0.15, "open"), (1.7, "default")]})

# ---------- alert (느낌표: 깜짝 알아차리고 팔짝) ----------
AL0 = {"upperarm_l": 6, "upperarm_r": -6, "body.s": [1.04, 0.94], "root.t": [0, 0]}
AL1 = {"upperarm_l": 46, "upperarm_r": -46, "forearm_l": 10, "forearm_r": -10, "body.s": [0.97, 1.07], "root.t": [0, -44], "head": -4}
A["alert"] = anim("alert", 1.0, True, [(0, AL0), (0.18, AL1), (0.4, AL0), (0.58, AL1), (0.8, AL0), (1.0, AL0)],
                  swaps={"face": [(0, "ah")], "hand_l": [(0, "fist_palm")], "hand_r": [(0, "fist_palm")]})

# ---------- attention (ㅇㅁㅇ 표정으로 팔을 바쁘게 흔들며 돌아다님) ----------
def attention():
    fr = []
    n = 16
    xs = [0, 30, 60, 80, 60, 30, 0, -30, -60, -80, -60, -30, 0, 20, 0, -20, 0]
    for i in range(n + 1):
        up = i % 2 == 0
        fr.append((round(2.4 * i / n, 3), {
            "root.t": [xs[i], 0 if up else -16],
            "upperarm_l": 70 if up else 124, "forearm_l": 30 if up else 4,
            "upperarm_r": -118 if up else -66, "forearm_r": -6 if up else -30,
            "body": 4 if xs[i] > xs[i - 1] else -4 if xs[i] < xs[i - 1] else 0,
            "head": -4 if up else 4,
        }))
    fr[-1] = (2.4, fr[0][1])
    return anim("attention", 2.4, True, fr,
                swaps={"face": [(0, "question")], "hand_l": [(0, "open")], "hand_r": [(0, "open")]})

A["attention"] = attention

# ---------- happy (웃으며 두 팔을 벌리고 좌우로 기우뚱기우뚱 뜀. eat 뒤에 이어 쓸 수 있어요) ----------
HL = {"body": -7, "head": -5, "root.t": [-10, 0], "upperarm_l": 36, "forearm_l": 14, "upperarm_r": -66, "forearm_r": -12, "body.s": [1.03, 0.97]}
HR = {"body": 7, "head": 5, "root.t": [10, 0], "upperarm_l": 66, "forearm_l": 12, "upperarm_r": -36, "forearm_r": -14, "body.s": [1.03, 0.97]}
HM = {"root.t": [0, -22], "upperarm_l": 52, "forearm_l": 10, "upperarm_r": -52, "forearm_r": -10, "body.s": [0.98, 1.03]}
A["happy"] = anim("happy", 1.8, False, [(0, {}), (0.2, HL), (0.4, HM), (0.6, HR), (0.8, HM), (1.0, HL), (1.2, HM), (1.4, HR), (1.8, {})],
                  swaps={"face": [(0, "default"), (0.1, "smile"), (1.6, "default")],
                         "hand_l": [(0, "default"), (0.1, "open"), (1.6, "default")],
                         "hand_r": [(0, "default"), (0.1, "open"), (1.6, "default")]}, off=["blink"])

# ---------- bonk (방망이 14장과 맞춤: 5번째 장(f4)에 맞고, 출렁인 뒤 머리를 감싸고 울기) ----------
HIT = {"head.t": [4, 28], "head": 9, "body.s": [1.10, 0.86], "root.t": [8, 0],
       "upperarm_l": 22, "upperarm_r": -22, "forearm_l": 10, "forearm_r": -10}
HOLD = {"upperarm_l": 128, "forearm_l": 62, "upperarm_r": -8, "head": 5, "body": 3}
CRY1 = P(HOLD, {"head.t": [0, 6], "body.s": [1.02, 0.97]})
CRY2 = P(HOLD, {"head.t": [0, 0], "body.s": [1, 1.01]})
A["bonk"] = anim("bonk", 3.0, False, [
    (0, {}),
    (f(2), {"head": -4, "body": -1}),
    (f(3.4), {"head": -5, "body": -1, "body.s": [1, 1.02]}),
    (f(4), HIT),
    (f(5.5), {"head.t": [-2, -8], "head": -6, "body.s": [0.96, 1.06], "root.t": [-5, 0], "upperarm_l": 8, "upperarm_r": -8}),
    (f(7), {"head.t": [1, 10], "head": 4, "body.s": [1.04, 0.95], "root.t": [3, 0]}),
    (f(8.5), {"head.t": [0, -3], "head": -2, "body.s": [0.99, 1.02], "root.t": [-1, 0]}),
    (f(10), {"head.t": [0, 4], "head": 2}),
    (f(13), CRY2), (1.35, CRY1), (1.65, CRY2), (1.95, CRY1), (2.25, CRY2), (2.5, CRY1), (2.7, CRY2), (3.0, {}),
], swaps={"face": [(0, "default"), (f(4), "ouch"), (f(9), "crying"), (2.85, "default")]}, off=["blink"])

# ---------- angry_m / angry_l (화냄: 중·대), annoyed (발을 동동 구르며 짜증) ----------
F = {"upperarm_l": 12, "upperarm_r": -12, "body": 5, "head": 4}
a = P(F, {"forearm_l": 6, "forearm_r": -6, "root.t": [0, 0], "body.s": [1.03, 0.97]})
b = P(F, {"forearm_l": -14, "forearm_r": 14, "root.t": [0, -12], "body.s": [1, 1.02]})
A["angry_mid"] = anim("angry_mid", 0.8, True, [(0, a), (0.2, b), (0.4, a), (0.6, b), (0.8, a)],
                    swaps={"face": [(0, "angry")], "hand_l": [(0, "fist_back")], "hand_r": [(0, "fist_back")]}, off=["blink"])

a = {"upperarm_l": 62, "forearm_l": 30, "upperarm_r": -112, "forearm_r": -10, "body": 6, "head": 5, "root.t": [0, 0], "body.s": [1.05, 0.94]}
b = {"upperarm_l": 116, "forearm_l": 8, "upperarm_r": -60, "forearm_r": -32, "body": -3, "head": -4, "root.t": [0, -30], "body.s": [0.98, 1.04]}
A["angry_big"] = anim("angry_big", 0.6, True, [(0, a), (0.15, b), (0.3, a), (0.45, b), (0.6, a)],
                    swaps={"face": [(0, "angry")], "hand_l": [(0, "fist_palm")], "hand_r": [(0, "fist_palm")]}, off=["blink"])

AN = {"upperarm_l": 16, "forearm_l": -10, "upperarm_r": -8, "forearm_r": 10, "body": 4}
DOWN = P(AN, legs(0, 0, 0, 0), {"root.t": [0, 4], "body.s": [1.04, 0.96], "head": 3})
UPL = P(AN, legs(-46, 84, 2, 0), {"root.t": [0, -6], "body.s": [1, 1.01], "head": 6, "upperarm_l": 22, "upperarm_r": -14})
UPR = P(AN, legs(2, 0, -46, 84), {"root.t": [0, -6], "body.s": [1, 1.01], "head": 0, "upperarm_l": 22, "upperarm_r": -14})
A["annoyed"] = anim("annoyed", 0.56, True, [(0, DOWN), (0.14, UPL), (0.28, DOWN), (0.42, UPR), (0.56, DOWN)],
                    swaps={"face": [(0, "angry")], "hand_l": [(0, "fist_back")], "hand_r": [(0, "fist_back")]}, off=["blink"])

# ---------- 다른 캐릭터와 하는 동작 5종 (상대는 앞 = 오른쪽에 있어요. 뻗는 팔은 먼 쪽 팔 _r) ----------
# highfive: 귀 밑에 손바닥을 펴 들고 있다가 앞으로 내밀며 짝
READY = {"upperarm_r": -58, "forearm_r": -78, "body": -2, "head": -2}
SLAP = {"upperarm_r": -66, "forearm_r": -6, "body": 6, "head": 3, "root.t": [12, -10]}
A["highfive"] = anim("highfive", 1.6, False, [(0, {}), (0.3, READY), (0.6, P(READY, {"forearm_r": -86, "body": -4})), (0.72, SLAP),
                                             (0.8, P(SLAP, {"upperarm_r": -60, "root.t": [10, 0]})), (1.1, P(SLAP, {"upperarm_r": -62, "root.t": [10, 0]})),
                                             (1.6, {})],
                     swaps={"face": [(0, "smile")], "hand_r": [(0, "default"), (0.1, "open"), (1.4, "default")]}, off=["blink"])

# greet: 손을 내밀어 악수하듯 흔들고 살짝 숙임
G1 = {"upperarm_r": -62, "forearm_r": -24, "body": 5, "head": 4}
G2 = {"upperarm_r": -62, "forearm_r": -10, "body": 6, "head": 6}
A["greet"] = anim("greet", 1.8, False, [(0, {}), (0.35, G1), (0.6, G2), (0.85, G1), (1.1, G2), (1.35, G1), (1.8, {})],
                  swaps={"face": [(0, "smile")], "hand_r": [(0, "default"), (0.2, "open"), (1.6, "default")]}, off=["blink"])

# laugh: 손을 입가에 대고 깔깔
L1 = {"upperarm_l": -22, "forearm_l": -150, "head": -7, "body": -3, "root.t": [0, -6], "body.s": [1, 1.02]}
L2 = {"upperarm_l": -22, "forearm_l": -146, "head": -3, "body": -1, "root.t": [0, 0], "body.s": [1.02, 0.98]}
A["laugh"] = anim("laugh", 0.5, True, [(0, L1), (0.25, L2), (0.5, L1)], swaps={"face": [(0, "pet")]}, off=["blink"])

# nod: 웃으며 끄덕끄덕
A["nod"] = anim("nod", 1.4, False, [(0, {}), (0.2, {"head": 9, "body": 2}), (0.45, {"head": -2}), (0.7, {"head": 9, "body": 2}),
                                   (0.95, {"head": -2}), (1.4, {})], swaps={"face": [(0, "smile")]}, off=["blink"])

# clap: 가슴 앞에 두 손을 모으고 잔박수
# 사용자가 편집기로 잡은 자세(2026-12-08)를 다듬은 것: 두 아래팔을 턱 아래로 접고, 손을 가슴 앞에서 작게 여닫아요.
# 팔과 손은 동작 동안 맨 앞에 그려요(오른팔은 원래 몸 뒤에 있어요).
LEAN_FL, LEAN_FR = 46, -51          # 아래팔 그림이 기운 각도의 두 배(미쿠 그림에 맞춰 잰 값). 손을 아래팔 축으로 뒤집을 때 손 뼈의 회전
HAND_L0, HAND_R0 = 48, -76          # 손을 제자리에서 뒤집을 때 손 뼈의 회전(편집기의 "이 뼈 좌우 뒤집기"가 넣는 값)
# 손을 소매 밖으로 당겨요(아래팔 방향으로. 소매에 가려 잘 안 보여서, 사용자 요청 2026-12-08): 왼손 10px, 오른손 18px
# 2026-12-21 [사용자가 박수 손 그림을 줌]: 손을 뒤집는 대신 박수 손 그림(hand_l/hand_r 의 clap)으로 바꿔 끼워요.
CLAP_HAND = {"hand_l": 0, "hand_r": 0, "hand_l.t": [-5.4, 8.4], "hand_r.t": [11.3, 14.0]}
CLAP_HAND0 = {"hand_l": 0, "hand_r": 0, "hand_l.t": [0, 0], "hand_r.t": [0, 0]}
CLAP_SLOTS = ["hand_l", "forearm_l", "cloth_lower_l", "hand_r", "forearm_r", "cloth_lower_r"]


def clap_arms(ul, fl, ur, fr, snap):
    """snap: 손목 스냅(도). + 면 두 손이 서로 쪽으로 꺾이고(칠 때), - 면 뒤로 젖혀져요(벌릴 때)."""
    return P(CLAP_HAND, {"upperarm_l": ul, "forearm_l": fl - LEAN_FL, "upperarm_r": ur, "forearm_r": fr - LEAN_FR, "forearm_r.t": [0, 25],
                         "hand_l": SNAP_L * snap, "hand_r": SNAP_R * snap})


SNAP_L, SNAP_R = 1, -1
# 2026-12-21 [사용자가 편집기에서 clap_stand_init 의 0.5초 키를 고침]: 닫은 손은 그 키(아래팔 -165.5, -158.7), 벌린 손은 0.34초 키.
# 박수 4종이 모두 이 둘 사이를 오가요(전에는 반복할 때 조금만 벌렸어요).
CLAP_C = clap_arms(-8, -119.5, -22, -209.7, 10)  # 손이 맞닿음 (닫음)
CLAP_W = clap_arms(-15, -136, -14, -194, -20)    # 벌림
CLAP_O = CLAP_W
CLAP_FACE = {"face": [(0, "smile")], "hand_l": [(0, "clap_back")], "hand_r": [(0, "clap_palm")]}


def clap_loop(name, base, y0):
    """박수 네 번(0.3초에 한 번)에 고개가 한 번 좌우로 오가요. 벌릴 때 몸이 살짝 들려요."""
    fr = []
    for i in range(9):
        t = round(i * 0.15, 3)
        sway = 3 * (1 if i in (0, 8) else -1 if i == 4 else 0.7 if i in (1, 7) else -0.7 if i in (3, 5) else 0)
        fr.append((t, P(base, CLAP_C if i % 2 == 0 else CLAP_O,
                        {"head": -sway, "body": 2 + sway * 0.4, "root.t": [0, y0 - (0 if i % 2 == 0 else 3)]})))
    return anim(name, 1.2, True, fr, swaps=CLAP_FACE, off=["blink"], orders={s: [(0, "front")] for s in CLAP_SLOTS}), fr[0][1]


def clap_init(name, start, first, y0, base):
    """start 자세에서 손을 올려 크게 벌렸다가 첫 박수(first = 반복 동작의 첫 자세)까지."""
    wide = P(base, CLAP_W, {"head": -2, "body": 1, "root.t": [0, y0 - 4]})
    return anim(name, 0.5, False, [(0, start), (0.34, wide), (0.5, first)],
                swaps={"face": [(0, "smile")], "hand_l": [(0, "default"), (0.12, "clap_back")], "hand_r": [(0, "default"), (0.12, "clap_palm")]}, off=["blink"],
                orders={s: [(0.12, "front")] for s in CLAP_SLOTS})


# 서서: stand 의 첫 자세에서 시작해요(손은 0.12초에 박수 손 그림으로 바꿔요)
A["clap_stand"], c0 = clap_loop("clap_stand", {}, 0)
st = P(STAND0, CLAP_HAND0, {"forearm_r.t": [0, 0]})
A["clap_stand_init"] = clap_init("clap_stand_init", st, c0, 0, {})

# 앉아서: sit 의 첫 자세에서 시작. sit 은 위팔(_l)을 뒤집어 쓰니까, 같은 자리에 오는 안 뒤집은 값으로 바꿔 적어요
A["clap_sit"], c0 = clap_loop("clap_sit", SEAT, 70)
st = P(SIT0, CLAP_HAND0, {"upperarm_l.s": [1, 1], "upperarm_l": SIT0["upperarm_l"] - 2 * LEAN_AL,
                          "forearm_l": -SIT0["forearm_l"], "forearm_r.t": [0, 0]})
A["clap_sit_init"] = clap_init("clap_sit_init", st, c0, 70, SEAT)

# ---------- sit_hum (앉아서), stand_hum (서서). 예전 이름은 hum, hum2 [사용자 2026-12-21: 이름만 봐도 알게] ----------
a = P(SEAT, SIT_ARMS, {"body": -4, "head": -5})
b = P(SEAT, SIT_ARMS, {"body": 4, "head": 5})
A["hum_sit"] = anim("hum_sit", 2.0, True, [(0, a), (1.0, b), (2.0, a)],
                swaps={"face": [(0, "smile")]}, off=["blink"])

a = {"body": -4, "head": -6, "upperarm_l": 12, "upperarm_r": 2, "forearm_l": 6, "root.t": [-6, 0]}
m = {"body": 0, "head": 0, "upperarm_l": 6, "upperarm_r": -6, "root.t": [0, -5]}
b = {"body": 4, "head": 6, "upperarm_l": -2, "upperarm_r": -12, "forearm_r": -6, "root.t": [6, 0]}
A["hum_stand"] = anim("hum_stand", 2.0, True, [(0, a), (0.5, m), (1.0, b), (1.5, m), (2.0, a)],
                      swaps={"face": [(0, "smile")]}, off=["blink"])

# ---------- eat (먹기) → eat_end (평범한 것을 먹었을 때: 손을 내림) / eat_yummy (맛있는 것을 먹었을 때) ----------
# 예전 eat(2.6초)을 2.15초에서 둘로 나눴어요 [사용자 2026-12-21]. eat 은 손을 입 앞에 든 채(E_UP) 끝나고, 뒤의 둘이 거기서 시작해요.
E_UP = {"upperarm_l": -22, "forearm_l": -152, "head": 4}
E_MID = {"upperarm_l": -20, "forearm_l": -128, "head": 0}
E_EYES = P(lids(0.85), gaze(2, 7))      # 먹을 것을 든 손을 봐요
A["eat"] = anim("eat", 2.15, False, [
    (0, {}),
    (0.45, E_UP), (0.75, E_UP),
    (1.0, E_MID),
    (1.25, E_UP), (1.5, E_UP),
    (1.75, E_MID),
    (2.0, E_UP), (2.15, E_UP),
], swaps={"face": [(0, "default"), (0.4, "ah"), (0.75, "default"), (0.9, "oh"), (1.05, "default"),
                   (1.2, "ah"), (1.5, "default"), (1.65, "oh"), (1.8, "default"), (1.95, "ah")],
          "hand_l": [(0, "default"), (0.2, "fist_back")]},
   extra=eyes(lid=[(0, 1), (0.45, 0.85), (2.15, 0.85)], look=[(0, (0, 0)), (0.45, (2, 7)), (2.15, (2, 7))]))
# 다 먹고 손을 내리며 다시 앞을 봐요
A["eat_end"] = anim("eat_end", 0.45, False, [(0, P(E_UP, E_EYES)), (0.45, {})],
                    swaps={"face": [(0, "ah"), (0.05, "default")], "hand_l": [(0, "fist_back"), (0.2, "default")]})

# ---------- pet (쓰다듬는 손 7장과 맞춤: 한 번 쓰다듬기 = 7장, 4~5번째 장(f3~f4)에 가장 눌림. 두 번을 한 바퀴로, 좌우로 번갈아 기움) ----------
PU = {"head.t": [0, -3], "body.s": [0.99, 1.02], "root.t": [0, 0]}
PO = {"head.t": [0, -6], "body.s": [0.98, 1.03], "root.t": [0, 0]}


def pdown(sg):
    return {"head.t": [3 * sg, 15], "head": 7 * sg, "body": 2 * sg, "body.s": [1.05, 0.93], "root.t": [4 * sg, 0],
            "upperarm_l": 10, "upperarm_r": -10, "forearm_l": 6, "forearm_r": -6}


A["pet"] = anim("pet", pf(14), True, [
    (0, PU), (pf(3), pdown(1)), (pf(4), P(pdown(1), {"head": 8})), (pf(6), P(PO, {"head": -2})), (pf(7), PU),
    (pf(10), pdown(-1)), (pf(11), P(pdown(-1), {"head": -8})), (pf(13), P(PO, {"head": 2})), (pf(14), PU),
], swaps={"face": [(0, "smile")]}, off=["blink"])

# ---------- cheer ----------
CH_LO = {"upperarm_l": 42, "forearm_l": 84, "upperarm_r": -38, "forearm_r": -84}
CH_HI = {"upperarm_l": 78, "forearm_l": 96, "upperarm_r": -72, "forearm_r": -96, "root.t": [0, -12]}
A["cheer"] = anim("cheer", 1.8, False, [
    (0, {}), (0.3, CH_LO), (0.5, CH_HI), (0.75, CH_LO), (0.95, CH_HI), (1.2, CH_LO), (1.4, CH_LO), (1.8, {}),
], swaps={"face": [(0, "default"), (0.2, "smile"), (1.6, "default")],
          "hand_l": [(0, "default"), (0.15, "fist_palm"), (1.65, "default")],
          "hand_r": [(0, "default"), (0.15, "fist_palm"), (1.65, "default")]}, off=["blink"],
    # 먼 팔의 주먹이 앞머리에 가려지지 않게 아래팔·손을 맨 앞으로 [사용자 2026-12-21]
    orders={x: [(0, "default"), (0.15, "front"), (1.65, "default")] for x in R_FORE})

# ---------- talk (서서 웃는 얼굴로, 팔은 천천히 한 번씩만) ----------
T0 = dict(STAND0)
T1 = {"head": 3, "body": -1, "upperarm_r": -20, "forearm_r": -34}
T2 = {"head": -2, "body": 1, "upperarm_r": -6, "forearm_r": -8, "upperarm_l": 4}
T3 = {"head": 2, "body": 0, "upperarm_l": 12, "forearm_l": 26, "upperarm_r": -2}
A["talk"] = anim("talk", 4.0, True, [(0, T0), (1.0, T1), (2.0, T2), (3.0, T3), (4.0, T0)],
    swaps={"face": [(0, "smile"), (0.5, "ah"), (0.7, "smile"), (1.3, "ee"), (1.5, "ah"), (1.7, "smile"),
                    (2.4, "ah"), (2.6, "smile"), (3.2, "oh"), (3.4, "ah"), (3.6, "smile")]}, off=["blink"])

# ---------- stretch ----------
# 뒤집어 둔 가까운 팔은 내려서 같은 자리에서 되뒤집은 다음 들어 올려요(휙 튀지 않게)
ARMS_DN_F = P(near(2 * LEAN_AL, 0), {"upperarm_r": 0, "forearm_r": -6, "body": 1, "head": 0})
ARMS_DN = {"upperarm_l": 0, "forearm_l": 0, "upperarm_r": 0, "forearm_r": -6, "body": 1, "head": 0}
ST_UP = {"upperarm_l": 116, "forearm_l": 10, "upperarm_r": -110, "forearm_r": -10, "body": -7, "head": -8}
ST_UP2 = {"upperarm_l": 124, "forearm_l": 16, "upperarm_r": -118, "forearm_r": -16, "body": -9, "head": -10, "body.s": [1, 1.03]}
A["stretch"] = anim("stretch", 3.2, False, [
    (0, WORK0), (0.35, P(SEAT, ARMS_DN_F)), (0.38, P(SEAT, ARMS_DN)), (0.95, P(SEAT, ST_UP)), (1.5, P(SEAT, ST_UP2)),
    (2.1, P(SEAT, ST_UP)), (2.7, P(SEAT, ARMS_DN)), (2.73, P(SEAT, ARMS_DN_F)), (3.2, WORK0),
], swaps={"face": [(0, "default"), (0.5, "calm"), (2.6, "default")],
          "hand_l": [(0, "default"), (0.5, "fist_palm"), (2.6, "default")],
          "hand_r": [(0, "default"), (0.5, "fist_palm"), (2.6, "default")]}, off=["blink"],
   # work 의 눈(아래를 봄)에서 시작해 스르르 감고(0.5초에 감은 눈 그림), 끝에 천천히 떠서 다시 손을 봐요
   extra=eyes(lid=[(0, 0.85), (0.2, 0.85), (0.5, 0.15), (2.6, 0.15), (2.95, 0.6), (3.2, 0.85)],
              look=[(0, (5, 6)), (0.4, (0, 0)), (2.8, (0, 0)), (3.2, (5, 6))]))

# ---------- wave (손 흔들기: 가까운 쪽 팔. 먼 쪽 팔은 머리카락에 가려요) ----------
WV = {"upperarm_l": 112, "upperarm_r": 4}
a = P(WV, {"forearm_l": 4, "head": -3, "body": -1})
b = P(WV, {"forearm_l": 40, "head": 3, "body": 1})
A["wave"] = anim("wave", 2.0, True, [(0, a), (0.5, b), (1.0, a), (1.5, b), (2.0, a)],
                 swaps={"face": [(0, "smile")], "hand_l": [(0, "open")]}, off=["blink"])

# ---------- play_piano (두 팔을 앞으로 뻗어 번갈아 누름) ----------
PA = P(SEAT, near(-26, 30), {"upperarm_r": -32, "forearm_r": -34})
# 건반 쪽 아래를 보고, 누르는 손을 따라 시선이 조금 움직여요
a = P(PA, {"forearm_l": 24, "forearm_r": -44, "body": 5, "head": 4}, lids(0.85), gaze(6, 6))
b = P(PA, {"forearm_l": 40, "forearm_r": -28, "body": 2, "head": -1}, lids(0.85), gaze(3, 6))
A["play_piano"] = anim("play_piano", 0.8, True, [(0, a), (0.4, b), (0.8, a)],
                       swaps={"hand_l": [(0, "open")], "hand_r": [(0, "open")]})

# ---------- fall (떨어지는 중), splat (바닥에 철푸덕) ----------
# carried 에서 놓으면: fall(반복, 앱이 아래로 옮김) → 바닥에 닿을 때 splat(한 번, 엎어진 채 멈춤) → splat_to_stand / splat_to_sob
def fall_pose(k):
    """carried 와 같은 자리·기울기에서 팔다리·머리카락이 위로 쏠려요. k = 허우적거림(-1~1).
    먼 쪽 팔은 앞으로 뻗고, 오른쪽 트윈테일은 뒤집어 위로 날려요(사용자가 편집기로 잡은 첫 자세, 2026-12-14)."""
    p = carried_pose(55, 0)
    p.update(legs(30 + 14 * k, 50 - 20 * k, 44 - 14 * k, 40 + 20 * k))
    p.update({"head": -6, "upperarm_l": 96 + 16 * k, "forearm_l": 14 + 10 * k, "upperarm_r": -92.7 - 12 * k, "forearm_r": 12 - 10 * k,
              "hair_tail_l_1": 60 + 6 * k, "hair_tail_l_2": 26, "hair_tail_l_3": 14,
              "hair_tail_r_1.s": [-1, 1], "hair_tail_r_1": 121.2 + 6 * k, "hair_tail_r_2": 26, "hair_tail_r_3": 14,
              "cloth_skirt_l_1": 12, "cloth_skirt_r_1": 12})
    return p


A["fall"] = anim("fall", 0.4, True, [(0, fall_pose(1)), (0.2, fall_pose(-1)), (0.4, fall_pose(1))],
                 swaps={"face": [(0, "surprised")], "hand_l": [(0, "open")], "hand_r": [(0, "open")]}, off=["blink", "hair_sway"],
                 orders={x: [(0, R_ARM_UP)] for x in R_ARM})

# 엎어진 자세: 뿌리를 앞으로 90도 눕혀요(머리가 오른쪽). 얼굴을 바닥에 박고, 가까운 팔은 접어 얼굴 앞에, 먼 팔은 앞으로 뻗고,
# 가까운 다리는 무릎을 굽혀 끌어당긴 자세예요(사용자가 편집기로 잡은 splat 0.08초 자세, 2026-12-15).
FLAT = P(legs(10, 8, -12, 30), {"root": 90, "root.t": [-360, -215], "head": -48.8, "head.t": [7, -31.7],
                                "thigh_l": -57, "shin_l": 67.8, "thigh_l.t": [44.1, 0],
                                "upperarm_l": -73, "forearm_l": -96.5, "upperarm_l.t": [12.4, 0],
                                "upperarm_r": -115, "forearm_r": -27, "upperarm_r.t": [-1.4, -20.3], "hand_r": 34.7, "hand_r.t": [4.3, 22.2],
                                "hair_tail_l_1": -8, "hair_tail_l_2": -5.1, "hair_tail_l_3": 39.1,   # 바닥에 닿은 뒤(0.34초)의 모양 그대로 둬요(사용자, 2026-12-17·19)
                                "hair_tail_r_1": 30, "hair_tail_r_2": 20})
SPLAT_SW = {"face": [(0, "surprised"), (0.08, "ouch")], "hand_l": [(0, "open"), (0.08, "relax")], "hand_r": [(0, "open"), (0.08, "default")]}
A["splat"] = anim("splat", 1.6, False, [
    (0, fall_pose(0)),                                   # fall 의 가운데 자세 그대로(이어 틀 때 안 튀게)
    (0.08, P(FLAT, {"body.s": [0.84, 1.08], "hair_tail_l_1": 24, "hair_tail_l_2": 10, "hair_tail_l_3": 0})),
    (0.2, P(FLAT, {"root.t": [-360, -240], "body.s": [1.04, 0.98], "head": -40, "forearm_l": -84, "upperarm_r": -124, "shin_l": 54,
                   "hair_tail_l_1": 10, "hair_tail_l_2": 0, "hair_tail_l_3": -8})),
    (0.34, P(FLAT, {"body.s": [0.94, 1.03]})),          # 여기서 머리카락이 바닥에 닿아요. 이 뒤로는 머리카락이 안 움직여요
    (0.5, FLAT), (1.0, FLAT),
    (1.1, P(FLAT, {"forearm_l": -108, "head": -52, "shin_l": 60})), (1.25, P(FLAT, {"forearm_l": -92})), (1.6, FLAT),
], swaps=SPLAT_SW, off=["blink", "hair_sway"], orders={x: [(0, R_ARM_UP)] for x in R_ARM})

# ---------- sob (정강이를 양옆으로 벌려 주저앉아, 두 손으로 눈가를 비비며 엉엉) ----------
# 오른쪽 다리는 다른 앉는 자세처럼 뒤집어요. 먼 쪽 팔은 아래팔·손만 맨 앞에 그려요(위팔은 윗옷 뒤, 손은 얼굴·머리카락 앞).
SOB = P(legs(20, 80, -20, -80), {"root.t": [0, 128], "upperarm_l": 48, "upperarm_r": -52})
SOB_ORD = {x: [(0, "front")] for x in R_FORE}


def sob_pose(k, up):
    """k = 손을 번갈아 비비기(-1~1), up = 들썩임(0~1)"""
    return P(SOB, {"forearm_l": 154 + 7 * k, "forearm_r": -154 + 7 * k, "head": 8 - 8 * up, "body": 2 - 3 * up,
                   "head.t": [4, 26 - 8 * up], "body.s": [1.03 - 0.04 * up, 0.96 + 0.06 * up],
                   "upperarm_l.t": [0, -20 - 6 * up], "upperarm_r.t": [0, -20 - 6 * up]})


SOB0 = sob_pose(1, 0)
SOB_SW = {"face": [(0, "crying")], "hand_l": [(0, "fist_back")], "hand_r": [(0, "fist_back")]}
A["sob"] = anim("sob", 0.9, True, [(0, SOB0), (0.18, sob_pose(-1, 1)), (0.32, sob_pose(1, 0.6)), (0.46, sob_pose(-1, 1)),
                                   (0.6, sob_pose(1, 0.6)), (0.9, SOB0)], swaps=SOB_SW, off=["blink"], orders=SOB_ORD)

# ---------- sulk (삐짐: 두 손을 허리에 얹고 눈을 반쯤 내리깔고 고개를 홱 돌림. 가끔 슬쩍 쳐다봄) ----------
# 얼굴은 내내 sulk(찌푸린 눈썹·삐죽 내민 입·볼), 눈꺼풀 0.6 [사용자 2026-12-19]. 슬쩍 볼 때도 0.6 그대로 [사용자 2026-12-20].
# 눈꺼풀 뼈가 없는 캐릭터는 눈을 뜬 채로 눈썹·입만 바뀌어요.
SK = {"upperarm_l": 22, "forearm_l": -66, "upperarm_r": -22, "forearm_r": 66, "body": -3, **lids(0.6)}
a = P(SK, {"head": -11, "head.t": [0, 0], "root.t": [0, 0]})
A["sulk"] = anim("sulk", 3.0, True, [
    (0, a), (1.5, P(a, {"head": -9})), (1.75, P(SK, {"head": 2, "body": -1})), (2.3, P(SK, {"head": 3, "body": -1})),
    (2.42, P(SK, {"head": -15, "head.t": [0, -6], "root.t": [0, -8], "body": -5})), (2.6, a), (3.0, a),
], swaps={"face": [(0, "sulk")], "hand_l": [(0, "fist_back")], "hand_r": [(0, "fist_back")]}, off=["blink"])

# ---------- sing (가까운 손에 마이크를 들고 입 앞에, 먼 팔을 흔들며 좌우로 기우뚱. 오래(2~4분) 틀어 두는 반복 구간) ----------
# sing_init(서 있다가 마이크를 듦) → sing(9.6초 반복: 0.6초 박자, 네 소절이 조금씩 달라요) → sing_end(내림). 표정은 웃음만 [사용자].
MIC = {"upperarm_l": -26, "forearm_l": -150}
# 마이크를 입 앞으로 접어 든 손(내각)은 mic_back, 바깥으로 든 손(외각)은 mic_palm. 안쪽을 가리키는 손은 point_back. [사용자 2026-12-21: 그림을 더함]
SING_SW = {"face": [(0, "smile")], "hand_l": [(0, "mic_back")], "hand_r": [(0, "fist_side")]}


def sing():
    SW = [(-4, -6, -6, 0), (0, 0, 0, -6), (4, 5, 6, 0), (0, 0, 0, -6)]         # 박자마다 (몸통, 머리, 옆으로, 위로)
    ARM = [[(-44, -20), (-70, -12), (-96, -6), (-70, -12)],                    # 1·2소절: 먼 팔을 옆으로 벌려 흔듦
           [(-44, -20), (-70, -12), (-96, -6), (-70, -12)],
           [(-84, -46), (-100, -4), (-84, -46), (-100, -4)],                   # 3소절: 옆으로 뻗어 박자에 맞춰 접었다 폄 (높이 들면 머리카락에 가려요)
           [(-10, -8), (-16, -30), (-10, -8), (-16, -30)]]                     # 4소절: 내리고 박자만 탐
    fr = []
    for i in range(17):
        j = i % 16
        bd, hd, x, y = SW[j % 4]
        ur, fo = ARM[j // 4][j % 4]
        fr.append((round(0.6 * i, 3), P(MIC, {"body": bd, "head": hd, "root.t": [x, y], "upperarm_r": ur, "forearm_r": fo})))
    return fr


SING_FR = sing()
A["sing"] = anim("sing", 9.6, True, SING_FR, swaps=SING_SW, off=["blink"])
A["sing_init"] = anim("sing_init", 0.5, False, [(0, STAND0), (0.5, SING_FR[0][1])],
                      swaps={"face": [(0, "default"), (0.3, "smile")], "hand_l": [(0, "default"), (0.15, "mic_back")],
                             "hand_r": [(0, "default"), (0.3, "fist_side")]}, off=["blink"])
A["sing_end"] = anim("sing_end", 0.5, False, [(0, SING_FR[0][1]), (0.5, STAND0)],
                     swaps={"face": [(0, "smile"), (0.3, "default")], "hand_l": [(0, "mic_back"), (0.35, "default")],
                            "hand_r": [(0, "fist_side"), (0.2, "default")]}, off=["blink"])

# ---------- cheer2 (응원: 두 주먹을 쭉쭉 뻗으며 좌우로 뜀. 반복. 먼 쪽 팔은 머리카락에 안 가리게 옆으로 뻗어요. 표정은 > < 만 [사용자]) ----------
C_LO = {"upperarm_l": 92, "forearm_l": 64, "upperarm_r": -64, "forearm_r": -62, "root.t": [0, 0], "body.s": [1.03, 0.97]}
C_HI = {"upperarm_l": 126, "forearm_l": 6, "upperarm_r": -104, "forearm_r": -8, "root.t": [0, -28], "body.s": [0.98, 1.03]}
A["cheer_jump"] = anim("cheer_jump", 1.2, True, [
    (0, P(C_LO, {"body": 0, "head": 0})), (0.15, P(C_HI, {"body": -5, "head": -5, "root.t": [-8, -28]})),
    (0.3, P(C_LO, {"body": -2, "head": -2})), (0.45, P(C_HI, {"body": -5, "head": -5, "root.t": [-8, -28]})),
    (0.6, P(C_LO, {"body": 0, "head": 0})), (0.75, P(C_HI, {"body": 5, "head": 5, "root.t": [8, -28]})),
    (0.9, P(C_LO, {"body": 2, "head": 2})), (1.05, P(C_HI, {"body": 5, "head": 5, "root.t": [8, -28]})),
    (1.2, P(C_LO, {"body": 0, "head": 0})),
], swaps={"face": [(0, "pet")], "hand_l": [(0, "fist_palm")], "hand_r": [(0, "fist_palm")]}, off=["blink"],
    # cheer 와 같이 먼 팔의 주먹이 앞머리에 가려지지 않게 아래팔·손을 맨 앞으로 [사용자 2026-12-21]
    orders={x: [(0, "front")] for x in R_FORE})

# ---------- eat_yummy (맛있는 것을 먹고 좋아함: 두 손을 얼굴 옆에 펴 들고 오물오물, 좌우로 기우뚱하다 폴짝. 예전 이름 yummy) [사용자 요청 2026-12-21] ----------
# eat 의 끝(손을 입 앞에 든 자세)에서 시작해 stand 의 첫 자세로 끝나요 [사용자: 앞뒤가 자연스럽게 이어지게].
# 얼굴은 웃는 눈(smile)에 입만 오물오물(face.mouth 를 sulk 의 다문 입 ↔ smile 로 번갈아). 먼 쪽 아래팔·손은 얼굴 앞에 그려요.
CHEEK = {"upperarm_l": 58, "forearm_l": 92, "upperarm_r": -62, "forearm_r": -92}
YL = P(CHEEK, {"body": -5, "head": -7, "root.t": [-8, 0], "body.s": [1.03, 0.97]})
YR = P(CHEEK, {"body": 5, "head": 7, "root.t": [8, 0], "body.s": [1.03, 0.97]})
YM = P(CHEEK, {"body": 0, "head": 0, "root.t": [0, -10], "body.s": [0.99, 1.02]})
YJ = {"upperarm_l": 118, "forearm_l": 12, "upperarm_r": -112, "forearm_r": -12, "root.t": [0, -38], "head": -4, "body.s": [0.97, 1.05]}
# 내려올 때: 발이 닿으며 살짝 눌렸다가(팔은 반쯤 내려옴) 펴지며 서요
YLAND = {"upperarm_l": 20, "forearm_l": 6, "upperarm_r": -18, "forearm_r": -6, "root.t": [0, 5], "head": 2, "body.s": [1.04, 0.96]}
A["eat_yummy"] = anim("eat_yummy", 2.9, False, [
    (0, E_UP), *over([(0.3, YM), (0.5, YL), (0.7, YM), (0.9, YR), (1.1, YM), (1.3, YL), (1.5, YM), (1.7, YR),
    (1.85, P(CHEEK, {"root.t": [0, 8], "body.s": [1.05, 0.94]})), (2.05, YJ), (2.2, P(YJ, {"root.t": [0, -30]})),
    (2.45, YLAND), (2.9, STAND0)], forearm_l=-360),
], swaps={"face": [(0, "ah"), (0.1, "smile"), (2.0, "pet"), (2.6, "default")],
          "face.mouth": [(0, "default"), (0.1, "sulk"), (0.6, "smile"), (0.8, "sulk"), (1.0, "smile"), (1.2, "sulk"), (1.4, "smile"),
                         (1.6, "sulk"), (1.8, "default")],
          "hand_l": [(0, "fist_back"), (0.15, "open"), (2.6, "default")],
          "hand_r": [(0, "default"), (0.2, "open"), (2.6, "default")]}, off=["blink"],
   orders={x: [(0, "default"), (0.25, "front"), (1.95, "default")] for x in R_FORE},
   extra=eyes(lid=[(0, 0.85), (0.1, 1)], look=[(0, (2, 7)), (0.1, (0, 0))]))

# ---------- eat_yummy 의 다른 판 셋 [사용자 요청 2026-12-21: 여러 개 해 보고 고르기] ----------
# 셋 다 eat 의 끝(손을 입 앞에 든 자세)에서 시작해 stand 의 첫 자세로 끝나요.
Y_IN = {"face": [(0, "ah"), (0.1, "smile")], "hand_l": [(0, "fist_back")]}
Y_EYES = eyes(lid=[(0, 0.85), (0.1, 1)], look=[(0, (2, 7)), (0.1, (0, 0))])
CHEW = [(0, "default"), (0.1, "sulk"), (0.6, "smile"), (0.8, "sulk"), (1.0, "smile"), (1.2, "sulk"), (1.4, "smile"), (1.6, "sulk"), (1.8, "smile")]

# eat_yummy_nod: 두 손을 입가에 모으고 고개를 끄덕끄덕
# 손 자리는 사용자가 편집기에서 고친 0.3초 키 그대로예요 [사용자 2026-12-21]. 먼 팔(_r)은 가까운 팔(_l) 뒤에 그려요 [사용자: 오른팔이 왼팔보다 앞에 있으면 안 돼요].
MOUTH2 = {"upperarm_l": -47.8, "forearm_l": -152, "upperarm_r": -17.4, "forearm_r": 203.2}
R_FORE_MID = "above:forearm_l_joint_line"      # 몸·얼굴보다는 앞, 가까운 팔보다는 뒤
# 고개만 끄덕여요. 몸은 아주 조금만 따라가요 [사용자 2026-12-21: 몸 전체가 꿍실대지 않게]
N_UP = P(MOUTH2, {"head": -3, "head.t": [0, -1], "body": 0})
N_DN = P(MOUTH2, {"head": 9, "head.t": [0, 2], "body": 1})
A["eat_yummy_nod"] = anim("eat_yummy_nod", 2.6, False, [
    (0, E_UP), (0.3, N_UP), (0.55, N_DN), (0.8, N_UP), (1.05, N_DN), (1.3, N_UP), (1.55, N_DN), (1.8, N_UP), (2.1, N_UP), (2.6, STAND0),
], swaps={"face": Y_IN["face"] + [(2.35, "default")], "face.mouth": CHEW + [(2.35, "default")],
          "hand_l": [(0, "fist_back"), (2.35, "default")], "hand_r": [(0, "default"), (0.2, "fist_back"), (2.35, "default")]}, off=["blink"],
   orders={x: [(0, "default"), (0.2, R_FORE_MID), (2.3, "default")] for x in R_FORE}, extra=Y_EYES)

# eat_yummy_cheek: 두 손으로 볼을 받치고(꽃받침) 좌우로 느긋하게 갸웃갸웃
# 팔·손 자리와 손 그림(clap)은 사용자가 편집기에서 고친 0.35초 키 그대로예요 [사용자 2026-12-21]. 볼받침 손 그림은 따로 안 만들어요.
CUP = {"upperarm_l": 30.6, "forearm_l": 152.9, "upperarm_r": -34.8, "forearm_r": -137.1, "forearm_r.t": [0, 21],
       "hand_l": -40.3, "hand_l.t": [0, 18.6], "hand_r": 16.4, "hand_r.t": [3.5, 8.5]}
C_L = P(CUP, {"head": -8, "body": -3, "root.t": [-4, 0], "body.s": [1.02, 0.98]})
C_R = P(CUP, {"head": 8, "body": 3, "root.t": [4, 0], "body.s": [1.02, 0.98]})
C_M = P(CUP, {"head": 0, "body": 0, "root.t": [0, -5], "body.s": [0.99, 1.02]})
A["eat_yummy_cheek"] = anim("eat_yummy_cheek", 3.0, False, [
    (0, E_UP), *over([(0.35, C_M), (0.7, C_L), (1.05, C_M), (1.4, C_R), (1.75, C_M), (2.1, C_L), (2.45, C_M), (3.0, STAND0)], forearm_l=-360),
], swaps={"face": Y_IN["face"] + [(2.75, "default")], "face.mouth": CHEW + [(2.0, "sulk"), (2.2, "smile"), (2.75, "default")],
          "hand_l": [(0, "fist_back"), (0.15, "clap_back"), (2.75, "default")], "hand_r": [(0, "default"), (0.2, "clap_palm"), (2.75, "default")]}, off=["blink"],
   orders={x: [(0, "default"), (0.25, "front"), (2.65, "default")] for x in R_FORE}, extra=Y_EYES)

# eat_yummy_jump: 두 주먹을 쥐고 방방 (네 번 뛰고 섬)
J_LO = {"upperarm_l": 42, "forearm_l": 84, "upperarm_r": -38, "forearm_r": -84, "root.t": [0, 6], "body.s": [1.05, 0.95]}
J_HI = {"upperarm_l": 96, "forearm_l": 40, "upperarm_r": -88, "forearm_r": -40, "root.t": [0, -34], "body.s": [0.97, 1.05]}
def _jump(lean): return [P(J_HI, {"body": lean, "head": lean, "root.t": [2 * lean, -34]}), P(J_LO, {"body": lean / 2, "head": lean / 2, "root.t": [2 * lean, 6]})]
JF = [(0.25, P(J_LO, {"head": 2}))]
for n, lean in enumerate([-4, 4, -4, 4]):
    hi, lo = _jump(lean)
    JF += [(round(0.43 + 0.36 * n, 2), hi), (round(0.61 + 0.36 * n, 2), lo)]
JF = [(0, E_UP), *over(JF + [(2.2, STAND0)], forearm_l=-360)]
A["eat_yummy_jump"] = anim("eat_yummy_jump", 2.2, False, JF,
   swaps={"face": [(0, "ah"), (0.1, "smile"), (0.3, "pet"), (1.85, "default")],
          "hand_l": [(0, "fist_back"), (0.15, "fist_palm"), (1.9, "default")], "hand_r": [(0, "default"), (0.15, "fist_palm"), (1.9, "default")]}, off=["blink"],
   extra=Y_EYES)

# ---------- sing_ask (노래 불러도 되는지 묻기: 가까운 손의 마이크를 바깥으로 어깨까지 들고, 먼 손으로 자신을 가리키며 갸웃) [사용자 요청 2026-12-21] ----------
# sing_ask_init(서 있다가) → sing_ask(대답을 기다리는 반복) → sing_ask_to_sing(허락받으면 sing 의 첫 자세로) / sing_ask_end(다시 서기).
# 자세와 입 모양은 사용자가 편집기에서 고친 첫 키 그대로예요 [사용자 2026-12-21]: 마이크는 어깨 옆에 낮게, 가리키는 손가락은 볼 옆까지.
# 얼굴은 동그란 눈(question)에 입만 웃는 입(face.mouth = smile). 먼 쪽 아래팔·손은 몸 앞에 그려요.
# 가리키는 팔은 위팔·아래팔을 조금 내려 잡고(upperarm_r.t, forearm_r.t), 손은 소매에 가려서 조금 당겨 꺼내요(hand_r.t).
ASK = {"upperarm_l": 0.8, "forearm_l": 109.6, "upperarm_r": -24, "forearm_r": 223, "hand_r.t": [14, 18],
       "upperarm_r.t": [0, 13.8], "forearm_r.t": [0, 30.5]}
ASK0 = P(ASK, {"head": -8, "body": -2, "root.t": [0, 0]})
ASK1 = P(ASK, {"head": -11, "body": -2, "root.t": [0, -5], "forearm_r": 229, "forearm_l": 114})
ASK_SW = {"face": [(0, "question")], "face.mouth": [(0, "smile")], "hand_l": [(0, "mic_palm")], "hand_r": [(0, "point_back")]}
ASK_ORD = {x: [(0, "front")] for x in R_FORE}
A["sing_ask"] = anim("sing_ask", 2.4, True, [(0, ASK0), (0.25, ASK1), (0.5, ASK0), (0.75, ASK1), (1.0, ASK0), (2.4, ASK0)],
                     swaps=ASK_SW, off=["blink"], orders=ASK_ORD)
A["sing_ask_init"] = anim("sing_ask_init", 0.5, False, [(0, STAND0), (0.5, ASK0)],
                          swaps={"face": [(0, "default"), (0.3, "question")], "face.mouth": [(0, "default"), (0.3, "smile")],
                                 "hand_l": [(0, "default"), (0.15, "mic_palm")], "hand_r": [(0, "default"), (0.2, "point_back")]}, off=["blink"],
                          orders={x: [(0, "default"), (0.25, "front")] for x in R_FORE})
A["sing_ask_end"] = anim("sing_ask_end", 0.5, False, [(0, ASK0), (0.5, STAND0)],
                         swaps={"face": [(0, "question"), (0.2, "default")], "face.mouth": [(0, "smile"), (0.2, "default")],
                                "hand_l": [(0, "mic_palm"), (0.35, "default")], "hand_r": [(0, "point_back"), (0.3, "default")]}, off=["blink"],
                         orders={x: [(0, "front"), (0.25, "default")] for x in R_FORE})
A["sing_ask_to_sing"] = anim("sing_ask_to_sing", 0.5, False, [(0, ASK0), *over([(0.5, SING_FR[0][1])], forearm_l=360, forearm_r=360)],
                             swaps={"face": [(0, "question"), (0.15, "smile")], "face.mouth": [(0, "smile"), (0.15, "default")],
                                    "hand_l": [(0, "mic_palm"), (0.25, "mic_back")], "hand_r": [(0, "point_back"), (0.2, "fist_side")]}, off=["blink"],
                             orders={x: [(0, "front"), (0.25, "default")] for x in R_FORE})

# ---------- 이어 주는 동작 (한 자세에서 다른 자세로, 반복 안 함) ----------
# 서 있는 쪽 끝은 stand 의 첫 자세와 같아요. 뒤집는 팔다리는 서 있는 자리에서 뒤집어 자리가 튀지 않게 해요(발끝·소매 방향만 바뀜).
def from_stand(name, dur, end, **kw):
    A[name] = anim(name, dur, False, [(0, stand_like(end)), (dur, end)], **kw)


def to_stand(name, dur, start, **kw):
    A[name] = anim(name, dur, False, [(0, start), (round(dur - 0.001, 3), stand_like(start)), (dur, STAND0)], **kw)


def chain(name, dur, start, end, **kw):
    A[name] = anim(name, dur, False, [(0, start), (dur, end)], **kw)


from_stand("stand_to_sit", 0.6, SIT0)
to_stand("sit_to_stand", 0.6, SIT0)
chain("sit_to_work", 0.35, SIT0, P(WORK0, WORK_EYES))
chain("work_to_sit", 0.35, P(WORK0, WORK_EYES), SIT0)
from_stand("stand_to_floor", 0.7, P(FLOOR0, WORK_EYES))
to_stand("floor_to_stand", 0.7, P(FLOOR0, WORK_EYES))
# 눈꺼풀이 스르르 내려오다 감은 눈 그림으로 / 가늘게 떴다가 다 떠요(뜬 눈 그림으로 바꾸는 때는 0.5초)
from_stand("stand_to_sleep", 1.0, SLEEP, swaps={"face": [(0, "default"), (0.4, "calm"), (0.9, "sleeping")]}, off=["blink"],
           extra=eyes(lid=[(0, 1), (0.1, 1), (0.4, 0.15), (1.0, 0.15)]))
to_stand("sleep_to_stand", 1.0, SLEEP, swaps={"face": [(0, "sleeping"), (0.3, "calm"), (0.5, "default")]}, off=["blink"],
         extra=eyes(lid=[(0, 0.12), (0.5, 0.12), (0.75, 0.55), (1.0, 1)]))
# 엎어진 데서: 일어나기, 주저앉아 울기(와 그 반대)
ARM_UP0 = {x: [(0, R_ARM_UP)] for x in R_ARM}
to_stand("splat_to_stand", 1.0, FLAT, swaps={"face": [(0, "ouch"), (0.8, "default")], "hand_l": [(0, "relax"), (0.5, "default")],
                                              "hand_r": [(0, "default")]}, off=["blink"],
         orders={x: [(0, R_ARM_UP), (0.6, "default")] for x in R_ARM})
SOB_IN = {"face": [(0, "default"), (0.25, "crying")], "hand_l": [(0, "default"), (0.3, "fist_back")], "hand_r": [(0, "default"), (0.3, "fist_back")]}
SOB_OUT = {"face": [(0, "crying"), (0.45, "default")], "hand_l": [(0, "fist_back"), (0.3, "default")], "hand_r": [(0, "fist_back"), (0.3, "default")]}
chain("splat_to_sob", 0.9, FLAT, SOB0, swaps={"face": [(0, "ouch"), (0.5, "crying")], "hand_l": [(0, "relax"), (0.5, "fist_back")], "hand_r": [(0, "default"), (0.5, "fist_back")]},
      off=["blink"], orders={x: [(0, R_ARM_UP), (0.5, "front" if x in R_FORE else "default")] for x in R_ARM})
chain("sob_to_splat", 0.7, SOB0, FLAT, swaps={"face": [(0, "crying"), (0.3, "ouch")], "hand_l": [(0, "fist_back"), (0.3, "relax")], "hand_r": [(0, "fist_back"), (0.3, "default")]},
      off=["blink"], orders={x: [(0, "front" if x in R_FORE else "default"), (0.3, R_ARM_UP)] for x in R_ARM})
# 서 있다가 / 의자에 앉아 있다가 주저앉아 울기(와 그 반대). 손이 얼굴 가까이 올라온 뒤에 아래팔을 맨 앞으로 올려요.
ORD_IN = {x: [(0, "default"), (0.35, "front")] for x in R_FORE}
ORD_OUT = {x: [(0, "front"), (0.25, "default")] for x in R_FORE}
from_stand("stand_to_sob", 0.7, SOB0, swaps=SOB_IN, off=["blink"], orders=ORD_IN)
to_stand("sob_to_stand", 0.7, SOB0, swaps=SOB_OUT, off=["blink"], orders=ORD_OUT)
# sit 은 가까운 위팔(_l)을 뒤집어 쓰니까, 같은 자리에 오는 안 뒤집은 값으로 바꿔 적어요(소매 방향만 바뀜)
SIT_U = P(SIT0, {"upperarm_l.s": [1, 1], "upperarm_l": SIT0["upperarm_l"] - 2 * LEAN_AL, "forearm_l": -SIT0["forearm_l"]})
chain("sit_to_sob", 0.7, SIT_U, SOB0, swaps=SOB_IN, off=["blink"], orders=ORD_IN)
A["sob_to_sit"] = anim("sob_to_sit", 0.7, False, [(0, SOB0), (0.699, SIT_U), (0.7, SIT0)], swaps=SOB_OUT, off=["blink"], orders=ORD_OUT)

if __name__ == "__main__":
    out = sys.argv[1]
    names = sys.argv[2:] or list(A)
    os.makedirs(out, exist_ok=True)
    for n in names:
        d = A[n]() if callable(A[n]) else A[n]
        open(os.path.join(out, n + ".json"), "w", encoding="utf-8", newline="\n").write(dump(d))
