# 캐릭터 폴더 형식 (PNG + JSON)

chibi-rig 편집기가 저장하고 앱이 읽는 **캐릭터 폴더**가 어떻게 생겼는지 적은 문서예요.
이 문서만 보고 다른 언어·엔진에서 읽는 코드를 짤 수 있게 썼어요.

- C# 앱이라면 이 문서를 몰라도 돼요. `ChibiRig.Runtime` 의 `CharacterIO.Load(폴더)` 가 다 읽어요(`USER_QUICK_GUIDE.md` 5장).
- 기준이 되는 코드: `src/ChibiRig.Runtime/` 의 `CharacterIO.cs`(읽기·쓰기), `Animation.cs`(동작), `ChibiPlayer.cs`(적용 순서), `Pose.cs`(뼈 계산), `ChibiRenderer.cs`(그리기). 이 문서와 코드가 다르면 코드가 맞아요.
- 형식 판: `character.json` 과 동작 파일 모두 `version` 1.

## 1. 폴더

```
<캐릭터 폴더>/
  character.json            뼈·칸·그림·메시·바꿔 끼우기 묶음
  images/                   파츠 그림 (PNG). 하위 폴더가 있을 수 있어요
    forearm_l.png
    face/smile/mouth.png
  animations/               동작 파일. 동작 하나에 json 하나
    wave.json
```

- 캐릭터 하나 = 폴더 하나. 폴더 이름은 아무 뜻이 없어요.
- `animations/` 는 없어도 돼요(동작 없는 캐릭터). 있으면 그 안의 `*.json` 을 전부 읽어요.
- 파일은 UTF-8(BOM 없음)이에요. 우리 읽기 코드는 주석(`//`)과 끝 쉼표를 받아 주지만, 편집기가 저장한 파일에는 없어요.
- 이 밖의 파일이 폴더에 있어도 무시해요.

## 2. 좌표와 단위

| 항목 | 규칙 |
|---|---|
| 좌표 | 캔버스 픽셀. **x 는 오른쪽, y 는 아래**가 + |
| 각도 | 도(°). **화면에서 시계 방향이 +** |
| 시간 | 초 |
| 좌·우 이름 | `_l`/`_r` 은 **보는 사람 기준**(그림의 왼쪽/오른쪽), `_c` 는 가운데 |
| 그리는 순서 | `slots` 배열의 **앞쪽이 화면 앞**. 그릴 때는 배열 끝에서부터 그려요 |

모든 점(뼈 기준점, 그림의 `rect`, 메시의 점)은 **기본 자세의 캔버스 좌표**예요. 뼈 기준의 상대 좌표가 아니에요.

## 3. `character.json`

```jsonc
{
  "format": "chibi-rig", "version": 1,
  "name": "miku", "canvas": [1024, 1024],
  "bones": [
    {"name": "root", "parent": null,   "pivot": [512, 862]},
    {"name": "body", "parent": "root", "pivot": [512, 640]},
    {"name": "hair_tail_l_1", "parent": "head", "pivot": [370.4, 186], "tip": [333.0, 310.8]}
  ],
  "slots": [
    {"name": "hand_l", "attachment": "hand_l"},
    {"name": "front_hair", "attachment": "front_hair"},
    {"name": "blush", "attachment": null}
  ],
  "attachments": {
    "forearm_l": {
      "type": "region", "image": "images/forearm_l.png",
      "rect": [440, 540, 60, 90], "bone": "forearm_l"
    },
    "front_hair": {
      "type": "mesh", "image": "images/front_hair.png", "rect": [402, 179, 303, 293],
      "vertices": [[489.0, 179], [506.4, 179], [506.4, 196.4]],
      "triangles": [[0, 1, 2]],
      "weights": [[["head", 1]], [["head", 0.4], ["hair_front_c_1", 0.6]], [["head", 1]]],
      "gen": {"spacing": 17.4, "parent": "head", "chains": [["hair_front_c_1", "hair_front_c_2"]], "blend": {}}
    }
  },
  "swaps": {
    "hand_l": {"default": {"hand_l": "hand_l"}, "fist": {"hand_l": "hand_l/fist"}},
    "face":   {"default": {"mouth": "mouth", "blush": null},
               "smile":   {"mouth": "face/smile/mouth", "blush": "face/smile/blush"}}
  },
  "roles": {
    "eyes_closed": {"swap": "face", "value": "calm",
                    "slots": ["eyelash_l", "eyelash_r", "irides_l", "irides_r", "eyewhite_l", "eyewhite_r"]}
  },
  "common": {"hair_sway": {"enabled": true, "scale": 1.0}}
}
```

### 맨 위

| 키 | 타입 | 필수 | 뜻 |
|---|---|---|---|
| `format` | 글자 | ✔ | 늘 `"chibi-rig"`. 다르면 읽지 않아요 |
| `version` | 정수 | | 형식 판. 1, 2(`slots[].clip` 을 쓰는 캐릭터) 또는 3(`flip` 을 쓰는 캐릭터). 읽는 쪽이 아는 판보다 크면 읽지 않아요 |
| `name` | 글자 | | 캐릭터 이름(표시용). 없으면 `""` |
| `canvas` | `[너비, 높이]` 정수 | ✔ | 캔버스 크기(픽셀). 모든 좌표의 기준 |
| `bones` | 배열 | ✔ | 뼈. 아래 |
| `slots` | 배열 | ✔ | 칸(그리는 순서의 한 자리). 아래 |
| `attachments` | 객체 | | 그림 이름 → 그림. 아래 |
| `swaps` | 객체 | | 바꿔 끼우기 묶음. 아래 |
| `roles` | 객체 | | 공통 동작이 쓰는 역할. 아래 |
| `common` | 객체 | | 공통 동작을 캐릭터별로 켜고 끄기·세기. 없으면 전부 켬, 세기 1 |

모르는 키는 무시해요.

### `bones[]` : 뼈

| 키 | 타입 | 필수 | 뜻 |
|---|---|---|---|
| `name` | 글자 | ✔ | 뼈 이름. 겹치면 안 돼요 |
| `parent` | 글자 또는 `null` | ✔ | 부모 뼈 이름. 뿌리는 `null` |
| `pivot` | `[x, y]` | ✔ | 기준점(캔버스 좌표). 이 점을 중심으로 돌고 커져요 |
| `tip` | `[x, y]` | | 체인 뼈의 끝점. 편집기가 뼈를 그리고 메시를 만들 때만 써요. **재생에는 안 써요** |

- **부모가 자식보다 먼저** 나와야 해요(앞에서부터 한 번에 계산할 수 있게).
- **첫 뼈가 뿌리**(`root`)예요. 좌우 반전의 축이 첫 뼈의 `pivot` x 예요.
- 기본 자세에서 모든 뼈는 회전 0, 이동 (0,0), 크기 (1,1)이에요. 기본 자세의 방향·길이 같은 값은 파일에 없어요.
- 표준 이름(동작 파일이 이 이름으로 뼈를 가리켜요. 캐릭터에 없는 뼈를 가리키는 트랙은 건너뛰어요):

| 이름 | 부모 | 비고 |
|---|---|---|
| `root` | 없음 | 발밑 가운데 |
| `body` | `root` | 엉덩이 높이 |
| `head` | `body` | |
| `upperarm_l/r` → `forearm_l/r` → `hand_l/r` | `body` → 위팔 → 아래팔 | `hand_*` 의 기준점은 손목. 손 그림이 따로 없는 캐릭터에는 없을 수 있어요 |
| `thigh_l/r` → `shin_l/r` | `body` → 허벅지 | |
| `hair_<이름>_<l/r/c>_<번호>` | `head`, 2번부터는 앞 번호 | 머리카락 체인. 번호는 뿌리 쪽이 1. 개수는 캐릭터마다 달라요 |
| `cloth_<이름>_<l/r/c>_<번호>` | 붙는 몸 뼈, 2번부터는 앞 번호 | 의상 체인(치마 등) |

### `slots[]` : 칸

| 키 | 타입 | 필수 | 뜻 |
|---|---|---|---|
| `name` | 글자 | ✔ | 칸 이름 |
| `attachment` | 글자 또는 `null` | ✔ | 처음 끼워진 그림 이름(`attachments` 의 키). `null` 이면 평소엔 안 그려요 |
| `clip` | 글자 | | 마스크 칸 이름. 이 칸은 **그 칸에 지금 끼워진 그림이 있는 곳에서만** 그려요(클리핑). 없으면 안 잘라요. **판 2** |

- 배열 순서가 그리는 순서예요. **0번이 맨 앞**이에요.
- 칸은 "자리"만 뜻해요. 뼈는 칸이 아니라 **그림이** 가져요(바꿔 끼운 그림마다 뼈·메시가 다를 수 있어서).
- `blush`·`sweat`·`tears`·`anger` 처럼 표정에 따라 잠깐 나오는 표시는 평소 `null` 인 칸이에요.
- `*_joint_line` 은 관절 이음매를 가리는 보통 칸이에요. 따로 처리할 것은 없어요.
- **클리핑(`clip`)**: 예) `{"name": "irides_l", "attachment": "irides_l", "clip": "eyewhite_l"}` = 눈동자를 흰자 안에서만 그려요.
  - 마스크는 마스크 칸에 **지금 끼워진 그림을 지금 자세로 휜 모양**이고, 그 그림의 투명도를 그대로 써요(반투명한 가장자리는 반투명하게 잘려요).
  - 마스크 칸은 평소대로 제 순서에 그려요. 마스크 칸의 그림이 `null` 이면 잘리는 칸은 안 그려요.
  - 마스크로 쓸 수 없는 것: 없는 칸, 자기 자신, `clip` 이 있는 칸(겹 클리핑). 읽는 쪽은 그런 `clip` 을 버리고(안 자르고 그림) 경고해요.
  - `clip` 을 하나라도 쓰면 `version` 을 2 로 적어요. 판 1 만 아는 재생기는 자르지 않고 그리게 되므로 읽지 않아야 해요.

### `attachments{}` : 그림

키가 그림 이름이에요. 이름에 `/` 를 쓸 수 있어요(예: `face/smile/mouth`).

공통:

| 키 | 타입 | 필수 | 뜻 |
|---|---|---|---|
| `type` | 글자 | ✔ | `"region"`(조각) 또는 `"mesh"`(메시). 모르는 값이면 그 그림은 안 그려요(오류 아님) |
| `image` | 글자 | ✔ | PNG 경로. **캐릭터 폴더 기준**, 구분자는 `/`(예: `images/face/smile/mouth.png`) |
| `rect` | `[x, y, w, h]` | ✔ | 그 PNG 가 기본 자세에서 캔버스에 놓이는 자리. `w`·`h` 는 보통 PNG 의 픽셀 크기와 같아요. 다르면 그림을 `w`×`h` 로 늘리거나 줄여서 그려요(한 PNG 를 여러 그림이 다른 크기로 나눠 쓸 때) |
| `flip` | 참·거짓 | | `true` 면 그림을 `rect` 안에서 **좌우로 뒤집어** 그려요(왼손·오른손이 한 PNG 를 같이 쓸 때). 없으면 안 뒤집어요. `region` 에만 써요. **판 3** |

`region` : 뼈 하나에 통째로 붙는 네모

| 키 | 타입 | 필수 | 뜻 |
|---|---|---|---|
| `bone` | 글자 | ✔ | 붙는 뼈 이름 |

`mesh` : 점마다 여러 뼈를 따라 휘는 그림

| 키 | 타입 | 필수 | 뜻 |
|---|---|---|---|
| `vertices` | `[[x, y], ...]` | ✔ | 점. 기본 자세의 캔버스 좌표 |
| `triangles` | `[[a, b, c], ...]` | ✔ | 삼각형. 값은 `vertices` 의 번호(0부터, 65535 이하) |
| `weights` | 점마다 `[[뼈 이름, 가중치], ...]` | ✔ | `vertices` 와 개수가 같아야 해요. 점 하나의 가중치 합은 1, 뼈는 최대 4개 |
| `gen` | 객체 | | 편집기가 메시를 다시 만들 때 쓰는 설정. **재생에는 안 써요. 무시하세요** |

- **텍스처 좌표는 파일에 없어요.** 점의 텍스처 좌표(0~1) = `(점 − rect 의 왼쪽 위) ÷ (w, h)`. `w`·`h` 가 PNG 크기와 같을 때는 나누기 전 값이 그대로 PNG 의 픽셀 좌표예요.
- `region` 은 `rect` 의 네 귀퉁이를 점으로, 가중치를 `[[bone, 1]]` 로 둔 메시와 같아요. 그래서 한 가지 코드로 그릴 수 있어요.
- PNG 는 보통의(곱하지 않은) 알파예요. 확대·회전해서 그릴 때는 **premultiplied alpha** 로 바꾼 뒤 선형 보간해야 가장자리에 흰 선·검은 테가 안 생겨요.
- PNG 는 그림이 있는 범위만 잘라 낸 것이고, 보통 둘레에 투명 여백이 2px 있어요.

### `swaps{}` : 바꿔 끼우기 묶음

`묶음 이름 → 값 이름 → { 칸 이름: 그림 이름 또는 null }`

- 값을 고르면 거기 적힌 칸들의 그림이 한꺼번에 바뀌어요. `null` 은 "그 칸을 안 그림". **적히지 않은 칸은 건드리지 않아요.**
- 손처럼 칸 하나만 바꾸는 것도, 표정처럼 여러 칸을 바꾸는 것도 같은 모양이에요.
- 공용 동작이 쓰는 묶음과 값(캐릭터에 없는 묶음·값은 조용히 건너뛰어요):
  - `face`: `default`, `calm`, `smile`, `ah`, `ee`, `oh`, `surprised`, `sleeping`, `pet`, `crying`, `question`, `angry`
  - `hand_l`·`hand_r`(두 손이 같아요): `default`, `fist_palm`(손바닥 쪽 주먹), `fist_back`(손등 쪽 주먹), `open`, `peace`, `relax`, `point_palm`, `point_back`, `fist_side`, `clap_palm`, `clap_back`, `mic_palm`, `mic_back`. 값마다 그림 파일은 한쪽 손 것만 있고, 반대쪽 손은 같은 파일을 `flip` 으로 뒤집어 써요
- **이름에 `.` 이 든 묶음은 파츠 묶음**이에요(`face.eyes`, `face.brows`, `face.mouth`, `face.blush`, `face.sweat`, `face.tears`, `face.anger`). 표정의 일부만 바꿀 때 써요. 모양은 보통 묶음과 같고, **`.` 없는 묶음을 모두 적용한 뒤에** 적용한다는 것만 달라요(그래서 `face=smile` 위에 `face.mouth=oh` 를 얹을 수 있어요).
  - 파츠 묶음의 값: `default`(빈 객체 = 표정을 그대로 따름), `normal`(평소 그림), `none`(안 그림), 그 밖에는 그 그림이 처음 나온 표정 이름.

### `roles{}` : 역할

공통 동작이 "이 캐릭터에서는 무엇을 쓰는지" 찾는 대응표예요. 지금 쓰는 역할은 `eyes_closed`(눈 깜빡임) 하나예요.

| 키 | 타입 | 필수 | 뜻 |
|---|---|---|---|
| `swap` | 글자 | ✔ | 묶음 이름 |
| `value` | 글자 | ✔ | 그 묶음의 값 이름 |
| `slots` | 글자 배열 | ✔ | 그 값에서 **이 칸들만** 적용해요(눈만 감기고 입은 그대로) |

`eyes_closed` 가 없으면 눈 깜빡임을 하지 않아요.

### `common{}` : 공통 동작 설정

`공통 동작 이름 → {"enabled": 참/거짓, "scale": 숫자}`. 줄여서 `"blink": false` 처럼 참/거짓만 적어도 돼요. 이름은 `breath`, `hair_sway`, `blink`(5장).

### 읽을 때 확인할 것 (우리 코드는 틀리면 오류를 내요)

- 뼈 이름이 겹치지 않고, 부모가 앞에 있어요.
- 칸의 `attachment` 가 `null` 이 아니면 `attachments` 에 있어요.
- `region` 의 `bone`, `mesh` 의 가중치에 나온 뼈가 `bones` 에 있어요.
- `mesh` 의 `weights` 개수 = `vertices` 개수.

## 4. `animations/<이름>.json`

```jsonc
{
  "format": "chibi-rig-animation", "version": 1,
  "name": "wave", "duration": 2.0, "loop": true,
  "commonOff": ["blink"],
  "tracks": [
    {"type": "bone", "bone": "forearm_r", "prop": "rotate",
     "keys": [{"t": 0, "v": 0, "curve": "smooth"}, {"t": 1.0, "v": -70}, {"t": 2.0, "v": 0}]},
    {"type": "bone", "bone": "root", "prop": "translate", "keys": [{"t": 0, "v": [0, 0]}]},
    {"type": "swap", "swap": "hand_r", "keys": [{"t": 0, "v": "open"}]},
    {"type": "order", "slot": "forearm_r", "keys": [{"t": 0.3, "v": "front"}, {"t": 1.5, "v": "default"}]}
  ]
}
```

| 키 | 타입 | 필수 | 뜻 |
|---|---|---|---|
| `format` | 글자 | ✔ | 늘 `"chibi-rig-animation"` |
| `version` | 정수 | | 지금 1 |
| `name` | 글자 | | 동작 이름. 앱이 이 이름으로 틀어요. 비어 있으면 파일 이름(확장자 뺀 것) |
| `duration` | 숫자 | | 길이(초). 없으면 1 |
| `loop` | 참/거짓 | | 반복 여부. 없으면 참 |
| `commonOff` | 글자 배열 | | 이 동작 동안 끌 공통 동작 이름. 없으면 전부 켬 |
| `tracks` | 배열 | | 트랙. `type` 으로 종류를 나눠요. **모르는 `type` 은 건너뛰어요** |

**동작 시각** `t`: `loop` 가 참이면 `지난 시간 mod duration`, 거짓이면 `min(지난 시간, duration)`(끝 자세에서 멈춤).

모든 트랙의 `keys` 는 `{"t": 시각, "v": 값}` 의 배열이에요. 읽을 때 `t` 순으로 정렬해요.

### `type: "bone"` : 뼈 자세값

| 키 | 뜻 |
|---|---|
| `bone` | 뼈 이름. 캐릭터에 없으면 이 트랙은 건너뛰어요 |
| `prop` | `"rotate"`(값 = 숫자, 도) · `"translate"`(값 = `[x, y]`, 픽셀) · `"scale"`(값 = `[x, y]`, 배) |
| `keys[].curve` | 이 키에서 **다음 키까지**의 보간. 없으면 `"linear"` |

- 값은 기본 자세에서 **달라지는 양**이에요. 회전 0, 이동 (0,0), 크기 (1,1)이 "그대로"예요.
- 트랙이 없는 뼈·속성은 기본값. 첫 키 앞은 첫 키의 값, 마지막 키 뒤는 마지막 키의 값이에요.
- 두 키 사이: `u = (t − 앞 t) / (뒤 t − 앞 t)`, `값 = 앞 값 + (뒤 값 − 앞 값) × f(u)`.

| `curve` | `f(u)` |
|---|---|
| `"linear"` | `u` |
| `"step"` | `0` (다음 키 전까지 앞 값) |
| `"smooth"` | `u²(3 − 2u)` |
| `[x1, y1, x2, y2]` | CSS `cubic-bezier(x1, y1, x2, y2)` 와 같아요(x = 시간 진행, y = 값 진행) |

### `type: "swap"` : 바꿔 끼우기

| 키 | 뜻 |
|---|---|
| `swap` | 묶음 이름(`swaps` 의 키) |
| `keys[].v` | 값 이름 |

계단식이에요(그 시각부터 그 값). **첫 키 앞은 첫 키의 값**이에요. 캐릭터에 없는 묶음·값이면 아무것도 안 바꿔요.

### `type: "order"` : 그리는 순서 바꾸기

| 키 | 뜻 |
|---|---|
| `slot` | 옮길 칸 이름 |
| `keys[].v` | `"default"`(원래 자리) · `"front"`(맨 앞) · `"back"`(맨 뒤) · `"above:<칸 이름>"`(그 칸 바로 앞) |

- 계단식이에요. **첫 키 앞은 원래 자리**예요(swap 트랙과 달라요).
- 여러 칸을 같은 곳으로 옮기면 그 칸들끼리의 원래 앞뒤는 지켜요.
- `above:` 가 가리키는 칸이 없으면 옮기지 않아요. 가리키는 칸도 `above:` 로 옮겨지는 중이면 그 칸이 간 자리 바로 앞으로 따라가요(사슬). 서로 물고 도는 것은 옮기지 않아요.
- 같은 칸을 가리키는 `above:` 가 여럿이면 원래 앞뒤(`slots` 순서)를 지켜요.
- 값이 위 넷이 아니면 `"default"` 로 읽어요.

## 5. 공통 동작 (`rules/common_motions.json`)

숨쉬기·머리카락 흔들림·눈 깜빡임처럼 **모든 동작 위에 늘 얹히는 움직임**이에요. 캐릭터 폴더에는 없고, `ChibiRig.Runtime.dll` 안에 들어 있어요(저장소의 `rules/common_motions.json`). 직접 재생기를 짠다면 이 파일도 읽거나, 공통 동작 없이 그려도 돼요(가만히 있을 때 덜 살아 보일 뿐이에요).

```jsonc
{
  "format": "chibi-rig-common", "version": 1,
  "motions": [
    {"name": "breath", "type": "wave", "bones": "body", "prop": "scale",
     "from": [1.0, 0.985], "to": [1.0, 1.015], "period": 2.0},
    {"name": "hair_sway", "type": "wave", "bones": "hair_*", "prop": "rotate",
     "from": -2.0, "to": 2.0, "period": 2.4, "delayPerIndex": 0.25, "growPerIndex": 0.5},
    {"name": "blink", "type": "pulse", "role": "eyes_closed",
     "intervals": [3.2, 4.5, 2.8, 5.1], "hold": 0.12,
     "lid": {"bones": "eyelid_*", "close": 0.07, "closed": 0.06, "open": 0.11, "swapBelow": 0.25}}
  ]
}
```

- 시계는 동작 시각이 아니라 **재생기 전체 시각 `T`**(재생기를 만든 뒤 흐른 시간)예요. 동작이 되감기거나 바뀌어도 `T` 는 계속 흘러요.
- `wave`: 이름이 `bones` 에 맞는 뼈(`*` = 아무 글자)마다
  - `n` = 뼈 이름 끝의 `_번호`(없으면 1)
  - `세기 = (1 + growPerIndex × (n − 1)) × 캐릭터의 common.<이름>.scale`
  - `s = sin(2π × (T − delayPerIndex × (n − 1)) / period) × 세기`
  - `값 = (from + to) / 2 + (to − from) / 2 × s` (x, y 따로)
  - 동작의 값 위에 **회전·이동은 더하고, 크기는 곱해요.**
- `pulse`: `intervals[0]` 초 기다림 → `hold` 초 동안 켜짐 → `intervals[1]` 초 기다림 → `hold` … 끝나면 처음부터 되풀이해요. 켜진 동안 `roles[role]` 의 묶음 값을 그 `slots` 에만 적용해요. 난수를 안 써요.
  - `lid` 가 있고 캐릭터에 이름이 `lid.bones` 에 맞는 뼈가 있으면(눈꺼풀 뼈) 위 대신 이렇게 해요. 깜빡임은 같은 때(`intervals` 를 기다린 뒤)에 시작해요.
    - 시작하고 `e` 초 지난 때의 값 `f`: `e < close` 면 `1 − S(e / close)`, 이어서 `closed` 초 동안 `0`, 이어서 `open` 초 동안 `S((e − close − closed) / open)`, 그 뒤는 `1`. `S(u) = u² × (3 − 2u)`.
    - 맞는 뼈마다 세로 크기에 `f` 를 곱해요.
    - 재생기의 `BlinkStyle` 이 `LidAndImage`(기본)이면 `f < swapBelow` 인 동안 `roles[role]` 의 그림으로 바꿔 끼워요. `LidOnly` 면 안 바꿔요.
- 건너뛰는 때: 동작의 `commonOff` 에 이름이 있을 때, 캐릭터의 `common.<이름>.enabled` 가 거짓일 때.

## 6. 한 장을 그리는 순서

1. **처음 상태:** 모든 뼈는 회전 0·이동 0·크기 1, 칸마다 `slots[].attachment`, 순서는 `slots` 그대로.
2. **동작의 트랙**(동작 시각 `t`):
   - `bone` 트랙 → 뼈 자세값
   - `swap` 트랙 → `.` 없는 묶음 먼저, `.` 있는 묶음을 그 뒤에
   - `order` 트랙 → 그리는 순서
3. **앱이 직접 고른 바꿔 끼우기**(`SetSwap`, 있다면): `.` 없는 묶음 먼저, `.` 있는 묶음 뒤에.
4. **공통 동작**(전체 시각 `T`): `wave` 를 얹고, `pulse` 가 켜져 있으면 칸을 덮어써요(눈꺼풀 뼈가 있으면 그 뼈의 세로 크기에 곱하고, 거의 감긴 동안만 덮어써요).
5. **뼈 행렬** (배열 순서대로. 점은 열벡터, `A × B` 는 "B 먼저, 그다음 A"):
   - `W_i = W_부모 × 이동(pivot_i − pivot_부모 + translate_i) × 회전(rotate_i) × 크기(scale_i)` (뿌리는 `pivot_부모 = (0, 0)`, `W_부모` = 단위 행렬)
   - 스키닝 행렬 `M_i = W_i × 이동(−pivot_i)`
   - `회전(θ) = [[cos θ, −sin θ], [sin θ, cos θ]]`
6. **점의 자리:** 점 `p`(기본 자세 좌표) → `Σ 가중치_k × (M_k · p)`.
7. **그리기:** 그리는 순서의 **뒤에서 앞으로**, 칸마다 지금 끼워진 그림을 삼각형으로 그려요(텍스처 좌표 = `p − rect 왼쪽 위`, `rect` 크기가 PNG 와 다르면 그 비율만큼 늘리거나 줄여요). 그림이 `null` 이거나 `attachments` 에 없으면 건너뛰어요.
   - **`clip` 이 있는 칸:** 임시 그림판에 ① 그 칸의 그림을 그리고 ② 마스크 칸의 그림을 따로 그려 **두 그림의 알파를 곱한 것**(색은 ①)을 만든 뒤, 그것을 제 순서에 얹어요. 마스크 그림의 삼각형 밖은 알파 0 으로 쳐요.
8. **화면에 맞추기:** 캔버스 전체가 그릴 네모 안에 비율을 지켜 가운데로 들어가게 해요. 좌우 반전은 그 앞에 `x → 2 × x0 − x`(`x0` = 첫 뼈의 `pivot` x)를 곱해요. 데이터와 자세 계산은 그대로예요.

맞게 짰는지 보는 숫자 예: 기준점 (100, 100) 인 뼈를

- `rotate = 90` 하면, 그 뼈에 붙은 점 (110, 100) → **(100, 110)**
- `scale = [2, 1]` 만 하면 (110, 100) → (120, 100)
- `translate = [5, 0]` 만 하면 (110, 100) → (115, 100)

난수·시계·전역 상태를 쓰지 않으므로 **같은 파일 + 같은 시각 = 같은 그림**이에요. 우리 재생기의 결과와 비교하려면 `Cli render <캐릭터 폴더> --anim <동작> --t <초> --out a.png` 로 한 장을 뽑아 보면 돼요.

## 7. 판이 바뀔 때

- 새 키·새 트랙 `type`·새 그림 `type` 은 `version` 을 올리지 않고 더할 수 있어요. 그래서 읽는 쪽은 **모르는 키와 모르는 `type` 을 건너뛰어야** 해요.
- 뜻이 바뀌어 옛 재생기가 틀리게 그리게 되는 변경이면 `version` 을 올려요. 읽는 쪽은 아는 판보다 큰 파일을 거절해요.
- **판 3 (2026-12-21):** 그림의 `flip`(좌우로 뒤집어 그리기). 이 키를 쓰는 `character.json` 만 3 으로 적어요. 같은 날 `rect` 의 `w`·`h` 가 PNG 크기와 다르면 그 크기로 늘려 그리게 했어요(판은 그대로).
- **판 2 (2026-12-18):** `slots[].clip`(클리핑). 이 키를 쓰는 `character.json` 만 2 로 적고, 안 쓰면 1 그대로예요. 동작 파일의 판은 그대로 1 이에요.
