# 지구방위군3 한글 패치 프로그램

Xbox 360 일본판 `지구방위군3`에 현재 확정된 한글 패치(AI 번역)를 적용하는 프로그램입니다.

## 샘플

![Sample 1](samples/sample1.jpg)

![Sample 2](samples/sample2.jpg)

![Sample 3](samples/sample3.jpg)

![Sample 4](samples/sample4.jpg)

## 사용법

1. 프로그램을 실행합니다.
2. 일본판 원본 게임을 창에 드래그하거나, 창을 클릭해서 선택합니다.
   * ISO 파일
   * XEX 폴더 (`default.xex`가 있는 폴더, 또는 `default.xex` 파일)
   * GOD 폴더 (GOD 폴더 또는 그 안의 헤더 파일)
3. 출력 형식을 고릅니다. 여러 개를 함께 고를 수 있습니다.
   * ISO 파일 → `<원본 이름>_repacked.iso`
   * GOD (Games on Demand) → `<원본 이름>_GOD` 폴더
   * XEX (폴더 추출형) → `<원본 이름>_XEX` 폴더
4. `한글 패치` 버튼을 누릅니다.
5. 결과물은 원본과 같은 폴더에 저장됩니다. 같은 이름이 있으면 `_2`, `_3`...이 붙습니다.

## 실행 요구 사항

- Windows 10 이상

## 다운로드
**[릴리즈 페이지](../../releases)** 에서 다운로드하세요.

본 패치를 다운로드하거나 사용하는 경우 아래의 면책조항 및 이용안내를 확인하고 이에 동의한 것으로 간주합니다.

## 면책조항

본 프로젝트는 비영리 목적의 팬 번역 프로젝트이며, 원작의 저작권은 해당 권리자에게 있습니다.

본 프로젝트는 게임 데이터, 실행 파일 또는 기타 저작권이 있는 원본 데이터를 포함하거나 배포하지 않습니다.

패치를 사용하려면 사용자가 합법적으로 취득한 원본 게임이 필요합니다.

프로젝트 운영자는 본 패치의 사용으로 인해 발생하는 어떠한 손해나 문제에 대해서도 책임을 지지 않습니다.

권리자의 요청이 있을 경우 본 프로젝트는 관련 자료의 공개를 중단하거나 삭제하는 등 필요한 조치를 취할 수 있습니다.

## 라이선스

이 프로젝트는 MIT License를 따릅니다. 자세한 내용은 LICENSE 파일을 참고해 주세요.

Copyright (c) 2026 Gideon

### Fonts

이 프로젝트는 경기천년체 폰트를 사용하고 있습니다.

© GYEONGGI PROVINCE. All Rights Reserved.

### 서드 파티 구성요소

이 프로그램은 아래 구성요소를 포함하고 있으며, 각 구성요소는 해당 저작권자의 라이선스를 따릅니다.

| 구성요소 | 용도 | 저작권 / 라이선스 |
|---|---|---|
| 경기천년체 | 게임 한글 폰트 · 프로그램 제목 글꼴 | © GYEONGGI PROVINCE. All Rights Reserved. |
| extract-xiso | ISO 해제·재생성 | Copyright (c) 2003 in, BSD License |
| iso2god-rs | GOD 변환 | Copyright (c) 2023 Ilia Pozdnyakov, MIT License |
| XexTool v6.3 | XEX 확인 | xorloser |

This product includes software developed by in <in@fishtank.com>.

각 구성요소의 라이선스 전문은 [docs/THIRD_PARTY_NOTICES.txt](docs/THIRD_PARTY_NOTICES.txt) 파일을 참고해 주세요.
