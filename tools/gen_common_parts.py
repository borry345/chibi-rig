"""공용 표정·손 그림 묶음을 만들어요. (DESIGN.md 20장)

    python tools/gen_common_parts.py <불러온 캐릭터 폴더> examples/common_parts

불러온 캐릭터(표정·손 묶음이 있는 것)에서 바꿔 끼우는 그림과 자리를 뽑아 parts.json + PNG 로 적어요.
평소 그림(default)은 넣지 않아요: 받는 캐릭터의 그림을 그대로 쓰니까요.
"""
import json
import os
import shutil
import sys

GROUPS = ["face", "hand_l", "hand_r"]
EXTRAS = ["blush", "tears", "sweat", "anger"]


def center(rect):
    return [round(rect[0] + rect[2] / 2, 1), round(rect[1] + rect[3] / 2, 1)]


def main(src, dst):
    with open(os.path.join(src, "character.json"), encoding="utf-8-sig") as f:
        c = json.load(f)
    att = c["attachments"]
    bones = {b["name"]: b for b in c["bones"]}
    first = {s["name"]: s["attachment"] for s in c["slots"]}

    # 기준 자리: 받는 캐릭터에서 같은 규칙으로 구한 자리와 맞대요.
    eye = {side: center(att[first[f"eyewhite_{side}"]]["rect"]) for side in "lr"}
    mid = [round((eye["l"][0] + eye["r"][0]) / 2, 1), round((eye["l"][1] + eye["r"][1]) / 2, 1)]
    anchors = {"mouth": center(att[first["mouth"]]["rect"])}
    for side in "lr":
        anchors[f"eyelash_{side}"] = eye[side]
        anchors[f"eyewhite_{side}"] = eye[side]
        anchors[f"eyebrow_{side}"] = center(att[first[f"eyebrow_{side}"]]["rect"])
        anchors[f"hand_{side}"] = bones[f"hand_{side}"]["pivot"]
    for e in EXTRAS:
        anchors[e] = mid

    images, swaps = {}, {}
    for group in GROUPS:
        values = {}
        for value, slots in c["swaps"][group].items():
            if value == "default":
                continue
            out = {}
            for slot, name in slots.items():
                if name is None:
                    out[slot] = None
                elif name == first.get(slot):
                    out[slot] = "="
                else:
                    out[slot] = name
                    if name not in images:
                        a = att[name]
                        if a["type"] != "region":
                            raise SystemExit(f"{name}: 메시 그림은 공용으로 못 넣어요.")
                        # 그림 파일은 여러 붙임이 같이 쓸 수 있어요(같은 그림을 자리·크기만 달리해서).
                        file = a["image"].removeprefix("images/")
                        images[name] = {"file": file, "rect": a["rect"], "slot": slot}
                        if a.get("flip"):
                            images[name]["flip"] = True   # 좌우로 뒤집어 그리는 그림(반대쪽 손)
            values[value] = out
        swaps[group] = values

    if os.path.isdir(dst):
        shutil.rmtree(dst)
    for name, info in images.items():
        target = os.path.join(dst, info["file"])
        os.makedirs(os.path.dirname(target), exist_ok=True)
        shutil.copyfile(os.path.join(src, att[name]["image"]), target)
    with open(os.path.join(dst, "parts.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump({"anchors": anchors, "images": images, "swaps": swaps}, f, ensure_ascii=False, indent=1)
        f.write("\n")
    print(f"그림 {len({i["file"] for i in images.values()})}장(붙임 {len(images)}개), 묶음 {', '.join(f'{g} {len(v)}' for g, v in swaps.items())} → {dst}")


if __name__ == "__main__":
    if len(sys.argv) != 3:
        raise SystemExit(__doc__)
    main(sys.argv[1], sys.argv[2])
