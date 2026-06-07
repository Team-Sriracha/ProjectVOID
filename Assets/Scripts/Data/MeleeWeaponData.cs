using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// 근거리 무기 데이터를 정의합니다.
/// </summary>
[CreateAssetMenu(fileName = "New Melee Weapon", menuName = "Project VOID/Weapons/Melee Weapon Data")]
public class MeleeWeaponData : WeaponData
{
    #region Constants

    private const int CURRENT_MELEE_CONFIG_VERSION = 1;

    #endregion

    #region Serialized Fields

    [Header("Attack")]
    [SerializeField] private MeleeAttackConfig _attack = new();

    [Header("FOV")]
    [SerializeField] private MeleeFovConfig _fov = new();

    [Header("Feedback")]
    [SerializeField] private MeleeFeedbackConfig _feedback = new();

    [Header("Animation")]
    [SerializeField] private MeleeWeaponAnimationConfig _animation = new();

    [Header("Skill")]
    [SerializeField] private MeleeSkillSlotConfig _skill = new();

    [SerializeField, HideInInspector] private int _meleeConfigVersion;
    [SerializeField, HideInInspector] private float _attackAngle = 90f;
    [SerializeField, HideInInspector] private LayerMask _hitLayers;
    [SerializeField, HideInInspector] private float _circularFOVRange = 8f;
    [SerializeField, HideInInspector] private GameObject _swingEffectPrefab;
    [SerializeField, HideInInspector] private GameObject _hitEffectPrefab;
    [SerializeField, HideInInspector] private AudioCue _swingAudioCue;
    [SerializeField, HideInInspector] private AudioCue _hitAudioCue;
    [FormerlySerializedAs("_statusEffect")]
    [SerializeField, HideInInspector] private StatusEffectConfig _legacyStatusEffect = new();
    [SerializeField, HideInInspector] private bool _useAnimationEvent;
    [SerializeField, HideInInspector] private float _attackAnimationLength = 1f;
    [SerializeField, HideInInspector] private MeleeSkillData _skillData;

    #endregion

    #region Properties

    /// <summary>
    /// 근접 판정 설정을 반환합니다.
    /// </summary>
    public MeleeAttackConfig Attack => _attack;

    /// <summary>
    /// 근접 무기 시야 설정을 반환합니다.
    /// </summary>
    public MeleeFovConfig Fov => _fov;

    /// <summary>
    /// 근접 무기 피드백 설정을 반환합니다.
    /// </summary>
    public MeleeFeedbackConfig Feedback => _feedback;

    /// <summary>
    /// 근접 무기 애니메이션 설정을 반환합니다.
    /// </summary>
    public MeleeWeaponAnimationConfig Animation => _animation;

    /// <summary>
    /// 근접 무기 스킬 슬롯 설정을 반환합니다.
    /// </summary>
    public MeleeSkillSlotConfig Skill => _skill;

    public float AttackAngle => Attack.AttackAngle;
    public LayerMask HitLayers => Attack.HitLayers;
    public GameObject SwingEffectPrefab => Feedback.SwingEffectPrefab;
    public GameObject HitEffectPrefab => Feedback.HitEffectPrefab;
    public AudioCue SwingAudioCue => Feedback.SwingAudioCue;
    public AudioCue HitAudioCue => Feedback.HitAudioCue;
    public StatusEffectConfig StatusEffect => ResolvePrimaryStatusEffect();
    public StatusEffectType AppliedStatusEffect => StatusEffect != null ? StatusEffect.EffectType : StatusEffectType.None;
    public float StatusEffectDuration => StatusEffect != null ? StatusEffect.Duration : 0f;
    public float StatusEffectMagnitude => StatusEffect != null ? StatusEffect.Magnitude : 0f;
    public float CircularFOVRange => Fov.CircularRange;
    public bool UseAnimationEvent => Animation.UseAnimationEvent;
    public float AttackAnimationLength => Animation.AttackAnimationLength;

    /// <summary>
    /// 근접 연타에 사용할 공격 애니메이션 슬롯 수를 반환합니다.
    /// </summary>
    public int ComboAnimationCount => Animation.ComboAnimationCount;

    /// <summary>
    /// 공격 쿨다운 종료 후 콤보를 이어갈 수 있는 추가 유예 시간을 반환합니다.
    /// </summary>
    public float ComboResetGraceTime => Animation.ComboResetGraceTime;

    /// <summary>
    /// 지정된 콤보 인덱스의 타격별 설정을 반환합니다.
    /// </summary>
    public MeleeComboAttackConfig GetComboAttack(int comboIndex) => Animation.GetComboAttack(comboIndex);

    /// <summary>
    /// 지정된 콤보 인덱스의 애니메이션 길이를 반환합니다.
    /// </summary>
    public float GetComboAttackAnimationLength(int comboIndex) => Animation.GetComboAnimationLength(comboIndex);

    /// <summary>
    /// 지정된 콤보 인덱스의 애니메이션 속도 배율을 반환합니다.
    /// </summary>
    public float GetComboAttackAnimationSpeedMultiplier(int comboIndex) =>
        Animation.GetComboAnimationSpeedMultiplier(comboIndex);

    /// <summary>
    /// 지정된 콤보 인덱스의 애니메이션 신체 적용 범위를 반환합니다.
    /// </summary>
    public MeleeAttackAnimationBodyMode GetComboAttackAnimationBodyMode(int comboIndex) =>
        Animation.GetComboAnimationBodyMode(comboIndex);

    /// <summary>
    /// 지정된 콤보 인덱스의 상태이상 설정을 반환합니다.
    /// </summary>
    public StatusEffectConfig GetComboAttackStatusEffect(int comboIndex) =>
        Animation.GetComboStatusEffect(comboIndex);

    /// <summary>
    /// 지정된 콤보 인덱스의 휘두르기 이펙트 출력 정규화 시간을 반환합니다.
    /// </summary>
    public float GetComboSwingEffectStartNormalizedTime(int comboIndex) =>
        Animation.GetComboSwingEffectStartNormalizedTime(comboIndex);

    /// <summary>
    /// 지정된 콤보 인덱스의 TrailRenderer 사용 여부를 반환합니다.
    /// </summary>
    public bool IsComboTrailEnabled(int comboIndex) =>
        Animation.IsComboTrailEnabled(comboIndex);

    /// <summary>
    /// 지정된 콤보 인덱스의 TrailRenderer 방출 시작 정규화 시간을 반환합니다.
    /// </summary>
    public float GetComboTrailStartNormalizedTime(int comboIndex) =>
        Animation.GetComboTrailStartNormalizedTime(comboIndex);

    /// <summary>
    /// 지정된 콤보 인덱스의 TrailRenderer 방출 지속 정규화 시간을 반환합니다.
    /// </summary>
    public float GetComboTrailDurationNormalizedTime(int comboIndex) =>
        Animation.GetComboTrailDurationNormalizedTime(comboIndex);

    /// <summary>
    /// 지정된 콤보 인덱스의 TrailRenderer fade 시간을 반환합니다.
    /// </summary>
    public float GetComboTrailFadeTime(int comboIndex) =>
        Animation.GetComboTrailFadeTime(comboIndex);

    /// <summary>
    /// 지정된 콤보 인덱스의 런타임 TrailRenderer 시작 폭을 반환합니다.
    /// </summary>
    public float GetComboTrailStartWidth(int comboIndex) =>
        Animation.GetComboTrailStartWidth(comboIndex);

    /// <summary>
    /// 지정된 콤보 인덱스의 런타임 TrailRenderer 색상을 반환합니다.
    /// </summary>
    public Color GetComboTrailColor(int comboIndex) =>
        Animation.GetComboTrailColor(comboIndex);

    /// <summary>
    /// 지정된 콤보 인덱스의 휘두르기 이펙트를 반환합니다.
    /// </summary>
    public GameObject GetComboSwingEffectPrefab(int comboIndex) =>
        Animation.GetComboSwingEffectPrefab(comboIndex, SwingEffectPrefab);

    /// <summary>
    /// 지정된 콤보 인덱스의 명중 이펙트를 반환합니다.
    /// </summary>
    public GameObject GetComboHitEffectPrefab(int comboIndex) =>
        Animation.GetComboHitEffectPrefab(comboIndex, HitEffectPrefab);

    /// <summary>
    /// 지정된 콤보 인덱스의 휘두르기 사운드를 반환합니다.
    /// </summary>
    public AudioCue GetComboSwingAudioCue(int comboIndex) =>
        Animation.GetComboSwingAudioCue(comboIndex, SwingAudioCue);

    /// <summary>
    /// 지정된 콤보 인덱스의 명중 사운드를 반환합니다.
    /// </summary>
    public AudioCue GetComboHitAudioCue(int comboIndex) =>
        Animation.GetComboHitAudioCue(comboIndex, HitAudioCue);

    /// <summary>
    /// 지정된 콤보 인덱스의 휘두르기 이펙트 제거 시간을 반환합니다.
    /// </summary>
    public float GetComboSwingEffectLifetime(int comboIndex) =>
        Animation.GetComboSwingEffectLifetime(comboIndex);

    /// <summary>
    /// 지정된 콤보 인덱스의 명중 이펙트 제거 시간을 반환합니다.
    /// </summary>
    public float GetComboHitEffectLifetime(int comboIndex) =>
        Animation.GetComboHitEffectLifetime(comboIndex);

    public MeleeSkillData SkillData => Skill.SkillData;
    public bool HasSkill => Skill.HasSkill;

    #endregion

    #region Status Effect Resolution

    private StatusEffectConfig ResolvePrimaryStatusEffect()
    {
        int comboCount = Mathf.Max(ComboAnimationCount, 1);
        StatusEffectConfig fallbackStatusEffect = null;

        for (int i = 0; i < comboCount; i++)
        {
            StatusEffectConfig statusEffect = GetComboAttackStatusEffect(i);
            fallbackStatusEffect ??= statusEffect;

            if (statusEffect != null && statusEffect.EffectType != StatusEffectType.None)
            {
                return statusEffect;
            }
        }

        return fallbackStatusEffect;
    }

    #endregion

    #region Unity Lifecycle

    protected override void OnEnable()
    {
        base.OnEnable();
        EnsureMeleeConfigMigrated();
        _animation?.ValidateComboAttacks();
    }

#if UNITY_EDITOR
    protected override void OnValidate()
    {
        base.OnValidate();
        if (EnsureMeleeConfigMigrated())
        {
            UnityEditor.EditorUtility.SetDirty(this);
        }

        _animation?.ValidateComboAttacks();
    }
#endif

    #endregion

    #region Migration

    private bool EnsureMeleeConfigMigrated()
    {
        if (_meleeConfigVersion >= CURRENT_MELEE_CONFIG_VERSION)
        {
            return false;
        }

        _attack ??= new MeleeAttackConfig();
        _fov ??= new MeleeFovConfig();
        _feedback ??= new MeleeFeedbackConfig();
        _animation ??= new MeleeWeaponAnimationConfig();
        _skill ??= new MeleeSkillSlotConfig();

        _attack.CopyFromLegacy(_attackAngle, _hitLayers);
        _fov.CopyFromLegacy(_circularFOVRange);
        _feedback.CopyFromLegacy(_swingEffectPrefab, _hitEffectPrefab, _swingAudioCue, _hitAudioCue);
        _animation.CopyFromLegacy(_useAnimationEvent, _attackAnimationLength);
        _animation.CopyStatusEffectFromLegacy(_legacyStatusEffect);
        _skill.CopyFromLegacy(_skillData);
        _meleeConfigVersion = CURRENT_MELEE_CONFIG_VERSION;
        return true;
    }

    #endregion
}
