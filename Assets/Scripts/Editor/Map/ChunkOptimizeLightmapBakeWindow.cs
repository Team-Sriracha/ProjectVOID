using System;
using System.Collections.Generic;
using System.Linq;
using ProjectVoid.Editor.Lighting;
using ProjectVoid.Map;
using UnityEditor;
using UnityEngine;

namespace ProjectVoid.Editor.Map
{
    /// <summary>
    /// 청크 정적 메시 결합과 라이트맵 베이크를 같은 흐름에서 실행하는 통합 에디터 창입니다.
    /// </summary>
    public class ChunkOptimizeLightmapBakeWindow : EditorWindow
    {
        #region Constants

        private const string DEFAULT_COMBINE_OUTPUT_ROOT = "Assets/Prefab/ProcGen/Chunk/Optimized";
        private const string DEFAULT_LIGHTMAP_OUTPUT_ROOT = "Assets/Content/ChunkLightmaps";
        private const string DEFAULT_EXCLUDE_KEYWORDS = "Door,Trigger,Spawn,Collider,Blocking,Loot,Mob,Player,NavMesh,VFX,Dynamic";

        #endregion

        #region Serialized Fields

        [SerializeField] private MapGenerationSettings _mapSettings;
        [SerializeField] private SceneAsset _referenceScene;
        [SerializeField] private string _combineOutputRoot = DEFAULT_COMBINE_OUTPUT_ROOT;
        [SerializeField] private string _lightmapOutputRoot = DEFAULT_LIGHTMAP_OUTPUT_ROOT;
        [SerializeField] private bool _enableCombineBeforeBake = true;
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

        [MenuItem("Project VOID/Map/Chunk Optimize & Lightmap Bake")]
        private static void OpenWindow()
        {
            ChunkOptimizeLightmapBakeWindow window = GetWindow<ChunkOptimizeLightmapBakeWindow>("Chunk Optimize & Bake");
            window.minSize = new Vector2(560f, 520f);
            window.Show();
        }

        #endregion

        #region Unity Lifecycle

        private void OnEnable()
        {
            _lightmapOutputRoot = ChunkLightmapBaker.NormalizeOutputRoot(_lightmapOutputRoot);
            ChunkLightmapBaker.StatusChanged += Repaint;
        }

        private void OnDisable()
        {
            ChunkLightmapBaker.StatusChanged -= Repaint;
        }

        private void OnGUI()
        {
            _scrollPosition = EditorGUILayout.BeginScrollView(_scrollPosition);

            EditorGUILayout.LabelField("Chunk Optimize & Lightmap Bake", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Combines static visual meshes and bakes chunk lightmaps in one workflow. " +
                "Keep the individual Combine/Bake windows for troubleshooting, but use this window for the normal production flow.",
                MessageType.Info);

            DrawTargetSection();
            EditorGUILayout.Space(8f);
            DrawCombineSection();
            EditorGUILayout.Space(8f);
            DrawLightmapSection();
            EditorGUILayout.Space(8f);
            DrawBakeStatusSection();
            EditorGUILayout.Space(8f);
            DrawActionSection();

            EditorGUILayout.EndScrollView();
        }

        #endregion

        #region GUI Methods

        private void DrawTargetSection()
        {
            EditorGUILayout.LabelField("Target", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(ChunkLightmapBaker.IsRunning))
            {
                _mapSettings = (MapGenerationSettings)EditorGUILayout.ObjectField(
                    "Map Settings",
                    _mapSettings,
                    typeof(MapGenerationSettings),
                    false);

                _referenceScene = (SceneAsset)EditorGUILayout.ObjectField(
                    "Reference Scene",
                    _referenceScene,
                    typeof(SceneAsset),
                    false);
            }

            List<ChunkPrefabData> selectedChunks = GetSelectedChunks();
            List<ChunkPrefabData> settingsChunks = CollectChunksFromSettings(_mapSettings);
            EditorGUILayout.LabelField("Selected ChunkPrefabData", selectedChunks.Count.ToString());
            EditorGUILayout.LabelField("Chunks From Settings", settingsChunks.Count.ToString());
        }

        private void DrawCombineSection()
        {
            EditorGUILayout.LabelField("Static Mesh Combine", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(ChunkLightmapBaker.IsRunning))
            {
                _enableCombineBeforeBake = EditorGUILayout.Toggle("Enable Combine Before Bake", _enableCombineBeforeBake);
                _assignCombinedPrefabToChunkData = EditorGUILayout.Toggle("Assign To Chunk Data", _assignCombinedPrefabToChunkData);
                _disableSourceRenderers = EditorGUILayout.Toggle("Disable Source Renderers", _disableSourceRenderers);
                _includeInactiveRenderers = EditorGUILayout.Toggle("Include Inactive Renderers", _includeInactiveRenderers);
                _makeMeshesReadable = EditorGUILayout.Toggle("Make Meshes Readable", _makeMeshesReadable);
                _overwriteExisting = EditorGUILayout.Toggle("Overwrite Existing", _overwriteExisting);
                _combineOutputRoot = EditorGUILayout.TextField("Combine Output Root", GetCombineOutputRoot());
                _excludeKeywords = EditorGUILayout.TextField("Exclude Keywords", _excludeKeywords);
            }
        }

        private void DrawLightmapSection()
        {
            EditorGUILayout.LabelField("Lightmap Bake", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(ChunkLightmapBaker.IsRunning))
            {
                _lightmapOutputRoot = EditorGUILayout.TextField("Lightmap Output Root", GetLightmapOutputRoot());
            }

            EditorGUILayout.HelpBox(
                "Lightmap data is saved outside Resources and assigned directly to ChunkPrefabData. " +
                "If Combine is enabled, existing LightmapData is cleared and must be baked again.",
                MessageType.None);
        }

        private void DrawBakeStatusSection()
        {
            EditorGUILayout.LabelField("Bake Status", EditorStyles.boldLabel);
            ChunkLightmapBakeStatus status = ChunkLightmapBaker.GetStatus();
            Rect progressRect = GUILayoutUtility.GetRect(18f, 18f, "TextField");
            EditorGUI.ProgressBar(progressRect, status.Progress, status.Message);
            EditorGUILayout.LabelField("Chunks", $"{status.CompletedCount}/{status.TotalCount}");
            EditorGUILayout.LabelField("Success", status.SuccessCount.ToString());

            using (new EditorGUI.DisabledScope(!ChunkLightmapBaker.IsRunning))
            {
                if (GUILayout.Button(status.IsCancelRequested ? "Cancel Requested" : "Cancel Bake"))
                {
                    ChunkLightmapBaker.CancelActiveBake();
                }
            }
        }

        private void DrawActionSection()
        {
            EditorGUILayout.LabelField("Actions", EditorStyles.boldLabel);
            List<ChunkPrefabData> selectedChunks = GetSelectedChunks();
            List<ChunkPrefabData> settingsChunks = CollectChunksFromSettings(_mapSettings);

            using (new EditorGUI.DisabledScope(ChunkLightmapBaker.IsRunning || selectedChunks.Count == 0))
            {
                if (GUILayout.Button("Combine Selected Only"))
                {
                    CombineChunks(selectedChunks);
                }

                if (GUILayout.Button("Bake Selected Only"))
                {
                    StartBake(selectedChunks, "selected chunks", true);
                }

                if (GUILayout.Button("Combine + Bake Selected"))
                {
                    CombineThenBake(selectedChunks, "selected chunks");
                }
            }

            using (new EditorGUI.DisabledScope(ChunkLightmapBaker.IsRunning || _mapSettings == null || settingsChunks.Count == 0))
            {
                if (GUILayout.Button("Combine + Bake All From Settings"))
                {
                    CombineThenBake(settingsChunks, "all chunks from settings");
                }
            }
        }

        #endregion

        #region Action Methods

        private List<ChunkPrefabData> CombineChunks(IReadOnlyList<ChunkPrefabData> chunks)
        {
            List<ChunkPrefabData> validChunks = FilterValidChunks(chunks);
            List<ChunkPrefabData> combinedChunks = new List<ChunkPrefabData>();
            if (validChunks.Count == 0)
            {
                Debug.LogWarning("[ChunkOptimizeLightmapBakeWindow] 결합할 유효한 청크가 없습니다.");
                return combinedChunks;
            }

            ChunkStaticMeshCombineOptions options = CreateCombineOptions();
            try
            {
                for (int i = 0; i < validChunks.Count; i++)
                {
                    ChunkPrefabData chunkData = validChunks[i];
                    EditorUtility.DisplayProgressBar(
                        "Chunk Optimize & Lightmap Bake",
                        $"Combining {chunkData.name}",
                        (float)i / validChunks.Count);

                    ChunkStaticMeshCombineResult result = ChunkStaticMeshCombiner.CombineChunkData(
                        chunkData,
                        options,
                        _assignCombinedPrefabToChunkData);

                    if (result.Success)
                    {
                        combinedChunks.Add(chunkData);
                    }
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }

            Debug.Log($"[ChunkOptimizeLightmapBakeWindow] 정적 메시 결합 완료: {combinedChunks.Count}/{validChunks.Count}");
            return combinedChunks;
        }

        private void CombineThenBake(IReadOnlyList<ChunkPrefabData> chunks, string label)
        {
            List<ChunkPrefabData> targetChunks = FilterValidChunks(chunks);
            if (targetChunks.Count == 0)
            {
                Debug.LogWarning("[ChunkOptimizeLightmapBakeWindow] 처리할 유효한 청크가 없습니다.");
                return;
            }

            if (_enableCombineBeforeBake && !_assignCombinedPrefabToChunkData)
            {
                EditorUtility.DisplayDialog(
                    "Assign To Chunk Data Required",
                    "Combine + Bake requires Assign To Chunk Data. Otherwise the bake would still use the old chunk prefab instead of the combined prefab.",
                    "OK");
                return;
            }

            if (!ConfirmLongAction(targetChunks.Count, _enableCombineBeforeBake ? $"combine and bake {label}" : $"bake {label}"))
            {
                return;
            }

            List<ChunkPrefabData> bakeTargets = _enableCombineBeforeBake ? CombineChunks(targetChunks) : targetChunks;
            if (bakeTargets.Count == 0)
            {
                Debug.LogWarning("[ChunkOptimizeLightmapBakeWindow] 결합에 성공한 청크가 없어 베이크를 시작하지 않습니다.");
                return;
            }

            StartBake(bakeTargets, label, false);
        }

        private void StartBake(IReadOnlyList<ChunkPrefabData> chunks, string label, bool confirmBeforeBake)
        {
            List<ChunkPrefabData> validChunks = FilterValidChunks(chunks);
            if (validChunks.Count == 0)
            {
                Debug.LogWarning("[ChunkOptimizeLightmapBakeWindow] 베이크할 유효한 청크가 없습니다.");
                return;
            }

            string referenceScenePath = GetReferenceScenePath();
            if (_referenceScene != null && string.IsNullOrWhiteSpace(referenceScenePath))
            {
                EditorUtility.DisplayDialog("Invalid Reference Scene", "Reference Scene must be a valid .unity scene asset.", "OK");
                return;
            }

            if (confirmBeforeBake && !ConfirmLongAction(validChunks.Count, $"bake {label}"))
            {
                return;
            }

            ChunkLightmapBakeOptions options = new ChunkLightmapBakeOptions(GetLightmapOutputRoot(), referenceScenePath);
            bool started = ChunkLightmapBaker.StartBake(validChunks, options);
            if (!started)
            {
                Debug.LogWarning("[ChunkOptimizeLightmapBakeWindow] 청크 라이트맵 베이크를 시작하지 못했습니다.");
            }
        }

        #endregion

        #region Helper Methods

        private ChunkStaticMeshCombineOptions CreateCombineOptions()
        {
            return new ChunkStaticMeshCombineOptions(
                GetCombineOutputRoot(),
                _disableSourceRenderers,
                _includeInactiveRenderers,
                _makeMeshesReadable,
                _overwriteExisting,
                ParseKeywords(_excludeKeywords));
        }

        private string GetCombineOutputRoot()
        {
            return string.IsNullOrWhiteSpace(_combineOutputRoot)
                ? DEFAULT_COMBINE_OUTPUT_ROOT
                : _combineOutputRoot.Replace('\\', '/').TrimEnd('/');
        }

        private string GetLightmapOutputRoot()
        {
            return ChunkLightmapBaker.NormalizeOutputRoot(
                string.IsNullOrWhiteSpace(_lightmapOutputRoot) ? DEFAULT_LIGHTMAP_OUTPUT_ROOT : _lightmapOutputRoot);
        }

        private string GetReferenceScenePath()
        {
            if (_referenceScene == null)
            {
                return string.Empty;
            }

            string scenePath = AssetDatabase.GetAssetPath(_referenceScene);
            return scenePath.EndsWith(".unity", StringComparison.OrdinalIgnoreCase) ? scenePath : string.Empty;
        }

        private static bool ConfirmLongAction(int chunkCount, string actionLabel)
        {
            return chunkCount <= 1 || EditorUtility.DisplayDialog(
                "Chunk Optimize & Lightmap Bake",
                $"Start {actionLabel} for {chunkCount} chunks? This can take a long time.",
                "Start",
                "Cancel");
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

        private static List<ChunkPrefabData> GetSelectedChunks()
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

        private static List<ChunkPrefabData> FilterValidChunks(IReadOnlyList<ChunkPrefabData> chunks)
        {
            List<ChunkPrefabData> validChunks = new List<ChunkPrefabData>();
            if (chunks == null)
            {
                return validChunks;
            }

            for (int i = 0; i < chunks.Count; i++)
            {
                ChunkPrefabData chunkData = chunks[i];
                if (chunkData == null || chunkData.ChunkPrefab == null || validChunks.Contains(chunkData))
                {
                    continue;
                }

                validChunks.Add(chunkData);
            }

            return validChunks;
        }

        #endregion
    }
}
