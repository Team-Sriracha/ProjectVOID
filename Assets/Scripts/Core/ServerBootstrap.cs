#if UNITY_EDITOR || UNITY_SERVER || PROJECTVOID_SERVER_RUNTIME
using System;
using UnityEngine;
using UnityEngine.SceneManagement;

public class ServerBootstrap
{
    #region Unity Lifecycle

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        if (!ShouldRunInCurrentProcess())
        {
            return;
        }

        RegisterCoreServerServices();
        Debug.Log("[ServerBootstrap] Starting in GAME SERVER MODE");
    }

    #endregion

    #region Initialization

    private static void RegisterCoreServerServices()
    {
        ServiceLocator.Register<IIdentityVerificationService>(new BackendIdentityVerificationService());
        ServiceLocator.Register<IServerMatchResultService>(new BackendMatchResultService());

        Debug.Log("[ServerBootstrap] Core server services registered. IdentityVerification=BackendIdentityVerificationService, MatchResult=BackendMatchResultService");
    }

    private static bool ShouldRunInCurrentProcess()
    {
        if (Application.isBatchMode)
        {
            return true;
        }

        Scene activeScene = SceneManager.GetActiveScene();
        return activeScene.IsValid() &&
               string.Equals(activeScene.name, "ServerScene", StringComparison.Ordinal);
    }

    #endregion
}
#endif
