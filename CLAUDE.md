# chibi-rig: Claude 작업 안내

SD chibi 캐릭터용 **규칙 기반 리깅·애니메이션 도구**를 만드는 프로젝트예요.
입력은 `sd-character-i2l` 의 1~9단계에서 나눈 레이어(`final_v2/`), 결과는 **PNG + JSON(우리 형식)** 이고, 사용자가 만들고 있는 **WPF 데스크톱 앱**에서 재생해요.

## 작업 전에 꼭 읽기
1. `docs/HANDOFF.md` : 한 것 / 하던 것 / 할 것
2. `docs/DESIGN.md` : 지금까지 정한 것과 아직 열린 질문
3. `docs/검증정책.md` : 검증 규칙 (반드시 지킴)
4. `docs/BACKGROUND.md` : 이전 프로젝트에서 알게 된 것 (Stretchy Studio 시험, 게임 chibi 메시 비율, 입력 형식)

## 지금 단계
- **`DESIGN.md` 15장의 단계 1~10 을 만들었어요**(2026-12-07). 단계 9 는 편집기를 Spine 식으로 다시 짠 것(`DESIGN.md` 12장), 단계 10 은 편집기 고치기와 공용 동작(지금 67종)(`DESIGN.md` 18장)이에요. 지금은 사용자가 편집기를 써 보고 주는 의견을 반영하는 때예요. 어디까지 했는지는 `HANDOFF.md` 1장에 있어요. 바꾼 것은 확인 이미지를 사용자에게 보여 줘요.
- 설계와 다르게 만들어야 하면 먼저 `DESIGN.md` 를 고치고 사용자에게 알려요.
- 정해진 것을 다시 묻지 마세요(`DESIGN.md` 의 "정한 것" 표).

## 일하는 방식
- 사용자에게는 **한국어로** 답해요. 긴 결과 정리도 한국어로.
- 사용자가 정할 일(✋)은 대신 정하지 말고, 확인 이미지나 선택지를 보여 주고 멈춰요.
- 숫자만 보지 말고 **확인 이미지**를 만들어 눈으로 봐요. 이미지 안 글자는 한국어(PIL은 `C:/Windows/Fonts/malgun.ttf`).
- 편집기 화면(UI)을 바꾸면 여러 화면 크기·확대 배율에서 스크린샷을 찍어 확인해요(`검증정책.md`).
- 커밋·푸시는 사용자가 요청할 때만. 문서·코드에 개인 경로나 이메일을 넣지 않아요.

## 폴더
- `docs/` : 설계·인수인계·배경 문서. `FORMAT.md` 는 결과 폴더 형식(형식을 바꾸면 `DESIGN.md` 8장과 같이 고쳐요)
- `src/`, `tests/`, `rules/`, `examples/`, `ChibiRig.sln` : 코드·공통 동작 규칙·본보기 동작 (.NET 8). 빌드 `dotnet build ChibiRig.sln`, 시험 `dotnet test ChibiRig.sln`
- `tools/` : `gen_motions.py`(공용 동작 만들기), `gen_common_parts.py`(공용 표정·손 그림 묶음 만들기 → `examples/common_parts/`, `DESIGN.md` 20장), `gen_face_viewer.py`(표정을 부위별로 섞어 보는 HTML 한 장 만들기. `python tools/gen_face_viewer.py <캐릭터 폴더> <결과.html>`, 틀은 `face_viewer_template.html`), `publish.ps1`(릴리즈용 내보내기 → `dist/`, 커밋 안 함. 편집기·명령줄과 재생 라이브러리 NuGet 묶음. 판 번호는 `Directory.Build.props`. `DESIGN.md` 19장)
- `samples/_imported/`(미쿠·테토·레이), `samples/_check/`, `samples/_backup/` : 샘플을 불러온 결과, 확인 이미지, 고치기 전 복사본 (커밋 안 함)
- `samples/miku_v2/`, `samples/teto_v2/` : 시험용 입력(1~9단계 결과 복사본). **커밋하지 않아요**(.gitignore). 원본은 `sd-character-i2l` 쪽에 있어요.

## 관련 폴더 (이 PC, 같은 상위 폴더 `i2l` 안)
- `sd-character-i2l` : 그림 → 리깅용 레이어(1~9단계). 웹 페이지는 마무리 단계(사용자 결정). 리깅 모델 학습은 2026-12-05 중단.
- `get-game-asset-gfl`, `get-game-asset-ak` : 게임 chibi Spine 에셋 (참고용. **게임 에셋의 그림을 이 도구의 결과물에 넣지 않아요**)
- `rig-data*` : 게임 에셋에서 뽑은 학습 데이터·모델 (저장소 밖, 공개하지 않음)

## 실행 환경
- 이 PC: RTX 4050 Laptop 6GB, Windows 11.
- **.NET 8 SDK 8.0.428 설치됨**(2026-12-06, `winget`, 사용자 허락). 설치 전에 열린 셸에서는 `dotnet` 이 안 잡힐 수 있어요 → 새 셸을 열거나 PATH 를 다시 읽으세요.
- 파이썬이 필요하면 `..\sd-character-i2l\env\Scripts\python.exe`.
