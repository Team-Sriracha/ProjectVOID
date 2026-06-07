/// <summary>
/// 게임 상태별로 플레이 가능한 로직 실행 여부를 중앙에서 판정합니다.
/// </summary>
public static class GameStateGate
{
    #region Properties

    /// <summary>
    /// 현재 경기가 실제 플레이 중인지 반환합니다.
    /// </summary>
    public static bool IsPlaying =>
        GameStateManager.Instance != null &&
        GameStateManager.Instance.CurrentGameState.Value == GameState.Playing;

    /// <summary>
    /// 현재 경기가 종료 상태인지 반환합니다.
    /// </summary>
    public static bool IsEnded =>
        GameStateManager.Instance != null &&
        GameStateManager.Instance.CurrentGameState.Value == GameState.Ended;

    #endregion

    #region Public Methods

    /// <summary>
    /// 플레이어 이동 입력을 처리해도 되는지 반환합니다.
    /// </summary>
    public static bool CanProcessPlayerInput() => IsPlaying;

    /// <summary>
    /// 플레이어 조준 입력과 조준 시각화를 처리해도 되는지 반환합니다.
    /// </summary>
    public static bool CanProcessAim() => IsPlaying;

    /// <summary>
    /// 무기, 사용 아이템, 스킬 입력을 처리해도 되는지 반환합니다.
    /// </summary>
    public static bool CanUseWeaponActions() => IsPlaying;

    /// <summary>
    /// 데미지, 힐, 루팅 박스 피격 등 전투 판정을 처리해도 되는지 반환합니다.
    /// </summary>
    public static bool CanProcessCombat() => IsPlaying;

    /// <summary>
    /// 몹 AI와 봇 자동 행동을 처리해도 되는지 반환합니다.
    /// </summary>
    public static bool CanProcessAI() => IsPlaying;

    /// <summary>
    /// 월드 드랍 아이템 감지, 픽업, 드랍, 교체를 처리해도 되는지 반환합니다.
    /// </summary>
    public static bool CanInteractWithWorldItems() => IsPlaying;

    /// <summary>
    /// 카드 패시브 틱, 카드 뽑기, 카드 선택을 처리해도 되는지 반환합니다.
    /// </summary>
    public static bool CanProcessCards() => IsPlaying;

    /// <summary>
    /// 이미 발사된 발사체의 이동과 충돌을 처리해도 되는지 반환합니다.
    /// </summary>
    public static bool CanProcessProjectiles() => IsPlaying;

    /// <summary>
    /// 설치물과 지속 장판 효과를 처리해도 되는지 반환합니다.
    /// </summary>
    public static bool CanProcessDeployables() => IsPlaying;

    /// <summary>
    /// GamePlayTest 런타임 명령을 처리해도 되는지 반환합니다.
    /// </summary>
    public static bool CanUsePracticeDebugCommands() => IsPlaying;

    #endregion
}
