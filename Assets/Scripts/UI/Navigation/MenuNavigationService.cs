using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ProjectVoid.App;
using ProjectVoid.SceneManagement;
using ProjectVoid.UI.Loading;
using UnityEngine;

namespace ProjectVoid.UI.Navigation
{
    /// <summary>
    /// 로비 내부 메뉴 이동을 중앙 관리합니다.
    /// </summary>
    public sealed class MenuNavigationService : MonoBehaviour
    {
        #region Private Fields

        private readonly Dictionary<MenuRouteId, MenuDefinition> _definitions = new();
        private AppRoot _appRoot;

        #endregion

        #region Initialization

        /// <summary>
        /// 서비스를 초기화합니다.
        /// </summary>
        public void Initialize(AppRoot appRoot)
        {
            _appRoot = appRoot;
            RegisterDefaults();
        }

        #endregion

        #region Public Methods

        /// <summary>
        /// 지정된 메뉴를 엽니다.
        /// </summary>
        public async Task<bool> OpenAsync(MenuRouteId menuRouteId, CancellationToken cancellationToken = default)
        {
            if (!_definitions.TryGetValue(menuRouteId, out MenuDefinition definition))
            {
                Debug.LogWarning($"[MenuNavigationService] 등록되지 않은 메뉴입니다. Menu={menuRouteId}");
                return false;
            }

            LoadingPresentation presentation = LoadingPresentation.ForOperation($"{menuRouteId} 불러오는 중...");
            SceneTransitionOptions options = new SceneTransitionOptions(presentation, false, true);
            SceneTransitionResult result = await _appRoot.SceneTransitions.GoToAsync(definition.SceneRouteId, options, cancellationToken);
            return result.Success;
        }

        /// <summary>
        /// 메뉴 정의를 등록하거나 교체합니다.
        /// </summary>
        public void Register(MenuDefinition definition)
        {
            if (definition == null)
            {
                return;
            }

            _definitions[definition.MenuRouteId] = definition;
        }

        #endregion

        #region Private Methods

        private void RegisterDefaults()
        {
            if (_definitions.Count > 0)
            {
                return;
            }

            Register(new MenuDefinition(MenuRouteId.Shop, SceneRouteId.Shop, true, LoadingPreset.Menu));
            Register(new MenuDefinition(MenuRouteId.Inventory, SceneRouteId.Inventory, true, LoadingPreset.Menu));
            Register(new MenuDefinition(MenuRouteId.CharacterSelect, SceneRouteId.CharacterSelect, true, LoadingPreset.Menu));
            Register(new MenuDefinition(MenuRouteId.Settings, SceneRouteId.Settings, false, LoadingPreset.Menu));
            Register(new MenuDefinition(MenuRouteId.Results, SceneRouteId.Results, true, LoadingPreset.SceneTransition));
        }

        #endregion
    }
}
