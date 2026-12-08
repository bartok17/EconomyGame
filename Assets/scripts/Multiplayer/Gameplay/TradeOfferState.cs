using System;
using System.Collections.Generic;
using System.Text;
using Unity.Collections;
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
        public FixedString64Bytes InitiatorCardIds;
        public FixedString64Bytes RecipientCardIds;

        public TradeOfferState(
            bool isActive,
            int offerId,
            int initiatorPawnSlot,
            int recipientPawnSlot,
            int initiatorCash,
            int recipientCash,
            ulong initiatorPropertyMask,
            ulong recipientPropertyMask)
            : this(
                isActive,
                offerId,
                initiatorPawnSlot,
                recipientPawnSlot,
                initiatorCash,
                recipientCash,
                initiatorPropertyMask,
                recipientPropertyMask,
                default,
                default)
        {
        }

        public TradeOfferState(
            bool isActive,
            int offerId,
            int initiatorPawnSlot,
            int recipientPawnSlot,
            int initiatorCash,
            int recipientCash,
            ulong initiatorPropertyMask,
            ulong recipientPropertyMask,
            FixedString64Bytes initiatorCardIds,
            FixedString64Bytes recipientCardIds)
        {
            IsActive = isActive;
            OfferId = offerId;
            InitiatorPawnSlot = initiatorPawnSlot;
            RecipientPawnSlot = recipientPawnSlot;
            InitiatorCash = initiatorCash;
            RecipientCash = recipientCash;
            InitiatorPropertyMask = initiatorPropertyMask;
            RecipientPropertyMask = recipientPropertyMask;
            InitiatorCardIds = initiatorCardIds;
            RecipientCardIds = recipientCardIds;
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
        
        public int GetInitiatorCardCount() => CountCardIds(InitiatorCardIds);

        public int GetRecipientCardCount() => CountCardIds(RecipientCardIds);

        public void GetInitiatorSpaceIndices(int spaceCount, List<int> buffer)
        {
            DecodePropertyMask(InitiatorPropertyMask, spaceCount, buffer);
        }

        public void GetRecipientSpaceIndices(int spaceCount, List<int> buffer)
        {
            DecodePropertyMask(RecipientPropertyMask, spaceCount, buffer);
        }
        
        public void GetInitiatorCardIds(List<int> buffer)
        {
            TryDecodeCardIds(InitiatorCardIds, buffer);
        }

        public void GetRecipientCardIds(List<int> buffer)
        {
            TryDecodeCardIds(RecipientCardIds, buffer);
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
        
        public static bool TryEncodeCardIds(IReadOnlyList<int> cardInstanceIds, out FixedString64Bytes encoded)
        {
            encoded = default;
            if (cardInstanceIds == null || cardInstanceIds.Count == 0)
            {
                return true;
            }

            var seen = new HashSet<int>();
            var builder = new StringBuilder(cardInstanceIds.Count * 4);

            for (int i = 0; i < cardInstanceIds.Count; i++)
            {
                int id = cardInstanceIds[i];
                if (id <= 0 || !seen.Add(id))
                {
                    return false;
                }

                if (builder.Length > 0)
                {
                    builder.Append(',');
                }

                builder.Append(id);
            }

            string text = builder.ToString();
            if (Encoding.UTF8.GetByteCount(text) > 60)
            {
                return false;
            }

            encoded = new FixedString64Bytes(text);
            return true;
        }

        public static bool TryDecodeCardIds(FixedString64Bytes encoded, List<int> buffer)
        {
            if (buffer == null)
            {
                return false;
            }

            buffer.Clear();
            string raw = encoded.ToString();
            if (string.IsNullOrWhiteSpace(raw))
            {
                return true;
            }

            var seen = new HashSet<int>();
            string[] parts = raw.Split(',');

            for (int i = 0; i < parts.Length; i++)
            {
                if (!int.TryParse(parts[i], out int id) || id <= 0 || !seen.Add(id))
                {
                    buffer.Clear();
                    return false;
                }

                buffer.Add(id);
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
        
        private static int CountCardIds(FixedString64Bytes encoded)
        {
            string raw = encoded.ToString();
            if (string.IsNullOrWhiteSpace(raw))
            {
                return 0;
            }

            int count = 1;
            for (int i = 0; i < raw.Length; i++)
            {
                if (raw[i] == ',')
                {
                    count++;
                }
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
            serializer.SerializeValue(ref InitiatorCardIds);
            serializer.SerializeValue(ref RecipientCardIds);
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
                   RecipientPropertyMask == other.RecipientPropertyMask &&
                   InitiatorCardIds.Equals(other.InitiatorCardIds) &&
                   RecipientCardIds.Equals(other.RecipientCardIds);
        }
    }
}