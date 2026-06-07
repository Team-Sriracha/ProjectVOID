using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectVoid.Map;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectVoid.Editor.Map
{
    /// <summary>
    /// 청크 프리팹 내부의 정적 시각 메시를 머티리얼 단위로 결합하는 에디터 도구 창입니다.
    /// </summary>
    public class ChunkStaticMeshCombineWindow : EditorWindow
    {
        #region Constants

        private const string DEFAULT_OUTPUT_ROOT = "Assets/Prefab/ProcGen/Chunk/Optimized";
        private const string DEFAULT_EXCLUDE_KEYWORDS = "Door,Trigger,Spawn,Collider,Blocking,Loot,Mob,Player,NavMesh,VFX,Dynamic";

        #endregion

        #region Serialized Fields

        [SerializeField] private MapGenerationSettings _mapSettings;
        [SerializeField] private string _outputRoot = DEFAULT_OUTPUT_ROOT;
        [SerializeField] private bool _assignCombinedPrefabToChunkData = true;
        [SerializeField] private bool _disableSourceRenderers = true;
        [SerializeField] private bool _includeInactiveRenderers;
        [SerializeField] private bool _makeMeshesReadable = true;
        [SerializeField] private bool _overwriteExisting = true;
        [SerializeField] private string _excludeKeywords = DEFAULT_EXCLUDE_KEYWORDS;

        #endregion

        #region Private Fields

        private Vector2 _scrollPosition;

        #endregion

        #region Menu Items

        [MenuItem("Project VOID/Map/Chunk Static Mesh Combine")]
        private static void OpenWindow()
        {
            ChunkStaticMeshCombineWindow window = GetWindow<ChunkStaticMeshCombineWindow>("Chunk Static Mesh Combine");
            window.minSize = new Vector2(520f, 420f);
            window.Show();
        }

        #endregion

        #region Unity Lifecycle

        private void OnGUI()
        {
            _scrollPosition = EditorGUILayout.BeginScrollView(_scrollPosition);

            EditorGUILayout.LabelField("Chunk Static Mesh Combine", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Creates optimized prefab copies by combining static visual MeshRenderers inside each chunk prefab. " +
                "Original prefabs are preserved. Door, trigger, spawn, collider, light, VFX, and scripted objects are kept separate.",
                MessageType.Info);

            DrawSettings();
            EditorGUILayout.Space(8f);
            DrawSelectionActions();
            EditorGUILayout.Space(8f);
            DrawMapSettingsActions();

            EditorGUILayout.EndScrollView();
        }

        #endregion

        #region GUI Methods

        private void DrawSettings()
        {
            EditorGUILayout.LabelField("Settings", EditorStyles.boldLabel);
            _outputRoot = EditorGUILayout.TextField("Output Root", GetOutputRoot());
            _assignCombinedPrefabToChunkData = EditorGUILayout.Toggle("Assign To Chunk Data", _assignCombinedPrefabToChunkData);
            _disableSourceRenderers = EditorGUILayout.Toggle("Disable Source Renderers", _disableSourceRenderers);
            _includeInactiveRenderers = EditorGUILayout.Toggle("Include Inactive Renderers", _includeInactiveRenderers);
            _makeMeshesReadable = EditorGUILayout.Toggle("Make Meshes Readable", _makeMeshesReadable);
            _overwriteExisting = EditorGUILayout.Toggle("Overwrite Existing", _overwriteExisting);
            _excludeKeywords = EditorGUILayout.TextField("Exclude Keywords", _excludeKeywords);

            EditorGUILayout.Space(4f);
            _mapSettings = (MapGenerationSettings)EditorGUILayout.ObjectField(
                "Map Settings",
                _mapSettings,
                typeof(MapGenerationSettings),
                false);
        }

        private void DrawSelectionActions()
        {
            EditorGUILayout.LabelField("Selected Assets", EditorStyles.boldLabel);
            List<ChunkPrefabData> selectedChunks = GetSelectedChunkData();
            List<GameObject> selectedPrefabs = GetSelectedPrefabAssets();

            EditorGUILayout.LabelField("Selected ChunkPrefabData", selectedChunks.Count.ToString());
            EditorGUILayout.LabelField("Selected Prefabs", selectedPrefabs.Count.ToString());

            using (new EditorGUI.DisabledScope(selectedChunks.Count == 0))
            {
                if (GUILayout.Button("Combine Selected ChunkPrefabData"))
                {
                    CombineChunkDataList(selectedChunks);
                }
            }

            using (new EditorGUI.DisabledScope(selectedPrefabs.Count == 0))
            {
                if (GUILayout.Button("Combine Selected Prefabs Only"))
                {
                    CombinePrefabList(selectedPrefabs);
                }
            }
        }

        private void DrawMapSettingsActions()
        {
            EditorGUILayout.LabelField("MapGenerationSettings Chunk Pool", EditorStyles.boldLabel);
            List<ChunkPrefabData> chunks = CollectChunksFromSettings(_mapSettings);
            EditorGUILayout.LabelField("Chunks Collected From Settings", chunks.Count.ToString());

            using (new EditorGUI.DisabledScope(_mapSettings == null || chunks.Count == 0))
            {
                if (GUILayout.Button("Combine All Chunks From Settings"))
                {
                    bool confirmed = EditorUtility.DisplayDialog(
                        "Combine All Chunks",
                        $"Create optimized prefab copies for {chunks.Count} chunks? Existing ChunkLightmapData references will be cleared when assigning optimized prefabs.",
                        "Combine",
                        "Cancel");

                    if (confirmed)
                    {
                        CombineChunkDataList(chunks);
                    }
                }
            }
        }

        #endregion

        #region Combine Methods

        private void CombineChunkDataList(IReadOnlyList<ChunkPrefabData> chunks)
        {
            ChunkStaticMeshCombineOptions options = CreateOptions();
            int successCount = 0;

            try
            {
                for (int i = 0; i < chunks.Count; i++)
                {
                    ChunkPrefabData chunkData = chunks[i];
                    EditorUtility.DisplayProgressBar(
                        "Chunk Static Mesh Combine",
                        chunkData != null ? chunkData.name : "Null Chunk",
                        chunks.Count == 0 ? 1f : (float)i / chunks.Count);

                    ChunkStaticMeshCombineResult result = ChunkStaticMeshCombiner.CombineChunkData(chunkData, options, _assignCombinedPrefabToChunkData);
                    if (result.Success)
                    {
                        successCount++;
                    }
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }

            Debug.Log($"[ChunkStaticMeshCombineWindow] ChunkPrefabData 결합 완료: {successCount}/{chunks.Count}");
        }

        private void CombinePrefabList(IReadOnlyList<GameObject> prefabs)
        {
            ChunkStaticMeshCombineOptions options = CreateOptions();
            int successCount = 0;

            try
            {
                for (int i = 0; i < prefabs.Count; i++)
                {
                    GameObject prefab = prefabs[i];
                    EditorUtility.DisplayProgressBar(
                        "Chunk Static Mesh Combine",
                        prefab != null ? prefab.name : "Null Prefab",
                        prefabs.Count == 0 ? 1f : (float)i / prefabs.Count);

                    ChunkStaticMeshCombineResult result = ChunkStaticMeshCombiner.CombinePrefab(prefab, options);
                    if (result.Success)
                    {
                        successCount++;
                    }
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }

            Debug.Log($"[ChunkStaticMeshCombineWindow] 프리팹 결합 완료: {successCount}/{prefabs.Count}");
        }

        #endregion

        #region Helper Methods

        private ChunkStaticMeshCombineOptions CreateOptions()
        {
            return new ChunkStaticMeshCombineOptions(
                GetOutputRoot(),
                _disableSourceRenderers,
                _includeInactiveRenderers,
                _makeMeshesReadable,
                _overwriteExisting,
                ParseKeywords(_excludeKeywords));
        }

        private string GetOutputRoot()
        {
            return string.IsNullOrWhiteSpace(_outputRoot) ? DEFAULT_OUTPUT_ROOT : _outputRoot.Replace('\\', '/');
        }

        private static string[] ParseKeywords(string keywords)
        {
            if (string.IsNullOrWhiteSpace(keywords))
            {
                return Array.Empty<string>();
            }

            return keywords
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(keyword => keyword.Trim())
                .Where(keyword => !string.IsNullOrWhiteSpace(keyword))
                .ToArray();
        }

        private static List<ChunkPrefabData> GetSelectedChunkData()
        {
            List<ChunkPrefabData> chunks = new List<ChunkPrefabData>();
            UnityEngine.Object[] selectedObjects = Selection.objects;
            for (int i = 0; i < selectedObjects.Length; i++)
            {
                if (selectedObjects[i] is ChunkPrefabData chunkData && chunkData != null && !chunks.Contains(chunkData))
                {
                    chunks.Add(chunkData);
                }
            }

            return chunks;
        }

        private static List<GameObject> GetSelectedPrefabAssets()
        {
            List<GameObject> prefabs = new List<GameObject>();
            UnityEngine.Object[] selectedObjects = Selection.objects;
            for (int i = 0; i < selectedObjects.Length; i++)
            {
                if (selectedObjects[i] is not GameObject prefab || prefab == null || prefabs.Contains(prefab))
                {
                    continue;
                }

                string path = AssetDatabase.GetAssetPath(prefab);
                if (PrefabUtility.GetPrefabAssetType(prefab) == PrefabAssetType.NotAPrefab || !path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                prefabs.Add(prefab);
            }

            return prefabs;
        }

        private static List<ChunkPrefabData> CollectChunksFromSettings(MapGenerationSettings settings)
        {
            List<ChunkPrefabData> chunks = new List<ChunkPrefabData>();
            if (settings == null)
            {
                return chunks;
            }

            AddChunks(chunks, settings.CentralChunks);
            AddChunks(chunks, settings.NormalChunks);
            AddChunks(chunks, settings.SpecialChunks);
            return chunks;
        }

        private static void AddChunks(List<ChunkPrefabData> target, ChunkPrefabData[] source)
        {
            if (source == null)
            {
                return;
            }

            for (int i = 0; i < source.Length; i++)
            {
                ChunkPrefabData chunkData = source[i];
                if (chunkData == null || target.Contains(chunkData))
                {
                    continue;
                }

                target.Add(chunkData);
            }
        }

        #endregion
    }

    /// <summary>
    /// 청크 정적 메시 결합 옵션입니다.
    /// </summary>
    public readonly struct ChunkStaticMeshCombineOptions
    {
        #region Properties

        /// <summary>
        /// 결합 프리팹과 메시 에셋을 저장할 루트 경로입니다.
        /// </summary>
        public string OutputRoot { get; }

        /// <summary>
        /// 결합 성공 후 원본 Renderer를 비활성화할지 여부입니다.
        /// </summary>
        public bool DisableSourceRenderers { get; }

        /// <summary>
        /// 비활성 Renderer도 결합 후보로 포함할지 여부입니다.
        /// </summary>
        public bool IncludeInactiveRenderers { get; }

        /// <summary>
        /// 읽기 불가능한 모델 메시가 있으면 import setting을 읽기 가능으로 바꿀지 여부입니다.
        /// </summary>
        public bool MakeMeshesReadable { get; }

        /// <summary>
        /// 같은 출력 경로의 기존 에셋을 덮어쓸지 여부입니다.
        /// </summary>
        public bool OverwriteExisting { get; }

        /// <summary>
        /// 이름 경로에 포함되면 결합에서 제외할 키워드 목록입니다.
        /// </summary>
        public IReadOnlyList<string> ExcludeKeywords { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// 청크 정적 메시 결합 옵션을 생성합니다.
        /// </summary>
        public ChunkStaticMeshCombineOptions(
            string outputRoot,
            bool disableSourceRenderers,
            bool includeInactiveRenderers,
            bool makeMeshesReadable,
            bool overwriteExisting,
            IReadOnlyList<string> excludeKeywords)
        {
            OutputRoot = string.IsNullOrWhiteSpace(outputRoot) ? "Assets/Prefab/ProcGen/Chunk/Optimized" : outputRoot.Replace('\\', '/');
            DisableSourceRenderers = disableSourceRenderers;
            IncludeInactiveRenderers = includeInactiveRenderers;
            MakeMeshesReadable = makeMeshesReadable;
            OverwriteExisting = overwriteExisting;
            ExcludeKeywords = excludeKeywords ?? Array.Empty<string>();
        }

        #endregion
    }

    /// <summary>
    /// 청크 정적 메시 결합 결과입니다.
    /// </summary>
    public readonly struct ChunkStaticMeshCombineResult
    {
        #region Properties

        /// <summary>
        /// 결합 성공 여부입니다.
        /// </summary>
        public bool Success { get; }

        /// <summary>
        /// 생성된 프리팹 경로입니다.
        /// </summary>
        public string PrefabPath { get; }

        /// <summary>
        /// 생성된 결합 MeshRenderer 수입니다.
        /// </summary>
        public int CombinedRendererCount { get; }

        /// <summary>
        /// 결합에 포함된 원본 Renderer 수입니다.
        /// </summary>
        public int SourceRendererCount { get; }

        /// <summary>
        /// 결과 메시지입니다.
        /// </summary>
        public string Message { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// 청크 정적 메시 결합 결과를 생성합니다.
        /// </summary>
        public ChunkStaticMeshCombineResult(bool success, string prefabPath, int combinedRendererCount, int sourceRendererCount, string message)
        {
            Success = success;
            PrefabPath = prefabPath;
            CombinedRendererCount = combinedRendererCount;
            SourceRendererCount = sourceRendererCount;
            Message = message;
        }

        #endregion
    }

    /// <summary>
    /// 청크 프리팹 내부의 정적 시각 MeshRenderer를 머티리얼/렌더 상태 단위로 결합합니다.
    /// </summary>
    public static class ChunkStaticMeshCombiner
    {
        #region Constants

        private const string COMBINED_ROOT_NAME = "__CombinedStaticVisuals";
        private const string MESH_FOLDER_NAME = "Meshes";

        #endregion

        #region Public Methods

        /// <summary>
        /// ChunkPrefabData의 청크 프리팹을 결합 프리팹 사본으로 생성하고, 필요하면 ChunkPrefabData 참조를 갱신합니다.
        /// </summary>
        /// <param name="chunkData">대상 청크 데이터</param>
        /// <param name="options">결합 옵션</param>
        /// <param name="assignToChunkData">생성된 프리팹을 ChunkPrefabData에 반영할지 여부</param>
        /// <returns>결합 결과</returns>
        public static ChunkStaticMeshCombineResult CombineChunkData(
            ChunkPrefabData chunkData,
            ChunkStaticMeshCombineOptions options,
            bool assignToChunkData)
        {
            if (chunkData == null || chunkData.ChunkPrefab == null)
            {
                return Fail("ChunkPrefabData 또는 ChunkPrefab이 null입니다.");
            }

            ChunkStaticMeshCombineResult result = CombinePrefab(chunkData.ChunkPrefab, options, chunkData.ChunkId);
            if (!result.Success || !assignToChunkData)
            {
                return result;
            }

            GameObject combinedPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(result.PrefabPath);
            if (combinedPrefab == null)
            {
                return Fail($"생성된 결합 프리팹을 로드하지 못했습니다: {result.PrefabPath}");
            }

            AssignCombinedPrefab(chunkData, combinedPrefab);
            return result;
        }

        /// <summary>
        /// 프리팹을 정적 메시 결합 프리팹 사본으로 생성합니다.
        /// </summary>
        /// <param name="sourcePrefab">원본 프리팹</param>
        /// <param name="options">결합 옵션</param>
        /// <param name="outputNameOverride">출력 이름 재정의 값</param>
        /// <returns>결합 결과</returns>
        public static ChunkStaticMeshCombineResult CombinePrefab(
            GameObject sourcePrefab,
            ChunkStaticMeshCombineOptions options,
            string outputNameOverride = null)
        {
            if (sourcePrefab == null)
            {
                return Fail("원본 프리팹이 null입니다.");
            }

            string sourcePath = AssetDatabase.GetAssetPath(sourcePrefab);
            if (string.IsNullOrWhiteSpace(sourcePath) || !sourcePath.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
            {
                return Fail($"'{sourcePrefab.name}'은 프리팹 에셋이 아닙니다.");
            }

            string safeOutputName = GetSafeFileName(string.IsNullOrWhiteSpace(outputNameOverride) ? sourcePrefab.name : outputNameOverride);
            string outputRoot = NormalizeAssetPath(options.OutputRoot);
            string meshOutputRoot = $"{outputRoot}/{MESH_FOLDER_NAME}/{safeOutputName}";
            string outputPath = $"{outputRoot}/{safeOutputName}_Combined.prefab";

            EnsureAssetFolder(outputRoot);
            EnsureAssetFolder(meshOutputRoot);

            if (!options.OverwriteExisting)
            {
                outputPath = AssetDatabase.GenerateUniqueAssetPath(outputPath);
            }

            if (string.Equals(sourcePath, outputPath, StringComparison.OrdinalIgnoreCase))
            {
                outputPath = AssetDatabase.GenerateUniqueAssetPath($"{outputRoot}/{safeOutputName}_Combined_Copy.prefab");
            }

            if (options.OverwriteExisting && AssetDatabase.LoadAssetAtPath<GameObject>(outputPath) != null)
            {
                AssetDatabase.DeleteAsset(outputPath);
            }

            if (options.OverwriteExisting && AssetDatabase.IsValidFolder(meshOutputRoot))
            {
                DeleteFolderContents(meshOutputRoot);
            }

            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(sourcePath);
            try
            {
                Transform previousCombinedRoot = prefabRoot.transform.Find(COMBINED_ROOT_NAME);
                if (previousCombinedRoot != null)
                {
                    UnityEngine.Object.DestroyImmediate(previousCombinedRoot.gameObject);
                }

                List<RendererSource> sources = CollectSources(prefabRoot, options);
                if (sources.Count == 0)
                {
                    return Fail($"'{sourcePrefab.name}'에서 결합 가능한 정적 시각 Renderer를 찾지 못했습니다.");
                }

                GameObject combinedRoot = new GameObject(COMBINED_ROOT_NAME);
                combinedRoot.transform.SetParent(prefabRoot.transform, false);
                combinedRoot.isStatic = true;
                GameObjectUtility.SetStaticEditorFlags(
                    combinedRoot,
                    StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI | StaticEditorFlags.OccludeeStatic);

                Dictionary<CombineGroupKey, List<CombineInstance>> groups = BuildCombineGroups(combinedRoot.transform, sources, options);
                int combinedRendererCount = CreateCombinedRenderers(combinedRoot.transform, groups, meshOutputRoot, safeOutputName, options);
                if (combinedRendererCount == 0)
                {
                    UnityEngine.Object.DestroyImmediate(combinedRoot);
                    return Fail($"'{sourcePrefab.name}'에서 결합 Mesh를 생성하지 못했습니다.");
                }

                if (options.DisableSourceRenderers)
                {
                    DisableSourceRenderers(sources);
                }

                GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(prefabRoot, outputPath);
                if (savedPrefab == null)
                {
                    return Fail($"결합 프리팹 저장 실패: {outputPath}");
                }

                Debug.Log($"[ChunkStaticMeshCombiner] '{sourcePrefab.name}' 결합 완료: SourceRenderers={sources.Count}, CombinedRenderers={combinedRendererCount}, Output={outputPath}");
                return new ChunkStaticMeshCombineResult(true, outputPath, combinedRendererCount, sources.Count, "Success");
            }
            catch (Exception exception)
            {
                Debug.LogError($"[ChunkStaticMeshCombiner] '{sourcePrefab.name}' 결합 중 예외 발생: {exception}");
                return Fail(exception.Message);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        #endregion

        #region Source Collection

        private static List<RendererSource> CollectSources(GameObject prefabRoot, ChunkStaticMeshCombineOptions options)
        {
            MeshRenderer[] renderers = prefabRoot.GetComponentsInChildren<MeshRenderer>(options.IncludeInactiveRenderers);
            List<RendererSource> sources = new List<RendererSource>();

            for (int i = 0; i < renderers.Length; i++)
            {
                MeshRenderer renderer = renderers[i];
                if (!TryCreateSource(prefabRoot.transform, renderer, options, out RendererSource source))
                {
                    continue;
                }

                sources.Add(source);
            }

            return sources;
        }

        private static bool TryCreateSource(
            Transform root,
            MeshRenderer renderer,
            ChunkStaticMeshCombineOptions options,
            out RendererSource source)
        {
            source = default;
            Transform combinedRoot = root.Find(COMBINED_ROOT_NAME);
            if (renderer == null || renderer.transform == root || (combinedRoot != null && renderer.transform.IsChildOf(combinedRoot)))
            {
                return false;
            }

            if (!options.IncludeInactiveRenderers && (!renderer.enabled || !renderer.gameObject.activeInHierarchy))
            {
                return false;
            }

            if (IsExcludedByName(root, renderer.transform, options.ExcludeKeywords) || HasUnsafeComponent(renderer.gameObject))
            {
                return false;
            }

            MeshFilter meshFilter = renderer.GetComponent<MeshFilter>();
            if (meshFilter == null || meshFilter.sharedMesh == null || renderer.sharedMaterials == null || renderer.sharedMaterials.Length == 0)
            {
                return false;
            }

            Mesh mesh = meshFilter.sharedMesh;
            if (!mesh.isReadable && !EnsureMeshReadable(mesh, options.MakeMeshesReadable))
            {
                Debug.LogWarning($"[ChunkStaticMeshCombiner] 읽기 불가능한 Mesh를 건너뜁니다: {mesh.name} ({AssetDatabase.GetAssetPath(mesh)})");
                return false;
            }

            source = new RendererSource(renderer, meshFilter, mesh, renderer.sharedMaterials);
            return true;
        }

        private static bool IsExcludedByName(Transform root, Transform target, IReadOnlyList<string> keywords)
        {
            if (keywords == null || keywords.Count == 0)
            {
                return false;
            }

            Transform current = target;
            while (current != null && current != root.parent)
            {
                string name = current.name;
                for (int i = 0; i < keywords.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(keywords[i]) && name.IndexOf(keywords[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return true;
                    }
                }

                if (current == root)
                {
                    break;
                }

                current = current.parent;
            }

            return false;
        }

        private static bool HasUnsafeComponent(GameObject gameObject)
        {
            if (gameObject.GetComponent<Light>() != null
                || gameObject.GetComponent<ParticleSystem>() != null
                || gameObject.GetComponent<Animator>() != null
                || gameObject.GetComponent<Animation>() != null
                || gameObject.GetComponent<Rigidbody>() != null)
            {
                return true;
            }

            MonoBehaviour[] behaviours = gameObject.GetComponents<MonoBehaviour>();
            return behaviours.Any(behaviour => behaviour != null);
        }

        private static bool EnsureMeshReadable(Mesh mesh, bool makeReadable)
        {
            if (mesh == null || mesh.isReadable)
            {
                return mesh != null;
            }

            if (!makeReadable)
            {
                return false;
            }

            string meshPath = AssetDatabase.GetAssetPath(mesh);
            if (string.IsNullOrWhiteSpace(meshPath))
            {
                return false;
            }

            AssetImporter importer = AssetImporter.GetAtPath(meshPath);
            if (importer is not ModelImporter modelImporter)
            {
                return false;
            }

            modelImporter.isReadable = true;
            modelImporter.SaveAndReimport();
            return mesh.isReadable;
        }

        #endregion

        #region Combine Methods

        private static Dictionary<CombineGroupKey, List<CombineInstance>> BuildCombineGroups(
            Transform combinedRoot,
            IReadOnlyList<RendererSource> sources,
            ChunkStaticMeshCombineOptions options)
        {
            Dictionary<CombineGroupKey, List<CombineInstance>> groups = new Dictionary<CombineGroupKey, List<CombineInstance>>();

            for (int i = 0; i < sources.Count; i++)
            {
                RendererSource source = sources[i];
                Mesh mesh = source.Mesh;
                int subMeshCount = Mathf.Min(mesh.subMeshCount, source.Materials.Length);

                for (int subMeshIndex = 0; subMeshIndex < subMeshCount; subMeshIndex++)
                {
                    Material material = source.Materials[subMeshIndex];
                    if (material == null)
                    {
                        continue;
                    }

                    CombineGroupKey key = new CombineGroupKey(source.Renderer, material);
                    if (!groups.TryGetValue(key, out List<CombineInstance> instances))
                    {
                        instances = new List<CombineInstance>();
                        groups.Add(key, instances);
                    }

                    instances.Add(new CombineInstance
                    {
                        mesh = mesh,
                        subMeshIndex = subMeshIndex,
                        transform = combinedRoot.worldToLocalMatrix * source.Renderer.transform.localToWorldMatrix
                    });
                }
            }

            return groups;
        }

        private static int CreateCombinedRenderers(
            Transform combinedRoot,
            Dictionary<CombineGroupKey, List<CombineInstance>> groups,
            string meshOutputRoot,
            string safeOutputName,
            ChunkStaticMeshCombineOptions options)
        {
            int combinedRendererCount = 0;
            foreach (var pair in groups)
            {
                CombineGroupKey key = pair.Key;
                List<CombineInstance> instances = pair.Value;
                if (instances.Count == 0)
                {
                    continue;
                }

                Mesh combinedMesh = new Mesh
                {
                    name = $"{safeOutputName}_{GetSafeFileName(key.Material.name)}_{combinedRendererCount}_Combined"
                };

                int vertexCount = instances.Sum(instance => instance.mesh != null ? instance.mesh.vertexCount : 0);
                if (vertexCount > 65535)
                {
                    combinedMesh.indexFormat = IndexFormat.UInt32;
                }

                combinedMesh.CombineMeshes(instances.ToArray(), true, true, false);
                combinedMesh.RecalculateBounds();
                GenerateLightmapUvs(combinedMesh);

                string meshPath = $"{meshOutputRoot}/{combinedMesh.name}.asset";
                if (options.OverwriteExisting && AssetDatabase.LoadAssetAtPath<Mesh>(meshPath) != null)
                {
                    AssetDatabase.DeleteAsset(meshPath);
                }

                meshPath = options.OverwriteExisting ? meshPath : AssetDatabase.GenerateUniqueAssetPath(meshPath);
                AssetDatabase.CreateAsset(combinedMesh, meshPath);

                GameObject combinedObject = new GameObject($"Combined_{combinedRendererCount}_{GetSafeObjectName(key.Material.name)}");
                combinedObject.transform.SetParent(combinedRoot, false);
                combinedObject.layer = key.Layer;
                combinedObject.isStatic = true;
                GameObjectUtility.SetStaticEditorFlags(
                    combinedObject,
                    StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI | StaticEditorFlags.OccludeeStatic);

                MeshFilter meshFilter = combinedObject.AddComponent<MeshFilter>();
                meshFilter.sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);

                MeshRenderer meshRenderer = combinedObject.AddComponent<MeshRenderer>();
                meshRenderer.sharedMaterial = key.Material;
                ApplyRendererSettings(meshRenderer, key);
                combinedRendererCount++;
            }

            return combinedRendererCount;
        }

        private static void ApplyRendererSettings(MeshRenderer target, CombineGroupKey key)
        {
            target.shadowCastingMode = key.ShadowCastingMode;
            target.receiveShadows = key.ReceiveShadows;
            target.lightProbeUsage = key.LightProbeUsage;
            target.reflectionProbeUsage = key.ReflectionProbeUsage;
            target.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            target.renderingLayerMask = key.RenderingLayerMask;
            target.scaleInLightmap = key.ScaleInLightmap;
            target.receiveGI = key.ReceiveGI;
            target.stitchLightmapSeams = key.StitchLightmapSeams;
        }

        private static void GenerateLightmapUvs(Mesh mesh)
        {
            try
            {
                // 결합 Mesh는 원본 UV2가 서로 겹칠 수 있으므로 라이트맵 베이크 전에 전용 UV2를 다시 생성합니다.
                Unwrapping.GenerateSecondaryUVSet(mesh);
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[ChunkStaticMeshCombiner] '{mesh.name}' 라이트맵 UV 생성 실패. 기존 UV를 사용합니다. {exception.Message}");
            }
        }

        private static void DisableSourceRenderers(IReadOnlyList<RendererSource> sources)
        {
            for (int i = 0; i < sources.Count; i++)
            {
                if (sources[i].Renderer != null)
                {
                    sources[i].Renderer.enabled = false;
                }
            }
        }

        #endregion

        #region Asset Methods

        private static void AssignCombinedPrefab(ChunkPrefabData chunkData, GameObject combinedPrefab)
        {
            SerializedObject serializedChunk = new SerializedObject(chunkData);
            SerializedProperty chunkPrefabProperty = serializedChunk.FindProperty("_chunkPrefab");
            SerializedProperty lightmapDataProperty = serializedChunk.FindProperty("_lightmapData");

            if (chunkPrefabProperty == null)
            {
                Debug.LogWarning($"[ChunkStaticMeshCombiner] '{chunkData.name}'에서 _chunkPrefab 필드를 찾지 못했습니다.");
                return;
            }

            chunkPrefabProperty.objectReferenceValue = combinedPrefab;
            if (lightmapDataProperty != null)
            {
                // 프리팹 구조가 바뀌면 기존 라이트맵 Renderer 경로가 무효화되므로 반드시 재베이크해야 합니다.
                lightmapDataProperty.objectReferenceValue = null;
            }

            serializedChunk.ApplyModifiedProperties();
            EditorUtility.SetDirty(chunkData);
            Debug.Log($"[ChunkStaticMeshCombiner] '{chunkData.name}' ChunkPrefab을 결합 프리팹으로 갱신했습니다. 라이트맵은 재베이크해야 합니다.");
        }

        private static void EnsureAssetFolder(string folderPath)
        {
            string normalizedPath = NormalizeAssetPath(folderPath);
            if (AssetDatabase.IsValidFolder(normalizedPath))
            {
                return;
            }

            string[] parts = normalizedPath.Split('/');
            if (parts.Length == 0 || parts[0] != "Assets")
            {
                throw new InvalidOperationException($"Asset 경로는 Assets 하위여야 합니다: {folderPath}");
            }

            string current = "Assets";
            for (int i = 1; i < parts.Length; i++)
            {
                string next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }

                current = next;
            }
        }

        private static void DeleteFolderContents(string folderPath)
        {
            string[] assetPaths = AssetDatabase.FindAssets(string.Empty, new[] { folderPath })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => !string.IsNullOrWhiteSpace(path) && path != folderPath)
                .OrderByDescending(path => path.Length)
                .ToArray();

            for (int i = 0; i < assetPaths.Length; i++)
            {
                AssetDatabase.DeleteAsset(assetPaths[i]);
            }
        }

        #endregion

        #region String Methods

        private static ChunkStaticMeshCombineResult Fail(string message)
        {
            Debug.LogWarning($"[ChunkStaticMeshCombiner] {message}");
            return new ChunkStaticMeshCombineResult(false, string.Empty, 0, 0, message);
        }

        private static string NormalizeAssetPath(string path)
        {
            return string.IsNullOrWhiteSpace(path) ? "Assets/Prefab/ProcGen/Chunk/Optimized" : path.Replace('\\', '/').TrimEnd('/');
        }

        private static string GetSafeFileName(string value)
        {
            string result = string.IsNullOrWhiteSpace(value) ? "Chunk" : value;
            foreach (char invalidChar in Path.GetInvalidFileNameChars())
            {
                result = result.Replace(invalidChar, '_');
            }

            return result.Replace(' ', '_');
        }

        private static string GetSafeObjectName(string value)
        {
            string result = string.IsNullOrWhiteSpace(value) ? "Material" : value;
            foreach (char invalidChar in Path.GetInvalidFileNameChars())
            {
                result = result.Replace(invalidChar, '_');
            }

            return result.Replace(' ', '_');
        }

        #endregion

        #region Nested Types

        private readonly struct RendererSource
        {
            #region Fields

            public readonly MeshRenderer Renderer;
            public readonly MeshFilter MeshFilter;
            public readonly Mesh Mesh;
            public readonly Material[] Materials;

            #endregion

            #region Constructors

            public RendererSource(MeshRenderer renderer, MeshFilter meshFilter, Mesh mesh, Material[] materials)
            {
                Renderer = renderer;
                MeshFilter = meshFilter;
                Mesh = mesh;
                Materials = materials;
            }

            #endregion
        }

        private readonly struct CombineGroupKey : IEquatable<CombineGroupKey>
        {
            #region Fields

            public readonly Material Material;
            public readonly int Layer;
            public readonly ShadowCastingMode ShadowCastingMode;
            public readonly bool ReceiveShadows;
            public readonly LightProbeUsage LightProbeUsage;
            public readonly ReflectionProbeUsage ReflectionProbeUsage;
            public readonly uint RenderingLayerMask;
            public readonly float ScaleInLightmap;
            public readonly ReceiveGI ReceiveGI;
            public readonly bool StitchLightmapSeams;

            #endregion

            #region Constructors

            public CombineGroupKey(MeshRenderer renderer, Material material)
            {
                Material = material;
                Layer = renderer.gameObject.layer;
                ShadowCastingMode = renderer.shadowCastingMode;
                ReceiveShadows = renderer.receiveShadows;
                LightProbeUsage = renderer.lightProbeUsage;
                ReflectionProbeUsage = renderer.reflectionProbeUsage;
                RenderingLayerMask = renderer.renderingLayerMask;
                ScaleInLightmap = renderer.scaleInLightmap;
                ReceiveGI = renderer.receiveGI;
                StitchLightmapSeams = renderer.stitchLightmapSeams;
            }

            #endregion

            #region Equality

            public bool Equals(CombineGroupKey other)
            {
                return Material == other.Material
                    && Layer == other.Layer
                    && ShadowCastingMode == other.ShadowCastingMode
                    && ReceiveShadows == other.ReceiveShadows
                    && LightProbeUsage == other.LightProbeUsage
                    && ReflectionProbeUsage == other.ReflectionProbeUsage
                    && RenderingLayerMask == other.RenderingLayerMask
                    && Mathf.Approximately(ScaleInLightmap, other.ScaleInLightmap)
                    && ReceiveGI == other.ReceiveGI
                    && StitchLightmapSeams == other.StitchLightmapSeams;
            }

            public override bool Equals(object obj)
            {
                return obj is CombineGroupKey other && Equals(other);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int hashCode = Material != null ? Material.GetHashCode() : 0;
                    hashCode = (hashCode * 397) ^ Layer;
                    hashCode = (hashCode * 397) ^ (int)ShadowCastingMode;
                    hashCode = (hashCode * 397) ^ ReceiveShadows.GetHashCode();
                    hashCode = (hashCode * 397) ^ (int)LightProbeUsage;
                    hashCode = (hashCode * 397) ^ (int)ReflectionProbeUsage;
                    hashCode = (hashCode * 397) ^ RenderingLayerMask.GetHashCode();
                    hashCode = (hashCode * 397) ^ ScaleInLightmap.GetHashCode();
                    hashCode = (hashCode * 397) ^ (int)ReceiveGI;
                    hashCode = (hashCode * 397) ^ StitchLightmapSeams.GetHashCode();
                    return hashCode;
                }
            }

            #endregion
        }

        #endregion
    }
}
