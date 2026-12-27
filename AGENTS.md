# oonmo 작업 지침

이 저장소 전체에 다음 규칙을 적용합니다.

## 작업 전 논의

- 요청을 받자마자 작업에 착수하지 않습니다. 특히 사용자가 방법이나 의견을 물었을 때 이를 구현 요청으로 간주하지 않습니다.
- 요구사항과 작업 계획이 충분히 구체화될 때까지 사용자와 논의합니다. 목표, 범위, 제약 조건, 완료 기준을 확인하고 주요 선택지와 장단점을 설명합니다.
- 합의한 요구사항과 작업 계획을 요약하고 사용자가 진행에 동의한 뒤에만 파일 수정, 의존성 추가 등 실제 작업을 시작합니다.

## 이슈 처리

GitHub 이슈 자체의 `Status` 필드를 변경합니다. 라벨이나 GitHub Projects의 상태 필드는 사용하지 않습니다. 아래 명령에서 `NUMBER`를 해당 이슈 번호로 바꾸고, 실행 결과가 지정한 상태와 일치하는지 확인합니다.

1. 이슈를 받으면 상태를 `In progress`로 변경합니다.

   ```bash
   gh api -X PATCH repos/lee-seungjae/oonmo/issues/NUMBER -f status="In progress" --jq '.status.name'
   ```

2. 작업을 완료하면 변경 사항을 커밋하고 `main` 브랜치에 푸시한 뒤, 해당 이슈에 완료 댓글을 남기고 상태를 `In review`로 변경합니다.

   ```bash
   gh api -X PATCH repos/lee-seungjae/oonmo/issues/NUMBER -f status="In review" --jq '.status.name'
   ```

## 코드 작성

- 정말 불가피한 경우를 제외하고는 `partial`을 사용하지 않습니다.

## 작성 언어

- 코드 주석과 코드 리뷰 코멘트는 한국어로 작성합니다.
- Git 커밋 메시지는 제목과 본문 모두 한국어로 작성합니다.
- 코드 식별자, API 이름, 명령어는 원래 표기를 유지합니다.
