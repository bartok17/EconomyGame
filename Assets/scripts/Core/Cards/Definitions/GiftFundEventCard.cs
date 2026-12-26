namespace EconomyGame.Cards.Definitions
{
    public sealed class GiftFundEventCard : EventCardDefinition
    {
        public const string Id = "gift_fund";
        public const int Amount = 50;

        public GiftFundEventCard(int quantity)
            : base(
                Id,
                "Prezent dla prowadzącego",
                "Koniec semestru, wypada się zrzucić na prezent. Składkę zbiera dobierający — jak zwykle.",
                "PREZENT\n-50",
                quantity)
        {
        }

        public override void Trigger(EventCardTriggerContext context)
        {
            if (!context.TryGetDrawingPlayer(out CardPlayerState drawer))
            {
                return;
            }

            int payers = 0;

            for (int i = 0; i < context.Players.Count; i++)
            {
                CardPlayerState payer = context.Players[i];

                if (payer.PawnSlot == drawer.PawnSlot)
                {
                    continue;
                }

                context.Actions.TransferFunds(payer.PlayerId, drawer.PlayerId, Amount);
                payers++;
            }

            if (payers == 0)
            {
                context.Report("No other player to charge.");
                return;
            }

            context.Report($"Every other player pays {Amount} to {drawer.Label}.");
        }
    }
}
