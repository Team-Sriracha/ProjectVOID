using UnityEngine;

/// <summary>
/// Animator가 부착된 GameObject(Armature 등)에 부착되어 AnimationEvent를
/// 부모의 PlayerAnimationController로 forward 합니다.
///
/// Unity의 AnimationEvent는 Animator의 GameObject에 있는 MonoBehaviour만 호출하므로,
/// Animator가 자식 GameObject에 있고 PlayerAnimationController가 root에 있을 때
/// 이 Relay가 없으면 OnMeleeHit/OnMeleeSkillHit 등 이벤트가 무시됩니다.
/// </summary>
public class PlayerAnimationEventRelay : MonoBehaviour
{
    #region Private Fields

    private PlayerAnimationController _target;

    #endregion

    #region Public API

    /// <summary>
    /// PlayerAnimationController가 동적으로 부착할 때 직접 target을 주입합니다.
    /// </summary>
    public void Initialize(PlayerAnimationController target)
    {
        _target = target;
    }

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        if (_target == null)
        {
            _target = GetComponentInParent<PlayerAnimationController>();
        }
    }

    #endregion

    #region Animation Event Forwarders

    public void OnMeleeHit() => _target?.OnMeleeHit();
    public void OnUsableUseCommit() => _target?.OnUsableUseCommit();
    public void OnMeleeSkillMoveStart() => _target?.OnMeleeSkillMoveStart();
    public void OnMeleeSkillHit() => _target?.OnMeleeSkillHit();
    public void OnMeleeSkillEnd() => _target?.OnMeleeSkillEnd();
    public void OnUsableUseEnd() => _target?.OnUsableUseEnd();

    #endregion
}
