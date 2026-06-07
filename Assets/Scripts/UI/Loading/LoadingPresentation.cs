using System;
using UnityEngine;

namespace ProjectVoid.UI.Loading
{
    /// <summary>
    /// 로딩 화면 표시 정책과 문구를 담는 값 객체입니다.
    /// </summary>
    [Serializable]
    public struct LoadingPresentation
    {
        #region Serialized Fields

        [SerializeField] private string _message;
        [SerializeField] private string _tip;
        [SerializeField] private float _delayBeforeShowSeconds;
        [SerializeField] private float _minimumVisibleSeconds;
        [SerializeField] private bool _blockInput;
        [SerializeField] private bool _showImmediately;

        #endregion

        #region Properties

        /// <summary>
        /// 로딩 주 메시지입니다.
        /// </summary>
        public string Message => _message;

        /// <summary>
        /// 보조 팁 메시지입니다.
        /// </summary>
        public string Tip => _tip;

        /// <summary>
        /// 로딩 화면 표시 전 대기 시간입니다.
        /// </summary>
        public float DelayBeforeShowSeconds => Mathf.Max(0f, _delayBeforeShowSeconds);

        /// <summary>
        /// 로딩 화면 최소 표시 시간입니다.
        /// </summary>
        public float MinimumVisibleSeconds => Mathf.Max(0f, _minimumVisibleSeconds);

        /// <summary>
        /// 로딩 중 입력 차단 여부입니다.
        /// </summary>
        public bool BlockInput => _blockInput;

        /// <summary>
        /// 지연 없이 즉시 표시할지 여부입니다.
        /// </summary>
        public bool ShowImmediately => _showImmediately;

        #endregion

        #region Constructors

        /// <summary>
        /// 로딩 표시 정보를 생성합니다.
        /// </summary>
        public LoadingPresentation(
            string message,
            string tip = "",
            float delayBeforeShowSeconds = 0.2f,
            float minimumVisibleSeconds = 0.5f,
            bool blockInput = true,
            bool showImmediately = false)
        {
            _message = string.IsNullOrWhiteSpace(message) ? "로딩 중..." : message;
            _tip = tip ?? string.Empty;
            _delayBeforeShowSeconds = delayBeforeShowSeconds;
            _minimumVisibleSeconds = minimumVisibleSeconds;
            _blockInput = blockInput;
            _showImmediately = showImmediately;
        }

        #endregion

        #region Factory Methods

        /// <summary>
        /// 일반 메뉴/데이터 작업용 로딩 표시 정보를 생성합니다.
        /// </summary>
        public static LoadingPresentation ForOperation(string message, string tip = "")
        {
            return new LoadingPresentation(message, tip, 0.2f, 0.5f, true, false);
        }

        /// <summary>
        /// 전체 씬 전환용 로딩 표시 정보를 생성합니다.
        /// </summary>
        public static LoadingPresentation ForSceneTransition(string message, string tip = "")
        {
            return new LoadingPresentation(message, tip, 0f, 0.6f, true, true);
        }

        /// <summary>
        /// 온라인 게임 진입용 로딩 표시 정보를 생성합니다.
        /// </summary>
        public static LoadingPresentation ForGameTransition(string message = "게임 로딩 중...", string tip = "")
        {
            return new LoadingPresentation(message, tip, 0f, 0.8f, true, true);
        }

        #endregion
    }
}
