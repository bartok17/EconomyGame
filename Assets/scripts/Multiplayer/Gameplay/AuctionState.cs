using System;
using Unity.Netcode;

namespace MonopolyGame.Multiplayer.Gameplay
{
    public struct AuctionState : INetworkSerializable, IEquatable<AuctionState>
    {
        public bool IsActive;
        public int AuctionId;
        public int InitiatorPawnSlot;
        public int SpaceIndex;
        public int NominalPrice;
        public int StartingBid;
        public int CurrentHighestBid;
        public int HighestBidderPawnSlot;
        public ulong PassedMask;
        public float RemainingSeconds;
        public bool IsPaused;
        public int PausedForPawnSlot;

        public AuctionState(
            bool isActive,
            int auctionId,
            int initiatorPawnSlot,
            int spaceIndex,
            int nominalPrice,
            int startingBid,
            int currentHighestBid,
            int highestBidderPawnSlot,
            ulong passedMask,
            float remainingSeconds,
            bool isPaused,
            int pausedForPawnSlot)
        {
            IsActive = isActive;
            AuctionId = auctionId;
            InitiatorPawnSlot = initiatorPawnSlot;
            SpaceIndex = spaceIndex;
            NominalPrice = nominalPrice;
            StartingBid = startingBid;
            CurrentHighestBid = currentHighestBid;
            HighestBidderPawnSlot = highestBidderPawnSlot;
            PassedMask = passedMask;
            RemainingSeconds = remainingSeconds;
            IsPaused = isPaused;
            PausedForPawnSlot = pausedForPawnSlot;
        }

        public bool HasActiveAuction => IsActive && AuctionId > 0 && SpaceIndex >= 0;

        public bool HasHighestBid => HighestBidderPawnSlot >= 0 && CurrentHighestBid > 0;

        public bool HasPassed(int pawnSlot)
        {
            return pawnSlot >= 0 && pawnSlot < 64 && (PassedMask & (1UL << pawnSlot)) != 0UL;
        }

        public int GetMinimumNextBid(int minIncrement = 1)
        {
            return AuctionRules.GetMinimumNextBid(StartingBid, CurrentHighestBid, minIncrement);
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref IsActive);
            serializer.SerializeValue(ref AuctionId);
            serializer.SerializeValue(ref InitiatorPawnSlot);
            serializer.SerializeValue(ref SpaceIndex);
            serializer.SerializeValue(ref NominalPrice);
            serializer.SerializeValue(ref StartingBid);
            serializer.SerializeValue(ref CurrentHighestBid);
            serializer.SerializeValue(ref HighestBidderPawnSlot);
            serializer.SerializeValue(ref PassedMask);
            serializer.SerializeValue(ref RemainingSeconds);
            serializer.SerializeValue(ref IsPaused);
            serializer.SerializeValue(ref PausedForPawnSlot);
        }

        public bool Equals(AuctionState other)
        {
            return IsActive == other.IsActive &&
                   AuctionId == other.AuctionId &&
                   InitiatorPawnSlot == other.InitiatorPawnSlot &&
                   SpaceIndex == other.SpaceIndex &&
                   NominalPrice == other.NominalPrice &&
                   StartingBid == other.StartingBid &&
                   CurrentHighestBid == other.CurrentHighestBid &&
                   HighestBidderPawnSlot == other.HighestBidderPawnSlot &&
                   PassedMask == other.PassedMask &&
                   RemainingSeconds.Equals(other.RemainingSeconds) &&
                   IsPaused == other.IsPaused &&
                   PausedForPawnSlot == other.PausedForPawnSlot;
        }
    }
}