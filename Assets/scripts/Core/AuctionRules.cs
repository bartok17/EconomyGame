using System;
using System.Collections.Generic;

namespace MonopolyGame.Multiplayer.Gameplay
{
    public enum AuctionOutcomeKind
    {
        None,
        Sold,
        Unsold
    }

    public readonly struct AuctionValidationResult
    {
        public AuctionValidationResult(bool allowed, string reason)
        {
            Allowed = allowed;
            Reason = reason ?? string.Empty;
        }

        public bool Allowed { get; }
        public string Reason { get; }

        public static AuctionValidationResult Ok()
        {
            return new AuctionValidationResult(true, string.Empty);
        }

        public static AuctionValidationResult Denied(string reason)
        {
            return new AuctionValidationResult(false, reason);
        }
    }

    public readonly struct AuctionParticipantSnapshot
    {
        public AuctionParticipantSnapshot(int pawnSlot, int balance, bool isConnected, bool isEliminated)
        {
            PawnSlot = pawnSlot;
            Balance = Math.Max(0, balance);
            IsConnected = isConnected;
            IsEliminated = isEliminated;
        }

        public int PawnSlot { get; }
        public int Balance { get; }
        public bool IsConnected { get; }
        public bool IsEliminated { get; }

        public bool IsActiveConnected => IsConnected && !IsEliminated;
    }

    public readonly struct AuctionResolution
    {
        public AuctionResolution(
            bool shouldFinish,
            AuctionOutcomeKind outcome,
            int winnerPawnSlot,
            int winningBid)
        {
            ShouldFinish = shouldFinish;
            Outcome = outcome;
            WinnerPawnSlot = winnerPawnSlot;
            WinningBid = winningBid;
        }

        public bool ShouldFinish { get; }
        public AuctionOutcomeKind Outcome { get; }
        public int WinnerPawnSlot { get; }
        public int WinningBid { get; }

        public static AuctionResolution Pending()
        {
            return new AuctionResolution(false, AuctionOutcomeKind.None, -1, 0);
        }

        public static AuctionResolution Sold(int winnerPawnSlot, int winningBid)
        {
            return new AuctionResolution(true, AuctionOutcomeKind.Sold, winnerPawnSlot, winningBid);
        }

        public static AuctionResolution Unsold()
        {
            return new AuctionResolution(true, AuctionOutcomeKind.Unsold, -1, 0);
        }
    }

    public static class AuctionRules
    {
        public const float DefaultInitialDurationSeconds = 15f;
        public const float DefaultBidResetSeconds = 10f;

        public static int CalculateStartingBid(int nominalPrice)
        {
            return nominalPrice <= 0 ? 0 : Math.Max(1, nominalPrice / 2);
        }

        public static int GetMinimumNextBid(int startingBid, int currentHighestBid, int minIncrement = 1)
        {
            if (currentHighestBid > 0)
            {
                return currentHighestBid + Math.Max(1, minIncrement);
            }

            return Math.Max(1, startingBid);
        }

        public static bool HasAnyAffordableBidder(int startingBid, IReadOnlyList<AuctionParticipantSnapshot> participants)
        {
            if (startingBid <= 0 || participants == null)
            {
                return false;
            }

            for (int i = 0; i < participants.Count; i++)
            {
                AuctionParticipantSnapshot participant = participants[i];
                if (!participant.IsEliminated && participant.Balance >= startingBid)
                {
                    return true;
                }
            }

            return false;
        }

        public static AuctionValidationResult CanStartAuction(
            bool isInitialized,
            bool isGameOver,
            bool isResolvingCard,
            bool hasPendingPayment,
            bool hasActiveTrade,
            bool hasActiveAuction,
            TurnPhase phase,
            bool isActivePlayer,
            int pendingSpaceIndex,
            int propertyPrice,
            bool isPropertyAlreadyOwned)
        {
            if (!isInitialized)
            {
                return AuctionValidationResult.Denied("The game has not started yet.");
            }

            if (isGameOver)
            {
                return AuctionValidationResult.Denied("The match has already ended.");
            }

            if (isResolvingCard)
            {
                return AuctionValidationResult.Denied("Wait for the current card action to finish.");
            }

            if (hasPendingPayment)
            {
                return AuctionValidationResult.Denied("Settle the pending payment before starting an auction.");
            }

            if (hasActiveTrade)
            {
                return AuctionValidationResult.Denied("Resolve or cancel the active trade offer first.");
            }

            if (hasActiveAuction)
            {
                return AuctionValidationResult.Denied("Another auction is already active.");
            }

            if (!isActivePlayer || phase != TurnPhase.WaitingForEndTurn)
            {
                return AuctionValidationResult.Denied("Auctions can only be started during the purchase decision step.");
            }

            if (pendingSpaceIndex < 0 || propertyPrice <= 0)
            {
                return AuctionValidationResult.Denied("There is no unowned property waiting for purchase.");
            }

            if (isPropertyAlreadyOwned)
            {
                return AuctionValidationResult.Denied("This property already has an owner.");
            }

            return AuctionValidationResult.Ok();
        }

        public static AuctionValidationResult ValidateBid(
            int bidderSlot,
            int bidAmount,
            int startingBid,
            int currentHighestBid,
            int currentLeaderSlot,
            ulong passedMask,
            IReadOnlyList<AuctionParticipantSnapshot> participants,
            bool isPaused)
        {
            if (isPaused)
            {
                return AuctionValidationResult.Denied("Auction is paused while waiting for a disconnected player to reconnect.");
            }

            if (!TryFindParticipant(participants, bidderSlot, out AuctionParticipantSnapshot bidder) ||
                !bidder.IsActiveConnected)
            {
                return AuctionValidationResult.Denied("You are not available to bid in this auction.");
            }

            if (HasPassed(passedMask, bidderSlot))
            {
                return AuctionValidationResult.Denied("You already passed in this auction.");
            }

            if (currentHighestBid > 0 && bidderSlot == currentLeaderSlot)
            {
                return AuctionValidationResult.Denied("You already hold the highest bid.");
            }

            int minimumBid = GetMinimumNextBid(startingBid, currentHighestBid);
            if (bidAmount < minimumBid)
            {
                return AuctionValidationResult.Denied($"Minimum bid is {minimumBid}.");
            }

            if (bidAmount > bidder.Balance)
            {
                return AuctionValidationResult.Denied("You do not have enough cash for this bid.");
            }

            return AuctionValidationResult.Ok();
        }

        public static AuctionValidationResult ValidatePass(
            int pawnSlot,
            int currentLeaderSlot,
            int currentHighestBid,
            ulong passedMask,
            IReadOnlyList<AuctionParticipantSnapshot> participants,
            bool isPaused)
        {
            if (isPaused)
            {
                return AuctionValidationResult.Denied("Auction is paused while waiting for a disconnected player to reconnect.");
            }

            if (!TryFindParticipant(participants, pawnSlot, out AuctionParticipantSnapshot participant) ||
                !participant.IsActiveConnected)
            {
                return AuctionValidationResult.Denied("You are not available in this auction.");
            }

            if (HasPassed(passedMask, pawnSlot))
            {
                return AuctionValidationResult.Denied("You already passed in this auction.");
            }

            if (currentHighestBid > 0 && pawnSlot == currentLeaderSlot)
            {
                return AuctionValidationResult.Denied("You cannot pass while holding the highest bid.");
            }

            return AuctionValidationResult.Ok();
        }

        public static AuctionResolution EvaluateResolution(
            int currentHighestBid,
            int currentLeaderSlot,
            ulong passedMask,
            IReadOnlyList<AuctionParticipantSnapshot> participants,
            float remainingSeconds)
        {
            if (participants == null)
            {
                return AuctionResolution.Unsold();
            }

            int activeNonPassed = 0;
            int otherNonPassedBesidesLeader = 0;
            bool anyActiveDisconnected = false;

            for (int i = 0; i < participants.Count; i++)
            {
                AuctionParticipantSnapshot participant = participants[i];
                if (participant.IsEliminated || HasPassed(passedMask, participant.PawnSlot))
                {
                    continue;
                }

                activeNonPassed++;

                if (!participant.IsConnected)
                {
                    anyActiveDisconnected = true;
                }

                if (participant.PawnSlot != currentLeaderSlot)
                {
                    otherNonPassedBesidesLeader++;
                }
            }

            if (currentHighestBid > 0 && currentLeaderSlot >= 0)
            {
                if (otherNonPassedBesidesLeader == 0)
                {
                    return AuctionResolution.Sold(currentLeaderSlot, currentHighestBid);
                }

                if (!anyActiveDisconnected && remainingSeconds <= 0f)
                {
                    return AuctionResolution.Sold(currentLeaderSlot, currentHighestBid);
                }

                return AuctionResolution.Pending();
            }

            if (activeNonPassed == 0)
            {
                return AuctionResolution.Unsold();
            }

            if (!anyActiveDisconnected && remainingSeconds <= 0f)
            {
                return AuctionResolution.Unsold();
            }

            return AuctionResolution.Pending();
        }

        private static bool HasPassed(ulong passedMask, int pawnSlot)
        {
            return pawnSlot >= 0 && pawnSlot < 64 && (passedMask & (1UL << pawnSlot)) != 0UL;
        }

        private static bool TryFindParticipant(
            IReadOnlyList<AuctionParticipantSnapshot> participants,
            int pawnSlot,
            out AuctionParticipantSnapshot found)
        {
            if (participants != null)
            {
                for (int i = 0; i < participants.Count; i++)
                {
                    if (participants[i].PawnSlot == pawnSlot)
                    {
                        found = participants[i];
                        return true;
                    }
                }
            }

            found = default;
            return false;
        }
    }
}