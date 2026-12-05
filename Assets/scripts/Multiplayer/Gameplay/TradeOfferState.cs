using System;
using System.Collections.Generic;
using Unity.Netcode;

namespace MonopolyGame.Multiplayer.Gameplay
{
    public struct TradeOfferState : INetworkSerializable, IEquatable<TradeOfferState>
    {
        public bool IsActive;
        public int OfferId;
        public int InitiatorPawnSlot;
        public int RecipientPawnSlot;
        public int InitiatorCash;
        public int RecipientCash;
        public ulong InitiatorPropertyMask;
        public ulong RecipientPropertyMask;

        public TradeOfferState(
            bool isActive,
            int offerId,
            int initiatorPawnSlot,
            int recipientPawnSlot,
            int initiatorCash,
            int recipientCash,
            ulong initiatorPropertyMask,
            ulong recipientPropertyMask)
        {
            IsActive = isActive;
            OfferId = offerId;
            InitiatorPawnSlot = initiatorPawnSlot;
            RecipientPawnSlot = recipientPawnSlot;
            InitiatorCash = initiatorCash;
            RecipientCash = recipientCash;
            InitiatorPropertyMask = initiatorPropertyMask;
            RecipientPropertyMask = recipientPropertyMask;
        }

        public bool HasActiveOffer =>
            IsActive &&
            OfferId > 0 &&
            InitiatorPawnSlot >= 0 &&
            RecipientPawnSlot >= 0 &&
            InitiatorPawnSlot != RecipientPawnSlot;

        public bool IncludesInitiatorSpace(int spaceIndex)
        {
            return spaceIndex >= 0 && spaceIndex < 64 && (InitiatorPropertyMask & (1UL << spaceIndex)) != 0;
        }

        public bool IncludesRecipientSpace(int spaceIndex)
        {
            return spaceIndex >= 0 && spaceIndex < 64 && (RecipientPropertyMask & (1UL << spaceIndex)) != 0;
        }

        public int GetInitiatorPropertyCount() => CountBits(InitiatorPropertyMask);

        public int GetRecipientPropertyCount() => CountBits(RecipientPropertyMask);

        public void GetInitiatorSpaceIndices(int spaceCount, List<int> buffer)
        {
            DecodePropertyMask(InitiatorPropertyMask, spaceCount, buffer);
        }

        public void GetRecipientSpaceIndices(int spaceCount, List<int> buffer)
        {
            DecodePropertyMask(RecipientPropertyMask, spaceCount, buffer);
        }

        public static bool TryEncodePropertyMask(IReadOnlyList<int> spaceIndices, out ulong mask)
        {
            mask = 0UL;
            if (spaceIndices == null)
            {
                return true;
            }

            for (int i = 0; i < spaceIndices.Count; i++)
            {
                int index = spaceIndices[i];
                if (index < 0 || index >= 64)
                {
                    return false;
                }

                mask |= 1UL << index;
            }

            return true;
        }

        public static bool HasOutOfRangeBits(ulong mask, int spaceCount)
        {
            if (spaceCount <= 0)
            {
                return mask != 0UL;
            }

            if (spaceCount >= 64)
            {
                return false;
            }

            ulong validMask = (1UL << spaceCount) - 1UL;
            return (mask & ~validMask) != 0UL;
        }

        public static void DecodePropertyMask(ulong mask, int spaceCount, List<int> buffer)
        {
            if (buffer == null)
            {
                return;
            }

            buffer.Clear();
            int limit = spaceCount < 64 ? spaceCount : 64;

            for (int i = 0; i < limit; i++)
            {
                if ((mask & (1UL << i)) != 0UL)
                {
                    buffer.Add(i);
                }
            }
        }

        private static int CountBits(ulong mask)
        {
            int count = 0;
            while (mask != 0UL)
            {
                count += (int)(mask & 1UL);
                mask >>= 1;
            }

            return count;
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref IsActive);
            serializer.SerializeValue(ref OfferId);
            serializer.SerializeValue(ref InitiatorPawnSlot);
            serializer.SerializeValue(ref RecipientPawnSlot);
            serializer.SerializeValue(ref InitiatorCash);
            serializer.SerializeValue(ref RecipientCash);
            serializer.SerializeValue(ref InitiatorPropertyMask);
            serializer.SerializeValue(ref RecipientPropertyMask);
        }

        public bool Equals(TradeOfferState other)
        {
            return IsActive == other.IsActive &&
                   OfferId == other.OfferId &&
                   InitiatorPawnSlot == other.InitiatorPawnSlot &&
                   RecipientPawnSlot == other.RecipientPawnSlot &&
                   InitiatorCash == other.InitiatorCash &&
                   RecipientCash == other.RecipientCash &&
                   InitiatorPropertyMask == other.InitiatorPropertyMask &&
                   RecipientPropertyMask == other.RecipientPropertyMask;
        }
    }
}