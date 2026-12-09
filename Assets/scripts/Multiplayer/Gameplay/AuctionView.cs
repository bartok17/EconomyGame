using System;
using MonopolyGame.DesignSystem;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace MonopolyGame.Multiplayer.Gameplay
{
    public sealed class AuctionView : MonoBehaviour
    {
        private const float ModalWidth = 540f;

        private MultiplayerGameSessionController session;
        private string pendingRejectionMessage = string.Empty;
        private int lastAuctionId;
        private bool isHidden;

        private RectTransform backdropRoot;
        private RectTransform modalPanel;
        private RectTransform collapsedBar;

        private TextMeshProUGUI timerText;
        private Button hideButton;

        private Image propertySwatchImage;
        private TextMeshProUGUI propertyTitleText;
        private TextMeshProUGUI propertyMetaText;

        private TextMeshProUGUI currentBidValueText;
        private TextMeshProUGUI leaderText;
        private TextMeshProUGUI localCashText;
        private TextMeshProUGUI statusText;
        private TextMeshProUGUI errorText;

        private Button bidButton1;
        private Button bidButton2;
        private Button bidButton3;
        private Button passButton;

        private TextMeshProUGUI bidLabel1;
        private TextMeshProUGUI bidLabel2;
        private TextMeshProUGUI bidLabel3;

        private int bidAmount1;
        private int bidAmount2;
        private int bidAmount3;

        private TextMeshProUGUI collapsedLabel;
        private Button showButton;

        public bool IsOpen => session != null && session.HasActiveAuction;

        public void Bind(MultiplayerGameSessionController controller)
        {
            if (session != null)
            {
                session.AuctionChanged -= HandleSessionChanged;
                session.AuctionRejected -= HandleAuctionRejected;
                session.EconomyChanged -= HandleSessionChanged;
                session.ParticipantsChanged -= HandleSessionChanged;
                session.GameOverChanged -= HandleSessionChanged;
            }

            session = controller;

            if (session != null)
            {
                session.AuctionChanged += HandleSessionChanged;
                session.AuctionRejected += HandleAuctionRejected;
                session.EconomyChanged += HandleSessionChanged;
                session.ParticipantsChanged += HandleSessionChanged;
                session.GameOverChanged += HandleSessionChanged;
            }

            Refresh();
        }

        private void OnDestroy()
        {
            Bind(null);

            if (backdropRoot != null)
            {
                Destroy(backdropRoot.gameObject);
            }

            if (collapsedBar != null)
            {
                Destroy(collapsedBar.gameObject);
            }
        }

        private void HandleAuctionRejected(string reason)
        {
            pendingRejectionMessage = reason ?? string.Empty;
            Refresh();
        }

        private void HandleSessionChanged()
        {
            if (session == null || !session.HasActiveAuction)
            {
                pendingRejectionMessage = string.Empty;
            }

            Refresh();
        }

        private void HideToBar()
        {
            isHidden = true;
            Refresh();
        }

        private void ShowFromBar()
        {
            isHidden = false;
            Refresh();
        }

        private void Refresh()
        {
            EnsureUi();
            if (backdropRoot == null || collapsedBar == null)
            {
                return;
            }

            if (session == null || session.IsGameOver || !session.HasActiveAuction)
            {
                lastAuctionId = 0;
                isHidden = false;
                backdropRoot.gameObject.SetActive(false);
                collapsedBar.gameObject.SetActive(false);
                return;
            }

            AuctionState offer = session.ActiveAuction;
            if (offer.AuctionId != lastAuctionId)
            {
                lastAuctionId = offer.AuctionId;
                isHidden = false;
                pendingRejectionMessage = string.Empty;
            }

            string spaceName = session.GetBoardSpaceName(offer.SpaceIndex);
            if (string.IsNullOrWhiteSpace(spaceName))
            {
                spaceName = $"Space {offer.SpaceIndex}";
            }

            int secondsLeft = Mathf.Max(0, Mathf.CeilToInt(offer.RemainingSeconds));

            if (isHidden)
            {
                backdropRoot.gameObject.SetActive(false);
                collapsedBar.gameObject.SetActive(true);

                string bidLabel = offer.HasHighestBid ? offer.CurrentHighestBid.ToString() : $"Min {offer.StartingBid}";
                string timerLabel = offer.IsPaused ? "PAUSED" : $"{secondsLeft}s";
                collapsedLabel.text = $"Auction: {spaceName}  ·  {bidLabel}  ({timerLabel})";
                LayoutRebuilder.ForceRebuildLayoutImmediate(collapsedBar);
                return;
            }

            collapsedBar.gameObject.SetActive(false);
            backdropRoot.gameObject.SetActive(true);

            UIStyleSheet sheet = UIStyleSheetLocator.Instance;

            propertySwatchImage.color = session.GetPropertyGroupColor(offer.SpaceIndex);
            propertyTitleText.text = spaceName;
            int baseRent = session.GetPropertyRentForLevel(offer.SpaceIndex, 0);
            propertyMetaText.text = $"Price: {offer.NominalPrice}   ·   Start (50%): {offer.StartingBid}   ·   Base rent: {baseRent}";

            if (offer.IsPaused)
            {
                timerText.text = "PAUSED";
                if (sheet != null)
                {
                    timerText.color = sheet.GetTextColor(TextStyle.Warning);
                }
            }
            else
            {
                timerText.text = $"{secondsLeft}s";
                if (sheet != null)
                {
                    timerText.color = sheet.GetTextColor(secondsLeft <= 3 ? TextStyle.Error : TextStyle.Info);
                }
            }

            currentBidValueText.text = offer.HasHighestBid
                ? $"Current bid: {offer.CurrentHighestBid}"
                : $"Current bid: —   (open at {offer.StartingBid})";

            if (offer.HasHighestBid)
            {
                string leaderName = session.GetPlayerDisplayName(offer.HighestBidderPawnSlot);
                leaderText.text = $"Leader: {leaderName}";
                if (sheet != null)
                {
                    leaderText.color = sheet.GetPlayerColor(ToPlayerColorRole(offer.HighestBidderPawnSlot));
                }
            }
            else
            {
                leaderText.text = "Leader: —";
                if (sheet != null)
                {
                    leaderText.color = sheet.GetTextColor(TextStyle.Muted);
                }
            }

            int localSlot = session.GetLocalPawnSlot();
            int localBalance = session.GetLocalPlayerBalance();
            localCashText.text = $"Your cash: {localBalance:N0}";

            bool isLocalConnected = localSlot >= 0 && session.GetParticipantStatus(localSlot) == ParticipantSessionStatus.Connected;
            bool hasPassed = localSlot >= 0 && offer.HasPassed(localSlot);
            bool isLeader = offer.HasHighestBid && localSlot == offer.HighestBidderPawnSlot;

            if (offer.IsPaused)
            {
                string disconnectedName = offer.PausedForPawnSlot >= 0
                    ? session.GetPlayerDisplayName(offer.PausedForPawnSlot)
                    : "a player";
                statusText.text = $"Paused — waiting for {disconnectedName} to reconnect...";
                if (sheet != null)
                {
                    statusText.color = sheet.GetTextColor(TextStyle.Warning);
                }
            }
            else if (!isLocalConnected)
            {
                statusText.text = "Spectating auction.";
                if (sheet != null)
                {
                    statusText.color = sheet.GetTextColor(TextStyle.Muted);
                }
            }
            else if (hasPassed)
            {
                statusText.text = "You passed — waiting for other players...";
                if (sheet != null)
                {
                    statusText.color = sheet.GetTextColor(TextStyle.Muted);
                }
            }
            else if (isLeader)
            {
                statusText.text = "You currently hold the highest bid.";
                if (sheet != null)
                {
                    statusText.color = sheet.GetTextColor(TextStyle.Success);
                }
            }
            else
            {
                statusText.text = offer.HasHighestBid
                    ? "Place a higher bid or pass."
                    : "Place the opening 50% bid or pass.";
                if (sheet != null)
                {
                    statusText.color = sheet.GetTextColor(TextStyle.Info);
                }
            }

            if (offer.HasHighestBid)
            {
                bidAmount1 = offer.CurrentHighestBid + 10;
                bidAmount2 = offer.CurrentHighestBid + 50;
                bidAmount3 = offer.CurrentHighestBid + 100;
                bidLabel1.text = $"+10 ({bidAmount1})";
                bidLabel2.text = $"+50 ({bidAmount2})";
                bidLabel3.text = $"+100 ({bidAmount3})";
            }
            else
            {
                bidAmount1 = offer.StartingBid;
                bidAmount2 = offer.StartingBid + 50;
                bidAmount3 = offer.StartingBid + 100;
                bidLabel1.text = $"Bid {bidAmount1} (50%)";
                bidLabel2.text = $"Bid {bidAmount2}";
                bidLabel3.text = $"Bid {bidAmount3}";
            }

            bool canBidBase = isLocalConnected && !offer.IsPaused && !hasPassed && !isLeader;
            bidButton1.interactable = canBidBase && localBalance >= bidAmount1;
            bidButton2.interactable = canBidBase && localBalance >= bidAmount2;
            bidButton3.interactable = canBidBase && localBalance >= bidAmount3;
            passButton.interactable = canBidBase;

            errorText.text = pendingRejectionMessage;
            errorText.gameObject.SetActive(!string.IsNullOrEmpty(pendingRejectionMessage));

            LayoutRebuilder.ForceRebuildLayoutImmediate(modalPanel);
        }

        private void HandleBidButtonClicked(int amount)
        {
            if (session == null || !session.HasActiveAuction)
            {
                return;
            }

            pendingRejectionMessage = string.Empty;
            session.RequestPlaceAuctionBid(amount);
        }

        private void HandlePassClicked()
        {
            if (session == null || !session.HasActiveAuction)
            {
                return;
            }

            pendingRejectionMessage = string.Empty;
            session.RequestPassAuction();
        }

        private void EnsureUi()
        {
            if (backdropRoot != null)
            {
                return;
            }

            Canvas canvas = ResolveCanvas();
            if (canvas == null)
            {
                return;
            }

            UIStyleSheet sheet = UIStyleSheetLocator.Instance;

            var overlayObj = new GameObject("AuctionOverlayRoot", typeof(RectTransform));
            backdropRoot = (RectTransform)overlayObj.transform;
            backdropRoot.SetParent(canvas.transform, false);
            backdropRoot.anchorMin = Vector2.zero;
            backdropRoot.anchorMax = Vector2.one;
            backdropRoot.offsetMin = Vector2.zero;
            backdropRoot.offsetMax = Vector2.zero;

            var backdropImage = overlayObj.AddComponent<Image>();
            backdropImage.color = sheet != null ? sheet.GetImageColor(ImageRole.Overlay) : new Color(0f, 0f, 0f, 0.65f);
            backdropImage.raycastTarget = true;

            BuildModalPanel(sheet);
            BuildCollapsedBar(canvas.transform, sheet);

            backdropRoot.gameObject.SetActive(false);
            collapsedBar.gameObject.SetActive(false);
        }

        private void BuildModalPanel(UIStyleSheet sheet)
        {
            modalPanel = CreateChild(backdropRoot, "AuctionModalPanel");
            modalPanel.anchorMin = new Vector2(0.5f, 0.5f);
            modalPanel.anchorMax = new Vector2(0.5f, 0.5f);
            modalPanel.pivot = new Vector2(0.5f, 0.5f);
            modalPanel.sizeDelta = new Vector2(ModalWidth, 0f);

            var panelBg = modalPanel.gameObject.AddComponent<Image>();
            panelBg.color = sheet != null ? sheet.GetImageColor(ImageRole.PanelBackground) : new Color(0.08f, 0.10f, 0.13f, 0.95f);

            var layout = modalPanel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(24, 24, 20, 20);
            layout.spacing = 12f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var fitter = modalPanel.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            RectTransform header = CreateRow(modalPanel, "Header", 36f);
            ConfigureHorizontal(header, 10f, expandWidth: false);

            TextMeshProUGUI titleText = CreateText(header, "Title", "Property Auction", TextStyle.Title);
            titleText.alignment = TextAlignmentOptions.Left;
            SetFlexibleWidth(titleText.gameObject, 1f);

            timerText = CreateText(header, "Timer", "10s", TextStyle.Heading);
            timerText.alignment = TextAlignmentOptions.Right;
            timerText.textWrappingMode = TextWrappingModes.NoWrap;
            var timerElement = timerText.gameObject.AddComponent<LayoutElement>();
            timerElement.minWidth = 84f;

            hideButton = CreateButton(header, "Hide", "Hide", ButtonRole.Neutral, new Vector2(72f, 32f), HideToBar, sheet, out _);

            RectTransform propertyCard = CreateChild(modalPanel, "PropertyCard");
            var cardBg = propertyCard.gameObject.AddComponent<Image>();
            cardBg.color = sheet != null ? sheet.GetImageColor(ImageRole.CardSurface) : new Color(0.14f, 0.16f, 0.20f, 0.92f);

            var cardLayout = propertyCard.gameObject.AddComponent<HorizontalLayoutGroup>();
            cardLayout.padding = new RectOffset(10, 14, 12, 12);
            cardLayout.spacing = 12f;
            cardLayout.childAlignment = TextAnchor.MiddleLeft;
            cardLayout.childControlWidth = true;
            cardLayout.childControlHeight = true;
            cardLayout.childForceExpandWidth = false;
            cardLayout.childForceExpandHeight = false;

            RectTransform swatch = CreateChild(propertyCard, "Swatch");
            var swatchElement = swatch.gameObject.AddComponent<LayoutElement>();
            swatchElement.minWidth = 10f;
            swatchElement.preferredWidth = 10f;
            swatchElement.minHeight = 52f;
            swatchElement.preferredHeight = 52f;
            propertySwatchImage = swatch.gameObject.AddComponent<Image>();
            propertySwatchImage.raycastTarget = false;

            RectTransform cardInfo = CreateChild(propertyCard, "Info");
            SetFlexibleWidth(cardInfo.gameObject, 1f);
            var cardInfoLayout = cardInfo.gameObject.AddComponent<VerticalLayoutGroup>();
            cardInfoLayout.spacing = 4f;
            cardInfoLayout.childControlWidth = true;
            cardInfoLayout.childControlHeight = true;
            cardInfoLayout.childForceExpandWidth = true;
            cardInfoLayout.childForceExpandHeight = false;

            propertyTitleText = CreateText(cardInfo, "PropertyName", string.Empty, TextStyle.Heading);
            propertyTitleText.alignment = TextAlignmentOptions.Left;

            propertyMetaText = CreateText(cardInfo, "PropertyMeta", string.Empty, TextStyle.Caption);
            propertyMetaText.alignment = TextAlignmentOptions.Left;
            propertyMetaText.fontSize = 14f;

            RectTransform stateCard = CreateChild(modalPanel, "BidStateCard");
            var stateBg = stateCard.gameObject.AddComponent<Image>();
            stateBg.color = sheet != null ? sheet.GetImageColor(ImageRole.CardBackground) : new Color(0.10f, 0.12f, 0.15f, 0.88f);

            var stateLayout = stateCard.gameObject.AddComponent<VerticalLayoutGroup>();
            stateLayout.padding = new RectOffset(14, 14, 12, 12);
            stateLayout.spacing = 6f;
            stateLayout.childControlWidth = true;
            stateLayout.childControlHeight = true;
            stateLayout.childForceExpandWidth = true;
            stateLayout.childForceExpandHeight = false;

            currentBidValueText = CreateText(stateCard, "CurrentBid", string.Empty, TextStyle.Balance);
            currentBidValueText.alignment = TextAlignmentOptions.Center;

            leaderText = CreateText(stateCard, "Leader", string.Empty, TextStyle.Body);
            leaderText.alignment = TextAlignmentOptions.Center;

            localCashText = CreateText(stateCard, "YourCash", string.Empty, TextStyle.Caption);
            localCashText.alignment = TextAlignmentOptions.Center;

            statusText = CreateText(modalPanel, "Status", string.Empty, TextStyle.Info);
            statusText.alignment = TextAlignmentOptions.Center;

            errorText = CreateText(modalPanel, "Error", string.Empty, TextStyle.Error);
            errorText.alignment = TextAlignmentOptions.Center;

            RectTransform bidRow = CreateRow(modalPanel, "BidButtons", 44f);
            ConfigureHorizontal(bidRow, 8f, expandWidth: true);
            bidButton1 = CreateButton(bidRow, "Bid1", "Bid", ButtonRole.Primary, new Vector2(150f, 40f), () => HandleBidButtonClicked(bidAmount1), sheet, out bidLabel1);
            bidButton2 = CreateButton(bidRow, "Bid2", "+50", ButtonRole.Primary, new Vector2(150f, 40f), () => HandleBidButtonClicked(bidAmount2), sheet, out bidLabel2);
            bidButton3 = CreateButton(bidRow, "Bid3", "+100", ButtonRole.Primary, new Vector2(150f, 40f), () => HandleBidButtonClicked(bidAmount3), sheet, out bidLabel3);
            SetFlexibleWidth(bidButton1.gameObject, 1f);
            SetFlexibleWidth(bidButton2.gameObject, 1f);
            SetFlexibleWidth(bidButton3.gameObject, 1f);

            RectTransform passRow = CreateRow(modalPanel, "PassRow", 44f);
            ConfigureHorizontal(passRow, 8f, expandWidth: false);
            passButton = CreateButton(passRow, "Pass", "Pass", ButtonRole.Danger, new Vector2(190f, 40f), HandlePassClicked, sheet, out _);
        }

        private void BuildCollapsedBar(Transform canvasTransform, UIStyleSheet sheet)
        {
            collapsedBar = CreateChild(canvasTransform, "AuctionCollapsedBar");
            collapsedBar.anchorMin = new Vector2(0.5f, 1f);
            collapsedBar.anchorMax = new Vector2(0.5f, 1f);
            collapsedBar.pivot = new Vector2(0.5f, 1f);
            collapsedBar.anchoredPosition = new Vector2(0f, -64f);
            collapsedBar.sizeDelta = new Vector2(0f, 44f);

            var bg = collapsedBar.gameObject.AddComponent<Image>();
            bg.color = sheet != null ? sheet.GetImageColor(ImageRole.PanelBackground) : new Color(0.08f, 0.10f, 0.13f, 0.95f);

            var layout = collapsedBar.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(14, 10, 6, 6);
            layout.spacing = 12f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            var fitter = collapsedBar.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            collapsedLabel = CreateText(collapsedBar, "Summary", string.Empty, TextStyle.Info);
            collapsedLabel.textWrappingMode = TextWrappingModes.NoWrap;
            collapsedLabel.alignment = TextAlignmentOptions.Left;

            showButton = CreateButton(collapsedBar, "Show", "Show", ButtonRole.Primary, new Vector2(78f, 30f), ShowFromBar, sheet, out _);
        }

        private static PlayerColorRole ToPlayerColorRole(int pawnSlot)
        {
            return pawnSlot switch
            {
                1 => PlayerColorRole.Player2,
                2 => PlayerColorRole.Player3,
                3 => PlayerColorRole.Player4,
                _ => PlayerColorRole.Player1
            };
        }

        private static Canvas ResolveCanvas()
        {
            Canvas[] canvases = FindObjectsByType<Canvas>();
            for (int i = 0; i < canvases.Length; i++)
            {
                if (canvases[i].isRootCanvas && canvases[i].renderMode == RenderMode.ScreenSpaceOverlay)
                {
                    return canvases[i];
                }
            }

            return null;
        }

        private static RectTransform CreateRow(Transform parent, string name, float height)
        {
            RectTransform rect = CreateChild(parent, name);
            var element = rect.gameObject.AddComponent<LayoutElement>();
            element.minHeight = height;
            element.preferredHeight = height;
            return rect;
        }

        private static void ConfigureHorizontal(RectTransform rect, float spacing, bool expandWidth)
        {
            var layout = rect.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = spacing;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = expandWidth;
            layout.childForceExpandHeight = false;
        }

        private static void SetFlexibleWidth(GameObject target, float flexibleWidth)
        {
            LayoutElement element = target.GetComponent<LayoutElement>();
            if (element == null)
            {
                element = target.AddComponent<LayoutElement>();
            }

            element.flexibleWidth = flexibleWidth;
        }

        private static RectTransform CreateChild(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = Vector2.zero;
            return rect;
        }

        private static TextMeshProUGUI CreateText(Transform parent, string name, string content, TextStyle style)
        {
            RectTransform row = CreateChild(parent, name);
            var text = row.gameObject.AddComponent<TextMeshProUGUI>();
            UIStyleSheet sheet = UIStyleSheetLocator.Instance;

            if (sheet != null)
            {
                sheet.ApplyTextStyle(text, style);
            }

            text.text = content;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.raycastTarget = false;
            text.margin = new Vector4(2f, 2f, 2f, 2f);
            return text;
        }

        private static Button CreateButton(
            Transform parent,
            string name,
            string label,
            ButtonRole role,
            Vector2 size,
            UnityAction onClick,
            UIStyleSheet sheet,
            out TextMeshProUGUI buttonLabel)
        {
            RectTransform rect = CreateChild(parent, name);
            var element = rect.gameObject.AddComponent<LayoutElement>();
            element.minWidth = size.x;
            element.preferredWidth = size.x;
            element.minHeight = size.y;
            element.preferredHeight = size.y;

            var image = rect.gameObject.AddComponent<Image>();
            image.color = Color.white;

            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;

            Color baseColor = sheet != null ? sheet.GetButtonColor(role) : Color.gray;
            ColorBlock colors = button.colors;
            colors.normalColor = baseColor;
            colors.highlightedColor = baseColor * (sheet != null ? sheet.ButtonHighlightMultiplier : 1.2f);
            colors.pressedColor = baseColor * (sheet != null ? sheet.ButtonPressedMultiplier : 0.8f);
            colors.selectedColor = baseColor;
            colors.disabledColor = baseColor * (sheet != null ? sheet.ButtonDisabledMultiplier : 0.5f);
            button.colors = colors;

            if (onClick != null)
            {
                button.onClick.AddListener(onClick);
            }

            RectTransform textRect = CreateChild(rect, "Text");
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;

            var text = textRect.gameObject.AddComponent<TextMeshProUGUI>();
            text.text = label;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            text.color = sheet != null ? sheet.ButtonTextColor : Color.white;
            text.fontSize = sheet != null ? sheet.ButtonFontSize : 16f;

            if (sheet != null && sheet.DefaultFont != null)
            {
                text.font = sheet.DefaultFont;
                sheet.ApplyOutline(text);
            }

            buttonLabel = text;
            return button;
        }
    }
}