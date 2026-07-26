using BrickBreaker;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace BrickBreakerEditor
{
    [InitializeOnLoad]
    public static class BrickBreakerSceneBuilder
    {
        private sealed class GachaUIBundle
        {
            public Text currencyText;
            public Button singleDrawButton;
            public Button fiveDrawButton;
            public GameObject resultPanel;
            public Image[] ballImages;
            public Text[] rarityTexts;
            public Button confirmButton;
        }

        private sealed class DeveloperUIBundle
        {
            public Button menuButton;
            public GameObject panel;
            public Text statusText;
            public Button addCurrencyButton;
            public Button addBallButton;
            public Button nextRoundButton;
            public Button clearBricksButton;
            public Button saveButton;
            public Button loadButton;
            public Button gameOverButton;
            public Button restartButton;
            public Button selfTestButton;
            public Button closeButton;
        }

        private const string RootName = "Brick Breaker Prototype";
        private const string IntegrationMarkerName = "Prototype Integration v4";
        private const string AssetFolder = "Assets/BrickBreaker";
        private const string BounceMaterialPath = AssetFolder + "/Ball Bounce.physicsMaterial2D";
        private const string AimMaterialPath = AssetFolder + "/Aim Line.mat";

        static BrickBreakerSceneBuilder()
        {
            EditorApplication.delayCall += BuildOnceWhenReady;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            EditorSceneManager.sceneOpened += OnSceneOpened;
        }

        private static void OnSceneOpened(Scene _, OpenSceneMode __)
        {
            EditorApplication.delayCall += BuildOnceWhenReady;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                EditorApplication.delayCall += BuildOnceWhenReady;
            }
        }

        [MenuItem("Tools/Brick Breaker/Rebuild Prototype Scene")]
        public static void RebuildScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("Exit Play Mode before rebuilding the prototype scene.");
                return;
            }

            DestroyIfFound(RootName);
            DestroyIfFound("Brick Breaker Map");
            BuildScene();
        }

        private static void BuildOnceWhenReady()
        {
            if (EditorApplication.isCompiling)
            {
                return;
            }

            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                // The old scene cannot receive newly serialized references while it is
                // running. Stop only this one migration attempt, then rebuild in Edit Mode.
                if (FindObject<GameManager>() != null && NeedsSceneIntegration())
                {
                    EditorApplication.isPlaying = false;
                }
                return;
            }

            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded)
            {
                return;
            }

            if (FindObject<GameManager>() != null)
            {
                // Upgrade the existing prototype once whenever the integrated scene
                // layout/version marker is missing.
                if (NeedsSceneIntegration())
                {
                    RebuildScene();
                }
                return;
            }

            DestroyIfFound("Brick Breaker Map");
            BuildScene();
        }

        private static void BuildScene()
        {
            EnsureAssetFolder();
            ConfigurePlayerSettings();
            Camera camera = ConfigureCamera();
            CameraManager cameraManager = camera.GetComponent<CameraManager>();
            if (cameraManager == null)
            {
                cameraManager = camera.gameObject.AddComponent<CameraManager>();
            }

            GameObject root = Group(RootName, null);
            Group(IntegrationMarkerName, root.transform);
            GameObject environment = Group("Environment", root.transform);
            GameObject walls = Group("Walls", environment.transform);
            GameObject gameplay = Group("Gameplay", root.transform);
            GameObject managers = Group("Managers", root.transform);
            GameObject pools = Group("Object Pools", root.transform);
            GameObject ballPool = Group("Ball Pool", pools.transform);
            GameObject brickPool = Group("Brick Pool", pools.transform);

            CreateRectangle("Background", environment.transform, Vector2.zero,
                new Vector2(9f, 16f), new Color(0.035f, 0.05f, 0.11f), false, 0);

            Color wallColor = new Color(0.15f, 0.72f, 0.95f);
            CreateRectangle("Top Wall", walls.transform, new Vector2(0f, 6.65f),
                new Vector2(8.92f, 0.22f), wallColor, true, 2);
            CreateRectangle("Left Wall", walls.transform, new Vector2(-4.35f, 0f),
                new Vector2(0.22f, 13.52f), wallColor, true, 2);
            CreateRectangle("Right Wall", walls.transform, new Vector2(4.35f, 0f),
                new Vector2(0.22f, 13.52f), wallColor, true, 2);

            GameObject dangerLine = CreateRectangle("Danger Line", environment.transform,
                new Vector2(0f, -4.75f), new Vector2(8.5f, 0.06f), new Color(1f, 0.22f, 0.22f), false, 3);
            CreateWorldLabel("DANGER", dangerLine.transform, new Vector3(3.45f, 0.18f, 0f),
                42, new Color(1f, 0.3f, 0.3f), 4);

            GameObject recovery = Group("Recovery Line", environment.transform);
            recovery.transform.position = new Vector3(0f, -6.85f, 0f);
            BoxCollider2D recoveryCollider = recovery.AddComponent<BoxCollider2D>();
            recoveryCollider.size = new Vector2(9f, 0.5f);
            recoveryCollider.isTrigger = true;

            GameObject ballTemplate = CreateBallTemplate(ballPool.transform);
            GameObject brickTemplate = CreateBrickTemplate(brickPool.transform);

            GameManager gameManager = Group("Game Manager", managers.transform).AddComponent<GameManager>();
            BrickManager brickManager = Group("Brick Manager", managers.transform).AddComponent<BrickManager>();

            GameObject launcherObject = Group("Ball Launcher", gameplay.transform);
            launcherObject.transform.position = new Vector3(0f, -5f, 0f);
            SpriteRenderer launcherMarker = launcherObject.AddComponent<SpriteRenderer>();
            launcherMarker.sprite = BuiltinSprite("UI/Skin/Knob.psd");
            launcherMarker.color = new Color(1f, 0.83f, 0.22f);
            launcherMarker.size = Vector2.one * 0.38f;
            launcherMarker.drawMode = SpriteDrawMode.Sliced;
            launcherMarker.sortingOrder = 5;
            LineRenderer aimLine = launcherObject.AddComponent<LineRenderer>();
            aimLine.sharedMaterial = GetOrCreateAimMaterial();
            aimLine.startWidth = 0.075f;
            aimLine.endWidth = 0.035f;
            aimLine.startColor = Color.white;
            aimLine.endColor = new Color(1f, 1f, 1f, 0.15f);
            aimLine.sortingOrder = 6;
            aimLine.useWorldSpace = true;
            BallPhysicsEngine ballPhysics = launcherObject.AddComponent<BallPhysicsEngine>();
            TextMesh launchBallCount = CreateWorldLabel("Launch Ball Count", gameplay.transform,
                new Vector3(0f, -5.43f, 0f), 34, Color.white, 7);
            launchBallCount.anchor = TextAnchor.UpperCenter;

            UIManager ui = CreateUI(root.transform, camera, launchBallCount,
                out GachaUIBundle gachaUI);

            cameraManager.Configure(camera, ui.SafeAreaRoot);
            brickManager.Configure(brickTemplate, brickPool.transform, gameManager);
            ballPhysics.Configure(gameManager, brickManager, cameraManager,
                ballTemplate, ballPool.transform, aimLine);
            gameManager.Configure(ballPhysics, brickManager, ui);

            ballTemplate.SetActive(false);
            brickTemplate.SetActive(false);

            Selection.activeGameObject = root;
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();
            Debug.Log("Brick Breaker prototype scene rebuilt successfully.");
        }

        private static bool NeedsSceneIntegration()
        {
            return FindObject<BallPhysicsEngine>() == null ||
                   FindObject<BrickManager>() == null ||
                   FindObject<CameraManager>() == null ||
                   GameObject.Find("Launch Ball Count") == null ||
                   GameObject.Find("Gacha Bar") == null ||
                   GameObject.Find("Developer Menu Button") == null ||
                   GameObject.Find(IntegrationMarkerName) == null;
        }

        private static UIManager CreateUI(Transform root, Camera camera,
            TextMesh launchBallCount, out GachaUIBundle gachaUI)
        {
            GameObject canvasObject = Group("UI Canvas", root);
            Canvas canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            canvasObject.AddComponent<GraphicRaycaster>();

            GameObject safeObject = Group("Safe Area", canvasObject.transform);
            RectTransform safe = safeObject.AddComponent<RectTransform>();
            safe.anchorMin = Vector2.zero;
            safe.anchorMax = Vector2.one;
            safe.offsetMin = Vector2.zero;
            safe.offsetMax = Vector2.zero;

            UIManager ui = safeObject.AddComponent<UIManager>();
            Text round = CreateText("Round Text", safe, "ROUND  1", 44, TextAnchor.MiddleLeft,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(220f, -75f), new Vector2(360f, 90f));

            Button pause = CreateButton("Pause Button", safe, "PAUSE", new Vector2(0.84f, 1f),
                new Vector2(210f, 70f), out Text pauseLabel);
            pause.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -50f);

            GameObject gachaBarObject = Group("Gacha Bar", safe);
            RectTransform gachaBarRect = gachaBarObject.AddComponent<RectTransform>();
            gachaBarRect.anchorMin = Vector2.zero;
            gachaBarRect.anchorMax = new Vector2(1f, 0.08f);
            gachaBarRect.offsetMin = Vector2.zero;
            gachaBarRect.offsetMax = Vector2.zero;
            Image gachaBar = gachaBarObject.AddComponent<Image>();
            gachaBar.color = new Color(0.025f, 0.06f, 0.12f, 0.96f);
            gachaBar.raycastTarget = false;

            Text currency = CreateText("Currency Text", safe, "재화  0", 34, TextAnchor.MiddleCenter,
                new Vector2(0.18f, 0.04f), new Vector2(0.18f, 0.04f), Vector2.zero, new Vector2(300f, 70f));
            currency.color = new Color(1f, 0.86f, 0.25f);

            Button singleDraw = CreateButton("Single Draw Button", safe, "1회  3", new Vector2(0.53f, 0.04f),
                new Vector2(190f, 70f), out Text singleDrawLabel);
            singleDrawLabel.fontSize = 30;
            Button fiveDraw = CreateButton("Five Draw Button", safe, "5회  15", new Vector2(0.78f, 0.04f),
                new Vector2(190f, 70f), out Text fiveDrawLabel);
            fiveDrawLabel.fontSize = 30;

            Text gameOver = CreateText("Game Over Text", safe, "GAME OVER", 88, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0.58f), new Vector2(0.5f, 0.58f), Vector2.zero, new Vector2(800f, 140f));
            gameOver.color = new Color(1f, 0.32f, 0.25f);
            Text best = CreateText("Best Round Text", safe, "BEST ROUND  1", 48, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0.50f), new Vector2(0.5f, 0.50f), Vector2.zero, new Vector2(700f, 100f));
            Button restart = CreateButton("Restart Button", safe, "RESTART", new Vector2(0.5f, 0.41f),
                new Vector2(360f, 110f), out _);

            gachaUI = CreateGachaResultUI(safe);
            gachaUI.currencyText = currency;
            gachaUI.singleDrawButton = singleDraw;
            gachaUI.fiveDrawButton = fiveDraw;
            DeveloperUIBundle developerUI = CreateDeveloperUI(safe);

            ui.Configure(safe, round, launchBallCount, currency, gameOver, best, pauseLabel,
                restart, pause, singleDraw, fiveDraw, gachaUI.resultPanel,
                gachaUI.ballImages, gachaUI.rarityTexts, gachaUI.confirmButton,
                developerUI.menuButton, developerUI.panel, developerUI.statusText,
                developerUI.addCurrencyButton, developerUI.addBallButton,
                developerUI.nextRoundButton, developerUI.clearBricksButton,
                developerUI.saveButton, developerUI.loadButton,
                developerUI.gameOverButton, developerUI.restartButton,
                developerUI.selfTestButton, developerUI.closeButton);

            EventSystem existing = FindObject<EventSystem>();
            if (existing == null)
            {
                GameObject eventSystemObject = Group("Event System", root);
                eventSystemObject.AddComponent<EventSystem>();
                InputSystemUIInputModule inputModule = eventSystemObject.AddComponent<InputSystemUIInputModule>();
                inputModule.AssignDefaultActions();
            }

            return ui;
        }

        private static GachaUIBundle CreateGachaResultUI(RectTransform parent)
        {
            GameObject panel = Group("Gacha Result Panel", parent);
            RectTransform panelRect = panel.AddComponent<RectTransform>();
            panelRect.anchorMin = Vector2.zero;
            panelRect.anchorMax = Vector2.one;
            panelRect.offsetMin = Vector2.zero;
            panelRect.offsetMax = Vector2.zero;
            Image backdrop = panel.AddComponent<Image>();
            backdrop.sprite = BuiltinSprite("UI/Skin/UISprite.psd");
            backdrop.type = Image.Type.Sliced;
            backdrop.color = new Color(0.015f, 0.025f, 0.07f, 0.96f);

            Text title = CreateText("Title", panel.transform, "뽑기 결과", 64, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0.83f), new Vector2(0.5f, 0.83f), Vector2.zero, new Vector2(700f, 100f));
            title.color = new Color(1f, 0.88f, 0.3f);

            Image[] ballImages = new Image[5];
            Text[] rarityTexts = new Text[5];
            for (int i = 0; i < 5; i++)
            {
                GameObject slot = Group($"Result Slot {i + 1}", panel.transform);
                RectTransform slotRect = slot.AddComponent<RectTransform>();
                slotRect.anchorMin = new Vector2(0.5f, 0.5f);
                slotRect.anchorMax = new Vector2(0.5f, 0.5f);
                slotRect.sizeDelta = new Vector2(210f, 230f);

                GameObject ballObject = Group("Ball Image", slot.transform);
                RectTransform ballRect = ballObject.AddComponent<RectTransform>();
                ballRect.anchorMin = new Vector2(0.5f, 0.62f);
                ballRect.anchorMax = new Vector2(0.5f, 0.62f);
                ballRect.sizeDelta = new Vector2(120f, 120f);
                Image ballImage = ballObject.AddComponent<Image>();
                ballImage.sprite = BuiltinSprite("UI/Skin/Knob.psd");
                ballImage.preserveAspect = true;
                ballImage.raycastTarget = false;

                Text rarity = CreateText("Rarity Text", slot.transform, "일반", 36, TextAnchor.MiddleCenter,
                    new Vector2(0.5f, 0.16f), new Vector2(0.5f, 0.16f), Vector2.zero, new Vector2(190f, 60f));
                ballImages[i] = ballImage;
                rarityTexts[i] = rarity;
            }

            Button confirm = CreateButton("Confirm Button", panel.transform, "확인", new Vector2(0.5f, 0.13f),
                new Vector2(320f, 100f), out Text confirmLabel);
            confirmLabel.fontSize = 42;

            panel.SetActive(false);
            return new GachaUIBundle
            {
                resultPanel = panel,
                ballImages = ballImages,
                rarityTexts = rarityTexts,
                confirmButton = confirm
            };
        }

        private static DeveloperUIBundle CreateDeveloperUI(RectTransform parent)
        {
            Button menuButton = CreateButton("Developer Menu Button", parent, "DEV",
                new Vector2(0.5f, 1f), new Vector2(110f, 58f), out Text menuLabel);
            menuButton.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -48f);
            menuLabel.fontSize = 26;
            menuButton.GetComponent<Image>().color = new Color(0.42f, 0.20f, 0.58f, 0.95f);

            GameObject panel = Group("Developer Panel", parent);
            RectTransform panelRect = panel.AddComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0.5f, 0.5f);
            panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.sizeDelta = new Vector2(820f, 1160f);
            Image panelImage = panel.AddComponent<Image>();
            panelImage.sprite = BuiltinSprite("UI/Skin/UISprite.psd");
            panelImage.type = Image.Type.Sliced;
            panelImage.color = new Color(0.025f, 0.035f, 0.09f, 0.985f);

            Text title = CreateText("Developer Title", panel.transform, "DEVELOPER MENU",
                52, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.92f),
                new Vector2(0.5f, 0.92f), Vector2.zero, new Vector2(720f, 90f));
            title.color = new Color(0.72f, 0.48f, 1f);

            Text status = CreateText("Developer Status", panel.transform,
                "핵심 기능을 빠르게 검증할 수 있습니다.", 30, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0.76f), new Vector2(0.5f, 0.76f),
                Vector2.zero, new Vector2(720f, 180f));

            Button addCurrency = CreateDeveloperActionButton(
                "Developer Add Currency", panel.transform, "재화 +10", new Vector2(-190f, 220f));
            Button addBall = CreateDeveloperActionButton(
                "Developer Add Ball", panel.transform, "일반 공 +1", new Vector2(190f, 220f));
            Button nextRound = CreateDeveloperActionButton(
                "Developer Next Round", panel.transform, "다음 웨이브", new Vector2(-190f, 110f));
            Button clearBricks = CreateDeveloperActionButton(
                "Developer Clear Bricks", panel.transform, "벽돌 전체 제거", new Vector2(190f, 110f));
            Button save = CreateDeveloperActionButton(
                "Developer Save", panel.transform, "현재 런 저장", new Vector2(-190f, 0f));
            Button load = CreateDeveloperActionButton(
                "Developer Load", panel.transform, "저장 런 불러오기", new Vector2(190f, 0f));
            Button gameOver = CreateDeveloperActionButton(
                "Developer Game Over", panel.transform, "강제 게임 오버", new Vector2(-190f, -110f));
            Button restart = CreateDeveloperActionButton(
                "Developer Restart", panel.transform, "런 재시작 검사", new Vector2(190f, -110f));
            Button selfTest = CreateDeveloperActionButton(
                "Developer Self Test", panel.transform, "핵심 로직 테스트", new Vector2(0f, -245f));
            selfTest.GetComponent<RectTransform>().sizeDelta = new Vector2(680f, 90f);
            selfTest.GetComponent<Image>().color = new Color(0.13f, 0.52f, 0.33f, 0.98f);
            Button close = CreateDeveloperActionButton(
                "Developer Close", panel.transform, "닫기 (F1)", new Vector2(0f, -385f));
            close.GetComponent<RectTransform>().sizeDelta = new Vector2(360f, 80f);

            panel.SetActive(false);
            return new DeveloperUIBundle
            {
                menuButton = menuButton,
                panel = panel,
                statusText = status,
                addCurrencyButton = addCurrency,
                addBallButton = addBall,
                nextRoundButton = nextRound,
                clearBricksButton = clearBricks,
                saveButton = save,
                loadButton = load,
                gameOverButton = gameOver,
                restartButton = restart,
                selfTestButton = selfTest,
                closeButton = close
            };
        }

        private static Button CreateDeveloperActionButton(
            string name, Transform parent, string label, Vector2 anchoredPosition)
        {
            Button button = CreateButton(name, parent, label, new Vector2(0.5f, 0.5f),
                new Vector2(330f, 86f), out Text labelText);
            button.GetComponent<RectTransform>().anchoredPosition = anchoredPosition;
            labelText.fontSize = 29;
            return button;
        }

        private static Text CreateText(string name, Transform parent, string value, int size, TextAnchor alignment,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPosition, Vector2 dimensions)
        {
            GameObject textObject = Group(name, parent);
            RectTransform rect = textObject.AddComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = dimensions;
            Text text = textObject.AddComponent<Text>();
            text.font = BuiltinFont();
            text.text = value;
            text.fontSize = size;
            text.alignment = alignment;
            text.color = Color.white;
            text.raycastTarget = false;
            return text;
        }

        private static Button CreateButton(string name, Transform parent, string label, Vector2 anchor,
            Vector2 size, out Text labelText)
        {
            GameObject buttonObject = Group(name, parent);
            RectTransform rect = buttonObject.AddComponent<RectTransform>();
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = size;
            Image image = buttonObject.AddComponent<Image>();
            image.sprite = BuiltinSprite("UI/Skin/UISprite.psd");
            image.type = Image.Type.Sliced;
            image.color = new Color(0.08f, 0.42f, 0.62f, 0.95f);
            Button button = buttonObject.AddComponent<Button>();
            button.targetGraphic = image;

            labelText = CreateText("Label", buttonObject.transform, label, 36, TextAnchor.MiddleCenter,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            RectTransform labelRect = labelText.rectTransform;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;
            return button;
        }

        private static GameObject CreateBallTemplate(Transform parent)
        {
            GameObject ball = Group("Ball Template", parent);
            SpriteRenderer renderer = ball.AddComponent<SpriteRenderer>();
            renderer.sprite = BuiltinSprite("UI/Skin/Knob.psd");
            renderer.drawMode = SpriteDrawMode.Sliced;
            renderer.size = Vector2.one * 0.34f;
            renderer.color = new Color(1f, 0.84f, 0.2f);
            renderer.sortingOrder = 5;
            return ball;
        }

        private static GameObject CreateBrickTemplate(Transform parent)
        {
            GameObject brick = CreateRectangle("Brick Template", parent, Vector2.zero,
                new Vector2(1.14f, 0.88f), new Color(0.95f, 0.32f, 0.24f), true, 3);
            TextMesh health = CreateWorldLabel("Health", brick.transform, Vector3.zero, 54, Color.white, 4);
            health.anchor = TextAnchor.MiddleCenter;
            health.alignment = TextAlignment.Center;
            return brick;
        }

        private static TextMesh CreateWorldLabel(string name, Transform parent, Vector3 position,
            int fontSize, Color color, int sortingOrder)
        {
            GameObject label = Group(name, parent);
            label.transform.localPosition = position;
            TextMesh text = label.AddComponent<TextMesh>();
            text.font = BuiltinFont();
            text.fontSize = fontSize;
            text.characterSize = 0.055f;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.color = color;
            MeshRenderer renderer = label.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = text.font.material;
            renderer.sortingOrder = sortingOrder;
            return text;
        }

        private static GameObject CreateRectangle(string name, Transform parent, Vector2 position,
            Vector2 size, Color color, bool collider, int sortingOrder)
        {
            GameObject rectangle = Group(name, parent);
            rectangle.transform.localPosition = position;
            SpriteRenderer renderer = rectangle.AddComponent<SpriteRenderer>();
            renderer.sprite = BuiltinSprite("UI/Skin/UISprite.psd");
            renderer.drawMode = SpriteDrawMode.Sliced;
            renderer.size = size;
            renderer.color = color;
            renderer.sortingOrder = sortingOrder;
            if (collider)
            {
                BoxCollider2D box = rectangle.AddComponent<BoxCollider2D>();
                box.size = size;
            }
            return rectangle;
        }

        private static Camera ConfigureCamera()
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                GameObject cameraObject = new GameObject("Main Camera");
                cameraObject.tag = "MainCamera";
                camera = cameraObject.AddComponent<Camera>();
                cameraObject.AddComponent<AudioListener>();
            }
            camera.orthographic = true;
            camera.orthographicSize = 8f;
            camera.transform.position = new Vector3(0f, 0f, -10f);
            camera.backgroundColor = new Color(0.02f, 0.03f, 0.07f);
            return camera;
        }

        private static void ConfigurePlayerSettings()
        {
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.allowedAutorotateToPortrait = true;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = false;
            PlayerSettings.allowedAutorotateToLandscapeRight = false;
            PlayerSettings.defaultScreenWidth = 540;
            PlayerSettings.defaultScreenHeight = 960;
        }

        private static PhysicsMaterial2D GetOrCreateBounceMaterial()
        {
            PhysicsMaterial2D material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial2D>(BounceMaterialPath);
            if (material == null)
            {
                // BallPhysicsEngine performs deterministic reflection itself.
                material = new PhysicsMaterial2D("Ball Bounce") { bounciness = 0f, friction = 0f };
                AssetDatabase.CreateAsset(material, BounceMaterialPath);
            }
            else
            {
                material.bounciness = 0f;
                material.friction = 0f;
                EditorUtility.SetDirty(material);
            }
            return material;
        }

        private static Material GetOrCreateAimMaterial()
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(AimMaterialPath);
            if (material == null)
            {
                material = new Material(Shader.Find("Sprites/Default")) { name = "Aim Line" };
                AssetDatabase.CreateAsset(material, AimMaterialPath);
            }
            return material;
        }

        private static Font BuiltinFont()
        {
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        private static Sprite BuiltinSprite(string path)
        {
            return AssetDatabase.GetBuiltinExtraResource<Sprite>(path);
        }

        private static void EnsureAssetFolder()
        {
            if (!AssetDatabase.IsValidFolder(AssetFolder))
            {
                AssetDatabase.CreateFolder("Assets", "BrickBreaker");
            }
        }

        private static GameObject Group(string name, Transform parent)
        {
            GameObject gameObject = new GameObject(name);
            if (parent != null)
            {
                gameObject.transform.SetParent(parent, false);
            }
            return gameObject;
        }

        private static T FindObject<T>() where T : Object
        {
            return Object.FindFirstObjectByType<T>();
        }

        private static void DestroyIfFound(string name)
        {
            GameObject found = GameObject.Find(name);
            if (found != null)
            {
                Object.DestroyImmediate(found);
            }
        }
    }
}
