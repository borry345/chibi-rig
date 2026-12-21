# 인수인계 (Handoff)

작성: 2026-12-05 (`sd-character-i2l` 세션에서 넘어옴) · 고침: 2026-12-22

표시: **[사용자]** = 사용자가 정함, **[Claude]** = Claude 가 제안함.

---

## 1. 지금 상태
| 항목 | 상태 |
|---|---|
| 단계 | **단계 1~10 을 만들었어요**(`DESIGN.md` 15장). 지금은 사용자가 편집기와 공용 동작을 써 보고 주는 의견을 반영하는 때예요 ✋ |
| 설계 문서 | `docs/DESIGN.md`. 사용자는 "추천대로 진행"이라고 했고, 문서 전체를 읽고 승인한 것은 아니에요 |
| 코드 | `ChibiRig.sln`: `Runtime`(자세·그리기·형식·동작·공통 동작), `Authoring`(불러오기·메시·가중치·편집 문서), `Cli`(`import`·`parts`·`hands`·`motions`·`commonparts`·`render`·`sheet`·`bench`), `Wpf`(`SkiaSurface`·`ChibiView`), `Editor`(편집기 exe), `SampleApp`(본보기 앱), `tests/ChibiRig.Tests`(**114개 통과**) |
| 공용 동작 | 67종. `examples/animations/`, 만드는 스크립트 `tools/gen_motions.py`(동작을 고칠 때는 스크립트를 고치고 다시 만들어요). 설명은 `DESIGN.md` 18장 |
| 공용 표정·손 | 표정 13종·왼손 9종·오른손 9종. `examples/common_parts/`, 만드는 스크립트 `tools/gen_common_parts.py`. 편집기 **공용 표정·손 넣기** 단추, `Cli commonparts`. 설명은 `DESIGN.md` 20장 |
| 확인 이미지 | `samples/_check/`(커밋 안 함): `motions/`(동작 시트, 미쿠·테토 × 43종 + 이펙트 싱크 2장 + `박수_네가지.png`), `editor3/`·`editor4/`(편집기 스크린샷, `editor4` 가 최신: 그리는 순서). 불러온 캐릭터는 `samples/_imported/miku`, `teto` |
| 저장소 | 원격 `https://github.com/borry345/chibi-rig`(공개) [사용자]. `main` 에 푸시돼 있고, 릴리즈는 GitHub Releases 의 `v0.1.0`(2026-12-09)·`v0.2.0`(2026-12-10)·`v0.3.0`(2026-12-22). 커밋·푸시·릴리즈는 사용자가 요청할 때만 해요 |
| 환경 | .NET 8 SDK 8.0.428 |
| 릴리즈 구조 | 2026-12-09 [사용자 요청, 세부는 Claude]. `tools/publish.ps1` → `dist/`(커밋 안 함), 공용 동작 67종을 편집기에 내장(**공용 동작 넣기** 단추, `Cli motions`), 최근 캐릭터·폴더 위치 기억(`%LocalAppData%/chibi-rig/editor-settings.json`). `DESIGN.md` 19장. 쓰는 법은 `docs/USER_QUICK_GUIDE.md`. 확인 이미지 `samples/_check/release/`. 최근 목록 팝업과 폴더 고르기 창의 시작 자리는 사용자가 직접 눌러 보고 잘 된다고 확인했어요(2026-12-09). 릴리즈 `v0.1.0` 을 GitHub Releases 에 올렸어요(서명 안 함: 비용 때문에 안 하기로) |

## 2. 정한 것 (요약)
자세한 것은 `DESIGN.md` 2장의 "정한 것" 표. 단계별로 무엇을 했고 어떤 의견을 받았는지는 git 기록의 첫 커밋에 든 이 문서에 있어요.
- 규칙 기반 SD chibi 리깅 도구, 메시는 의상·머리카락만, PNG + JSON 우리 형식 [사용자]
- WPF exe 편집기 + 공용 C# 재생 라이브러리, .NET 8 [사용자]
- 편집기는 Spine 식(설정/애니메이트 모드, `DESIGN.md` 12장). 모자란 기능은 그때그때 더해요 [사용자]
- 캐릭터는 정면 우측을 보는 2.5D. 서 있는 발은 안쪽을 보고, 움직이는 동작은 **오른쪽 다리(`thigh_r`)만** 뒤집어 앞을 봐요 [사용자]
- 이펙트(방망이·손·물음표·번개)와 소리는 **앱이 따로 불러오고 시각도 앱 코드에 적어요**. 시각 표는 `DESIGN.md` 18장 [사용자]
- 미쿠·테토는 옷·머리만 다르고 나머지 파츠는 같이 쓸 예정 [사용자]

## 2-0000. 2026-12-11·14 공용 동작 15종 더함 [사용자 요청, 모양·이름은 Claude]
- `fall` → `splat` → `splat_to_stand`/`splat_to_sob`, `sob`(눈가를 비비며 엉엉)와 이어 주는 동작 6종, `sulk`, `sing_init`·`sing`·`sing_end`, `cheer_jump`. 모두 58종. 설명은 `DESIGN.md` 18장 "더한 15종".
- 2026-12-14 사용자 의견 반영: `carried`·`fall`·`splat` 에서 먼 쪽 팔을 왼쪽 트윈테일 앞으로, `fall` 은 사용자가 편집기로 잡은 첫 자세(오른팔·오른쪽 머리)로, `splat` 팔은 바닥으로, `sob` 는 손을 눈가로, `sing` 은 웃는 표정만 + 긴 반복 구간, `cheer_jump` 표정은 `> <` 만.
- 떨어지는 이동은 앱이 해요(동작은 제자리). 재생 라이브러리는 안 바꿨어요(NuGet 판 그대로).
- `samples/_imported/miku`·`teto` 에는 바뀐 동작 파일만 덮어써 넣었어요(다른 동작은 안 건드림).
- 확인 이미지 `samples/_check/motions_1211/고침_<캐릭터>_<떨어지기|울기|노래_응원>.png`. 사용자가 보고 더 고쳐 달라고 할 수 있어요 ✋.
- 2026-12-15 사용자 의견 반영: `splat` 의 엎어진 자세를 사용자가 편집기로 잡은 0.08초 자세로(이어 주는 동작도 같이), `sob` 손을 입가에서 눈가로, `carried` 왼쪽 트윈테일(사용자가 잡은 첫 자세), `pet` 을 초당 16장 기준(한 바퀴 0.875초)으로. 확인 이미지 `samples/_check/motions_1215/고침_<캐릭터>.png`.
- 2026-12-17 사용자 의견 반영: 공용 표정 `ouch`(아야)를 더함(눈은 `surprised` 것, 눈썹·입만 새 그림. `DESIGN.md` 20장). `splat` 은 닿는 순간부터, `bonk` 는 맞는 순간에 `ouch`. `splat` 첫 자세를 `fall` 가운데 자세와 같게, `splat` 0.34초 왼쪽 트윈테일 끝(사용자가 잡은 값). `samples/_imported/miku`·`teto` 에 넣었어요(테토는 `commonparts` 로). 확인 이미지 `samples/_check/motions_1217/고침_<캐릭터>.png`.
- 아직 안 한 것 ✋: 사용자가 가져온 손 그림에서 에셋 뽑기(지금 손과 그림체가 달라 어느 모양을 뽑을지 사용자가 정해야 해요).
- 2026-12-19: 삐진 얼굴 그림에서 눈썹·입을 오려 공용 표정 `sulk` 를 더함(13종. 눈은 평소 눈, 볼은 `smile` 것). `sulk` 동작은 내내 이 표정에 눈꺼풀 0.6(사용자가 견본 넷 중 고름). 미쿠·테토 샘플 폴더에 표정·동작 파일과 눈 뼈(`eyes`)를 넣었어요. 그래서 두 샘플의 `character.json` 은 판 2예요(NuGet 0.2.0 재생기로는 안 열려요. 새 릴리즈가 필요). 확인 이미지 `samples/_check/eye_1218/sulk*.png`.
- 2026-12-19: `splat` 은 0.34초에 머리카락이 바닥에 닿은 뒤로 머리카락이 안 움직이게 함(엎어진 자세 `FLAT` 의 머리카락을 0.34초 값으로. `splat_to_stand`·`splat_to_sob`·`sob_to_splat` 도 같이 바뀜). 확인 이미지 `samples/_check/motions_1219/splat_머리카락_고정.png`.
- 2026-12-20: 편집기에서 시각 칸을 눌러 숫자로 적을 수 있어요(고른 키가 있으면 그 키가 옮겨지고, 눈금에 안 맞춤. `DESIGN.md` 12.10). `sulk` 는 슬쩍 볼 때도 눈꺼풀 0.6 [사용자]. 눈꺼풀·시선은 견본 9개 모두 공용 동작에 반영(2026-12-21, 이어 주는 동작까지 13개 파일. `DESIGN.md` 18장). 새 주먹 그림을 공용 손에 반영(2026-12-21): `fist_palm` = 손바닥 쪽(그림 교체), `fist_back` = 손등 쪽(새 값). 팔이 안쪽이면 손등, 바깥이면 손바닥, 서 있는 자세는 왼팔 손등·오른팔 손바닥 [사용자]. `angry_mid`·`annoyed` 는 두 손 모두 손등 [사용자]. 동작 12개가 바뀌었고(`DESIGN.md` 18·20장) 미쿠·테토 샘플에도 넣었어요. 확인 이미지 `samples/_check/hands_1221/새주먹_반영뒤.png`. 이 변경과 편집기 깜빡임 방식 칸은 아직 커밋 전이고, 편집기 실행 파일은 편집기를 끈 뒤 다시 빌드해야 해요.
- 2026-12-21: 공용 동작 5종을 더함(63종) [사용자 요청, 모양·이름은 Claude]: `yummy`(간식을 먹고 좋아함. `eat` 뒤에), `sing_ask`(마이크를 들고 자신을 가리키며 ㅇㅅㅇ 표정으로 노래해도 되는지 묻기)와 `sing_ask_init`·`sing_ask_end`·`sing_ask_to_sing`. ㅇㅅㅇ 은 `question` 눈 + `sulk` 입으로 만들었어요. 미쿠·테토 샘플에도 넣었어요. 확인 이미지 `samples/_check/motions_1221/`. 사용자 확인을 기다려요 ✋. 그림이 모자란 것(가리키는 손·마이크 손의 손등/손바닥, ㅇㅅㅇ 입)은 `DESIGN.md` 18장. 아직 커밋 전.
- 2026-12-21(이어서): 사용자 의견 반영(64종). 이름 바꿈 `hum` → `hum_sit`, `hum2` → `hum_stand`, `yummy` → `eat_yummy`. 예전 `eat` 을 2.15초에서 `eat`(먹기) + `eat_end`(평범한 반응)로 나눔. `eat_yummy` 는 `eat` 의 끝 자세에서 시작해 `stand` 로 끝나게 고침. `sing_ask` 는 사용자가 편집기에서 고친 첫 키·입 모양(`smile`)에 나머지 키와 이어 주는 동작 3개를 맞춤. 미쿠·테토 샘플에서도 예전 이름 파일을 새 이름으로 바꿈. 확인 이미지 `samples/_check/motions_1221b/`. `sing` 의 손 그림은 사용자가 더할 예정. 사용자 확인을 기다려요 ✋. 아직 커밋 전.
- 2026-12-21(또 이어서): 사용자가 준 손 그림에서 `hand_l/mic_back`, `hand_l/point_back`, `hand_r/point_back` 을 뽑아 미쿠·테토와 공용 묶음에 넣음(공용 그림 66장, `hand_l` 8, `hand_r` 8). `sing` 계열은 `mic_back`, `sing_ask` 계열의 가리키는 손은 `point_back`. `eat_yummy` 의 다른 판 `eat_yummy_nod`·`eat_yummy_cheek`·`eat_yummy_jump` 를 더함(67종. 사용자가 고르면 나머지는 지움 ✋). 확인 이미지 `samples/_check/motions_1221b/`. 아직 커밋 전.
- 2026-12-21(오후): 동작 이름 규칙을 통일함(`기본 동작_자세_단계`, 12개 이름 바꿈. 표는 `DESIGN.md` 18장) [사용자]. 박수 손 그림 `hand_l/clap`·`hand_r/clap` 을 더해 박수 4종에 적용(손 뒤집기 없앰). 팔을 위로 돌려 옮기기(`sing_ask_to_sing`, `eat_yummy` 셋). `eat_yummy_nod` 는 사용자가 고친 손 자리 + 먼 팔을 가까운 팔 뒤로. 볼받침 손 그림은 사용자가 더할 예정. 확인 이미지 `samples/_check/motions_1221c/`. 아직 커밋 전.
- 2026-12-21(오후 2): 편집기 옆 패널에 **그리는 순서 탭**을 더함 [사용자 요청, 세부는 Claude]: 칸 목록(위 = 앞)의 ≡ 를 끌어 옮김. 설정 모드는 `slots` 순서, 애니메이트 모드는 지금 시각의 `order` 키. `above:` 가 옮겨진 칸을 가리켜도 따라가게 재생기를 고침(사슬. `DESIGN.md` 8장·12.9, `FORMAT.md`). `EditorSession.OrderList`·`MoveOrder`·`ResetOrders`, 시험 더함. 스크린샷 `samples/_check/editor_1221_order/`(2모드 × 2크기 × 2배율). 끌어 놓는 손맛은 사용자가 직접 확인 ✋. 아직 커밋 전.
- 2026-12-21(오후 3): 사용자가 편집기에서 고친 키를 공용 동작에 반영: 박수 4종의 닫은 손(= `clap_stand_init` 0.5초 키)·벌린 손(= 0.34초 키), `eat_yummy_cheek` 의 0.35초 자세와 손 그림 `clap`. `eat_yummy_nod` 는 몸 흔들림을 줄임. 확인 이미지 `samples/_check/motions_1221d/`. 아직 커밋 전.
- 2026-12-21(오후 4): ① 위쪽 회전의 0.001초 앞 키를 없애고 하나로 합침(`over`). ② 손 그림 이름을 `_palm`·`_back` 으로 통일(`fist_palm`, `mic_palm`, `mic_back`, `point_palm`, `point_back`). ③ 레이를 `samples/_imported/rei` 로 옮겨 같이 관리(눈 뼈·공용 표정·손·공용 동작 67종을 넣음). ④ 테토·레이의 손목 뼈를 미쿠 기준으로 옮기고 손 칸을 소매 뒤로(`DESIGN.md` 18장). 확인 이미지 `samples/_check/wrist_1221/`. 고치기 전 것은 `samples/_backup/`(커밋 안 함). 불러오기 규칙(`HandBones`)도 고침: 손목 = 팔꿈치에서 77.5px(캔버스 1024 기준). 손 칸 순서는 불러오기가 안 바꿈. `eat_yummy` 4종은 모두 씀 [사용자]. ⑤ 오른손 `mic_palm` → `fist_side`. ⑥ 테토의 아래팔·손 뼈 기준점을 미쿠 값으로(마이크·손가락이 얼굴을 가리던 것. `samples/_check/wrist_1221/테토_팔꿈치.png`). ⑦ 표정 비교 그림 `samples/_check/faces_1221/표정_비교.png` 와 부위별로 섞어 보는 페이지 `face_viewer_<캐릭터>.html`(`tools/gen_face_viewer.py`, 틀은 `sd-character-i2l` 의 얼굴 레이어 확인 페이지에서 가져옴 [사용자 요청]. 화면은 한 번 띄워 봤고 클릭은 안 눌러 봄). 사용자가 정한 것: 안 쓰는 손 값 4개는 남김, 앉은 자세의 발은 그대로, `sulk` 깜빡임은 끔, 쓰다듬기는 16장/초 그대로, 테토·레이 손은 그대로.
- 2026-12-21(오후 5): 겹치는 표정 조각을 정리 [사용자]: `ouch` 의 눈썹은 `crying` 것, `question` 의 입은 `smile` 것, `calm` 의 입은 평소 입을 써요(그림 4장을 지움, 공용 그림 64장. 파츠 묶음에서 `face.brows` 의 `ouch`, `face.mouth` 의 `calm`·`question` 값이 없어짐). 홍조는 그대로. 미쿠·테토·레이에 반영, 고치기 전 것은 `samples/_backup/표정정리전_1221/`. 시험 그림 `samples/_check/mirror_1221/`(손 좌우반전, 놀람 눈을 화남 눈에 맞추기)은 사용자가 보고 정할 것 ✋. `bonk` 빠르기는 그대로 [사용자].
- 2026-12-21(오후 6): `question` 의 눈썹을 `surprised` 눈썹 그림(자리·크기만 바꿈)으로 대신 [사용자]. `gen_common_parts.py` 가 같은 그림을 여러 붙임이 같이 쓰게 적어요(공용 그림 62장). 미쿠·테토·레이 반영, 고치기 전 것은 `samples/_backup/물음표눈썹정리전_1221/`. 손 원본 그림은 `samples/_check/hands_원본_1221/` 에 모음(오린 방법은 `읽어보기.txt`). **사용자가 정할 것:** 화남 눈을 놀람 눈으로 대신할지(시험 그림 `samples/_check/mirror_1221/눈_맞추기.png`: 크기·자리만 맞춰도 83~85% 겹침, 오른눈은 5° 기울이면 87%), 손을 다시 오릴지·좌우반전으로 한쪽만 둘지.
- 2026-12-21(오후 7): `angry` 의 눈을 `surprised` 눈 그림(크기·자리만 맞춤)으로 대신 [사용자]. 공용 그림 60장. 미쿠·테토·레이 반영, 고치기 전 것은 `samples/_backup/화남눈정리전_1221/`, 확인 그림 `samples/_check/mirror_1221/화남_물음표_반영.png`. 남은 사용자 결정: 손을 다시 오릴지·좌우반전으로 한쪽만 둘지.
- 2026-12-21(오후 8): 사용자가 다듬은 손 그림(`samples/_check/hands_원본_1221/새 폴더/`)에서 손 7개(`fist_palm` 두 손, `mic_back`, `point_back` 두 손, `clap` 두 손)를 다시 오려 공용 손과 미쿠·테토·레이에 넣음(`DESIGN.md` 20장). 확인 그림은 같은 폴더의 `손_다시오리기_비교.png`·`_동작.png`·`_주먹확대.png`·`손_반영_teto.png`·`_rei.png`, 고치기 전 것은 `samples/_backup/손다시오리기전_1221/`. 시험의 주먹 자리 값만 새 그림에 맞게 고침. 나머지 손(`fist_back`·`open`·`peace`·`relax`·`mic_palm`·`fist_side`·`point_palm`)은 사용자가 새로 그릴지 정하는 중.
- 2026-12-21(오후 9): 새로 오린 손 7개의 손목 끝에 5px 페더링, `cheer` 의 먼 팔 아래팔·손을 맨 앞으로 [사용자]. 확인 그림 `samples/_check/hands_원본_1221/손목페더링_cheer순서.png`.
- 2026-12-21(오후 10): `cheer_jump` 도 먼 팔 아래팔·손을 맨 앞으로 [사용자]. 편집기 아이콘을 넣었어요(`src/ChibiRig.Editor/app.ico`, 미쿠 얼굴, 실행 파일과 창 제목줄) [사용자]. 손 전체 좌우반전 표 `samples/_check/hands_원본_1221/손_전체_좌우반전표.png`(좌우반전을 쓸지는 아직 ✋). 확인 그림 `cheer_jump_순서.png`, `samples/_check/icon_1221/`.
- 2026-12-21(오후 11): ① **그림을 `rect` 크기로 늘려 그리게 고침**(`ChibiRenderer`): 전에는 `rect` 크기가 그림 파일과 달라도 원래 크기로 그려서, 놀람 그림을 나눠 쓰는 화남 눈·물음표 눈썹의 크기가 안 바뀌었어요 [사용자가 발견]. `FORMAT.md` 의 `rect` 설명도 고침(재생 라이브러리를 받는 쪽에 알려야 해요). ② **손 좌우반전**: 두 손 모두 12종, `clap` → `clap_palm`·`clap_back`. 반대쪽 손은 원본 파일을 `flip`(형식 판 3, 새로 더함)으로 뒤집어 써서 손 파일은 12장(`DESIGN.md` 20장, `FORMAT.md`). 공용 묶음을 넣을 때도 같이 쓰는 파일은 하나만 생겨요. 고치기 전 복사본 `samples/_backup/손좌우반전전_1221/`, 확인 그림 `samples/_check/hands_원본_1221/손_좌우반전_반영.png`·`손_좌우반전_동작.png`. ③ 편집기 아이콘 후보 3개 `samples/_check/icon_1221/아이콘_후보.png`(사용자가 stand 로 정함). ④ 알아 둘 것: 명령줄 `render` 를 `--anim` 없이 쓰면 깜빡임이 0초(눈 감은 때)에 걸려 눈이 감겨 나와요. 눈 뜬 그림은 `--no-common` 을 붙여요.
- 2026-12-22: `sing`·`sing_init`·`sing_end`·`sing_ask_to_sing` 의 오른손을 `open` → `fist_side` 로 [사용자]. 확인 그림 `samples/_check/hands_원본_1221/sing_오른손_fist_side.png`. 편집기 아이콘은 stand 얼굴로 정함.
- 2026-12-22: 판을 0.3.0 으로 올리고 커밋·푸시·릴리즈 `v0.3.0` [사용자 요청]. 재생 라이브러리가 바뀌었어요(클리핑, `rect` 크기 맞추기, `flip`). 앱 쪽에 넘길 내용은 사용자가 따로 가진 전달 문서에 정리했어요(동작·손 값 이름, 형식 판 3).

## 2-000. 2026-12-11 재생 라이브러리 NuGet 묶음 [사용자 요청]
다른 팀원에게 넘기려고 `ChibiRig.Runtime`, `ChibiRig.Wpf` 를 NuGet 묶음으로 내보내게 했어요(`DESIGN.md` 19장, 받는 쪽 쓰는 법은 `USER_QUICK_GUIDE.md` 5장).
- `tools/publish.ps1` 이 `dist/nuget/` 에 두 `.nupkg` 를 만들어요. 판 번호는 새로 만든 `Directory.Build.props`(지금 0.3.0) 한 곳이에요. 재생 라이브러리를 고쳐 다시 넘길 때는 판을 올려요.
- 확인: 저장소 밖의 새 WPF 앱이 이 묶음만 설치해서(소스 참조 없이) 테토의 `wave` 를 띄웠어요. 확인 이미지 `samples/_check/nuget_1211/`.
- 넘길 것: `.nupkg` 두 개 + 캐릭터 폴더(`character.json`, `images/`, `animations/`). 캐릭터 폴더는 저장소에 없으니 따로 건네요.

## 2-00. 2026-12-11 테토 다시 불러옴 [사용자 요청]
- 테토 `final_v2` 가 새로 나와(손 레이어 `hand_l`·`hand_r` 가 생김, 레이어 38장) `samples/teto_v2` 를 바꾸고 `samples/_imported/teto` 를 다시 만들었어요: `import` → `motions`(43개) → `commonparts`(표정·손 모두 들어감). 뼈 29개, 칸 36개.
- 예전 것은 `samples/_old/` 에 옮겨 뒀어요(예전 `_imported/teto` 의 동작은 공용 동작과 똑같아서 잃은 것 없음).
- 확인 이미지 `samples/_check/teto_1211/`: `불러오기_비교.png`, `손_표정.png`, `동작_1.png`·`동작_2.png`, `motions/`(43종 시트). 아래에 "테토는 손 그림이 없다"고 적힌 곳은 이제 옛말이에요.
- 레이(`rei_chibi_sprite_2`)는 사용자가 괜찮다고 해서 건드리지 않았어요.

## 2-0. 2026-12-10 에 더한 것 [사용자 요청]
- **공용 표정·손**(`DESIGN.md` 20장): 미쿠 샘플의 표정 11종(2026-12-17 에 `ouch`, 12-19 에 `sulk` 를 더해 13종)·왼손 9종·오른손 9종(2026-12-21 에 `fist_back`, `mic_back`, `point_back`, `clap` 을 더함) 그림을 `examples/common_parts/` 에 두고 도구에 넣었어요(`CommonParts`). 그림을 공개 저장소에 올려도 된다고 사용자가 정했어요. 평소 눈·눈동자·눈썹·입·손은 캐릭터 것 그대로, 눈썹은 캐릭터 색으로 칠해요.
  - 편집기 "그림 바꾸기" 탭의 **공용 표정·손 넣기** 단추, 명령줄 `Cli commonparts <폴더>`. 없는 값만 더해요.
  - 테토 복사본에 넣어 확인: `samples/_check/공용표정_테토.png`, 편집기 화면 `samples/_check/공용표정_편집기_넣기전.png`·`공용표정_편집기_넣은뒤.png`. `samples/_imported/teto` 자체에는 아직 안 넣었어요.
  - 미쿠에서 표정·손을 지운 복사본에 다시 넣으면 원래 `character.json` 과 칸·묶음·그림 자리가 똑같이 나와요.
  - 테토 샘플은 손이 아래팔 그림에 붙어 있어 손은 건너뛰어요. 손 피부색은 안 맞춰요(한계).
  - 릴리즈 `v0.2.0` 에 들어 있어요(2026-12-10 올림). 사용자가 확인했어요.
- **열기·불러오기 원본을 파일 고르기 창으로**(`DESIGN.md` 19장): 폴더 고르기 창에서는 `character.json` 이 안 보여 찾기 힘들다는 의견. 사용자가 직접 눌러 보고 확인했어요(2026-12-10)

## 2-1. 2026-12-08 에 더한 것 [사용자 요청]
- 타임라인: 행 이름을 누르면 그 뼈가 골라짐, 행 이름을 끌어 순서 바꾸기, 빈 자리 더블클릭으로 키 넣기 (`DESIGN.md` 12.10)
- 동작 "복제" 단추 (이어지는 동작을 만들 때)
- **그리는 순서**: 설정 모드에서 칸 순서 바꾸기, 애니메이트 모드에서 `order` 트랙 키(동작 중에만 팔을 얼굴 앞으로 등). 파일 형식에 트랙 종류가 하나 늘었어요 (`DESIGN.md` 8장·12.9)
- **표정 파츠별 바꾸기**: `face.eyes`·`face.brows`·`face.mouth`·`face.blush` … 묶음을 불러올 때 만들어요(이미 불러온 캐릭터는 `ChibiRig.Cli parts <폴더>`). 표정 위에 덮어써요 (`DESIGN.md` 8장). 확인 이미지 `samples/_check/표정_파츠별.png`
- **그림 더하기·파일 바꾸기**: "그림 바꾸기" 줄의 `+`(두 모드, 애니메이트에서는 키도 넣음), 설정의 "그림 파일 바꾸기…"·"새 그림 더하기…" (`DESIGN.md` 12.9). 등록·파일 바꾸기는 설정, 애니메이트에는 더하기 단추만 [사용자]
- **좌우 뒤집기**: 애니메이트에서 뼈를 고르면 "이 뼈 좌우 뒤집기" 단추. 크기 X 부호 키 + 제자리에 있게 보정한 회전 키(뒤의 회전 키도 같이 옮김). 보정 각도는 그림에서 자동으로 구해요(`EditorSession.RestLean`). 확인 이미지 `samples/_check/뒤집기_제자리_비교.png`
- **손 뼈 `hand_l/r`**: 불러올 때 만들어요(`HandBones.Add`, `DESIGN.md` 5장). 이미 불러온 캐릭터는 `Cli hands <폴더>`. `samples/_imported/miku` 에 적용함(뼈 27개, 전후 그림 같음). 테토 샘플은 손 그림이 없어 안 만들어져요. 확인 이미지 `samples/_check/손뼈_뒤집기_비교.png`
- **박수 네 동작을 손만 뒤집게 바꿈**(`tools/gen_motions.py` 의 `FLIP_HAND`, 팔 각도 다시 맞춤). 확인 이미지 `samples/_check/motions/박수_네가지.png`. 사용자 확인 기다림
- 박수: 손을 소매 밖으로 당김(왼 10px, 오른 18px), 벌리는 폭 넓힘, 손목 스냅 [사용자 의견]. 드롭다운 자동 스크롤 끔(`App.xaml.cs`, 사람 손으로 확인 필요)
- **옆 패널을 탭으로**(`DockArea`·`DockLayout`, `DESIGN.md` 12.3): 트리 / 속성 / 그림 바꾸기 / 공통 동작. 탭 끌어 옮기기, `⇄` 로 좌우 옮기기, 배치 기억. 스크린샷 `samples/_check/editor5/`. **탭 끌기·배치 기억은 사람 손으로 확인 필요**
- 확인: 시험 107개 통과, 스크린샷 `samples/_check/editor4/`, 창 띄워 보기 종료 코드 0. 진짜 마우스(행 끌기·더블클릭)는 사람 손으로 안 눌러 봤어요.

- `clap_stand` 다시 만듦: 사용자가 편집기로 잡은 자세(`samples/_imported/miku/animations/clap tmp init.json`, 사용자 파일이라 그대로 둠)를 다듬어 `clap_stand_init`·`clap_stand`·`clap_sit_init`·`clap_sit` 으로. 사용자 확인을 기다려요 ✋

## 3. 하던 것
- **눈 움직임(`DESIGN.md` 21장) [사용자 승인 2026-12-18]:** 반쯤 감은 눈·시선을 공용 동작에 쓰려고 ① 클리핑 → ② 눈 뼈·눈 메시 → ③ 깜빡임 규칙 순서로 가요.
  - ① 클리핑은 만들었어요: 칸의 `clip`(마스크 칸 이름), 쓰는 캐릭터만 형식 판 2(`FORMAT.md`). 재생 라이브러리가 바뀌었으니 다음 릴리즈 때 0.3.0 으로(릴리즈는 사용자가 요청할 때). 편집기 화면에는 `clip` 을 고르는 칸이 없고 열고 저장할 때 남기기만 해요. 샘플 폴더의 캐릭터에는 아직 `clip` 을 안 넣었어요.
  - ② 눈 뼈·눈꺼풀도 만들었어요(21-2장): `eyelid_l/r`(세로 크기 1 = 뜸, 0 = 감음), `iris_l/r`(이동 = 시선). 명령줄 `eyes <폴더>`, 새로 불러올 때는 자동. 형식은 안 바뀜. 확인 이미지 `samples/_check/eye_1218/눈뼈_<캐릭터>.png`. `samples/_imported/miku`·`teto` 에도 넣었어요(2026-12-19, 사용자 요청). 두 샘플의 `character.json` 이 판 2 라서 옛 재생 라이브러리(NuGet 0.2.0)로는 안 열려요.
  - ③ 깜빡임도 만들었어요(21-3장, 2026-12-19): 눈꺼풀 뼈가 있는 캐릭터는 눈꺼풀이 0.07초 감기고 0.06초 감은 채 있다가 0.11초에 떠요(뼈가 없으면 예전처럼 0.12초 바꿔 끼움). 방식은 앱이 `ChibiPlayer.BlinkStyle` 로 골라요: `LidAndImage`(기본, 거의 감긴 동안 `calm` 그림) / `LidOnly`(눈꺼풀만, 일자 눈). 명령줄 `render --blink lid|image`. 편집기 공통 동작 탭에 미리보기용 "깜빡임 방식" 칸(저장 안 됨). 확인 이미지 `samples/_check/eye_1218/깜빡임_만든것.png`.
  - 남은 것 ✋: 깜빡임 시간 값과 기본 방식(Claude 가 정한 값 그대로), `sulk` 에서 깜빡임을 켤지(지금 꺼 둠), 다른 공용 동작에 반쯤 감은 눈·시선을 넣을지. 새 릴리즈(0.3.0)는 사용자가 요청할 때.

## 4. 할 것
1. 사용자가 편집기를 실제로 써 보고 고칠 점 알려 주기 ✋ (진짜 마우스 끌기·키보드·파일 고르기 창은 아직 사람 손으로 안 눌러 봤어요)
2. 공용 동작을 실시간 재생으로 보기(지금까지는 정지 화면 시트로만 확인). `sit_to_work`, 자는 동작으로 이어지는 것, 테토 대부분은 그리기만 하고 열어 보지 않았어요
3. 미쿠·테토 몸 파츠를 같게 맞추기. 그 전에는 테토에서 다리를 뒤집는 순간이 조금 튀어요
4. 이펙트가 머리를 따라가야 하면 재생기에 머리 위치를 알려 주는 함수 더하기(지금은 없어요)
5. 사용자에게 물어 둔 것: `work_sit`·`hum_sit`·`stretch` 의 발도 다른 앉은 자세처럼 앞을 보게 둘지, 이펙트 한 장에 1/12초가 앱과 맞는지 ✋
7. 푸시는 사용자가 요청할 때
8. 뒤 후보(`DESIGN.md` 17장·12.1): 메시 점 손으로 고치기, IK, 곡선 그래프, 뼈 여러 개 고르기, 스프라이트 시트, 사용자 WPF 앱에 붙이기

알아 둘 것:
- 바꿔 끼우기 트랙에서 **첫 키 앞은 첫 키의 값**이에요(설계 8장). 처음에는 기본 표정이었다가 바뀌게 하려면 0초에 `default` 키를 넣어요.
- `EditorDocument` 는 되돌리기를 하면 `Character` 를 새 객체로 바꿔요. 화면 코드는 객체를 쥐고 있지 말고 매번 `Doc.Character` 에서 꺼내요.
- 편집기 조작을 바꿀 때는 `EditorSession` 에 넣고 시험을 써요. 화면은 넘기기만 해요.
- `TextBox` 등을 물려받은 클래스에는 `App.xaml` 의 기본 스타일이 저절로 안 붙어요(직접 `Style` 을 넣어요).
- Bash 에서 `dotnet` 이 안 잡히면 PATH 에 `Program Files/dotnet` 을 더해요.

## 4-1. 빌드·시험 명령
- `dotnet build ChibiRig.sln` / `dotnet test ChibiRig.sln` (종료 코드 0 = 통과)
- 샘플 불러오기: `ChibiRig.Cli import samples/miku_v2 samples/_imported/miku`
- 그리기: `ChibiRig.Cli render samples/_imported/miku --swap face=smile --out a.png`
- 동작 시트: `ChibiRig.Cli sheet samples/_imported/miku --anim wave --frames 8 --out sheet.png`
- 편집기: `ChibiRig.Editor --open samples/_imported/miku`
- 내보내기: `powershell -ExecutionPolicy Bypass -File tools/publish.ps1 [-NoRuntime] [-Zip] [-PackOnly]` → `dist/ChibiRigEditor/`, `dist/ChibiRigCli/`, `dist/nuget/`(재생 라이브러리 NuGet 묶음. 판 번호는 `Directory.Build.props`)
- 공용 동작 넣기: `ChibiRig.Cli motions <캐릭터 폴더> [--overwrite]` (스크린샷에서는 `--add-stock`)
- 편집기 스크린샷: `ChibiRig.Editor --screenshot <폴더> --open <캐릭터> --mode setup|animate [--tool rotate|translate|scale|create|weights] [--bone 뼈] [--slot 칸] [--show mesh,weights] --size 1280x720 --scale 1.5`
- 편집기 창 띄워 보기: `ChibiRig.Editor --open <캐릭터> --exit-after 3` (종료 코드 0 = 통과)
- 본보기 앱: `ChibiRig.SampleApp samples/_imported/miku --anim wave` (오른쪽 클릭 → 끝내기)

## 5. 검증 기준
`docs/검증정책.md` 를 따라요. 이 프로젝트에 맞춘 표는 `DESIGN.md` 14장. 요약:
- **결정론적 통과**: `dotnet build`·`dotnet test` 종료 코드로 통과를 정해요.
- **재현 가능한 반려**: 실패라고 할 때는 재현 명령과 로그를 붙여요.
- **시험 무결성**: 검증할 커밋을 고정하고, 시험을 지우거나 약하게 하거나 건너뛰어 통과시키지 않아요.
- **수정 범위 제한**: 맡은 일 밖의 수정, 불필요한 리팩터링·방어 코드 금지.
- **반복 반려 차단**: 같은 일이 2번 반려되면 원인 분석, 3번이면 자동 수정 중단.
- **시각적 검증**: 편집기 UI를 바꾸면 여러 화면 크기·확대 배율에서 스크린샷을 찍어 실제 화면을 봐요. 재생 결과는 PNG로 그려 눈으로 확인(글자는 한국어).

## 6. 지킬 조건
- 게임 에셋의 그림·데이터를 이 도구의 결과물이나 기본값에 넣지 않아요. 게임 에셋으로 이미지 생성 모델을 학습하지 않아요.
- `samples/` 는 커밋하지 않아요.
- 커밋·푸시는 사용자가 요청할 때만. 문서·코드에 개인 경로나 이메일을 쓰지 않아요.
- 사용자에게는 한국어로 답해요.
- 새 패키지(NuGet)는 `DESIGN.md` 6장에 적힌 것 말고는 넣기 전에 사용자에게 물어요.
