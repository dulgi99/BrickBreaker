using BrickBreaker;

// Unity 씬과 무관한 핵심 수치 규칙을 명령줄에서도 검증합니다.
// 실패하면 종료 코드 1을 반환하므로 로컬 빌드나 CI에서 바로 사용할 수 있습니다.
bool passed = CoreLogicRules.RunPureRuleTests(out string report);
Console.WriteLine(report);
return passed ? 0 : 1;
