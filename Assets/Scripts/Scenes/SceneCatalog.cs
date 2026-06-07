using System;
using System.Collections.Generic;
using FishNet.Managing.Scened;
using ProjectVoid.UI.Loading;
using UnityEngine.SceneManagement;

namespace ProjectVoid.SceneManagement
{
    /// <summary>
    /// 프로젝트 씬 라우트 정의를 중앙 관리합니다.
    /// </summary>
    public sealed class SceneCatalog
    {
        #region Private Fields

        private readonly Dictionary<SceneRouteId, SceneDefinition> _definitions = new();
        private readonly Dictionary<string, SceneRouteId> _routeIdsBySceneName = new(StringComparer.OrdinalIgnoreCase);

        #endregion

        #region Constructors

        /// <summary>
        /// 기본 씬 카탈로그를 생성합니다.
        /// </summary>
        public SceneCatalog()
        {
            RegisterDefaults();
        }

        #endregion

        #region Public Methods

        /// <summary>
        /// 라우트 정의를 조회합니다.
        /// </summary>
        public bool TryGetDefinition(SceneRouteId routeId, out SceneDefinition definition)
        {
            return _definitions.TryGetValue(routeId, out definition);
        }

        /// <summary>
        /// 라우트 정의를 반환하거나 예외를 발생시킵니다.
        /// </summary>
        public SceneDefinition GetDefinition(SceneRouteId routeId)
        {
            if (TryGetDefinition(routeId, out SceneDefinition definition))
            {
                return definition;
            }

            throw new InvalidOperationException($"SceneCatalog에 라우트가 등록되지 않았습니다. Route={routeId}");
        }

        /// <summary>
        /// 씬 이름으로 라우트 식별자를 찾습니다.
        /// </summary>
        public bool TryGetRouteId(string sceneName, out SceneRouteId routeId)
        {
            if (string.IsNullOrWhiteSpace(sceneName))
            {
                routeId = default;
                return false;
            }

            return _routeIdsBySceneName.TryGetValue(sceneName.Trim(), out routeId);
        }

        /// <summary>
        /// 라우트 정의를 등록하거나 교체합니다.
        /// </summary>
        public void Register(SceneDefinition definition)
        {
            if (definition == null)
            {
                return;
            }

            _definitions[definition.RouteId] = definition;
            if (!string.IsNullOrWhiteSpace(definition.SceneName))
            {
                _routeIdsBySceneName[definition.SceneName] = definition.RouteId;
            }
        }

        #endregion

        #region Private Methods

        private void RegisterDefaults()
        {
            Register(new SceneDefinition(SceneRouteId.Bootstrap, "Bootstrap", SceneRouteKind.LocalSingle, LoadSceneMode.Single, ReplaceOption.None, LoadingPreset.None, false));
            Register(new SceneDefinition(SceneRouteId.Login, "Login", SceneRouteKind.LocalSingle, LoadSceneMode.Single, ReplaceOption.None, LoadingPreset.SceneTransition, false));
            Register(new SceneDefinition(SceneRouteId.Lobby, "Lobby", SceneRouteKind.LocalSingle, LoadSceneMode.Single, ReplaceOption.None, LoadingPreset.SceneTransition, true));
            Register(new SceneDefinition(SceneRouteId.Matchmaking, "Matchmaking", SceneRouteKind.LocalSingle, LoadSceneMode.Single, ReplaceOption.None, LoadingPreset.Matchmaking, true));
            Register(new SceneDefinition(SceneRouteId.GamePlay, "GamePlay", SceneRouteKind.NetworkGlobal, LoadSceneMode.Single, ReplaceOption.All, LoadingPreset.GamePlay, true));
            Register(new SceneDefinition(SceneRouteId.Tutorial, "Tutorial", SceneRouteKind.LocalSingle, LoadSceneMode.Single, ReplaceOption.None, LoadingPreset.Practice, false));
            Register(new SceneDefinition(SceneRouteId.GamePlayTest, "GamePlayTest", SceneRouteKind.LocalSingle, LoadSceneMode.Single, ReplaceOption.None, LoadingPreset.Practice, false));
            Register(new SceneDefinition(SceneRouteId.ServerScene, "ServerScene", SceneRouteKind.ServerOnly, LoadSceneMode.Single, ReplaceOption.None, LoadingPreset.None, false));
            Register(new SceneDefinition(SceneRouteId.Results, "Results", SceneRouteKind.LocalSingle, LoadSceneMode.Single, ReplaceOption.None, LoadingPreset.SceneTransition, true));
            Register(new SceneDefinition(SceneRouteId.Shop, "Shop", SceneRouteKind.MenuPanel, LoadSceneMode.Additive, ReplaceOption.None, LoadingPreset.Menu, true));
            Register(new SceneDefinition(SceneRouteId.Inventory, "Inventory", SceneRouteKind.MenuPanel, LoadSceneMode.Additive, ReplaceOption.None, LoadingPreset.Menu, true));
            Register(new SceneDefinition(SceneRouteId.CharacterSelect, "CharacterSelect", SceneRouteKind.MenuPanel, LoadSceneMode.Additive, ReplaceOption.None, LoadingPreset.Menu, true));
            Register(new SceneDefinition(SceneRouteId.Settings, "Settings", SceneRouteKind.MenuPanel, LoadSceneMode.Additive, ReplaceOption.None, LoadingPreset.Menu, false));
        }

        #endregion
    }
}
