using BrickBreaker;
using NUnit.Framework;
using UnityEngine;

namespace BrickBreakerEditor.Tests
{
    /// <summary>
    /// 에디터의 Test Runner에서 실행하는 순수 핵심 규칙 테스트입니다.
    /// 씬이나 프리팹을 생성하지 않으므로 빠르고 재현 가능하게 실행됩니다.
    /// </summary>
    public sealed class BrickBreakerCoreTests
    {
        [TestCase(0f, BallRarity.Common)]
        [TestCase(49.999f, BallRarity.Common)]
        [TestCase(50f, BallRarity.Rare)]
        [TestCase(79.999f, BallRarity.Rare)]
        [TestCase(80f, BallRarity.Epic)]
        [TestCase(96.999f, BallRarity.Epic)]
        [TestCase(97f, BallRarity.Legendary)]
        [TestCase(99.999f, BallRarity.Legendary)]
        public void GachaRarity_UsesDocumentedProbabilityBoundaries(
            float roll, BallRarity expected)
        {
            Assert.That(GameManager.EvaluateRarity(roll), Is.EqualTo(expected));
        }

        [Test]
        public void BrickHealth_IncreasesByConfiguredAmountEachRound()
        {
            Assert.That(BrickManager.CalculateHealth(1, 1, 1), Is.EqualTo(1));
            Assert.That(BrickManager.CalculateHealth(5, 1, 1), Is.EqualTo(5));
            Assert.That(BrickManager.CalculateHealth(4, 3, 2), Is.EqualTo(9));
        }

        [Test]
        public void BallDirection_PreventsAlmostHorizontalMovement()
        {
            Vector2 corrected = BallPhysicsEngine.EnforceMinimumVerticalRatio(
                new Vector2(1f, 0.001f), 0.18f);

            Assert.That(corrected.magnitude, Is.EqualTo(1f).Within(0.001f));
            Assert.That(corrected.y, Is.GreaterThanOrEqualTo(0.18f - 0.001f));
        }

        [Test]
        public void HighestRound_NeverMovesBackwards()
        {
            Assert.That(GameManager.CalculateHighestRound(12, 8), Is.EqualTo(12));
            Assert.That(GameManager.CalculateHighestRound(12, 15), Is.EqualTo(15));
        }

        [Test]
        public void RuntimeSelfTestRules_AllPass()
        {
            bool passed = GameManager.RunCoreRuleTests(out string report);
            Assert.That(passed, Is.True, report);
        }

        [Test]
        public void PureRules_CanRunWithoutSceneObjects()
        {
            bool passed = CoreLogicRules.RunPureRuleTests(out string report);
            Assert.That(passed, Is.True, report);
        }
    }
}
