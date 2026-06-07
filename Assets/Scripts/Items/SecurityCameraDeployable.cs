using FishNet.Connection;
using UnityEngine;

/// <summary>
/// 서버에만 존재하는 보안 카메라 피격 판정체입니다.
/// 클라이언트 시각 오브젝트는 NetworkedWeapon의 RPC로 생성/제거됩니다.
/// </summary>
public class SecurityCameraDeployable : MonoBehaviour, IDamageable
{
    #region Private Fields

    private NetworkedWeapon _ownerWeapon;
    private PlayerCombat _ownerCombat;
    private VisionSource _visionSource;
    private int _cameraId;
    private int _ownerTeamMask;
    private float _health;
    private float _expireTime;
    private bool _hasLifetime;
    private bool _isDestroyed;

    #endregion

    #region Properties

    /// <summary>
    /// 보안 카메라가 아직 피격 가능한 상태인지 반환합니다.
    /// </summary>
    public bool IsAlive => !_isDestroyed && _health > 0f;

    /// <summary>
    /// 클라이언트 뷰 동기화에 사용하는 고유 ID입니다.
    /// </summary>
    public int CameraId => _cameraId;

    #endregion

    #region Unity Lifecycle

    private void Update()
    {
        if (_isDestroyed)
        {
            return;
        }

        if (!GameStateGate.CanProcessDeployables() ||
            (_hasLifetime && Time.time >= _expireTime))
        {
            DestroyCamera();
            return;
        }

        if (_ownerCombat != null && !_ownerCombat.IsAlive)
        {
            DestroyCamera();
        }
    }

    private void OnDestroy()
    {
        NotifyDestroyed();
    }

    #endregion

    #region Initialization

    /// <summary>
    /// 보안 카메라 서버 판정체를 초기화합니다.
    /// </summary>
    public void Initialize(
        NetworkedWeapon ownerWeapon,
        NetworkConnection ownerConnection,
        PlayerCombat ownerCombat,
        int cameraId,
        int ownerTeamMask,
        float visionRange,
        float visionAngle,
        LayerMask obstacleLayers,
        float health,
        float lifetime)
    {
        _ownerWeapon = ownerWeapon;
        _ownerCombat = ownerCombat;
        _cameraId = cameraId;
        _ownerTeamMask = VisionTeamUtility.NormalizeTeamMask(ownerTeamMask);
        _health = Mathf.Max(health, 1f);
        _hasLifetime = lifetime > 0f;
        _expireTime = _hasLifetime ? Time.time + lifetime : 0f;
        _isDestroyed = false;
        ConfigureVisionSource(visionRange, visionAngle, obstacleLayers);
    }

    #endregion

    #region IDamageable

    /// <summary>
    /// 총알이나 폭발에 의해 보안 카메라가 데미지를 받습니다.
    /// </summary>
    /// <param name="damage">적용할 피해량입니다.</param>
    /// <param name="attacker">공격자 연결입니다.</param>
    /// <param name="hitPosition">피격 위치입니다.</param>
    /// <param name="reactionData">데미지와 함께 재생할 피격 반응 수치입니다.</param>
    public void TakeDamage(
        float damage,
        NetworkConnection attacker,
        Vector3 hitPosition = default,
        DamageReactionData reactionData = default)
    {
        if (!GameStateGate.CanProcessCombat() || !IsAlive || damage <= 0f)
        {
            return;
        }

        // 같은 팀이 실수로 자기 팀 카메라를 즉시 부수는 상황을 방지하고, 적 사격으로만 파괴되게 합니다.
        if (attacker != null && VisionTeamUtility.GetTeamMaskForConnection(attacker) == _ownerTeamMask)
        {
            return;
        }

        _health -= damage;
        if (_health <= 0f)
        {
            DestroyCamera();
        }
    }

    #endregion

    #region Public Methods

    /// <summary>
    /// 같은 소유자가 새 보안 카메라를 설치할 때 기존 카메라를 제거합니다.
    /// </summary>
    public void DestroyByOwnerReplacement()
    {
        DestroyCamera();
    }

    #endregion

    #region Helper Methods

    private void DestroyCamera()
    {
        if (_isDestroyed)
        {
            return;
        }

        _isDestroyed = true;
        NotifyDestroyed();
        Destroy(gameObject);
    }

    private void NotifyDestroyed()
    {
        if (_ownerWeapon == null || _cameraId == 0)
        {
            return;
        }

        NetworkedWeapon ownerWeapon = _ownerWeapon;
        _ownerWeapon = null;
        ownerWeapon.NotifySecurityCameraDestroyed(_cameraId, transform.position);
    }

    private void ConfigureVisionSource(float visionRange, float visionAngle, LayerMask obstacleLayers)
    {
        if (_visionSource == null)
        {
            _visionSource = GetComponent<VisionSource>();
            if (_visionSource == null)
            {
                _visionSource = gameObject.AddComponent<VisionSource>();
            }
        }

        _visionSource.SetRegistrationScope(VisionSourceRegistrationScope.ServerOnly);
        _visionSource.Configure(
            VisionSourceType.SecurityCamera,
            VisionSourceShape.Cone,
            visionRange,
            visionAngle,
            _ownerTeamMask,
            obstacleLayers,
            0.9f,
            3f,
            transform.forward);
        _visionSource.SetActive(true);
    }

    #endregion
}
