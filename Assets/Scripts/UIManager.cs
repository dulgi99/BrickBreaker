using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BrickBreaker
{
    /// <summary>
    /// HUD, 버튼, 게임 오버 화면, 뽑기 결과창을 모두 관리합니다.
    /// 실제 게임 데이터 변경은 GameManager에 요청하고 UI는 표시만 담당합니다.
    /// </summary>
    public sealed class UIManager : MonoBehaviour
    {
        private const int SingleDrawCost = 3;
        private const int FiveDrawCost = 15;

        [Header("HUD")]
        [SerializeField] private RectTransform safeAreaRoot;
        [SerializeField] private Text roundText;
        [SerializeField] private TextMesh launchBallCountText;
        [SerializeField] private Text currencyText;
        [SerializeField] private Text gameOverText;
        [SerializeField] private Text bestRoundText;
        [SerializeField] private Text pauseButtonText;

        [Header("Buttons")]
        [SerializeField] private Button restartButton;
        [SerializeField] private Button pauseButton;
        [SerializeField] private Button singleDrawButton;
        [SerializeField] private Button fiveDrawButton;

        [Header("Gacha Result")]
        [SerializeField] private GameObject resultPanel;
        [SerializeField] private Image[] resultBallImages;
        [SerializeField] private Text[] resultRarityTexts;
        [SerializeField] private Button confirmButton;

        [Header("Developer Menu")]
        [SerializeField] private Button developerMenuButton;
        [SerializeField] private GameObject developerPanel;
        [SerializeField] private Text developerStatusText;
        [SerializeField] private Button developerAddCurrencyButton;
        [SerializeField] private Button developerAddBallButton;
        [SerializeField] private Button developerNextRoundButton;
        [SerializeField] private Button developerClearBricksButton;
        [SerializeField] private Button developerSaveButton;
        [SerializeField] private Button developerLoadButton;
        [SerializeField] private Button developerGameOverButton;
        [SerializeField] private Button developerRestartButton;
        [SerializeField] private Button developerSelfTestButton;
        [SerializeField] private Button developerCloseButton;

        private GameManager gameManager;

        public RectTransform SafeAreaRoot => safeAreaRoot;

        public void Initialize(GameManager manager)
        {
            gameManager = manager;

            restartButton.onClick.RemoveAllListeners();
            restartButton.onClick.AddListener(gameManager.RestartGame);
            pauseButton.onClick.RemoveAllListeners();
            pauseButton.onClick.AddListener(gameManager.TogglePause);
            singleDrawButton.onClick.RemoveAllListeners();
            singleDrawButton.onClick.AddListener(() => gameManager.TryDraw(1));
            fiveDrawButton.onClick.RemoveAllListeners();
            fiveDrawButton.onClick.AddListener(() => gameManager.TryDraw(5));
            confirmButton.onClick.RemoveAllListeners();
            confirmButton.onClick.AddListener(ConfirmGachaResults);

            resultPanel.SetActive(false);
            ConfigureDeveloperMenu();
        }

        private void Update()
        {
            // PC 에디터와 Development Build에서는 F1로 개발자 메뉴를 빠르게 엽니다.
            if (developerMenuButton != null &&
                Keyboard.current != null &&
                Keyboard.current.f1Key.wasPressedThisFrame)
            {
                ToggleDeveloperMenu();
            }
        }

        private void LateUpdate()
        {
            if (launchBallCountText != null &&
                gameManager != null &&
                gameManager.BallPhysics != null)
            {
                launchBallCountText.transform.position =
                    (Vector3)gameManager.BallPhysics.LaunchPosition + Vector3.down * 0.43f;
            }
        }

        public void Refresh(int round, int ballCount, int currency,
            bool paused, bool hasPendingGachaResult)
        {
            // 게임 데이터는 UI가 직접 소유하지 않습니다. 전달받은 스냅샷만 표시하므로
            // 패널을 다시 열거나 씬을 재시작해도 별도의 UI 상태가 진행값을 덮지 않습니다.
            roundText.text = $"ROUND  {round}";
            launchBallCountText.text = $"x{ballCount}";
            currencyText.text = $"재화  {currency}";
            pauseButtonText.text = paused ? "RESUME" : "PAUSE";

            bool canUseGacha = !hasPendingGachaResult &&
                               !paused &&
                               gameManager != null &&
                               gameManager.State == GameState.Ready;
            singleDrawButton.interactable = canUseGacha && currency >= SingleDrawCost;
            fiveDrawButton.interactable = canUseGacha && currency >= FiveDrawCost;
        }

        public void SetGameOver(bool visible, int highestRound)
        {
            gameOverText.gameObject.SetActive(visible);
            bestRoundText.gameObject.SetActive(visible);
            restartButton.gameObject.SetActive(visible);

            if (!visible)
            {
                return;
            }

            gameOverText.text = "GAME OVER";
            bestRoundText.text = $"BEST ROUND  {highestRound}";
        }

        public void ShowGachaResults(IReadOnlyList<BallData> results)
        {
            // 1회 결과는 중앙 한 칸만 사용하고, 5회 결과는 3+2 배열로 재배치합니다.
            // 슬롯 오브젝트는 재사용해 결과창을 열 때마다 생성/파괴하지 않습니다.
            if (results == null || results.Count == 0)
            {
                return;
            }

            for (int i = 0; i < resultBallImages.Length; i++)
            {
                bool visible = i < results.Count;
                GameObject slot = resultBallImages[i].transform.parent.gameObject;
                slot.SetActive(visible);
                if (!visible)
                {
                    continue;
                }

                BallData data = results[i];
                resultBallImages[i].color = data.Color;
                resultRarityTexts[i].text = data.RarityName;
            }

            if (results.Count == 1)
            {
                ((RectTransform)resultBallImages[0].transform.parent).anchoredPosition = Vector2.zero;
            }
            else
            {
                Vector2[] positions =
                {
                    new Vector2(-250f, 130f),
                    new Vector2(0f, 130f),
                    new Vector2(250f, 130f),
                    new Vector2(-125f, -150f),
                    new Vector2(125f, -150f)
                };

                for (int i = 0; i < results.Count; i++)
                {
                    ((RectTransform)resultBallImages[i].transform.parent).anchoredPosition = positions[i];
                }
            }

            resultPanel.SetActive(true);
        }

        public void HideGachaResults()
        {
            if (resultPanel != null)
            {
                resultPanel.SetActive(false);
            }
        }

        private void ConfirmGachaResults()
        {
            if (!resultPanel.activeSelf)
            {
                return;
            }

            gameManager.ConfirmGachaResults();
            resultPanel.SetActive(false);
            Refresh(gameManager.Round, gameManager.BallCount, gameManager.Currency,
                gameManager.IsPaused, gameManager.HasPendingGachaResults);
        }

        /// <summary>
        /// 개발자 메뉴는 에디터 또는 Development Build에서만 노출합니다.
        /// 각 버튼은 리스너를 먼저 비운 뒤 한 번만 연결해 재시작 시 중복 호출을 막습니다.
        /// </summary>
        private void ConfigureDeveloperMenu()
        {
            bool developerToolsAvailable = Application.isEditor || Debug.isDebugBuild;
            developerMenuButton.gameObject.SetActive(developerToolsAvailable);
            developerPanel.SetActive(false);
            if (!developerToolsAvailable)
            {
                return;
            }

            BindButton(developerMenuButton, ToggleDeveloperMenu);
            BindButton(developerCloseButton, ToggleDeveloperMenu);
            BindButton(developerAddCurrencyButton, () =>
            {
                gameManager.AddCurrency(10);
                SetDeveloperStatus("재화 10 추가 완료");
            });
            BindButton(developerAddBallButton, () =>
            {
                SetDeveloperStatus(gameManager.DeveloperAddCommonBalls(1)
                    ? "일반 공 1개 추가 완료"
                    : "Ready 상태에서만 공을 추가할 수 있습니다.");
            });
            BindButton(developerNextRoundButton, () =>
            {
                SetDeveloperStatus(gameManager.DeveloperAdvanceRound()
                    ? $"웨이브 {gameManager.Round} 도달"
                    : "웨이브 진행 불가 또는 위험선 게임 오버");
            });
            BindButton(developerClearBricksButton, () =>
            {
                SetDeveloperStatus(gameManager.DeveloperClearBricks()
                    ? "활성 벽돌 제거 완료"
                    : "Ready 상태에서만 제거할 수 있습니다.");
            });
            BindButton(developerSaveButton, () =>
            {
                gameManager.DeveloperSaveRun();
                SetDeveloperStatus("현재 런 저장 완료");
            });
            BindButton(developerLoadButton, () =>
            {
                SetDeveloperStatus(gameManager.DeveloperLoadRun()
                    ? "저장된 런 불러오기 완료"
                    : "불러올 저장 데이터가 없거나 현재 상태에서 실행할 수 없습니다.");
            });
            BindButton(developerGameOverButton, () =>
            {
                gameManager.DeveloperForceGameOver();
                SetDeveloperStatus("강제 게임 오버 실행");
            });
            BindButton(developerRestartButton, () =>
            {
                gameManager.RestartGame();
                SetDeveloperStatus("런 재시작 완료\n" + gameManager.DeveloperRunCoreTests());
            });
            BindButton(developerSelfTestButton, () =>
            {
                SetDeveloperStatus(gameManager.DeveloperRunCoreTests());
            });
        }

        private static void BindButton(Button button, UnityEngine.Events.UnityAction action)
        {
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(action);
        }

        private void ToggleDeveloperMenu()
        {
            developerPanel.SetActive(!developerPanel.activeSelf);
            if (developerPanel.activeSelf)
            {
                SetDeveloperStatus(
                    $"상태: {gameManager.State}\n웨이브: {gameManager.Round} / 최고: {gameManager.HighestRound}");
            }
        }

        private void SetDeveloperStatus(string message)
        {
            developerStatusText.text = message;
        }

        public void Configure(RectTransform safeRoot, Text round, TextMesh launchBalls,
            Text currency, Text gameOver, Text best, Text pauseLabel,
            Button restart, Button pause, Button singleDraw, Button fiveDraw,
            GameObject gachaPanel, Image[] ballImages, Text[] rarityLabels, Button confirm,
            Button devMenu, GameObject devPanel, Text devStatus,
            Button devAddCurrency, Button devAddBall, Button devNextRound,
            Button devClearBricks, Button devSave, Button devLoad, Button devGameOver,
            Button devRestart, Button devSelfTest, Button devClose)
        {
            safeAreaRoot = safeRoot;
            roundText = round;
            launchBallCountText = launchBalls;
            currencyText = currency;
            gameOverText = gameOver;
            bestRoundText = best;
            pauseButtonText = pauseLabel;
            restartButton = restart;
            pauseButton = pause;
            singleDrawButton = singleDraw;
            fiveDrawButton = fiveDraw;
            resultPanel = gachaPanel;
            resultBallImages = ballImages;
            resultRarityTexts = rarityLabels;
            confirmButton = confirm;
            developerMenuButton = devMenu;
            developerPanel = devPanel;
            developerStatusText = devStatus;
            developerAddCurrencyButton = devAddCurrency;
            developerAddBallButton = devAddBall;
            developerNextRoundButton = devNextRound;
            developerClearBricksButton = devClearBricks;
            developerSaveButton = devSave;
            developerLoadButton = devLoad;
            developerGameOverButton = devGameOver;
            developerRestartButton = devRestart;
            developerSelfTestButton = devSelfTest;
            developerCloseButton = devClose;
        }
    }
}
