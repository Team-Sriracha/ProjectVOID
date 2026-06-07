using System.Collections.Generic;
using UnityEngine;

namespace ProjectVoid.Lighting
{
    /// <summary>
    /// 절차 생성 청크 라이트맵을 현재 씬의 LightmapSettings 배열에 등록하고 재사용합니다.
    /// </summary>
    public static class ChunkLightmapRegistry
    {
        #region Private Fields

        private static readonly Dictionary<ChunkLightmapData, int> RegisteredBaseIndexes = new();
        private static LightmapData[] _originalLightmaps;
        private static bool _hasCapturedOriginalLightmaps;

        #endregion

        #region Public Methods

        /// <summary>
        /// 청크 라이트맵 데이터를 전역 LightmapSettings에 등록하고 시작 인덱스를 반환합니다.
        /// </summary>
        /// <param name="lightmapData">등록할 청크 라이트맵 데이터</param>
        /// <param name="logWarnings">오류 또는 누락 정보를 경고 로그로 출력할지 여부</param>
        /// <returns>전역 LightmapSettings 배열에서 이 청크 데이터가 시작되는 인덱스. 실패 시 -1</returns>
        public static int RegisterChunkLightmaps(ChunkLightmapData lightmapData, bool logWarnings)
        {
            if (lightmapData == null)
            {
                return -1;
            }

            if (RegisteredBaseIndexes.TryGetValue(lightmapData, out int registeredBaseIndex))
            {
                return registeredBaseIndex;
            }

            if (!lightmapData.HasValidRuntimeData)
            {
                LogWarning(logWarnings, $"[ChunkLightmapRegistry] '{lightmapData.name}' 라이트맵 데이터가 비어 있어 등록하지 않습니다.");
                return -1;
            }

            Texture2D[] colorTextures = lightmapData.LightmapColorTextures;
            if (colorTextures == null || colorTextures.Length == 0)
            {
                LogWarning(logWarnings, $"[ChunkLightmapRegistry] '{lightmapData.name}' 컬러 라이트맵 텍스처가 없습니다.");
                return -1;
            }

            CaptureOriginalLightmapsIfNeeded();

            LightmapData[] currentLightmaps = LightmapSettings.lightmaps ?? System.Array.Empty<LightmapData>();
            int baseIndex = currentLightmaps.Length;
            LightmapData[] combinedLightmaps = new LightmapData[currentLightmaps.Length + colorTextures.Length];

            for (int i = 0; i < currentLightmaps.Length; i++)
            {
                combinedLightmaps[i] = currentLightmaps[i];
            }

            for (int i = 0; i < colorTextures.Length; i++)
            {
                Texture2D colorTexture = colorTextures[i];
                if (colorTexture == null)
                {
                    LogWarning(logWarnings, $"[ChunkLightmapRegistry] '{lightmapData.name}'의 {i}번 컬러 라이트맵이 null입니다.");
                    return -1;
                }

                LightmapData runtimeLightmap = new LightmapData
                {
                    lightmapColor = colorTexture,
                    lightmapDir = GetTextureAt(lightmapData.LightmapDirectionTextures, i),
                    shadowMask = GetTextureAt(lightmapData.ShadowMaskTextures, i)
                };

                combinedLightmaps[baseIndex + i] = runtimeLightmap;
            }

            LightmapSettings.lightmaps = combinedLightmaps;
            RegisteredBaseIndexes[lightmapData] = baseIndex;
            return baseIndex;
        }

        /// <summary>
        /// 현재 맵 세션에서 추가한 청크 라이트맵 등록을 정리하고 기존 씬 라이트맵 상태를 복원합니다.
        /// </summary>
        public static void ResetChunkLightmaps()
        {
            if (_hasCapturedOriginalLightmaps)
            {
                LightmapSettings.lightmaps = _originalLightmaps ?? System.Array.Empty<LightmapData>();
            }

            RegisteredBaseIndexes.Clear();
            _originalLightmaps = null;
            _hasCapturedOriginalLightmaps = false;
        }

        #endregion

        #region Helper Methods

        private static void CaptureOriginalLightmapsIfNeeded()
        {
            if (_hasCapturedOriginalLightmaps)
            {
                return;
            }

            LightmapData[] currentLightmaps = LightmapSettings.lightmaps ?? System.Array.Empty<LightmapData>();
            _originalLightmaps = new LightmapData[currentLightmaps.Length];
            for (int i = 0; i < currentLightmaps.Length; i++)
            {
                _originalLightmaps[i] = currentLightmaps[i];
            }

            _hasCapturedOriginalLightmaps = true;
        }

        private static Texture2D GetTextureAt(Texture2D[] textures, int index)
        {
            if (textures == null || index < 0 || index >= textures.Length)
            {
                return null;
            }

            return textures[index];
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
