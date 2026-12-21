"""표정 확인 페이지 만들기: 캐릭터 폴더의 표정(face 묶음)을 부위별로 섞어 볼 수 있는 HTML 한 장.

  python tools/gen_face_viewer.py <캐릭터 폴더> <결과.html>

그림을 모두 안에 넣은 파일 하나라서 인터넷 없이 브라우저로 열려요. 틀은 tools/face_viewer_template.html
(sd-character-i2l 의 얼굴 레이어 확인 페이지에서 가져왔어요). 왼쪽 탭에서 부위(눈·눈썹·입·홍조·땀·눈물·분노 마크)를 고르고
표정마다의 그림을 눌러 바꿔요. 다른 표정에서 빌려 쓰는 부위는 그 표정 이름으로 표시돼요.
"""
import base64
import io
import json
import os
import sys

from PIL import Image

PARTS = ['eyelash_l', 'eyelash_r', 'irides_l', 'irides_r', 'eyewhite_l', 'eyewhite_r', 'eyebrow_l', 'eyebrow_r',
         'mouth', 'blush', 'sweat', 'tears', 'anger']
MARKS = ['blush', 'sweat', 'tears', 'anger']   # 틀이 알아서 제자리에 끼워 넣는 칸
LABEL = {'calm': '평온', 'smile': '웃음', 'ah': '아', 'ee': '이', 'oh': '오', 'surprised': '놀람', 'sleeping': '잠', 'pet': '쓰다듬',
         'crying': '울음', 'question': '물음표', 'angry': '화남', 'ouch': '아야', 'sulk': '삐짐'}
PAD = (70, 60, 70, 40)   # 얼굴 둘레에 더 보여 줄 만큼(왼쪽, 위, 오른쪽, 아래)


def main(folder, out):
    c = json.load(open(os.path.join(folder, 'character.json'), encoding='utf-8-sig'))
    att, (cw, ch) = c['attachments'], c['canvas']
    fx, fy, fw, fh = att['face']['rect']
    box = (max(0, int(fx - PAD[0])), max(0, int(fy - PAD[1])), min(cw, int(fx + fw + PAD[2])), min(ch, int(fy + fh + PAD[3])))
    cache = {}

    def crop(name):
        """그림 한 장을 캔버스의 제자리에 놓고 얼굴 둘레만 오린 것 (데이터 URL, 알파 범위). 안 보이면 (None, None)."""
        if name is None or name not in att:
            return None, None
        if name not in cache:
            a = att[name]
            im = Image.open(os.path.join(folder, a['image'])).convert('RGBA')
            x, y, w, h = a['rect']
            if im.size != (round(w), round(h)):
                im = im.resize((max(1, round(w)), max(1, round(h))), Image.LANCZOS)
            page = Image.new('RGBA', (box[2] - box[0], box[3] - box[1]))
            page.paste(im, (round(x) - box[0], round(y) - box[1]), im)
            bb = page.getchannel('A').point(lambda v: 255 if v > 16 else 0).getbbox()
            if bb is None:
                cache[name] = (None, None)
            else:
                b = io.BytesIO()
                page.save(b, 'PNG', optimize=True)
                cache[name] = ('data:image/png;base64,' + base64.b64encode(b.getvalue()).decode(), bb)
        return cache[name]

    first = {s['name']: s.get('attachment') for s in c['slots']}
    layers = []
    for s in c['slots']:               # 앞 → 뒤
        if s['name'] in MARKS:
            continue
        src, _ = crop(s.get('attachment'))
        if src or s['name'] in PARTS:
            layers.append({'name': s['name'], 'src': src})
    names = {'base': {p: first.get(p) for p in PARTS}}
    for v, m in c['swaps']['face'].items():
        if v != 'default':
            names[v] = {p: m.get(p, first.get(p)) for p in PARTS}
    sets, pbox, owner = {}, {}, {}
    for e, parts in names.items():
        sets[e] = {'label': '기본' if e == 'base' else f"{LABEL.get(e, e)} ({e})", 'parts': {}, 'input': None}
        for p, n in parts.items():
            src, bb = crop(n)
            sets[e]['parts'][p] = src
            if n is None:
                continue
            if n in owner:             # 앞의 표정과 같은 그림 = 빌려 쓰는 부위
                sets[e].setdefault('borrowed', {})[p] = owner[n]
            else:
                owner[n] = e
            if bb:
                q = pbox.get(p)
                pbox[p] = list(bb) if q is None else [min(q[0], bb[0]), min(q[1], bb[1]), max(q[2], bb[2]), max(q[3], bb[3])]
    data = {'title': f"공용 표정 확인 ({c.get('name', os.path.basename(folder))})", 'box': box, 'layers': layers, 'sets': sets,
            'order': list(sets), 'pbox': pbox, 'hair': [s['name'] for s in c['slots'] if s['name'].startswith('front_hair')]}
    html = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'face_viewer_template.html'), encoding='utf-8').read()
    html = html.replace('/*DATA*/null', json.dumps(data, ensure_ascii=False))
    os.makedirs(os.path.dirname(os.path.abspath(out)), exist_ok=True)
    open(out, 'w', encoding='utf-8').write(html)
    print(out, f'{len(html) / 1e6:.2f} MB,', len(layers), '레이어,', len(sets), '표정')


if __name__ == '__main__':
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    main(sys.argv[1], sys.argv[2])
