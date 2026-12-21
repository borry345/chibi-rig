# chibi-rig 빠른 사용 안내

나눈 레이어(`final_v2`)를 받아서 움직이는 캐릭터로 만들고, WPF 앱에서 재생하기까지의 순서예요.
자세한 설계는 [DESIGN.md](DESIGN.md)에 있어요.

## 0. 준비
입력은 `sd-character-i2l` 1~9단계 결과인 `final_v2` 폴더(`rig.json` 과 레이어 그림이 들어 있는 곳)예요.

**받아서 쓴다면** 저장소의 [Releases](https://github.com/borry345/chibi-rig/releases)에서 `ChibiRigEditor.zip`(편집기)과 `ChibiRigCli.zip`(명령줄)을 받아 풀어요. 편집기는 그 안의 `ChibiRig.Editor.exe` 를 실행하면 돼요. 폴더는 어디에 둬도 되고, 설치할 것은 없어요.

**소스에서 직접 만든다면** Windows 와 .NET 8 SDK 가 필요해요. 저장소 폴더에서 내보내기를 한 번 돌려요.

```
powershell -ExecutionPolicy Bypass -File tools/publish.ps1
```

| 결과 | 위치 |
|---|---|
| 편집기 | `dist/ChibiRigEditor/ChibiRig.Editor.exe` |
| 명령줄 | `dist/ChibiRigCli/ChibiRig.Cli.exe` |

- `dist/ChibiRigEditor` 폴더를 통째로 다른 PC 에 옮겨도 돌아가요(.NET 이 같이 들어 있어요, 170MB 쯤).
- `-NoRuntime` 을 붙이면 훨씬 작아지지만, 받는 PC 에 .NET 8 데스크톱 런타임이 깔려 있어야 해요.
- `-Zip` 을 붙이면 `dist/ChibiRigEditor.zip`, `dist/ChibiRigCli.zip` 도 만들어요.
- 재생 라이브러리 묶음(`dist/nuget/*.nupkg`)도 같이 나와요. `-PackOnly` 를 붙이면 이것만 만들어요. 쓰는 법은 5장.

아래에서는 줄여서 `Editor`, `Cli` 라고 적어요.

## 1. 가져오기: `final_v2` → 캐릭터 폴더
캐릭터 폴더는 이 도구의 작업 단위예요. 편집기가 열고 저장하는 곳이고, 앱이 읽는 곳이에요.

- 편집기에서: 위쪽 **불러오기** → `final_v2` 폴더 안의 `rig.json` 고르기 → 비어 있는 새 폴더 고르기
- 명령줄에서: `Cli import <final_v2 폴더> <캐릭터 폴더>`

가져오면 뼈, 메시, 표정 묶음, 손 뼈까지 자동으로 만들어져요. 캐릭터 폴더 안은 이렇게 돼요.

```
<캐릭터 폴더>/
  character.json    뼈·칸·그림·메시·묶음
  images/           파츠 그림
  animations/       동작 파일 (동작 하나에 json 하나)
```

## 2. 공용 동작 넣기
미리 만든 동작 67종(손 흔들기, 박수, 걷기 등)이 편집기 안에 들어 있어요.

- 편집기에서: **애니메이트** 모드 → 타임라인의 **공용 동작 넣기** → `Ctrl+S` 로 저장
- 명령줄에서: `Cli motions <캐릭터 폴더>`

이미 있는 이름의 동작은 건드리지 않아요. 손으로 고친 동작이 덮어써지지 않아요.

- 같은 과정으로 나눈 같은 체형의 캐릭터라면 그대로 맞아요. 캐릭터에 없는 뼈의 움직임은 건너뛰어요.
- 숨쉬기·머리카락 흔들림·눈 깜빡임은 **공통 동작**이라서 파일 없이도 어떤 동작에나 자동으로 얹혀요.

### 표정·손 그림이 없는 캐릭터라면
공용 동작은 `smile`, `fist_palm` 같은 이름으로 표정·손 그림을 불러 써요. 캐릭터에 그 그림이 없으면 표정·손만 안 바뀌어요. 이럴 때는 편집기에 든 공용 표정 13종과 손 모양(왼손 6종, 오른손 7종)을 넣어요.

- 편집기에서: 옆 패널 **그림 바꾸기** 탭 → 맨 아래 **공용 표정·손 넣기** → `Ctrl+S` 로 저장
- 명령줄에서: `Cli commonparts <캐릭터 폴더>`

평소 눈·눈썹·입·손은 그 캐릭터의 그림을 그대로 쓰고, 이미 있는 값은 건드리지 않아요. 눈썹은 캐릭터의 눈썹 색으로 칠해서 넣어요. 손이 아래팔 그림에 붙어 있어 손 칸이 따로 없는 캐릭터는 손을 건너뛰어요.

## 3. 편집기에서 보고 고치기
`Editor` 를 실행하고 **열기**로 캐릭터 폴더를 골라요. (`Editor --open <캐릭터 폴더>` 로 바로 열 수도 있어요.)

- **최근 ▾** 을 누르면 전에 연 캐릭터 폴더 8개까지가 나와요.
- **열기**는 캐릭터 폴더 안의 `character.json` 을 고르면 그 폴더가 열려요(창에 파일이 다 보여요).
- 고르기 창은 지난번에 쓴 자리에서 열려요. 처음에는 문서 폴더에서 열려요.
- 저장은 언제나 연 캐릭터 폴더에 해요. 캐릭터 폴더는 어디에 둬도 돼요.

**모드 두 가지**
- **설정 (1)** : 뼈 위치, 메시, 가중치를 고쳐요. 여기서 바꾼 것이 기본 자세가 돼요.
- **애니메이트 (2)** : 동작을 만들고 고쳐요.

**동작 만들기(애니메이트 모드)**
1. 아래 타임라인에서 동작을 고르거나 **새 동작**을 눌러요.
2. 시각을 옮기고, 뼈를 골라 회전·이동·크기 도구로 끌어요.
3. **자동 키**가 켜져 있으면 끌자마자 키가 들어가요. 꺼져 있으면 `K` 로 넣어요.
4. `Space` 로 재생해 봐요.
5. `Ctrl+S` 로 저장해요. 캐릭터 폴더에 그대로 저장돼요.

**단축키**

| 키 | 하는 일 |
|---|---|
| `1` / `2` | 설정 / 애니메이트 모드 |
| `C` / `V` / `X` | 회전 / 이동 / 크기 도구 (회전 중 `Shift` = 15° 단위) |
| `N` / `B` | 뼈 만들기 / 가중치 칠하기 (설정 모드) |
| `F` | 화면에 맞추기 |
| `Space` | 재생·멈춤 |
| `Home`, `←` `→` | 처음으로, 한 칸씩 이동 |
| `Ctrl+←` `Ctrl+→` | 앞 키 / 뒤 키로 |
| `K` / `Delete` | 키 넣기 / 고른 키 지우기 |
| `Ctrl+C` `Ctrl+V` | 키 복사 / 붙이기 |
| `Ctrl+S` `Ctrl+Z` `Ctrl+Y` | 저장 / 되돌리기 / 다시 하기 |

옆 패널의 탭은 끌어서 순서와 위아래 자리를 바꿀 수 있고(`⇄` 는 패널을 반대쪽으로), 배치는 다음에 열 때도 남아 있어요.

## 4. 그림으로 확인하기 (선택)
편집기를 열지 않고 결과를 PNG 로 뽑을 수 있어요.

```
Cli render <캐릭터 폴더> --anim wave --t 0.5 --out a.png
Cli sheet  <캐릭터 폴더> --anim wave --frames 8 --out sheet.png
```

`Cli` 만 실행하면 쓸 수 있는 옵션이 모두 나와요.

## 5. 앱에서 재생하기
내 WPF 앱에 넣을 때는 `ChibiRig.Runtime` 과 `ChibiRig.Wpf` 를 참조하고, 화면에 `ChibiView` 를 하나 둬요.

```xml
<Window xmlns:chibi="clr-namespace:ChibiRig.Wpf;assembly=ChibiRig.Wpf" ...>
    <chibi:ChibiView x:Name="Chibi" />
</Window>
```

캐릭터 폴더를 읽어서 넘기고, 재생할 동작 이름을 정하면 돼요. 전체 코드는 `src/ChibiRig.SampleApp/` 에 있어요(투명 창에 캐릭터만 띄우는 본보기 앱이고, 소스에서 `dotnet run --project src/ChibiRig.SampleApp -- <캐릭터 폴더> --anim wave` 로 돌려 볼 수 있어요).

```csharp
Chibi.Character = CharacterIO.Load(folder);   // 캐릭터 폴더를 읽어서 넘겨요
Chibi.AnimationName = "wave";                 // 재생할 동작
Chibi.FacingRight = true;                     // 좌우 반전 (선택)
Chibi.BlinkStyle = BlinkStyle.LidOnly;        // 깜빡임 방식 (선택). 기본은 LidAndImage
```

앱에 같이 넣어야 하는 것은 캐릭터 폴더 하나예요(`character.json`, `images/`, `animations/`).

### 소스 없이 묶음(NuGet)으로 받아 쓸 때
`ChibiRig.Runtime.<판>.nupkg`, `ChibiRig.Wpf.<판>.nupkg` 두 파일을 받았다면 소스는 필요 없어요.

1. 두 파일을 한 폴더에 둬요. 예: 솔루션 폴더 아래 `packages-local/`
2. 솔루션 폴더에 `nuget.config` 를 만들어 그 폴더를 원본으로 더해요.
   ```xml
   <configuration>
     <packageSources>
       <add key="chibi-rig" value="packages-local" />
     </packageSources>
   </configuration>
   ```
3. WPF 프로젝트(.NET 8, `net8.0-windows`)에서 `ChibiRig.Wpf` 하나만 설치해요. `ChibiRig.Runtime` 과 SkiaSharp 는 따라와요.
   ```
   dotnet add package ChibiRig.Wpf --version <판>
   ```

그다음은 위의 XAML·C# 과 똑같아요. 새 판을 받으면 파일을 폴더에 넣고 버전 숫자만 올려요.

`ChibiRig.Runtime` 을 쓰지 않고 폴더를 직접 읽어야 한다면(다른 언어·엔진), 폴더와 JSON 의 구조는 [`FORMAT.md`](FORMAT.md) 에 있어요.
