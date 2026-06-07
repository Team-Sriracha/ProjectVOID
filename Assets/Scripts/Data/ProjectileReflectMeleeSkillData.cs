using UnityEngine;

/// <summary>
/// 플레이어 전방 영역으로 들어오는 발사체를 반사하는 근접 스킬 데이터입니다.
/// </summary>
[CreateAssetMenu(fileName = "New Projectile Reflect Skill", menuName = "Project VOID/Skills/Projectile Reflect Skill Data")]
public class ProjectileReflectMeleeSkillData : MeleeSkillData, IProjectileReflectSkillData
{
    #region Constants

    private const int CURRENT_CONFIG_VERSION = 1;

    #endregion

    #region Serialized Fields

    [Header("Projectile Reflect")]
    [SerializeField] private ProjectileReflectConfig _reflect = new();

    [SerializeField, HideInInspector] private int _configVersion;

    [SerializeField, HideInInspector] private float _reflectDistance = 0.5f;
    [SerializeField, HideInInspector] private float _reflectWidth = 2f;
    [SerializeField, HideInInspector] private float _reflectHeight = 2f;
    [SerializeField, HideInInspector] private float _reflectForwardOffset = 0.85f;
    [SerializeField, HideInInspector] private float _reflectIncomingAngle = 140f;
    [SerializeField, HideInInspector] private LayerMask _reflectableLayers;
    [SerializeField, HideInInspector] private float _reflectDamageMultiplier = 1f;
    [SerializeField, HideInInspector] private float _reflectSpeedMultiplier = 1f;
    [SerializeField, HideInInspector] private float _reflectBallisticSpeedMultiplier = 1f;
    [SerializeField, HideInInspector] private float _reflectedMaxRange;
    [SerializeField, HideInInspector] private GameObject _reflectEffectPrefab;
    [SerializeField, HideInInspector] private AudioCue _reflectAudioCue;

    #endregion

    #region Properties

    /// <summary>
    /// 발사체 반사 설정을 반환합니다.
    /// </summary>
    public ProjectileReflectConfig Reflect => GetReflectConfig();

    /// <inheritdoc />
    public float ReflectDistance => Reflect.Distance;

    /// <inheritdoc />
    public float ReflectWidth => Reflect.Width;

    /// <inheritdoc />
    public float ReflectHeight => Reflect.Height;

    /// <inheritdoc />
    public float ReflectForwardOffset => Reflect.ForwardOffset;

    /// <inheritdoc />
    public float ReflectIncomingAngle => Reflect.IncomingAngle;

    /// <inheritdoc />
    public LayerMask ReflectableLayers => Reflect.ReflectableLayers;

    /// <inheritdoc />
    public float ReflectDamageMultiplier => Reflect.DamageMultiplier;

    /// <inheritdoc />
    public float ReflectSpeedMultiplier => Reflect.SpeedMultiplier;

    /// <inheritdoc />
    public float ReflectBallisticSpeedMultiplier => Reflect.BallisticSpeedMultiplier;

    /// <inheritdoc />
    public float ReflectedMaxRange => Reflect.MaxRange;

    /// <inheritdoc />
    public GameObject ReflectEffectPrefab => Reflect.EffectPrefab;

    /// <inheritdoc />
    public AudioCue ReflectAudioCue => Reflect.AudioCue;

    #endregion

    #region Unity Lifecycle

    private void OnEnable()
    {
        EnsureConfigMigrated();
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (EnsureConfigMigrated())
        {
            UnityEditor.EditorUtility.SetDirty(this);
        }
    }
#endif

    #endregion

    #region Config Accessors

    private ProjectileReflectConfig GetReflectConfig()
    {
        EnsureConfigMigrated();
        return _reflect;
    }

    #endregion

    #region Migration

    private bool EnsureConfigMigrated()
    {
        bool changed = EnsureConfigInstances();
        if (_configVersion >= CURRENT_CONFIG_VERSION)
        {
            return changed;
        }

        _reflect.CopyFromLegacy(
            _reflectDistance,
            _reflectWidth,
            _reflectHeight,
            _reflectForwardOffset,
            _reflectIncomingAngle,
            _reflectableLayers,
            _reflectDamageMultiplier,
            _reflectSpeedMultiplier,
            _reflectBallisticSpeedMultiplier,
            _reflectedMaxRange,
            _reflectEffectPrefab,
            _reflectAudioCue);

        _configVersion = CURRENT_CONFIG_VERSION;
        return true;
    }

    private bool EnsureConfigInstances()
    {
        if (_reflect != null)
        {
            return false;
        }

        _reflect = new ProjectileReflectConfig();
        return true;
    }

    #endregion
}
