using System.Collections.Generic;
using ProjectVoid.Map;
using UnityEngine;

namespace ProjectVoid.Lighting
{
    /// <summary>
    /// 런타임에 생성된 청크 인스턴스에 사전 베이크 라이트맵 데이터를 적용합니다.
    /// </summary>
    public static class ChunkLightmapApplier
    {
        #region Private Fields

        private static readonly HashSet<string> WarnedMissingDataChunkIds = new();
        private static readonly HashSet<string> WarnedMissingRendererPaths = new();

        #endregion

        #region Public Methods

        /// <summary>
        /// 청크 인스턴스에 대응하는 라이트맵 데이터를 적용합니다.
        /// </summary>
        /// <param name="chunkRoot">런타임에 생성된 청크 루트 GameObject</param>
        /// <param name="chunkData">청크 프리팹 데이터</param>
        /// <param name="settings">맵 생성 설정</param>
        /// <returns>하나 이상의 Renderer에 라이트맵을 적용했으면 true</returns>
        public static bool ApplyToChunk(GameObject chunkRoot, ChunkPrefabData chunkData, MapGenerationSettings settings)
        {
            if (chunkRoot == null || chunkData == null || settings == null)
            {
                return false;
            }

            if (!settings.EnableChunkLightmaps)
            {
                return false;
            }

            // Dedicated Server/Batch Mode에서는 화면 렌더링이 없으므로 라이트맵 텍스처 등록을 생략합니다.
            if (Application.isBatchMode)
            {
                return false;
            }

            ChunkLightmapData lightmapData = chunkData.LightmapData;
            if (lightmapData == null || !lightmapData.HasValidRuntimeData)
            {
                LogMissingDataOnce(chunkData, settings.LogChunkLightmapWarnings);
                return false;
            }

            int baseIndex = ChunkLightmapRegistry.RegisterChunkLightmaps(lightmapData, settings.LogChunkLightmapWarnings);
            if (baseIndex < 0)
            {
                return false;
            }

            int appliedCount = ApplyRendererBindings(chunkRoot.transform, lightmapData, baseIndex, settings.LogChunkLightmapWarnings);
            if (appliedCount <= 0)
            {
                return false;
            }

            if (settings.DisableChunkRealtimeLightsWhenLightmapped)
            {
                DisableRealtimeLights(chunkRoot);
            }

            return true;
        }

        /// <summary>
        /// 경고 중복 방지 캐시를 초기화합니다.
        /// </summary>
        public static void ResetWarnings()
        {
            WarnedMissingDataChunkIds.Clear();
            WarnedMissingRendererPaths.Clear();
        }

        #endregion

        #region Helper Methods

        private static int ApplyRendererBindings(Transform chunkRoot, ChunkLightmapData lightmapData, int baseIndex, bool logWarnings)
        {
            int appliedCount = 0;
            RendererLightmapBinding[] bindings = lightmapData.RendererBindings;

            for (int i = 0; i < bindings.Length; i++)
            {
                RendererLightmapBinding binding = bindings[i];
                if (binding.LocalLightmapIndex < 0 || binding.LocalLightmapIndex >= lightmapData.LightmapColorTextures.Length)
                {
                    LogWarning(logWarnings, $"[ChunkLightmapApplier] '{lightmapData.name}'의 Renderer 매핑 '{binding.RendererPath}'가 잘못된 로컬 라이트맵 인덱스를 참조합니다.");
                    continue;
                }

                Renderer renderer = FindRenderer(chunkRoot, binding.RendererPath);
                if (renderer == null)
                {
                    LogMissingRendererOnce(lightmapData, binding.RendererPath, logWarnings);
                    continue;
                }

                renderer.lightmapIndex = baseIndex + binding.LocalLightmapIndex;
                renderer.lightmapScaleOffset = binding.LightmapScaleOffset;
                appliedCount++;
            }

            return appliedCount;
        }

        private static Renderer FindRenderer(Transform chunkRoot, string rendererPath)
        {
            if (chunkRoot == null)
            {
                return null;
            }

            if (string.IsNullOrEmpty(rendererPath))
            {
                return chunkRoot.GetComponent<Renderer>();
            }

            if (rendererPath.Contains("["))
            {
                Transform indexedTransform = FindIndexedTransform(chunkRoot, rendererPath);
                return indexedTransform != null ? indexedTransform.GetComponent<Renderer>() : null;
            }

            Transform rendererTransform = chunkRoot.Find(rendererPath);
            return rendererTransform != null ? rendererTransform.GetComponent<Renderer>() : null;
        }

        private static Transform FindIndexedTransform(Transform root, string rendererPath)
        {
            string[] pathSegments = rendererPath.Split('/');
            Transform current = root;
            for (int i = 0; i < pathSegments.Length; i++)
            {
                if (!TryParseIndexedSegment(pathSegments[i], out string childName, out int siblingIndex))
                {
                    current = current.Find(pathSegments[i]);
                    if (current == null)
                    {
                        return null;
                    }

                    continue;
                }

                if (siblingIndex < 0 || siblingIndex >= current.childCount)
                {
                    return null;
                }

                Transform child = current.GetChild(siblingIndex);
                if (child.name != childName)
                {
                    return null;
                }

                current = child;
            }

            return current;
        }

        private static bool TryParseIndexedSegment(string segment, out string childName, out int siblingIndex)
        {
            childName = segment;
            siblingIndex = -1;

            if (string.IsNullOrWhiteSpace(segment) || !segment.EndsWith("]"))
            {
                return false;
            }

            int indexStart = segment.LastIndexOf('[');
            if (indexStart <= 0 || indexStart >= segment.Length - 2)
            {
                return false;
            }

            string indexText = segment.Substring(indexStart + 1, segment.Length - indexStart - 2);
            if (!int.TryParse(indexText, out siblingIndex))
            {
                siblingIndex = -1;
                return false;
            }

            childName = segment.Substring(0, indexStart);
            return true;
        }

        private static void DisableRealtimeLights(GameObject chunkRoot)
        {
            Light[] lights = chunkRoot.GetComponentsInChildren<Light>(true);
            for (int i = 0; i < lights.Length; i++)
            {
                lights[i].enabled = false;
            }
        }

        private static void LogMissingDataOnce(ChunkPrefabData chunkData, bool logWarnings)
        {
            if (!logWarnings)
            {
                return;
            }

            string chunkId = string.IsNullOrEmpty(chunkData.ChunkId) ? chunkData.name : chunkData.ChunkId;
            if (!WarnedMissingDataChunkIds.Add(chunkId))
            {
                return;
            }

            Debug.LogWarning($"[ChunkLightmapApplier] 청크 '{chunkId}'의 ChunkPrefabData에 라이트맵 데이터가 연결되지 않아 기존 실시간 라이트를 유지합니다.");
        }

        private static void LogMissingRendererOnce(ChunkLightmapData lightmapData, string rendererPath, bool logWarnings)
        {
            if (!logWarnings)
            {
                return;
            }

            string warningKey = $"{lightmapData.GetInstanceID()}:{rendererPath}";
            if (!WarnedMissingRendererPaths.Add(warningKey))
            {
                return;
            }

            Debug.LogWarning($"[ChunkLightmapApplier] '{lightmapData.name}'에서 Renderer 경로 '{rendererPath}'를 찾지 못했습니다.");
        }

        private static void LogWarning(bool logWarnings, string message)
        {
            if (!logWarnings)
            {
                return;
            }

            Debug.LogWarning(message);
        }

        #endregion
    }
}
