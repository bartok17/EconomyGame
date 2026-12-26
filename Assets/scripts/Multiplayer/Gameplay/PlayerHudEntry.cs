using System;
using EconomyGame.DesignSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EconomyGame.Multiplayer.Gameplay
{
    public sealed class PlayerHudEntry : MonoBehaviour
    {
        private const float InactiveAlpha = 0.7f;
        private const float TradeReadyAlpha = 0.92f;
        private const float OfflineAlpha = 0.45f;
        private const float EliminatedAlpha = 0.35f;

        [SerializeField] private TextMeshProUGUI nameLabel;
        [SerializeField] private TextMeshProUGUI balanceLabel;
        [SerializeField] private GameObject turnMarker;
        [SerializeField] private CanvasGroup canvasGroup;
        
        private TextMeshProUGUI cardsLabel;
        private Button tradeButton;
        private int boundPawnSlot = -1;
        private ParticipantSessionStatus currentStatus = ParticipantSessionStatus.Connected;
        private bool currentIsActivePlayer;
        private bool canTradeNow;

        public event Action<int> TradeRequested;

        public void Apply(
            string displayName,
            int balance,
            bool isActivePlayer,
            ParticipantSessionStatus status = ParticipantSessionStatus.Connected, 
            int jailTurnsRemaining = 0,
            int skipTurnsRemaining = 0,
            int pawnSlot = -1,
            bool canTrade = false,
            string cardsSummary = "")
        {
            boundPawnSlot = pawnSlot;
            currentStatus = status;
            currentIsActivePlayer = isActivePlayer;

            EnsureTradeButton();
            EnsureCardsLabel();
            ConfigureLabelLayout();
                
            bool outOfMatch = status == ParticipantSessionStatus.Eliminated ||
                              status == ParticipantSessionStatus.Bankrupt;
            
            if (nameLabel != null)
            {
                nameLabel.text = status switch
                {
                    ParticipantSessionStatus.Disconnected => $"{displayName} (Offline)",
                    ParticipantSessionStatus.Eliminated   => $"{displayName} (Left)",
                    ParticipantSessionStatus.Bankrupt     => $"{displayName} (Bankrupt)",
                    _ when jailTurnsRemaining > 0 && skipTurnsRemaining > 0
                        => $"{displayName} (Jail: {jailTurnsRemaining}, Skip: {skipTurnsRemaining})",
                    _ when jailTurnsRemaining > 0         => $"{displayName} (Jail: {jailTurnsRemaining})",
                    _ when skipTurnsRemaining > 0         => $"{displayName} (Skip: {skipTurnsRemaining})",
                    _                                     => displayName
                };
            }

            if (balanceLabel != null)
            {
                balanceLabel.text = outOfMatch ? "—" : balance.ToString("N0");
            }
            
            if (cardsLabel != null)
            {
                cardsLabel.text = outOfMatch
                    ? "—"
                    : (string.IsNullOrEmpty(cardsSummary) ? "Cards: —" : cardsSummary);
            }

            if (turnMarker != null)
            {
                turnMarker.SetActive(isActivePlayer && !outOfMatch);
            }
            
            SetTradeInteractable(canTrade);
        }
        
        public void SetTradeInteractable(bool canInitiateTrade)
        {
            EnsureTradeButton();

            bool outOfMatch = currentStatus == ParticipantSessionStatus.Eliminated ||
                              currentStatus == ParticipantSessionStatus.Bankrupt;
            canTradeNow = canInitiateTrade &&
                          boundPawnSlot >= 0 &&
                          currentStatus == ParticipantSessionStatus.Connected;

            if (tradeButton != null)
            {
                tradeButton.gameObject.SetActive(boundPawnSlot >= 0 && !outOfMatch);
                tradeButton.interactable = canTradeNow;
            }

            RefreshAlpha();
        }

        public void SetVisible(bool visible)
        {
            if (gameObject.activeSelf != visible)
            {
                gameObject.SetActive(visible);
            }
        }
        
        private void RefreshAlpha()
        {
            if (canvasGroup == null)
            {
                return;
            }

            canvasGroup.alpha = currentStatus switch
            {
                ParticipantSessionStatus.Eliminated   => EliminatedAlpha,
                ParticipantSessionStatus.Bankrupt     => EliminatedAlpha,
                ParticipantSessionStatus.Disconnected => OfflineAlpha,
                _ when currentIsActivePlayer          => 1f,
                _ when canTradeNow                    => TradeReadyAlpha,
                _                                     => InactiveAlpha
            };
        }

        private void ConfigureLabelLayout()
        {
            ClampLabelRow(nameLabel, yPosition: 23f, height: 21f, TextOverflowModes.Ellipsis);
            ClampLabelRow(balanceLabel, yPosition: 0f, height: 26f, TextOverflowModes.Overflow);
            ClampLabelRow(cardsLabel, yPosition: -23f, height: 20f, TextOverflowModes.Ellipsis);
        }

        private static void ClampLabelRow(
            TextMeshProUGUI label,
            float yPosition,
            float height,
            TextOverflowModes overflowMode)
        {
            if (label == null)
            {
                return;
            }

            RectTransform rect = label.rectTransform;
            float width = Mathf.Min(rect.sizeDelta.x > 0f ? rect.sizeDelta.x : 210f, 210f);
            rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, yPosition);
            rect.sizeDelta = new Vector2(width, height);

            label.overflowMode = overflowMode;
            label.textWrappingMode = TextWrappingModes.NoWrap;
        }
        
        private void EnsureCardsLabel()
        {
            if (cardsLabel != null)
            {
                return;
            }

            Transform existing = transform.Find("CardsLabel");
            if (existing != null)
            {
                cardsLabel = existing.GetComponent<TextMeshProUGUI>();
                if (cardsLabel != null)
                {
                    return;
                }
            }

            var labelObject = new GameObject("CardsLabel", typeof(RectTransform));
            var rect = (RectTransform)labelObject.transform;
            rect.SetParent(transform, false);
            rect.anchorMin = new Vector2(0f, 0.5f);
            rect.anchorMax = new Vector2(0f, 0.5f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.anchoredPosition = new Vector2(18f, -20f);
            rect.sizeDelta = new Vector2(210f, 20f);

            cardsLabel = labelObject.AddComponent<TextMeshProUGUI>();
            cardsLabel.alignment = TextAlignmentOptions.MidlineLeft;
            cardsLabel.overflowMode = TextOverflowModes.Ellipsis;
            cardsLabel.textWrappingMode = TextWrappingModes.NoWrap;
            cardsLabel.raycastTarget = false;

            UIStyleSheet sheet = UIStyleSheetLocator.Instance;
            if (sheet != null)
            {
                sheet.ApplyTextStyle(cardsLabel, TextStyle.Accent);
            }
            else if (nameLabel != null)
            {
                cardsLabel.font = nameLabel.font;
                cardsLabel.color = new Color(0.80f, 0.88f, 1.00f);
            }

            cardsLabel.fontSize = 12f;
        }

        private void EnsureTradeButton()
        {
            if (tradeButton != null)
            {
                return;
            }

            Transform existing = transform.Find("TradeButton");
            if (existing != null)
            {
                tradeButton = existing.GetComponent<Button>();
                if (tradeButton != null)
                {
                    tradeButton.onClick.RemoveListener(HandleTradeClicked);
                    tradeButton.onClick.AddListener(HandleTradeClicked);
                }
                return;
            }

            var buttonObject = new GameObject("TradeButton", typeof(RectTransform));
            var rect = (RectTransform)buttonObject.transform;
            rect.SetParent(transform, false);
            rect.anchorMin = new Vector2(1f, 0.5f);
            rect.anchorMax = new Vector2(1f, 0.5f);
            rect.pivot = new Vector2(1f, 0.5f);
            rect.anchoredPosition = new Vector2(turnMarker != null ? -52f : -16f, 0f);
            rect.sizeDelta = new Vector2(88f, 36f);

            UIStyleSheet sheet = UIStyleSheetLocator.Instance;

            var image = buttonObject.AddComponent<Image>();
            image.color = Color.white;

            tradeButton = buttonObject.AddComponent<Button>();
            tradeButton.targetGraphic = image;
            tradeButton.onClick.AddListener(HandleTradeClicked);

            Color baseColor = sheet != null ? sheet.GetButtonColor(ButtonRole.Primary) : new Color(0.22f, 0.52f, 0.92f);
            ColorBlock colors = tradeButton.colors;
            colors.normalColor = baseColor;
            colors.highlightedColor = baseColor * (sheet != null ? sheet.ButtonHighlightMultiplier : 1.2f);
            colors.pressedColor = baseColor * (sheet != null ? sheet.ButtonPressedMultiplier : 0.8f);
            colors.selectedColor = baseColor;
            colors.disabledColor = baseColor * (sheet != null ? sheet.ButtonDisabledMultiplier : 0.5f);
            tradeButton.colors = colors;

            var labelObject = new GameObject("Text", typeof(RectTransform));
            var labelRect = (RectTransform)labelObject.transform;
            labelRect.SetParent(rect, false);
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;

            var label = labelObject.AddComponent<TextMeshProUGUI>();
            label.text = "Trade";
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.raycastTarget = false;
            label.color = sheet != null ? sheet.ButtonTextColor : Color.white;
            label.fontSize = 16f;

            if (sheet != null && sheet.DefaultFont != null)
            {
                label.font = sheet.DefaultFont;
                sheet.ApplyOutline(label);
            }
        }

        private void HandleTradeClicked()
        {
            if (boundPawnSlot >= 0)
            {
                TradeRequested?.Invoke(boundPawnSlot);
            }
        }
    }
}