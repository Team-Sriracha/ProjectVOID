using System;
using FishNet.Connection;
using UnityEngine;

namespace ProjectVoid.Tutorial
{
    /// <summary>
    /// 튜토리얼에서 지정 아이템을 드랍하도록 사용하는 간단한 파괴형 상자입니다.
    /// </summary>
    public sealed class TutorialLootCrate : MonoBehaviour, IDamageable
    {
        #region Private Fields

        private float _currentHealth;
        private float _maxHealth = 40f;
        private Renderer _renderer;
        private Action<TutorialLootCrate> _openedCallback;
        private bool _isOpened;

        #endregion

        #region Properties

        /// <inheritdoc />
        public bool IsAlive => !_isOpened && _currentHealth > 0f;

        /// <summary>
        /// 상자가 열렸는지 여부입니다.
        /// </summary>
        public bool IsOpened => _isOpened;

        #endregion

        #region Public Methods

        /// <summary>
        /// 튜토리얼 상자를 생성합니다.
        /// </summary>
        public static TutorialLootCrate Create(Vector3 position, Action<TutorialLootCrate> openedCallback)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "TutorialLootCrate";
            go.transform.position = position;
            go.transform.localScale = new Vector3(1.4f, 1.1f, 1.4f);

            TutorialLootCrate crate = go.AddComponent<TutorialLootCrate>();
            crate._openedCallback = openedCallback;
            crate.Initialize();
            return crate;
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

            _currentHealth = Mathf.Max(0f, _currentHealth - Mathf.Max(1f, damage));
            FlashHitColor();

            if (_currentHealth <= 0f)
            {
                Open();
            }
        }

        #endregion

        #region Private Methods

        private void Initialize()
        {
            int lootBoxLayer = LayerMask.NameToLayer("LootBox");
            if (lootBoxLayer >= 0)
            {
                gameObject.layer = lootBoxLayer;
            }

            _currentHealth = _maxHealth;
            _renderer = GetComponentInChildren<Renderer>();
            if (_renderer != null)
            {
                _renderer.material.color = new Color(0.75f, 0.52f, 0.20f, 1f);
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

        private void FlashHitColor()
        {
            if (_renderer == null)
            {
                return;
            }

            _renderer.material.color = Color.yellow;
            CancelInvoke(nameof(RestoreColor));
            Invoke(nameof(RestoreColor), 0.1f);
        }

        private void RestoreColor()
        {
            if (_renderer != null && !_isOpened)
            {
                _renderer.material.color = new Color(0.75f, 0.52f, 0.20f, 1f);
            }
        }

        private void Open()
        {
            if (_isOpened)
            {
                return;
            }

            _isOpened = true;
            Collider collider = GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
            }

            if (_renderer != null)
            {
                _renderer.material.color = new Color(0.18f, 0.12f, 0.07f, 0.5f);
            }

            _openedCallback?.Invoke(this);
        }

        #endregion
    }
}
