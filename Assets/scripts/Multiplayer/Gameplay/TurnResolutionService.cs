using System;
using System.Collections.Generic;
using System.Text;
using EconomyGame.Board;
using EconomyGame.Pawns;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace EconomyGame.Multiplayer.Gameplay
{
    public sealed class TurnResolutionService
    {
        private static int MaxMessageBytes => FixedString128Bytes.UTF8MaxLengthInBytes;
        public static int MaxNameBytes => FixedString64Bytes.UTF8MaxLengthInBytes;

        private readonly IPlayerEconomyService _economy;
        private readonly NetworkVariable<int> _pendingPurchaseSpaceIndexNet;
        private readonly NetworkVariable<int> _lastResolvedSpaceIndexNet;
        private readonly NetworkVariable<FixedString128Bytes> _lastEconomyMessageNet;
        private readonly int _passStartReward;
        private readonly int _jailSpaceIndex;
        private readonly float _pawnMoveDuration;
        private readonly int[] _rentMultipliers;
        private readonly Action _onEconomyChanged;
        private readonly Action<int, int, int, string> _onPaymentDue;

        public TurnResolutionService(
            IPlayerEconomyService economy,
            NetworkVariable<int> pendingPurchaseSpaceIndexNet,
            NetworkVariable<int> lastResolvedSpaceIndexNet,
            NetworkVariable<FixedString128Bytes> lastEconomyMessageNet,
            int passStartReward,
            int jailSpaceIndex,
            float pawnMoveDuration,
            int[] rentMultipliers,
            Action onEconomyChanged,
            Action<int, int, int, string> onPaymentDue)
        {
            _economy = economy ?? throw new ArgumentNullException(nameof(economy));
            _pendingPurchaseSpaceIndexNet = pendingPurchaseSpaceIndexNet ?? throw new ArgumentNullException(nameof(pendingPurchaseSpaceIndexNet));
            _lastResolvedSpaceIndexNet = lastResolvedSpaceIndexNet ?? throw new ArgumentNullException(nameof(lastResolvedSpaceIndexNet));
            _lastEconomyMessageNet = lastEconomyMessageNet ?? throw new ArgumentNullException(nameof(lastEconomyMessageNet));
            _passStartReward = passStartReward;
            _jailSpaceIndex = jailSpaceIndex;
            _pawnMoveDuration = pawnMoveDuration;
            _rentMultipliers = PropertyBuildingRules.SanitizeRentMultipliers(rentMultipliers);
            _onEconomyChanged = onEconomyChanged;
            _onPaymentDue = onPaymentDue;
        }

        public void InitializeEconomyState(IReadOnlyList<PlayerPawnNetworkSync> pawns, int spaceCount, int startingBalance)
        {
            _economy.Clear();

            for (int i = 0; i < pawns.Count; i++)
            {
                PlayerPawnNetworkSync pawn = pawns[i];
                if (pawn != null)
                {
                    _economy.AddPlayerState(new PlayerEconomyState(pawn.PawnSlot, pawn.PlayerId, pawn.DisplayName, startingBalance));
                }
            }

            for (int i = 0; i < spaceCount; i++)
            {
                _economy.AddPropertyState(new PropertyOwnershipState(i, -1, string.Empty, string.Empty));
            }

            _pendingPurchaseSpaceIndexNet.Value = -1;
        }

        public void ResolvePassStartReward(PlayerPawnNetworkSync pawn, bool passedStart)
        {
            // The house allowance refills only together with the Start reward, so
            // teleports, jail moves and other untracked placements never refill it.
            if (pawn == null || !passedStart || _passStartReward <= 0)
            {
                return;
            }

            _economy.SetHousesBuiltThisLap(pawn.PawnSlot, 0);
            _economy.AddBalance(pawn.PawnSlot, _passStartReward);

            PlayerEconomyState state = _economy.GetPlayerState(pawn.PawnSlot);
            SetEconomyMessage($"{state.DisplayName} received {_passStartReward} for passing Start.");
            _onEconomyChanged?.Invoke();
        }

        public bool ResolveGoToJail(
            PlayerPawnNetworkSync pawn,
            BoardLandingResult result,
            BoardManager boardManager,
            Action<int, int, float> movePawnRpc,
            out int jailIndex)
        {
            jailIndex = -1;

            if (pawn == null || result == null || result.SpaceType != BoardSpaceType.GoToJail)
            {
                return false;
            }

            jailIndex = FindFirstSpaceIndexByType(boardManager, BoardSpaceType.Jail, _jailSpaceIndex);

            movePawnRpc?.Invoke(pawn.PawnSlot, jailIndex, _pawnMoveDuration);

            SetEconomyMessage($"{pawn.DisplayName} was sent to Jail.");
            _onEconomyChanged?.Invoke();

            return true;
        }

        public void ResolveTaxPayment(
            PlayerPawnNetworkSync pawn,
            BoardLandingResult result,
            int amountOverride = -1,
            string discountSource = "")
        {
            if (pawn == null || result == null || result.SpaceType != BoardSpaceType.Tax)
            {
                return;
            }

            int amount = amountOverride >= 0 ? amountOverride : result.Price;

            if (amount <= 0)
            {
                return;
            }

            PlayerEconomyState state = _economy.GetPlayerState(pawn.PawnSlot);

            // Taxes go through the pending-payment path so an unaffordable tax
            // triggers the same forced-sale / bankruptcy flow as rent.
            _onPaymentDue?.Invoke(pawn.PawnSlot, -1, amount, $"Tax on {result.DisplayName}");

            string discount = string.IsNullOrEmpty(discountSource) ? string.Empty : $" ({discountSource}: was {result.Price})";
            SetEconomyMessage($"{state.DisplayName} owes {amount} tax on {result.DisplayName}{discount}.");
            Debug.Log($"[Economy] {state.DisplayName} owes {amount} tax on {result.DisplayName}.");
        }

        /// <summary>Queued as a pending payment so the payer can react first.</summary>
        public void ResolveRent(
            PlayerPawnNetworkSync pawn,
            BoardLandingResult result,
            IReadOnlyList<int> rentTable = null,
            bool fullSetBonus = false)
        {
            if (pawn == null || result == null || result.SpaceType != BoardSpaceType.Property || result.BaseRent <= 0)
            {
                return;
            }

            int ownerSlot = _economy.GetPropertyOwnerPawnSlot(result.SpaceIndex);
            if (ownerSlot < 0 || ownerSlot == pawn.PawnSlot)
            {
                return;
            }

            PlayerEconomyState payer = _economy.GetPlayerState(pawn.PawnSlot);
            PlayerEconomyState owner = _economy.GetPlayerState(ownerSlot);

            int rentToPay = PropertyBuildingRules.CalculateRent(
                result.BaseRent,
                result.HousesBuilt,
                _rentMultipliers,
                rentTable,
                fullSetBonus);
            if (rentToPay <= 0)
            {
                return;
            }

            string development = PropertyBuildingRules.IsHotel(result.HousesBuilt)
                ? ", hotel"
                : result.HousesBuilt > 0
                    ? $", {result.HousesBuilt} houses"
                    : string.Empty;
            string reason = $"Rent for {result.DisplayName}{development}";
            _onPaymentDue?.Invoke(pawn.PawnSlot, ownerSlot, rentToPay, reason);

            SetEconomyMessage($"{payer.DisplayName} owes {rentToPay} rent to {owner.DisplayName} for {result.DisplayName}.");
            Debug.Log($"[Economy] {payer.DisplayName} owes {rentToPay} rent to {owner.DisplayName} for {result.DisplayName}{development}.");
        }

        public void ResolveSpecialSpaceMessage(BoardLandingResult result)
        {
            if (result == null)
            {
                return;
            }

            switch (result.SpaceType)
            {
                case BoardSpaceType.Jail:
                    SetEconomyMessage($"{result.DisplayName}: just visiting.");
                    break;

                case BoardSpaceType.Parking:
                    SetEconomyMessage($"{result.DisplayName}: no action.");
                    break;
            }
        }

        public void UpdatePendingPurchase(BoardLandingResult result, BoardManager boardManager)
        {
            _pendingPurchaseSpaceIndexNet.Value = -1;

            if (result == null || result.SpaceType != BoardSpaceType.Property || result.Price <= 0)
            {
                return;
            }

            if (!_economy.IsPropertyOwned(result.SpaceIndex))
            {
                _pendingPurchaseSpaceIndexNet.Value = result.SpaceIndex;
            }
        }

        public bool TryBuyProperty(int spaceIndex, PlayerPawnNetworkSync pawn, BoardManager boardManager)
        {
            if (spaceIndex < 0 || pawn == null || boardManager == null)
            {
                return false;
            }

            BoardState boardState = boardManager.CaptureBoardState();
            BoardSpaceSnapshot space = boardState.GetSpace(spaceIndex);
            if (space == null || space.SpaceType != BoardSpaceType.Property)
            {
                return false;
            }

            if (_economy.GetPropertyOwnerPawnSlot(spaceIndex) >= 0)
            {
                return false;
            }

            PlayerEconomyState economy = _economy.GetPlayerState(pawn.PawnSlot);
            if (economy.Balance < space.Price)
            {
                return false;
            }

            _economy.UpdatePlayerState(pawn.PawnSlot, economy.WithBalance(economy.Balance - space.Price));
            _economy.UpdatePropertyState(spaceIndex, new PropertyOwnershipState(spaceIndex, pawn.PawnSlot, pawn.PlayerId, pawn.DisplayName));

            boardManager.SetSpaceOwner(spaceIndex, pawn.PlayerId, pawn.PawnSlot);
            _pendingPurchaseSpaceIndexNet.Value = -1;

            SetEconomyMessage($"{pawn.DisplayName} bought {space.DisplayName} for {space.Price}.");
            _onEconomyChanged?.Invoke();

            return true;
        }

        public int FindFirstSpaceIndexByType(BoardManager boardManager, BoardSpaceType type, int fallbackIndex)
        {
            if (boardManager == null)
            {
                return fallbackIndex;
            }

            for (int i = 0; i < boardManager.SpaceCount; i++)
            {
                BoardSpaceView space = boardManager.GetSpace(i);
                if (space != null && space.type == type)
                {
                    return space.index;
                }
            }

            return boardManager.NormalizeIndex(fallbackIndex);
        }

        public void SetEconomyMessage(string message)
        {
            _lastEconomyMessageNet.Value = new FixedString128Bytes(TruncateUtf8(message));
        }

        public static string TruncateUtf8(string text)
        {
            return TruncateUtf8(text, MaxMessageBytes);
        }

        public static string TruncateUtf8(string text, int maxBytes)
        {
            const string ellipsis = "...";

            if (string.IsNullOrWhiteSpace(text))
            {
                return string.Empty;
            }

            if (Encoding.UTF8.GetByteCount(text) <= maxBytes)
            {
                return text;
            }

            int length = text.Length;

            while (length > 0 && (EndsInsideCharacter(text, length) || !FitsWithEllipsis(text, length)))
            {
                length--;
            }

            return length > 0 ? text.Substring(0, length) + ellipsis : string.Empty;

            static bool EndsInsideCharacter(string value, int end)
            {
                return char.IsHighSurrogate(value[end - 1]);
            }

            bool FitsWithEllipsis(string value, int end)
            {
                return Encoding.UTF8.GetByteCount(value.Substring(0, end)) + ellipsis.Length <= maxBytes;
            }
        }

        public void SetLastResolvedSpaceIndex(int spaceIndex)
        {
            _lastResolvedSpaceIndexNet.Value = spaceIndex;
        }
    }
}
