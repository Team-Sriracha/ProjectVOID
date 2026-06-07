using System;
using UnityEngine;

namespace ProjectVoid.Lighting
{
    /// <summary>
    /// 청크 프리팹의 Renderer와 라이트맵 atlas 영역 매핑 정보입니다.
    /// </summary>
    [Serializable]
    public struct RendererLightmapBinding
    {
        #region Serialized Fields

        [Tooltip("청크 프리팹 루트 기준 Renderer Transform 경로입니다.")]
        [SerializeField] private string _rendererPath;

        [Tooltip("이 청크 라이트맵 데이터 안에서 참조하는 로컬 라이트맵 인덱스입니다.")]
        [SerializeField] private int _localLightmapIndex;

        [Tooltip("Renderer에 적용할 lightmapScaleOffset 값입니다.")]
        [SerializeField] private Vector4 _lightmapScaleOffset;

        #endregion

        #region Properties

        /// <summary>
        /// 청크 프리팹 루트 기준 Renderer Transform 경로를 반환합니다.
        /// </summary>
        public string RendererPath => _rendererPath;

        /// <summary>
        /// 청크 라이트맵 데이터 내부의 로컬 라이트맵 인덱스를 반환합니다.
        /// </summary>
        public int LocalLightmapIndex => _localLightmapIndex;

        /// <summary>
        /// Renderer에 적용할 라이트맵 UV scale/offset을 반환합니다.
        /// </summary>
        public Vector4 LightmapScaleOffset => _lightmapScaleOffset;

        #endregion

        #region Constructor

        /// <summary>
        /// Renderer 라이트맵 매핑 정보를 생성합니다.
        /// </summary>
        /// <param name="rendererPath">청크 프리팹 루트 기준 Renderer Transform 경로</param>
        /// <param name="localLightmapIndex">청크 라이트맵 데이터 내부의 로컬 라이트맵 인덱스</param>
        /// <param name="lightmapScaleOffset">Renderer에 적용할 라이트맵 UV scale/offset</param>
        public RendererLightmapBinding(string rendererPath, int localLightmapIndex, Vector4 lightmapScaleOffset)
        {
            _rendererPath = rendererPath;
            _localLightmapIndex = localLightmapIndex;
            _lightmapScaleOffset = lightmapScaleOffset;
        }

        #endregion
    }

    /// <summary>
    /// 절차 생성 청크에 런타임으로 복원할 사전 베이크 라이트맵 데이터입니다.
    /// </summary>
    [CreateAssetMenu(fileName = "ChunkLightmapData", menuName = "Project VOID/Lighting/Chunk Lightmap Data")]
    public class ChunkLightmapData : ScriptableObject
    {
        #region Serialized Fields

        [Header("청크 식별")]
        [Tooltip("이 라이트맵 데이터가 대응하는 청크 ID입니다.")]
        [SerializeField] private string _chunkId;

        [Tooltip("베이크 원본 청크 프리팹입니다. 검증 및 재베이크 편의를 위해 저장합니다.")]
        [SerializeField] private GameObject _sourcePrefab;

        [Header("라이트맵 텍스처")]
        [Tooltip("베이크된 컬러 라이트맵 텍스처 배열입니다.")]
        [SerializeField] private Texture2D[] _lightmapColorTextures = Array.Empty<Texture2D>();

        [Tooltip("베이크된 방향성 라이트맵 텍스처 배열입니다. 사용하지 않는 경우 null 항목일 수 있습니다.")]
        [SerializeField] private Texture2D[] _lightmapDirectionTextures = Array.Empty<Texture2D>();

        [Tooltip("베이크된 ShadowMask 텍스처 배열입니다. 사용하지 않는 경우 null 항목일 수 있습니다.")]
        [SerializeField] private Texture2D[] _shadowMaskTextures = Array.Empty<Texture2D>();

        [Header("Renderer 매핑")]
        [Tooltip("청크 프리팹 루트 기준 Renderer별 라이트맵 복원 정보입니다.")]
        [SerializeField] private RendererLightmapBinding[] _rendererBindings = Array.Empty<RendererLightmapBinding>();

        #endregion

        #region Properties

        /// <summary>
        /// 이 라이트맵 데이터가 대응하는 청크 ID를 반환합니다.
        /// </summary>
        public string ChunkId => _chunkId;

        /// <summary>
        /// 베이크 원본 청크 프리팹을 반환합니다.
        /// </summary>
        public GameObject SourcePrefab => _sourcePrefab;

        /// <summary>
        /// 베이크된 컬러 라이트맵 텍스처 배열을 반환합니다.
        /// </summary>
        public Texture2D[] LightmapColorTextures => _lightmapColorTextures;

        /// <summary>
        /// 베이크된 방향성 라이트맵 텍스처 배열을 반환합니다.
        /// </summary>
        public Texture2D[] LightmapDirectionTextures => _lightmapDirectionTextures;

        /// <summary>
        /// 베이크된 ShadowMask 텍스처 배열을 반환합니다.
        /// </summary>
        public Texture2D[] ShadowMaskTextures => _shadowMaskTextures;

        /// <summary>
        /// Renderer별 라이트맵 복원 정보를 반환합니다.
        /// </summary>
        public RendererLightmapBinding[] RendererBindings => _rendererBindings;

        /// <summary>
        /// 런타임 적용에 필요한 최소 데이터가 준비되었는지 반환합니다.
        /// </summary>
        public bool HasValidRuntimeData =>
            _lightmapColorTextures != null &&
            _lightmapColorTextures.Length > 0 &&
            _rendererBindings != null &&
            _rendererBindings.Length > 0;

        #endregion

#if UNITY_EDITOR
        #region Editor Methods

        /// <summary>
        /// 에디터 베이크 도구에서 추출한 라이트맵 데이터를 저장합니다.
        /// </summary>
        /// <param name="chunkId">청크 ID</param>
        /// <param name="sourcePrefab">베이크 원본 청크 프리팹</param>
        /// <param name="lightmapColorTextures">컬러 라이트맵 텍스처 배열</param>
        /// <param name="lightmapDirectionTextures">방향성 라이트맵 텍스처 배열</param>
        /// <param name="shadowMaskTextures">ShadowMask 텍스처 배열</param>
        /// <param name="rendererBindings">Renderer별 라이트맵 복원 정보</param>
        public void SetBakeData(
            string chunkId,
            GameObject sourcePrefab,
            Texture2D[] lightmapColorTextures,
            Texture2D[] lightmapDirectionTextures,
            Texture2D[] shadowMaskTextures,
            RendererLightmapBinding[] rendererBindings)
        {
            _chunkId = chunkId;
            _sourcePrefab = sourcePrefab;
            _lightmapColorTextures = lightmapColorTextures ?? Array.Empty<Texture2D>();
            _lightmapDirectionTextures = lightmapDirectionTextures ?? Array.Empty<Texture2D>();
            _shadowMaskTextures = shadowMaskTextures ?? Array.Empty<Texture2D>();
            _rendererBindings = rendererBindings ?? Array.Empty<RendererLightmapBinding>();
        }

        #endregion
#endif
    }
}
