namespace ItemStats.Tracking
{
    internal enum CauseKind
    {
        Player,
        Monster,
        Trap,
        Environment,
    }

    /// <summary>Who or what caused a loss of value. The game does not send a reason, it is inferred.</summary>
    internal readonly struct DamageCause
    {
        public readonly CauseKind Kind;

        /// <summary>The player's Photon actor number, only for <see cref="CauseKind.Player"/>.</summary>
        public readonly int PlayerId;

        public DamageCause(CauseKind kind, int playerId = -1)
        {
            Kind = kind;
            PlayerId = playerId;
        }

        public static readonly DamageCause Monster = new DamageCause(CauseKind.Monster);
        public static readonly DamageCause Trap = new DamageCause(CauseKind.Trap);
        public static readonly DamageCause Environment = new DamageCause(CauseKind.Environment);
    }
}
