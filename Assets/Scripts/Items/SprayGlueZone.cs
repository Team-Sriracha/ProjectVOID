using FishNet.Connection;
using UnityEngine;

/// <summary>
/// 서버 전용 점착 장판 로직입니다.
/// </summary>
public class SprayGlueZone : MonoBehaviour
{
    #region Constants

    private const float APPLY_INTERVAL = 0.1f;
    private const float SLOW_REFRESH_DURATION = 0.2f;

    #endregion

    #region Private Fields

    private NetworkedWeapon _ownerWeapon;
    private NetworkConnection _ownerConnection;
    private PlayerCombat _ownerCombat;
    private float _radius;
    private float _lifetimeEndTime;
    private float _slowMagnitude;
    private float _nextApplyTime;

    #endregion

    #region Public Methods

    public void Initialize(
        NetworkedWeapon ownerWeapon,
        NetworkConnection ownerConnection,
        PlayerCombat ownerCombat,
        float radius,
        float lifetime,
        float slowMagnitude)
    {
        _ownerWeapon = ownerWeapon;
        _ownerConnection = ownerConnection;
        _ownerCombat = ownerCombat;
        _radius = Mathf.Max(radius, 0.1f);
        _lifetimeEndTime = Time.time + Mathf.Max(lifetime, 0.1f);
        _slowMagnitude = Mathf.Clamp01(slowMagnitude);
        _nextApplyTime = 0f;
    }

    #endregion

    #region Unity Lifecycle

    private void Update()
    {
        if (!GameStateGate.CanProcessDeployables() ||
            Time.time >= _lifetimeEndTime ||
            ShouldDestroyByOwnerState())
        {
            Destroy(gameObject);
            return;
        }

        if (Time.time < _nextApplyTime)
        {
            return;
        }

        _nextApplyTime = Time.time + APPLY_INTERVAL;
        ApplySlowToTargets();
    }

    private void OnDestroy()
    {
        _ownerWeapon?.NotifySprayGlueZoneDestroyed(this);
    }

    #endregion

    #region Private Methods

    private bool ShouldDestroyByOwnerState()
    {
        if (_ownerWeapon == null || !_ownerWeapon.IsServerInitialized)
        {
            return true;
        }

        if (_ownerConnection == null || !_ownerConnection.IsActive || _ownerConnection.FirstObject == null)
        {
            return true;
        }

        if (_ownerCombat == null || !_ownerCombat.IsAlive)
        {
            return true;
        }

        return false;
    }

    private void ApplySlowToTargets()
    {
        Collider[] hits = Physics.OverlapSphere(
            transform.position,
            _radius,
            LayerMask.GetMask("Player", "Mob"),
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < hits.Length; i++)
        {
            Collider hitCollider = hits[i];
            if (hitCollider == null)
            {
                continue;
            }

            if (_ownerConnection != null &&
                _ownerConnection.FirstObject != null &&
                (hitCollider.transform == _ownerConnection.FirstObject.transform ||
                 hitCollider.transform.IsChildOf(_ownerConnection.FirstObject.transform)))
            {
                continue;
            }

            PlayerController playerController = hitCollider.GetComponentInParent<PlayerController>();
            if (playerController != null)
            {
                playerController.ApplySlowEffect(SLOW_REFRESH_DURATION, _slowMagnitude);
                continue;
            }

            MobAI mobAI = hitCollider.GetComponentInParent<MobAI>();
            if (mobAI != null)
            {
                mobAI.ApplySlowEffect(SLOW_REFRESH_DURATION, _slowMagnitude);
            }
        }
    }

    #endregion
}
