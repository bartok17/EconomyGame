namespace MonopolyGame.Multiplayer.Gameplay
{
    public static class MatchLengthRules
    {
        public const int Unlimited = 0;

        public static int Normalize(int roundLimit)
        {
            return roundLimit < Unlimited ? Unlimited : roundLimit;
        }

        public static bool IsLimitEnabled(int roundLimit)
        {
            return Normalize(roundLimit) > Unlimited;
        }

        public static bool IsLimitReached(int completedRounds, int roundLimit)
        {
            int normalized = Normalize(roundLimit);
            return normalized > Unlimited && completedRounds >= normalized;
        }
    }
}
