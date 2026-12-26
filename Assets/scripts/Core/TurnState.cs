namespace EconomyGame.Multiplayer.Gameplay
{
    public sealed class TurnState
    {
        public TurnState(
            int turnIndex,
            TurnPhase phase,
            int diceRoll,
            string activePlayerName,
            ulong activeClientId,
            bool isInitialized,
            int diceFirst = 0,
            int diceSecond = 0,
            bool extraRollPending = false)
        {
            TurnIndex = turnIndex;
            Phase = phase;
            DiceRoll = diceRoll;
            ActivePlayerName = activePlayerName ?? string.Empty;
            ActiveClientId = activeClientId;
            IsInitialized = isInitialized;
            DiceFirst = diceFirst;
            DiceSecond = diceSecond;
            ExtraRollPending = extraRollPending;
        }

        public int TurnIndex { get; }
        public TurnPhase Phase { get; }
        public int DiceRoll { get; }
        public string ActivePlayerName { get; }
        public ulong ActiveClientId { get; }
        public bool IsInitialized { get; }
        public int DiceFirst { get; }
        public int DiceSecond { get; }
        public bool ExtraRollPending { get; }
    }
}
