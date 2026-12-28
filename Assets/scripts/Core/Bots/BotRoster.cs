using System;
using System.Collections.Generic;
using System.Linq;

namespace EconomyGame.Bots
{
    public static class BotRoster
    {
        private const ulong MaxRealClientId = uint.MaxValue;
        private const ulong FirstBotClientId = MaxRealClientId + 1;
        private const ulong NoClientId = ulong.MaxValue;
        private const char Separator = '|';
        private const string NonEmptyPrefix = "|";

        private static readonly string[] Names = { "Bot Ola", "Bot Kuba", "Bot Zosia" };

        public static ulong ClientIdForSeat(int seat)
        {
            return FirstBotClientId + (ulong)seat;
        }

        public static bool IsBot(ulong clientId)
        {
            return clientId >= FirstBotClientId && clientId != NoClientId;
        }

        public static List<string> Parse(string lobbyValue, int freeSeats)
        {
            return (lobbyValue ?? string.Empty)
                .Split(new[] { Separator }, StringSplitOptions.RemoveEmptyEntries)
                .Take(Math.Max(0, freeSeats))
                .ToList();
        }

        public static string Format(IEnumerable<string> botNames)
        {
            return NonEmptyPrefix + string.Join(Separator.ToString(), botNames);
        }

        public static string NextName(IReadOnlyCollection<string> usedNames)
        {
            return Names.FirstOrDefault(name => !usedNames.Contains(name)) ?? $"Bot {usedNames.Count + 1}";
        }
    }
}
