using FishNet;
using FishNet.Managing.Scened;
using ProjectVoid.UI.Loading;
using UnityEngine;

namespace ProjectVoid.SceneManagement
{
    /// <summary>
    /// FishNet 네트워크 씬 전환을 시작하는 드라이버입니다.
    /// </summary>
    public sealed class NetworkSceneTransitionDriver
    {
        #region Public Methods

        /// <summary>
        /// 서버에서 전역 네트워크 씬 로드를 시작합니다.
        /// </summary>
        public bool LoadGlobal(SceneDefinition definition, ILoadingProgress progress = null)
        {
            if (definition == null || string.IsNullOrWhiteSpace(definition.SceneName))
            {
                Debug.LogError("[NetworkSceneTransitionDriver] 씬 정의가 유효하지 않습니다.");
                return false;
            }

            if (InstanceFinder.SceneManager == null)
            {
                Debug.LogError("[NetworkSceneTransitionDriver] FishNet SceneManager를 찾을 수 없습니다.");
                return false;
            }

            SceneLoadData sceneLoadData = new SceneLoadData(definition.SceneName)
            {
                ReplaceScenes = definition.NetworkReplaceOption
            };

            string message = definition.LoadingPreset == LoadingPreset.GamePlay
                ? "게임 씬 로딩 요청 중..."
                : $"{definition.SceneName} 씬 로딩 요청 중...";
            progress?.Report(0f, message);
            InstanceFinder.SceneManager.LoadGlobalScenes(sceneLoadData);
            return true;
        }

        #endregion
    }
}
