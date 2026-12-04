using TMPro;
using UnityEngine;

namespace MonopolyGame.Multiplayer.Gameplay
{
    public sealed class PlayerHudEntry : MonoBehaviour
    {
        private const float InactiveAlpha = 0.7f;
        private const float OfflineAlpha = 0.45f;
        private const float EliminatedAlpha = 0.35f;

        [SerializeField] private TextMeshProUGUI nameLabel;
        [SerializeField] private TextMeshProUGUI balanceLabel;
        [SerializeField] private GameObject turnMarker;
        [SerializeField] private CanvasGroup canvasGroup;

        public void Apply(
            string displayName,
            int balance,
            bool isActivePlayer,
            ParticipantSessionStatus status = ParticipantSessionStatus.Connected, int jailTurnsRemaining = 0)
        {
            if (nameLabel != null)
            {
                nameLabel.text = status switch
                {
                    ParticipantSessionStatus.Disconnected => $"{displayName} (Offline)",
                    ParticipantSessionStatus.Eliminated   => $"{displayName} (Left)",
                    ParticipantSessionStatus.Bankrupt     => $"{displayName} (Bankrupt)",
                    _ when jailTurnsRemaining > 0         => $"{displayName} (Jail: {jailTurnsRemaining})",
                    _                                     => displayName
                };
            }

            if (balanceLabel != null)
            {
                bool outOfMatch = status == ParticipantSessionStatus.Eliminated ||
                                  status == ParticipantSessionStatus.Bankrupt;
                balanceLabel.text = outOfMatch ? "—" : balance.ToString("N0");
            }

            if (turnMarker != null)
            {
                turnMarker.SetActive(isActivePlayer &&
                                     status != ParticipantSessionStatus.Eliminated &&
                                     status != ParticipantSessionStatus.Bankrupt);
            }

            if (canvasGroup != null)
            {
                canvasGroup.alpha = status switch
                {
                    ParticipantSessionStatus.Eliminated   => EliminatedAlpha,
                    ParticipantSessionStatus.Bankrupt     => EliminatedAlpha,
                    ParticipantSessionStatus.Disconnected => OfflineAlpha,
                    _                                     => isActivePlayer ? 1f : InactiveAlpha
                };
            }
        }

        public void SetVisible(bool visible)
        {
            if (gameObject.activeSelf != visible)
            {
                gameObject.SetActive(visible);
            }
        }
    }
}