using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using ProjectVoid.Map;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

using CustomNetworkManager = global::NetworkManager;

namespace ProjectVoid.Network
{
    public partial class NetworkMapManager
    {
        #region Escape Objective Constants

        private const float DEFAULT_ESCAPE_CAPTURE_RADIUS = 7f;
        private const float DEFAULT_ESCAPE_ACTIVATION_DURATION = 15f;
        private const float DEFAULT_ESCAPE_HEAL_PER_SECOND = 4f;
        private const float DEFAULT_ESCAPE_HEAL_INTERVAL = 1f;
        private const float DEFAULT_OVERTIME_DAMAGE_INTERVAL = 1f;
        private const float DEFAULT_OVERTIME_INITIAL_DAMAGE = 6f;
        private const float DEFAULT_OVERTIME_DAMAGE_RAMP_PER_SECOND = 0.7f;
        private const float DEFAULT_OVERTIME_MAX_DAMAGE = 24f;
        private const float DEFAULT_ESCAPE_TERMINAL_FRONT_OFFSET = 1.5f;
        private const float ESCAPE_TERMINAL_FRONT_OFFSET_RADIUS_SCALE = 0.75f;
        private const float MIN_ESCAPE_TERMINAL_DIRECTION_SQR_MAGNITUDE = 0.0001f;
        private const string ESCAPE_INTERACT_KEY_LABEL = "E";

        #endregion

        #region Escape Objective Serialized Fields

        [Header("Central Escape Objective")]
        [Tooltip("Enables the central escape objective during the final phase.")]
        [SerializeField] private bool _enableEscapeObjective = true;

        [Tooltip("Enables the central escape objective in solo tests or practice mode.")]
        [SerializeField] private bool _enableEscapeObjectiveInSoloOrPractice = true;

        [Header("Central Escape Overtime")]
        [Tooltip("Interval for damaging players outside the capture zone during overtime.")]
        [SerializeField] [Min(0.05f)] private float _overtimeDamageInterval = DEFAULT_OVERTIME_DAMAGE_INTERVAL;

        [Tooltip("Damage per second outside the capture zone immediately after overtime starts.")]
        [SerializeField] [Min(0f)] private float _overtimeInitialDamagePerSecond = DEFAULT_OVERTIME_INITIAL_DAMAGE;

        [Tooltip("Damage-per-second ramp added over overtime duration.")]
        [SerializeField] [Min(0f)] private float _overtimeDamageRampPerSecond = DEFAULT_OVERTIME_DAMAGE_RAMP_PER_SECOND;

        [Tooltip("Maximum damage per second outside the capture zone during overtime.")]
        [SerializeField] [Min(0f)] private float _overtimeMaxDamagePerSecond = DEFAULT_OVERTIME_MAX_DAMAGE;

        #endregion

        #region Escape Objective SyncVars

        /// <summary>
        /// 중앙 탈출선 목표가 활성화되었는지 여부입니다.
        /// </summary>
        public readonly SyncVar<bool> IsEscapeObjectiveActive = new();

        /// <summary>
        /// 탈출선 오버타임이 진행 중인지 여부입니다.
        /// </summary>
        public readonly SyncVar<bool> IsEscapeOvertimeActive = new();

        /// <summary>
        /// 중앙 탈출선 목표의 월드 좌표입니다.
        /// </summary>
        public readonly SyncVar<Vector3> EscapeObjectivePosition = new();

        /// <summary>
        /// 탈출선 활성화 터미널 상호작용 좌표입니다.
        /// </summary>
        public readonly SyncVar<Vector3> EscapeActivationPosition = new();

        /// <summary>
        /// 탈출선 점령구역 반경입니다.
        /// </summary>
        public readonly SyncVar<float> EscapeCaptureRadius = new(DEFAULT_ESCAPE_CAPTURE_RADIUS);

        /// <summary>
        /// 탈출선 활성화 터미널 상호작용 반경입니다.
        /// </summary>
        public readonly SyncVar<float> EscapeActivationRadius = new(DEFAULT_ESCAPE_CAPTURE_RADIUS);

        /// <summary>
        /// 탈출선 활성화에 필요한 총 시간입니다.
        /// </summary>
        public readonly SyncVar<float> EscapeActivationDuration = new(DEFAULT_ESCAPE_ACTIVATION_DURATION);

        /// <summary>
        /// 현재 탈출선 활성화 진행 시간입니다.
        /// </summary>
        public readonly SyncVar<float> EscapeActivationElapsedTime = new();

        /// <summary>
        /// 현재 탈출선 활성화를 시도 중인 플레이어 연결입니다.
        /// </summary>
        public readonly SyncVar<NetworkConnection> EscapeActivator = new();

        /// <summary>
        /// 점령구역에 방해 플레이어가 있어 진행이 정지되었는지 여부입니다.
        /// </summary>
        public readonly SyncVar<bool> IsEscapeContested = new();

        #endregion

        #region Escape Objective Private Fields

        private readonly List<PlayerCombat> _escapePlayersInZone = new();
        private readonly HashSet<PlayerCombat> _escapeUniquePlayers = new();
        private float _lastEscapeHealTime;
        private float _lastOvertimeDamageTime;
        private float _escapeOvertimeStartedAt;
        private float _escapeHealPerSecond = DEFAULT_ESCAPE_HEAL_PER_SECOND;
        private float _escapeHealInterval = DEFAULT_ESCAPE_HEAL_INTERVAL;
        private global::OffscreenIndicatorAnchor _cachedEscapeVfxAnchor;
        private bool _hasAppliedEscapeCaptureVfxState;
        private bool _isEscapeCaptureVfxActive;
        private bool _hasCompletedTutorialEscapeActivation;

        #endregion

        #region Escape Objective Properties

        /// <summary>
        /// 중앙 탈출선 오버타임이 시간 종료를 대체할 수 있는지 반환합니다.
        /// </summary>
        public bool CanUseEscapeObjectiveOvertime =>
            IsServerInitialized &&
            _enableEscapeObjective &&
            IsMapReady.Value &&
            ShouldEnableEscapeObjectiveForCurrentMode();

        #endregion

        #region Escape Objective Public API

        /// <summary>
        /// 튜토리얼 진행 중 중앙 탈출선 목표를 즉시 활성화합니다.
        /// </summary>
        /// <returns>탈출선 목표가 활성화되었으면 true입니다.</returns>
        public bool TryActivateEscapeObjectiveForTutorial()
        {
            if (!IsServerInitialized || !_enableEscapeObjective || !IsMapReady.Value || !ShouldEnableEscapeObjectiveForCurrentMode())
            {
                return false;
            }

            if (EscapeObjectivePosition.Value == Vector3.zero)
            {
                EscapeObjectivePosition.Value = ResolveEscapeObjectivePosition();
            }

            if (EscapeActivationPosition.Value == Vector3.zero)
            {
                EscapeActivationPosition.Value = ResolveEscapeActivationPosition(EscapeObjectivePosition.Value);
            }

            EscapeCaptureRadius.Value = ResolveEscapeCaptureRadius();
            EscapeActivationRadius.Value = ResolveEscapeActivationRadius();
            EscapeActivationDuration.Value = ResolveEscapeActivationDuration();
            RefreshEscapeObjectiveRuntimeSettings();

            if (!IsEscapeObjectiveActive.Value)
            {
                ActivateEscapeObjective();
            }

            return IsEscapeObjectiveActive.Value;
        }

        /// <summary>
        /// 탈출선 터미널 앞쪽의 이동/안내용 목표 위치를 반환합니다.
        /// </summary>
        /// <returns>터미널 앞 목표 위치입니다.</returns>
        public Vector3 GetEscapeActivationNavigationPosition()
        {
            Vector3 fallbackPosition = EscapeObjectivePosition.Value != Vector3.zero
                ? EscapeObjectivePosition.Value
                : ResolveEscapeObjectivePosition();
            return ResolveEscapeActivationPosition(fallbackPosition);
        }

        #endregion

        #region Escape Objective Initialization

        private void InitializeEscapeObjectiveForServer()
        {
            if (!IsServerInitialized || _mapGenerator == null)
            {
                return;
            }

            EscapeObjectivePosition.Value = ResolveEscapeObjectivePosition();
            EscapeActivationPosition.Value = ResolveEscapeActivationPosition(EscapeObjectivePosition.Value);
            EscapeCaptureRadius.Value = ResolveEscapeCaptureRadius();
            EscapeActivationRadius.Value = ResolveEscapeActivationRadius();
            EscapeActivationDuration.Value = ResolveEscapeActivationDuration();
            RefreshEscapeObjectiveRuntimeSettings();
            ResetEscapeObjectiveServerState(keepPosition: true);
            Debug.Log($"[NetworkMapManager] Escape objective initialized: Position={EscapeObjectivePosition.Value}, ActivationPosition={EscapeActivationPosition.Value}, Radius={EscapeCaptureRadius.Value:F1}, ActivationRadius={EscapeActivationRadius.Value:F1}, Duration={EscapeActivationDuration.Value:F1}s, Heal={_escapeHealPerSecond:F1}/s");
        }

        private void InitializeEscapeObjectiveForClient()
        {
            // 중앙 탈출선 모델과 점령구역 바닥 표시는 중앙 방 프리팹에 직접 배치합니다.
            // 클라이언트 런타임에서는 Anchor 기반 위치/반경만 사용하고 별도 시각물을 생성하지 않습니다.
        }

        private void ResetEscapeObjectiveServerState(bool keepPosition = false)
        {
            if (!keepPosition)
            {
                EscapeObjectivePosition.Value = Vector3.zero;
                EscapeActivationPosition.Value = Vector3.zero;
            }

            IsEscapeObjectiveActive.Value = false;
            IsEscapeOvertimeActive.Value = false;
            EscapeActivationElapsedTime.Value = 0f;
            EscapeActivator.Value = null;
            IsEscapeContested.Value = false;
            _escapeOvertimeStartedAt = 0f;
            _lastEscapeHealTime = 0f;
            _lastOvertimeDamageTime = 0f;
            _hasAppliedEscapeCaptureVfxState = false;
            _isEscapeCaptureVfxActive = false;
            _hasCompletedTutorialEscapeActivation = false;
        }

        #endregion

        #region Escape Objective Server Flow

        private void UpdateEscapeObjectiveServer()
        {
            if (!IsServerInitialized || !_enableEscapeObjective || !IsMapReady.Value)
            {
                return;
            }

            GameStateManager gameStateManager = GameStateManager.Instance;
            if (gameStateManager == null || gameStateManager.CurrentGameState.Value != GameState.Playing)
            {
                return;
            }

            if (!ShouldEnableEscapeObjectiveForCurrentMode())
            {
                return;
            }

            if (gameStateManager.IsLastPhase && !IsEscapeObjectiveActive.Value)
            {
                ActivateEscapeObjective();
            }

            if (!IsEscapeObjectiveActive.Value)
            {
                return;
            }

            RefreshEscapePlayersInZone();
            ApplyEscapeZoneHealing();
            UpdateEscapeActivationProgress();
            ApplyEscapeOvertimeDamage();
        }

        /// <summary>
        /// 시간 제한 종료를 무승부 대신 탈출선 오버타임으로 전환하거나 이미 진행 중인 오버타임을 유지합니다.
        /// </summary>
        /// <returns>일반 시간 종료 처리를 막아야 하면 true입니다.</returns>
        public bool TryBeginOrContinueEscapeObjectiveOvertime()
        {
            if (!CanUseEscapeObjectiveOvertime)
            {
                return false;
            }

            GameStateManager gameStateManager = GameStateManager.Instance;
            if (gameStateManager == null || !gameStateManager.IsLastPhase || gameStateManager.AlivePlayers.Value <= 0)
            {
                return false;
            }

            bool isSoloOrPractice = IsSoloOrPracticeEscapeSession(gameStateManager);
            if (gameStateManager.AlivePlayers.Value <= 1 && !isSoloOrPractice)
            {
                return false;
            }

            if (!IsEscapeObjectiveActive.Value)
            {
                ActivateEscapeObjective();
            }

            if (!IsEscapeObjectiveActive.Value)
            {
                return false;
            }

            if (!IsEscapeOvertimeActive.Value)
            {
                StartEscapeOvertime();
            }

            return IsEscapeOvertimeActive.Value;
        }

        private void ActivateEscapeObjective()
        {
            if (!IsServerInitialized || IsEscapeObjectiveActive.Value)
            {
                return;
            }

            if (EscapeObjectivePosition.Value == Vector3.zero && _mapGenerator != null)
            {
                EscapeObjectivePosition.Value = ResolveEscapeObjectivePosition();
            }

            if (EscapeActivationPosition.Value == Vector3.zero && _mapGenerator != null)
            {
                EscapeActivationPosition.Value = ResolveEscapeActivationPosition(EscapeObjectivePosition.Value);
            }

            EscapeCaptureRadius.Value = ResolveEscapeCaptureRadius();
            EscapeActivationRadius.Value = ResolveEscapeActivationRadius();
            EscapeActivationDuration.Value = ResolveEscapeActivationDuration();
            RefreshEscapeObjectiveRuntimeSettings();
            IsEscapeObjectiveActive.Value = true;
            EscapeActivationElapsedTime.Value = 0f;
            EscapeActivator.Value = null;
            IsEscapeContested.Value = false;
            RPC_NotifyEscapeObjectiveActivated(EscapeObjectivePosition.Value, EscapeCaptureRadius.Value);
            Debug.Log("[NetworkMapManager] Central escape objective activated.");
        }

        private void StartEscapeOvertime()
        {
            if (!IsServerInitialized || IsEscapeOvertimeActive.Value)
            {
                return;
            }

            IsEscapeOvertimeActive.Value = true;
            _escapeOvertimeStartedAt = Time.time;
            _lastOvertimeDamageTime = 0f;
            RestrictMapForEscapeOvertime();
            RPC_NotifyEscapeOvertimeStarted();
            Debug.Log("[NetworkMapManager] Escape overtime started: every map chunk is now restricted.");
        }

        private void RefreshEscapePlayersInZone()
        {
            _escapePlayersInZone.Clear();
            _escapeUniquePlayers.Clear();

            PlayerCombat[] combats = FindObjectsByType<PlayerCombat>(FindObjectsSortMode.None);
            for (int i = 0; i < combats.Length; i++)
            {
                PlayerCombat combat = combats[i];
                if (!IsValidEscapeParticipant(combat) || !IsInsideEscapeZone(combat.transform.position))
                {
                    continue;
                }

                if (_escapeUniquePlayers.Add(combat))
                {
                    _escapePlayersInZone.Add(combat);
                }
            }
        }

        private void ApplyEscapeZoneHealing()
        {
            float interval = Mathf.Max(0.05f, _escapeHealInterval);
            if (EscapeActivator.Value == null ||
                _escapeHealPerSecond <= 0f ||
                Time.time < _lastEscapeHealTime + interval)
            {
                return;
            }

            _lastEscapeHealTime = Time.time;

            float healAmount = Mathf.Max(0f, _escapeHealPerSecond) * interval;
            for (int i = 0; i < _escapePlayersInZone.Count; i++)
            {
                PlayerCombat combat = _escapePlayersInZone[i];
                if (IsValidEscapeParticipant(combat))
                {
                    combat.ApplyHeal(healAmount);
                }
            }
        }

        private void UpdateEscapeActivationProgress()
        {
            if (_hasCompletedTutorialEscapeActivation)
            {
                return;
            }

            NetworkConnection activatorConnection = EscapeActivator.Value;
            if (activatorConnection == null)
            {
                EscapeActivationElapsedTime.Value = 0f;
                IsEscapeContested.Value = _escapePlayersInZone.Count > 1;
                return;
            }

            if (!TryGetPlayerCombatFromConnection(activatorConnection, out PlayerCombat activatorCombat) ||
                !IsValidEscapeParticipant(activatorCombat) ||
                !IsInsideEscapeZone(activatorCombat.transform.position))
            {
                ResetEscapeActivation("Activator left the capture zone or died.");
                return;
            }

            bool isContested = false;
            for (int i = 0; i < _escapePlayersInZone.Count; i++)
            {
                PlayerCombat combat = _escapePlayersInZone[i];
                if (combat != null && combat != activatorCombat)
                {
                    isContested = true;
                    break;
                }
            }

            IsEscapeContested.Value = isContested;
            if (isContested)
            {
                return;
            }

            EscapeActivationElapsedTime.Value = Mathf.Min(
                EscapeActivationElapsedTime.Value + Time.deltaTime,
                EscapeActivationDuration.Value);

            if (EscapeActivationElapsedTime.Value >= EscapeActivationDuration.Value)
            {
                CompleteEscapeVictory(activatorConnection, activatorCombat);
            }
        }

        private void ApplyEscapeOvertimeDamage()
        {
            if (!IsEscapeOvertimeActive.Value)
            {
                return;
            }

            float interval = Mathf.Max(0.05f, _overtimeDamageInterval);
            if (Time.time < _lastOvertimeDamageTime + interval)
            {
                return;
            }

            _lastOvertimeDamageTime = Time.time;

            float overtimeElapsed = Mathf.Max(0f, Time.time - _escapeOvertimeStartedAt);
            float damagePerSecond = Mathf.Min(
                Mathf.Max(_overtimeInitialDamagePerSecond, 0f) + (overtimeElapsed * Mathf.Max(0f, _overtimeDamageRampPerSecond)),
                Mathf.Max(_overtimeMaxDamagePerSecond, 0f));
            float damageAmount = damagePerSecond * interval;

            if (damageAmount <= 0f)
            {
                return;
            }

            PlayerCombat[] combats = FindObjectsByType<PlayerCombat>(FindObjectsSortMode.None);
            for (int i = 0; i < combats.Length; i++)
            {
                PlayerCombat combat = combats[i];
                if (!IsValidEscapeParticipant(combat) ||
                    IsInsideEscapeZone(combat.transform.position) ||
                    !IsPositionInOvertimeDamageArea(combat.transform.position))
                {
                    continue;
                }

                combat.TakeDirectHealthDamage(damageAmount, null, combat.transform.position + Vector3.up * 1.5f, applyDefense: false);
            }
        }

        private void RestrictMapForEscapeOvertime()
        {
            if (!IsServerInitialized)
            {
                return;
            }

            OxygenDepletionManager oxygenManager = _spawnedOxygenDepletionManager;
            if (oxygenManager == null)
            {
                oxygenManager = FindFirstObjectByType<OxygenDepletionManager>();
            }

            if (oxygenManager == null)
            {
                Debug.LogWarning("[NetworkMapManager] OxygenDepletionManager를 찾지 못해 오버타임 전체 산소 제한을 적용하지 못했습니다.");
                return;
            }

            bool didRestrict = oxygenManager.RestrictAllChunksForOvertime();
            if (didRestrict)
            {
                Debug.Log("[NetworkMapManager] Escape overtime restricted every map chunk.");
            }
        }

        private void CompleteEscapeVictory(NetworkConnection winnerConnection, PlayerCombat winnerCombat)
        {
            if (!IsServerInitialized || winnerConnection == null || winnerCombat == null || !winnerCombat.IsAlive)
            {
                return;
            }

            GameStateManager gameStateManager = GameStateManager.Instance;
            if (gameStateManager == null || gameStateManager.CurrentGameState.Value == GameState.Ended)
            {
                return;
            }

            Debug.Log($"[NetworkMapManager] Escape activation completed: WinnerClient={winnerConnection.ClientId}");
            if (IsTutorialSession())
            {
                _hasCompletedTutorialEscapeActivation = true;
                return;
            }

            gameStateManager.EndGameByEscape(winnerConnection);
        }

        private void ResetEscapeActivation(string reason)
        {
            if (!IsServerInitialized)
            {
                return;
            }

            if (EscapeActivator.Value != null || EscapeActivationElapsedTime.Value > 0f)
            {
                Debug.Log($"[NetworkMapManager] Escape activation reset: {reason}");
            }

            EscapeActivator.Value = null;
            EscapeActivationElapsedTime.Value = 0f;
            IsEscapeContested.Value = false;
        }

        [ServerRpc(RequireOwnership = false)]
        private void ServerRpc_RequestEscapeActivation(NetworkConnection sender = null)
        {
            if (!IsServerInitialized || sender == null || !sender.IsValid)
            {
                return;
            }

            if (!IsEscapeObjectiveActive.Value || GameStateManager.Instance == null || GameStateManager.Instance.CurrentGameState.Value != GameState.Playing)
            {
                return;
            }

            if (EscapeActivator.Value != null)
            {
                return;
            }

            if (!TryGetPlayerCombatFromConnection(sender, out PlayerCombat combat) || !IsValidEscapeParticipant(combat))
            {
                return;
            }

            RefreshEscapePlayersInZone();
            if (!IsInsideEscapeZone(combat.transform.position) ||
                !IsInsideEscapeActivationArea(combat.transform.position))
            {
                IsEscapeContested.Value = _escapePlayersInZone.Count > 1;
                return;
            }

            EscapeActivator.Value = sender;
            EscapeActivationElapsedTime.Value = 0f;
            IsEscapeContested.Value = _escapePlayersInZone.Count > 1;
            TargetRpc_NotifyEscapeActivationStarted(sender, EscapeActivationDuration.Value);
            Debug.Log($"[NetworkMapManager] Escape activation started: Client={sender.ClientId}");
        }

        #endregion

        #region Escape Objective Client Flow

        private void UpdateEscapeObjectiveClient()
        {
            if (!IsClientInitialized || Application.isBatchMode)
            {
                return;
            }

            UpdateEscapeCaptureVfx(IsEscapeObjectiveActive.Value && EscapeActivator.Value != null);
            HandleEscapeObjectiveLocalInput();
            UpdateEscapeObjectiveNotification();
        }

        private void HandleEscapeObjectiveLocalInput()
        {
            PlayerCombat localCombat = PlayerUtils.GetLocalPlayerCombat();
            bool canInteract = IsLocalPlayerAbleToRequestEscapeActivation(localCombat);

            if (!canInteract || Keyboard.current == null || !Keyboard.current.eKey.wasPressedThisFrame)
            {
                return;
            }

            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            {
                return;
            }

            ServerRpc_RequestEscapeActivation();
        }

        private bool IsLocalPlayerAbleToRequestEscapeActivation(PlayerCombat localCombat)
        {
            if (!IsEscapeObjectiveActive.Value || localCombat == null || !localCombat.IsAlive)
            {
                return false;
            }

            if (EscapeActivator.Value != null)
            {
                return false;
            }

            return IsInsideEscapeZone(localCombat.transform.position) &&
                   IsInsideEscapeActivationArea(localCombat.transform.position);
        }

        private void CleanupEscapeObjectiveClientVisual()
        {
            UpdateEscapeCaptureVfx(false);
            global::GameGlobalNotificationUI.Hide(global::GameNotificationKeys.EscapeObjectiveStatus);
        }

        private void UpdateEscapeObjectiveNotification()
        {
            if (!IsEscapeObjectiveActive.Value ||
                GameStateManager.Instance == null ||
                GameStateManager.Instance.CurrentGameState.Value != GameState.Playing)
            {
                global::GameGlobalNotificationUI.Hide(global::GameNotificationKeys.EscapeObjectiveStatus);
                return;
            }

            PlayerCombat localCombat = PlayerUtils.GetLocalPlayerCombat();
            bool isLocalActivator = IsLocalEscapeActivator(localCombat);
            bool isInCaptureZone = localCombat != null && localCombat.IsAlive && IsInsideEscapeZone(localCombat.transform.position);
            bool isNearTerminal = localCombat != null && localCombat.IsAlive && IsInsideEscapeActivationArea(localCombat.transform.position);

            if (!TryBuildEscapeObjectiveStatusPreset(
                    localCombat,
                    isLocalActivator,
                    isInCaptureZone,
                    isNearTerminal,
                    out string presetKey,
                    out System.Action buttonAction,
                    out object[] formatArgs))
            {
                global::GameGlobalNotificationUI.Hide(global::GameNotificationKeys.EscapeObjectiveStatus);
                return;
            }

            global::GameGlobalNotificationUI.ShowPresetPersistent(
                global::GameNotificationKeys.EscapeObjectiveStatus,
                presetKey,
                buttonAction,
                formatArgs);
        }

        private bool TryBuildEscapeObjectiveStatusPreset(
            PlayerCombat localCombat,
            bool isLocalActivator,
            bool isInCaptureZone,
            bool isNearTerminal,
            out string presetKey,
            out System.Action buttonAction,
            out object[] formatArgs)
        {
            presetKey = string.Empty;
            buttonAction = null;
            formatArgs = null;

            float duration = Mathf.Max(1f, EscapeActivationDuration.Value);
            float elapsed = Mathf.Clamp(EscapeActivationElapsedTime.Value, 0f, duration);

            if (isLocalActivator)
            {
                presetKey = IsEscapeContested.Value
                    ? global::GameNotificationKeys.EscapeStatusActivatingSelfContested
                    : global::GameNotificationKeys.EscapeStatusActivatingSelf;
                formatArgs = new object[] { elapsed, duration };
                return true;
            }

            if (EscapeActivator.Value != null)
            {
                presetKey = IsEscapeContested.Value
                    ? global::GameNotificationKeys.EscapeStatusContestingOther
                    : global::GameNotificationKeys.EscapeStatusActivatingOther;
                formatArgs = new object[] { elapsed, duration };
                return true;
            }

            if (isInCaptureZone)
            {
                if (isNearTerminal)
                {
                    if (!CanDrawEscapeObjectiveButton(localCombat, isInCaptureZone, isNearTerminal))
                    {
                        return false;
                    }

                    presetKey = global::GameNotificationKeys.EscapeStatusReady;
                    buttonAction = () => ServerRpc_RequestEscapeActivation();
                    formatArgs = new object[] { ESCAPE_INTERACT_KEY_LABEL, duration };
                    return true;
                }

                presetKey = global::GameNotificationKeys.EscapeStatusMoveToTerminal;
                formatArgs = new object[] { ESCAPE_INTERACT_KEY_LABEL };
                return true;
            }

            if (IsEscapeOvertimeActive.Value)
            {
                presetKey = global::GameNotificationKeys.EscapeStatusMoveToZoneOvertime;
                return true;
            }

            return false;
        }

        private bool CanDrawEscapeObjectiveButton(PlayerCombat localCombat, bool isInCaptureZone, bool isNearTerminal)
        {
            return localCombat != null &&
                   localCombat.IsAlive &&
                   isInCaptureZone &&
                   isNearTerminal &&
                   EscapeActivator.Value == null;
        }

        private void UpdateEscapeCaptureVfx(bool isActive)
        {
            if (_cachedEscapeVfxAnchor == null)
            {
                _cachedEscapeVfxAnchor = FindCentralOffscreenIndicatorAnchor();
            }

            if (_cachedEscapeVfxAnchor == null)
            {
                return;
            }

            if (_hasAppliedEscapeCaptureVfxState && _isEscapeCaptureVfxActive == isActive)
            {
                return;
            }

            _cachedEscapeVfxAnchor.SetEscapeCaptureVfxActive(isActive);
            _hasAppliedEscapeCaptureVfxState = true;
            _isEscapeCaptureVfxActive = isActive;
        }

        [ObserversRpc]
        private void RPC_NotifyEscapeObjectiveActivated(Vector3 position, float radius)
        {
            Debug.Log($"[NetworkMapManager] Escape objective activation received: Position={position}, Radius={radius:F1}, ActivationPosition={EscapeActivationPosition.Value}, ActivationRadius={EscapeActivationRadius.Value:F1}");
            global::GameGlobalNotificationUI.ShowPreset(global::GameNotificationKeys.EscapeObjectiveActivated);
        }

        [ObserversRpc]
        private void RPC_NotifyEscapeOvertimeStarted()
        {
            Debug.Log("[NetworkMapManager] Escape overtime start received.");
            global::GameGlobalNotificationUI.ShowPreset(global::GameNotificationKeys.EscapeOvertimeStarted);
        }

        [TargetRpc]
        private void TargetRpc_NotifyEscapeActivationStarted(NetworkConnection conn, float activationDuration)
        {
            Debug.Log("[NetworkMapManager] Escape activation has started.");
            float safeDuration = Mathf.Max(1f, activationDuration);
            global::GameGlobalNotificationUI.ShowPresetTimed(
                global::GameNotificationKeys.EscapeActivationStarted,
                safeDuration);
        }

        #endregion

        #region Escape Objective Helpers

        private bool ShouldEnableEscapeObjectiveForCurrentMode()
        {
            GameStateManager gameStateManager = GameStateManager.Instance;
            if (gameStateManager == null)
            {
                return false;
            }

            bool isSoloOrPractice = IsSoloOrPracticeEscapeSession(gameStateManager);

            if (isSoloOrPractice && !_enableEscapeObjectiveInSoloOrPractice)
            {
                return false;
            }

            return true;
        }

        private static bool IsSoloOrPracticeEscapeSession(GameStateManager gameStateManager)
        {
            return gameStateManager != null &&
                   (gameStateManager.TargetPlayerCount.Value <= 1 ||
                    GameModeCatalog.IsPracticeMode(gameStateManager.CurrentGameMode));
        }

        private static bool IsTutorialSession()
        {
            int sceneCount = UnityEngine.SceneManagement.SceneManager.sceneCount;
            for (int i = 0; i < sceneCount; i++)
            {
                UnityEngine.SceneManagement.Scene scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (scene.IsValid() &&
                    scene.isLoaded &&
                    string.Equals(scene.name, "Tutorial", System.StringComparison.Ordinal))
                {
                    return true;
                }
            }

            if (CustomNetworkManager.Instance == null)
            {
                return false;
            }

            global::GameConnectionInfo? connectionInfo = CustomNetworkManager.Instance.GetCurrentConnectionInfo();
            if (!connectionInfo.HasValue)
            {
                return false;
            }

            global::GameConnectionInfo value = connectionInfo.Value;
            return string.Equals(value.SessionName, "TutorialMode", System.StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(value.ServerInfo.ServerId, "offline-tutorial", System.StringComparison.OrdinalIgnoreCase);
        }

        private Vector3 ResolveEscapeObjectivePosition()
        {
            if (_mapGenerator == null || _mapGenerator.PlacedChunks == null || _mapGenerator.PlacedChunks.Count == 0)
            {
                return Vector3.zero;
            }

            HashSet<ChunkInstance> processedChunks = new HashSet<ChunkInstance>();
            foreach (KeyValuePair<Vector2Int, ChunkInstance> pair in _mapGenerator.PlacedChunks)
            {
                ChunkInstance chunk = pair.Value;
                if (chunk == null || chunk.ChunkData == null || !processedChunks.Add(chunk))
                {
                    continue;
                }

                if (chunk.ChunkData.ChunkType != ChunkType.Central)
                {
                    continue;
                }

                global::OffscreenIndicatorAnchor anchor = FindCentralOffscreenIndicatorAnchor(chunk);
                if (anchor != null)
                {
                    return anchor.Position;
                }

                return CalculateChunkCenterWorldPosition(chunk);
            }

            return _mapGenerator.GetMapCenter();
        }

        private Vector3 ResolveEscapeActivationPosition(Vector3 fallbackPosition)
        {
            global::OffscreenIndicatorAnchor anchor = FindEscapeTerminalOffscreenIndicatorAnchor();
            if (anchor != null)
            {
                return CalculateEscapeTerminalFrontPosition(anchor, fallbackPosition);
            }

            return fallbackPosition != Vector3.zero ? fallbackPosition : ResolveEscapeObjectivePosition();
        }

        private Vector3 CalculateEscapeTerminalFrontPosition(global::OffscreenIndicatorAnchor anchor, Vector3 fallbackPosition)
        {
            Vector3 terminalPosition = anchor.Position;
            Vector3 direction = anchor.transform.forward;
            direction.y = 0f;

            if (direction.sqrMagnitude <= MIN_ESCAPE_TERMINAL_DIRECTION_SQR_MAGNITUDE)
            {
                Vector3 referencePosition = fallbackPosition != Vector3.zero ? fallbackPosition : ResolveEscapeObjectivePosition();
                direction = terminalPosition - referencePosition;
                direction.y = 0f;
            }

            if (direction.sqrMagnitude <= MIN_ESCAPE_TERMINAL_DIRECTION_SQR_MAGNITUDE)
            {
                direction = Vector3.forward;
            }

            float offsetDistance = Mathf.Max(
                DEFAULT_ESCAPE_TERMINAL_FRONT_OFFSET,
                anchor.EscapeTerminalInteractionRadius * ESCAPE_TERMINAL_FRONT_OFFSET_RADIUS_SCALE);
            Vector3 frontPosition = terminalPosition + direction.normalized * offsetDistance;
            frontPosition.y = terminalPosition.y;
            return frontPosition;
        }

        private float ResolveEscapeCaptureRadius()
        {
            global::OffscreenIndicatorAnchor anchor = FindCentralOffscreenIndicatorAnchor();
            if (anchor != null)
            {
                return anchor.EscapeCaptureRadius;
            }

            return DEFAULT_ESCAPE_CAPTURE_RADIUS;
        }

        private float ResolveEscapeActivationDuration()
        {
            global::OffscreenIndicatorAnchor anchor = FindCentralOffscreenIndicatorAnchor();
            if (anchor != null)
            {
                return anchor.EscapeActivationDuration;
            }

            return DEFAULT_ESCAPE_ACTIVATION_DURATION;
        }

        private float ResolveEscapeActivationRadius()
        {
            global::OffscreenIndicatorAnchor anchor = FindEscapeTerminalOffscreenIndicatorAnchor();
            if (anchor != null)
            {
                return anchor.EscapeTerminalInteractionRadius;
            }

            float captureRadius = EscapeCaptureRadius.Value > 0f ? EscapeCaptureRadius.Value : ResolveEscapeCaptureRadius();
            return Mathf.Max(0.25f, captureRadius);
        }

        private void RefreshEscapeObjectiveRuntimeSettings()
        {
            global::OffscreenIndicatorAnchor anchor = FindCentralOffscreenIndicatorAnchor();
            if (anchor == null)
            {
                _escapeHealPerSecond = DEFAULT_ESCAPE_HEAL_PER_SECOND;
                _escapeHealInterval = DEFAULT_ESCAPE_HEAL_INTERVAL;
                return;
            }

            _escapeHealPerSecond = anchor.EscapeHealPerSecond;
            _escapeHealInterval = anchor.EscapeHealInterval;
        }

        private global::OffscreenIndicatorAnchor FindCentralOffscreenIndicatorAnchor()
        {
            if (_mapGenerator == null || _mapGenerator.PlacedChunks == null || _mapGenerator.PlacedChunks.Count == 0)
            {
                return null;
            }

            HashSet<ChunkInstance> processedChunks = new HashSet<ChunkInstance>();
            foreach (KeyValuePair<Vector2Int, ChunkInstance> pair in _mapGenerator.PlacedChunks)
            {
                ChunkInstance chunk = pair.Value;
                if (chunk == null || chunk.ChunkData == null || !processedChunks.Add(chunk))
                {
                    continue;
                }

                if (chunk.ChunkData.ChunkType != ChunkType.Central)
                {
                    continue;
                }

                global::OffscreenIndicatorAnchor anchor = FindCentralOffscreenIndicatorAnchor(chunk);
                if (anchor != null)
                {
                    return anchor;
                }
            }

            return null;
        }

        private global::OffscreenIndicatorAnchor FindEscapeTerminalOffscreenIndicatorAnchor()
        {
            if (_mapGenerator == null || _mapGenerator.PlacedChunks == null || _mapGenerator.PlacedChunks.Count == 0)
            {
                return null;
            }

            HashSet<ChunkInstance> processedChunks = new HashSet<ChunkInstance>();
            foreach (KeyValuePair<Vector2Int, ChunkInstance> pair in _mapGenerator.PlacedChunks)
            {
                ChunkInstance chunk = pair.Value;
                if (chunk == null || chunk.ChunkData == null || !processedChunks.Add(chunk))
                {
                    continue;
                }

                if (chunk.ChunkData.ChunkType != ChunkType.Central)
                {
                    continue;
                }

                global::OffscreenIndicatorAnchor anchor = FindEscapeTerminalOffscreenIndicatorAnchor(chunk);
                if (anchor != null)
                {
                    return anchor;
                }
            }

            return null;
        }

        private static global::OffscreenIndicatorAnchor FindCentralOffscreenIndicatorAnchor(ChunkInstance chunk)
        {
            if (chunk == null)
            {
                return null;
            }

            global::OffscreenIndicatorAnchor[] anchors = chunk.GetComponentsInChildren<global::OffscreenIndicatorAnchor>(true);
            for (int i = 0; i < anchors.Length; i++)
            {
                global::OffscreenIndicatorAnchor anchor = anchors[i];
                if (anchor != null && anchor.TargetType == global::OffscreenIndicatorTargetType.Central)
                {
                    return anchor;
                }
            }

            return null;
        }

        private static global::OffscreenIndicatorAnchor FindEscapeTerminalOffscreenIndicatorAnchor(ChunkInstance chunk)
        {
            if (chunk == null)
            {
                return null;
            }

            global::OffscreenIndicatorAnchor[] anchors = chunk.GetComponentsInChildren<global::OffscreenIndicatorAnchor>(true);
            for (int i = 0; i < anchors.Length; i++)
            {
                global::OffscreenIndicatorAnchor anchor = anchors[i];
                if (anchor != null && anchor.TargetType == global::OffscreenIndicatorTargetType.EscapeTerminal)
                {
                    return anchor;
                }
            }

            return null;
        }

        private Vector3 CalculateChunkCenterWorldPosition(ChunkInstance chunk)
        {
            int chunkSize = _mapSettings != null ? _mapSettings.ChunkSize : ChunkSize;
            int width = chunk != null && chunk.ChunkData != null ? Mathf.Max(1, chunk.ChunkData.ChunkWidth) : 1;
            int height = chunk != null && chunk.ChunkData != null ? Mathf.Max(1, chunk.ChunkData.ChunkHeight) : 1;

            return chunk.transform.position + new Vector3(
                width * chunkSize * 0.5f,
                0f,
                height * chunkSize * 0.5f);
        }

        private bool IsInsideEscapeZone(Vector3 position)
        {
            Vector3 center = EscapeObjectivePosition.Value;
            Vector2 flatPosition = new Vector2(position.x, position.z);
            Vector2 flatCenter = new Vector2(center.x, center.z);
            float radius = Mathf.Max(0.5f, EscapeCaptureRadius.Value);
            return Vector2.SqrMagnitude(flatPosition - flatCenter) <= radius * radius;
        }

        private bool IsInsideEscapeActivationArea(Vector3 position)
        {
            Vector3 center = EscapeActivationPosition.Value;
            if (center == Vector3.zero)
            {
                center = EscapeObjectivePosition.Value;
            }

            Vector2 flatPosition = new Vector2(position.x, position.z);
            Vector2 flatCenter = new Vector2(center.x, center.z);
            float radius = Mathf.Max(0.25f, EscapeActivationRadius.Value);
            return Vector2.SqrMagnitude(flatPosition - flatCenter) <= radius * radius;
        }

        private bool IsPositionInOvertimeDamageArea(Vector3 position)
        {
            if (_mapGenerator == null || _mapSettings == null)
            {
                return false;
            }

            int chunkSize = Mathf.Max(1, _mapSettings.ChunkSize);
            Vector2Int chunkPosition = new Vector2Int(
                Mathf.FloorToInt(position.x / chunkSize),
                Mathf.FloorToInt(position.z / chunkSize));

            return _mapGenerator.IsChunkActive(chunkPosition);
        }

        private bool IsValidEscapeParticipant(PlayerCombat combat)
        {
            if (combat == null || !combat.IsAlive)
            {
                return false;
            }

            NetworkObject networkObject = combat.NetworkObject;
            return networkObject != null && networkObject.IsSpawned;
        }

        private bool TryGetPlayerCombatFromConnection(NetworkConnection connection, out PlayerCombat combat)
        {
            combat = null;
            if (connection == null)
            {
                return false;
            }

            NetworkObject playerObject = CustomNetworkManager.Instance != null
                ? CustomNetworkManager.Instance.GetPlayerNetworkObject(connection)
                : connection.FirstObject;

            if (playerObject == null)
            {
                playerObject = connection.FirstObject;
            }

            return playerObject != null && playerObject.TryGetComponent(out combat);
        }

        private bool IsLocalEscapeActivator(PlayerCombat localCombat)
        {
            if (localCombat == null || EscapeActivator.Value == null)
            {
                return false;
            }

            NetworkObject localObject = localCombat.NetworkObject;
            return localObject != null && localObject.Owner == EscapeActivator.Value;
        }

        #endregion
    }
}
