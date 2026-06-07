using UnityEngine;

/// <summary>
/// 런타임 UI 크기 조절 시 원래 스케일을 보존하는 대상 컴포넌트입니다.
/// </summary>
public sealed class GameSettingsUiScaleTarget : MonoBehaviour
{
    #region Private Fields

    private Vector3 _defaultScale = Vector3.one;
    private bool _isInitialized;

    #endregion

    #region Public Methods

    /// <summary>
    /// 기본 스케일 기준으로 UI 크기 배율을 적용합니다.
    /// </summary>
    public void ApplyScale(float scale)
    {
        if (!_isInitialized)
        {
            _defaultScale = transform.localScale;
            _isInitialized = true;
        }

        transform.localScale = _defaultScale * Mathf.Max(0.01f, scale);
    }

    #endregion
}
