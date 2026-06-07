namespace ProjectVoid.Bots.Items
{
    /// <summary>
    /// 아이템 평가 결과입니다.
    /// </summary>
    public readonly struct BotItemEvaluationResult
    {
        #region Properties

        public BotItemFeature Feature { get; }
        public float Score { get; }
        public bool ShouldPickup => Score > 0.05f;

        #endregion

        #region Constructors

        public BotItemEvaluationResult(BotItemFeature feature, float score)
        {
            Feature = feature;
            Score = UnityEngine.Mathf.Clamp01(score);
        }

        #endregion
    }
}
