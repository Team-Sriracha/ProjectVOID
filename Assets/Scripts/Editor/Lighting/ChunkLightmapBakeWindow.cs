using System.Collections.Generic;
using ProjectVoid.Map;
using UnityEditor;
using UnityEngine;

namespace ProjectVoid.Editor.Lighting
{
    /// <summary>
    /// 절차 생성 청크 프리팹용 라이트맵 베이크 도구 창입니다.
    /// </summary>
    public class ChunkLightmapBakeWindow : EditorWindow
    {
        #region Constants

        private const string DEFAULT_OUTPUT_ROOT = "Assets/Content/ChunkLightmaps";
        private const string LEGACY_RESOURCES_OUTPUT_ROOT = "Assets/Resources/ChunkLightmaps";

        #endregion

        #region Private Fields

        [SerializeField] private MapGenerationSettings _mapSettings;
        [SerializeField] private SceneAsset _referenceScene;
        [SerializeField] private string _outputRoot = DEFAULT_OUTPUT_ROOT;
        private Vector2 _scrollPosition;

        #endregion

        #region Menu Items

        [MenuItem("Project VOID/Lighting/Chunk Lightmap Bake")]
        private static void OpenWindow()
        {
            ChunkLightmapBakeWindow window = GetWindow<ChunkLightmapBakeWindow>("Chunk Lightmap Bake");
            window.minSize = new Vector2(460f, 380f);
            window.Show();
        }

        #endregion

        #region Unity Lifecycle

        private void OnEnable()
        {
            if (string.IsNullOrWhiteSpace(_outputRoot) || _outputRoot == LEGACY_RESOURCES_OUTPUT_ROOT)
            {
                _outputRoot = DEFAULT_OUTPUT_ROOT;
            }

            ChunkLightmapBaker.StatusChanged += Repaint;
        }

        private void OnDisable()
        {
            ChunkLightmapBaker.StatusChanged -= Repaint;
        }

        private void OnGUI()
        {
            _scrollPosition = EditorGUILayout.BeginScrollView(_scrollPosition);

            EditorGUILayout.LabelField("Chunk Lightmap Bake", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Bakes chunk prefabs one by one with Lightmapping.BakeAsync. " +
                "Use Reference Scene to copy gameplay lighting, RenderSettings, LightingSettings, Lights, Reflection Probes, Light Probe Groups, and Volumes. " +
                "For the first run, select only one small chunk and test before baking the full pool.",
                MessageType.Info);

            DrawSettingsSection();
            EditorGUILayout.Space(8f);
            DrawStatusSection();
            EditorGUILayout.Space(8f);
            DrawSelectionSection();
            EditorGUILayout.Space(8f);
            DrawMapSettingsSection();
            EditorGUILayout.Space(8f);
            DrawMaintenanceSection();

            EditorGUILayout.EndScrollView();
        }

        #endregion

        #region GUI Methods

        private void DrawSettingsSection()
        {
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

                _outputRoot = EditorGUILayout.TextField("Output Root", GetOutputRoot());
            }
        }

        private void DrawStatusSection()
        {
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

        private void DrawSelectionSection()
        {
            EditorGUILayout.LabelField("Selected Chunks", EditorStyles.boldLabel);
            List<ChunkPrefabData> selectedChunks = GetSelectedChunks();
            EditorGUILayout.LabelField($"Selected ChunkPrefabData: {selectedChunks.Count}");

            using (new EditorGUI.DisabledScope(ChunkLightmapBaker.IsRunning || selectedChunks.Count == 0))
            {
                if (GUILayout.Button("Bake Selected Chunks"))
                {
                    StartBakeWithConfirmation(selectedChunks, "selected chunks");
                }
            }
        }

        private void DrawMapSettingsSection()
        {
            EditorGUILayout.LabelField("MapGenerationSettings Chunk Pool", EditorStyles.boldLabel);
            List<ChunkPrefabData> settingsChunks = CollectChunksFromSettings(_mapSettings);
            EditorGUILayout.LabelField($"Chunks Collected From Settings: {settingsChunks.Count}");

            using (new EditorGUI.DisabledScope(ChunkLightmapBaker.IsRunning || _mapSettings == null || settingsChunks.Count == 0))
            {
                if (GUILayout.Button("Bake All Chunks From Settings"))
                {
                    StartBakeWithConfirmation(settingsChunks, "all chunks from settings");
                }
            }
        }

        private void DrawMaintenanceSection()
        {
            EditorGUILayout.LabelField("Maintenance", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(ChunkLightmapBaker.IsRunning))
            {
                if (GUILayout.Button("Delete Temporary Bake Scenes"))
                {
                    ChunkLightmapBaker.DeleteTemporaryBakeScenes(GetOutputRoot());
                }
            }
        }

        #endregion

        #region Helper Methods

        private void StartBakeWithConfirmation(IReadOnlyList<ChunkPrefabData> chunks, string label)
        {
            string referenceScenePath = GetReferenceScenePath();
            if (_referenceScene != null && string.IsNullOrWhiteSpace(referenceScenePath))
            {
                EditorUtility.DisplayDialog("Invalid Reference Scene", "Reference Scene must be a valid .unity scene asset.", "OK");
                return;
            }

            bool confirmed = chunks.Count <= 1 || EditorUtility.DisplayDialog(
                "Start Chunk Lightmap Bake",
                $"Start baking {chunks.Count} {label}? This can take a long time, but the window will remain cancellable.",
                "Start",
                "Cancel");

            if (!confirmed)
            {
                return;
            }

            ChunkLightmapBakeOptions options = new ChunkLightmapBakeOptions(GetOutputRoot(), referenceScenePath);
            ChunkLightmapBaker.StartBake(chunks, options);
        }

        private string GetReferenceScenePath()
        {
            if (_referenceScene == null)
            {
                return string.Empty;
            }

            string scenePath = AssetDatabase.GetAssetPath(_referenceScene);
            return scenePath.EndsWith(".unity", System.StringComparison.OrdinalIgnoreCase) ? scenePath : string.Empty;
        }

        private string GetOutputRoot()
        {
            return ChunkLightmapBaker.NormalizeOutputRoot(_outputRoot);
        }

        private static List<ChunkPrefabData> GetSelectedChunks()
        {
            List<ChunkPrefabData> chunks = new List<ChunkPrefabData>();
            Object[] selectedObjects = Selection.objects;
            for (int i = 0; i < selectedObjects.Length; i++)
            {
                if (selectedObjects[i] is ChunkPrefabData chunk && chunk != null && !chunks.Contains(chunk))
                {
                    chunks.Add(chunk);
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
                ChunkPrefabData chunk = source[i];
                if (chunk == null || target.Contains(chunk))
                {
                    continue;
                }

                target.Add(chunk);
            }
        }

        #endregion
    }
}
