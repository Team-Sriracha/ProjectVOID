using ProjectVoid.UI.Loading;

namespace ProjectVoid.SceneManagement
{
    /// <summary>
    /// 씬 전환 요청의 선택 옵션입니다.
    /// </summary>
    public struct SceneTransitionOptions
    {
        #region Properties

        /// <summary>
        /// 로딩 화면 표시 정보를 반환합니다.
        /// </summary>
        public LoadingPresentation Presentation { get; }

        /// <summary>
        /// 라우트 정의와 무관하게 로컬 Unity 씬 로드를 강제할지 여부입니다.
        /// </summary>
        public bool ForceLocalLoad { get; }

        /// <summary>
        /// 전환 완료 후 로딩 화면을 숨길지 여부입니다.
        /// </summary>
        public bool HideOnComplete { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// 씬 전환 옵션을 생성합니다.
        /// </summary>
        public SceneTransitionOptions(LoadingPresentation presentation, bool forceLocalLoad = false, bool hideOnComplete = true)
        {
            Presentation = presentation;
            ForceLocalLoad = forceLocalLoad;
            HideOnComplete = hideOnComplete;
        }

        #endregion

        #region Static Properties

        /// <summary>
        /// 기본 씬 전환 옵션입니다.
        /// </summary>
        public static SceneTransitionOptions Default => new SceneTransitionOptions(
            LoadingPresentation.ForSceneTransition("화면 전환 중..."),
            false,
            true);

        /// <summary>
        /// 연습 모드용 로컬 GamePlay 로드 옵션입니다.
        /// </summary>
        public static SceneTransitionOptions PracticeLocal => new SceneTransitionOptions(
            LoadingPresentation.ForGameTransition("연습장 로딩 중..."),
            true,
            true);

        #endregion
    }
}
