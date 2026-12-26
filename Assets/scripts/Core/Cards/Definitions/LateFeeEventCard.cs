namespace EconomyGame.Cards.Definitions
{
    public sealed class LateFeeEventCard : EventCardDefinition
    {
        public const string Id = "late_fee";
        public const int Amount = 100;

        public LateFeeEventCard(int quantity)
            : base(
                Id,
                "Przetrzymana książka",
                "Książka z biblioteki leżała pod łóżkiem od października. Karę płaci następny w kolejce — tak jakoś wyszło.",
                "KARA\n-100",
                quantity)
        {
        }

        public override void Trigger(EventCardTriggerContext context)
        {
            if (!context.TryGetNextAfter(context.DrawingPawnSlot, out CardPlayerState target))
            {
                context.Report("No other player to charge.");
                return;
            }

            context.Actions.DeductFunds(target.PlayerId, Amount);
            context.Report($"{target.Label} pays {Amount} to the bank.");
        }
    }
}
