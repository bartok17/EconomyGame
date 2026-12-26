namespace EconomyGame.Cards.Definitions
{
    public sealed class RectorDayEventCard : EventCardDefinition
    {
        public const string Id = "rector_day";
        public const int Amount = 100;

        public RectorDayEventCard(int quantity)
            : base(
                Id,
                "Dzień rektorski",
                "Rektor ogłasza dzień wolny. Zamiast wykładów wszyscy dostają po stówce i idą odespać.",
                "REKTOR\n+100",
                quantity)
        {
        }

        public override void Trigger(EventCardTriggerContext context)
        {
            for (int i = 0; i < context.Players.Count; i++)
            {
                context.Actions.AddFunds(context.Players[i].PlayerId, Amount);
            }

            context.Report($"Every player collects {Amount} from the bank.");
        }
    }
}
