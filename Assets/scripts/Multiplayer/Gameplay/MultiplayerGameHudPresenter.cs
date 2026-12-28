using System.Collections;
using System.Collections.Generic;
using EconomyGame.Multiplayer.Camera;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace EconomyGame.Multiplayer.Gameplay
{
    public sealed class MultiplayerGameHudPresenter : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private MultiplayerGameSessionController session;

        [Header("Top Bar")]
        [SerializeField] private TextMeshProUGUI turnText;
        [SerializeField] private TextMeshProUGUI phaseText;
        [SerializeField] private TextMeshProUGUI diceText;
        [SerializeField] private TextMeshProUGUI turnHintText;
        [SerializeField] private TextMeshProUGUI roomCodeText;

        [Header("Local Player")]
        [SerializeField] private TextMeshProUGUI localPlayerNameText;
        [SerializeField] private TextMeshProUGUI balanceText;

        [Header("Current Field")]
        [SerializeField] private TextMeshProUGUI propertyText;
        [SerializeField] private TextMeshProUGUI propertyDetailsText;
        [SerializeField] private TextMeshProUGUI ownerText;

        [Header("Economy Message")]
        [SerializeField] private TextMeshProUGUI economyMessageText;
        [SerializeField] private GameObject economyMessagePanel;

        [Header("Player Rail")]
        [SerializeField] private Transform playerRailRoot;

        [Header("Actions")]
        [SerializeField] private Button rollButton;
        [SerializeField] private Button endTurnButton;
        [SerializeField] private Button buyButton;
        [SerializeField] private Button leaveButton;

        private Button payButton;
        private Button auctionButton;
        private AuctionView auctionView;
        private TradeOfferView tradeOfferView;
        private GameEndOverlayView gameEndOverlay;
        private BankruptPlayerCardView bankruptCard;

        [Header("Overlays")]
        [SerializeField] private GameObject cardInspectionPanel;

        [Header("Action Cards")]
        [SerializeField] private ActionCardHudPresenter actionCardHud;
        [SerializeField] private ActionCardActivationPresenter actionCardActivation;
        [SerializeField] private BoardFocusCoordinator boardFocusCoordinator;

        private readonly List<PlayerHudEntry> playerEntries = new();
        private bool isSessionBound;

        private void OnEnable()
        {
            StartCoroutine(BindWhenReady());
        }

        private void OnDisable()
        {
            UnbindSession();
            playerEntries.Clear();
        }

        private IEnumerator BindWhenReady()
        {
            while (session == null)
            {
                session = FindAnyObjectByType<MultiplayerGameSessionController>();
                yield return null;
            }

            ResolvePlayerEntries();
            EnsurePayButton();
            EnsureAuctionButton();
            EnsureLeaveButton();
            EnsureResultViews();
            BindSession();
            RefreshFromSession();
        }

        public void BindSession(MultiplayerGameSessionController sessionController)
        {
            session = sessionController;
            actionCardHud?.BindSession(sessionController);
            actionCardActivation?.BindSession(sessionController, boardFocusCoordinator);

            if (actionCardHud != null)
            {
                actionCardHud.CardActivated -= HandleCardActivated;
                actionCardHud.CardActivated += HandleCardActivated;
            }
        }

        private void HandleCardActivated(ActionCardHandEntry entry)
        {
            if (session != null && (session.HasActiveTradeOffer || session.HasActiveAuction))
            {
                return;
            }

            if (tradeOfferView != null && tradeOfferView.IsOpen)
            {
                tradeOfferView.CloseComposer();
            }
            
            if (actionCardActivation != null)
            {
                actionCardActivation.Open(entry);
            }
        }

        public void BindFocusCoordinator(BoardFocusCoordinator coordinator)
        {
            boardFocusCoordinator = coordinator;
        }

        public void ShowCardInspection()
        {
            if (cardInspectionPanel != null)
            {
                cardInspectionPanel.SetActive(true);
            }
        }

        public void HideCardInspection()
        {
            if (cardInspectionPanel != null)
            {
                cardInspectionPanel.SetActive(false);
            }
        }

        private void ResolvePlayerEntries()
        {
            playerEntries.Clear();

            if (playerRailRoot == null)
            {
                return;
            }
            
            if (playerRailRoot is RectTransform railRect && railRect.sizeDelta.x < 400f)
            {
                railRect.sizeDelta = new Vector2(400f, railRect.sizeDelta.y);
            }

            playerEntries.AddRange(playerRailRoot.GetComponentsInChildren<PlayerHudEntry>(includeInactive: true));
        }

        // Other players confirm their own payments, so the bar needs a Pay button.
        // Cloning Buy inherits its themed styling and layout without new UI assets.
        private void EnsurePayButton()
        {
            if (payButton != null || buyButton == null)
            {
                return;
            }

            GameObject clone = Instantiate(buyButton.gameObject, buyButton.transform.parent);
            clone.name = "PayButton";
            clone.transform.SetSiblingIndex(buyButton.transform.GetSiblingIndex() + 1);

            payButton = clone.GetComponent<Button>();

            if (payButton != null)
            {
                payButton.onClick.RemoveAllListeners();
            }

            TextMeshProUGUI label = clone.GetComponentInChildren<TextMeshProUGUI>();

            if (label != null)
            {
                label.text = "Pay";
            }
        }
        
        private void EnsureAuctionButton()
        {
            if (auctionButton != null || buyButton == null)
            {
                return;
            }

            GameObject clone = Instantiate(buyButton.gameObject, buyButton.transform.parent);
            clone.name = "AuctionButton";
            clone.transform.SetSiblingIndex(buyButton.transform.GetSiblingIndex() + 1);

            auctionButton = clone.GetComponent<Button>();

            if (auctionButton != null)
            {
                auctionButton.onClick.RemoveAllListeners();
            }

            TextMeshProUGUI label = clone.GetComponentInChildren<TextMeshProUGUI>();
            if (label != null)
            {
                label.text = "Auction";
            }

            clone.SetActive(false);
        }
        
        private void EnsureLeaveButton()
        {
            if (leaveButton != null)
            {
                return;
            }

            Transform found = transform.Find("LeaveButton") ??
                              transform.Find("ActionBar/LeaveButton") ??
                              transform.Find("TopBar/LeaveButton");
            if (found != null)
            {
                leaveButton = found.GetComponent<Button>();
                return;
            }

            if (endTurnButton != null && endTurnButton.transform.parent != null)
            {
                GameObject clone = Instantiate(endTurnButton.gameObject, endTurnButton.transform.parent);
                clone.name = "LeaveButton";
                leaveButton = clone.GetComponent<Button>();

                if (leaveButton != null)
                {
                    leaveButton.onClick.RemoveAllListeners();
                    leaveButton.interactable = true;
                }

                TextMeshProUGUI label = clone.GetComponentInChildren<TextMeshProUGUI>();
                if (label != null)
                {
                    label.text = "Leave";
                }
            }
        }

        private void EnsureResultViews()
        {
            if (tradeOfferView == null)
            {
                var tradeObject = new GameObject("TradeOfferView");
                tradeObject.transform.SetParent(transform, false);
                tradeOfferView = tradeObject.AddComponent<TradeOfferView>();
            }
            
            if (auctionView == null)
            {
                var auctionObject = new GameObject("AuctionView");
                auctionObject.transform.SetParent(transform, false);
                auctionView = auctionObject.AddComponent<AuctionView>();
            }
            
            if (gameEndOverlay == null)
            {
                var overlayObject = new GameObject("GameEndOverlay");
                overlayObject.transform.SetParent(transform, false);
                gameEndOverlay = overlayObject.AddComponent<GameEndOverlayView>();
            }

            if (bankruptCard == null)
            {
                var cardObject = new GameObject("BankruptPlayerCard");
                cardObject.transform.SetParent(transform, false);
                bankruptCard = cardObject.AddComponent<BankruptPlayerCardView>();
            }
        }

        private void BindSession()
        {
            if (session == null || isSessionBound)
            {
                return;
            }

            isSessionBound = true;

            session.PhaseChanged += HandlePhaseChanged;
            session.TurnChanged += HandleTurnChanged;
            session.DiceRolled += HandleDiceRolled;
            session.EconomyChanged += HandleEconomyChanged;
            session.ActionCardsChanged += HandleActionCardsChanged;
            session.CardResolutionChanged += HandleCardResolutionChanged;
            session.PaymentsChanged += HandlePaymentsChanged;
            session.ParticipantsChanged += HandleParticipantsChanged;
            session.GameOverChanged += HandleGameOverChanged;
            session.RoundChanged += HandleRoundChanged;
            session.TradeChanged += HandleTradeChanged;
            session.AuctionChanged += HandleAuctionChanged;

            tradeOfferView?.Bind(session);
            auctionView?.Bind(session);
            gameEndOverlay?.Bind(session);
            bankruptCard?.Bind(session);
            
            for (int i = 0; i < playerEntries.Count; i++)
            {
                if (playerEntries[i] != null)
                {
                    playerEntries[i].TradeRequested -= HandlePlayerTradeRequested;
                    playerEntries[i].TradeRequested += HandlePlayerTradeRequested;
                }
            }

            if (rollButton != null)
            {
                rollButton.onClick.AddListener(HandleRollClicked);
            }

            if (endTurnButton != null)
            {
                endTurnButton.onClick.AddListener(HandleEndTurnClicked);
            }

            if (buyButton != null)
            {
                buyButton.onClick.AddListener(HandleBuyClicked);
            }
            
            if (auctionButton != null)
            {
                auctionButton.onClick.AddListener(HandleAuctionClicked);
            }

            if (payButton != null)
            {
                payButton.onClick.AddListener(HandlePayClicked);
            }
            
            if (leaveButton != null)
            {
                leaveButton.onClick.AddListener(HandleLeaveClicked);
            }
        }

        private void UnbindSession()
        {
            isSessionBound = false;

            if (session != null)
            {
                session.PhaseChanged -= HandlePhaseChanged;
                session.TurnChanged -= HandleTurnChanged;
                session.DiceRolled -= HandleDiceRolled;
                session.EconomyChanged -= HandleEconomyChanged;
                session.ActionCardsChanged -= HandleActionCardsChanged;
                session.CardResolutionChanged -= HandleCardResolutionChanged;
                session.PaymentsChanged -= HandlePaymentsChanged;
                session.ParticipantsChanged -= HandleParticipantsChanged;
                session.GameOverChanged -= HandleGameOverChanged;
                session.RoundChanged -= HandleRoundChanged;
                session.TradeChanged -= HandleTradeChanged;
                session.AuctionChanged -= HandleAuctionChanged;
            }

            tradeOfferView?.Bind(null);
            auctionView?.Bind(null);
            gameEndOverlay?.Bind(null);
            bankruptCard?.Bind(null);
            
            for (int i = 0; i < playerEntries.Count; i++)
            {
                if (playerEntries[i] != null)
                {
                    playerEntries[i].TradeRequested -= HandlePlayerTradeRequested;
                }
            }

            if (rollButton != null)
            {
                rollButton.onClick.RemoveListener(HandleRollClicked);
            }

            if (endTurnButton != null)
            {
                endTurnButton.onClick.RemoveListener(HandleEndTurnClicked);
            }

            if (buyButton != null)
            {
                buyButton.onClick.RemoveListener(HandleBuyClicked);
            }
            
            if (auctionButton != null)
            {
                auctionButton.onClick.RemoveListener(HandleAuctionClicked);
            }

            if (payButton != null)
            {
                payButton.onClick.RemoveListener(HandlePayClicked);
            }

            if (leaveButton != null)
            {
                leaveButton.onClick.RemoveListener(HandleLeaveClicked);
            }

            actionCardHud?.BindSession(null);

            if (actionCardHud != null)
            {
                actionCardHud.CardActivated -= HandleCardActivated;
            }
        }

        private void HandleRollClicked()
        {
            if (session != null)
            {
                session.RequestRoll();
            }
        }

        private void HandleEndTurnClicked()
        {
            if (session != null)
            {
                session.RequestEndTurn();
            }
        }

        private void HandleBuyClicked()
        {
            if (session != null)
            {
                session.RequestBuyCurrentProperty();
            }
        }
        
        private void HandleAuctionClicked()
        {
            if (session == null)
            {
                return;
            }

            if (tradeOfferView != null && tradeOfferView.IsOpen)
            {
                tradeOfferView.CloseComposer();
            }

            session.RequestStartPropertyAuction();
        }

        private void HandlePayClicked()
        {
            if (session == null)
            {
                return;
            }

            if (session.IsLocalPlayerInJailTurn)
            {
                session.RequestPayBail();
                return;
            }

            session.RequestPayPendingPayment();
        }
        
        private void HandleLeaveClicked()
        {
            if (session != null)
            {
                session.RequestLeaveGame();
            }
        }
        
        private void HandlePlayerTradeRequested(int partnerPawnSlot)
        {
            if (session == null || !session.CanInitiateTrade || tradeOfferView == null)
            {
                return;
            }

            if (actionCardActivation != null && actionCardActivation.IsOpen)
            {
                actionCardActivation.Close();
            }

            tradeOfferView.OpenComposer(partnerPawnSlot);
        }

        private void HandleTradeChanged()
        {
            RefreshDashboard();
            UpdateControls();
        }
        
        private void HandleAuctionChanged()
        {
            if (session != null && session.HasActiveAuction &&
                tradeOfferView != null && tradeOfferView.IsOpen && !session.HasActiveTradeOffer)
            {
                tradeOfferView.CloseComposer();
            }

            RefreshDashboard();
            UpdateControls();
        }

        private void HandleParticipantsChanged()
        {
            RefreshDashboard();
            UpdateControls();
        }

        private void HandleGameOverChanged()
        {
            RefreshDashboard();
            UpdateControls();
        }

        private void HandleRoundChanged()
        {
            if (session != null)
            {
                UpdateTurnText(session.CurrentTurnIndex, session.ActivePlayerName);
            }
        }

        private void HandlePaymentsChanged()
        {
            UpdateControls();
            UpdatePhaseText();
        }

        private void HandlePhaseChanged(TurnPhase phase)
        {
            UpdatePhaseText();
            RefreshDashboard();
            UpdateControls();
        }

        private void HandleTurnChanged(int turnIndex, string activePlayerName)
        {
            UpdateTurnText(turnIndex, activePlayerName);
            RefreshDashboard();
            UpdateControls();
        }

        private void HandleDiceRolled(int firstDie, int secondDie)
        {
            UpdateDiceText();
        }

        private void HandleEconomyChanged()
        {
            RefreshDashboard();
            UpdateControls();
        }
        
        private void HandleActionCardsChanged()
        {
            RefreshPlayerRail();
        }

        private void HandleCardResolutionChanged()
        {
            UpdateControls();
            UpdatePhaseText();
        }

        private void RefreshFromSession()
        {
            if (session == null)
            {
                return;
            }

            UpdateTurnText(session.CurrentTurnIndex, session.ActivePlayerName);
            UpdatePhaseText();
            UpdateDiceText();
            RefreshDashboard();
            UpdateControls();

            if (roomCodeText != null)
            {
                string code = session.GetRoomCode();
                roomCodeText.text = string.IsNullOrEmpty(code) ? string.Empty : $"Room: {code}";
            }
        }

        private void RefreshDashboard()
        {
            if (session == null)
            {
                return;
            }

            if (balanceText != null)
            {
                balanceText.text = session.GetLocalPlayerBalance().ToString("N0");
            }

            if (propertyText != null)
            {
                string propertyName = session.GetCurrentPropertyName();
                propertyText.text = string.IsNullOrEmpty(propertyName) ? "No field resolved" : propertyName;
            }

            if (propertyDetailsText != null)
            {
                propertyDetailsText.text = session.GetCurrentPropertyDetails();
            }

            if (ownerText != null)
            {
                ownerText.text = $"Owner: {session.GetCurrentPropertyOwnerName()}";
            }

            RefreshEconomyMessage();
            RefreshPlayerRail();
        }

        private void RefreshEconomyMessage()
        {
            bool hasMessage = session.HasEconomyMessage();

            if (economyMessageText != null)
            {
                economyMessageText.text = hasMessage ? session.GetLastEconomyMessage() : string.Empty;
            }

            if (economyMessagePanel != null)
            {
                economyMessagePanel.SetActive(hasMessage);
            }
        }

        private void RefreshPlayerRail()
        {
            int localSlot = session.GetLocalPawnSlot();
            IReadOnlyList<PlayerEconomyState> states = session.GetPlayerEconomyStates();
            bool canInitiateTrade = !session.IsGameOver && session.CanInitiateTrade;
            int entryIndex = 0;

            for (int i = 0; i < states.Count; i++)
            {
                PlayerEconomyState state = states[i];
                string displayName = state.DisplayName.ToString();

                if (state.PawnSlot == localSlot)
                {
                    if (localPlayerNameText != null)
                    {
                        localPlayerNameText.text = string.IsNullOrEmpty(displayName) ? "Player" : displayName;
                    }

                    continue;
                }

                if (entryIndex >= playerEntries.Count)
                {
                    continue;
                }

                bool isActivePlayer = !string.IsNullOrEmpty(session.ActivePlayerName) &&
                                      state.PawnSlot == session.CurrentTurnIndex;

                ParticipantSessionStatus status = session.GetParticipantStatus(state.PawnSlot);
                int jailTurns = session.GetParticipantJailTurnsRemaining(state.PawnSlot);
                int skipTurns = session.GetParticipantSkipTurnsRemaining(state.PawnSlot);
                playerEntries[entryIndex].Apply(
                    displayName,
                    state.Balance,
                    isActivePlayer,
                    status,
                    jailTurns,
                    skipTurns,
                    state.PawnSlot,
                    canInitiateTrade,
                    BuildPlayerCardsSummary(state.PawnSlot));
                playerEntries[entryIndex].SetVisible(true);
                entryIndex++;
            }

            if (localPlayerNameText != null && string.IsNullOrEmpty(localPlayerNameText.text))
            {
                localPlayerNameText.text = "Player";
            }

            for (; entryIndex < playerEntries.Count; entryIndex++)
            {
                playerEntries[entryIndex].SetVisible(false);
            }
        }

        private string BuildPlayerCardsSummary(int pawnSlot)
        {
            if (session == null)
            {
                return string.Empty;
            }

            IReadOnlyList<ActionCardHandEntry> cards = session.GetPlayerActionCards(pawnSlot);
            int capacity = session.ActionCardHandCapacity;
            if (cards.Count == 0)
            {
                return $"Cards: 0/{capacity}";
            }

            string[] names = new string[cards.Count];
            for (int i = 0; i < cards.Count; i++)
            {
                string displayName = cards[i].DisplayName.ToString();
                names[i] = string.IsNullOrWhiteSpace(displayName) ? cards[i].CardId.ToString() : displayName;
            }

            return $"Cards ({cards.Count}/{capacity}): {string.Join(", ", names)}";
        }

        private void UpdateTurnText(int turnIndex, string activePlayerName)
        {
            if (turnText == null)
            {
                return;
            }

            string playerName = string.IsNullOrWhiteSpace(activePlayerName) ? "Waiting" : activePlayerName;
            string roomCode = session != null ? session.GetRoomCode() : string.Empty;
            string roomSuffix = string.IsNullOrWhiteSpace(roomCode) ? string.Empty : $"  ·  Room: {roomCode}";
            string roundLabel = session != null ? session.GetRoundLabel() : $"Turn {turnIndex + 1}";
            turnText.text = $"{roundLabel}  ·  Turn {turnIndex + 1} — {playerName}{roomSuffix}";
        }

        private void UpdatePhaseText()
        {
            if (phaseText != null)
            {
                phaseText.text = session != null ? session.GetPhaseLabel() : string.Empty;
            }
        }

        private void UpdateDiceText()
        {
            if (diceText == null)
            {
                return;
            }

            if (session == null || session.LastDiceRoll <= 0)
            {
                diceText.text = "–";
                return;
            }

            if (session.LastDiceFirst > 0 && session.LastDiceSecond > 0)
            {
                diceText.enableAutoSizing = true;
                diceText.fontSizeMin = 10f;
                diceText.fontSizeMax = 20f;
                diceText.text = $"{session.LastDiceFirst} + {session.LastDiceSecond} = {session.LastDiceRoll}";
                return;
            }

            diceText.text = session.LastDiceRoll.ToString();
        }

                private void UpdateControls()
        {
            if (session == null)
            {
                if (rollButton != null) rollButton.interactable = false;
                if (endTurnButton != null) endTurnButton.interactable = false;
                if (buyButton != null) buyButton.interactable = false;
                if (auctionButton != null) auctionButton.gameObject.SetActive(false);
                for (int i = 0; i < playerEntries.Count; i++)
                {
                    playerEntries[i]?.SetTradeInteractable(false);
                }
                return;
            }

            ulong localClientId = NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : ulong.MaxValue;
            bool gameOver = session.IsGameOver;
            bool isMyTurn = session.IsInitialized && session.ActiveClientId == localClientId && !gameOver;
            bool resolvingCard = session.IsResolvingCardAction;
            bool paying = session.HasPendingPayment;
            bool auctioning = session.HasActiveAuction;
            bool waitingPurchaseDecision = isMyTurn &&
                                           !resolvingCard &&
                                           !paying &&
                                           !auctioning &&
                                           session.CurrentPhase == TurnPhase.WaitingForEndTurn &&
                                           session.HasPendingPurchase;
            bool inJailTurn = isMyTurn && !resolvingCard && !paying && !auctioning && session.CurrentPhase == TurnPhase.InJail;
            bool extraRollPending = isMyTurn && session.ExtraRollPending;
            bool canRoll = isMyTurn && !resolvingCard && !paying && !auctioning &&
                           (session.CurrentPhase == TurnPhase.AwaitingRoll ||
                            (session.CurrentPhase == TurnPhase.WaitingForEndTurn &&
                             session.ExtraRollPending &&
                             !session.HasPendingPurchase));
            bool canEnd = isMyTurn && !resolvingCard && !paying && !auctioning && !waitingPurchaseDecision &&
                          !session.ExtraRollPending &&
                          (session.CurrentPhase == TurnPhase.WaitingForEndTurn || session.CurrentPhase == TurnPhase.InJail);

            if (rollButton != null)
            {
                rollButton.interactable = canRoll;
            }

            if (endTurnButton != null)
            {
                endTurnButton.interactable = canEnd;

                TextMeshProUGUI endTurnLabel = endTurnButton.GetComponentInChildren<TextMeshProUGUI>();
                if (endTurnLabel != null)
                {
                    endTurnLabel.text = inJailTurn ? "Skip Turn" : "End Turn";
                }
            }

            if (turnHintText != null)
            {
                string hint;

                if (gameOver)
                {
                    hint = "The match has ended.";
                }
                else if (auctioning)
                {
                    hint = "Property auction in progress…";
                }
                else if (session.IsLocalPlayerShortOnPayment)
                {
                    hint = $"You owe {session.PendingPayment.Amount} but hold {session.GetLocalPlayerBalance()} — sell assets to pay.";
                }
                else if (inJailTurn)
                {
                    int turnsLeft = session.GetLocalJailTurnsRemaining();
                    int bail = session.JailBailCost;
                    string turnsLabel = $"{turnsLeft} {(turnsLeft == 1 ? "turn" : "turns")} left";
                    hint = session.CanPayBail
                        ? $"In Jail ({turnsLabel}) — pay {bail} bail or skip turn."
                        : $"In Jail ({turnsLabel}) — insufficient funds for {bail} bail, skip turn.";
                }
                else if (waitingPurchaseDecision)
                {
                    hint = session.ExtraRollPending
                        ? "Buy this property or start an auction before rolling again."
                        : "Buy this property or start an auction before ending your turn.";
                }
                else if (extraRollPending)
                {
                    hint = paying
                        ? "Pay the pending charge, then roll again."
                        : "Doubles — roll again.";
                }
                else if (isMyTurn)
                {
                    hint = "Your turn";
                }
                else if (string.IsNullOrWhiteSpace(session.ActivePlayerName))
                {
                    hint = "Waiting for players…";
                }
                else
                {
                    hint = session.CurrentPhase == TurnPhase.InJail
                        ? $"{session.ActivePlayerName} is in Jail…"
                        : $"Waiting for {session.ActivePlayerName}…";
                }

                turnHintText.text = hint;
            }

            if (buyButton != null)
            {
                buyButton.interactable = !gameOver && session.CanBuyCurrentProperty();

                TextMeshProUGUI buyLabel = buyButton.GetComponentInChildren<TextMeshProUGUI>();
                if (buyLabel != null)
                {
                    buyLabel.text = session.GetBuyButtonLabel();
                }
            }

            if (auctionButton != null)
            {
                auctionButton.gameObject.SetActive(waitingPurchaseDecision);
                auctionButton.interactable = waitingPurchaseDecision && session.CanAuctionCurrentProperty;
            }

            if (payButton != null)
            {
                payButton.interactable = !gameOver && !auctioning && (inJailTurn ? session.CanPayBail : session.CanPayPendingPayment);

                TextMeshProUGUI payLabel = payButton.GetComponentInChildren<TextMeshProUGUI>();
                if (payLabel != null)
                {
                    payLabel.text = inJailTurn ? session.GetBailButtonLabel() : session.GetPayButtonLabel();
                }
            }

            bool canTrade = !gameOver && session.CanInitiateTrade;
            for (int i = 0; i < playerEntries.Count; i++)
            {
                playerEntries[i]?.SetTradeInteractable(canTrade);
            }
        }
    }
}
