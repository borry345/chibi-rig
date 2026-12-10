# chibi-rig

SD chibi 캐릭터용 규칙 기반 리깅·애니메이션 도구.

- 입력: 리깅용으로 나눈 레이어(PNG) + `rig.json`
- 편집기: WPF exe (Spine 식: 설정/애니메이트 모드, 회전·이동·크기 도구, 트리, 타임라인)
- 결과: PNG + JSON (우리 형식) → 공용 C# 재생 라이브러리로 WPF 앱에서 재생

처음 쓴다면: **[빠른 사용 안내](docs/USER_QUICK_GUIDE.md)** · 실행 파일은 [Releases](https://github.com/borry345/chibi-rig/releases)

결과 폴더(`character.json`, `images/`, `animations/`)를 직접 읽는다면: **[캐릭터 폴더 형식](docs/FORMAT.md)**

문서: [설계](docs/DESIGN.md) · [인수인계](docs/HANDOFF.md) · [배경](docs/BACKGROUND.md) · [검증정책](docs/검증정책.md)
