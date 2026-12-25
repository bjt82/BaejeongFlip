# 배정플립 AI 공통 작업 규칙

이 저장소는 여러 AI 도구(Claude Code, ChatGPT/Codex, Gemini/Antigravity)가 함께 작업합니다. 작업 전에 아래 규칙을 먼저 확인하세요.

## 1. 프로젝트 개요 및 코드 구조
- **배정플립**: Windows 10/11 기본 `.NET Framework 4`만으로 동작하는 배정고등학교 플립시계 화면보호기 (`src/*.cs` 12개 파일)
- 주요 파일: `src/AssemblyInfo.cs`(버전), `src/Settings.cs`(설정·버전), `src/Program.cs`(진입점·`/selftest`·`/render`), `src/Renderer*.cs`(4개 partial 파일), `src/ConfigForm.cs`(설정 창), `src/Info.cs`(NEIS·날씨), `src/Photo*.cs`(사진 배경), `src/Perf.cs`(가벼운 모드), `src/Updater.cs`(자동 업데이트)

## 2. 컴파일러·언어 제약 (중요)
- **C# 5 문법만 사용**: Windows 기본 컴파일러(`v4.0.30319\csc.exe`, `build.bat` / `.github/workflows/release.yml`)로 빌드되므로 C# 6 이상 문법(`$"..."` 문자열 보간, `?.`, `??=`, `nameof`, 식 본문 `=>`, `out var` 등)을 절대 사용하지 않습니다.
- **Linux(Mono) 빌드 주의**: Mono 자체 라이브러리가 아니라 `.NET Framework 4.8` 참조 어셈블리(`./build.sh`) 기준으로 컴파일해야 Windows에서 `MissingMethodException`이 나지 않습니다.

## 3. 인코딩·줄바꿈 규칙
- `src/*.cs`, `README.md`, `docs/*.md`, `installer/설치방법.txt`: **UTF-8**
- `installer/설치하기.bat`, `installer/제거하기.bat`: **Windows 한글 CP949 + CRLF** 유지 (UTF-8로 덮어쓰면 한글이 깨짐)
- `.gitattributes`의 `-text` 대상(`*.bat`, `installer/*.txt`, `*.nsi`)은 줄바꿈·인코딩이 변하지 않도록 주의합니다.

## 4. 빌드 및 검증
- **Windows**: `build.bat` (또는 `v4.0.30319\csc.exe`)로 `release\BaejeongFlip.scr` 빌드
- **Linux(Mono)**: `./build.sh` (패키지: `./build.sh zip`, 설치 파일: `./build.sh setup`)
- **동작 확인**: 빌드 후 `release\BaejeongFlip.scr /selftest`(종료 코드 0 확인), 화면 변경 시 `/render`로 결과 그림을 확인하고 필요하면 `docs/screenshots/`와 `README.md`를 함께 갱신합니다.

## 5. 버전 및 자동 릴리스
- `main`에 `src/**` 또는 `installer/**` 변경이 머지되면 `.github/workflows/release.yml`이 자동 릴리스를 실행합니다.
- 새 버전을 낼 때는 아래 **4곳을 반드시 같은 버전**으로 맞춥니다(불일치 시 빌드 실패):
  - `src/AssemblyInfo.cs`: `AssemblyVersion("X.Y.Z.0")`, `AssemblyFileVersion("X.Y.Z.0")`, `AssemblyInformationalVersion("X.Y.Z")`
  - `src/Settings.cs`: `Settings.Version = "X.Y.Z"`
- 문서·워크플로만 바뀌는 작업에서는 버전을 올리지 않습니다.

## 6. 보안 (인증키·산출물 커밋 금지)
- `neis-key.txt`, `kma-key.txt`, `*.key` 등 NEIS·기상청 인증키를 코드나 저장소에 절대 포함하지 않습니다.
- 빌드 결과물(`release/`, `.build/`, `*.scr`, `*.exe`, `*.zip`)과 개인 설정(`.claude/settings.local.json`)은 커밋하지 않습니다.

## 7. 멀티 AI 협업 워크플로
- **작업 전 최신화**: 다른 AI가 `main`에 PR을 머지했을 수 있으므로 항상 `origin/main` 최신 상태에서 새 기능 브랜치를 만듭니다.
- **브랜치 + PR 원칙**: `main`에 직접 푸시하지 않고 기능 브랜치에서 작업한 뒤 PR을 생성합니다.
- **빈 브랜치 푸시 금지**: `.github/workflows/cleanup-branches.yml`이 `main`보다 앞선 커밋이 0개인 브랜치를 자동 삭제하므로, 반드시 커밋을 만든 뒤 푸시합니다.
- **언어 통일**: 코드 주석, 커밋 메시지, PR 제목·요약, 문서는 모두 **한국어**로 간결하게 작성해 다음 AI가 맥락을 바로 이어받을 수 있게 합니다.
