namespace ProjectVoid.UI.Loading
{
    /// <summary>
    /// 로딩 단계가 전체 진행률과 문구를 보고하는 인터페이스입니다.
    /// </summary>
    public interface ILoadingProgress
    {
        /// <summary>
        /// 정규화된 진행률을 보고합니다.
        /// </summary>
        void Report(float progress, string message = null, string tip = null);
    }
}
