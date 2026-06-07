using System;
using System.Collections.Generic;
using System.IO;
using ProjectVoid.Map;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ProjectVoid.Editor.Lighting
{
    /// <summary>
    /// 청크 라이트맵 베이크 실행 옵션입니다.
    /// </summary>
    public readonly struct ChunkLightmapBakeOptions
    {
        #region Properties

        /// <summary>
        /// 라이트맵 산출물 루트 경로입니다.
        /// </summary>
        public string OutputRoot { get; }

        /// <summary>
        /// 조명 환경을 복사할 기준 씬 경로입니다.
        /// </summary>
        public string ReferenceScenePath { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// 청크 라이트맵 베이크 실행 옵션을 생성합니다.
        /// </summary>
        /// <param name="outputRoot">라이트맵 산출물 루트 경로</param>
        /// <param name="referenceScenePath">조명 환경을 복사할 기준 씬 경로</param>
        public ChunkLightmapBakeOptions(string outputRoot, string referenceScenePath)
        {
            OutputRoot = ChunkLightmapBaker.NormalizeOutputRoot(outputRoot);
            ReferenceScenePath = string.IsNullOrWhiteSpace(referenceScenePath) ? string.Empty : referenceScenePath;
        }

        #endregion
    }

    /// <summary>
    /// 청크 라이트맵 베이크 진행 상태입니다.
    /// </summary>
    public readonly struct ChunkLightmapBakeStatus
    {
        #region Properties

        /// <summary>
        /// 베이크가 실행 중인지 여부입니다.
        /// </summary>
        public bool IsRunning { get; }

        /// <summary>
        /// 취소 요청이 접수되었는지 여부입니다.
        /// </summary>
        public bool IsCancelRequested { get; }

        /// <summary>
        /// 전체 진행률입니다.
        /// </summary>
        public float Progress { get; }

        /// <summary>
        /// 현재 진행 메시지입니다.
        /// </summary>
        public string Message { get; }

        /// <summary>
        /// 완료된 청크 개수입니다.
        /// </summary>
        public int CompletedCount { get; }

        /// <summary>
        /// 전체 청크 개수입니다.
        /// </summary>
        public int TotalCount { get; }

        /// <summary>
        /// 성공한 청크 개수입니다.
        /// </summary>
        public int SuccessCount { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// 청크 라이트맵 베이크 진행 상태를 생성합니다.
        /// </summary>
        public ChunkLightmapBakeStatus(
            bool isRunning,
            bool isCancelRequested,
            float progress,
            string message,
            int completedCount,
            int totalCount,
            int successCount)
        {
            IsRunning = isRunning;
            IsCancelRequested = isCancelRequested;
            Progress = Mathf.Clamp01(progress);
            Message = string.IsNullOrWhiteSpace(message) ? "Idle" : message;
            CompletedCount = completedCount;
            TotalCount = totalCount;
            SuccessCount = successCount;
        }

        #endregion
    }

    /// <summary>
    /// 청크 프리팹을 임시 베이크 씬에 배치하고 라이트맵 데이터를 생성합니다.
    /// </summary>
    public static class ChunkLightmapBaker
    {
        #region Constants

        private const string DEFAULT_OUTPUT_ROOT = "Assets/Content/ChunkLightmaps";
        private const string LEGACY_RESOURCES_OUTPUT_ROOT = "Assets/Resources/ChunkLightmaps";
        private const string TEMP_SCENE_FOLDER_NAME = "__BakeScenes";
        private const string PROGRESS_TITLE = "Chunk Lightmap Bake";

        #endregion

        #region Static Fields

        private static BakeSession _activeSession;
        private static ChunkLightmapBakeStatus _lastStatus = new ChunkLightmapBakeStatus(
            false,
            false,
            0f,
            "Idle",
            0,
            0,
            0);

        #endregion

        #region Events

        /// <summary>
        /// 베이크 상태가 변경될 때 호출됩니다.
        /// </summary>
        public static event Action StatusChanged;

        #endregion

        #region Properties

        /// <summary>
        /// 현재 베이크 실행 여부를 반환합니다.
        /// </summary>
        public static bool IsRunning => _activeSession != null;

        #endregion

        #region Public Methods

        /// <summary>
        /// 청크 라이트맵 베이크를 비동기로 시작합니다.
        /// </summary>
        /// <param name="chunks">베이크할 청크 목록</param>
        /// <param name="options">베이크 실행 옵션</param>
        /// <returns>시작 성공 여부</returns>
        public static bool StartBake(IReadOnlyList<ChunkPrefabData> chunks, ChunkLightmapBakeOptions options)
        {
            if (_activeSession != null)
            {
                Debug.LogWarning("[ChunkLightmapBaker] 이미 청크 라이트맵 베이크가 실행 중입니다.");
                return false;
            }

            if (Lightmapping.isRunning)
            {
                Debug.LogWarning("[ChunkLightmapBaker] Unity Lightmapping 작업이 이미 실행 중입니다. 기존 작업을 완료하거나 취소한 뒤 다시 시도하세요.");
                return false;
            }

            List<ChunkPrefabData> validChunks = CollectValidChunks(chunks);
            if (validChunks.Count == 0)
            {
                Debug.LogWarning("[ChunkLightmapBaker] 베이크할 유효한 청크가 없습니다.");
                return false;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                Debug.LogWarning("[ChunkLightmapBaker] 현재 씬 저장이 취소되어 베이크를 시작하지 않습니다.");
                return false;
            }

            _activeSession = new BakeSession(validChunks, NormalizeOptions(options));
            EditorApplication.update -= UpdateActiveSession;
            EditorApplication.update += UpdateActiveSession;
            SetStatus(_activeSession.CreateStatus("Bake queued."));
            Debug.Log($"[ChunkLightmapBaker] 청크 라이트맵 비동기 베이크 시작: {validChunks.Count}개");
            return true;
        }

        /// <summary>
        /// 실행 중인 청크 라이트맵 베이크 취소를 요청합니다.
        /// </summary>
        public static void CancelActiveBake()
        {
            if (_activeSession == null)
            {
                return;
            }

            _activeSession.RequestCancel();
            SetStatus(_activeSession.CreateStatus("Cancel requested."));
        }

        /// <summary>
        /// 현재 베이크 진행 상태를 반환합니다.
        /// </summary>
        /// <returns>베이크 진행 상태</returns>
        public static ChunkLightmapBakeStatus GetStatus()
        {
            return _activeSession != null ? _activeSession.CreateStatus() : _lastStatus;
        }

        /// <summary>
        /// 임시 베이크 씬 폴더를 삭제합니다.
        /// </summary>
        /// <param name="outputRoot">라이트맵 산출물 루트 경로</param>
        /// <returns>삭제 성공 여부</returns>
        public static bool DeleteTemporaryBakeScenes(string outputRoot)
        {
            if (_activeSession != null)
            {
                Debug.LogWarning("[ChunkLightmapBaker] 베이크 실행 중에는 임시 씬 폴더를 삭제할 수 없습니다.");
                return false;
            }

            string tempSceneFolder = GetTempSceneFolder(NormalizeOutputRoot(outputRoot));
            if (!Directory.Exists(tempSceneFolder))
            {
                Debug.Log($"[ChunkLightmapBaker] 삭제할 임시 베이크 씬 폴더가 없습니다: {tempSceneFolder}");
                return true;
            }

            if (!AssetDatabase.DeleteAsset(tempSceneFolder))
            {
                Directory.Delete(tempSceneFolder, true);
                string metaPath = $"{tempSceneFolder}.meta";
                if (File.Exists(metaPath))
                {
                    File.Delete(metaPath);
                }
            }

            AssetDatabase.Refresh();
            Debug.Log($"[ChunkLightmapBaker] 임시 베이크 씬 폴더를 삭제했습니다: {tempSceneFolder}");
            return true;
        }

        /// <summary>
        /// 기존 호출부 호환을 위해 비동기 베이크를 시작합니다.
        /// </summary>
        /// <param name="chunks">베이크할 청크 목록</param>
        /// <param name="outputRoot">라이트맵 산출물 루트 경로</param>
        /// <returns>베이크가 시작되면 0을 반환합니다.</returns>
        [Obsolete("StartBake를 사용하세요. 이 메서드는 더 이상 동기 베이크를 수행하지 않습니다.")]
        public static int BakeChunks(IReadOnlyList<ChunkPrefabData> chunks, string outputRoot)
        {
            StartBake(chunks, new ChunkLightmapBakeOptions(outputRoot, string.Empty));
            return 0;
        }

        #endregion

        #region Session Update

        private static void UpdateActiveSession()
        {
            if (_activeSession == null)
            {
                EditorApplication.update -= UpdateActiveSession;
                EditorUtility.ClearProgressBar();
                return;
            }

            bool sessionFinished = false;
            try
            {
                sessionFinished = _activeSession.Update();
                SetStatus(_activeSession.CreateStatus());

                ChunkLightmapBakeStatus status = _activeSession.CreateStatus();
                if (EditorUtility.DisplayCancelableProgressBar(PROGRESS_TITLE, status.Message, status.Progress))
                {
                    _activeSession.RequestCancel();
                    SetStatus(_activeSession.CreateStatus("Cancel requested."));
                }
            }
            catch (Exception exception)
            {
                Debug.LogError($"[ChunkLightmapBaker] 청크 라이트맵 베이크 업데이트 중 예외 발생: {exception}");
                _activeSession.ForceFinish(false);
                sessionFinished = true;
            }

            if (!sessionFinished)
            {
                return;
            }

            ChunkLightmapBakeStatus finalStatus = _activeSession.CreateStatus();
            _activeSession = null;
            EditorApplication.update -= UpdateActiveSession;
            EditorUtility.ClearProgressBar();
            SetStatus(new ChunkLightmapBakeStatus(
                false,
                finalStatus.IsCancelRequested,
                1f,
                finalStatus.Message,
                finalStatus.CompletedCount,
                finalStatus.TotalCount,
                finalStatus.SuccessCount));
        }

        #endregion

        #region Helper Methods

        private static void SetStatus(ChunkLightmapBakeStatus status)
        {
            _lastStatus = status;
            StatusChanged?.Invoke();
        }

        private static ChunkLightmapBakeOptions NormalizeOptions(ChunkLightmapBakeOptions options)
        {
            return new ChunkLightmapBakeOptions(NormalizeOutputRoot(options.OutputRoot), options.ReferenceScenePath);
        }

        /// <summary>
        /// 라이트맵 산출물 루트 경로를 정규화하고 기존 Resources 기본 경로를 새 Content 경로로 이관합니다.
        /// </summary>
        /// <param name="outputRoot">입력 라이트맵 산출물 루트 경로</param>
        /// <returns>정규화된 라이트맵 산출물 루트 경로</returns>
        public static string NormalizeOutputRoot(string outputRoot)
        {
            string normalizedOutputRoot = string.IsNullOrWhiteSpace(outputRoot)
                ? DEFAULT_OUTPUT_ROOT
                : outputRoot.Replace('\\', '/').TrimEnd('/');

            return normalizedOutputRoot == LEGACY_RESOURCES_OUTPUT_ROOT ? DEFAULT_OUTPUT_ROOT : normalizedOutputRoot;
        }

        private static string GetTempSceneFolder(string outputRoot)
        {
            return Path.Combine(outputRoot, TEMP_SCENE_FOLDER_NAME).Replace('\\', '/');
        }

        private static List<ChunkPrefabData> CollectValidChunks(IReadOnlyList<ChunkPrefabData> chunks)
        {
            List<ChunkPrefabData> validChunks = new List<ChunkPrefabData>();
            if (chunks == null)
            {
                return validChunks;
            }

            for (int i = 0; i < chunks.Count; i++)
            {
                ChunkPrefabData chunk = chunks[i];
                if (chunk == null || chunk.ChunkPrefab == null || validChunks.Contains(chunk))
                {
                    continue;
                }

                validChunks.Add(chunk);
            }

            return validChunks;
        }

        private static void PrepareChunkInstanceForBake(GameObject chunkInstance)
        {
            Renderer[] renderers = chunkInstance.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                GameObject rendererObject = renderers[i].gameObject;
                StaticEditorFlags flags = GameObjectUtility.GetStaticEditorFlags(rendererObject);
                flags |= StaticEditorFlags.ContributeGI;
                GameObjectUtility.SetStaticEditorFlags(rendererObject, flags);
            }

            Light[] lights = chunkInstance.GetComponentsInChildren<Light>(true);
            for (int i = 0; i < lights.Length; i++)
            {
                lights[i].enabled = true;
                lights[i].lightmapBakeType = LightmapBakeType.Baked;
            }
        }

        private static string GetSafeChunkId(ChunkPrefabData chunkData)
        {
            string chunkId = string.IsNullOrWhiteSpace(chunkData.ChunkId) ? chunkData.name : chunkData.ChunkId;
            foreach (char invalidChar in Path.GetInvalidFileNameChars())
            {
                chunkId = chunkId.Replace(invalidChar, '_');
            }

            return chunkId.Replace(' ', '_');
        }

        private static void EnsureDirectory(string assetPath)
        {
            if (Directory.Exists(assetPath))
            {
                return;
            }

            Directory.CreateDirectory(assetPath);
            AssetDatabase.Refresh();
        }

        private static string GetSceneTransformPath(Transform target)
        {
            Stack<string> pathParts = new Stack<string>();
            Transform current = target;
            while (current != null)
            {
                pathParts.Push(current.name);
                current = current.parent;
            }

            return string.Join("/", pathParts);
        }

        #endregion

        #region Nested Types

        private sealed class BakeSession
        {
            #region Private Fields

            private readonly List<ChunkPrefabData> _chunks;
            private readonly ChunkLightmapBakeOptions _options;
            private readonly SceneSetup[] _previousSceneSetup;
            private readonly Lightmapping.GIWorkflowMode _previousWorkflowMode;
            private readonly string _tempSceneFolder;
            private int _currentIndex = -1;
            private int _successCount;
            private bool _isWaitingForBake;
            private bool _cancelRequested;
            private bool _cancelSentToLightmapper;
            private bool _isFinished;
            private bool _restoreCompleted;
            private string _statusMessage = "Preparing bake.";
            private GameObject _currentChunkInstance;
            private Scene _currentBakeScene;
            private string _currentTempScenePath;

            #endregion

            #region Properties

            private int CompletedCount => Mathf.Clamp(_currentIndex + (_isWaitingForBake ? 0 : 1), 0, _chunks.Count);

            #endregion

            #region Constructors

            public BakeSession(List<ChunkPrefabData> chunks, ChunkLightmapBakeOptions options)
            {
                _chunks = chunks;
                _options = options;
                _previousSceneSetup = EditorSceneManager.GetSceneManagerSetup();
                _previousWorkflowMode = Lightmapping.giWorkflowMode;
                _tempSceneFolder = GetTempSceneFolder(_options.OutputRoot);
            }

            #endregion

            #region Public Methods

            public bool Update()
            {
                if (_isFinished)
                {
                    return true;
                }

                if (_cancelRequested && _isWaitingForBake)
                {
                    SendCancelToLightmapperIfNeeded();
                }

                if (_isWaitingForBake)
                {
                    return UpdateCurrentBake();
                }

                if (_cancelRequested)
                {
                    Finish($"Bake canceled. Completed {_successCount}/{_chunks.Count} chunks.", true);
                    return true;
                }

                return StartNextChunk();
            }

            public void RequestCancel()
            {
                _cancelRequested = true;
                _statusMessage = _isWaitingForBake ? "Cancel requested. Waiting for Unity lightmapper to stop..." : "Cancel requested.";
                SendCancelToLightmapperIfNeeded();
            }

            public void ForceFinish(bool restoreScene)
            {
                if (restoreScene)
                {
                    RestorePreviousEditorState();
                }

                _isFinished = true;
            }

            public ChunkLightmapBakeStatus CreateStatus(string overrideMessage = null)
            {
                float perChunkProgress = _isWaitingForBake && Lightmapping.isRunning ? Mathf.Clamp01(Lightmapping.buildProgress) : 0f;
                float completedProgress = _isWaitingForBake ? Mathf.Max(0, _currentIndex) + perChunkProgress : CompletedCount;
                float progress = _chunks.Count == 0 ? 0f : Mathf.Clamp01(completedProgress / _chunks.Count);
                if (_isFinished)
                {
                    progress = 1f;
                }

                return new ChunkLightmapBakeStatus(
                    !_isFinished,
                    _cancelRequested,
                    progress,
                    string.IsNullOrWhiteSpace(overrideMessage) ? _statusMessage : overrideMessage,
                    CompletedCount,
                    _chunks.Count,
                    _successCount);
            }

            #endregion

            #region Core Flow

            private bool StartNextChunk()
            {
                _currentIndex++;
                if (_currentIndex >= _chunks.Count)
                {
                    Finish($"Bake completed. Success {_successCount}/{_chunks.Count} chunks.", false);
                    return true;
                }

                ChunkPrefabData chunkData = _chunks[_currentIndex];
                if (chunkData == null || chunkData.ChunkPrefab == null)
                {
                    Debug.LogWarning($"[ChunkLightmapBaker] 유효하지 않은 청크를 건너뜁니다. Index={_currentIndex}");
                    return false;
                }

                try
                {
                    EnsureDirectory(_options.OutputRoot);
                    EnsureDirectory(_tempSceneFolder);
                    CreateBakeScene(chunkData);
                    Lightmapping.giWorkflowMode = Lightmapping.GIWorkflowMode.OnDemand;
                    _statusMessage = $"Baking {_currentIndex + 1}/{_chunks.Count}: {chunkData.name}";

                    if (!Lightmapping.BakeAsync())
                    {
                        Debug.LogError($"[ChunkLightmapBaker] '{chunkData.name}' 라이트맵 비동기 베이크 시작 실패");
                        CleanupCurrentChunk(false);
                        return false;
                    }

                    _isWaitingForBake = true;
                    _cancelSentToLightmapper = false;
                    Debug.Log($"[ChunkLightmapBaker] '{chunkData.name}' 라이트맵 비동기 베이크 시작");
                    return false;
                }
                catch (Exception exception)
                {
                    Debug.LogError($"[ChunkLightmapBaker] '{chunkData.name}' 라이트맵 베이크 준비 중 예외 발생: {exception}");
                    CleanupCurrentChunk(false);
                    return false;
                }
            }

            private bool UpdateCurrentBake()
            {
                if (Lightmapping.isRunning)
                {
                    _statusMessage = _cancelRequested
                        ? "Cancel requested. Waiting for Unity lightmapper to stop..."
                        : $"Baking {_currentIndex + 1}/{_chunks.Count}: {_chunks[_currentIndex].name} ({Lightmapping.buildProgress:P0})";
                    return false;
                }

                bool currentSuccess = !_cancelRequested;
                if (currentSuccess)
                {
                    currentSuccess = CompleteCurrentChunk();
                }
                else
                {
                    Debug.LogWarning($"[ChunkLightmapBaker] '{_chunks[_currentIndex].name}' 라이트맵 베이크가 취소되었습니다.");
                }

                CleanupCurrentChunk(currentSuccess);
                _isWaitingForBake = false;

                if (_cancelRequested)
                {
                    Finish($"Bake canceled. Completed {_successCount}/{_chunks.Count} chunks.", true);
                    return true;
                }

                return false;
            }

            private void Finish(string message, bool canceled)
            {
                _statusMessage = message;
                _cancelRequested |= canceled;
                RestorePreviousEditorState();
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                _isFinished = true;
                Debug.Log($"[ChunkLightmapBaker] {message}");
            }

            #endregion

            #region Scene Setup

            private void CreateBakeScene(ChunkPrefabData chunkData)
            {
                _currentChunkInstance = null;
                _currentBakeScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                EditorSceneManager.SetActiveScene(_currentBakeScene);

                if (!string.IsNullOrWhiteSpace(_options.ReferenceScenePath))
                {
                    CopyReferenceSceneLighting(_options.ReferenceScenePath, _currentBakeScene);
                }

                string safeChunkId = GetSafeChunkId(chunkData);
                _currentTempScenePath = Path.Combine(_tempSceneFolder, $"{safeChunkId}_Bake.unity").Replace('\\', '/');

                _currentChunkInstance = PrefabUtility.InstantiatePrefab(chunkData.ChunkPrefab, _currentBakeScene) as GameObject;
                if (_currentChunkInstance == null)
                {
                    throw new InvalidOperationException($"'{chunkData.name}' 프리팹 인스턴스 생성 실패");
                }

                _currentChunkInstance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                PrepareChunkInstanceForBake(_currentChunkInstance);
                EditorSceneManager.SaveScene(_currentBakeScene, _currentTempScenePath);
            }

            private void CopyReferenceSceneLighting(string referenceScenePath, Scene bakeScene)
            {
                if (!File.Exists(referenceScenePath))
                {
                    Debug.LogWarning($"[ChunkLightmapBaker] 기준 씬을 찾지 못했습니다: {referenceScenePath}");
                    return;
                }

                Scene referenceScene = EditorSceneManager.OpenScene(referenceScenePath, OpenSceneMode.Additive);
                try
                {
                    EditorSceneManager.SetActiveScene(referenceScene);
                    RenderSettingsSnapshot renderSettingsSnapshot = RenderSettingsSnapshot.Capture();
                    LightingSettings lightingSettings = Lightmapping.GetLightingSettingsForScene(referenceScene);
                    Dictionary<string, Light> copiedLightsByPath = CopyReferenceEnvironmentObjects(referenceScene, bakeScene);

                    EditorSceneManager.SetActiveScene(bakeScene);
                    if (lightingSettings != null)
                    {
                        Lightmapping.SetLightingSettingsForScene(bakeScene, lightingSettings);
                    }

                    renderSettingsSnapshot.Apply(copiedLightsByPath);
                }
                finally
                {
                    EditorSceneManager.SetActiveScene(bakeScene);
                    EditorSceneManager.CloseScene(referenceScene, true);
                }
            }

            private Dictionary<string, Light> CopyReferenceEnvironmentObjects(Scene referenceScene, Scene bakeScene)
            {
                Dictionary<string, Light> copiedLightsByPath = new Dictionary<string, Light>(StringComparer.Ordinal);
                GameObject[] rootObjects = referenceScene.GetRootGameObjects();
                for (int i = 0; i < rootObjects.Length; i++)
                {
                    GameObject rootObject = rootObjects[i];
                    if (rootObject == null || !ContainsBakeEnvironmentComponent(rootObject))
                    {
                        continue;
                    }

                    GameObject copiedRoot = UnityEngine.Object.Instantiate(rootObject);
                    copiedRoot.name = rootObject.name;
                    SceneManager.MoveGameObjectToScene(copiedRoot, bakeScene);
                    StripNonBakeEnvironmentComponents(copiedRoot);
                    RegisterCopiedLights(copiedRoot, copiedLightsByPath);
                }

                return copiedLightsByPath;
            }

            private void CleanupCurrentChunk(bool success)
            {
                if (success)
                {
                    _successCount++;
                    AssetDatabase.SaveAssets();
                    AssetDatabase.Refresh();
                }

                _currentChunkInstance = null;
                _currentTempScenePath = string.Empty;
            }

            private bool CompleteCurrentChunk()
            {
                ChunkPrefabData chunkData = _chunks[_currentIndex];
                try
                {
                    EditorSceneManager.SaveScene(_currentBakeScene, _currentTempScenePath);
                    AssetDatabase.Refresh();
                    ChunkLightmapDataBuilder.BuildOrUpdate(chunkData, _currentChunkInstance, _options.OutputRoot);
                    Debug.Log($"[ChunkLightmapBaker] '{chunkData.name}' 라이트맵 데이터 생성 완료");
                    return true;
                }
                catch (Exception exception)
                {
                    Debug.LogError($"[ChunkLightmapBaker] '{chunkData.name}' 라이트맵 데이터 생성 중 예외 발생: {exception}");
                    return false;
                }
            }

            private void RestorePreviousEditorState()
            {
                if (_restoreCompleted)
                {
                    return;
                }

                _restoreCompleted = true;
                if (Lightmapping.isRunning)
                {
                    Lightmapping.Cancel();
                }

                Lightmapping.giWorkflowMode = _previousWorkflowMode;
                if (_previousSceneSetup != null && _previousSceneSetup.Length > 0)
                {
                    try
                    {
                        EditorSceneManager.RestoreSceneManagerSetup(_previousSceneSetup);
                    }
                    catch (Exception exception)
                    {
                        Debug.LogWarning($"[ChunkLightmapBaker] 이전 씬 구성을 복원하지 못했습니다: {exception.Message}");
                    }
                }
            }

            #endregion

            #region Helper Methods

            private void SendCancelToLightmapperIfNeeded()
            {
                if (_cancelSentToLightmapper || !Lightmapping.isRunning)
                {
                    return;
                }

                _cancelSentToLightmapper = true;
                Lightmapping.Cancel();
            }

            private static bool ContainsBakeEnvironmentComponent(GameObject rootObject)
            {
                return rootObject.GetComponentInChildren<Light>(true) != null
                    || rootObject.GetComponentInChildren<ReflectionProbe>(true) != null
                    || rootObject.GetComponentInChildren<LightProbeGroup>(true) != null
                    || rootObject.GetComponentInChildren<Volume>(true) != null;
            }

            private static void StripNonBakeEnvironmentComponents(GameObject rootObject)
            {
                Component[] components = rootObject.GetComponentsInChildren<Component>(true);
                for (int i = components.Length - 1; i >= 0; i--)
                {
                    Component component = components[i];
                    if (component == null
                        || component is Transform
                        || component is Light
                        || component is ReflectionProbe
                        || component is LightProbeGroup
                        || component is Volume)
                    {
                        continue;
                    }

                    UnityEngine.Object.DestroyImmediate(component);
                }
            }

            private static void RegisterCopiedLights(GameObject copiedRoot, Dictionary<string, Light> copiedLightsByPath)
            {
                Light[] copiedLights = copiedRoot.GetComponentsInChildren<Light>(true);
                for (int i = 0; i < copiedLights.Length; i++)
                {
                    Light copiedLight = copiedLights[i];
                    string path = GetSceneTransformPath(copiedLight.transform);
                    if (!copiedLightsByPath.ContainsKey(path))
                    {
                        copiedLightsByPath.Add(path, copiedLight);
                    }
                }
            }

            #endregion
        }

        private sealed class RenderSettingsSnapshot
        {
            #region Fields

            public AmbientMode AmbientMode;
            public Color AmbientSkyColor;
            public Color AmbientEquatorColor;
            public Color AmbientGroundColor;
            public float AmbientIntensity;
            public Color AmbientLight;
            public Color SubtractiveShadowColor;
            public Material Skybox;
            public bool Fog;
            public Color FogColor;
            public FogMode FogMode;
            public float FogDensity;
            public float FogStartDistance;
            public float FogEndDistance;
            public DefaultReflectionMode DefaultReflectionMode;
            public int DefaultReflectionResolution;
            public int ReflectionBounces;
            public float ReflectionIntensity;
            public Cubemap CustomReflection;
            public float HaloStrength;
            public float FlareStrength;
            public float FlareFadeSpeed;
            public string SunPath;

            #endregion

            #region Public Methods

            public static RenderSettingsSnapshot Capture()
            {
                return new RenderSettingsSnapshot
                {
                    AmbientMode = RenderSettings.ambientMode,
                    AmbientSkyColor = RenderSettings.ambientSkyColor,
                    AmbientEquatorColor = RenderSettings.ambientEquatorColor,
                    AmbientGroundColor = RenderSettings.ambientGroundColor,
                    AmbientIntensity = RenderSettings.ambientIntensity,
                    AmbientLight = RenderSettings.ambientLight,
                    SubtractiveShadowColor = RenderSettings.subtractiveShadowColor,
                    Skybox = RenderSettings.skybox,
                    Fog = RenderSettings.fog,
                    FogColor = RenderSettings.fogColor,
                    FogMode = RenderSettings.fogMode,
                    FogDensity = RenderSettings.fogDensity,
                    FogStartDistance = RenderSettings.fogStartDistance,
                    FogEndDistance = RenderSettings.fogEndDistance,
                    DefaultReflectionMode = RenderSettings.defaultReflectionMode,
                    DefaultReflectionResolution = RenderSettings.defaultReflectionResolution,
                    ReflectionBounces = RenderSettings.reflectionBounces,
                    ReflectionIntensity = RenderSettings.reflectionIntensity,
                    CustomReflection = GetSafeCustomReflection(),
                    HaloStrength = RenderSettings.haloStrength,
                    FlareStrength = RenderSettings.flareStrength,
                    FlareFadeSpeed = RenderSettings.flareFadeSpeed,
                    SunPath = RenderSettings.sun != null ? GetSceneTransformPath(RenderSettings.sun.transform) : string.Empty
                };
            }

            public void Apply(IReadOnlyDictionary<string, Light> copiedLightsByPath)
            {
                RenderSettings.ambientMode = AmbientMode;
                RenderSettings.ambientSkyColor = AmbientSkyColor;
                RenderSettings.ambientEquatorColor = AmbientEquatorColor;
                RenderSettings.ambientGroundColor = AmbientGroundColor;
                RenderSettings.ambientIntensity = AmbientIntensity;
                RenderSettings.ambientLight = AmbientLight;
                RenderSettings.subtractiveShadowColor = SubtractiveShadowColor;
                RenderSettings.skybox = Skybox;
                RenderSettings.fog = Fog;
                RenderSettings.fogColor = FogColor;
                RenderSettings.fogMode = FogMode;
                RenderSettings.fogDensity = FogDensity;
                RenderSettings.fogStartDistance = FogStartDistance;
                RenderSettings.fogEndDistance = FogEndDistance;
                RenderSettings.defaultReflectionMode = DefaultReflectionMode;
                RenderSettings.defaultReflectionResolution = DefaultReflectionResolution;
                RenderSettings.reflectionBounces = ReflectionBounces;
                RenderSettings.reflectionIntensity = ReflectionIntensity;
                RenderSettings.customReflection = CustomReflection;
                RenderSettings.haloStrength = HaloStrength;
                RenderSettings.flareStrength = FlareStrength;
                RenderSettings.flareFadeSpeed = FlareFadeSpeed;
                RenderSettings.sun = !string.IsNullOrWhiteSpace(SunPath) && copiedLightsByPath != null && copiedLightsByPath.TryGetValue(SunPath, out Light copiedSun)
                    ? copiedSun
                    : null;
            }

            #endregion

            #region Helper Methods

            private static Cubemap GetSafeCustomReflection()
            {
                try
                {
                    return RenderSettings.customReflection;
                }
                catch (ArgumentException)
                {
                    // Unity는 Custom Reflection 슬롯이 Cubemap이 아닌 에셋을 가리키면 null 대신 예외를 던집니다.
                    // 베이크 기준 씬의 반사 설정이 깨져 있어도 청크 라이트맵 베이크 자체는 계속 진행합니다.
                    return null;
                }
            }

            #endregion
        }

        #endregion
    }
}
