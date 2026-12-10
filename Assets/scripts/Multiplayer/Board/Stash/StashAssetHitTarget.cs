using UnityEngine;

namespace MonopolyGame.Stash
{
    public enum StashAssetKind
    {
        PropertyCard,
        ActionCardStack
    }

    /// <summary>
    /// Raycast target for the future stash hover info card. The collider sits on
    /// the same object, so a hover controller can resolve the board space or the
    /// card count without knowing the view internals.
    /// </summary>
    public sealed class StashAssetHitTarget : MonoBehaviour
    {
        public StashAssetKind Kind { get; private set; }
        public int PawnSlot { get; private set; } = -1;
        public int SpaceIndex { get; private set; } = -1;
        public int CardCount { get; private set; }

        public void ConfigureProperty(int pawnSlot, int spaceIndex)
        {
            Kind = StashAssetKind.PropertyCard;
            PawnSlot = pawnSlot;
            SpaceIndex = spaceIndex;
            CardCount = 0;
        }

        public void ConfigureActionStack(int pawnSlot, int cardCount)
        {
            Kind = StashAssetKind.ActionCardStack;
            PawnSlot = pawnSlot;
            SpaceIndex = -1;
            CardCount = cardCount;
        }
    }
}
