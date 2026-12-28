using System;
using System.Collections.Generic;
using EconomyGame.Cards.Definitions;

namespace EconomyGame.Cards
{
    /// <summary>
    /// Default event deck composition. Register new event card definitions here
    /// with the quantity that should exist in a fresh deck.
    /// </summary>
    public static class EventCardCatalog
    {
        public const int DefaultCardQuantity = 6;
        private const int DormCheckQuantity = 4;
        private const int RectorDayQuantity = 4;
        private const int MajorQuantity = 3;
        private const int GiftFundQuantity = 3;

        public static IReadOnlyList<EventCardDefinition> CreateDefaultDefinitions()
        {
            return new List<EventCardDefinition>
            {
                new CharityEventCard(DefaultCardQuantity),
                new LateFeeEventCard(DefaultCardQuantity),
                new DormCheckEventCard(DormCheckQuantity),
                new RectorDayEventCard(RectorDayQuantity),
                new MajorEventCard(MajorQuantity),
                new GiftFundEventCard(GiftFundQuantity)
            };
        }

        public static EventCardDeck CreateDefaultDeck(Random random = null)
        {
            return new EventCardDeck(CreateDefaultDefinitions(), random);
        }
    }
}
