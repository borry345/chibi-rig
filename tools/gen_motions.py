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


def anim(name, dur, loop, frames, swaps=None, off=None, curve="smooth", orders=None):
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
FPS = 12          # 이펙트 그림(방망이 14장)을 넘기는 빠르기. bonk 가 여기에 맞춰요.
PET_FPS = 16      # 쓰다듬는 손 7장을 넘기는 빠르기(사용자, 2026-12-15). pet 이 여기에 맞춰요.


def f(n):
    return round(n / FPS, 3)


def pf(n):
    return round(n / PET_FPS, 4)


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
# 의자에 앉은 하체 (work, sit, hum, stretch, play_piano 가 같이 씀): 허벅지는 앞으로 눕히고 정강이는 아래로
SEAT = P(legs(-83, 74, -78, 70), {"root.t": [0, 70]}, SKIRT)
# 키보드에 손 올린 팔 (앞으로 뻗음)
TYPE_ARMS = P(near(-8, 40), {"upperarm_r": -14, "forearm_r": -46})

# ---------- stand ----------
a = {"body": -1.2, "head": 1.0, "upperarm_l": 2.5, "upperarm_r": 1.5, "forearm_l": 1.5, "root.t": [-2, 0]}
b = {"body": 1.2, "head": -1.0, "upperarm_l": -1.5, "upperarm_r": -2.5, "forearm_r": -1.5, "root.t": [2, 0]}
A["stand"] = anim("stand", 4.0, True, [(0, a), (2.0, b), (4.0, a)])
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
A["work"] = anim("work", 0.5, True, [(0, a), (0.25, b), (0.5, a)])
WORK0 = a

# ---------- floor_work (바닥에 무릎을 모아 앉기) ----------
FLOOR = P(legs(-81, 138, -74, 132), {"root.t": [0, 176], "hair_tail_l_3": 10, "hair_tail_r_3": -10}, SKIRT)
FLOOR_ARMS = P(near(-6, 40), {"upperarm_r": -10})
a = P(FLOOR, FLOOR_ARMS, {"body": 5, "head": 4, "forearm_l": 34, "forearm_r": -44})
b = P(FLOOR, FLOOR_ARMS, {"body": 5, "head": 3, "forearm_l": 44, "forearm_r": -34})
A["floor_work"] = anim("floor_work", 0.5, True, [(0, a), (0.25, b), (0.5, a)])
FLOOR0 = a

# ---------- sit (두 손은 무릎 위) ----------
SIT_ARMS = P(near(-12, 8), {"upperarm_r": -6, "forearm_r": -6})
a = P(SEAT, SIT_ARMS, {"head": -2, "body": 1})
SIT0 = a
b = P(SEAT, SIT_ARMS, {"head": 2, "body": -1})
A["sit"] = anim("sit", 3.0, True, [(0, a), (1.5, b), (3.0, a)])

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
A["complete2"] = anim("complete2", 1.8, False, [
    (0, {}),
    (0.12, {"root.t": [0, 8], "body.s": [1.03, 0.96], "upperarm_r": 12, "forearm_r": -30, "upperarm_l": 8}),
    (0.34, P(V0, {"root.t": [6, -24], "upperarm_r": -66, "forearm_r": -4})),
    (0.5, P(V0, {"root.t": [6, 0], "body.s": [1.03, 0.97]})),
    (0.66, P(V0, {"root.t": [6, 0]})),
    (1.0, P(V0, {"root.t": [6, 0], "head": -7, "forearm_r": -16})),
    (1.4, P(V0, {"root.t": [6, 0]})),
    (1.8, {}),
], swaps={"face": [(0, "default"), (0.14, "smile"), (1.62, "default")],
          "hand_l": [(0, "default"), (0.14, "fist"), (1.62, "default")],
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
                  swaps={"face": [(0, "ah")], "hand_l": [(0, "fist")], "hand_r": [(0, "fist")]})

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
A["angry_m"] = anim("angry_m", 0.8, True, [(0, a), (0.2, b), (0.4, a), (0.6, b), (0.8, a)],
                    swaps={"face": [(0, "angry")], "hand_l": [(0, "fist")], "hand_r": [(0, "fist")]}, off=["blink"])

a = {"upperarm_l": 62, "forearm_l": 30, "upperarm_r": -112, "forearm_r": -10, "body": 6, "head": 5, "root.t": [0, 0], "body.s": [1.05, 0.94]}
b = {"upperarm_l": 116, "forearm_l": 8, "upperarm_r": -60, "forearm_r": -32, "body": -3, "head": -4, "root.t": [0, -30], "body.s": [0.98, 1.04]}
A["angry_l"] = anim("angry_l", 0.6, True, [(0, a), (0.15, b), (0.3, a), (0.45, b), (0.6, a)],
                    swaps={"face": [(0, "angry")], "hand_l": [(0, "fist")], "hand_r": [(0, "fist")]}, off=["blink"])

AN = {"upperarm_l": 16, "forearm_l": -10, "upperarm_r": -8, "forearm_r": 10, "body": 4}
DOWN = P(AN, legs(0, 0, 0, 0), {"root.t": [0, 4], "body.s": [1.04, 0.96], "head": 3})
UPL = P(AN, legs(-46, 84, 2, 0), {"root.t": [0, -6], "body.s": [1, 1.01], "head": 6, "upperarm_l": 22, "upperarm_r": -14})
UPR = P(AN, legs(2, 0, -46, 84), {"root.t": [0, -6], "body.s": [1, 1.01], "head": 0, "upperarm_l": 22, "upperarm_r": -14})
A["annoyed"] = anim("annoyed", 0.56, True, [(0, DOWN), (0.14, UPL), (0.28, DOWN), (0.42, UPR), (0.56, DOWN)],
                    swaps={"face": [(0, "angry")], "hand_l": [(0, "fist")], "hand_r": [(0, "fist")]}, off=["blink"])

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
# 손만 뒤집어요(손 뼈 hand_l/r, 사용자 요청 2026-12-08). 소매는 안 뒤집어요.
# 팔과 손은 동작 동안 맨 앞에 그려요(오른팔은 원래 몸 뒤에 있어요).
LEAN_FL, LEAN_FR = 46, -51          # 아래팔 그림이 기운 각도의 두 배(미쿠 그림에 맞춰 잰 값). 손을 아래팔 축으로 뒤집을 때 손 뼈의 회전
HAND_L0, HAND_R0 = 48, -76          # 손을 제자리에서 뒤집을 때 손 뼈의 회전(편집기의 "이 뼈 좌우 뒤집기"가 넣는 값)
# 손을 소매 밖으로 당겨요(아래팔 방향으로. 소매에 가려 잘 안 보여서, 사용자 요청 2026-12-08): 왼손 10px, 오른손 18px
FLIP_HAND = {"hand_l.s": [-1, 1], "hand_r.s": [-1, 1], "hand_l": LEAN_FL, "hand_r": LEAN_FR,
             "hand_l.t": [-5.4, 8.4], "hand_r.t": [11.3, 14.0]}
FLIP_HAND0 = {"hand_l.s": [-1, 1], "hand_r.s": [-1, 1], "hand_l": HAND_L0, "hand_r": HAND_R0, "hand_l.t": [0, 0], "hand_r.t": [0, 0]}
CLAP_SLOTS = ["hand_l", "forearm_l", "cloth_lower_l", "hand_r", "forearm_r", "cloth_lower_r"]


def clap_arms(ul, fl, ur, fr, snap):
    """snap: 손목 스냅(도). + 면 두 손이 서로 쪽으로 꺾이고(칠 때), - 면 뒤로 젖혀져요(벌릴 때)."""
    return P(FLIP_HAND, {"upperarm_l": ul, "forearm_l": fl - LEAN_FL, "upperarm_r": ur, "forearm_r": fr - LEAN_FR, "forearm_r.t": [0, 25],
                         "hand_l": LEAN_FL + snap, "hand_r": LEAN_FR - snap})


CLAP_C = clap_arms(-8, -97, -22, -233, 10)      # 손이 맞닿음
CLAP_O = clap_arms(-11, -118, -19, -212, -15)   # 조금 벌림
CLAP_W = clap_arms(-15, -136, -14, -194, -20)   # 치기 전에 크게 벌림
CLAP_FACE = {"face": [(0, "smile")], "hand_l": [(0, "default")], "hand_r": [(0, "default")]}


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
    return anim(name, 0.5, False, [(0, start), (0.34, wide), (0.5, first)], swaps=CLAP_FACE, off=["blink"],
                orders={s: [(0.12, "front")] for s in CLAP_SLOTS})


# 서서: stand 의 첫 자세에서 손만 제자리에서 뒤집은 것에서 시작해요
A["clap"], c0 = clap_loop("clap", {}, 0)
st = P(STAND0, FLIP_HAND0, {"forearm_r.t": [0, 0]})
A["clap_init"] = clap_init("clap_init", st, c0, 0, {})

# 앉아서: sit 의 첫 자세에서 시작. sit 은 위팔(_l)을 뒤집어 쓰니까, 같은 자리에 오는 안 뒤집은 값으로 바꿔 적어요
A["sit_clap"], c0 = clap_loop("sit_clap", SEAT, 70)
st = P(SIT0, FLIP_HAND0, {"upperarm_l.s": [1, 1], "upperarm_l": SIT0["upperarm_l"] - 2 * LEAN_AL,
                          "forearm_l": -SIT0["forearm_l"], "forearm_r.t": [0, 0]})
A["sit_clap_init"] = clap_init("sit_clap_init", st, c0, 70, SEAT)

# ---------- hum (앉아서), hum2 (서서) ----------
a = P(SEAT, SIT_ARMS, {"body": -4, "head": -5})
b = P(SEAT, SIT_ARMS, {"body": 4, "head": 5})
A["hum"] = anim("hum", 2.0, True, [(0, a), (1.0, b), (2.0, a)],
                swaps={"face": [(0, "smile")]}, off=["blink"])

a = {"body": -4, "head": -6, "upperarm_l": 12, "upperarm_r": 2, "forearm_l": 6, "root.t": [-6, 0]}
m = {"body": 0, "head": 0, "upperarm_l": 6, "upperarm_r": -6, "root.t": [0, -5]}
b = {"body": 4, "head": 6, "upperarm_l": -2, "upperarm_r": -12, "forearm_r": -6, "root.t": [6, 0]}
A["hum2"] = anim("hum2", 2.0, True, [(0, a), (0.5, m), (1.0, b), (1.5, m), (2.0, a)],
                 swaps={"face": [(0, "smile")]}, off=["blink"])

# ---------- eat ----------
E_UP = {"upperarm_l": -22, "forearm_l": -152, "head": 4}
E_MID = {"upperarm_l": -20, "forearm_l": -128, "head": 0}
A["eat"] = anim("eat", 2.6, False, [
    (0, {}),
    (0.45, E_UP), (0.75, E_UP),
    (1.0, E_MID),
    (1.25, E_UP), (1.5, E_UP),
    (1.75, E_MID),
    (2.0, E_UP), (2.15, E_UP),
    (2.6, {}),
], swaps={"face": [(0, "default"), (0.4, "ah"), (0.75, "default"), (0.9, "oh"), (1.05, "default"),
                   (1.2, "ah"), (1.5, "default"), (1.65, "oh"), (1.8, "default"), (1.95, "ah"), (2.2, "default")],
          "hand_l": [(0, "default"), (0.2, "fist"), (2.35, "default")]})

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
          "hand_l": [(0, "default"), (0.15, "fist"), (1.65, "default")],
          "hand_r": [(0, "default"), (0.15, "fist"), (1.65, "default")]}, off=["blink"])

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
          "hand_l": [(0, "default"), (0.5, "fist"), (2.6, "default")],
          "hand_r": [(0, "default"), (0.5, "fist"), (2.6, "default")]}, off=["blink"])

# ---------- wave (손 흔들기: 가까운 쪽 팔. 먼 쪽 팔은 머리카락에 가려요) ----------
WV = {"upperarm_l": 112, "upperarm_r": 4}
a = P(WV, {"forearm_l": 4, "head": -3, "body": -1})
b = P(WV, {"forearm_l": 40, "head": 3, "body": 1})
A["wave"] = anim("wave", 2.0, True, [(0, a), (0.5, b), (1.0, a), (1.5, b), (2.0, a)],
                 swaps={"face": [(0, "smile")], "hand_l": [(0, "open")]}, off=["blink"])

# ---------- play_piano (두 팔을 앞으로 뻗어 번갈아 누름) ----------
PA = P(SEAT, near(-26, 30), {"upperarm_r": -32, "forearm_r": -34})
a = P(PA, {"forearm_l": 24, "forearm_r": -44, "body": 5, "head": 4})
b = P(PA, {"forearm_l": 40, "forearm_r": -28, "body": 2, "head": -1})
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
SOB_SW = {"face": [(0, "crying")], "hand_l": [(0, "fist")], "hand_r": [(0, "fist")]}
A["sob"] = anim("sob", 0.9, True, [(0, SOB0), (0.18, sob_pose(-1, 1)), (0.32, sob_pose(1, 0.6)), (0.46, sob_pose(-1, 1)),
                                   (0.6, sob_pose(1, 0.6)), (0.9, SOB0)], swaps=SOB_SW, off=["blink"], orders=SOB_ORD)

# ---------- sulk (삐짐: 두 손을 허리에 얹고 눈을 반쯤 내리깔고 고개를 홱 돌림. 가끔 슬쩍 쳐다봄) ----------
# 얼굴은 내내 sulk(찌푸린 눈썹·삐죽 내민 입·볼), 눈꺼풀 0.6 [사용자 2026-12-19]. 슬쩍 볼 때만 눈을 조금 더 떠요.
# 눈꺼풀 뼈가 없는 캐릭터는 눈을 뜬 채로 눈썹·입만 바뀌어요.
def lids(v):
    return {"eyelid_l.s": [1, v], "eyelid_r.s": [1, v]}


SK = {"upperarm_l": 22, "forearm_l": -66, "upperarm_r": -22, "forearm_r": 66, "body": -3, **lids(0.6)}
a = P(SK, {"head": -11, "head.t": [0, 0], "root.t": [0, 0]})
A["sulk"] = anim("sulk", 3.0, True, [
    (0, a), (1.5, P(a, {"head": -9})), (1.75, P(SK, {"head": 2, "body": -1, **lids(0.85)})), (2.3, P(SK, {"head": 3, "body": -1, **lids(0.85)})),
    (2.42, P(SK, {"head": -15, "head.t": [0, -6], "root.t": [0, -8], "body": -5})), (2.6, a), (3.0, a),
], swaps={"face": [(0, "sulk")], "hand_l": [(0, "fist")], "hand_r": [(0, "fist")]}, off=["blink"])

# ---------- sing (가까운 손에 마이크를 들고 입 앞에, 먼 팔을 흔들며 좌우로 기우뚱. 오래(2~4분) 틀어 두는 반복 구간) ----------
# sing_init(서 있다가 마이크를 듦) → sing(9.6초 반복: 0.6초 박자, 네 소절이 조금씩 달라요) → sing_end(내림). 표정은 웃음만 [사용자].
MIC = {"upperarm_l": -26, "forearm_l": -150}
SING_SW = {"face": [(0, "smile")], "hand_l": [(0, "mic")], "hand_r": [(0, "open")]}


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
                      swaps={"face": [(0, "default"), (0.3, "smile")], "hand_l": [(0, "default"), (0.15, "mic")],
                             "hand_r": [(0, "default"), (0.3, "open")]}, off=["blink"])
A["sing_end"] = anim("sing_end", 0.5, False, [(0, SING_FR[0][1]), (0.5, STAND0)],
                     swaps={"face": [(0, "smile"), (0.3, "default")], "hand_l": [(0, "mic"), (0.35, "default")],
                            "hand_r": [(0, "open"), (0.2, "default")]}, off=["blink"])

# ---------- cheer2 (응원: 두 주먹을 쭉쭉 뻗으며 좌우로 뜀. 반복. 먼 쪽 팔은 머리카락에 안 가리게 옆으로 뻗어요. 표정은 > < 만 [사용자]) ----------
C_LO = {"upperarm_l": 92, "forearm_l": 64, "upperarm_r": -64, "forearm_r": -62, "root.t": [0, 0], "body.s": [1.03, 0.97]}
C_HI = {"upperarm_l": 126, "forearm_l": 6, "upperarm_r": -104, "forearm_r": -8, "root.t": [0, -28], "body.s": [0.98, 1.03]}
A["cheer2"] = anim("cheer2", 1.2, True, [
    (0, P(C_LO, {"body": 0, "head": 0})), (0.15, P(C_HI, {"body": -5, "head": -5, "root.t": [-8, -28]})),
    (0.3, P(C_LO, {"body": -2, "head": -2})), (0.45, P(C_HI, {"body": -5, "head": -5, "root.t": [-8, -28]})),
    (0.6, P(C_LO, {"body": 0, "head": 0})), (0.75, P(C_HI, {"body": 5, "head": 5, "root.t": [8, -28]})),
    (0.9, P(C_LO, {"body": 2, "head": 2})), (1.05, P(C_HI, {"body": 5, "head": 5, "root.t": [8, -28]})),
    (1.2, P(C_LO, {"body": 0, "head": 0})),
], swaps={"face": [(0, "pet")], "hand_l": [(0, "fist")], "hand_r": [(0, "fist")]}, off=["blink"])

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
chain("sit_to_work", 0.35, SIT0, WORK0)
chain("work_to_sit", 0.35, WORK0, SIT0)
from_stand("stand_to_floor", 0.7, FLOOR0)
to_stand("floor_to_stand", 0.7, FLOOR0)
from_stand("stand_to_sleep", 1.0, SLEEP, swaps={"face": [(0, "default"), (0.4, "calm"), (0.9, "sleeping")]}, off=["blink"])
to_stand("sleep_to_stand", 1.0, SLEEP, swaps={"face": [(0, "sleeping"), (0.3, "calm"), (0.8, "default")]}, off=["blink"])
# 엎어진 데서: 일어나기, 주저앉아 울기(와 그 반대)
ARM_UP0 = {x: [(0, R_ARM_UP)] for x in R_ARM}
to_stand("splat_to_stand", 1.0, FLAT, swaps={"face": [(0, "ouch"), (0.8, "default")], "hand_l": [(0, "relax"), (0.5, "default")],
                                              "hand_r": [(0, "default")]}, off=["blink"],
         orders={x: [(0, R_ARM_UP), (0.6, "default")] for x in R_ARM})
SOB_IN = {"face": [(0, "default"), (0.25, "crying")], "hand_l": [(0, "default"), (0.3, "fist")], "hand_r": [(0, "default"), (0.3, "fist")]}
SOB_OUT = {"face": [(0, "crying"), (0.45, "default")], "hand_l": [(0, "fist"), (0.3, "default")], "hand_r": [(0, "fist"), (0.3, "default")]}
chain("splat_to_sob", 0.9, FLAT, SOB0, swaps={"face": [(0, "ouch"), (0.5, "crying")], "hand_l": [(0, "relax"), (0.5, "fist")], "hand_r": [(0, "default"), (0.5, "fist")]},
      off=["blink"], orders={x: [(0, R_ARM_UP), (0.5, "front" if x in R_FORE else "default")] for x in R_ARM})
chain("sob_to_splat", 0.7, SOB0, FLAT, swaps={"face": [(0, "crying"), (0.3, "ouch")], "hand_l": [(0, "fist"), (0.3, "relax")], "hand_r": [(0, "fist"), (0.3, "default")]},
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
