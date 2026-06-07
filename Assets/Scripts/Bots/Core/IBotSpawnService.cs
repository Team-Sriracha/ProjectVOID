namespace ProjectVoid.Bots
{
    /// <summary>
    /// 연습 씬, 학습 씬, 일반 매치가 공통으로 사용할 봇 스폰 서비스 인터페이스입니다.
    /// </summary>
    public interface IBotSpawnService
    {
        /// <summary>
        /// 요청된 설정으로 봇 참가자를 생성합니다.
        /// </summary>
        BotSpawnResult SpawnBot(BotSpawnRequest request);
    }
}
