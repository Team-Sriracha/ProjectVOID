namespace ProjectVoid.Bots
{
    /// <summary>
    /// 현재 Tick/Frame에 사용할 봇 명령을 제공하는 입력 소스입니다.
    /// </summary>
    public interface IBotCommandSource
    {
        /// <summary>
        /// 현재 봇 명령 프레임을 반환합니다.
        /// </summary>
        bool TryGetCommandFrame(out BotCommandFrame commandFrame);
    }
}
