# DataLimiter

Windows에서 WiFi / USB 테더링의 월별 데이터 사용량을 모니터링하고 제한하는 시스템 트레이 앱입니다.

## 주요 기능

- **실시간 모니터링** — 어댑터별 현재 속도 및 누적 사용량 표시
- **월별 한도 설정** — 프로필별 월 데이터 한도 지정 (무제한 지원)
- **임계값 경고** — 80% / 90% / 100% 도달 시 트레이 알림
- **자동 차단** — 한도 초과 시 해당 프로필 자동 차단 (SSID 프로필은 해당 SSID만, 그 외는 어댑터 비활성화)
- **SSID별 프로필** — 같은 WiFi 어댑터라도 접속한 SSID마다 프로필·월 한도·사용량을 따로 관리
- **SSID별 업데이트 차단** — 지정한 SSID 접속 중에는 Windows Update / Office 자동 업데이트 차단
- **연결 우선순위** — P1 → P2 → P3 순으로 자동 전환 (ping 체크 기반)
- **월별/일별 통계** — 막대 그래프 + 상세 테이블
- **매달 자동 초기화** — 월이 바뀌면 사용량 리셋 및 차단 해제
- **시스템 트레이 상주** — 창 닫아도 백그라운드에서 계속 실행

## 화면 구성

| 탭 | 설명 |
|---|---|
| 대시보드 | 프로필 카드 목록, 실시간 속도·사용량·진행 바 |
| 월별 통계 | 프로필별 월별 막대 그래프 + 상세 테이블 |
| 일별 통계 | 월 선택기 + 일별 스택 바 + 월 합계 |

## 설치 및 실행

### 요구사항
- Windows 10/11
- .NET 10 Runtime
- **관리자 권한 필요** (어댑터 메트릭 조정 / 활성화·비활성화)

### 빌드

```bash
git clone https://github.com/joahani3/DataLimiter.git
cd DataLimiter
dotnet build
```

### 실행

```bash
dotnet run
# 또는 bin/Debug/net10.0-windows/DataLimiter.exe 직접 실행 (관리자 권한)
```

## 사용 방법

1. **프로필 추가** — 설정 → 어댑터 관리 → 원하는 어댑터의 `프로필만들기` 버튼  
   WiFi는 **현재 접속 중인 SSID** 기준으로 만들어지며, 이미 있으면 `[이름] 등록됨`으로 표시됩니다.  
   다른 SSID에 접속하면 같은 어댑터라도 새 프로필을 따로 만들 수 있습니다.
2. **한도 설정** — 프로필 카드 `⋮` → 프로필 편집 → 월 한도 입력
3. **우선순위 조정** — `⋮` → 순위 올리기 / 내리기
4. **켜기/끄기** — 카드 오른쪽 토글 버튼
5. **통계 확인** — 상단 `월별 통계` 탭

## SSID별 프로필

- WiFi 프로필은 (어댑터, SSID) 조합으로 구분합니다. 현재 접속 SSID와 일치하는 프로필에만 사용량이 집계됩니다.
- SSID는 `netsh wlan show interfaces`로 읽습니다. WiFi에 연결되어 있지 않으면 프로필을 만들 수 없습니다.
- **차단**: 한도 초과 시 `netsh wlan add filter`로 해당 SSID 접속을 막고 연결을 끊습니다. 같은 어댑터의 다른 SSID는 계속 사용할 수 있습니다.  
  차단 해제(대시보드) 또는 월 변경 시 필터가 삭제됩니다.  
  수동 해제: `netsh wlan delete filter permission=block ssid="이름" networktype=infrastructure`
- **업데이트 차단**: 설정 → 프로필의 `Windows Update 차단` / `Office 업데이트 차단` 체크.  
  해당 SSID 접속 중에만 아래 정책을 적용하고, 벗어나거나 앱을 종료하면 원복합니다. (자동 다운로드만 막으며 수동 업데이트 확인은 막지 않습니다)
  - Windows: `HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU` → `NoAutoUpdate=1`
  - Office: `HKLM\SOFTWARE\Policies\Microsoft\office\16.0\common\officeupdate` → `EnableAutomaticUpdates=0`
- 이전 버전에서 만든 SSID 없는 WiFi 프로필은 앱 시작 시 현재 접속 SSID로 자동 지정됩니다.

## 데이터 저장

`%AppData%\DataLimiter\data.json` 에 JSON 형식으로 저장됩니다.

- `MonthlyUsageBytes` — 월별 추적 바이트
- `DailyUsageBytes` — 일별 추적 바이트
- `PastUsageMBByMonth` — 앱 설치 이전 수동 입력 사용량
- `Ssid` — WiFi 프로필의 접속 SSID

## 기술 스택

- **언어**: C# / .NET 10
- **UI**: WPF (Windows Presentation Foundation)
- **데이터**: System.Text.Json
- **네트워크**: System.Net.NetworkInformation, System.Management (WMI)
- **트레이**: Hardcodet.NotifyIcon.Wpf
- **어댑터 제어**: netsh 명령 (메트릭·활성화·WiFi SSID 조회/차단)

## 주의사항

- 관리자 권한 없이 실행 시 어댑터 제어 기능이 동작하지 않습니다
- USB 테더링 연결 시 새 프로필 등록 팝업이 표시됩니다
- 앱 종료는 반드시 트레이 아이콘 우클릭 → **종료** 를 사용하세요  
  (창의 X 버튼은 트레이로 최소화됩니다)
