using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace ProjectVoid.UI.Loading
{
    /// <summary>
    /// 여러 로딩 단계를 가중치 기반으로 순차 실행합니다.
    /// </summary>
    public sealed class LoadingPipelineRunner
    {
        #region Public Methods

        /// <summary>
        /// 지정된 단계들을 순차 실행합니다.
        /// </summary>
        public async Task RunAsync(IReadOnlyList<ILoadingStep> steps, ILoadingProgress progress, CancellationToken cancellationToken)
        {
            if (steps == null || steps.Count == 0)
            {
                progress?.Report(1f);
                return;
            }

            float totalWeight = 0f;
            for (int i = 0; i < steps.Count; i++)
            {
                totalWeight += Mathf.Max(0f, steps[i].Weight);
            }

            if (totalWeight <= 0f)
            {
                totalWeight = steps.Count;
            }

            float accumulated = 0f;
            for (int i = 0; i < steps.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                ILoadingStep step = steps[i];
                float normalizedWeight = Mathf.Max(0f, step.Weight) / totalWeight;
                if (normalizedWeight <= 0f)
                {
                    normalizedWeight = 1f / steps.Count;
                }

                WeightedLoadingProgress weightedProgress = new WeightedLoadingProgress(progress, accumulated, normalizedWeight);
                weightedProgress.Report(0f, step.StepName);
                await step.ExecuteAsync(weightedProgress, cancellationToken);
                weightedProgress.Report(1f, step.StepName);
                accumulated = Mathf.Clamp01(accumulated + normalizedWeight);
            }

            progress?.Report(1f);
        }

        #endregion
    }
}
