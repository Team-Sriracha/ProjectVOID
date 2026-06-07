using UnityEngine;

namespace ProjectVoid.UI.Loading
{
    /// <summary>
    /// 단계별 진행률을 전체 가중 진행률로 변환합니다.
    /// </summary>
    public sealed class WeightedLoadingProgress : ILoadingProgress
    {
        #region Private Fields

        private readonly ILoadingProgress _target;
        private readonly float _startProgress;
        private readonly float _weight;
        private float _lastProgress;

        #endregion

        #region Constructors

        /// <summary>
        /// 가중 진행률 변환기를 생성합니다.
        /// </summary>
        public WeightedLoadingProgress(ILoadingProgress target, float startProgress, float weight)
        {
            _target = target;
            _startProgress = Mathf.Clamp01(startProgress);
            _weight = Mathf.Clamp01(weight);
            _lastProgress = _startProgress;
        }

        #endregion

        #region ILoadingProgress

        /// <summary>
        /// 단계 진행률을 전체 진행률로 변환하여 보고합니다.
        /// </summary>
        public void Report(float progress, string message = null, string tip = null)
        {
            float weightedProgress = _startProgress + Mathf.Clamp01(progress) * _weight;
            weightedProgress = Mathf.Max(_lastProgress, Mathf.Clamp01(weightedProgress));
            _lastProgress = weightedProgress;
            _target?.Report(weightedProgress, message, tip);
        }

        #endregion
    }
}
