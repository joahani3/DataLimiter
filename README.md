# DataLimiter

Windows에서 WiFi / USB 테더링의 월별 데이터 사용량을 모니터링하고 제한하는 시스템 트레이 앱입니다.

## 주요 기능

- **실시간 모니터링** — 어댑터별 현재 속도 및 누적 사용량 표시
- **월별 한도 설정** — 프로필별 월 데이터 한도 지정 (무제한 지원)
- **임계값 경고** — 80% / 90% / 100% 도달 시 트레이 알림
- **자동 차단** — 한도 초과 시 해당 어댑터 자동 비활성화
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
2. **한도 설정** — 프로필 카드 `⋮` → 프로필 편집 → 월 한도 입력
3. **우선순위 조정** — `⋮` → 순위 올리기 / 내리기
4. **켜기/끄기** — 카드 오른쪽 토글 버튼
5. **통계 확인** — 상단 `월별 통계` 탭

## 데이터 저장

`%AppData%\DataLimiter\data.json` 에 JSON 형식으로 저장됩니다.

- `MonthlyUsageBytes` — 월별 추적 바이트
- `DailyUsageBytes` — 일별 추적 바이트
- `PastUsageMBByMonth` — 앱 설치 이전 수동 입력 사용량

## 기술 스택

- **언어**: C# / .NET 10
- **UI**: WPF (Windows Presentation Foundation)
- **데이터**: System.Text.Json
- **네트워크**: System.Net.NetworkInformation, System.Management (WMI)
- **트레이**: Hardcodet.NotifyIcon.Wpf
- **어댑터 제어**: netsh 명령 (메트릭·활성화)

## 주의사항

- 관리자 권한 없이 실행 시 어댑터 제어 기능이 동작하지 않습니다
- USB 테더링 연결 시 새 프로필 등록 팝업이 표시됩니다
- 앱 종료는 반드시 트레이 아이콘 우클릭 → **종료** 를 사용하세요  
  (창의 X 버튼은 트레이로 최소화됩니다)
