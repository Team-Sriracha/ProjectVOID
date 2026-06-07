using FishNet.Object;
using UnityEngine;

/// <summary>
/// 플레이어에 부착되는 시각 오브젝트의 부모 Transform을 해석합니다.
/// </summary>
public static class PlayerVisualAnchorUtility
{
    #region Constants

    private const string GRAPHICAL_ROOT_NAME = "GraphicalRoot";

    #endregion

    #region Public Methods

    /// <summary>
    /// 명시 앵커가 없거나 플레이어 루트/GraphicalRoot 외부로 지정된 경우 GraphicalRoot를 우선 반환합니다.
    /// </summary>
    /// <param name="root">플레이어 루트 또는 플레이어 하위 Transform입니다.</param>
    /// <param name="explicitAnchor">인스펙터에서 명시한 앵커입니다.</param>
    /// <returns>시각 오브젝트를 부착할 Transform입니다.</returns>
    public static Transform Resolve(Transform root, Transform explicitAnchor = null)
    {
        Transform graphicalRoot = ResolveGraphicalRoot(root);
        if (explicitAnchor != null && explicitAnchor != root)
        {
            if (graphicalRoot == null ||
                explicitAnchor == graphicalRoot ||
                explicitAnchor.IsChildOf(graphicalRoot))
            {
                return explicitAnchor;
            }

            return graphicalRoot;
        }

        if (graphicalRoot != null)
        {
            return graphicalRoot;
        }

        if (explicitAnchor != null)
        {
            return explicitAnchor;
        }

        return root;
    }

    /// <summary>
    /// NetworkObject의 GraphicalObject 설정과 하위 GraphicalRoot 이름을 기준으로 시각 루트를 찾습니다.
    /// </summary>
    /// <param name="root">검색 기준 Transform입니다.</param>
    /// <returns>찾은 GraphicalRoot Transform, 없으면 null입니다.</returns>
    public static Transform ResolveGraphicalRoot(Transform root)
    {
        if (root == null)
        {
            return null;
        }

        NetworkObject networkObject = root.GetComponent<NetworkObject>();
        if (networkObject == null)
        {
            networkObject = root.GetComponentInParent<NetworkObject>();
        }

        if (networkObject != null)
        {
            Transform graphicalObject = networkObject.GetGraphicalObject();
            if (graphicalObject != null)
            {
                return graphicalObject;
            }
        }

        if (root.name == GRAPHICAL_ROOT_NAME)
        {
            return root;
        }

        Transform graphicalChild = root.Find(GRAPHICAL_ROOT_NAME);
        if (graphicalChild != null)
        {
            return graphicalChild;
        }

        return null;
    }

    #endregion
}
