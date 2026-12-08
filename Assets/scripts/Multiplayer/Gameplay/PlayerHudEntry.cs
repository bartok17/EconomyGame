using System;
using MonopolyGame.DesignSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MonopolyGame.Multiplayer.Gameplay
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
            int pawnSlot = -1,
            bool canTrade = false)
        {
            if (nameLabel != null)
            {
                boundPawnSlot = pawnSlot;
                currentStatus = status;
                currentIsActivePlayer = isActivePlayer;

                EnsureTradeButton();
                ConfigureLabelLayout();
                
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
            ClampLabelWidth(nameLabel);
            ClampLabelWidth(balanceLabel);
        }

        private static void ClampLabelWidth(TextMeshProUGUI label)
        {
            if (label == null)
            {
                return;
            }

            RectTransform rect = label.rectTransform;
            if (rect.sizeDelta.x > 210f)
            {
                rect.sizeDelta = new Vector2(210f, rect.sizeDelta.y);
            }

            label.overflowMode = TextOverflowModes.Ellipsis;
            label.textWrappingMode = TextWrappingModes.NoWrap;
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