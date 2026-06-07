using FishNet.Connection;
using UnityEngine;

namespace ProjectVoid.Tutorial
{
    /// <summary>
    /// 튜토리얼 전투 단계를 검증하기 위한 간단한 피격 더미입니다.
    /// </summary>
    public sealed class TutorialTargetDummy : MonoBehaviour, IDamageable
    {
        #region Serialized Fields

        [SerializeField] private float _maxHealth = 100f;

        #endregion

        #region Private Fields

        private float _currentHealth;
        private Renderer _renderer;
        private Color _baseColor = new(0.9f, 0.25f, 0.2f, 1f);
        private float _hitFlashEndTime;

        #endregion

        #region Properties

        /// <inheritdoc />
        public bool IsAlive => _currentHealth > 0f;

        /// <summary>
        /// 한 번 이상 피해를 받았는지 여부입니다.
        /// </summary>
        public bool WasDamaged { get; private set; }

        /// <summary>
        /// 처치되었는지 여부입니다.
        /// </summary>
        public bool IsDefeated => _currentHealth <= 0f;

        #endregion

        #region Unity Lifecycle

        private void Awake()
        {
            EnsureComponents();
            ResetHealth(_maxHealth);
        }

        private void Update()
        {
            if (_renderer == null || Time.time < _hitFlashEndTime)
            {
                return;
            }

            _renderer.material.color = IsAlive ? _baseColor : new Color(0.2f, 0.2f, 0.2f, 1f);
        }

        #endregion

        #region Public Methods

        /// <summary>
        /// 더미를 생성하고 지정 위치에 배치합니다.
        /// </summary>
        public static TutorialTargetDummy Create(string objectName, Vector3 position, float maxHealth, Color color)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = objectName;
            go.transform.position = position;
            go.transform.localScale = new Vector3(1.1f, 1.5f, 1.1f);

            TutorialTargetDummy dummy = go.AddComponent<TutorialTargetDummy>();
            dummy._maxHealth = Mathf.Max(1f, maxHealth);
            dummy._baseColor = color;
            dummy.EnsureComponents();
            dummy.ResetHealth(dummy._maxHealth);
            return dummy;
        }

        /// <inheritdoc />
        public void TakeDamage(
            float damage,
            NetworkConnection attacker,
            Vector3 hitPosition = default,
            DamageReactionData reactionData = default)
        {
            if (!IsAlive)
            {
                return;
            }

            WasDamaged = true;
            _currentHealth = Mathf.Max(0f, _currentHealth - Mathf.Max(1f, damage));
            FlashHitColor();

            if (_currentHealth <= 0f)
            {
                MarkDefeated();
            }
        }

        #endregion

        #region Private Methods

        private void EnsureComponents()
        {
            int mobLayer = LayerMask.NameToLayer("Mob");
            if (mobLayer >= 0)
            {
                gameObject.layer = mobLayer;
            }

            _renderer = GetComponentInChildren<Renderer>();
            if (_renderer != null)
            {
                _renderer.material.color = _baseColor;
            }

            Collider collider = GetComponent<Collider>();
            if (collider != null)
            {
                collider.isTrigger = false;
            }

            Rigidbody rb = GetComponent<Rigidbody>();
            if (rb == null)
            {
                rb = gameObject.AddComponent<Rigidbody>();
            }

            rb.isKinematic = true;
            rb.useGravity = false;
        }

        private void ResetHealth(float maxHealth)
        {
            _maxHealth = Mathf.Max(1f, maxHealth);
            _currentHealth = _maxHealth;
            WasDamaged = false;
        }

        private void FlashHitColor()
        {
            if (_renderer == null)
            {
                return;
            }

            _renderer.material.color = Color.white;
            _hitFlashEndTime = Time.time + 0.12f;
        }

        private void MarkDefeated()
        {
            if (_renderer != null)
            {
                _renderer.material.color = new Color(0.2f, 0.2f, 0.2f, 1f);
            }

            Collider collider = GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
            }
        }

        #endregion
    }
}
