using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectVoid.Tutorial
{
    /// <summary>
    /// Tutorial 씬 로드 시 튜토리얼 플로우 생성이 누락되지 않도록 보장합니다.
    /// </summary>
    public sealed class TutorialSceneBootstrap : MonoBehaviour
    {
        #region Constants

        private const string TUTORIAL_SCENE_NAME = "Tutorial";
        private const float CREATE_DELAY_SECONDS = 0.25f;

        #endregion

        #region Static Fields

        private static TutorialSceneBootstrap _instance;

        #endregion

        #region Runtime Initialization

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InitializeOnLoad()
        {
            if (_instance != null)
            {
                return;
            }

            GameObject go = new GameObject("TutorialSceneBootstrap");
            _instance = go.AddComponent<TutorialSceneBootstrap>();
            DontDestroyOnLoad(go);
        }

        #endregion

        #region Unity Lifecycle

        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            TryCreateForLoadedTutorialScene();
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }
        }

        #endregion

        #region Scene Events

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (IsTutorialScene(scene))
            {
                StartCoroutine(CreateFlowAfterDelay());
            }
        }

        private void TryCreateForLoadedTutorialScene()
        {
            int sceneCount = SceneManager.sceneCount;
            for (int i = 0; i < sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (IsTutorialScene(scene))
                {
                    StartCoroutine(CreateFlowAfterDelay());
                    return;
                }
            }
        }

        private IEnumerator CreateFlowAfterDelay()
        {
            yield return new WaitForSecondsRealtime(CREATE_DELAY_SECONDS);
            TutorialFlowManager.CreateIfNeeded();
        }

        private static bool IsTutorialScene(Scene scene)
        {
            return scene.IsValid() && scene.isLoaded && string.Equals(scene.name, TUTORIAL_SCENE_NAME, System.StringComparison.Ordinal);
        }

        #endregion
    }
}
