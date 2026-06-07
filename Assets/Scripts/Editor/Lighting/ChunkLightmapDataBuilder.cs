using System.Collections.Generic;
using System.IO;
using ProjectVoid.Lighting;
using ProjectVoid.Map;
using UnityEditor;
using UnityEngine;

namespace ProjectVoid.Editor.Lighting
{
    /// <summary>
    /// 베이크된 씬 인스턴스에서 청크 라이트맵 데이터를 추출해 ScriptableObject로 저장합니다.
    /// </summary>
    public static class ChunkLightmapDataBuilder
    {
        #region Public Methods

        /// <summary>
        /// 베이크된 청크 인스턴스의 Renderer 라이트맵 정보를 추출하고 에셋을 생성 또는 갱신합니다.
        /// </summary>
        /// <param name="chunkData">대상 청크 데이터</param>
        /// <param name="bakedInstance">베이크 완료된 청크 인스턴스</param>
        /// <param name="outputRoot">라이트맵 산출물 루트 경로</param>
        /// <returns>생성 또는 갱신된 청크 라이트맵 데이터</returns>
        public static ChunkLightmapData BuildOrUpdate(ChunkPrefabData chunkData, GameObject bakedInstance, string outputRoot)
        {
            if (chunkData == null || bakedInstance == null)
            {
                Debug.LogError("[ChunkLightmapDataBuilder] 청크 데이터 또는 베이크 인스턴스가 null입니다.");
                return null;
            }

            string chunkId = GetSafeChunkId(chunkData);
            string chunkOutputPath = Path.Combine(outputRoot, chunkId).Replace('\\', '/');
            EnsureDirectory(chunkOutputPath);

            LightmapData[] sceneLightmaps = LightmapSettings.lightmaps ?? System.Array.Empty<LightmapData>();
            Renderer[] renderers = bakedInstance.GetComponentsInChildren<Renderer>(true);
            Dictionary<int, int> localIndexBySceneIndex = new Dictionary<int, int>();
            List<RendererLightmapBinding> bindings = new List<RendererLightmapBinding>();

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null || renderer.lightmapIndex < 0 || renderer.lightmapIndex >= sceneLightmaps.Length)
                {
                    continue;
                }

                if (!localIndexBySceneIndex.TryGetValue(renderer.lightmapIndex, out int localIndex))
                {
                    localIndex = localIndexBySceneIndex.Count;
                    localIndexBySceneIndex.Add(renderer.lightmapIndex, localIndex);
                }

                string rendererPath = GetTransformPath(bakedInstance.transform, renderer.transform);
                bindings.Add(new RendererLightmapBinding(rendererPath, localIndex, renderer.lightmapScaleOffset));
            }

            if (bindings.Count == 0)
            {
                Debug.LogWarning($"[ChunkLightmapDataBuilder] '{chunkId}'에서 라이트맵이 할당된 Renderer를 찾지 못했습니다.");
            }

            Texture2D[] colorTextures = new Texture2D[localIndexBySceneIndex.Count];
            Texture2D[] directionTextures = new Texture2D[localIndexBySceneIndex.Count];
            Texture2D[] shadowMaskTextures = new Texture2D[localIndexBySceneIndex.Count];

            foreach (var pair in localIndexBySceneIndex)
            {
                int sceneIndex = pair.Key;
                int localIndex = pair.Value;
                LightmapData sourceLightmap = sceneLightmaps[sceneIndex];

                colorTextures[localIndex] = CopyLightmapTexture(sourceLightmap.lightmapColor, chunkOutputPath, chunkId, "Color", localIndex);
                directionTextures[localIndex] = CopyLightmapTexture(sourceLightmap.lightmapDir, chunkOutputPath, chunkId, "Direction", localIndex);
                shadowMaskTextures[localIndex] = CopyLightmapTexture(sourceLightmap.shadowMask, chunkOutputPath, chunkId, "ShadowMask", localIndex);
            }

            string dataAssetPath = Path.Combine(chunkOutputPath, $"{chunkId}_LightmapData.asset").Replace('\\', '/');
            ChunkLightmapData lightmapData = AssetDatabase.LoadAssetAtPath<ChunkLightmapData>(dataAssetPath);
            if (lightmapData == null)
            {
                lightmapData = ScriptableObject.CreateInstance<ChunkLightmapData>();
                AssetDatabase.CreateAsset(lightmapData, dataAssetPath);
            }

            lightmapData.SetBakeData(
                chunkId,
                chunkData.ChunkPrefab,
                colorTextures,
                directionTextures,
                shadowMaskTextures,
                bindings.ToArray());

            EditorUtility.SetDirty(lightmapData);
            AssignLightmapDataToChunk(chunkData, lightmapData);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[ChunkLightmapDataBuilder] '{chunkId}' 라이트맵 데이터 갱신 완료: Renderer={bindings.Count}, Lightmaps={colorTextures.Length}");
            return lightmapData;
        }

        #endregion

        #region Helper Methods

        private static string GetSafeChunkId(ChunkPrefabData chunkData)
        {
            string chunkId = string.IsNullOrWhiteSpace(chunkData.ChunkId) ? chunkData.name : chunkData.ChunkId;
            foreach (char invalidChar in Path.GetInvalidFileNameChars())
            {
                chunkId = chunkId.Replace(invalidChar, '_');
            }

            return chunkId.Replace(' ', '_');
        }

        private static string GetTransformPath(Transform root, Transform target)
        {
            if (root == target)
            {
                return string.Empty;
            }

            Stack<string> pathParts = new Stack<string>();
            Transform current = target;
            while (current != null && current != root)
            {
                pathParts.Push(GetIndexedPathSegment(current));
                current = current.parent;
            }

            return string.Join("/", pathParts);
        }

        private static string GetIndexedPathSegment(Transform target)
        {
            return $"{target.name}[{target.GetSiblingIndex()}]";
        }

        private static Texture2D CopyLightmapTexture(Texture2D sourceTexture, string outputPath, string chunkId, string suffix, int index)
        {
            if (sourceTexture == null)
            {
                return null;
            }

            string sourcePath = AssetDatabase.GetAssetPath(sourceTexture);
            if (string.IsNullOrEmpty(sourcePath))
            {
                Debug.LogWarning($"[ChunkLightmapDataBuilder] '{chunkId}' {suffix} 라이트맵 원본 경로를 찾지 못해 원본 텍스처 참조를 사용합니다.");
                return sourceTexture;
            }

            string extension = Path.GetExtension(sourcePath);
            if (string.IsNullOrEmpty(extension))
            {
                extension = ".exr";
            }

            string destinationPath = Path.Combine(outputPath, $"{chunkId}_Lightmap{suffix}_{index}{extension}").Replace('\\', '/');
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(destinationPath) != null)
            {
                AssetDatabase.DeleteAsset(destinationPath);
            }

            if (!AssetDatabase.CopyAsset(sourcePath, destinationPath))
            {
                Debug.LogWarning($"[ChunkLightmapDataBuilder] 라이트맵 복사 실패: {sourcePath} -> {destinationPath}. 원본 텍스처 참조를 사용합니다.");
                return sourceTexture;
            }

            AssetDatabase.ImportAsset(destinationPath);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(destinationPath);
        }

        private static void AssignLightmapDataToChunk(ChunkPrefabData chunkData, ChunkLightmapData lightmapData)
        {
            SerializedObject serializedChunk = new SerializedObject(chunkData);
            SerializedProperty lightmapDataProperty = serializedChunk.FindProperty("_lightmapData");
            if (lightmapDataProperty == null)
            {
                Debug.LogWarning($"[ChunkLightmapDataBuilder] '{chunkData.name}'에서 _lightmapData 필드를 찾지 못했습니다.");
                return;
            }

            lightmapDataProperty.objectReferenceValue = lightmapData;
            serializedChunk.ApplyModifiedProperties();
            EditorUtility.SetDirty(chunkData);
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

        #endregion
    }
}
