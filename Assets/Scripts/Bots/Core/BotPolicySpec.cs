using UnityEngine;

namespace ProjectVoid.Bots
{
    /// <summary>
    /// ML 정책의 관측/행동 스펙 버전을 관리합니다.
    /// </summary>
    [CreateAssetMenu(fileName = "NewBotPolicySpec", menuName = "Project VOID/Bots/Policy Spec")]
    public class BotPolicySpec : ScriptableObject
    {
        #region Constants

        public const int DEFAULT_CONTINUOUS_ACTION_COUNT = 4;
        public const int DEFAULT_DISCRETE_BRANCH_COUNT = 4;
        public const int CURRENT_ITEM_FEATURE_VERSION = 1;

        #endregion

        #region Serialized Fields

        [Header("정책 식별")]
        [SerializeField] private string _policyName = "BotCombatPolicy";
        [SerializeField] [Min(1)] private int _policyVersion = 1;

        [Header("관측/행동 스펙")]
        [SerializeField] [Min(1)] private int _observationVersion = 1;
        [SerializeField] [Min(1)] private int _itemFeatureVersion = CURRENT_ITEM_FEATURE_VERSION;
        [SerializeField] [Min(1)] private int _continuousActionCount = DEFAULT_CONTINUOUS_ACTION_COUNT;
        [SerializeField] [Min(1)] private int _discreteBranchCount = DEFAULT_DISCRETE_BRANCH_COUNT;

        #endregion

        #region Properties

        public string PolicyName => string.IsNullOrWhiteSpace(_policyName) ? "BotCombatPolicy" : _policyName.Trim();
        public int PolicyVersion => Mathf.Max(1, _policyVersion);
        public int ObservationVersion => Mathf.Max(1, _observationVersion);
        public int ItemFeatureVersion => Mathf.Max(1, _itemFeatureVersion);
        public int ContinuousActionCount => Mathf.Max(1, _continuousActionCount);
        public int DiscreteBranchCount => Mathf.Max(1, _discreteBranchCount);

        #endregion

        #region Public Methods

        /// <summary>
        /// 현재 런타임이 이 정책 스펙과 호환되는지 확인합니다.
        /// </summary>
        public bool IsCompatibleWithRuntime()
        {
            return ContinuousActionCount == DEFAULT_CONTINUOUS_ACTION_COUNT &&
                   DiscreteBranchCount == DEFAULT_DISCRETE_BRANCH_COUNT &&
                   ItemFeatureVersion == CURRENT_ITEM_FEATURE_VERSION;
        }

        #endregion
    }
}
