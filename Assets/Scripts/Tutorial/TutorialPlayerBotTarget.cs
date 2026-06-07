using FishNet;
using FishNet.Object;
using UnityEngine;

namespace ProjectVoid.Tutorial
{
    /// <summary>
    /// 실제 Player 프리팹으로 스폰된 튜토리얼 표적 봇의 피격/처치 상태를 추적합니다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TutorialPlayerBotTarget : MonoBehaviour
    {
        #region Private Fields

        private PlayerCombat _combat;
        private NetworkObject _networkObject;
        private float _previousEffectiveHealth;
        private bool _isSubscribed;

        #endregion

        #region Properties

        /// <summary>
        /// 표적 봇이 한 번이라도 피해를 받았는지 여부입니다.
        /// </summary>
        public bool WasDamaged { get; private set; }

        /// <summary>
        /// 표적 봇이 처치되었거나 제거되었는지 여부입니다.
        /// </summary>
        public bool IsDefeated => _combat == null || !_combat.IsAlive;

        /// <summary>
        /// 표적 봇의 현재 월드 위치입니다.
        /// </summary>
        public Vector3 Position => transform.position;

        /// <summary>
        /// 표적 봇의 Transform입니다.
        /// </summary>
        public Transform TargetTransform => transform;

        #endregion

        #region Unity Lifecycle

        private void OnDestroy()
        {
            Unsubscribe();
        }

        #endregion

        #region Initialization

        /// <summary>
        /// 추적할 플레이어 전투 컴포넌트를 설정합니다.
        /// </summary>
        /// <param name="combat">표적 봇의 PlayerCombat입니다.</param>
        public void Initialize(PlayerCombat combat)
        {
            Unsubscribe();

            _combat = combat != null ? combat : GetComponent<PlayerCombat>();
            _networkObject = GetComponent<NetworkObject>();
            WasDamaged = false;

            if (_combat == null)
            {
                _previousEffectiveHealth = 0f;
                return;
            }

            _previousEffectiveHealth = _combat.CurrentEffectiveHP;
            _combat.HP.OnChange += OnHealthChanged;
            _combat.Shield.OnChange += OnShieldChanged;
            _isSubscribed = true;
        }

        #endregion

        #region Cleanup

        /// <summary>
        /// 서버에 스폰된 봇이면 Despawn하고, 아니면 로컬 오브젝트를 제거합니다.
        /// </summary>
        public void DespawnOrDestroy()
        {
            Unsubscribe();

            if (_networkObject != null && _networkObject.IsSpawned && InstanceFinder.IsServerStarted)
            {
                InstanceFinder.ServerManager.Despawn(_networkObject);
                return;
            }

            if (gameObject != null)
            {
                Destroy(gameObject);
            }
        }

        private void Unsubscribe()
        {
            if (!_isSubscribed || _combat == null)
            {
                _isSubscribed = false;
                return;
            }

            _combat.HP.OnChange -= OnHealthChanged;
            _combat.Shield.OnChange -= OnShieldChanged;
            _isSubscribed = false;
        }

        #endregion

        #region SyncVar Callbacks

        private void OnHealthChanged(float previous, float next, bool asServer)
        {
            _ = previous;
            _ = next;
            _ = asServer;
            UpdateDamageState();
        }

        private void OnShieldChanged(float previous, float next, bool asServer)
        {
            _ = previous;
            _ = next;
            _ = asServer;
            UpdateDamageState();
        }

        private void UpdateDamageState()
        {
            if (_combat == null)
            {
                return;
            }

            float currentEffectiveHealth = _combat.CurrentEffectiveHP;
            if (currentEffectiveHealth < _previousEffectiveHealth - 0.01f)
            {
                WasDamaged = true;
            }

            _previousEffectiveHealth = currentEffectiveHealth;
        }

        #endregion
    }
}
