using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace BrickBreaker
{
    /// <summary>
    /// 조준 입력, 순차 발사, 공 풀링과 모든 공의 충돌 계산을 담당합니다.
    /// 공마다 MonoBehaviour와 Collider를 만들지 않아 공이 서로 충돌하지 않으며,
    /// 100개 이상의 공도 한 컴포넌트에서 동일한 규칙으로 처리합니다.
    /// </summary>
    public sealed class BallPhysicsEngine : MonoBehaviour
    {
        private sealed class BallRuntime
        {
            public GameObject gameObject;
            public Transform transform;
            public SpriteRenderer renderer;
            public Vector2 position;
            public Vector2 direction;
            public int damage;
        }

        [Header("References")]
        [SerializeField] private GameManager gameManager;
        [SerializeField] private BrickManager brickManager;
        [SerializeField] private CameraManager cameraManager;
        [SerializeField] private GameObject ballTemplate;
        [SerializeField] private Transform ballContainer;
        [SerializeField] private LineRenderer aimLine;

        [Header("Launch")]
        [SerializeField, Min(0.01f)] private float launchInterval = 0.075f;
        [SerializeField, Range(0.1f, 0.8f)] private float minimumUpwardRatio = 0.24f;
        [SerializeField, Min(1)] private int initialPoolSize = 120;
        [SerializeField] private float launchY = -5f;
        [SerializeField] private float leftLimit = -3.75f;
        [SerializeField] private float rightLimit = 3.75f;

        [Header("Physics")]
        [SerializeField, Min(1f)] private float speed = 11f;
        [SerializeField, Range(0.05f, 0.8f)] private float minimumVerticalRatio = 0.18f;
        [SerializeField, Min(0.05f)] private float ballRadius = 0.17f;
        [SerializeField] private float recoveryY = -6.85f;
        [SerializeField] private LayerMask collisionMask = ~0;
        [SerializeField, Min(0.0001f)] private float collisionSkin = 0.002f;

        private readonly Stack<BallRuntime> availableBalls = new Stack<BallRuntime>();
        private readonly List<BallRuntime> activeBalls = new List<BallRuntime>();

        private bool isAiming;
        private bool hasValidAim;
        private Vector2 aimDirection = Vector2.up;
        private Vector2 launchPosition;
        private bool initialized;

        public Vector2 LaunchPosition => launchPosition;
        public int ActiveBallCount => activeBalls.Count;

        /// <summary>
        /// 활성 공과 대기 중인 풀 객체가 중복되거나 잘못 활성화되지 않았는지 확인합니다.
        /// 재시작 정리와 100개 이상 공 풀링을 빠르게 검증하는 개발자 진단 항목입니다.
        /// </summary>
        public bool IsRuntimeStateConsistent
        {
            get
            {
                HashSet<BallRuntime> activeSet = new HashSet<BallRuntime>(activeBalls);
                if (activeSet.Count != activeBalls.Count)
                {
                    return false;
                }

                for (int i = 0; i < activeBalls.Count; i++)
                {
                    if (!activeBalls[i].gameObject.activeSelf)
                    {
                        return false;
                    }
                }

                foreach (BallRuntime pooled in availableBalls)
                {
                    if (pooled.gameObject.activeSelf || activeSet.Contains(pooled))
                    {
                        return false;
                    }
                }
                return true;
            }
        }

        public void Initialize(GameManager manager)
        {
            gameManager = manager;
            if (initialized)
            {
                return;
            }

            initialized = true;
            ballTemplate.SetActive(false);
            for (int i = 0; i < initialPoolSize; i++)
            {
                availableBalls.Push(CreateBall());
            }
            SetNextLaunchX(0f);
            aimLine.enabled = false;
        }

        public void ResetEngine(float launchX)
        {
            StopAndReturnAll(false);
            SetNextLaunchX(launchX);
            CancelAim();
        }

        public void SetNextLaunchX(float x)
        {
            launchPosition = new Vector2(Mathf.Clamp(x, leftLimit, rightLimit), launchY);
            transform.position = launchPosition;
        }

        private void Update()
        {
            if (gameManager == null || gameManager.State != GameState.Ready || gameManager.IsPaused)
            {
                CancelAim();
                return;
            }

            ReadPointer(out bool pressed, out bool held, out bool released,
                out Vector2 screenPosition, out int pointerId);

            if (pressed && !IsOverUI(pointerId))
            {
                isAiming = true;
                hasValidAim = false;
            }

            if (isAiming && held)
            {
                UpdateAim(screenPosition);
            }

            if (isAiming && released)
            {
                isAiming = false;
                aimLine.enabled = false;
                if (hasValidAim)
                {
                    gameManager.TryStartVolley(aimDirection);
                }
                hasValidAim = false;
            }
        }

        private void FixedUpdate()
        {
            if (!initialized || activeBalls.Count == 0)
            {
                return;
            }

            // 모든 공에 같은 고정 시간 이동량을 사용해야 동일한 입사각의 공이
            // 프레임 속도 차이 때문에 서로 다른 반사 결과를 갖지 않습니다.
            float distance = speed * Time.fixedDeltaTime;
            for (int i = activeBalls.Count - 1; i >= 0; i--)
            {
                BallRuntime ball = activeBalls[i];
                if (SimulateBall(ball, distance))
                {
                    ReturnBallAt(i, true);
                }
            }
        }

        public void FireVolley(Vector2 direction, IReadOnlyList<BallData> balls)
        {
            StartCoroutine(FireRoutine(direction, balls));
        }

        private IEnumerator FireRoutine(Vector2 direction, IReadOnlyList<BallData> balls)
        {
            // 첫 공부터 FixedUpdate 경계에서 시작하고 발사 간격도 정수 물리 틱으로
            // 환산해, 각 공이 서로 다른 렌더 프레임에서 생성되는 오차를 제거합니다.
            yield return new WaitForFixedUpdate();
            int intervalTicks = Mathf.Max(1, Mathf.RoundToInt(launchInterval / Time.fixedDeltaTime));

            for (int i = 0; i < balls.Count; i++)
            {
                if (gameManager.State == GameState.GameOver)
                {
                    yield break;
                }

                LaunchBall(direction, balls[i]);
                gameManager.NotifyBallLaunched();

                if (i < balls.Count - 1)
                {
                    for (int tick = 0; tick < intervalTicks; tick++)
                    {
                        yield return new WaitForFixedUpdate();
                    }
                }
            }

            gameManager.NotifyVolleyFinished();
        }

        private void LaunchBall(Vector2 direction, BallData data)
        {
            BallRuntime ball = availableBalls.Count > 0 ? availableBalls.Pop() : CreateBall();
            ball.position = launchPosition;
            ball.direction = CorrectDirection(direction.normalized);
            ball.damage = data != null ? data.BaseDamage : 1;
            ball.renderer.color = data != null ? data.Color : Color.white;
            ball.transform.position = ball.position;
            ball.gameObject.SetActive(true);
            activeBalls.Add(ball);
        }

        /// <returns>이번 물리 틱에 공을 회수해야 하면 true를 반환합니다.</returns>
        private bool SimulateBall(BallRuntime ball, float travelDistance)
        {
            float remaining = travelDistance;
            const int maximumBouncesPerTick = 4;

            for (int bounce = 0; bounce < maximumBouncesPerTick && remaining > 0.0001f; bounce++)
            {
                // Collider를 가진 실제 공을 움직이는 대신 CircleCast로 이동 구간 전체를
                // 검사합니다. 따라서 빠른 공이 얇은 벽돌을 통과하는 터널링도 줄어듭니다.
                RaycastHit2D hit = Physics2D.CircleCast(
                    ball.position, ballRadius, ball.direction, remaining, collisionMask);

                if (hit.collider == null)
                {
                    ball.position += ball.direction * remaining;
                    remaining = 0f;
                    break;
                }

                if (hit.collider.isTrigger)
                {
                    if (hit.collider.name == "Recovery Line")
                    {
                        ball.position = hit.centroid;
                        ball.transform.position = ball.position;
                        return true;
                    }

                    float passDistance = Mathf.Max(hit.distance + collisionSkin, collisionSkin);
                    ball.position += ball.direction * passDistance;
                    remaining = Mathf.Max(0f, remaining - passDistance);
                    continue;
                }

                ball.position = hit.centroid + hit.normal * collisionSkin;
                remaining = Mathf.Max(0f, remaining - Mathf.Max(hit.distance, collisionSkin));
                // 체력이 0이 되면 BrickManager가 이 호출 안에서 즉시 벽돌을 비활성화합니다.
                brickManager.TryDamage(hit.collider, ball.damage);
                ball.direction = GetReflectedDirection(ball.direction, hit);
            }

            ball.direction = CorrectDirection(ball.direction);
            ball.transform.position = ball.position;

            bool belowRecovery = ball.position.y <= recoveryY;
            bool farOutside = ball.position.x < leftLimit - 3f ||
                              ball.position.x > rightLimit + 3f ||
                              ball.position.y > 9f ||
                              ball.position.y < recoveryY - 2f;
            return belowRecovery || farOutside;
        }

        private Vector2 GetReflectedDirection(Vector2 incoming, RaycastHit2D hit)
        {
            // 사각형 모서리에서 Unity가 조금씩 다른 대각선 normal을 반환할 수 있으므로
            // 벽의 종횡비와 공통 입사 방향을 기준으로 X/Y 한 축에 스냅합니다.
            Vector2 normal = hit.normal;
            float horizontalWeight = Mathf.Abs(normal.x);
            float verticalWeight = Mathf.Abs(normal.y);
            const float cornerTolerance = 0.35f;

            Bounds bounds = hit.collider.bounds;
            float aspectRatio = bounds.size.x / Mathf.Max(0.001f, bounds.size.y);
            Vector2 axisNormal;

            if (aspectRatio >= 3f)
            {
                axisNormal = Vector2.up;
            }
            else if (aspectRatio <= 0.34f)
            {
                axisNormal = Vector2.right;
            }
            else if (Mathf.Abs(horizontalWeight - verticalWeight) <= cornerTolerance)
            {
                axisNormal = Mathf.Abs(incoming.x) >= Mathf.Abs(incoming.y)
                    ? Vector2.right
                    : Vector2.up;
            }
            else
            {
                axisNormal = horizontalWeight > verticalWeight ? Vector2.right : Vector2.up;
            }

            return Vector2.Reflect(incoming, axisNormal).normalized;
        }

        private Vector2 CorrectDirection(Vector2 direction)
        {
            return EnforceMinimumVerticalRatio(direction, minimumVerticalRatio);
        }

        /// <summary>
        /// 속도를 단위 벡터로 정규화하고 최소 Y 비율을 보장합니다.
        /// 거의 수평인 공이 좌우 벽 사이에 무한히 갇히는 현상을 방지합니다.
        /// </summary>
        public static Vector2 EnforceMinimumVerticalRatio(Vector2 direction, float minimumRatio)
        {
            CoreLogicRules.EnforceMinimumVerticalRatio(
                direction.x, direction.y, minimumRatio,
                out float correctedX, out float correctedY);
            return new Vector2(correctedX, correctedY);
        }

        private void ReturnBallAt(int index, bool notifyGameManager)
        {
            BallRuntime ball = activeBalls[index];
            float returnedX = ball.position.x;
            activeBalls.RemoveAt(index);
            ball.gameObject.SetActive(false);
            ball.transform.SetParent(ballContainer, false);
            availableBalls.Push(ball);

            if (notifyGameManager)
            {
                gameManager.NotifyBallReturned(returnedX);
            }
        }

        public void StopAndReturnAll(bool notifyGameManager)
        {
            StopAllCoroutines();
            for (int i = activeBalls.Count - 1; i >= 0; i--)
            {
                ReturnBallAt(i, notifyGameManager);
            }
        }

        private BallRuntime CreateBall()
        {
            GameObject instance = Instantiate(ballTemplate, ballContainer);
            instance.name = "Ball Pooled";
            instance.SetActive(false);
            return new BallRuntime
            {
                gameObject = instance,
                transform = instance.transform,
                renderer = instance.GetComponent<SpriteRenderer>()
            };
        }

        private void UpdateAim(Vector2 screenPosition)
        {
            Vector3 world = cameraManager.ScreenToWorld(screenPosition);
            if (world.y <= launchPosition.y)
            {
                return;
            }

            Vector2 raw = (Vector2)world - launchPosition;
            if (raw.sqrMagnitude < 0.01f)
            {
                return;
            }

            aimDirection = raw.normalized;
            if (aimDirection.y < minimumUpwardRatio)
            {
                float xSign = Mathf.Approximately(aimDirection.x, 0f) ? 1f : Mathf.Sign(aimDirection.x);
                float horizontal = Mathf.Sqrt(1f - minimumUpwardRatio * minimumUpwardRatio);
                aimDirection = new Vector2(xSign * horizontal, minimumUpwardRatio);
            }

            hasValidAim = true;
            aimLine.enabled = true;
            aimLine.positionCount = 2;
            aimLine.SetPosition(0, launchPosition);
            aimLine.SetPosition(1, launchPosition + aimDirection * 3.2f);
        }

        private static void ReadPointer(out bool pressed, out bool held, out bool released,
            out Vector2 position, out int pointerId)
        {
            if (Touchscreen.current != null)
            {
                var touch = Touchscreen.current.primaryTouch;
                bool touchPressed = touch.press.wasPressedThisFrame;
                bool touchHeld = touch.press.isPressed;
                bool touchReleased = touch.press.wasReleasedThisFrame;
                if (touchPressed || touchHeld || touchReleased)
                {
                    pressed = touchPressed;
                    held = touchHeld;
                    released = touchReleased;
                    position = touch.position.ReadValue();
                    pointerId = touch.touchId.ReadValue();
                    return;
                }
            }

            Mouse mouse = Mouse.current;
            pressed = mouse != null && mouse.leftButton.wasPressedThisFrame;
            held = mouse != null && mouse.leftButton.isPressed;
            released = mouse != null && mouse.leftButton.wasReleasedThisFrame;
            position = mouse != null ? mouse.position.ReadValue() : Vector2.zero;
            pointerId = -1;
        }

        private static bool IsOverUI(int pointerId)
        {
            return EventSystem.current != null && (pointerId >= 0
                ? EventSystem.current.IsPointerOverGameObject(pointerId)
                : EventSystem.current.IsPointerOverGameObject());
        }

        private void CancelAim()
        {
            isAiming = false;
            hasValidAim = false;
            if (aimLine != null)
            {
                aimLine.enabled = false;
            }
        }

        public void Configure(GameManager manager, BrickManager bricks, CameraManager cameraController,
            GameObject template, Transform container, LineRenderer line)
        {
            gameManager = manager;
            brickManager = bricks;
            cameraManager = cameraController;
            ballTemplate = template;
            ballContainer = container;
            aimLine = line;
        }
    }
}
