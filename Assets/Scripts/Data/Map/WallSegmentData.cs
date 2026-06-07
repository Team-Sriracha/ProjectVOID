namespace ProjectVoid.Map
{
    /// <summary>
    /// 벽/문 구간 정보를 담는 구조체 (총 6 bytes)
    /// </summary>
    public struct WallSegmentData
    {
        #region Constants

        public const byte SEGMENT_TYPE_EMPTY = 0;
        public const byte SEGMENT_TYPE_WALL = 1;
        public const byte SEGMENT_TYPE_DOOR = 2;
        public const byte SEGMENT_TYPE_SPECIAL_DOOR = 3;

        #endregion

        #region Fields

        /// <summary>
        /// 청크 인덱스 (ChunkArray에서의 인덱스, 0~65535)
        /// </summary>
        public ushort ChunkIndex;

        /// <summary>
        /// 방향 (0=None, 1=North, 2=East, 4=South, 8=West)
        /// </summary>
        public byte Direction;

        /// <summary>
        /// 시작 벽 인덱스 (0~255)
        /// </summary>
        public byte StartIndex;

        /// <summary>
        /// 종료 벽 인덱스 (0~255)
        /// </summary>
        public byte EndIndex;

        /// <summary>
        /// 구간 타입 (0=없음, 1=벽, 2=문, 3=스페셜방 자동문)
        /// </summary>
        public byte SegmentType;

        #endregion

        #region Constructors

        public WallSegmentData(int chunkIndex, Direction direction, int startIndex, int endIndex, bool isDoor)
            : this(chunkIndex, direction, startIndex, endIndex, isDoor ? SEGMENT_TYPE_DOOR : SEGMENT_TYPE_WALL)
        {
        }

        public WallSegmentData(int chunkIndex, Direction direction, int startIndex, int endIndex, byte segmentType)
        {
            ChunkIndex = (ushort)chunkIndex;
            Direction = (byte)direction;
            StartIndex = (byte)startIndex;
            EndIndex = (byte)endIndex;
            SegmentType = segmentType;
        }

        /// <summary>
        /// ChunkIndex 없이 생성 (나중에 MapGenerator에서 설정)
        /// </summary>
        public WallSegmentData(Direction direction, int startIndex, int endIndex, bool isDoor) : this(0, direction, startIndex, endIndex, isDoor)
        {
        }

        /// <summary>
        /// ChunkIndex 없이 지정 타입 구간을 생성합니다.
        /// </summary>
        public WallSegmentData(Direction direction, int startIndex, int endIndex, byte segmentType) : this(0, direction, startIndex, endIndex, segmentType)
        {
        }

        #endregion

        #region Properties

        /// <summary>
        /// 빈 구간인지 확인
        /// </summary>
        public bool IsEmpty => SegmentType == SEGMENT_TYPE_EMPTY;

        /// <summary>
        /// 일반 문 구간인지 확인합니다.
        /// </summary>
        public bool IsDoor => SegmentType == SEGMENT_TYPE_DOOR;

        /// <summary>
        /// 스페셜방 자동문 구간인지 확인합니다.
        /// </summary>
        public bool IsSpecialDoor => SegmentType == SEGMENT_TYPE_SPECIAL_DOOR;

        /// <summary>
        /// 통로 역할을 하는 모든 문 구간인지 확인합니다.
        /// </summary>
        public bool IsDoorLike => IsDoor || IsSpecialDoor;

        /// <summary>
        /// 방향을 enum으로 반환
        /// </summary>
        public Direction GetDirection() => (Direction)Direction;

        #endregion
    }
}
