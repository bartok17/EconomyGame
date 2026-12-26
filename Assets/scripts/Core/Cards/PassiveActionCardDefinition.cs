namespace EconomyGame.Cards
{
    /// <summary>
    /// Resolves automatically when its condition is met; the server checks the
    /// holder's hand, so nothing is revealed and no response is awaited.
    /// </summary>
    public abstract class PassiveActionCardDefinition : ActionCardDefinition
    {
        protected PassiveActionCardDefinition(
            string cardId,
            string displayName,
            string description,
            string shortLabel,
            int quantity)
            : base(cardId, displayName, description, shortLabel, quantity)
        {
        }

        public sealed override CardTiming Timing => CardTiming.Passive;

        public sealed override void Play(ActionCardPlayContext context)
        {
        }

        /// <summary>
        /// Called on the server when another player's card may affect the
        /// holder. Return true when the card fires (it is then consumed).
        /// </summary>
        public virtual bool TryReact(ActionCardReactionContext context)
        {
            return false;
        }

        public virtual bool TryEscapeJail()
        {
            return false;
        }

        public virtual int ApplyTaxDiscount(int amount)
        {
            return 0;
        }
    }
}
