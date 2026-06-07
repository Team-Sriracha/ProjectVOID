using UnityEngine;

/// <summary>
/// 무기의 발사 모드를 정의합니다.
/// </summary>
public enum FireMode
{
    SemiAuto,
    FullAuto
}

/// <summary>
/// 모든 무기 데이터가 공유하는 공통 설정입니다.
/// 구체적인 총기/근접 무기 설정은 하위 데이터의 config가 담당합니다.
/// </summary>
public abstract class WeaponData : ItemData
{
    #region Constants

    private const int CURRENT_WEAPON_CONFIG_VERSION = 1;

    #endregion

    #region Serialized Fields

    [Header("Combat")]
    [SerializeField] private WeaponCombatConfig _combat = new();

    [Header("Presentation")]
    [SerializeField] private WeaponPresentationConfig _presentation = new();

    [SerializeField, HideInInspector] private int _weaponConfigVersion;
    [SerializeField, HideInInspector] private Sprite _killLogIcon;
    [SerializeField, HideInInspector] private float _damage = 10f;
    [SerializeField, HideInInspector] private float _range = 10f;
    [SerializeField, HideInInspector] private float _attackDelay = 0.5f;
    [SerializeField, HideInInspector] private FireMode _fireMode = FireMode.SemiAuto;
    [SerializeField, HideInInspector] private AnimatorOverrideController _overrideController;
    [SerializeField, HideInInspector] private AudioCue _equipAudioCue;

    #endregion

    #region Properties

    /// <summary>
    /// 아이템 타입을 반환합니다.
    /// </summary>
    public override global::ItemType ItemType => global::ItemType.Weapon;

    /// <summary>
    /// 무기 이름을 반환합니다.
    /// </summary>
    public string WeaponName => ItemName;

    /// <summary>
    /// 공통 전투 설정을 반환합니다.
    /// </summary>
    public WeaponCombatConfig Combat => _combat;

    /// <summary>
    /// 공통 표현 설정을 반환합니다.
    /// </summary>
    public WeaponPresentationConfig Presentation => _presentation;

    /// <summary>
    /// 킬로그에 표시될 무기 아이콘을 반환합니다.
    /// </summary>
    public Sprite KillLogIcon => Presentation.KillLogIcon;

    /// <summary>
    /// 무기의 1회 공격 데미지를 반환합니다.
    /// </summary>
    public float Damage => Combat.Damage;

    /// <summary>
    /// 무기의 총 데미지를 반환합니다.
    /// 기본적으로 Damage를 반환하며, 다발 총기는 하위 데이터에서 발사체 수를 반영합니다.
    /// </summary>
    public virtual float TotalDamage => Damage;

    /// <summary>
    /// 무기의 사거리를 반환합니다.
    /// </summary>
    public float Range => Combat.Range;

    /// <summary>
    /// 공격 후 다음 공격까지의 대기 시간을 반환합니다.
    /// </summary>
    public float AttackDelay => Combat.AttackDelay;

    /// <summary>
    /// 무기의 발사 모드를 반환합니다.
    /// </summary>
    public virtual FireMode FireMode => FireMode.SemiAuto;

    /// <summary>
    /// 무기 전용 애니메이션 오버라이드 컨트롤러를 반환합니다.
    /// </summary>
    public AnimatorOverrideController OverrideController => Presentation.OverrideController;

    /// <summary>
    /// 무기 장착 사운드를 반환합니다.
    /// </summary>
    public AudioCue EquipAudioCue => Presentation.EquipAudioCue;

    /// <summary>
    /// 이전 WeaponData 단일 필드에 저장된 발사 모드를 반환합니다.
    /// </summary>
    protected FireMode LegacyFireMode => _fireMode;

    #endregion

    #region Unity Lifecycle

    protected virtual void OnEnable()
    {
        EnsureWeaponConfigMigrated();
    }

#if UNITY_EDITOR
    protected virtual void OnValidate()
    {
        if (EnsureWeaponConfigMigrated())
        {
            UnityEditor.EditorUtility.SetDirty(this);
        }
    }
#endif

    #endregion

    #region Migration

    /// <summary>
    /// 이전 단일 필드 기반 무기 설정을 config 구조로 복사합니다.
    /// </summary>
    /// <returns>마이그레이션이 수행되었으면 true를 반환합니다.</returns>
    protected bool EnsureWeaponConfigMigrated()
    {
        if (_weaponConfigVersion >= CURRENT_WEAPON_CONFIG_VERSION)
        {
            return false;
        }

        _combat ??= new WeaponCombatConfig();
        _presentation ??= new WeaponPresentationConfig();
        _combat.CopyFromLegacy(_damage, _range, _attackDelay);
        _presentation.CopyFromLegacy(_killLogIcon, _overrideController, _equipAudioCue);
        _weaponConfigVersion = CURRENT_WEAPON_CONFIG_VERSION;
        return true;
    }

    #endregion
}
