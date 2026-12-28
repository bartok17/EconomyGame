namespace EconomyGame.Cards.Definitions
{
    public sealed class DormCheckEventCard : EventCardDefinition
    {
        public const string Id = "dorm_check";
        public const int Amount = 50;

        public DormCheckEventCard(int quantity)
            : base(
                Id,
                "Kontrola w akademiku",
                "Administracja sprawdza pokoje. Za czajnik bez certyfikatu płacą wszyscy, choć nikt się nie przyznaje.",
                "KONTROLA\n-50",
                quantity)
        {
        }

        public override void Trigger(EventCardTriggerContext context)
        {
            for (int i = 0; i < context.Players.Count; i++)
            {
                context.Actions.DeductFunds(context.Players[i].PlayerId, Amount);
            }

            context.Report($"Every player pays {Amount} to the bank.");
        }
    }
}
