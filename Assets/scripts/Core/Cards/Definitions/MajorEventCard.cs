namespace EconomyGame.Cards.Definitions
{
    public sealed class MajorEventCard : EventCardDefinition
    {
        public const string Id = "major";
        public const int Amount = 200;

        public MajorEventCard(int quantity)
            : base(
                Id,
                "Drugi kierunek",
                "Ktoś zapisał się na drugi kierunek dla sportu. Rachunek za ten sport dostaje najbogatszy.",
                "KIERUNEK\n-200",
                quantity)
        {
        }

        public override void Trigger(EventCardTriggerContext context)
        {
            if (!context.TryGetRichest(out CardPlayerState richest))
            {
                return;
            }

            context.Actions.DeductFunds(richest.PlayerId, Amount);
            context.Report($"{richest.Label} (richest) pays {Amount} to the bank.");
        }
    }
}
