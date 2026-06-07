using FishNet.Connection;
using UnityEngine;

/// <summary>
/// 카드 화상 피해를 서버에서 처리하는 런타임 컴포넌트입니다.
/// </summary>
public class CardBurnRuntime : MonoBehaviour
{
    #region Private Fields

    private IDamageable _target;
    private NetworkConnection _attacker;
    private float _tickDamage;
    private float _endTime;
    private float _nextTickTime;
    private float _tickInterval;

    #endregion

    #region Unity Lifecycle

    private void Update()
    {
        if (_target == null || !_target.IsAlive)
        {
            Destroy(this);
            return;
        }

        if (Time.time >= _endTime)
        {
            Destroy(this);
            return;
        }

        if (Time.time < _nextTickTime)
        {
            return;
        }

        _nextTickTime = Time.time + _tickInterval;
        Vector3 hitPosition = transform.position + Vector3.up;
        _target.TakeDamage(_tickDamage, _attacker, hitPosition, DamageReactionData.None);
    }

    #endregion

    #region Public Methods

    public static void Apply(IDamageable target, NetworkConnection attacker, float tickDamage, float duration, float tickInterval)
    {
        Component component = target as Component;
        if (component == null || tickDamage <= 0f || duration <= 0f)
        {
            return;
        }

        CardBurnRuntime runtime = component.GetComponentInParent<CardBurnRuntime>();
        if (runtime == null)
        {
            runtime = component.gameObject.AddComponent<CardBurnRuntime>();
        }

        runtime.Initialize(target, attacker, tickDamage, duration, tickInterval);

        StatusEffectController statusController = component.GetComponentInParent<StatusEffectController>();
        statusController?.ApplyStatusEffect(StatusEffectType.Burn, duration, tickDamage);
    }

    #endregion

    #region Private Methods

    private void Initialize(IDamageable target, NetworkConnection attacker, float tickDamage, float duration, float tickInterval)
    {
        _target = target;
        _attacker = attacker;
        _tickDamage = Mathf.Max(0f, tickDamage);
        _tickInterval = Mathf.Max(0.1f, tickInterval);
        _endTime = Time.time + Mathf.Max(0.1f, duration);
        _nextTickTime = Time.time + _tickInterval;
    }

    #endregion
}
