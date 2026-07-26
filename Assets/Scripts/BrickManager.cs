using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace BrickBreaker
{
    /// <summary>
    /// 벽돌의 그리드 배치, 체력, 충돌 판정 연결과 오브젝트 풀을 관리합니다.
    /// 벽돌마다 별도 스크립트를 붙이지 않고 이 매니저가 모든 벽돌 데이터를 소유합니다.
    /// </summary>
    public sealed class BrickManager : MonoBehaviour
    {
        private sealed class BrickRuntime
        {
            public GameObject gameObject;
            public Transform transform;
            public BoxCollider2D collider;
            public TextMesh healthText;
            public int row;
            public int column;
            public int health;
        }

        [Header("References")]
        [SerializeField] private GameObject brickTemplate;
        [SerializeField] private Transform brickContainer;
        [SerializeField] private GameManager gameManager;

        [Header("Grid")]
        [SerializeField, Min(2)] private int columns = 7;
        [SerializeField] private float fieldLeft = -4.05f;
        [SerializeField] private float cellWidth = 1.16f;
        [SerializeField] private float topRowY = 5.2f;
        [SerializeField] private float rowHeight = 0.90f;
        [SerializeField] private float dangerLineY = -4.75f;

        [Header("Generation")]
        [SerializeField, Range(0f, 1f)] private float spawnChance = 0.65f;
        [SerializeField, Min(1)] private int minimumBricks = 2;
        [SerializeField, Min(1)] private int maximumBricks = 5;
        [SerializeField, Min(1)] private int baseHealth = 1;
        [SerializeField, Min(0)] private int healthIncreasePerRound = 1;
        [SerializeField, Min(1)] private int initialPoolSize = 48;
        [SerializeField, Range(1, 6)] private int initialRows = 3;

        private readonly List<BrickRuntime> activeBricks = new List<BrickRuntime>();
        private readonly Stack<BrickRuntime> availableBricks = new Stack<BrickRuntime>();
        private readonly Dictionary<Collider2D, BrickRuntime> bricksByCollider =
            new Dictionary<Collider2D, BrickRuntime>();

        private bool initialized;

        public event Action GridChanged;
        public int ActiveBrickCount => activeBricks.Count;

        /// <summary>
        /// 활성 목록, Collider 검색표와 풀의 상태가 서로 일치하는지 검사합니다.
        /// 재시작 후 이전 런의 활성 벽돌이 남았는지 개발자 메뉴에서 확인할 때 사용합니다.
        /// </summary>
        public bool IsRuntimeStateConsistent
        {
            get
            {
                if (activeBricks.Count != bricksByCollider.Count)
                {
                    return false;
                }

                HashSet<BrickRuntime> activeSet = new HashSet<BrickRuntime>(activeBricks);
                for (int i = 0; i < activeBricks.Count; i++)
                {
                    BrickRuntime brick = activeBricks[i];
                    if (!brick.gameObject.activeSelf ||
                        !bricksByCollider.TryGetValue(brick.collider, out BrickRuntime mapped) ||
                        mapped != brick)
                    {
                        return false;
                    }
                }

                foreach (BrickRuntime pooled in availableBricks)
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
            // 템플릿은 화면에 표시하지 않고 복제 원본으로만 사용합니다.
            // 첫 플레이 중 Instantiate 비용이 몰리지 않도록 지정 수량을 미리 생성합니다.
            gameManager = manager;
            if (initialized)
            {
                return;
            }

            initialized = true;
            brickTemplate.SetActive(false);
            for (int i = 0; i < initialPoolSize; i++)
            {
                availableBricks.Push(CreatePooledBrick());
            }
        }

        public void ResetGrid(int startingRound)
        {
            ClearActiveBricks();
            for (int row = initialRows - 1; row >= 0; row--)
            {
                SpawnRow(startingRound, row);
            }
            Physics2D.SyncTransforms();
        }

        public void SpawnTopRow(int round)
        {
            SpawnRow(round, 0);
            Physics2D.SyncTransforms();
        }

        public List<GameManager.BrickSaveData> CaptureState()
        {
            // Transform 좌표 대신 행/열을 저장해 화면 비율이나 부모 Transform이 바뀌어도
            // 동일한 그리드 위치를 복원할 수 있습니다.
            List<GameManager.BrickSaveData> result =
                new List<GameManager.BrickSaveData>(activeBricks.Count);

            for (int i = 0; i < activeBricks.Count; i++)
            {
                BrickRuntime brick = activeBricks[i];
                if (brick.health > 0)
                {
                    result.Add(new GameManager.BrickSaveData(
                        brick.row, brick.column, brick.health));
                }
            }
            return result;
        }

        public void RestoreGrid(IReadOnlyList<GameManager.BrickSaveData> savedBricks)
        {
            ClearActiveBricks();
            if (savedBricks == null)
            {
                return;
            }

            for (int i = 0; i < savedBricks.Count; i++)
            {
                GameManager.BrickSaveData saved = savedBricks[i];
                if (saved == null || saved.health <= 0 ||
                    saved.column < 0 || saved.column >= columns || saved.row < 0)
                {
                    continue;
                }

                CreateBrick(saved.row, saved.column, saved.health);
            }
            Physics2D.SyncTransforms();
        }

        public bool MoveAllBricksDown()
        {
            // 모든 위치를 먼저 갱신한 뒤 실제 Collider 높이로 위험선을 판정합니다.
            // 벽돌 시각 크기를 바꿔도 고정된 행 높이 비율에 의존하지 않습니다.
            bool reachedDangerLine = false;
            for (int i = 0; i < activeBricks.Count; i++)
            {
                BrickRuntime brick = activeBricks[i];
                brick.row++;
                brick.transform.position = GetWorldPosition(brick.row, brick.column);
                float halfHeight = brick.collider.size.y *
                                   Mathf.Abs(brick.transform.lossyScale.y) * 0.5f;
                if (brick.transform.position.y - halfHeight <= dangerLineY)
                {
                    reachedDangerLine = true;
                }
            }
            Physics2D.SyncTransforms();
            return reachedDangerLine;
        }

        /// <summary>공 물리 엔진이 맞힌 Collider가 벽돌이면 피해를 적용합니다.</summary>
        public bool TryDamage(Collider2D hitCollider, int amount)
        {
            if (hitCollider == null ||
                !bricksByCollider.TryGetValue(hitCollider, out BrickRuntime brick) ||
                brick.health <= 0)
            {
                return false;
            }

            brick.health -= Mathf.Max(0, amount);
            UpdateHealthText(brick);

            if (brick.health <= 0)
            {
                gameManager.AddCurrency(1);
                activeBricks.Remove(brick);
                bricksByCollider.Remove(brick.collider);
                ReleaseBrick(brick);
            }

            GridChanged?.Invoke();
            return true;
        }

        /// <summary>
        /// 활성 벽돌을 전부 풀로 돌려보냅니다. 오브젝트를 파괴하지 않으므로
        /// 다음 생성 때 재사용되지만 이전 런의 활성 데이터와 Collider 연결은 남지 않습니다.
        /// </summary>
        public void ClearAllBricks()
        {
            ClearActiveBricks();
            Physics2D.SyncTransforms();
            GridChanged?.Invoke();
        }

        private void SpawnRow(int round, int row)
        {
            // 각 열의 spawnChance를 독립 적용한 뒤 최소/최대 개수로 보정합니다.
            // 따라서 배치는 매번 무작위지만 빈 행이나 지나치게 가득 찬 행은 생성되지 않습니다.
            int min = Mathf.Clamp(minimumBricks, 1, columns);
            int max = Mathf.Clamp(maximumBricks, min, columns);
            List<int> candidates = new List<int>(columns);

            for (int column = 0; column < columns; column++)
            {
                if (Random.value <= spawnChance && candidates.Count < max)
                {
                    candidates.Add(column);
                }
            }

            while (candidates.Count < min)
            {
                int column = Random.Range(0, columns);
                if (!candidates.Contains(column))
                {
                    candidates.Add(column);
                }
            }

            while (candidates.Count > max)
            {
                candidates.RemoveAt(Random.Range(0, candidates.Count));
            }

            int health = CalculateHealth(round, baseHealth, healthIncreasePerRound);
            for (int i = 0; i < candidates.Count; i++)
            {
                CreateBrick(row, candidates[i], health);
            }
        }

        private void CreateBrick(int row, int column, int health)
        {
            BrickRuntime brick = availableBricks.Count > 0
                ? availableBricks.Pop()
                : CreatePooledBrick();

            brick.row = row;
            brick.column = column;
            brick.health = Mathf.Max(1, health);
            brick.transform.position = GetWorldPosition(row, column);
            UpdateHealthText(brick);
            brick.gameObject.SetActive(true);
            activeBricks.Add(brick);
            bricksByCollider[brick.collider] = brick;
        }

        private void ClearActiveBricks()
        {
            for (int i = activeBricks.Count - 1; i >= 0; i--)
            {
                BrickRuntime brick = activeBricks[i];
                bricksByCollider.Remove(brick.collider);
                ReleaseBrick(brick);
            }
            activeBricks.Clear();
        }

        private void ReleaseBrick(BrickRuntime brick)
        {
            brick.gameObject.SetActive(false);
            brick.transform.SetParent(brickContainer, false);
            availableBricks.Push(brick);
        }

        private BrickRuntime CreatePooledBrick()
        {
            GameObject instance = Instantiate(brickTemplate, brickContainer);
            instance.name = "Brick Pooled";
            instance.SetActive(false);
            return new BrickRuntime
            {
                gameObject = instance,
                transform = instance.transform,
                collider = instance.GetComponent<BoxCollider2D>(),
                healthText = instance.GetComponentInChildren<TextMesh>(true)
            };
        }

        private static void UpdateHealthText(BrickRuntime brick)
        {
            if (brick.healthText != null)
            {
                brick.healthText.text = Mathf.Max(0, brick.health).ToString();
            }
        }

        private Vector3 GetWorldPosition(int row, int column)
        {
            return new Vector3(
                fieldLeft + cellWidth * (column + 0.5f),
                topRowY - row * rowHeight,
                0f);
        }

        public static int CalculateHealth(int round, int startingHealth, int increasePerRound)
        {
            return CoreLogicRules.CalculateBrickHealth(
                round, startingHealth, increasePerRound);
        }

        public void Configure(GameObject template, Transform container, GameManager manager)
        {
            brickTemplate = template;
            brickContainer = container;
            gameManager = manager;
        }
    }
}
