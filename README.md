# my_secretary

Windows 바탕화면 위를 돌아다니는 마스코트 비서예요. 걷고, 날고, 자고, 배고파하면서 일정·할 일·메일·날씨를 말풍선으로 알려 줘요. 외부 서비스 연결은 모두 선택이에요.

C# / WPF로 만들었고 `my_secretary.exe` 하나로 돌아요(.NET 설치 필요 없음). 예전 Python 판에서 쓰던 저장 파일(`data` 폴더, `save.json`, 암호화된 토큰)과 `settings_local.py`는 그대로 이어서 쓸 수 있어요. Python 판 코드는 저장소에서 뺐고, git 기록(`8ce7797` 커밋까지)에 남아 있어요.

> 개인 프로젝트예요. 누구나 내려받아 쓸 수 있어요. 다만 캐릭터 그림은 저작권 때문에 이 저장소에 **들어 있지 않아서**, 실행하려면 그림 파일 한 장을 직접 넣어야 해요. [시작하기](#시작하기)부터 따라 하세요.

## 주요 기능

- **마스코트**: 화면 위를 걷거나 날고, 창 위에 앉고, 열매·공을 따라가요. 클릭하면 반응해요.
- **다마고치**: 배부름·기분·친밀도가 시간에 따라 줄고, 먹이를 주면 올라요. 친밀도 Lv.10마다 볼이 몬스터볼 → 슈퍼볼 → 하이퍼볼 → 마스터볼 → 프리미어볼 → 사파리볼 → 레벨볼 → 프렌드볼로 바뀌어요. 상태 카드의 볼 이름을 누르면 지금까지 얻은 볼 중 하나를 골라 쓸 수 있어요. 재우기(포모도로 25분)를 누르면 볼 안에 들어가 자요. 쉬는 중에 혼자 잠들지는 않아요. 휴일(주말·공휴일·내 연차)에는 수치가 줄지 않아요.
- **일정·업무** (모두 선택)
  - Google 캘린더: 오늘 일정, 연차 읽기, 일정 넣기
  - Notion: 내 할 일, 팀 일정, 일일 업무 쓰기, 18:30 자동 마감
  - Gmail(IMAP): 새 메일 알림, 오전 브리핑 메일
  - Slack: 안 읽은 메시지 확인
- **날씨**: 퇴근길(18~19시) 날씨 안내, 지금 비가 오면 우산을 들고 있어요.
- **편의 기능**: 18:30 이후 자리를 비우면 PC 자동 종료(켜고 끄기 가능), 점심·퇴근 시간 응원 포즈, Claude Code 작업 상태 표시.
- **단축키**: `Ctrl+Alt+N` 할 일 빠른 추가, `Ctrl+Alt+K` 클로드에게 묻기, `Ctrl+Alt+H` 숨기기, `Ctrl+Alt+D` 일일 업무 창.
- **도감**: `characters/` 폴더에 그림과 설정을 넣으면 새 캐릭터를 키울 수 있어요. 캐릭터마다 밥 먹는 모습·Claude 작업 중 모습(여러 장이면 움직이는 그림)을 넣거나, 몬스터볼 없이 제자리에서 자게 할 수도 있어요. 방법은 [`characters/_양식/README.txt`](characters/_양식/README.txt).

## 동작 흐름

### 켜질 때

```mermaid
flowchart TD
    A([my_secretary.exe / run_secretary.bat]) --> B{이미 켜져 있나?}
    B -- 예 --> Z([그냥 끝남])
    B -- 아니요 --> C[예전 위치 파일 정리<br/>토큰·save.json → data/<br/>캐릭터 그림 → characters/rowlet/]
    C --> D[settings_local.py 읽기<br/>없으면 빈 기본값]
    D --> E[캐릭터 불러오기<br/>DEFAULT_SPECIES 또는 저장된 캐릭터]
    E --> F{character.png 있나?}
    F -- 없음 --> X([오류로 꺼짐<br/>data/error.log 확인])
    F -- 있음 --> G[save.json 에서 수치 불러오기<br/>배부름·기분·친밀도]
    G --> H[투명 창 만들고 볼 옆에 등장]
    H --> I[[매 틱 메인 루프 시작]]
```

### 켜져 있는 동안

```mermaid
flowchart LR
    subgraph LOOP["매 틱 (main_loop)"]
        direction TB
        T1[입력 확인<br/>클릭·드래그·단축키] --> T2{지금 상태}
        T2 -- 재우기/퇴근 예고 --> S1[볼 안에서 자기]
        T2 -- 밥 --> S2[열매 먹기<br/>또는 밥 먹는 그림]
        T2 -- Claude 작업 중 --> S3[생각 구름<br/>또는 작업 중 그림]
        T2 -- 평소 --> S4[걷기·날기·창 위에 앉기<br/>볼 주변 / 자유롭게]
        S1 & S2 & S3 & S4 --> T3[그리기<br/>배고픔·뾰로통 표정, 비 오면 우산]
    end

    subgraph POLL["주기적으로 확인 (모두 선택)"]
        direction TB
        P1[Gmail 새 메일 · 1분]
        P2[Slack 안 읽은 메시지 · 1분]
        P3[Google 캘린더 · Notion 일정/할 일]
        P4[날씨 · 비 확인]
        P5[Claude Code 훅 상태 파일]
        P6[다마고치 수치 감소 · 1분<br/>휴일에는 멈춤]
    end

    POLL --> B1[(말풍선 알림)]
    LOOP --> B1
    P6 --> SV[(data/save.json)]
```

### 하루 흐름

```mermaid
flowchart LR
    M1[아침 첫 입력<br/>출근 인사] --> M2[오전 브리핑 메일 도착<br/>신문을 물고 알림 · 연차 반영]
    M2 --> M3[일하는 동안<br/>알림 · 90분마다 스트레칭 · 포모도로]
    M3 --> M4[12:30 점심 응원]
    M4 --> M5[18:00 퇴근 전 마무리 요약<br/>퇴근길 날씨]
    M5 --> M6[18:30 일일 업무 자동 마감<br/>퇴근 응원]
    M6 --> M7{10분간 입력 없음?<br/>자동 종료 켜짐}
    M7 -- 예 --> M8[3분 예고<br/>볼 안에 들어감]
    M8 -- 마우스 움직임 --> M3
    M8 -- 그대로 --> M9([PC 종료])
    M7 -- 아니요 --> M3
```

## 실행 환경

- Windows 10/11.
- 설치할 것 없음. `my_secretary.exe` 하나로 돌아요 (.NET 포함, 약 150MB. 빨리 켜지도록 압축하지 않았어요).

## 시작하기

1. **내려받기**: 둘 중 하나로 받아요.
   - 이 저장소 페이지 위쪽의 초록색 **Code** 버튼 → **Download ZIP**을 누르고, 받은 ZIP을 원하는 폴더에 풀어요.
   - 또는 Git이 있으면 아래처럼 받아요.
     ```
     git clone https://github.com/yoonheon051/my_secretary.git
     ```
2. **캐릭터 그림 넣기**: 배경이 투명한 PNG 한 장을 `character.png`라는 이름으로 `characters\rowlet` 폴더에 넣어요(폴더가 없으면 만들어요). 자세한 건 [캐릭터 그림](#캐릭터-그림).
   - **이 파일이 없으면 켜지지 않아요.** (C# 판은 어디에 넣어야 하는지 알려 주는 창을 띄우고 꺼져요.)
   - 이 한 장만 있어도 실행돼요. 다른 모습(자는 모습, 배고픈 모습 등)은 선택이에요.
3. **실행**: [`app` 릴리스](../../releases/tag/app)에서 `my_secretary.exe`를 받아 **1번에서 받은 폴더(`characters` 폴더가 있는 곳)** 에 두고 더블클릭해요. 같은 폴더의 `run_secretary.bat`으로 켜도 돼요.
   - exe 는 자기가 있는 폴더부터 위로 올라가며 `characters`·`data` 폴더를 찾아요. 다른 곳에 두려면 `my_secretary.exe --root <프로젝트 폴더>` 로 실행해요.
   - 직접 빌드하려면 .NET 8 SDK 를 설치하고 `dotnet publish app/MySecretary.csproj -c Release -o .` 을 실행해요.
4. 이미 켜져 있으면 또 켜지지 않아요.

> **처음 켜고 바로 확인하세요**: 18:30 이후 자리를 비우면 PC가 자동으로 꺼지는 기능이 **기본으로 켜져 있어요.** 원하지 않으면 마스코트를 우클릭해서 `설정·기타` 메뉴의 "18:30 이후 자리를 비우면 PC 자동 종료"를 꺼 주세요.

일정·메일·Slack 같은 외부 서비스 연결은 모두 선택이에요. 안 해도 마스코트와 다마고치는 쓸 수 있어요. 연결하려면 [내 설정과 비밀 값](#내-설정과-비밀-값)을 보세요.

## 캐릭터 그림

그림 파일은 `.gitignore`로 제외돼서 저장소에 없어요. **직접 만든 그림이나 쓸 권한이 있는 그림**을 `characters\rowlet` 폴더에 넣어요. (예전처럼 프로젝트 폴더 바로 아래에 넣어도, 켤 때 이 폴더로 옮겨져요.)

| 파일 | 설명 |
| --- | --- |
| `character.png` | **필수.** 평소 모습. 배경이 투명한 PNG, 왼쪽을 보는 그림 |
| `character_sleep.png`, `character_hungry.png`, `character_grumpy.png` | 자는 모습, 배고픈 모습, 뾰로통한 모습 (선택) |
| `character.json` | 눈·입 좌표 등 설정 (선택) |

- 파일 형식은 PNG예요. JPG는 안 돼요.
- 처음에는 아무 PNG 한 장으로 시험해 봐도 돼요. 투명 배경에 둥근 그림만 있어도 돌아가요(그렇게 시험했어요).
- 눈 깜빡임 같은 표정 효과는 `character.json`에 눈 위치를 적어야 그림 위에 덧그려져요.

그림 크기·좌표 지정 방법은 [`characters/_양식/README.txt`](characters/_양식/README.txt)의 설명을 따라요(새 캐릭터용 설명이지만 같은 방식이에요).

### 새 캐릭터 추가 (도감)

`characters/_양식` 폴더를 복사해서 영어 이름으로 바꾸고(`_`로 시작하면 도감이 건너뛰어요), `character.png`와 `species.json`을 채워요. 상태 카드의 이름을 누르면 도감이 열리고 "함께 키우기"로 바꿀 수 있어요. 수치는 캐릭터마다 따로 저장돼요.

`species.json`에서 고를 수 있는 것:

| 항목 | 설명 |
| --- | --- |
| `poses.hungry` / `sleep` / `grumpy` | 평소 그림 위에 눈·입을 덧그리거나, 따로 그린 그림을 써요 |
| `poses.eat` | 밥 먹는 모습. 있으면 열매 없이 그 자리에서 바로 먹어요 |
| `poses.busy` | Claude 작업 중 모습. 없으면 생각 구름이 떠요 |
| 폴더 + `ms` | `image`에 폴더 이름을 적으면 안의 PNG를 순서대로 넘겨 움직이는 그림이 돼요 |
| `ball` | `false`면 몬스터볼 없이 제자리에서 자요 |
| `balls` | 친밀도 레벨별 볼 이름·무늬·색 |

처음 함께할 캐릭터는 `settings_local.py`의 `DEFAULT_SPECIES`(캐릭터 폴더 이름)로 정해요. 비워 두면 나몰빼미예요.

**저작권 안내**: 포켓몬과 캐릭터 이름은 닌텐도·게임프리크·크리처스·포켓몬 컴퍼니의 것이에요. 이 프로젝트는 비공식 팬 프로젝트이고 이들과 관련이 없어요. 포켓몬 그림을 쓴다면 개인적으로만 쓰고 다시 배포하지 마세요.

## 내 설정과 비밀 값

개인 값은 저장소에 올라가지 않는 파일에만 둬요. `settings_local.py`를 뺀 나머지는 모두 `data` 폴더에 있어요(처음 켤 때 만들어져요).

- **`settings_local.py`**: `settings_local.example.py`를 복사해서 이름을 바꾸고 값을 채워요. Notion 이메일·데이터베이스 ID, 날씨 위치, 기본 캐릭터(`DEFAULT_SPECIES`)가 들어가요. 없으면 빈 기본값을 써서, Notion 기능은 꺼진 채 돌아가요.
  - 이름은 `.py`지만 Python 없이 앱이 직접 읽어요. 한 줄에 `이름 = "글자"` 또는 `이름 = 숫자` 꼴로만 적어요(`#` 뒤는 설명).
- **토큰 파일(`*.dat`)**: 앱 화면(우클릭 메뉴의 연결 창)에서 입력하면 Windows 계정으로만 풀 수 있게 암호화(DPAPI)해서 저장해요. 다른 PC나 다른 Windows 계정에서는 읽을 수 없어요.
- **`client_secret.json`**: Google 캘린더용. Google Cloud Console에서 "데스크톱 앱" 클라이언트를 만들어 받은 파일을 `data` 폴더에 넣어요.
- **`save.json`**: 키운 기록(레벨, 친밀도 등). 자동으로 만들어져요.

위 파일들은 모두 `.gitignore`에 들어 있어요. **올리기 전에 `git status`로 한 번 더 확인하세요.**

## 폴더 구조

```
app/                    앱 코드 (MySecretary.csproj, C# / WPF)
  Program.cs            시작 파일. --claude-hook 이면 Claude Code 훅으로만 동작
  Config.cs             설정 숫자·경로·말 모음 (동작을 바꾸려면 여기부터)
  Species.cs            포켓몬(캐릭터) 정의
  ClaudeHook.cs         Claude Code 작업 상태를 앱에 알리는 훅
  Pet/*.cs              마스코트 동작 (그리기, 걷기, 볼, 도감, 일일 업무 창 등)
  Services/*.cs         Google 캘린더, Notion, Gmail(MailKit), Slack, 날씨·공휴일
  Painter.cs            그리기 판 (픽셀마다 투명도)
tests/MySecretary.Tests/  단위 시험 (xUnit)
.github/workflows/build_exe.yml  시험 → my_secretary.exe 빌드 → 'app' 릴리스에 올림 (PR 에서는 시험·빌드만)
run_secretary.bat       my_secretary.exe 를 켜는 파일
settings_local.example.py  내 설정 예시
characters/_양식/       새 캐릭터 추가 양식과 설명
characters/rowlet/      기본 캐릭터 그림 (직접 넣음, 저장소에 없음)
data/                   토큰·저장·휴일·오류 기록 (자동으로 생김, 저장소에 없음)
```

## 알아 둘 점

- Windows 전용이에요(투명 창, DPAPI 암호화, 자동 종료 등에 Windows 기능을 써요).
- 개인 업무 환경에 맞춰 만든 프로젝트라서 Notion 데이터베이스 항목 이름(예: 일정·일일업무 DB의 속성 이름)이 다르면 그대로는 동작하지 않을 수 있어요.
- 18:30 이후 자동 종료는 **켜 둔 상태가 기본값**이에요. 처음 켜면 우클릭 메뉴(`설정·기타`)에서 끌 수 있어요. 마우스·키보드 입력이 10분 없을 때만 동작하고, 3분 예고 뒤에 꺼져요. 그 사이 마우스를 움직이면 취소돼요.
- 처음 켜면 공휴일 정보를 받으려고 인터넷에 접속해서 `data/holidays.json`을 만들어요.
- Claude Code 작업 상태를 보려면 `~/.claude/settings.json`의 훅에서 `my_secretary.exe --claude-hook <이벤트>`를 부르게 해요. 이벤트는 `UserPromptSubmit`, `PreToolUse`, `Stop`, `Notification`, `SessionEnd` 다섯 가지예요. 예:
  ```json
  "PreToolUse": [{ "hooks": [{ "type": "command", "command": "C:\\...\\my_secretary\\my_secretary.exe",
                               "args": ["--claude-hook", "PreToolUse"], "timeout": 5 }] }]
  ```
  상태 파일은 OneDrive 동기화를 피하려고 `%LOCALAPPDATA%\my_secretary`에 저장돼요.
- 문제가 생기면 `data` 폴더의 `error.log`를 확인하세요.

## 개발

.NET 8 SDK 가 필요해요.

```
dotnet test tests/MySecretary.Tests                     # 단위 시험
dotnet publish app/MySecretary.csproj -c Release -o .   # exe 를 프로젝트 폴더에 만들기
```
