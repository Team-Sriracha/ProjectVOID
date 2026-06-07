using UnityEngine;

namespace ProjectVoid.Bots
{
    /// <summary>
    /// 봇의 반응 속도, 조준 오차, 공격성 등 난이도별 성향을 정의합니다.
    /// </summary>
    [CreateAssetMenu(fileName = "NewBotDifficultyProfile", menuName = "Project VOID/Bots/Difficulty Profile")]
    public class BotDifficultyProfile : ScriptableObject
    {
        #region Serialized Fields

        [Header("반응")]
        [SerializeField] [Min(0f)] private float _reactionDelaySeconds = 0.2f;
        [SerializeField] [Range(0f, 1f)] private float _decisionNoise = 0.1f;

        [Header("조준")]
        [SerializeField] [Range(0f, 30f)] private float _aimErrorDegrees = 6f;
        [SerializeField] [Range(0f, 1f)] private float _fireConfidenceThreshold = 0.55f;

        [Header("이동")]
        [SerializeField] [Range(0f, 1f)] private float _strafePreference = 0.6f;
        [SerializeField] [Range(0f, 1f)] private float _dashPreference = 0.35f;

        [Header("전술")]
        [SerializeField] [Range(0f, 1f)] private float _aggression = 0.55f;
        [SerializeField] [Range(0f, 1f)] private float _lootGreed = 0.5f;
        [SerializeField] [Range(0f, 1f)] private float _survivalBias = 0.5f;

        #endregion

        #region Properties

        public float ReactionDelaySeconds => Mathf.Max(0f, _reactionDelaySeconds);
        public float DecisionNoise => Mathf.Clamp01(_decisionNoise);
        public float AimErrorDegrees => Mathf.Clamp(_aimErrorDegrees, 0f, 30f);
        public float FireConfidenceThreshold => Mathf.Clamp01(_fireConfidenceThreshold);
        public float StrafePreference => Mathf.Clamp01(_strafePreference);
        public float DashPreference => Mathf.Clamp01(_dashPreference);
        public float Aggression => Mathf.Clamp01(_aggression);
        public float LootGreed => Mathf.Clamp01(_lootGreed);
        public float SurvivalBias => Mathf.Clamp01(_survivalBias);

        #endregion
    }
}
