using UnityEngine;

/// <summary>
/// 근접무기 스킬 입력 발동 방식을 정의합니다.
/// </summary>
public enum SkillActivationMode
{
    /// <summary>
    /// 버튼을 누르는 동안 조준선을 표시하고, 버튼을 뗄 때 스킬을 발동합니다.
    /// </summary>
    AimRelease = 0,

    /// <summary>
    /// 버튼을 누르는 순간 시작하고, 버튼을 떼거나 지속시간이 끝날 때 종료합니다.
    /// </summary>
    Hold = 1,

    /// <summary>
    /// 버튼을 누르는 순간 즉시 스킬을 발동합니다.
    /// </summary>
    Instant = 2
}

/// <summary>
/// 근접무기 스킬 애니메이션이 덮어쓸 신체 범위를 정의합니다.
/// </summary>
public enum SkillAnimationBodyMode
{
    /// <summary>
    /// 팔과 상체만 스킬 애니메이션으로 덮고 하체는 기본 이동 애니메이션을 유지합니다.
    /// </summary>
    UpperBodyOnly = 0,

    /// <summary>
    /// 몸 전체를 스킬 애니메이션으로 덮습니다.
    /// </summary>
    FullBody = 1
}

/// <summary>
/// 모든 근접무기 스킬 데이터가 공유하는 공통 설정입니다.
/// 구체적인 판정/이동/반사 데이터는 타입별 하위 데이터가 담당합니다.
/// </summary>
public abstract class MeleeSkillData : ScriptableObject
{
    #region Serialized Fields

    [Header("기본 정보")]
    [SerializeField] private string _skillName;
    [Tooltip("UI에 표시할 스킬 아이콘입니다.")]
    [SerializeField] private Sprite _skillIcon;
    [Tooltip("스킬 재사용 대기시간(초)입니다.")]
    [SerializeField] private float _cooldown = 10f;
    [Tooltip("스킬 최대 충전 횟수입니다. 0 이하는 횟수 제한 없이 기존 쿨다운만 사용합니다.")]
    [Min(0)]
    [SerializeField] private int _maxCharges = 1;
    [Tooltip("스킬 입력 발동 방식입니다.")]
    [SerializeField] private SkillActivationMode _activationMode = SkillActivationMode.AimRelease;
    [Tooltip("0보다 크면 애니메이션 이벤트와 별개로 이 시간 동안 스킬 상태를 유지합니다.")]
    [SerializeField] private float _activeDuration;

    [Header("애니메이션")]
    [Tooltip("스킬 애니메이션 클립의 기준 길이(초)입니다.")]
    [Min(0.01f)]
    [SerializeField] private float _animationLength = 1f;
    [Tooltip("스킬 애니메이션 목표 재생 시간(초)입니다.")]
    [Min(0.01f)]
    [SerializeField] private float _animationDuration = 1f;
    [Tooltip("홀드형 스킬 반복 애니메이션 재생 속도 배율입니다. 1이면 Animation Duration을 기준으로 사용합니다.")]
    [Min(0.01f)]
    [SerializeField] private float _holdAnimationSpeedMultiplier = 1f;
    [Tooltip("스킬 애니메이션이 덮어쓸 신체 범위입니다.")]
    [SerializeField] private SkillAnimationBodyMode _animationBodyMode = SkillAnimationBodyMode.UpperBodyOnly;

    [Header("시각 효과")]
    [Tooltip("스킬 시작 시 재생할 VFX입니다.")]
    [SerializeField] private GameObject _skillVFXPrefab;
    [Tooltip("VFX 유지 시간(초)입니다.")]
    [SerializeField] private float _vfxDuration = 1f;
    [Tooltip("스킬 조준이 확정된 위치에 생성할 VFX입니다. 비어 있으면 생성하지 않습니다.")]
    [SerializeField] private GameObject _aimEffectPrefab;
    [Tooltip("조준 위치 VFX 유지 시간(초)입니다. 0 이하이면 VFX 유지 시간을 사용합니다.")]
    [SerializeField] private float _aimEffectDuration;

    [Header("사운드")]
    [SerializeField] private AudioCue _castAudioCue;
    [SerializeField] private AudioCue _readyAudioCue;

    [Header("홀드 스킬 피드백")]
    [Tooltip("홀드 중 반복 재생할 사운드입니다. 비어 있으면 재생하지 않습니다.")]
    [SerializeField] private AudioCue _holdLoopAudioCue;
    [Tooltip("홀드 종료 시 재생할 VFX입니다. 비어 있으면 재생하지 않습니다.")]
    [SerializeField] private GameObject _holdEndVFXPrefab;
    [Tooltip("홀드 종료 시 재생할 사운드입니다. 비어 있으면 재생하지 않습니다.")]
    [SerializeField] private AudioCue _holdEndAudioCue;

    #endregion

    #region Properties

    /// <summary>
    /// UI와 디버그 표시에 사용할 스킬 이름입니다.
    /// </summary>
    public string SkillName => _skillName;

    /// <summary>
    /// UI에 표시할 스킬 아이콘입니다.
    /// </summary>
    public Sprite SkillIcon => _skillIcon;

    /// <summary>
    /// 스킬 재사용 대기시간(초)입니다.
    /// </summary>
    public float Cooldown => Mathf.Max(_cooldown, 0f);

    /// <summary>
    /// 스킬 최대 충전 횟수입니다. 0 이하는 횟수 제한이 없습니다.
    /// </summary>
    public int MaxCharges => Mathf.Max(_maxCharges, 0);

    /// <summary>
    /// 스킬이 충전 횟수 제한을 사용하는지 여부입니다.
    /// </summary>
    public bool UsesCharges => MaxCharges > 0;

    /// <summary>
    /// 스킬 입력 발동 방식입니다.
    /// </summary>
    public SkillActivationMode ActivationMode => _activationMode;

    /// <summary>
    /// 0보다 크면 이 시간 동안 스킬 활성 상태를 유지합니다.
    /// </summary>
    public float ActiveDuration => Mathf.Max(_activeDuration, 0f);

    /// <summary>
    /// 스킬 애니메이션 클립의 기준 길이(초)입니다.
    /// </summary>
    public float AnimationLength => Mathf.Max(_animationLength, 0.01f);

    /// <summary>
    /// 실제로 재생되길 원하는 스킬 애니메이션 시간(초)입니다.
    /// </summary>
    public float AnimationDuration => Mathf.Max(_animationDuration, 0.01f);

    /// <summary>
    /// 홀드형 스킬에서 유지 애니메이션 재생 속도 배율입니다.
    /// </summary>
    public float HoldAnimationSpeedMultiplier => Mathf.Max(_holdAnimationSpeedMultiplier, 0.01f);

    /// <summary>
    /// 스킬 애니메이션이 덮어쓸 신체 범위입니다.
    /// </summary>
    public SkillAnimationBodyMode AnimationBodyMode => _animationBodyMode;

    /// <summary>
    /// 스킬 시작 시 생성할 시각 효과 프리팹입니다.
    /// </summary>
    public GameObject SkillVFXPrefab => _skillVFXPrefab;

    /// <summary>
    /// 스킬 시각 효과 유지 시간(초)입니다.
    /// </summary>
    public float VFXDuration => Mathf.Max(_vfxDuration, 0f);

    /// <summary>
    /// 스킬 조준이 확정된 위치에 생성할 시각 효과 프리팹입니다.
    /// </summary>
    public GameObject AimEffectPrefab => _aimEffectPrefab;

    /// <summary>
    /// 스킬 조준 위치 시각 효과 유지 시간(초)입니다.
    /// </summary>
    public float AimEffectDuration => _aimEffectDuration > 0f
        ? _aimEffectDuration
        : VFXDuration;

    /// <summary>
    /// 스킬 시전 시 재생할 사운드 큐입니다.
    /// </summary>
    public AudioCue CastAudioCue => _castAudioCue;

    /// <summary>
    /// 스킬 준비 완료 시 재생할 사운드 큐입니다.
    /// </summary>
    public AudioCue ReadyAudioCue => _readyAudioCue;

    /// <summary>
    /// 홀드 유지 중 반복 재생할 사운드입니다.
    /// </summary>
    public AudioCue HoldLoopAudioCue => _holdLoopAudioCue;

    /// <summary>
    /// 홀드 종료 시 생성할 시각 효과 프리팹입니다.
    /// </summary>
    public GameObject HoldEndVFXPrefab => _holdEndVFXPrefab;

    /// <summary>
    /// 홀드 종료 시 재생할 사운드 큐입니다.
    /// </summary>
    public AudioCue HoldEndAudioCue => _holdEndAudioCue;

    #endregion
}
