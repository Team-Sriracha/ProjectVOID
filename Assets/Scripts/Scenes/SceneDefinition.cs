using System;
using FishNet.Managing.Scened;
using ProjectVoid.UI.Loading;
using UnityEngine.SceneManagement;

namespace ProjectVoid.SceneManagement
{
    /// <summary>
    /// 씬/화면 라우트의 이름, 전환 방식, 로딩 정책을 정의합니다.
    /// </summary>
    [Serializable]
    public sealed class SceneDefinition
    {
        #region Properties

        /// <summary>
        /// 라우트 식별자입니다.
        /// </summary>
        public SceneRouteId RouteId { get; }

        /// <summary>
        /// Unity 씬 이름입니다.
        /// </summary>
        public string SceneName { get; }

        /// <summary>
        /// 라우트 전환 방식입니다.
        /// </summary>
        public SceneRouteKind Kind { get; }

        /// <summary>
        /// 일반 Unity 씬 로딩 모드입니다.
        /// </summary>
        public LoadSceneMode LocalLoadMode { get; }

        /// <summary>
        /// FishNet 씬 교체 옵션입니다.
        /// </summary>
        public ReplaceOption NetworkReplaceOption { get; }

        /// <summary>
        /// 기본 로딩 화면 프리셋입니다.
        /// </summary>
        public LoadingPreset LoadingPreset { get; }

        /// <summary>
        /// 인증이 필요한 라우트인지 여부입니다.
        /// </summary>
        public bool RequiresAuthentication { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// 씬 정의를 생성합니다.
        /// </summary>
        public SceneDefinition(
            SceneRouteId routeId,
            string sceneName,
            SceneRouteKind kind,
            LoadSceneMode localLoadMode,
            ReplaceOption networkReplaceOption,
            LoadingPreset loadingPreset,
            bool requiresAuthentication)
        {
            RouteId = routeId;
            SceneName = sceneName ?? string.Empty;
            Kind = kind;
            LocalLoadMode = localLoadMode;
            NetworkReplaceOption = networkReplaceOption;
            LoadingPreset = loadingPreset;
            RequiresAuthentication = requiresAuthentication;
        }

        #endregion
    }
}
