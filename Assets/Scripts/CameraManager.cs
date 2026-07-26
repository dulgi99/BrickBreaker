using UnityEngine;

namespace BrickBreaker
{
    /// <summary>
    /// 세로형 월드 카메라와 모바일 Safe Area를 관리합니다.
    /// 입력 좌표를 월드 좌표로 바꾸는 기능도 공 물리 엔진에 제공합니다.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class CameraManager : MonoBehaviour
    {
        [SerializeField] private Camera worldCamera;
        [SerializeField] private RectTransform safeAreaRoot;
        [SerializeField, Min(1f)] private float portraitOrthographicSize = 8f;

        private Rect lastSafeArea;
        private Vector2Int lastScreenSize;

        public Camera WorldCamera => worldCamera;

        private void Awake()
        {
            if (worldCamera == null)
            {
                worldCamera = GetComponent<Camera>();
            }

            ConfigureCamera();
            ApplySafeArea();
        }

        private void Update()
        {
            if (lastSafeArea != Screen.safeArea ||
                lastScreenSize.x != Screen.width ||
                lastScreenSize.y != Screen.height)
            {
                ApplySafeArea();
            }
        }

        public Vector3 ScreenToWorld(Vector2 screenPosition)
        {
            float depth = -worldCamera.transform.position.z;
            return worldCamera.ScreenToWorldPoint(
                new Vector3(screenPosition.x, screenPosition.y, depth));
        }

        private void ConfigureCamera()
        {
            worldCamera.orthographic = true;
            worldCamera.orthographicSize = portraitOrthographicSize;
            worldCamera.transform.position = new Vector3(0f, 0f, -10f);
            worldCamera.backgroundColor = new Color(0.02f, 0.03f, 0.07f);
        }

        private void ApplySafeArea()
        {
            lastSafeArea = Screen.safeArea;
            lastScreenSize = new Vector2Int(Screen.width, Screen.height);

            if (safeAreaRoot == null || Screen.width <= 0 || Screen.height <= 0)
            {
                return;
            }

            Rect safe = Screen.safeArea;
            safeAreaRoot.anchorMin = new Vector2(
                safe.xMin / Screen.width,
                safe.yMin / Screen.height);
            safeAreaRoot.anchorMax = new Vector2(
                safe.xMax / Screen.width,
                safe.yMax / Screen.height);
            safeAreaRoot.offsetMin = Vector2.zero;
            safeAreaRoot.offsetMax = Vector2.zero;
        }

        public void Configure(Camera cameraComponent, RectTransform safeArea)
        {
            worldCamera = cameraComponent;
            safeAreaRoot = safeArea;
            ConfigureCamera();
            ApplySafeArea();
        }
    }
}
