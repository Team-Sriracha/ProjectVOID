using System.Threading;
using System.Threading.Tasks;
using ProjectVoid.UI.Loading;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectVoid.SceneManagement
{
    /// <summary>
    /// 일반 Unity 씬 전환을 수행하는 드라이버입니다.
    /// </summary>
    public sealed class LocalSceneTransitionDriver
    {
        #region Public Methods

        /// <summary>
        /// 지정된 씬을 비동기로 로드합니다.
        /// </summary>
        public async Task<bool> LoadAsync(SceneDefinition definition, ILoadingProgress progress, CancellationToken cancellationToken)
        {
            if (definition == null || string.IsNullOrWhiteSpace(definition.SceneName))
            {
                Debug.LogError("[LocalSceneTransitionDriver] 씬 정의가 유효하지 않습니다.");
                return false;
            }

            if (!Application.CanStreamedLevelBeLoaded(definition.SceneName))
            {
                Debug.LogError($"[LocalSceneTransitionDriver] 씬을 Build Settings에서 찾을 수 없습니다. Scene={definition.SceneName}");
                return false;
            }

            AsyncOperation operation = SceneManager.LoadSceneAsync(definition.SceneName, definition.LocalLoadMode);
            if (operation == null)
            {
                Debug.LogError($"[LocalSceneTransitionDriver] 씬 로드를 시작하지 못했습니다. Scene={definition.SceneName}");
                return false;
            }

            while (!operation.isDone)
            {
                cancellationToken.ThrowIfCancellationRequested();
                float normalizedProgress = Mathf.Clamp01(operation.progress / 0.9f);
                progress?.Report(normalizedProgress, $"{definition.SceneName} 로딩 중...");
                await Task.Yield();
            }

            progress?.Report(1f, "화면 준비 완료");
            return true;
        }

        #endregion
    }
}
