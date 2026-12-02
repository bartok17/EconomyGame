using System;
using System.Collections.Generic;
using MonopolyGame.Board;

namespace MonopolyGame.Multiplayer.Gameplay
{
    public readonly struct ForcedSaleOption
    {
        public ForcedSaleOption(int spaceIndex, int value, bool isHouse)
        {
            SpaceIndex = spaceIndex;
            Value = value;
            IsHouse = isHouse;
        }

        public int SpaceIndex { get; }
        public int Value { get; }
        public bool IsHouse { get; }
    }

    public static class DebtLiquidationRules
    {
        public static bool CanCover(int cash, int amount)
        {
            return amount <= 0 || cash >= amount;
        }

        public static int Shortfall(int cash, int amount)
        {
            int missing = amount - cash;
            return missing > 0 ? missing : 0;
        }

        public static int NetWorth(int cash, IEnumerable<int> liquidationValues)
        {
            int total = cash;
            if (liquidationValues == null)
            {
                return total;
            }

            foreach (int value in liquidationValues)
            {
                if (value > 0)
                {
                    total += value;
                }
            }

            return total;
        }

        public static bool CanEverSettle(int cash, IEnumerable<int> liquidationValues, int amount)
        {
            return CanCover(NetWorth(cash, liquidationValues), amount);
        }

        // Candidates must already satisfy the even-selling rule; this only decides the timeout order.
        public static bool TrySelectNext(IEnumerable<ForcedSaleOption> options, out ForcedSaleOption selected)
        {
            selected = default;
            if (options == null)
            {
                return false;
            }

            bool found = false;
            foreach (ForcedSaleOption option in options)
            {
                if (!found || IsPreferred(option, selected))
                {
                    selected = option;
                    found = true;
                }
            }

            return found;
        }

        private static bool IsPreferred(ForcedSaleOption candidate, ForcedSaleOption current)
        {
            if (candidate.IsHouse != current.IsHouse)
            {
                return candidate.IsHouse;
            }

            if (candidate.Value != current.Value)
            {
                return candidate.Value < current.Value;
            }

            return candidate.SpaceIndex < current.SpaceIndex;
        }
    }
}
