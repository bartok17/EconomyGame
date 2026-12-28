namespace EconomyGame.Multiplayer.Gameplay
{
    public sealed class TurnParticipant
    {
        public TurnParticipant(
            int turnIndex,
            string displayName,
            ulong clientId,
            string authPlayerId = "",
            bool isConnected = true,
            bool isEliminated = false,
            bool isBankrupt = false,
            int jailTurnsRemaining = 0,
            int skipTurnsRemaining = 0)
        {
            TurnIndex = turnIndex;
            DisplayName = displayName ?? string.Empty;
            ClientId = clientId;
            AuthPlayerId = authPlayerId ?? string.Empty;
            IsConnected = isConnected;
            IsEliminated = isEliminated;
            IsBankrupt = isBankrupt;
            JailTurnsRemaining = jailTurnsRemaining < 0 ? 0 : jailTurnsRemaining;
            SkipTurnsRemaining = skipTurnsRemaining < 0 ? 0 : skipTurnsRemaining;
        }

        public int TurnIndex { get; }
        public string DisplayName { get; }
        public string AuthPlayerId { get; }
        public ulong ClientId { get; set; }
        public bool IsConnected { get; set; }
        public bool IsEliminated { get; set; }
        public bool IsBankrupt { get; set; }
        public int JailTurnsRemaining { get; set; }
        public int SkipTurnsRemaining { get; set; }
        public bool IsInJail => JailTurnsRemaining > 0;
    }
}