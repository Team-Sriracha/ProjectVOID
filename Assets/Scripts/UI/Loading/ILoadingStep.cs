using System.Threading;
using System.Threading.Tasks;

namespace ProjectVoid.UI.Loading
{
    /// <summary>
    /// 가중치 기반 로딩 파이프라인의 단일 단계를 나타냅니다.
    /// </summary>
    public interface ILoadingStep
    {
        /// <summary>
        /// 단계 이름입니다.
        /// </summary>
        string StepName { get; }

        /// <summary>
        /// 전체 진행률에서 차지하는 가중치입니다.
        /// </summary>
        float Weight { get; }

        /// <summary>
        /// 단계를 실행합니다.
        /// </summary>
        Task ExecuteAsync(ILoadingProgress progress, CancellationToken cancellationToken);
    }
}
