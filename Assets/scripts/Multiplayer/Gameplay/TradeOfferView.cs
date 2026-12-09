using System;
using System.Collections.Generic;
using MonopolyGame.Cards;
using MonopolyGame.DesignSystem;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MonopolyGame.Multiplayer.Gameplay
{
    public sealed class TradeOfferView : MonoBehaviour
    {
        private const float ComposerWidth = 840f;
        private const float IncomingWidth = 580f;
        private const float AssetListHeight = 230f;
        private const float ChipWidth = 156f;

        private readonly List<PartnerChip> partnerChips = new List<PartnerChip>();
        private readonly List<AssetRow> leftRows = new List<AssetRow>();
        private readonly List<AssetRow> rightRows = new List<AssetRow>();
        private readonly HashSet<int> selectedInitiatorSpaces = new HashSet<int>();
        private readonly HashSet<int> selectedRecipientSpaces = new HashSet<int>();
        private readonly HashSet<int> selectedInitiatorCardIds = new HashSet<int>();
        private readonly HashSet<int> selectedRecipientCardIds = new HashSet<int>();

        private MultiplayerGameSessionController session;
        private bool isComposerOpen;
        private int selectedPartnerSlot = -1;
        private int initiatorCash;
        private int recipientCash;
        private string pendingRejectionMessage = string.Empty;

        private RectTransform overlayRoot;
        private RectTransform composerPanel;
        private RectTransform incomingPanel;

        private TextMeshProUGUI composerTitleText;
        private Button composerCloseButton;
        private GameObject draftSection;
        private GameObject waitingSection;

        private RectTransform partnerChipsRow;
        private TextMeshProUGUI leftHeaderText;
        private RectTransform leftListContent;
        private TextMeshProUGUI leftEmptyText;
        private TextMeshProUGUI leftCashValueText;
        private Button[] leftCashButtons;

        private TextMeshProUGUI rightHeaderText;
        private RectTransform rightListContent;
        private TextMeshProUGUI rightEmptyText;
        private TextMeshProUGUI rightCashValueText;
        private Button[] rightCashButtons;

        private TextMeshProUGUI draftSummaryText;
        private TextMeshProUGUI draftErrorText;
        private Button sendOfferButton;
        private Button cancelDraftButton;

        private TextMeshProUGUI waitingStatusText;
        private TextMeshProUGUI waitingDetailsText;
        private Button cancelOfferButton;

        private TextMeshProUGUI incomingTitleText;
        private TextMeshProUGUI incomingReceiveText;
        private TextMeshProUGUI incomingGiveText;
        private TextMeshProUGUI incomingErrorText;
        private Button acceptButton;
        private Button declineButton;

        public bool IsOpen => isComposerOpen ||
                              (session != null && (session.IsLocalPlayerTradeInitiator || session.IsLocalPlayerTradeRecipient));

        public void Bind(MultiplayerGameSessionController controller)
        {
            if (session != null)
            {
                session.TradeChanged -= HandleSessionChanged;
                session.TradeRejected -= HandleTradeRejected;
                session.EconomyChanged -= HandleSessionChanged;
                session.ActionCardsChanged -= HandleSessionChanged;
                session.PhaseChanged -= HandlePhaseChanged;
                session.TurnChanged -= HandleTurnChanged;
                session.ParticipantsChanged -= HandleSessionChanged;
                session.PaymentsChanged -= HandleSessionChanged;
                session.CardResolutionChanged -= HandleSessionChanged;
                session.GameOverChanged -= HandleSessionChanged;
            }

            session = controller;

            if (session != null)
            {
                session.TradeChanged += HandleSessionChanged;
                session.TradeRejected += HandleTradeRejected;
                session.EconomyChanged += HandleSessionChanged;
                session.ActionCardsChanged += HandleSessionChanged;
                session.PhaseChanged += HandlePhaseChanged;
                session.TurnChanged += HandleTurnChanged;
                session.ParticipantsChanged += HandleSessionChanged;
                session.PaymentsChanged += HandleSessionChanged;
                session.CardResolutionChanged += HandleSessionChanged;
                session.GameOverChanged += HandleSessionChanged;
            }

            Refresh();
        }

        private void OnDestroy()
        {
            Bind(null);
            if (overlayRoot != null)
            {
                Destroy(overlayRoot.gameObject);
            }
        }

        private void Update()
        {
            if (overlayRoot == null || !overlayRoot.gameObject.activeSelf || Keyboard.current == null)
            {
                return;
            }

            if (Keyboard.current.escapeKey.wasPressedThisFrame &&
                isComposerOpen &&
                (session == null || !session.HasActiveTradeOffer))
            {
                CloseComposer();
            }
        }

        public void OpenComposer(int preferredPartnerSlot = -1)
        {
            if (session == null || !session.CanInitiateTrade)
            {
                return;
            }

            EnsureUi();
            if (overlayRoot == null)
            {
                return;
            }

            selectedInitiatorSpaces.Clear();
            selectedRecipientSpaces.Clear();
            selectedInitiatorCardIds.Clear();
            selectedRecipientCardIds.Clear();
            initiatorCash = 0;
            recipientCash = 0;
            pendingRejectionMessage = string.Empty;

            IReadOnlyList<CardPlayerState> partners = session.GetTradePartnerCandidates();
            selectedPartnerSlot = ContainsPartner(partners, preferredPartnerSlot)
                ? preferredPartnerSlot
                : (partners.Count > 0 ? partners[0].PawnSlot : -1);
            isComposerOpen = true;

            Refresh();
        }

        public void CloseComposer()
        {
            isComposerOpen = false;
            pendingRejectionMessage = string.Empty;
            Refresh();
        }

        private void HandlePhaseChanged(TurnPhase _)
        {
            HandleSessionChanged();
        }

        private void HandleTurnChanged(int _, string __)
        {
            HandleSessionChanged();
        }

        private void HandleTradeRejected(string reason)
        {
            pendingRejectionMessage = reason ?? string.Empty;
            Refresh();
        }

        private void HandleSessionChanged()
        {
            if (session == null)
            {
                isComposerOpen = false;
                Refresh();
                return;
            }

            if (isComposerOpen && !session.HasActiveTradeOffer && !session.CanInitiateTrade)
            {
                isComposerOpen = false;
            }

            if (!session.HasActiveTradeOffer && !isComposerOpen)
            {
                pendingRejectionMessage = string.Empty;
            }

            Refresh();
        }

        private void Refresh()
        {
            EnsureUi();
            if (overlayRoot == null)
            {
                return;
            }

            if (session == null || session.IsGameOver)
            {
                isComposerOpen = false;
                overlayRoot.gameObject.SetActive(false);
                return;
            }

            bool isIncoming = session.IsLocalPlayerTradeRecipient;
            bool isWaiting = session.IsLocalPlayerTradeInitiator;
            bool showComposer = !isIncoming && (isWaiting || isComposerOpen);

            overlayRoot.gameObject.SetActive(isIncoming || showComposer);
            if (!overlayRoot.gameObject.activeSelf)
            {
                return;
            }

            composerPanel.gameObject.SetActive(showComposer);
            incomingPanel.gameObject.SetActive(isIncoming);

            if (isIncoming)
            {
                RefreshIncomingModal();
                LayoutRebuilder.ForceRebuildLayoutImmediate(incomingPanel);
                return;
            }

            if (isWaiting)
            {
                RefreshWaitingModal();
            }
            else if (showComposer)
            {
                RefreshDraftModal();
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(composerPanel);
        }

        private void RefreshDraftModal()
        {
            composerTitleText.text = "Propose Trade";
            composerCloseButton.gameObject.SetActive(true);
            draftSection.SetActive(true);
            waitingSection.SetActive(false);

            int localSlot = session.GetLocalPawnSlot();
            int localBalance = session.GetLocalPlayerBalance();
            string localName = session.GetPlayerDisplayName(localSlot);

            IReadOnlyList<CardPlayerState> partners = session.GetTradePartnerCandidates();
            if (!ContainsPartner(partners, selectedPartnerSlot))
            {
                selectedPartnerSlot = partners.Count > 0 ? partners[0].PawnSlot : -1;
                selectedRecipientSpaces.Clear();
                selectedRecipientCardIds.Clear();
                recipientCash = 0;
            }

            RebuildPartnerChips(partners);

            int partnerBalance = selectedPartnerSlot >= 0 ? session.GetPlayerBalance(selectedPartnerSlot) : 0;
            string partnerName = selectedPartnerSlot >= 0 ? session.GetPlayerDisplayName(selectedPartnerSlot) : "Select partner";

            initiatorCash = Mathf.Clamp(initiatorCash, 0, Mathf.Max(0, localBalance));
            recipientCash = Mathf.Clamp(recipientCash, 0, Mathf.Max(0, partnerBalance));

            IReadOnlyList<TradePropertyOption> myProperties = session.GetTradeablePropertiesForSlot(localSlot);
            IReadOnlyList<TradeCardOption> myCards = session.GetTradeableActionCardsForSlot(localSlot);
            PruneUnavailablePropertySelections(myProperties, selectedInitiatorSpaces);
            PruneUnavailableCardSelections(myCards, selectedInitiatorCardIds);

            IReadOnlyList<TradePropertyOption> partnerProperties = selectedPartnerSlot >= 0
                ? session.GetTradeablePropertiesForSlot(selectedPartnerSlot)
                : Array.Empty<TradePropertyOption>();
            IReadOnlyList<TradeCardOption> partnerCards = selectedPartnerSlot >= 0
                ? session.GetTradeableActionCardsForSlot(selectedPartnerSlot)
                : Array.Empty<TradeCardOption>();
            PruneUnavailablePropertySelections(partnerProperties, selectedRecipientSpaces);
            PruneUnavailableCardSelections(partnerCards, selectedRecipientCardIds);

            int maxHandCards = session.ActionCardHandCapacity;
            int localPostTradeCards = myCards.Count - selectedInitiatorCardIds.Count + selectedRecipientCardIds.Count;
            int partnerPostTradeCards = partnerCards.Count - selectedRecipientCardIds.Count + selectedInitiatorCardIds.Count;
            bool canLocalReceiveMoreCards = localPostTradeCards < maxHandCards;
            bool canPartnerReceiveMoreCards = selectedPartnerSlot >= 0 && partnerPostTradeCards < maxHandCards;

            leftHeaderText.text = $"YOU OFFER — {localName} ({localBalance} · {myCards.Count}/{maxHandCards} cards)";
            rightHeaderText.text = selectedPartnerSlot >= 0
                ? $"YOU REQUEST — {partnerName} ({partnerBalance} · {partnerCards.Count}/{maxHandCards} cards)"
                : "YOU REQUEST";

            RebuildAssetRows(
                leftListContent,
                leftRows,
                leftEmptyText,
                myProperties,
                myCards,
                selectedInitiatorSpaces,
                selectedInitiatorCardIds,
                isLeftSide: true,
                canPartnerReceiveMoreCards,
                maxHandCards,
                "No properties or cards owned");

            RebuildAssetRows(
                rightListContent,
                rightRows,
                rightEmptyText,
                partnerProperties,
                partnerCards,
                selectedRecipientSpaces,
                selectedRecipientCardIds,
                isLeftSide: false,
                canLocalReceiveMoreCards,
                maxHandCards,
                selectedPartnerSlot >= 0 ? "No properties or cards owned" : "Select a partner");

            leftCashValueText.text = $"Cash offer: {initiatorCash}";
            rightCashValueText.text = $"Cash request: {recipientCash}";
            UpdateCashButtonStates(leftCashButtons, initiatorCash, localBalance);
            UpdateCashButtonStates(rightCashButtons, recipientCash, partnerBalance);

            var offeredSpaces = new List<int>(selectedInitiatorSpaces);
            var requestedSpaces = new List<int>(selectedRecipientSpaces);
            offeredSpaces.Sort();
            requestedSpaces.Sort();

            var offeredCards = new List<int>(selectedInitiatorCardIds);
            var requestedCards = new List<int>(selectedRecipientCardIds);
            offeredCards.Sort();
            requestedCards.Sort();

            draftSummaryText.text =
                $"Give: {FormatBundleInline(initiatorCash, offeredSpaces, offeredCards, localSlot)}   |   " +
                $"Receive: {FormatBundleInline(recipientCash, requestedSpaces, requestedCards, selectedPartnerSlot)}";

            TradeValidationResult check = ValidateDraftLocally(
                localSlot,
                offeredSpaces,
                requestedSpaces,
                offeredCards,
                requestedCards,
                myCards,
                partnerCards);
            sendOfferButton.interactable = check.Allowed;

            if (!string.IsNullOrEmpty(pendingRejectionMessage))
            {
                draftErrorText.text = pendingRejectionMessage;
            }
            else if (!check.Allowed &&
                     (offeredSpaces.Count > 0 || requestedSpaces.Count > 0 ||
                      offeredCards.Count > 0 || requestedCards.Count > 0 ||
                      initiatorCash > 0 || recipientCash > 0))
            {
                draftErrorText.text = check.Reason;
            }
            else
            {
                draftErrorText.text = string.Empty;
            }

            draftErrorText.gameObject.SetActive(!string.IsNullOrEmpty(draftErrorText.text));
        }

        private void RefreshWaitingModal()
        {
            TradeOfferState offer = session.ActiveTradeOffer;
            composerTitleText.text = "Trade Offer Sent";
            composerCloseButton.gameObject.SetActive(false);
            draftSection.SetActive(false);
            waitingSection.SetActive(true);

            string partnerName = session.GetPlayerDisplayName(offer.RecipientPawnSlot);
            waitingStatusText.text = $"Waiting for {partnerName} to respond...";

            int spaceCount = session.BoardSpaceCount;
            var offeredSpaces = new List<int>();
            var requestedSpaces = new List<int>();
            offer.GetInitiatorSpaceIndices(spaceCount, offeredSpaces);
            offer.GetRecipientSpaceIndices(spaceCount, requestedSpaces);
            
            var offeredCards = new List<int>();
            var requestedCards = new List<int>();
            offer.GetInitiatorCardIds(offeredCards);
            offer.GetRecipientCardIds(requestedCards);

            waitingDetailsText.text =
                $"You give:\n{FormatBundleMultiline(offer.InitiatorCash, offeredSpaces, offeredCards, offer.InitiatorPawnSlot)}\n\n" +
                $"You receive:\n{FormatBundleMultiline(offer.RecipientCash, requestedSpaces, requestedCards, offer.RecipientPawnSlot)}";
        }

        private void RefreshIncomingModal()
        {
            TradeOfferState offer = session.ActiveTradeOffer;
            string initiatorName = session.GetPlayerDisplayName(offer.InitiatorPawnSlot);

            incomingTitleText.text = $"{initiatorName} proposes a trade";

            int spaceCount = session.BoardSpaceCount;
            var initiatorSpaces = new List<int>();
            var recipientSpaces = new List<int>();
            offer.GetInitiatorSpaceIndices(spaceCount, initiatorSpaces);
            offer.GetRecipientSpaceIndices(spaceCount, recipientSpaces);
            
            var initiatorCards = new List<int>();
            var recipientCards = new List<int>();
            offer.GetInitiatorCardIds(initiatorCards);
            offer.GetRecipientCardIds(recipientCards);

            incomingReceiveText.text = FormatBundleMultiline(offer.InitiatorCash, initiatorSpaces, initiatorCards, offer.InitiatorPawnSlot);
            incomingGiveText.text = FormatBundleMultiline(offer.RecipientCash, recipientSpaces, recipientCards, offer.RecipientPawnSlot);

            incomingErrorText.text = pendingRejectionMessage;
            incomingErrorText.gameObject.SetActive(!string.IsNullOrEmpty(pendingRejectionMessage));

            acceptButton.interactable = offer.HasActiveOffer &&
                                        !session.HasPendingPayment &&
                                        !session.IsResolvingCardAction;
            declineButton.interactable = offer.HasActiveOffer;
        }

        private TradeValidationResult ValidateDraftLocally(
            int localSlot,
            List<int> offeredSpaces,
            List<int> requestedSpaces,
            List<int> offeredCards,
            List<int> requestedCards,
            IReadOnlyList<TradeCardOption> myCards,
            IReadOnlyList<TradeCardOption> partnerCards)
        {
            if (selectedPartnerSlot < 0)
            {
                return TradeValidationResult.Denied("Select a trade partner.");
            }

            int maxHandCards = session.ActionCardHandCapacity;
            var participants = new List<TradeParticipantSnapshot>();
            IReadOnlyList<PlayerEconomyState> economyStates = session.GetPlayerEconomyStates();
            for (int i = 0; i < economyStates.Count; i++)
            {
                PlayerEconomyState state = economyStates[i];
                ParticipantSessionStatus status = session.GetParticipantStatus(state.PawnSlot);
                participants.Add(new TradeParticipantSnapshot(
                    state.PawnSlot,
                    state.Balance,
                    status == ParticipantSessionStatus.Connected,
                    status == ParticipantSessionStatus.Eliminated || status == ParticipantSessionStatus.Bankrupt,
                    session.GetPlayerActionCards(state.PawnSlot).Count,
                    maxHandCards));
            }

            var properties = new List<TradePropertySnapshot>();
            IReadOnlyList<TradePropertyOption> myProps = session.GetTradeablePropertiesForSlot(localSlot);
            AddPropertySnapshots(myProps, localSlot, properties);

            IReadOnlyList<TradePropertyOption> partnerProps = session.GetTradeablePropertiesForSlot(selectedPartnerSlot);
            AddPropertySnapshots(partnerProps, selectedPartnerSlot, properties);
            
            var cards = new List<TradeCardSnapshot>(myCards.Count + partnerCards.Count);
            AddCardSnapshots(myCards, localSlot, cards);
            AddCardSnapshots(partnerCards, selectedPartnerSlot, cards);

            return TradeRules.ValidateOffer(
                new TradeOfferDraft(
                    localSlot,
                    selectedPartnerSlot,
                    initiatorCash,
                    recipientCash,
                    offeredSpaces,
                    requestedSpaces,
                    offeredCards,
                    requestedCards),
                participants,
                properties,
                session.IsInitialized,
                session.IsGameOver,
                session.IsResolvingCardAction,
                session.HasPendingPayment,
                session.HasActiveTradeOffer,
                session.CurrentPhase,
                session.CurrentTurnIndex,
                validateInitiationWindow: true,
                cards: cards);
        }

        private static void AddPropertySnapshots(
            IReadOnlyList<TradePropertyOption> options,
            int ownerSlot,
            List<TradePropertySnapshot> buffer)
        {
            for (int i = 0; i < options.Count; i++)
            {
                TradePropertyOption option = options[i];
                int effectiveHouses = option.IsTradeable ? option.HousesBuilt : Mathf.Max(1, option.HousesBuilt);
                buffer.Add(new TradePropertySnapshot(
                    option.SpaceIndex,
                    ownerSlot,
                    option.ColorGroup,
                    effectiveHouses,
                    isTradeableType: true));
            }
        }
        
        private static void AddCardSnapshots(
            IReadOnlyList<TradeCardOption> options,
            int ownerSlot,
            List<TradeCardSnapshot> buffer)
        {
            for (int i = 0; i < options.Count; i++)
            {
                buffer.Add(new TradeCardSnapshot(options[i].InstanceId, ownerSlot));
            }
        }

        private void HandlePartnerClicked(int pawnSlot)
        {
            if (selectedPartnerSlot == pawnSlot)
            {
                return;
            }

            selectedPartnerSlot = pawnSlot;
            selectedRecipientSpaces.Clear();
            selectedRecipientCardIds.Clear();
            recipientCash = 0;
            pendingRejectionMessage = string.Empty;
            Refresh();
        }

        private void HandlePropertyToggled(bool isLeftSide, int spaceIndex)
        {
            HashSet<int> set = isLeftSide ? selectedInitiatorSpaces : selectedRecipientSpaces;
            if (!set.Add(spaceIndex))
            {
                set.Remove(spaceIndex);
            }

            pendingRejectionMessage = string.Empty;
            Refresh();
        }
        
        private void HandleCardToggled(bool isLeftSide, int cardInstanceId)
        {
            HashSet<int> set = isLeftSide ? selectedInitiatorCardIds : selectedRecipientCardIds;
            if (!set.Add(cardInstanceId))
            {
                set.Remove(cardInstanceId);
            }

            pendingRejectionMessage = string.Empty;
            Refresh();
        }

        private void AdjustCash(bool isLeftSide, int delta)
        {
            if (session == null)
            {
                return;
            }

            int maxCash = isLeftSide
                ? session.GetLocalPlayerBalance()
                : (selectedPartnerSlot >= 0 ? session.GetPlayerBalance(selectedPartnerSlot) : 0);

            if (isLeftSide)
            {
                initiatorCash = Mathf.Clamp(initiatorCash + delta, 0, Mathf.Max(0, maxCash));
            }
            else
            {
                recipientCash = Mathf.Clamp(recipientCash + delta, 0, Mathf.Max(0, maxCash));
            }

            pendingRejectionMessage = string.Empty;
            Refresh();
        }

        private void HandleSendOfferClicked()
        {
            if (session == null)
            {
                return;
            }

            var offeredSpaces = new List<int>(selectedInitiatorSpaces);
            var requestedSpaces = new List<int>(selectedRecipientSpaces);
            offeredSpaces.Sort();
            requestedSpaces.Sort();

            var offeredCards = new List<int>(selectedInitiatorCardIds);
            var requestedCards = new List<int>(selectedRecipientCardIds);
            offeredCards.Sort();
            requestedCards.Sort();

            if (session.RequestProposeTrade(
                    selectedPartnerSlot,
                    initiatorCash,
                    recipientCash,
                    offeredSpaces,
                    requestedSpaces,
                    offeredCards,
                    requestedCards,
                    out string error))
            {
                isComposerOpen = false;
                pendingRejectionMessage = string.Empty;
                Refresh();
                return;
            }

            pendingRejectionMessage = error;
            Refresh();
        }

        private void HandleCancelOfferClicked()
        {
            if (session == null || !session.HasActiveTradeOffer)
            {
                return;
            }

            session.RequestCancelTrade(session.ActiveTradeOffer.OfferId);
        }

        private void HandleAcceptClicked()
        {
            if (session == null || !session.HasActiveTradeOffer)
            {
                return;
            }

            pendingRejectionMessage = string.Empty;
            session.RequestAcceptTrade(session.ActiveTradeOffer.OfferId);
        }

        private void HandleDeclineClicked()
        {
            if (session == null || !session.HasActiveTradeOffer)
            {
                return;
            }

            pendingRejectionMessage = string.Empty;
            session.RequestDeclineTrade(session.ActiveTradeOffer.OfferId);
        }

        private void EnsureUi()
        {
            if (overlayRoot != null)
            {
                return;
            }

            Canvas canvas = ResolveCanvas();
            if (canvas == null)
            {
                return;
            }

            UIStyleSheet sheet = UIStyleSheetLocator.Instance;

            var overlayObject = new GameObject("TradeOverlayRoot", typeof(RectTransform));
            overlayRoot = (RectTransform)overlayObject.transform;
            overlayRoot.SetParent(canvas.transform, false);
            overlayRoot.anchorMin = Vector2.zero;
            overlayRoot.anchorMax = Vector2.one;
            overlayRoot.offsetMin = Vector2.zero;
            overlayRoot.offsetMax = Vector2.zero;

            var backdrop = overlayObject.AddComponent<Image>();
            backdrop.color = sheet != null ? sheet.GetImageColor(ImageRole.Overlay) : new Color(0f, 0f, 0f, 0.65f);
            backdrop.raycastTarget = true;

            BuildComposerPanel(sheet);
            BuildIncomingPanel(sheet);

            overlayObject.SetActive(false);
        }

        private void BuildComposerPanel(UIStyleSheet sheet)
        {
            composerPanel = CreateModalPanel(overlayRoot, "TradeComposerPanel", ComposerWidth, sheet);

            RectTransform header = CreateRow(composerPanel, "Header", 38f);
            ConfigureHorizontal(header, 8f, expandWidth: false);
            composerTitleText = CreateText(header, "Title", "Propose Trade", TextStyle.Title);
            SetFlexibleWidth(composerTitleText.gameObject, 1f);
            composerCloseButton = CreateButton(header, "Close", "X", ButtonRole.Neutral, new Vector2(36f, 34f), CloseComposer, sheet);

            draftSection = CreateChild(composerPanel, "DraftSection").gameObject;
            var draftLayout = draftSection.AddComponent<VerticalLayoutGroup>();
            draftLayout.spacing = 10f;
            draftLayout.childAlignment = TextAnchor.UpperCenter;
            draftLayout.childControlWidth = true;
            draftLayout.childControlHeight = true;
            draftLayout.childForceExpandWidth = true;
            draftLayout.childForceExpandHeight = false;

            TextMeshProUGUI partnerLabel = CreateText(draftSection.transform, "PartnerLabel", "TRADE WITH", TextStyle.Caption);
            partnerLabel.alignment = TextAlignmentOptions.Left;

            partnerChipsRow = CreateRow(draftSection.transform, "PartnerChips", 62f);
            ConfigureHorizontal(partnerChipsRow, 10f, expandWidth: false);

            RectTransform columns = CreateChild(draftSection.transform, "Columns");
            ConfigureHorizontal(columns, 16f, expandWidth: true);

            BuildOfferColumn(
                columns,
                "YourOfferColumn",
                isLeftSide: true,
                sheet,
                out leftHeaderText,
                out leftListContent,
                out leftEmptyText,
                out leftCashValueText,
                out leftCashButtons);

            BuildOfferColumn(
                columns,
                "PartnerOfferColumn",
                isLeftSide: false,
                sheet,
                out rightHeaderText,
                out rightListContent,
                out rightEmptyText,
                out rightCashValueText,
                out rightCashButtons);

            draftSummaryText = CreateText(draftSection.transform, "Summary", string.Empty, TextStyle.Info);
            draftSummaryText.alignment = TextAlignmentOptions.Center;

            draftErrorText = CreateText(draftSection.transform, "Error", string.Empty, TextStyle.Error);
            draftErrorText.alignment = TextAlignmentOptions.Center;

            RectTransform draftButtons = CreateRow(draftSection.transform, "Buttons", 46f);
            ConfigureHorizontal(draftButtons, 16f, expandWidth: false);
            cancelDraftButton = CreateButton(draftButtons, "Cancel", "Cancel", ButtonRole.Neutral, new Vector2(180f, 42f), CloseComposer, sheet);
            sendOfferButton = CreateButton(draftButtons, "SendOffer", "Send Offer", ButtonRole.Primary, new Vector2(180f, 42f), HandleSendOfferClicked, sheet);

            waitingSection = CreateChild(composerPanel, "WaitingSection").gameObject;
            var waitingLayout = waitingSection.AddComponent<VerticalLayoutGroup>();
            waitingLayout.spacing = 12f;
            waitingLayout.childAlignment = TextAnchor.UpperCenter;
            waitingLayout.childControlWidth = true;
            waitingLayout.childControlHeight = true;
            waitingLayout.childForceExpandWidth = true;
            waitingLayout.childForceExpandHeight = false;

            waitingStatusText = CreateText(waitingSection.transform, "WaitingStatus", string.Empty, TextStyle.Info);
            waitingStatusText.alignment = TextAlignmentOptions.Center;

            RectTransform waitingBox = CreateChild(waitingSection.transform, "WaitingBox");
            var waitingBoxBg = waitingBox.gameObject.AddComponent<Image>();
            waitingBoxBg.color = sheet != null ? sheet.GetImageColor(ImageRole.CardSurface) : new Color(0.14f, 0.16f, 0.20f, 0.92f);
            var waitingBoxLayout = waitingBox.gameObject.AddComponent<VerticalLayoutGroup>();
            waitingBoxLayout.padding = new RectOffset(16, 16, 12, 12);
            waitingBoxLayout.childControlWidth = true;
            waitingBoxLayout.childControlHeight = true;
            waitingBoxLayout.childForceExpandWidth = true;
            waitingBoxLayout.childForceExpandHeight = false;

            waitingDetailsText = CreateText(waitingBox, "WaitingDetails", string.Empty, TextStyle.Body);
            waitingDetailsText.alignment = TextAlignmentOptions.Left;

            RectTransform waitingButtons = CreateRow(waitingSection.transform, "WaitingButtons", 46f);
            ConfigureHorizontal(waitingButtons, 16f, expandWidth: false);
            cancelOfferButton = CreateButton(waitingButtons, "CancelOffer", "Cancel Offer", ButtonRole.Danger, new Vector2(190f, 42f), HandleCancelOfferClicked, sheet);
        }

        private void BuildOfferColumn(
            Transform parent,
            string name,
            bool isLeftSide,
            UIStyleSheet sheet,
            out TextMeshProUGUI headerText,
            out RectTransform listContent,
            out TextMeshProUGUI emptyText,
            out TextMeshProUGUI cashValueText,
            out Button[] cashButtons)
        {
            RectTransform column = CreateChild(parent, name);
            SetFlexibleWidth(column.gameObject, 1f);

            var bg = column.gameObject.AddComponent<Image>();
            bg.color = sheet != null ? sheet.GetImageColor(ImageRole.CardBackground) : new Color(0.10f, 0.12f, 0.15f, 0.88f);

            var layout = column.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(12, 12, 10, 10);
            layout.spacing = 8f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            headerText = CreateText(column, "Header", string.Empty, TextStyle.Caption);
            headerText.alignment = TextAlignmentOptions.Center;
            headerText.overflowMode = TextOverflowModes.Ellipsis;
            headerText.textWrappingMode = TextWrappingModes.NoWrap;

            listContent = CreateScrollableList(column, "AssetScroll", AssetListHeight, sheet, out emptyText);

            cashValueText = CreateText(column, "CashValue", "Cash: 0", TextStyle.Balance);
            cashValueText.alignment = TextAlignmentOptions.Center;

            RectTransform cashRow = CreateRow(column, "CashButtons", 36f);
            ConfigureHorizontal(cashRow, 6f, expandWidth: false);

            int[] deltas = { -50, -10, 10, 50 };
            cashButtons = new Button[deltas.Length];

            for (int i = 0; i < deltas.Length; i++)
            {
                int capturedDelta = deltas[i];
                string label = capturedDelta > 0 ? $"+{capturedDelta}" : capturedDelta.ToString();
                ButtonRole role = capturedDelta > 0 ? ButtonRole.Primary : ButtonRole.Neutral;
                cashButtons[i] = CreateButton(
                    cashRow,
                    $"Cash{label}",
                    label,
                    role,
                    new Vector2(68f, 34f),
                    () => AdjustCash(isLeftSide, capturedDelta),
                    sheet);
            }
        }

        private void BuildIncomingPanel(UIStyleSheet sheet)
        {
            incomingPanel = CreateModalPanel(overlayRoot, "TradeIncomingPanel", IncomingWidth, sheet);

            incomingTitleText = CreateText(incomingPanel, "Title", "Trade Offer", TextStyle.Title);
            incomingTitleText.alignment = TextAlignmentOptions.Center;

            RectTransform summaryColumns = CreateChild(incomingPanel, "SummaryColumns");
            ConfigureHorizontal(summaryColumns, 14f, expandWidth: true);

            incomingReceiveText = CreateSummaryCard(summaryColumns, "ReceiveCard", "YOU RECEIVE", TextStyle.Success, sheet);
            incomingGiveText = CreateSummaryCard(summaryColumns, "GiveCard", "YOU GIVE", TextStyle.Warning, sheet);

            incomingErrorText = CreateText(incomingPanel, "IncomingError", string.Empty, TextStyle.Error);
            incomingErrorText.alignment = TextAlignmentOptions.Center;

            RectTransform buttons = CreateRow(incomingPanel, "IncomingButtons", 46f);
            ConfigureHorizontal(buttons, 16f, expandWidth: false);
            acceptButton = CreateButton(buttons, "Accept", "Accept", ButtonRole.Success, new Vector2(170f, 44f), HandleAcceptClicked, sheet);
            declineButton = CreateButton(buttons, "Decline", "Decline", ButtonRole.Danger, new Vector2(170f, 44f), HandleDeclineClicked, sheet);
        }

        private static TextMeshProUGUI CreateSummaryCard(
            Transform parent,
            string name,
            string header,
            TextStyle headerStyle,
            UIStyleSheet sheet)
        {
            RectTransform card = CreateChild(parent, name);
            SetFlexibleWidth(card.gameObject, 1f);

            var bg = card.gameObject.AddComponent<Image>();
            bg.color = sheet != null ? sheet.GetImageColor(ImageRole.CardSurface) : new Color(0.14f, 0.16f, 0.20f, 0.92f);

            var layout = card.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(14, 14, 12, 12);
            layout.spacing = 6f;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            TextMeshProUGUI headerText = CreateText(card, "Header", header, headerStyle);
            headerText.alignment = TextAlignmentOptions.Left;

            TextMeshProUGUI bodyText = CreateText(card, "Body", string.Empty, TextStyle.Body);
            bodyText.alignment = TextAlignmentOptions.TopLeft;
            bodyText.gameObject.AddComponent<LayoutElement>().minHeight = 84f;
            return bodyText;
        }

        private void RebuildPartnerChips(IReadOnlyList<CardPlayerState> partners)
        {
            for (int i = partnerChips.Count - 1; i >= 0; i--)
            {
                if (partnerChips[i].Root != null)
                {
                    Destroy(partnerChips[i].Root.gameObject);
                }
            }

            partnerChips.Clear();
            UIStyleSheet sheet = UIStyleSheetLocator.Instance;

            for (int i = 0; i < partners.Count; i++)
            {
                CardPlayerState partner = partners[i];
                bool isSelected = partner.PawnSlot == selectedPartnerSlot;

                RectTransform rect = CreateChild(partnerChipsRow, $"Partner_{partner.PawnSlot}");
                var element = rect.gameObject.AddComponent<LayoutElement>();
                element.minWidth = ChipWidth;
                element.preferredWidth = ChipWidth;
                element.minHeight = 58f;
                element.preferredHeight = 58f;

                var bg = rect.gameObject.AddComponent<Image>();
                bg.color = isSelected
                    ? (sheet != null ? sheet.GetPlayerColor(ToPlayerColorRole(partner.PawnSlot)) : Color.cyan)
                    : (sheet != null ? sheet.GetImageColor(ImageRole.CardSurface) : new Color(0.14f, 0.16f, 0.20f, 0.92f));

                var button = rect.gameObject.AddComponent<Button>();
                button.targetGraphic = bg;
                int capturedSlot = partner.PawnSlot;
                button.onClick.AddListener(() => HandlePartnerClicked(capturedSlot));

                TextMeshProUGUI nameText = CreateText(rect, "Name", partner.Label, TextStyle.Body);
                nameText.alignment = TextAlignmentOptions.Center;
                nameText.overflowMode = TextOverflowModes.Ellipsis;
                nameText.rectTransform.anchorMin = new Vector2(0f, 0.5f);
                nameText.rectTransform.anchorMax = new Vector2(1f, 1f);
                nameText.rectTransform.offsetMin = new Vector2(6f, 0f);
                nameText.rectTransform.offsetMax = new Vector2(-6f, -4f);

                TextMeshProUGUI balanceText = CreateText(rect, "Balance", partner.Balance.ToString("N0"), TextStyle.Balance);
                balanceText.alignment = TextAlignmentOptions.Center;
                balanceText.rectTransform.anchorMin = new Vector2(0f, 0f);
                balanceText.rectTransform.anchorMax = new Vector2(1f, 0.5f);
                balanceText.rectTransform.offsetMin = new Vector2(6f, 4f);
                balanceText.rectTransform.offsetMax = new Vector2(-6f, 0f);

                if (isSelected && sheet != null)
                {
                    nameText.color = sheet.ButtonTextColor;
                    balanceText.color = sheet.ButtonTextColor;
                }

                partnerChips.Add(new PartnerChip { Root = rect });
            }
        }

        private void RebuildAssetRows(
            RectTransform listContent,
            List<AssetRow> rowCache,
            TextMeshProUGUI emptyLabel,
            IReadOnlyList<TradePropertyOption> properties,
            IReadOnlyList<TradeCardOption> cards,
            HashSet<int> selectedSpaceSet,
            HashSet<int> selectedCardSet,
            bool isLeftSide,
            bool canReceiverReceiveMoreCards,
            int maxHandCards,
            string emptyMessage)
        {
            for (int i = rowCache.Count - 1; i >= 0; i--)
            {
                if (rowCache[i].Root != null)
                {
                    Destroy(rowCache[i].Root.gameObject);
                }
            }

            rowCache.Clear();

            bool hasProperties = properties != null && properties.Count > 0;
            bool hasCards = cards != null && cards.Count > 0;
            bool hasAny = hasProperties || hasCards;

            emptyLabel.gameObject.SetActive(!hasAny);
            if (!hasAny)
            {
                emptyLabel.text = emptyMessage;
                return;
            }

            UIStyleSheet sheet = UIStyleSheetLocator.Instance;

            if (hasProperties)
            {
                AddSectionLabel(listContent, rowCache, "PROPERTIES");
                for (int i = 0; i < properties.Count; i++)
                {
                    TradePropertyOption option = properties[i];
                    bool isSelected = option.IsTradeable && selectedSpaceSet.Contains(option.SpaceIndex);
                    string suffix = !option.IsTradeable
                        ? " [buildings]"
                        : $" (${option.Price})";

                    int capturedSpace = option.SpaceIndex;
                    CreateSelectableRow(
                        listContent,
                        rowCache,
                        $"Prop_{option.SpaceIndex}",
                        session.GetPropertyGroupColor(option.SpaceIndex),
                        $"{option.DisplayName}{suffix}",
                        isSelected,
                        option.IsTradeable,
                        isLeftSide,
                        () => HandlePropertyToggled(isLeftSide, capturedSpace),
                        sheet);
                }
            }

            if (hasCards)
            {
                string cardHeader = cards.Count >= maxHandCards
                    ? $"ACTION CARDS ({cards.Count}/{maxHandCards} — FULL)"
                    : $"ACTION CARDS ({cards.Count}/{maxHandCards})";
                AddSectionLabel(listContent, rowCache, cardHeader);

                for (int i = 0; i < cards.Count; i++)
                {
                    TradeCardOption card = cards[i];
                    bool isSelected = selectedCardSet.Contains(card.InstanceId);
                    bool canToggle = selectedPartnerSlot >= 0 && (isSelected || canReceiverReceiveMoreCards);

                    string suffix = !isSelected && selectedPartnerSlot >= 0 && !canReceiverReceiveMoreCards
                        ? (isLeftSide ? " [partner hand full]" : " [your hand full]")
                        : (card.IsPassive ? " (Passive)" : " (Active)");

                    Color swatchColor = card.IsPassive
                        ? new Color(0.92f, 0.72f, 0.24f)
                        : new Color(0.28f, 0.78f, 0.86f);

                    int capturedCardId = card.InstanceId;
                    CreateSelectableRow(
                        listContent,
                        rowCache,
                        $"Card_{card.InstanceId}",
                        swatchColor,
                        $"{card.DisplayName}{suffix}",
                        isSelected,
                        canToggle,
                        isLeftSide,
                        () => HandleCardToggled(isLeftSide, capturedCardId),
                        sheet);
                }
            }
        }
        
        private static void AddSectionLabel(RectTransform listContent, List<AssetRow> rowCache, string caption)
        {
            TextMeshProUGUI label = CreateText(listContent, $"Section_{caption}", caption, TextStyle.Muted);
            label.fontSize = 12f;
            label.alignment = TextAlignmentOptions.Left;
            var element = label.gameObject.AddComponent<LayoutElement>();
            element.minHeight = 20f;
            element.preferredHeight = 20f;
            rowCache.Add(new AssetRow { Root = label.rectTransform });
        }
        
        private static void CreateSelectableRow(
            RectTransform listContent,
            List<AssetRow> rowCache,
            string rowName,
            Color swatchColor,
            string labelText,
            bool isSelected,
            bool interactable,
            bool isLeftSide,
            UnityAction onClick,
            UIStyleSheet sheet)
        {
            RectTransform rowRect = CreateChild(listContent, rowName);
            var rowElement = rowRect.gameObject.AddComponent<LayoutElement>();
            rowElement.minHeight = 36f;
            rowElement.preferredHeight = 36f;

            var rowBg = rowRect.gameObject.AddComponent<Image>();
            Color unselectedBg = sheet != null ? sheet.GetImageColor(ImageRole.PanelBackground) : new Color(0.08f, 0.10f, 0.13f, 0.92f);
            Color selectedBg = sheet != null ? sheet.GetButtonColor(ButtonRole.Primary) : new Color(0.22f, 0.52f, 0.92f, 1f);
            selectedBg.a = 0.85f;
            rowBg.color = isSelected ? selectedBg : unselectedBg;

            var button = rowRect.gameObject.AddComponent<Button>();
            button.targetGraphic = rowBg;
            button.interactable = interactable;
            button.onClick.AddListener(onClick);

            var hLayout = rowRect.gameObject.AddComponent<HorizontalLayoutGroup>();
            hLayout.padding = new RectOffset(6, 8, 4, 4);
            hLayout.spacing = 8f;
            hLayout.childAlignment = TextAnchor.MiddleLeft;
            hLayout.childControlWidth = true;
            hLayout.childControlHeight = true;
            hLayout.childForceExpandWidth = false;
            hLayout.childForceExpandHeight = true;

            RectTransform swatchRect = CreateChild(rowRect, "Swatch");
            var swatchElement = swatchRect.gameObject.AddComponent<LayoutElement>();
            swatchElement.minWidth = 8f;
            swatchElement.preferredWidth = 8f;
            var swatchImage = swatchRect.gameObject.AddComponent<Image>();
            swatchImage.color = swatchColor;
            swatchImage.raycastTarget = false;

            TextMeshProUGUI nameLabel = CreateText(
                rowRect,
                "Label",
                labelText,
                interactable || isSelected ? TextStyle.Body : TextStyle.Muted);
            nameLabel.fontSize = 15f;
            nameLabel.overflowMode = TextOverflowModes.Ellipsis;
            nameLabel.textWrappingMode = TextWrappingModes.NoWrap;
            SetFlexibleWidth(nameLabel.gameObject, 1f);

            if (isSelected)
            {
                TextMeshProUGUI badge = CreateText(rowRect, "Badge", isLeftSide ? "OFFER" : "ASK", TextStyle.Caption);
                badge.fontSize = 13f;
                badge.alignment = TextAlignmentOptions.Right;
                badge.textWrappingMode = TextWrappingModes.NoWrap;
                badge.color = sheet != null ? sheet.ButtonTextColor : Color.white;
            }

            rowCache.Add(new AssetRow { Root = rowRect });
        }

        private string FormatBundleInline(int cash, List<int> spaceIndices, List<int> cardIds, int ownerSlot)
        {
            var parts = new List<string>();
            if (cash > 0)
            {
                parts.Add($"Cash {cash}");
            }

            for (int i = 0; i < spaceIndices.Count; i++)
            {
                string spaceName = session != null ? session.GetBoardSpaceName(spaceIndices[i]) : $"#{spaceIndices[i]}";
                parts.Add(string.IsNullOrWhiteSpace(spaceName) ? $"Space {spaceIndices[i]}" : spaceName);
            }
            
            for (int i = 0; i < cardIds.Count; i++)
            {
                parts.Add($"{ResolveCardDisplayName(ownerSlot, cardIds[i])} (Card)");
            }

            return parts.Count > 0 ? string.Join(", ", parts) : "Nothing";
        }

        private string FormatBundleMultiline(int cash, List<int> spaceIndices, List<int> cardIds, int ownerSlot)
        {
            var lines = new List<string>();
            if (cash > 0)
            {
                lines.Add($"• Cash: {cash}");
            }

            for (int i = 0; i < spaceIndices.Count; i++)
            {
                string spaceName = session != null ? session.GetBoardSpaceName(spaceIndices[i]) : $"Space {spaceIndices[i]}";
                lines.Add($"• {(string.IsNullOrWhiteSpace(spaceName) ? $"Space {spaceIndices[i]}" : spaceName)}");
            }

            return lines.Count > 0 ? string.Join("\n", lines) : "Nothing";
        }
        
        private string ResolveCardDisplayName(int ownerSlot, int instanceId)
        {
            if (session != null && ownerSlot >= 0)
            {
                IReadOnlyList<ActionCardHandEntry> hand = session.GetPlayerActionCards(ownerSlot);
                for (int i = 0; i < hand.Count; i++)
                {
                    if (hand[i].InstanceId == instanceId)
                    {
                        string displayName = hand[i].DisplayName.ToString();
                        return string.IsNullOrWhiteSpace(displayName)
                            ? hand[i].CardId.ToString()
                            : displayName;
                    }
                }
            }

            return $"Card #{instanceId}";
        }

        private static bool ContainsPartner(IReadOnlyList<CardPlayerState> partners, int pawnSlot)
        {
            for (int i = 0; i < partners.Count; i++)
            {
                if (partners[i].PawnSlot == pawnSlot)
                {
                    return true;
                }
            }

            return false;
        }

        private static void PruneUnavailablePropertySelections(IReadOnlyList<TradePropertyOption> options, HashSet<int> selected)
        {
            if (selected.Count == 0)
            {
                return;
            }

            var validSpaces = new HashSet<int>();
            for (int i = 0; i < options.Count; i++)
            {
                if (options[i].IsTradeable)
                {
                    validSpaces.Add(options[i].SpaceIndex);
                }
            }

            selected.RemoveWhere(space => !validSpaces.Contains(space));
        }
        
        private static void PruneUnavailableCardSelections(IReadOnlyList<TradeCardOption> options, HashSet<int> selected)
        {
            if (selected.Count == 0)
            {
                return;
            }

            var validIds = new HashSet<int>();
            for (int i = 0; i < options.Count; i++)
            {
                validIds.Add(options[i].InstanceId);
            }

            selected.RemoveWhere(id => !validIds.Contains(id));
        }

        private static void UpdateCashButtonStates(Button[] buttons, int currentCash, int maxCash)
        {
            if (buttons == null || buttons.Length < 4)
            {
                return;
            }

            buttons[0].interactable = currentCash > 0;
            buttons[1].interactable = currentCash > 0;
            buttons[2].interactable = currentCash < maxCash;
            buttons[3].interactable = currentCash < maxCash;
        }

        private static RectTransform CreateModalPanel(Transform parent, string name, float width, UIStyleSheet sheet)
        {
            RectTransform panel = CreateChild(parent, name);
            panel.anchorMin = new Vector2(0.5f, 0.5f);
            panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.sizeDelta = new Vector2(width, 0f);

            var panelImage = panel.gameObject.AddComponent<Image>();
            panelImage.color = sheet != null
                ? sheet.GetImageColor(ImageRole.PanelBackground)
                : new Color(0.08f, 0.10f, 0.13f, 0.95f);

            var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(24, 24, 20, 20);
            layout.spacing = 12f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var fitter = panel.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            return panel;
        }

        private static RectTransform CreateScrollableList(
            Transform parent,
            string name,
            float height,
            UIStyleSheet sheet,
            out TextMeshProUGUI emptyText)
        {
            RectTransform scrollObj = CreateChild(parent, name);
            var scrollElement = scrollObj.gameObject.AddComponent<LayoutElement>();
            scrollElement.minHeight = height;
            scrollElement.preferredHeight = height;
            scrollElement.flexibleWidth = 1f;

            var bg = scrollObj.gameObject.AddComponent<Image>();
            bg.color = sheet != null ? sheet.GetImageColor(ImageRole.CardSurface) : new Color(0.14f, 0.16f, 0.20f, 0.92f);
            bg.raycastTarget = true;

            var scrollRect = scrollObj.gameObject.AddComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 24f;

            RectTransform viewport = CreateChild(scrollObj, "Viewport");
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(4f, 4f);
            viewport.offsetMax = new Vector2(-4f, -4f);
            viewport.gameObject.AddComponent<RectMask2D>();
            scrollRect.viewport = viewport;

            RectTransform content = CreateChild(viewport, "Content");
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;

            var contentLayout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            contentLayout.padding = new RectOffset(4, 4, 4, 4);
            contentLayout.spacing = 6f;
            contentLayout.childAlignment = TextAnchor.UpperCenter;
            contentLayout.childControlWidth = true;
            contentLayout.childControlHeight = true;
            contentLayout.childForceExpandWidth = true;
            contentLayout.childForceExpandHeight = false;

            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scrollRect.content = content;

            emptyText = CreateText(content, "Empty", string.Empty, TextStyle.Muted);
            emptyText.alignment = TextAlignmentOptions.Center;
            emptyText.gameObject.AddComponent<LayoutElement>().minHeight = 40f;

            return content;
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
            UIStyleSheet sheet)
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

            return button;
        }

        private sealed class PartnerChip
        {
            public RectTransform Root;
        }

        private sealed class AssetRow
        {
            public RectTransform Root;
        }
    }
}