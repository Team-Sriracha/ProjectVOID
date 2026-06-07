using System;
using UnityEngine;

/// <summary>
/// 그래픽 품질 프리셋과 Unity Quality Level 인덱스 매핑을 인스펙터에서 관리합니다.
/// </summary>
[CreateAssetMenu(fileName = "GameQualityPresetConfig", menuName = "Project VOID/Settings/Quality Preset Config")]
public class GameQualityPresetConfig : ScriptableObject
{
    #region Serialized Fields

    [Header("PC 품질 레벨 인덱스")]
    [SerializeField] private QualityPresetIndexSet _pcPresetIndices = new(0, 1, 2, 3, 4);

    [Header("모바일 품질 레벨 인덱스")]
    [SerializeField] private QualityPresetIndexSet _mobilePresetIndices = new(5, 6, 7, 8, 9);

    #endregion

    #region Unity Lifecycle

    private void OnEnable()
    {
        GameSettingsApplier.SetQualityPresetConfig(this);
    }

    private void OnValidate()
    {
        int maxIndex = Mathf.Max(0, QualitySettings.names.Length - 1);
        _pcPresetIndices.Clamp(maxIndex);
        _mobilePresetIndices.Clamp(maxIndex);
    }

    #endregion

    #region Public Methods

    /// <summary>
    /// 현재 플랫폼 계열과 그래픽 프리셋에 대응되는 Unity Quality Level 인덱스를 반환합니다.
    /// </summary>
    /// <param name="preset">게임 설정에서 선택한 그래픽 품질 프리셋입니다.</param>
    /// <param name="isMobile">모바일 품질 레벨 매핑을 사용할지 여부입니다.</param>
    /// <param name="qualityLevelIndex">인스펙터에 할당된 Unity Quality Level 인덱스입니다.</param>
    /// <returns>유효한 품질 레벨 인덱스를 찾았으면 true입니다.</returns>
    public bool TryGetQualityLevelIndex(
        GameGraphicsQualityPreset preset,
        bool isMobile,
        out int qualityLevelIndex)
    {
        QualityPresetIndexSet presetIndices = isMobile ? _mobilePresetIndices : _pcPresetIndices;
        qualityLevelIndex = presetIndices.GetQualityLevelIndex(preset);

        return qualityLevelIndex >= 0 && qualityLevelIndex < QualitySettings.names.Length;
    }

    #endregion

    #region Nested Types

    /// <summary>
    /// 5단계 그래픽 프리셋별 Unity Quality Level 인덱스 묶음입니다.
    /// </summary>
    [Serializable]
    public sealed class QualityPresetIndexSet
    {
        #region Serialized Fields

        [SerializeField, Min(0)] private int _veryLow;
        [SerializeField, Min(0)] private int _low;
        [SerializeField, Min(0)] private int _medium;
        [SerializeField, Min(0)] private int _high;
        [SerializeField, Min(0)] private int _veryHigh;

        #endregion

        #region Constructors

        /// <summary>
        /// 품질 프리셋별 Unity Quality Level 인덱스 묶음을 생성합니다.
        /// </summary>
        public QualityPresetIndexSet(
            int veryLow,
            int low,
            int medium,
            int high,
            int veryHigh)
        {
            _veryLow = veryLow;
            _low = low;
            _medium = medium;
            _high = high;
            _veryHigh = veryHigh;
        }

        #endregion

        #region Public Methods

        /// <summary>
        /// 그래픽 프리셋에 대응되는 Unity Quality Level 인덱스를 반환합니다.
        /// </summary>
        public int GetQualityLevelIndex(GameGraphicsQualityPreset preset)
        {
            return preset switch
            {
                GameGraphicsQualityPreset.VeryLow => _veryLow,
                GameGraphicsQualityPreset.Low => _low,
                GameGraphicsQualityPreset.Medium => _medium,
                GameGraphicsQualityPreset.High => _high,
                GameGraphicsQualityPreset.VeryHigh => _veryHigh,
                _ => _medium
            };
        }

        /// <summary>
        /// 모든 품질 레벨 인덱스를 유효 범위 안으로 보정합니다.
        /// </summary>
        public void Clamp(int maxIndex)
        {
            _veryLow = Mathf.Clamp(_veryLow, 0, maxIndex);
            _low = Mathf.Clamp(_low, 0, maxIndex);
            _medium = Mathf.Clamp(_medium, 0, maxIndex);
            _high = Mathf.Clamp(_high, 0, maxIndex);
            _veryHigh = Mathf.Clamp(_veryHigh, 0, maxIndex);
        }

        #endregion
    }

    #endregion
}
