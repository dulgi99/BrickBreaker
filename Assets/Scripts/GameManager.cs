using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace BrickBreaker
{
    public enum GameState
    {
        Ready,
        Firing,
        Playing,
        RoundEnd,
        GameOver
    }

    public enum BallRarity
    {
        Common,
        Rare,
        Epic,
        Legendary
    }

    /// <summary>
    /// Unity 오브젝트나 씬 없이 실행 가능한 핵심 수치 규칙 모음입니다.
    /// 빌드 전 자동 검사와 런타임 개발자 메뉴가 같은 계산을 사용하도록 분리했습니다.
    /// 이 클래스는 별도 파일이 아니라 GameManager.cs 안에 있어 5스크립트 구조를 유지합니다.
    /// </summary>
    public static class CoreLogicRules
    {
        public static BallRarity EvaluateRarity(float roll)
        {
            if (roll < 50f)
            {
                return BallRarity.Common;
            }
            if (roll < 80f)
            {
                return BallRarity.Rare;
            }
            if (roll < 97f)
            {
                return BallRarity.Epic;
            }
            return BallRarity.Legendary;
        }

        public static int CalculateBrickHealth(
            int round, int startingHealth, int increasePerRound)
        {
            return Math.Max(1, startingHealth) +
                   Math.Max(0, round - 1) * Math.Max(0, increasePerRound);
        }

        public static int CalculateHighestRound(int savedHighestRound, int reachedRound)
        {
            return Math.Max(1, Math.Max(savedHighestRound, reachedRound));
        }

        public static void EnforceMinimumVerticalRatio(
            float inputX, float inputY, float minimumRatio,
            out float resultX, out float resultY)
        {
            double squaredMagnitude = inputX * inputX + inputY * inputY;
            if (squaredMagnitude < 0.01)
            {
                resultX = 0f;
                resultY = 1f;
                return;
            }

            double magnitude = Math.Sqrt(squaredMagnitude);
            float normalizedX = (float)(inputX / magnitude);
            float normalizedY = (float)(inputY / magnitude);
            float clampedRatio = Math.Max(0.01f, Math.Min(0.99f, minimumRatio));

            if (Math.Abs(normalizedY) >= clampedRatio)
            {
                resultX = normalizedX;
                resultY = normalizedY;
                return;
            }

            float ySign = normalizedY < 0f ? -1f : 1f;
            float xSign = normalizedX < 0f ? -1f : 1f;
            resultX = xSign * (float)Math.Sqrt(1f - clampedRatio * clampedRatio);
            resultY = ySign * clampedRatio;
        }

        public static bool RunPureRuleTests(out string report)
        {
            List<string> failures = new List<string>();

            if (EvaluateRarity(0f) != BallRarity.Common ||
                EvaluateRarity(49.999f) != BallRarity.Common ||
                EvaluateRarity(50f) != BallRarity.Rare ||
                EvaluateRarity(79.999f) != BallRarity.Rare ||
                EvaluateRarity(80f) != BallRarity.Epic ||
                EvaluateRarity(96.999f) != BallRarity.Epic ||
                EvaluateRarity(97f) != BallRarity.Legendary ||
                EvaluateRarity(99.999f) != BallRarity.Legendary)
            {
                failures.Add("뽑기 확률 경계");
            }

            if (CalculateBrickHealth(1, 1, 1) != 1 ||
                CalculateBrickHealth(5, 1, 1) != 5 ||
                CalculateBrickHealth(4, 3, 2) != 9)
            {
                failures.Add("벽돌 체력 증가식");
            }

            if (CalculateHighestRound(12, 8) != 12 ||
                CalculateHighestRound(12, 15) != 15)
            {
                failures.Add("최고 웨이브 계산");
            }

            EnforceMinimumVerticalRatio(
                1f, 0.001f, 0.18f, out float correctedX, out float correctedY);
            float correctedMagnitude =
                (float)Math.Sqrt(correctedX * correctedX + correctedY * correctedY);
            if (Math.Abs(correctedMagnitude - 1f) > 0.001f || correctedY < 0.179f)
            {
                failures.Add("최소 수직 속도");
            }

            report = failures.Count == 0
                ? "확률/체력/각도/최고 웨이브 규칙 정상"
                : "실패: " + string.Join(", ", failures);
            return failures.Count == 0;
        }
    }

    /// <summary>
    /// 한 개의 공이 가지는 데이터입니다. 현재는 등급과 관계없이 피해량이 1이며,
    /// 이후 특수 능력을 추가할 때 이 클래스만 확장할 수 있습니다.
    /// </summary>
    [Serializable]
    public sealed class BallData
    {
        [SerializeField] private BallRarity rarity;
        [SerializeField] private Color color = Color.white;
        [SerializeField, Min(1)] private int baseDamage = 1;

        public BallRarity Rarity => rarity;
        public Color Color => color;
        public int BaseDamage => baseDamage;
        public string RarityName => GetRarityName(rarity);

        public BallData(BallRarity rarity)
        {
            this.rarity = rarity;
            color = GetRarityColor(rarity);
            baseDamage = 1;
        }

        public static Color GetRarityColor(BallRarity rarity)
        {
            switch (rarity)
            {
                case BallRarity.Rare:
                    return new Color(0.25f, 0.78f, 1f);
                case BallRarity.Epic:
                    return new Color(0.65f, 0.28f, 1f);
                case BallRarity.Legendary:
                    return new Color(1f, 0.82f, 0.16f);
                default:
                    return Color.white;
            }
        }

        public static string GetRarityName(BallRarity rarity)
        {
            switch (rarity)
            {
                case BallRarity.Rare:
                    return "희귀";
                case BallRarity.Epic:
                    return "영웅";
                case BallRarity.Legendary:
                    return "전설";
                default:
                    return "일반";
            }
        }
    }

    /// <summary>
    /// 전체 게임 상태, 라운드, 공 인벤토리, 재화, 뽑기와 저장을 한곳에서 관리합니다.
    /// 공의 이동과 벽돌 동작은 각각 전용 매니저에 위임합니다.
    /// </summary>
    public sealed class GameManager : MonoBehaviour
    {
        private const string InventoryInitializedKey = "BrickBreaker.BallInventory.Initialized";
        private const string InventoryCountKeyPrefix = "BrickBreaker.BallInventory.";
        private const string CurrencyKey = "BrickBreaker.GachaCurrency";
        private const string RunSaveKey = "BrickBreaker.ActiveRun";
        private const string HighestRoundKey = "BrickBreaker.BestRound";
        private const int SingleDrawCost = 3;
        private const int FiveDrawCost = 15;
        private const float AutosaveInterval = 1f;

        [Header("References")]
        [SerializeField] private BallPhysicsEngine ballPhysics;
        [SerializeField] private BrickManager brickManager;
        [SerializeField] private UIManager uiManager;

        [Header("Game")]
        [SerializeField, Min(1)] private int startingCommonBalls = 8;
        [SerializeField, Min(1)] private int gameOverResetCommonBalls = 1;
        [SerializeField, Min(0f)] private float roundEndDelay = 0.2f;

        private readonly List<BallData> ownedBalls = new List<BallData>();
        private readonly List<BallData> pendingGachaResults = new List<BallData>();

        private int activeBalls;
        private int launchedBalls;
        private int currentVolleyBallCount;
        private bool volleyFinished;
        private bool firstBallRecorded;
        private float nextLaunchX;
        private bool runSaveDirty;
        private bool isInitialized;
        private float nextAutosaveTime;

        public GameState State { get; private set; } = GameState.RoundEnd;
        public int Round { get; private set; }
        public int BallCount => ownedBalls.Count;
        public int Currency { get; private set; }
        public int HighestRound { get; private set; }
        public bool IsPaused { get; private set; }
        public bool HasPendingGachaResults => pendingGachaResults.Count > 0;
        public BallPhysicsEngine BallPhysics => ballPhysics;

        private void Start()
        {
            // 영구 데이터(공/재화/최고 기록)를 먼저 읽어야 초기 UI가 정확한 값을 표시합니다.
            // 그 다음 하위 매니저를 한 번만 초기화하고, 마지막으로 진행 중인 런을 복원합니다.
            LoadInventory();
            Currency = Mathf.Max(0, PlayerPrefs.GetInt(CurrencyKey, 0));
            HighestRound = Mathf.Max(1, PlayerPrefs.GetInt(HighestRoundKey, 1));

            brickManager.Initialize(this);
            brickManager.GridChanged += OnGridChanged;
            ballPhysics.Initialize(this);
            uiManager.Initialize(this);
            isInitialized = true;

            if (TryLoadRun(out GameRunSaveData savedRun))
            {
                RestoreSavedRun(savedRun);
            }
            else
            {
                StartNewGame();
            }
        }

        private void OnDestroy()
        {
            if (brickManager != null)
            {
                brickManager.GridChanged -= OnGridChanged;
            }
        }

        public void RestartGame()
        {
            // 최고 웨이브와 공 등급별 PlayerPrefs는 유지하고 현재 런과 재화만 초기화합니다.
            // 게임 오버 경로에서는 이미 공 목록이 일반 공 1개로 정리된 상태입니다.
            ClearSavedRun();
            ResetCurrency();
            StartNewGame();
        }

        private void StartNewGame()
        {
            // GameManager와 BallPhysicsEngine은 서로 다른 MonoBehaviour이므로
            // 양쪽 코루틴을 각각 중단해야 이전 런의 지연 콜백이 새 런에 섞이지 않습니다.
            Time.timeScale = 1f;
            IsPaused = false;
            StopAllCoroutines();
            pendingGachaResults.Clear();
            runSaveDirty = false;
            Round = 1;
            ResetVolleyTracking();
            ballPhysics.ResetEngine(0f);
            brickManager.ResetGrid(Round);
            UpdateHighestRound(Round);
            SetState(GameState.Ready);
            uiManager.HideGachaResults();
            uiManager.SetGameOver(false, HighestRound);
            RefreshUI();
            SaveCurrentRun();
        }

        private void RestoreSavedRun(GameRunSaveData savedRun)
        {
            // 비행 중이던 공 자체는 저장하지 않습니다. 앱을 다시 열면 모든 공이 회수된
            // Ready 상태에서 저장된 발사 X와 벽돌 체력만 복구하는 것이 의도된 규칙입니다.
            Time.timeScale = 1f;
            IsPaused = false;
            StopAllCoroutines();
            pendingGachaResults.Clear();
            runSaveDirty = false;
            Round = Mathf.Max(1, savedRun.round);
            ResetVolleyTracking();
            nextLaunchX = savedRun.launchX;
            ballPhysics.ResetEngine(savedRun.launchX);
            brickManager.RestoreGrid(savedRun.bricks);
            UpdateHighestRound(Round);
            SetState(GameState.Ready);
            uiManager.HideGachaResults();
            uiManager.SetGameOver(false, HighestRound);
            RefreshUI();
            SaveCurrentRun();
        }

        private void ResetVolleyTracking()
        {
            activeBalls = 0;
            launchedBalls = 0;
            currentVolleyBallCount = 0;
            volleyFinished = false;
            firstBallRecorded = false;
        }

        public bool TryStartVolley(Vector2 direction)
        {
            // 발사 직전에 공 목록을 복사합니다. 발사 도중 개발자 메뉴나 뽑기로 공이
            // 추가되더라도 현재 묶음의 발사 수는 바뀌지 않고 다음 묶음부터 반영됩니다.
            if (State != GameState.Ready || IsPaused || direction.y <= 0f || ownedBalls.Count == 0)
            {
                return false;
            }

            activeBalls = 0;
            launchedBalls = 0;
            volleyFinished = false;
            firstBallRecorded = false;

            List<BallData> volleyBalls = CreateLaunchSnapshot();
            currentVolleyBallCount = volleyBalls.Count;
            SetState(GameState.Firing);
            RefreshUI();
            ballPhysics.FireVolley(direction, volleyBalls);
            return true;
        }

        public void NotifyBallLaunched()
        {
            launchedBalls++;
            activeBalls++;
        }

        public void NotifyVolleyFinished()
        {
            volleyFinished = true;
            if (State == GameState.Firing)
            {
                SetState(GameState.Playing);
            }
            TryFinishRound();
        }

        public void NotifyBallReturned(float x)
        {
            if (State != GameState.Firing && State != GameState.Playing)
            {
                return;
            }

            if (!firstBallRecorded)
            {
                firstBallRecorded = true;
                nextLaunchX = x;
            }

            activeBalls = Mathf.Max(0, activeBalls - 1);
            TryFinishRound();
        }

        private void TryFinishRound()
        {
            if (volleyFinished && launchedBalls == currentVolleyBallCount && activeBalls == 0 &&
                (State == GameState.Firing || State == GameState.Playing))
            {
                StartCoroutine(EndRoundRoutine());
            }
        }

        private IEnumerator EndRoundRoutine()
        {
            // 상태를 먼저 RoundEnd로 잠가 지연 시간 동안 추가 입력이나 중복 종료를 막습니다.
            SetState(GameState.RoundEnd);
            if (roundEndDelay > 0f)
            {
                yield return new WaitForSeconds(roundEndDelay);
            }

            ballPhysics.SetNextLaunchX(firstBallRecorded ? nextLaunchX : 0f);
            if (brickManager.MoveAllBricksDown())
            {
                GameOver();
                yield break;
            }

            Round++;
            brickManager.SpawnTopRow(Round);
            UpdateHighestRound(Round);
            SetState(GameState.Ready);
            RefreshUI();
            SaveCurrentRun();
        }

        public void TogglePause()
        {
            if (State == GameState.GameOver)
            {
                return;
            }

            IsPaused = !IsPaused;
            Time.timeScale = IsPaused ? 0f : 1f;
            RefreshUI();
        }

        private void GameOver()
        {
            Time.timeScale = 1f;
            IsPaused = false;
            SetState(GameState.GameOver);
            ballPhysics.StopAndReturnAll(false);
            pendingGachaResults.Clear();
            uiManager.HideGachaResults();
            ResetInventoryAfterGameOver();
            ResetCurrency();
            ClearSavedRun();
            runSaveDirty = false;
            UpdateHighestRound(Round);
            uiManager.SetGameOver(true, HighestRound);
            RefreshUI();
        }

        public void AddCurrency(int amount)
        {
            if (amount <= 0)
            {
                return;
            }

            Currency += amount;
            SaveCurrency();
            RefreshUI();
        }

        public bool TryDraw(int count)
        {
            // 결과 확인 전에는 pending 목록에만 보관합니다. 확인 버튼을 눌러야
            // ownedBalls에 복사되므로 결과창을 연 상태에서 중복 지급되지 않습니다.
            int cost = count == 1 ? SingleDrawCost : count == 5 ? FiveDrawCost : -1;
            if (cost < 0 || Currency < cost || HasPendingGachaResults ||
                State != GameState.Ready || IsPaused)
            {
                return false;
            }

            Currency -= cost;
            SaveCurrency();
            pendingGachaResults.Clear();
            for (int i = 0; i < count; i++)
            {
                pendingGachaResults.Add(new BallData(RollRarity()));
            }

            uiManager.ShowGachaResults(pendingGachaResults);
            RefreshUI();
            return true;
        }

        public void ConfirmGachaResults()
        {
            if (!HasPendingGachaResults)
            {
                return;
            }

            for (int i = 0; i < pendingGachaResults.Count; i++)
            {
                ownedBalls.Add(new BallData(pendingGachaResults[i].Rarity));
            }
            pendingGachaResults.Clear();
            SaveInventory();
            RefreshUI();
        }

        /// <summary>
        /// 개발자 메뉴에서 일반 공을 즉시 추가할 때 사용합니다.
        /// 현재 발사 중인 묶음은 이미 복사되어 있으므로 다음 발사부터 반영됩니다.
        /// </summary>
        public bool DeveloperAddCommonBalls(int amount)
        {
            if (amount <= 0 || State != GameState.Ready)
            {
                return false;
            }

            for (int i = 0; i < amount; i++)
            {
                ownedBalls.Add(new BallData(BallRarity.Common));
            }
            SaveInventory();
            RefreshUI();
            return true;
        }

        /// <summary>
        /// 공을 발사하지 않고 정상적인 라운드 종료 절차를 한 번 수행합니다.
        /// 벽돌 하강, 위험선 판정, 새 행 생성과 최고 웨이브 저장을 함께 검증할 수 있습니다.
        /// </summary>
        public bool DeveloperAdvanceRound()
        {
            if (State != GameState.Ready || IsPaused || HasPendingGachaResults)
            {
                return false;
            }

            SetState(GameState.RoundEnd);
            if (brickManager.MoveAllBricksDown())
            {
                GameOver();
                return false;
            }

            Round++;
            brickManager.SpawnTopRow(Round);
            UpdateHighestRound(Round);
            SetState(GameState.Ready);
            RefreshUI();
            SaveCurrentRun();
            return true;
        }

        public bool DeveloperClearBricks()
        {
            if (State != GameState.Ready)
            {
                return false;
            }

            brickManager.ClearAllBricks();
            SaveCurrentRun();
            return true;
        }

        public void DeveloperSaveRun()
        {
            SaveCurrentRun();
        }

        public bool DeveloperLoadRun()
        {
            if (State != GameState.Ready || !TryLoadRun(out GameRunSaveData savedRun))
            {
                return false;
            }

            RestoreSavedRun(savedRun);
            return true;
        }

        public void DeveloperForceGameOver()
        {
            if (State != GameState.GameOver)
            {
                GameOver();
            }
        }

        /// <summary>
        /// 확률 경계값, 체력 증가식, 조준 각도 보정, 최고 웨이브 계산과
        /// 현재 풀 상태를 검사합니다. 결과는 개발자 패널에 그대로 표시됩니다.
        /// </summary>
        public string DeveloperRunCoreTests()
        {
            bool rulesPassed = RunCoreRuleTests(out string ruleReport);
            bool ballPoolPassed = ballPhysics.IsRuntimeStateConsistent;
            bool brickPoolPassed = brickManager.IsRuntimeStateConsistent;
            bool readyHasNoFlyingBall = State != GameState.Ready || ballPhysics.ActiveBallCount == 0;

            bool passed = rulesPassed && ballPoolPassed && brickPoolPassed && readyHasNoFlyingBall;
            return passed
                ? $"PASS\n{ruleReport}\n공/벽돌 풀 정상"
                : $"FAIL\n{ruleReport}\n공 풀:{ballPoolPassed}, 벽돌 풀:{brickPoolPassed}, Ready 공:{readyHasNoFlyingBall}";
        }

        private static BallRarity RollRarity()
        {
            float roll = Random.Range(0, 1000000) / 10000f;
            return EvaluateRarity(roll);
        }

        /// <summary>
        /// 0 이상 100 미만의 난수를 명세의 확률 구간에 맞춰 등급으로 변환합니다.
        /// 난수 생성과 판정을 분리해 경계값을 자동 테스트할 수 있게 했습니다.
        /// </summary>
        public static BallRarity EvaluateRarity(float roll)
        {
            return CoreLogicRules.EvaluateRarity(roll);
        }

        public static int CalculateHighestRound(int savedHighestRound, int reachedRound)
        {
            return CoreLogicRules.CalculateHighestRound(savedHighestRound, reachedRound);
        }

        /// <summary>
        /// Unity Test Runner와 런타임 개발자 메뉴가 함께 사용하는 순수 규칙 테스트입니다.
        /// 실패 시 어느 규칙이 어긋났는지 report에 기록합니다.
        /// </summary>
        public static bool RunCoreRuleTests(out string report)
        {
            List<string> failures = new List<string>();

            if (EvaluateRarity(0f) != BallRarity.Common ||
                EvaluateRarity(49.999f) != BallRarity.Common ||
                EvaluateRarity(50f) != BallRarity.Rare ||
                EvaluateRarity(79.999f) != BallRarity.Rare ||
                EvaluateRarity(80f) != BallRarity.Epic ||
                EvaluateRarity(96.999f) != BallRarity.Epic ||
                EvaluateRarity(97f) != BallRarity.Legendary ||
                EvaluateRarity(99.999f) != BallRarity.Legendary)
            {
                failures.Add("뽑기 확률 경계");
            }

            if (BrickManager.CalculateHealth(1, 1, 1) != 1 ||
                BrickManager.CalculateHealth(5, 1, 1) != 5)
            {
                failures.Add("벽돌 체력 증가식");
            }

            Vector2 corrected = BallPhysicsEngine.EnforceMinimumVerticalRatio(
                new Vector2(1f, 0.001f), 0.18f);
            if (Mathf.Abs(corrected.magnitude - 1f) > 0.001f ||
                corrected.y < 0.179f)
            {
                failures.Add("최소 수직 속도");
            }

            if (CalculateHighestRound(12, 8) != 12 ||
                CalculateHighestRound(12, 15) != 15)
            {
                failures.Add("최고 웨이브 저장 계산");
            }

            report = failures.Count == 0
                ? "확률/체력/각도/최고 웨이브 규칙 정상"
                : "실패: " + string.Join(", ", failures);
            return failures.Count == 0;
        }

        private List<BallData> CreateLaunchSnapshot()
        {
            List<BallData> snapshot = new List<BallData>(ownedBalls.Count);
            for (int i = 0; i < ownedBalls.Count; i++)
            {
                snapshot.Add(new BallData(ownedBalls[i].Rarity));
            }
            return snapshot;
        }

        private void LoadInventory()
        {
            if (PlayerPrefs.GetInt(InventoryInitializedKey, 0) == 0)
            {
                PlayerPrefs.SetInt(InventoryInitializedKey, 1);
                PlayerPrefs.SetInt(GetInventoryKey(BallRarity.Common), startingCommonBalls);
                PlayerPrefs.SetInt(GetInventoryKey(BallRarity.Rare), 0);
                PlayerPrefs.SetInt(GetInventoryKey(BallRarity.Epic), 0);
                PlayerPrefs.SetInt(GetInventoryKey(BallRarity.Legendary), 0);
                PlayerPrefs.Save();
            }

            ownedBalls.Clear();
            foreach (BallRarity rarity in Enum.GetValues(typeof(BallRarity)))
            {
                int count = Mathf.Max(0, PlayerPrefs.GetInt(GetInventoryKey(rarity), 0));
                for (int i = 0; i < count; i++)
                {
                    ownedBalls.Add(new BallData(rarity));
                }
            }

            if (ownedBalls.Count == 0)
            {
                ownedBalls.Add(new BallData(BallRarity.Common));
                SaveInventory();
            }
        }

        private void ResetInventoryAfterGameOver()
        {
            ownedBalls.Clear();
            for (int i = 0; i < gameOverResetCommonBalls; i++)
            {
                ownedBalls.Add(new BallData(BallRarity.Common));
            }
            SaveInventory();
        }

        private void SaveInventory()
        {
            int[] counts = new int[Enum.GetValues(typeof(BallRarity)).Length];
            for (int i = 0; i < ownedBalls.Count; i++)
            {
                counts[(int)ownedBalls[i].Rarity]++;
            }

            for (int i = 0; i < counts.Length; i++)
            {
                PlayerPrefs.SetInt(GetInventoryKey((BallRarity)i), counts[i]);
            }
            PlayerPrefs.Save();
        }

        private static string GetInventoryKey(BallRarity rarity)
        {
            return InventoryCountKeyPrefix + rarity;
        }

        private void ResetCurrency()
        {
            Currency = 0;
            SaveCurrency();
        }

        private void SaveCurrency()
        {
            PlayerPrefs.SetInt(CurrencyKey, Currency);
            PlayerPrefs.Save();
        }

        /// <summary>
        /// 최고 웨이브는 게임 오버 순간만이 아니라 새 웨이브에 도달한 즉시 저장합니다.
        /// 앱이 강제 종료되더라도 마지막으로 도달한 최고 기록이 사라지지 않습니다.
        /// </summary>
        private void UpdateHighestRound(int reachedRound)
        {
            int updated = CalculateHighestRound(HighestRound, reachedRound);
            if (updated == HighestRound)
            {
                return;
            }

            HighestRound = updated;
            PlayerPrefs.SetInt(HighestRoundKey, HighestRound);
            PlayerPrefs.Save();
        }

        private void SetState(GameState newState)
        {
            State = newState;
        }

        private void RefreshUI()
        {
            if (uiManager != null)
            {
                uiManager.Refresh(Round, BallCount, Currency, IsPaused, HasPendingGachaResults);
            }
        }

        private void OnGridChanged()
        {
            runSaveDirty = true;
        }

        private void Update()
        {
            if (runSaveDirty && Time.unscaledTime >= nextAutosaveTime)
            {
                SaveCurrentRun();
            }
        }

        private void SaveCurrentRun()
        {
            // 벽돌 연타 중에는 매 충돌마다 PlayerPrefs를 쓰지 않고 dirty 플래그와
            // 1초 간격 자동 저장으로 디스크 쓰기를 합칩니다. 명시 저장은 즉시 실행됩니다.
            if (!isInitialized || State == GameState.GameOver)
            {
                return;
            }

            float savedLaunchX = firstBallRecorded ? nextLaunchX : ballPhysics.LaunchPosition.x;
            GameRunSaveData data = new GameRunSaveData
            {
                round = Mathf.Max(1, Round),
                launchX = savedLaunchX,
                bricks = brickManager.CaptureState()
            };
            PlayerPrefs.SetString(RunSaveKey, JsonUtility.ToJson(data));
            PlayerPrefs.Save();
            runSaveDirty = false;
            nextAutosaveTime = Time.unscaledTime + AutosaveInterval;
        }

        private static bool TryLoadRun(out GameRunSaveData data)
        {
            // JSON이 손상됐거나 이전 버전 데이터가 필수 필드를 잃었다면
            // 예외를 외부로 전파하지 않고 해당 런만 삭제해 새 게임으로 복구합니다.
            data = null;
            string json = PlayerPrefs.GetString(RunSaveKey, string.Empty);
            if (string.IsNullOrEmpty(json))
            {
                return false;
            }

            try
            {
                data = JsonUtility.FromJson<GameRunSaveData>(json);
                return data != null && data.round >= 1 && data.bricks != null;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"저장된 게임을 불러오지 못해 초기화합니다: {exception.Message}");
                ClearSavedRun();
                data = null;
                return false;
            }
        }

        private static void ClearSavedRun()
        {
            PlayerPrefs.DeleteKey(RunSaveKey);
            PlayerPrefs.Save();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                SaveCurrentRun();
            }
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused)
            {
                SaveCurrentRun();
            }
        }

        private void OnApplicationQuit()
        {
            SaveCurrentRun();
        }

        public void Configure(BallPhysicsEngine physicsEngine, BrickManager bricks, UIManager ui)
        {
            ballPhysics = physicsEngine;
            brickManager = bricks;
            uiManager = ui;
        }

        [Serializable]
        public sealed class BrickSaveData
        {
            public int row;
            public int column;
            public int health;

            public BrickSaveData(int row, int column, int health)
            {
                this.row = row;
                this.column = column;
                this.health = health;
            }
        }

        [Serializable]
        private sealed class GameRunSaveData
        {
            public int version = 2;
            public int round = 1;
            public float launchX;
            public List<BrickSaveData> bricks = new List<BrickSaveData>();
        }
    }
}
