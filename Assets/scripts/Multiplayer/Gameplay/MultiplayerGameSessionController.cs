using System;
using System.Collections;
using System.Collections.Generic;
using EconomyGame.Board;
using EconomyGame.Cards;
using EconomyGame.Multiplayer;
using EconomyGame.Pawns;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace EconomyGame.Multiplayer.Gameplay
{
    [RequireComponent(typeof(NetworkObject))]
    public sealed partial class MultiplayerGameSessionController : NetworkBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private MultiplayerFlowCoordinator coordinator;
        [SerializeField] private BoardManager boardManager;
        [SerializeField] private PlayerPawnSpawner pawnSpawner;

        [Header("Gameplay")]
        [SerializeField] private int startingBalance = 1500;
        [SerializeField] private int startSpaceIndex = 0;
        [SerializeField] private int jailSpaceIndex = 10;
        [SerializeField] private int jailPenaltyTurns = 2;
        [SerializeField] private int jailBailCost = 100;
        [SerializeField] private int passStartReward = 200;
        [SerializeField] private int housesPerLap = PropertyBuildingRules.DefaultHousesPerLap;
        [SerializeField] private int[] houseRentMultipliers = { 1, 2, 3, 4, 5, 7 };
        [SerializeField] private float pawnMoveDuration = 0.45f;
        [SerializeField] private float resolveDelay = 0.35f;
        [SerializeField] private bool autoAdvanceTurns;

        private GameSessionPawnRegistry pawnRegistry;
        private readonly TurnStateMachine turnStateMachine = new TurnStateMachine();
        private readonly BoardRuleResolver boardRuleResolver = new BoardRuleResolver();
        private IPlayerEconomyService _economyService;
        private TurnResolutionService _turnResolution;
        private PropertyBuildingService _propertyBuildingService;
        private int[] sanitizedRentMultipliers = PropertyBuildingRules.SanitizeRentMultipliers(null);
        private ActionCardSessionService _actionCardService;
        private EventCardSessionService _eventCardService;
        private CardGameActions _cardGameActions;
        private readonly List<ActionCardHandEntry> localActionCardHand = new List<ActionCardHandEntry>();
        private readonly List<CardMoveRequest> pendingCardMoves = new List<CardMoveRequest>();
        private readonly List<CardSwapRequest> pendingCardSwaps = new List<CardSwapRequest>();
        private readonly List<PendingPaymentState> queuedPayments = new List<PendingPaymentState>();

        private bool isResolvingCard;
        private Coroutine cardResolutionCoroutine;

        private readonly struct CardMoveRequest
        {
            public CardMoveRequest(int pawnSlot, int spaces)
            {
                PawnSlot = pawnSlot;
                Spaces = spaces;
            }

            public int PawnSlot { get; }
            public int Spaces { get; }
        }

        private readonly struct CardSwapRequest
        {
            public CardSwapRequest(int firstPawnSlot, int secondPawnSlot)
            {
                FirstPawnSlot = firstPawnSlot;
                SecondPawnSlot = secondPawnSlot;
            }

            public int FirstPawnSlot { get; }
            public int SecondPawnSlot { get; }
        }

        private Coroutine bootstrapCoroutine;
        private Coroutine turnCoroutine;

        private readonly NetworkVariable<int> currentTurnIndexNet = new NetworkVariable<int>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<int> currentPhaseNet = new NetworkVariable<int>(
            (int)TurnPhase.WaitingForSetup, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<int> lastDiceRollNet = new NetworkVariable<int>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<int> lastDiceFirstNet = new NetworkVariable<int>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<int> lastDiceSecondNet = new NetworkVariable<int>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<bool> extraRollPendingNet = new NetworkVariable<bool>(
            false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<FixedString64Bytes> activePlayerNameNet = new NetworkVariable<FixedString64Bytes>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<ulong> activeClientIdNet = new NetworkVariable<ulong>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<bool> initializedNet = new NetworkVariable<bool>(
            false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        
        private NetworkList<PlayerEconomyState> playerEconomyNet;
        private NetworkList<PropertyOwnershipState> propertyOwnershipNet;
        private NetworkList<ParticipantNetState> participantStatesNet;

        private readonly NetworkVariable<int> pendingPurchaseSpaceIndexNet = new NetworkVariable<int>(
            -1,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);
        
        private readonly NetworkVariable<int> lastResolvedSpaceIndexNet = new NetworkVariable<int>(
            -1,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);
        
        private readonly NetworkVariable<FixedString128Bytes> lastEconomyMessageNet = new NetworkVariable<FixedString128Bytes>(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<CardPileState> actionCardPileStateNet = new NetworkVariable<CardPileState>(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<CardPileState> eventCardPileStateNet = new NetworkVariable<CardPileState>(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<bool> cardResolutionNet = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<PendingPaymentState> pendingPaymentNet = new NetworkVariable<PendingPaymentState>(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public event Action EconomyChanged;
        public event Action ActionCardsChanged;
        public event Action EventCardsChanged;
        public event Action CardResolutionChanged;
        public event Action PaymentsChanged;

        public TurnPhase CurrentPhase { get; private set; } = TurnPhase.WaitingForSetup;
        public int CurrentTurnIndex { get; private set; }
        public int LastDiceRoll { get; private set; }
        public int LastDiceFirst { get; private set; }
        public int LastDiceSecond { get; private set; }
        public bool ExtraRollPending { get; private set; }
        public string ActivePlayerName { get; private set; } = string.Empty;
        public ulong ActiveClientId { get; private set; }
        public bool IsInitialized { get; private set; }
        public bool IsHostAuthority => IsServer;

        public event Action<TurnPhase> PhaseChanged;
        public event Action<int, string> TurnChanged;
        public event Action<int, int> DiceRolled;
        public event Action<PlayerPawn, int> PawnMoved;

        private void Awake()
        {
            playerEconomyNet = new NetworkList<PlayerEconomyState>();
            propertyOwnershipNet = new NetworkList<PropertyOwnershipState>();
            participantStatesNet = new NetworkList<ParticipantNetState>();
            allActionCardHandsNet = new NetworkList<ActionCardHandEntry>();
            _economyService = new PlayerEconomyService(playerEconomyNet, propertyOwnershipNet);
            sanitizedRentMultipliers = PropertyBuildingRules.SanitizeRentMultipliers(houseRentMultipliers);
            _turnResolution = new TurnResolutionService(
                _economyService,
                pendingPurchaseSpaceIndexNet,
                lastResolvedSpaceIndexNet,
                lastEconomyMessageNet,
                passStartReward,
                jailSpaceIndex,
                pawnMoveDuration,
                sanitizedRentMultipliers,
                () => EconomyChanged?.Invoke(),
                QueuePendingPayment);
            _actionCardService = new ActionCardSessionService(actionCardPileStateNet, HandleActionCardHandChanged);
            _eventCardService = new EventCardSessionService(eventCardPileStateNet);
            _cardGameActions = new CardGameActions(
                _economyService,
                () => EconomyChanged?.Invoke(),
                QueueCardPawnMove,
                QueuePendingPayment,
                RollCardDie,
                QueueCardSwap,
                QueueCardSkipTurn);
        }

        public override void OnNetworkSpawn()
        {
            currentTurnIndexNet.OnValueChanged += HandleTurnIndexChanged;
            currentPhaseNet.OnValueChanged += HandlePhaseChanged;
            lastDiceRollNet.OnValueChanged += HandleDiceRollChanged;
            lastDiceFirstNet.OnValueChanged += HandleDiceFaceChanged;
            lastDiceSecondNet.OnValueChanged += HandleDiceFaceChanged;
            extraRollPendingNet.OnValueChanged += HandleExtraRollPendingChanged;
            activePlayerNameNet.OnValueChanged += HandleActivePlayerChanged;
            activeClientIdNet.OnValueChanged += HandleActiveClientChanged;
            initializedNet.OnValueChanged += HandleInitializedChanged;
            playerEconomyNet.OnListChanged += HandleEconomyChanged;
            propertyOwnershipNet.OnListChanged += HandlePropertyOwnershipChanged;
            pendingPurchaseSpaceIndexNet.OnValueChanged += HandlePendingPurchaseChanged;
            lastResolvedSpaceIndexNet.OnValueChanged += HandleLastResolvedSpaceChanged;
            lastEconomyMessageNet.OnValueChanged += HandleLastEconomyMessageChanged;
            actionCardPileStateNet.OnValueChanged += HandleActionCardPileStateChanged;
            eventCardPileStateNet.OnValueChanged += HandleEventCardPileStateChanged;
            cardResolutionNet.OnValueChanged += HandleCardResolutionChanged;
            pendingPaymentNet.OnValueChanged += HandlePendingPaymentChanged;
            gameOverNet.OnValueChanged += HandleGameOverChanged;
            roundNumberNet.OnValueChanged += HandleRoundNumberChanged;
            
            InitializeReconnectCallbacks();
            InitializeTradeCallbacks();
            InitializeAuctionCallbacks();
            
            SyncLocalStateFromNetwork();
            
            if (bootstrapCoroutine == null)
            {
                bootstrapCoroutine = StartCoroutine(BootstrapWhenReady());
            }
        }

        public override void OnNetworkDespawn()
        {
            currentTurnIndexNet.OnValueChanged -= HandleTurnIndexChanged;
            currentPhaseNet.OnValueChanged -= HandlePhaseChanged;
            lastDiceRollNet.OnValueChanged -= HandleDiceRollChanged;
            lastDiceFirstNet.OnValueChanged -= HandleDiceFaceChanged;
            lastDiceSecondNet.OnValueChanged -= HandleDiceFaceChanged;
            extraRollPendingNet.OnValueChanged -= HandleExtraRollPendingChanged;
            activePlayerNameNet.OnValueChanged -= HandleActivePlayerChanged;
            activeClientIdNet.OnValueChanged -= HandleActiveClientChanged;
            initializedNet.OnValueChanged -= HandleInitializedChanged;
            playerEconomyNet.OnListChanged -= HandleEconomyChanged;
            propertyOwnershipNet.OnListChanged -= HandlePropertyOwnershipChanged;
            pendingPurchaseSpaceIndexNet.OnValueChanged -= HandlePendingPurchaseChanged;
            lastResolvedSpaceIndexNet.OnValueChanged -= HandleLastResolvedSpaceChanged;
            lastEconomyMessageNet.OnValueChanged -= HandleLastEconomyMessageChanged;
            actionCardPileStateNet.OnValueChanged -= HandleActionCardPileStateChanged;
            eventCardPileStateNet.OnValueChanged -= HandleEventCardPileStateChanged;
            cardResolutionNet.OnValueChanged -= HandleCardResolutionChanged;
            pendingPaymentNet.OnValueChanged -= HandlePendingPaymentChanged;
            gameOverNet.OnValueChanged -= HandleGameOverChanged;
            roundNumberNet.OnValueChanged -= HandleRoundNumberChanged;
            
            CleanupReconnectCallbacks();
            CleanupTradeCallbacks();
            CleanupAuctionCallbacks();
            
            localActionCardHand.Clear();
        }

        public void BindDependencies(MultiplayerFlowCoordinator coordinator, BoardManager boardManager, PlayerPawnSpawner pawnSpawner)
        {
            this.coordinator = coordinator;
            this.boardManager = boardManager;
            this.pawnSpawner = pawnSpawner;
            pawnRegistry = new GameSessionPawnRegistry(pawnSpawner);
            _propertyBuildingService = new PropertyBuildingService(
                _economyService,
                boardManager,
                HousesPerLapLimit,
                sanitizedRentMultipliers);
        }

        public void RequestRoll()
        {
            if (IsServer)
            {
                HandleRollOnServer(NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : 0);
                return;
            }

            RequestRollServerRpc();
        }

        public void RequestEndTurn()
        {
            if (IsServer)
            {
                HandleEndTurnOnServer(NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : 0);
                return;
            }

            RequestEndTurnServerRpc();
        }
        
        public void RequestBuyCurrentProperty()
        {
            if (IsServer)
            {
                HandleBuyPropertyOnServer(NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : 0);
                return;
            }

            RequestBuyCurrentPropertyServerRpc();
        }

        public IReadOnlyList<PlayerPawn> GetSpawnedPawns() => Registry.GetAllPawns();
        
        public int GetLocalPlayerBalance()
        {
            int pawnSlot = GetLocalPawnSlot();
            if (pawnSlot < 0 || _economyService == null)
            {
                return 0;
            }

            return _economyService.GetBalance(pawnSlot);
        }

        public int GetLocalPawnSlot()
        {
            ulong localClientId = NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : ulong.MaxValue;

            if (TryGetSlotFromParticipantStatesNet(localClientId, out int netSlot))
            {
                return netSlot;
            }

            IReadOnlyList<PlayerPawnNetworkSync> spawnedPawns = PlayerPawnNetworkSync.GetSpawnedPawnSyncs();
            for (int i = 0; i < spawnedPawns.Count; i++)
            {
                if (spawnedPawns[i] != null && spawnedPawns[i].IsOwner && spawnedPawns[i].PawnSlot >= 0)
                {
                    return spawnedPawns[i].PawnSlot;
                }
            }

            return GetPawnSlotForClient(localClientId);
        }

        public IReadOnlyList<PlayerEconomyState> GetPlayerEconomyStates()
        {
            return _economyService != null
                ? _economyService.GetAllEconomyStates()
                : Array.Empty<PlayerEconomyState>();
        }

        public int ActionCardDrawPileCount => actionCardPileStateNet.Value.DrawPileCount;
        public int ActionCardDiscardPileCount => actionCardPileStateNet.Value.DiscardPileCount;
        public int ActionCardHandCapacity => ActionCardHand.DefaultCapacity;
        public int PassStartReward => passStartReward;

        public string ActionCardTopDiscardLabel
        {
            get
            {
                CardPileState state = actionCardPileStateNet.Value;
                string shortLabel = state.TopDiscardShortLabel.ToString();
                return string.IsNullOrEmpty(shortLabel)
                    ? state.TopDiscardDisplayName.ToString()
                    : shortLabel;
            }
        }

        public IReadOnlyList<ActionCardHandEntry> GetLocalActionCardHand()
        {
            return localActionCardHand;
        }

        /// <summary>Public count only; card faces stay in the local HUD/trade UI.</summary>
        public int GetActionCardHandCount(int pawnSlot)
        {
            if (pawnSlot < 0)
            {
                return 0;
            }

            if (IsServer && _actionCardService != null && _actionCardService.IsInitialized)
            {
                return _actionCardService.GetHandCount(pawnSlot);
            }

            if (allActionCardHandsNet == null)
            {
                return 0;
            }

            int count = 0;

            for (int i = 0; i < allActionCardHandsNet.Count; i++)
            {
                if (allActionCardHandsNet[i].PawnSlot == pawnSlot)
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>Server-only; ActionCard spaces grant through this path.</summary>
        public ActionCardGrantResult GrantActionCard(int pawnSlot)
        {
            if (!IsServer)
            {
                Debug.LogWarning("[MultiplayerGameSessionController] Action cards can only be granted by the server.");
                return new ActionCardGrantResult(ActionCardGrantOutcome.InvalidPlayer);
            }

            return _actionCardService.GrantCard(pawnSlot);
        }

        public int EventCardDrawPileCount => eventCardPileStateNet.Value.DrawPileCount;
        public int EventCardDiscardPileCount => eventCardPileStateNet.Value.DiscardPileCount;

        public string EventCardTopDiscardLabel
        {
            get
            {
                CardPileState state = eventCardPileStateNet.Value;
                string shortLabel = state.TopDiscardShortLabel.ToString();
                return string.IsNullOrEmpty(shortLabel)
                    ? state.TopDiscardDisplayName.ToString()
                    : shortLabel;
            }
        }

        /// <summary>Server-only; EventCard spaces trigger through this path.</summary>
        public EventCardDrawResult TriggerEventCard(int pawnSlot)
        {
            if (!IsServer)
            {
                Debug.LogWarning("[MultiplayerGameSessionController] Event cards can only be triggered by the server.");
                return new EventCardDrawResult(EventCardOutcome.DeckEmpty);
            }

            return _eventCardService.TriggerCard(BuildEventCardTriggerContext(pawnSlot));
        }

        private EventCardTriggerContext BuildEventCardTriggerContext(int drawingPawnSlot)
        {
            return new EventCardTriggerContext(drawingPawnSlot, BuildCardPlayerStates(), _cardGameActions);
        }

        private IReadOnlyList<CardPlayerState> BuildCardPlayerStates()
        {
            IReadOnlyList<PlayerEconomyState> states = _economyService != null
                ? _economyService.GetAllEconomyStates()
                : Array.Empty<PlayerEconomyState>();
            var players = new List<CardPlayerState>(states.Count);

            for (int i = 0; i < states.Count; i++)
            {
                PlayerEconomyState state = states[i];

                if (IsParticipantEliminated(state.PawnSlot))
                {
                    continue;
                }

                players.Add(new CardPlayerState(
                    state.PawnSlot,
                    state.PawnSlot,
                    state.PlayerId.ToString(),
                    state.DisplayName.ToString(),
                    state.Balance,
                    GetParticipantJailTurnsRemaining(state.PawnSlot) > 0));
            }

            return players;
        }

        public bool IsResolvingCardAction => cardResolutionNet.Value;

        /// <summary>Client-side gate; the server re-validates the play.</summary>
        public bool IsActionCardWindowOpen(CardActivationWindow window)
        {
            if (!IsInitialized || IsResolvingCardAction || HasActiveAuction)
            {
                return false;
            }

            ulong localClientId = NetworkManager.Singleton != null
                ? NetworkManager.Singleton.LocalClientId
                : ulong.MaxValue;

            if (ActiveClientId != localClientId)
            {
                return false;
            }

            return CardActivationWindows.IsOpen(
                window,
                CurrentPhase == TurnPhase.AwaitingRoll,
                CurrentPhase == TurnPhase.WaitingForEndTurn);
        }

        public PendingPaymentState PendingPayment => pendingPaymentNet.Value;

        public bool HasPendingPayment => pendingPaymentNet.Value.HasPayment;

        public bool CanPayPendingPayment
        {
            get
            {
                PendingPaymentState payment = pendingPaymentNet.Value;

                return payment.HasPayment &&
                       !IsResolvingCardAction &&
                       payment.PayerPawnSlot == GetLocalPawnSlot() &&
                       _economyService != null &&
                       _economyService.GetBalance(payment.PayerPawnSlot) >= payment.Amount;
            }
        }

        public bool IsLocalPlayerShortOnPayment
        {
            get
            {
                PendingPaymentState payment = pendingPaymentNet.Value;

                if (!payment.HasPayment || _economyService == null || payment.PayerPawnSlot != GetLocalPawnSlot())
                {
                    return false;
                }

                return _economyService.GetBalance(payment.PayerPawnSlot) < payment.Amount;
            }
        }

        public string GetPayButtonLabel()
        {
            PendingPaymentState payment = pendingPaymentNet.Value;

            if (!payment.HasPayment)
            {
                return "Pay";
            }

            int balance = _economyService != null ? _economyService.GetBalance(payment.PayerPawnSlot) : 0;

            if (balance < payment.Amount)
            {
                return $"Raise {payment.Amount - balance}";
            }

            return $"Pay {payment.Amount}";
        }

        public void RequestPayPendingPayment()
        {
            if (!CanPayPendingPayment)
            {
                return;
            }

            if (IsServer)
            {
                HandlePayPendingPaymentServer(NetworkManager.Singleton != null
                    ? NetworkManager.Singleton.LocalClientId
                    : 0);
                return;
            }

            PayPendingPaymentServerRpc();
        }
        
        public int JailBailCost => jailBailCost < 0 ? 0 : jailBailCost;
        public int JailPenaltyTurns => jailPenaltyTurns < 1 ? 1 : jailPenaltyTurns;

        public bool IsLocalPlayerInJailTurn =>
            IsLocalPlayersTurn && !IsGameOver && CurrentPhase == TurnPhase.InJail;

        public int GetLocalJailTurnsRemaining()
        {
            int pawnSlot = GetLocalPawnSlot();
            return pawnSlot >= 0 ? GetParticipantJailTurnsRemaining(pawnSlot) : 0;
        }

        public bool CanPayBail
        {
            get
            {
                if (!IsLocalPlayerInJailTurn || IsResolvingCardAction || HasPendingPayment)
                {
                    return false;
                }

                int pawnSlot = GetLocalPawnSlot();
                return pawnSlot >= 0 &&
                       _economyService != null &&
                       _economyService.GetBalance(pawnSlot) >= JailBailCost;
            }
        }

        public string GetBailButtonLabel()
        {
            int cost = JailBailCost;
            return cost > 0 ? $"Pay Bail ({cost})" : "Leave Jail";
        }

        public void RequestPayBail()
        {
            if (!CanPayBail)
            {
                return;
            }

            if (IsServer)
            {
                HandlePayBailOnServer(NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : 0);
                return;
            }

            RequestPayBailServerRpc();
        }

        public IReadOnlyList<CardPlayerState> GetCardPlayers()
        {
            return BuildCardPlayerStates();
        }

        public int GetPlayerSpaceIndex(int pawnSlot)
        {
            PlayerPawnNetworkSync pawn = Registry.FindBySlot(pawnSlot);
            return pawn != null ? pawn.CurrentSpaceIndex : -1;
        }

        public int NormalizeBoardIndex(int spaceIndex)
        {
            return boardManager != null ? boardManager.NormalizeIndex(spaceIndex) : -1;
        }

        public string GetBoardSpaceName(int spaceIndex)
        {
            if (boardManager == null || spaceIndex < 0 || spaceIndex >= boardManager.SpaceCount)
            {
                return string.Empty;
            }

            BoardSpaceView space = boardManager.GetSpace(spaceIndex);
            return space != null ? space.displayName : string.Empty;
        }

        /// <summary>Returns false when the card is unavailable or its activation window is closed.</summary>
        public bool RequestPlayActionCard(int instanceId, ActionCardParameters parameters)
        {
            if (!TryGetLocalCardDefinition(instanceId, out ActionCardDefinition definition))
            {
                return false;
            }

            if (definition.Timing != CardTiming.Active ||
                !IsActionCardWindowOpen(definition.ActivationWindow))
            {
                return false;
            }

            int pawnSlot = GetLocalPawnSlot();

            if (pawnSlot < 0)
            {
                return false;
            }

            if (IsServer)
            {
                HandlePlayActionCardServer(pawnSlot, instanceId, parameters);
            }
            else
            {
                PlayActionCardServerRpc(instanceId, parameters.TargetPawnSlot, parameters.Amount);
            }

            return true;
        }

        private bool TryGetLocalCardDefinition(int instanceId, out ActionCardDefinition definition)
        {
            definition = null;

            for (int i = 0; i < localActionCardHand.Count; i++)
            {
                if (localActionCardHand[i].InstanceId == instanceId)
                {
                    return ActionCardCatalog.TryGetDefinition(localActionCardHand[i].CardId.ToString(), out definition);
                }
            }

            return false;
        }
        
        public bool HasPendingPurchase => pendingPurchaseSpaceIndexNet.Value >= 0;

        public bool CanBuyCurrentProperty()
        {
            if (!IsInitialized || IsResolvingCardAction || HasActiveAuction || HasPendingPayment)
            {
                return false;
            }

            if (CurrentPhase != TurnPhase.WaitingForEndTurn && CurrentPhase != TurnPhase.AwaitingRoll)
            {
                return false;
            }

            ulong localClientId = NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : ulong.MaxValue;
            if (ActiveClientId != localClientId)
            {
                return false;
            }

            int spaceIndex = pendingPurchaseSpaceIndexNet.Value;
            if (spaceIndex < 0 || boardManager == null)
            {
                return false;
            }

            BoardSpaceView space = boardManager.GetSpace(spaceIndex);
            if (space == null || space.type != BoardSpaceType.Property)
            {
                return false;
            }

            return GetLocalPlayerBalance() >= space.price;
        }
        
        public string GetBuyButtonLabel()
        {
            int spaceIndex = pendingPurchaseSpaceIndexNet.Value;
            if (spaceIndex < 0 || boardManager == null)
            {
                return "Buy";
            }

            BoardSpaceView space = boardManager.GetSpace(spaceIndex);
            if (space == null || space.type != BoardSpaceType.Property)
            {
                return "Buy";
            }

            return $"Buy ({space.price})";
        }

        public int HousesPerLapLimit => housesPerLap;

        public bool IsLocalPlayersTurn
        {
            get
            {
                if (!IsInitialized || NetworkManager.Singleton == null)
                {
                    return false;
                }

                return ActiveClientId == NetworkManager.Singleton.LocalClientId;
            }
        }

        public bool CanManageBuildings
        {
            get
            {
                if (!IsLocalPlayersTurn || IsResolvingCardAction || HasPendingPayment || IsGameOver || HasActiveAuction)
                {
                    return false;
                }

                return CurrentPhase == TurnPhase.AwaitingRoll || CurrentPhase == TurnPhase.WaitingForEndTurn;
            }
        }

        public int GetPropertyOwnerSlot(int spaceIndex)
        {
            return _economyService != null ? _economyService.GetPropertyOwnerPawnSlot(spaceIndex) : -1;
        }

        public int GetPropertyHouses(int spaceIndex)
        {
            return _economyService != null ? _economyService.GetPropertyHouses(spaceIndex) : 0;
        }

        public int GetHousesBuiltThisLap(int pawnSlot)
        {
            return _economyService != null ? _economyService.GetHousesBuiltThisLap(pawnSlot) : 0;
        }

        public int GetPropertyRent(int spaceIndex)
        {
            if (boardManager == null)
            {
                return 0;
            }

            return BuildingService.GetRent(spaceIndex);
        }

        public int GetPropertyRentForLevel(int spaceIndex, int level)
        {
            if (boardManager == null)
            {
                return 0;
            }

            BoardSpaceView space = boardManager.GetSpace(spaceIndex);
            if (space == null)
            {
                return 0;
            }

            int ownerSlot = GetPropertyOwnerSlot(spaceIndex);
            bool fullSetBonus = level == 0 && ownerSlot >= 0 && OwnsFullColorSet(ownerSlot, space.colorGroup);

            return PropertyBuildingRules.CalculateRent(
                space.baseRent,
                level,
                sanitizedRentMultipliers,
                space.rentTable,
                fullSetBonus);
        }

        private bool OwnsFullColorSet(int ownerSlot, int colorGroup)
        {
            if (boardManager == null || _economyService == null || ownerSlot < 0 || colorGroup <= 0)
            {
                return false;
            }

            IReadOnlyList<BoardSpaceView> group = boardManager.GetPropertiesInGroup(colorGroup);
            if (group == null || group.Count == 0)
            {
                return false;
            }

            for (int i = 0; i < group.Count; i++)
            {
                if (_economyService.GetPropertyOwnerPawnSlot(group[i].index) != ownerSlot)
                {
                    return false;
                }
            }

            return true;
        }

        public PropertyBuildCheck GetBuildStatus(int spaceIndex)
        {
            if (!IsInitialized || boardManager == null)
            {
                return PropertyBuildCheck.Denied("The game has not started yet.");
            }

            int pawnSlot = GetLocalPawnSlot();

            if (pawnSlot < 0)
            {
                return PropertyBuildCheck.Denied("You are not seated in this game.");
            }

            return BuildingService.EvaluateBuild(spaceIndex, pawnSlot);
        }

        public PropertyBuildCheck GetSellStatus(int spaceIndex)
        {
            if (!IsInitialized || boardManager == null)
            {
                return PropertyBuildCheck.Denied("The game has not started yet.");
            }

            int pawnSlot = GetLocalPawnSlot();

            if (pawnSlot < 0)
            {
                return PropertyBuildCheck.Denied("You are not seated in this game.");
            }

            return BuildingService.EvaluateSell(spaceIndex, pawnSlot);
        }

        public void RequestBuildHouse(int spaceIndex)
        {
            if (IsServer)
            {
                HandleBuildHouseOnServer(NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : 0, spaceIndex);
                return;
            }

            RequestBuildHouseServerRpc(spaceIndex);
        }

        public void RequestSellHouse(int spaceIndex)
        {
            if (IsServer)
            {
                HandleSellHouseOnServer(NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : 0, spaceIndex);
                return;
            }

            RequestSellHouseServerRpc(spaceIndex);
        }

        public string GetLastEconomyMessage()
        {
            if (!string.IsNullOrWhiteSpace(localStatusOverrideMessage))
            {
                return localStatusOverrideMessage;
            }

            string message = lastEconomyMessageNet.Value.ToString();
            return string.IsNullOrWhiteSpace(message) ? "No economy action yet." : message;
        }

        public bool HasEconomyMessage()
        {
            return !string.IsNullOrWhiteSpace(localStatusOverrideMessage) ||
                   !string.IsNullOrWhiteSpace(lastEconomyMessageNet.Value.ToString());
        }

        public string GetCurrentPropertyName()
        {
            BoardSpaceView space = GetLastResolvedSpace();
            return space != null ? space.displayName : string.Empty;
        }

        public string GetCurrentPropertyDetails()
        {
            BoardSpaceView space = GetLastResolvedSpace();
            if (space == null)
            {
                return string.Empty;
            }

            if (space.type == BoardSpaceType.Property)
            {
                return $"Price {space.price} · Rent {GetPropertyRent(space.index)}{DescribeBuildings(GetPropertyHouses(space.index))}";
            }

            if (space.type == BoardSpaceType.Tax)
            {
                return $"Tax {space.price}";
            }

            return space.type.ToString();
        }

        public string GetCurrentPropertyOwnerName()
        {
            BoardSpaceView space = GetLastResolvedSpace();
            if (space == null)
            {
                return "-";
            }

            if (space.type != BoardSpaceType.Property)
            {
                return "not a property";
            }

            if (_economyService == null)
            {
                return "-";
            }

            int spaceIndex = lastResolvedSpaceIndexNet.Value;
            int ownerSlot = _economyService.GetPropertyOwnerPawnSlot(spaceIndex);
            if (ownerSlot < 0)
            {
                return "none";
            }

            return _economyService.GetPropertyOwnerName(spaceIndex);
        }

        private BoardSpaceView GetLastResolvedSpace()
        {
            int spaceIndex = lastResolvedSpaceIndexNet.Value;
            if (spaceIndex < 0 || boardManager == null)
            {
                return null;
            }

            return boardManager.GetSpace(spaceIndex);
        }

        private static string DescribeBuildings(int level)
        {
            if (PropertyBuildingRules.IsHotel(level))
            {
                return " · hotel";
            }

            return level > 0 ? $" · {level} houses" : string.Empty;
        }

        public string GetCurrentPropertyLabel()
        {
            int spaceIndex = lastResolvedSpaceIndexNet.Value;
            if (spaceIndex < 0 || boardManager == null)
            {
                return "No field resolved";
            }

            BoardSpaceView space = boardManager.GetSpace(spaceIndex);
            
            if (space == null)
            {
                return "Field not found";
            }

            if (space.type == BoardSpaceType.Property)
            {
                return $"{space.displayName} - Price: {space.price}, Rent: {GetPropertyRent(space.index)}{DescribeBuildings(GetPropertyHouses(space.index))}";
            }
            
            if (space.type == BoardSpaceType.Tax)
            {
                return $"{space.displayName} - Tax: {space.price}";
            }

            return $"{space.displayName} ({space.type})";
        }

        public string GetCurrentPropertyOwnerLabel()
        {
            int spaceIndex = lastResolvedSpaceIndexNet.Value;
            if (spaceIndex < 0 || boardManager == null)
            {
                return "Owner: -";
            }

            BoardSpaceView space = boardManager.GetSpace(spaceIndex);
            if (space == null)
            {
                return "Owner: -";
            }
            
            if (space.type != BoardSpaceType.Property)
            {
                return "Owner: not a property";
            }

            int ownerSlot = _economyService.GetPropertyOwnerPawnSlot(spaceIndex);
            if (ownerSlot < 0)
            {
                return "Owner: none";
            }

            return $"Owner: {_economyService.GetPropertyOwnerName(spaceIndex)}";
        }

        public string GetPhaseLabel()
        {
            if (IsResolvingCardAction)
            {
                return "Resolving card";
            }

            if (pendingPaymentNet.Value.HasPayment)
            {
                PendingPaymentState payment = pendingPaymentNet.Value;
                int payerBalance = _economyService != null ? _economyService.GetBalance(payment.PayerPawnSlot) : 0;

                return payerBalance < payment.Amount && payment.PayerPawnSlot == GetLocalPawnSlot()
                    ? "Raise funds to pay"
                    : "Payment due";
            }

            if (ExtraRollPending)
            {
                return "Roll again (doubles)";
            }

            return CurrentPhase switch
            {
                TurnPhase.WaitingForSetup   => "Setting up",
                TurnPhase.AwaitingRoll      => "Awaiting roll",
                TurnPhase.InJail            => "In jail",
                TurnPhase.MovingPawn        => "Moving pawn",
                TurnPhase.ResolvingSpace    => "Resolving space",
                TurnPhase.WaitingForEndTurn => "Waiting for end turn",
                TurnPhase.GameOver          => "Game over",
                _                           => "Unknown"
            };
        }
        
        

        [ServerRpc(RequireOwnership = false)]
        private void RequestRollServerRpc(ServerRpcParams serverRpcParams = default)
        {
            HandleRollOnServer(serverRpcParams.Receive.SenderClientId);
        }

        [ServerRpc(RequireOwnership = false)]
        private void RequestEndTurnServerRpc(ServerRpcParams serverRpcParams = default)
        {
            HandleEndTurnOnServer(serverRpcParams.Receive.SenderClientId);
        }

        [ClientRpc]
        private void MovePawnClientRpc(int pawnSlot, int targetSpaceIndex, float duration, ClientRpcParams clientRpcParams = default)
        {
            PlayerPawnNetworkSync pawnSync = Registry.FindBySlot(pawnSlot);
            pawnSync?.PlayAuthoritativeMove(targetSpaceIndex, duration);
        }
        
        [ServerRpc(RequireOwnership = false)]
        private void RequestBuyCurrentPropertyServerRpc(ServerRpcParams serverRpcParams = default)
        {
            HandleBuyPropertyOnServer(serverRpcParams.Receive.SenderClientId);
        }

        [ServerRpc(RequireOwnership = false)]
        private void RequestBuildHouseServerRpc(int spaceIndex, ServerRpcParams serverRpcParams = default)
        {
            HandleBuildHouseOnServer(serverRpcParams.Receive.SenderClientId, spaceIndex);
        }

        [ServerRpc(RequireOwnership = false)]
        private void RequestSellHouseServerRpc(int spaceIndex, ServerRpcParams serverRpcParams = default)
        {
            HandleSellHouseOnServer(serverRpcParams.Receive.SenderClientId, spaceIndex);
        }

        [ServerRpc(RequireOwnership = false)]
        private void RequestActionCardHandServerRpc(ServerRpcParams serverRpcParams = default)
        {
            if (!IsServer)
            {
                return;
            }

            ulong senderClientId = serverRpcParams.Receive.SenderClientId;
            int pawnSlot = GetPawnSlotForClient(senderClientId);

            if (pawnSlot >= 0)
            {
                SendActionCardHandToClient(pawnSlot, _actionCardService.GetHandEntries(pawnSlot), senderClientId);
            }
        }

        [ServerRpc(RequireOwnership = false)]
        private void PlayActionCardServerRpc(
            int instanceId,
            int targetPawnSlot,
            int amount,
            ServerRpcParams serverRpcParams = default)
        {
            int pawnSlot = GetPawnSlotForClient(serverRpcParams.Receive.SenderClientId);

            if (pawnSlot < 0)
            {
                return;
            }

            HandlePlayActionCardServer(pawnSlot, instanceId, new ActionCardParameters(targetPawnSlot, amount));
        }

        [ServerRpc(RequireOwnership = false)]
        private void PayPendingPaymentServerRpc(ServerRpcParams serverRpcParams = default)
        {
            HandlePayPendingPaymentServer(serverRpcParams.Receive.SenderClientId);
        }
        
        [ServerRpc(RequireOwnership = false)]
        private void RequestPayBailServerRpc(ServerRpcParams serverRpcParams = default)
        {
            HandlePayBailOnServer(serverRpcParams.Receive.SenderClientId);
        }

        private void HandlePayBailOnServer(ulong senderClientId)
        {
            if (!EnsureReadyForTurn()) return;
            if (IsGameOver || isResolvingCard || HasPendingPayment) return;
            if (CurrentPhase != TurnPhase.InJail) return;
            if (!turnStateMachine.IsAuthorizedTurnRequest(senderClientId)) return;

            int pawnSlot = CurrentTurnIndex;
            int bailCost = JailBailCost;

            if (_economyService == null || _economyService.GetBalance(pawnSlot) < bailCost)
            {
                return;
            }

            if (bailCost > 0)
            {
                _economyService.DeductBalance(pawnSlot, bailCost);
            }

            turnStateMachine.ReleaseFromJail(pawnSlot);
            SyncParticipantNetState(pawnSlot);
            SetServerState(turnStateMachine.State);

            string playerName = turnStateMachine.GetParticipantName(pawnSlot);
            _turnResolution.SetEconomyMessage(bailCost > 0
                ? $"{playerName} paid {bailCost} bail and left Jail."
                : $"{playerName} left Jail.");
            EconomyChanged?.Invoke();
            ParticipantsChanged?.Invoke();
        }

        // Server-side validation rejects wrong turn, wrong phase, or in-flight resolution.
        private void HandlePlayActionCardServer(int actingPawnSlot, int instanceId, ActionCardParameters parameters)
        {
            if (!IsServer || !IsInitialized || isResolvingCard || HasActiveAuction)
            {
                return;
            }

            bool beforeRoll = CurrentPhase == TurnPhase.AwaitingRoll;
            bool afterRoll = CurrentPhase == TurnPhase.WaitingForEndTurn;

            if (!beforeRoll && !afterRoll)
            {
                return;
            }

            PlayerPawnNetworkSync actingPawn = Registry.FindBySlot(actingPawnSlot);

            if (actingPawn == null || actingPawn.NetworkObject == null)
            {
                return;
            }

            if (!turnStateMachine.IsAuthorizedTurnRequest(actingPawn.NetworkObject.OwnerClientId))
            {
                return;
            }

            BeginCardResolution();

            ActionCardPlayResult result;

            try
            {
                result = _actionCardService.TryPlayCard(
                    actingPawnSlot,
                    instanceId,
                    parameters,
                    BuildCardPlayerStates(),
                    _cardGameActions,
                    beforeRoll,
                    afterRoll);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                pendingCardMoves.Clear();
                pendingCardSwaps.Clear();
                EndCardResolution();
                return;
            }

            if (!result.Succeeded)
            {
                pendingCardMoves.Clear();
                pendingCardSwaps.Clear();
                EndCardResolution();
                Debug.LogWarning($"[Cards] Play rejected: {result.Outcome} {result.Error}".Trim());
                return;
            }

            string message = BuildActionCardPlayMessage(actingPawnSlot, result);

            if (!string.IsNullOrEmpty(message) && !IsGameOver)
            {
                _turnResolution.SetEconomyMessage(message);
            }

            if (pendingCardMoves.Count == 0 && pendingCardSwaps.Count == 0)
            {
                EndCardResolution();
                return;
            }

            cardResolutionCoroutine = StartCoroutine(ResolveCardMovesRoutine());
        }

        private void EndCardResolution()
        {
            isResolvingCard = false;
            cardResolutionNet.Value = false;
            cardResolutionCoroutine = null;
        }

        private void BeginCardResolution()
        {
            isResolvingCard = true;
            cardResolutionNet.Value = true;
            pendingCardMoves.Clear();
            pendingCardSwaps.Clear();
        }

        private void QueueCardPawnMove(string playerId, int spaces)
        {
            if (!isResolvingCard)
            {
                Debug.LogWarning("[Cards] Movement outside a card resolution is not supported yet.");
                return;
            }

            if (!_cardGameActions.TryGetPawnSlot(playerId, out int pawnSlot))
            {
                Debug.LogWarning($"[Cards] Cannot move unknown player '{playerId}'.");
                return;
            }

            pendingCardMoves.Add(new CardMoveRequest(pawnSlot, spaces));
        }

        private void QueueCardSwap(string firstPlayerId, string secondPlayerId)
        {
            if (!isResolvingCard)
            {
                Debug.LogWarning("[Cards] Swapping outside a card resolution is not supported yet.");
                return;
            }

            if (!_cardGameActions.TryGetPawnSlot(firstPlayerId, out int firstSlot) ||
                !_cardGameActions.TryGetPawnSlot(secondPlayerId, out int secondSlot))
            {
                Debug.LogWarning("[Cards] Cannot swap unknown players.");
                return;
            }

            if (firstSlot == secondSlot)
            {
                return;
            }

            pendingCardSwaps.Add(new CardSwapRequest(firstSlot, secondSlot));
        }

        private void QueueCardSkipTurn(string playerId)
        {
            if (!_cardGameActions.TryGetPawnSlot(playerId, out int pawnSlot))
            {
                Debug.LogWarning($"[Cards] Cannot skip the turn of unknown player '{playerId}'.");
                return;
            }

            turnStateMachine.SkipNextTurn(pawnSlot);
            SyncParticipantNetState(pawnSlot);
            ParticipantsChanged?.Invoke();
        }

        private int RollCardDie()
        {
            int die = debugForcedCardDie > 0 ? debugForcedCardDie : UnityEngine.Random.Range(1, 7);
            debugForcedCardDie = 0;
            return die;
        }

        // Each landing resolves exactly like a dice move, without touching the turn phase.
        private IEnumerator ResolveCardMovesRoutine()
        {
            try
            {
                while (pendingCardMoves.Count > 0 || pendingCardSwaps.Count > 0)
                {
                    if (pendingCardMoves.Count > 0)
                    {
                        CardMoveRequest request = pendingCardMoves[0];
                        pendingCardMoves.RemoveAt(0);

                        PlayerPawnNetworkSync pawn = Registry.FindBySlot(request.PawnSlot);

                        if (pawn == null || boardManager == null || boardManager.SpaceCount <= 0)
                        {
                            continue;
                        }

                        int rawTarget = pawn.CurrentSpaceIndex + request.Spaces;
                        bool passedStart = rawTarget >= boardManager.SpaceCount;
                        int targetSpaceIndex = boardManager.NormalizeIndex(rawTarget);

                        MovePawnClientRpc(pawn.PawnSlot, targetSpaceIndex, pawnMoveDuration);
                        yield return ResolveLandingEffectsRoutine(pawn, targetSpaceIndex, passedStart, changeTurnPhase: false);
                        continue;
                    }

                    CardSwapRequest swap = pendingCardSwaps[0];
                    pendingCardSwaps.RemoveAt(0);
                    yield return ResolveCardSwapRoutine(swap);
                }
            }
            finally
            {
                pendingCardMoves.Clear();
                pendingCardSwaps.Clear();
                EndCardResolution();
            }
        }

        private IEnumerator ResolveCardSwapRoutine(CardSwapRequest request)
        {
            PlayerPawnNetworkSync first = Registry.FindBySlot(request.FirstPawnSlot);
            PlayerPawnNetworkSync second = Registry.FindBySlot(request.SecondPawnSlot);

            if (first == null || second == null || boardManager == null || boardManager.SpaceCount <= 0)
            {
                yield break;
            }

            int firstIndex = first.CurrentSpaceIndex;
            int secondIndex = second.CurrentSpaceIndex;

            if (firstIndex == secondIndex)
            {
                yield break;
            }

            MovePawnClientRpc(first.PawnSlot, secondIndex, pawnMoveDuration);
            MovePawnClientRpc(second.PawnSlot, firstIndex, pawnMoveDuration);
            yield return new WaitForSeconds(pawnMoveDuration);

            first.ForceSpaceIndex(secondIndex);
            second.ForceSpaceIndex(firstIndex);
            PawnMoved?.Invoke(first.Pawn, secondIndex);
            yield return new WaitForSeconds(resolveDelay);
        }

        private string BuildActionCardPlayMessage(int actingPawnSlot, ActionCardPlayResult result)
        {
            PlayerPawnNetworkSync actor = Registry.FindBySlot(actingPawnSlot);
            string actorName = actor != null && !string.IsNullOrWhiteSpace(actor.DisplayName)
                ? actor.DisplayName
                : $"Player {actingPawnSlot + 1}";
            string cardName = result.Card != null ? result.Card.Definition.DisplayName : "a card";
            string effect = result.Messages.Count > 0 ? string.Join(" ", result.Messages) : string.Empty;
            return $"{actorName} played {cardName}. {effect}".Trim();
        }

        [ClientRpc]
        private void SyncLocalActionCardHandClientRpc(
            ActionCardHandEntry[] entries,
            ClientRpcParams clientRpcParams = default)
        {
            int localSlot = GetLocalPawnSlot();

            if (entries == null || entries.Length == 0)
            {
                localActionCardHand.Clear();
                ActionCardsChanged?.Invoke();
                return;
            }

            if (entries[0].PawnSlot != localSlot)
            {
                return;
            }

            localActionCardHand.Clear();
            localActionCardHand.AddRange(entries);
            ActionCardsChanged?.Invoke();
        }

        private IEnumerator BootstrapWhenReady()
        {
            while (coordinator == null || boardManager == null || pawnSpawner == null)
            {
                if (coordinator == null)
                {
                    coordinator = MultiplayerFlowCoordinator.Instance ?? FindAnyObjectByType<MultiplayerFlowCoordinator>();
                }
                
                yield return null;
            }

            while (coordinator.CurrentLobbySnapshot == null)
            {
                yield return null;
            }

            if (IsServer)
            {
                int expectedPlayers = coordinator.CurrentLobbySnapshot.PlayerCount;
                while (NetworkManager.Singleton.ConnectedClientsIds.Count < expectedPlayers)
                {
                    yield return null;
                }
            }

            InitializeFromLobbySnapshot(coordinator.CurrentLobbySnapshot);
        }

        private void InitializeFromLobbySnapshot(LobbySnapshot snapshot)
        {
            if (snapshot == null) return;
            if (IsServer && IsInitialized) return;

            if (IsServer)
            {
                Registry.Populate(pawnSpawner.SpawnPawns(snapshot.PlayerDisplayNames, startSpaceIndex));
                Registry.AssignOwnerships();
                turnStateMachine.SetParticipants(Registry.BuildParticipants(snapshot));
                InitializeParticipantStatesNet();
                InitializeEconomyState();
                _actionCardService.Initialize(Registry.Count);
                _eventCardService.Initialize();
                InitializeMatchLengthServer();
                turnStateMachine.StartGame(0);
                lastResolvedSpaceIndexNet.Value = startSpaceIndex;
                lastEconomyMessageNet.Value = new FixedString128Bytes("Game started.");
                SetServerState(turnStateMachine.State);
                SendInitialActionCardHands();
            }
            else
            {
                Registry.Refresh();
                ApplyPropertyOwnersToBoard();
                CurrentTurnIndex = currentTurnIndexNet.Value;
                CurrentPhase     = (TurnPhase)currentPhaseNet.Value;
                LastDiceRoll     = lastDiceRollNet.Value;
                LastDiceFirst    = lastDiceFirstNet.Value;
                LastDiceSecond   = lastDiceSecondNet.Value;
                ExtraRollPending = extraRollPendingNet.Value;
                ActivePlayerName = activePlayerNameNet.Value.ToString();
                ActiveClientId   = activeClientIdNet.Value;
                IsInitialized    = initializedNet.Value;
                turnStateMachine.SetState(new TurnState(
                    CurrentTurnIndex,
                    CurrentPhase,
                    LastDiceRoll,
                    ActivePlayerName,
                    ActiveClientId,
                    IsInitialized,
                    LastDiceFirst,
                    LastDiceSecond,
                    ExtraRollPending));
                PublishTurnState();

                if (IsInitialized)
                {
                    RequestActionCardHandServerRpc();
                }
            }
        }

        private void HandleRollOnServer(ulong senderClientId)
        {
            if (!EnsureReadyForTurn()) return;
            if (IsGameOver) return;
            if (isResolvingCard) return;
            if (HasPendingPayment) return;
            if (HasActiveAuction) return;

            bool extraRollPending = CurrentPhase == TurnPhase.WaitingForEndTurn && turnStateMachine.State.ExtraRollPending;
            bool normalRoll = CurrentPhase == TurnPhase.AwaitingRoll;
            if (!normalRoll && !extraRollPending) return;
            if (extraRollPending && HasPendingPurchase) return;
            if (!turnStateMachine.IsAuthorizedTurnRequest(senderClientId)) return;

            PlayerPawnNetworkSync activePawn = Registry.GetAtTurnIndex(CurrentTurnIndex);
            if (activePawn == null) return;

            int dieA;
            int dieB;
            if (debugForcedDieFirst > 0)
            {
                dieA = debugForcedDieFirst;
                dieB = debugForcedDieSecond;
            }
            else
            {
                dieA = UnityEngine.Random.Range(1, 7);
                dieB = UnityEngine.Random.Range(1, 7);
            }

            debugForcedDieFirst = 0;
            debugForcedDieSecond = 0;

            int dice = dieA + dieB;
            bool isDouble = dieA == dieB;
            bool secondConsecutiveDouble = isDouble && extraRollPending;

            pendingPurchaseSpaceIndexNet.Value = -1;
            turnStateMachine.BeginRoll(dice, dieA, dieB);
            SetServerState(turnStateMachine.State);
            DiceRolled?.Invoke(dieA, dieB);

            if (turnCoroutine != null) StopCoroutine(turnCoroutine);

            if (secondConsecutiveDouble)
            {
                int jailIndex = _turnResolution.FindFirstSpaceIndexByType(boardManager, BoardSpaceType.Jail, jailSpaceIndex);
                MovePawnClientRpc(activePawn.PawnSlot, jailIndex, pawnMoveDuration);
                ApplyJailPenaltyOnServer(activePawn.PawnSlot, activePawn.DisplayName, endPreRollWindow: false);
                _turnResolution.SetEconomyMessage(
                    $"{ResolvePawnName(activePawn)} rolled doubles twice and was sent to Jail for {JailPenaltyTurns} {(JailPenaltyTurns == 1 ? "turn" : "turns")}.");
                turnCoroutine = StartCoroutine(ResolveDoubleJailRoutine(activePawn, jailIndex));
                return;
            }

            int rawTargetSpaceIndex = activePawn.CurrentSpaceIndex + dice;
            bool passedStart = boardManager != null && boardManager.SpaceCount > 0 && rawTargetSpaceIndex >= boardManager.SpaceCount;
            int targetSpaceIndex = boardManager.NormalizeIndex(rawTargetSpaceIndex);

            MovePawnClientRpc(activePawn.PawnSlot, targetSpaceIndex, pawnMoveDuration);
            turnCoroutine = StartCoroutine(ResolveAfterMoveRoutine(activePawn, targetSpaceIndex, passedStart, isDouble));
        }

        private void HandleEndTurnOnServer(ulong senderClientId)
        {
            if (!EnsureReadyForTurn()) return;
            if (IsGameOver) return;
            if (isResolvingCard) return;
            if (HasPendingPayment) return;
            if (HasActiveAuction) return;
            if (turnStateMachine.State.ExtraRollPending) return;
            if (CurrentPhase == TurnPhase.WaitingForEndTurn && HasPendingPurchase) return;
            if (CurrentPhase != TurnPhase.WaitingForEndTurn && CurrentPhase != TurnPhase.InJail) return;
            if (!turnStateMachine.IsAuthorizedTurnRequest(senderClientId)) return;

            if (CurrentPhase == TurnPhase.InJail)
            {
                int slot = CurrentTurnIndex;
                int remaining = turnStateMachine.ConsumeJailTurn(slot);
                SyncParticipantNetState(slot);

                string playerName = turnStateMachine.GetParticipantName(slot);
                _turnResolution.SetEconomyMessage(remaining > 0
                    ? $"{playerName} skips turn in Jail ({remaining} {(remaining == 1 ? "turn" : "turns")} remaining)."
                    : $"{playerName} served their final turn in Jail and is now free.");
                ParticipantsChanged?.Invoke();
            }

            AdvanceTurnServer();
        }

        private IEnumerator ResolveAfterMoveRoutine(
            PlayerPawnNetworkSync activePawn,
            int targetSpaceIndex,
            bool passedStart,
            bool rolledDouble)
        {
            yield return ResolveLandingEffectsRoutine(activePawn, targetSpaceIndex, passedStart, changeTurnPhase: true);
            
            if (activePawn == null || IsParticipantEliminated(activePawn.PawnSlot))
            {
                turnCoroutine = null;
                yield break;
            }

            bool sentToJail = turnStateMachine.GetJailTurnsRemaining(activePawn.PawnSlot) > 0;
            bool extraRoll = rolledDouble && !sentToJail;

            turnStateMachine.BeginWaitingForEndTurn(extraRollPending: extraRoll);
            SetServerState(turnStateMachine.State);

            // Auto-advance must not skip an unpaid debt; AdvanceTurnServer clears payments.
            if (autoAdvanceTurns && !HasPendingPayment && !extraRoll) AdvanceTurnServer();

            turnCoroutine = null;
        }

        private IEnumerator ResolveDoubleJailRoutine(PlayerPawnNetworkSync activePawn, int jailIndex)
        {
            yield return new WaitForSeconds(pawnMoveDuration);

            if (activePawn != null && activePawn.NetworkObject != null && !activePawn.NetworkObject.IsOwner)
            {
                activePawn.ForceSpaceIndex(jailIndex);
            }

            if (IsServer)
            {
                lastResolvedSpaceIndexNet.Value = jailIndex;
            }

            PawnMoved?.Invoke(activePawn != null ? activePawn.Pawn : null, jailIndex);

            if (activePawn == null || IsParticipantEliminated(activePawn.PawnSlot))
            {
                turnCoroutine = null;
                yield break;
            }

            turnStateMachine.BeginWaitingForEndTurn(extraRollPending: false);
            SetServerState(turnStateMachine.State);

            if (autoAdvanceTurns && !HasPendingPayment) AdvanceTurnServer();

            turnCoroutine = null;
        }

        // Shared by dice moves (which change the turn phase) and card-driven moves
        // (which leave the turn where it was).
        private IEnumerator ResolveLandingEffectsRoutine(
            PlayerPawnNetworkSync activePawn,
            int targetSpaceIndex,
            bool passedStart,
            bool changeTurnPhase)
        {
            yield return new WaitForSeconds(pawnMoveDuration);

            bool leftWhileMoving = activePawn == null || IsParticipantEliminated(activePawn.PawnSlot);

            if (leftWhileMoving)
            {
                yield break;
            }

            if (!activePawn.NetworkObject.IsOwner)
            {
                activePawn.ForceSpaceIndex(targetSpaceIndex);
            }

            // Landing signal for local systems (e.g. camera focus). Clients get
            // the equivalent notification from HandlePhaseChanged below.
            PawnMoved?.Invoke(activePawn.Pawn, targetSpaceIndex);

            if (changeTurnPhase)
            {
                turnStateMachine.BeginResolve();
                SetServerState(turnStateMachine.State);
            }

            BoardState boardState = boardManager != null ? boardManager.CaptureBoardState() : null;
            BoardLandingResult result = boardRuleResolver.Resolve(boardState, targetSpaceIndex, activePawn.PlayerId);
            boardManager.GetSpace(targetSpaceIndex).OnPlayerLanded(result);
            
            bool isTurnOwner = activePawn.PawnSlot == CurrentTurnIndex;
            bool updatesCurrentTile = isTurnOwner || !HasPendingPurchase;

            if (IsServer && result != null && updatesCurrentTile)
            {
                _turnResolution.SetLastResolvedSpaceIndex(result.SpaceIndex);
            }
            
            _turnResolution.ResolvePassStartReward(activePawn, passedStart);
            ResolvePassStartActionCard(activePawn, passedStart);
            
            bool sentToJail = _turnResolution.ResolveGoToJail(activePawn, result, boardManager,
                (slot, index, duration) => MovePawnClientRpc(slot, index, duration), out int jailIndex);
            if (sentToJail)
            {
                if (isTurnOwner)
                {
                    pendingPurchaseSpaceIndexNet.Value = -1;
                }

                if (updatesCurrentTile)
                {
                    _turnResolution.SetLastResolvedSpaceIndex(jailIndex);
                }

                if (IsServer && activePawn != null)
                {
                    ApplyJailPenaltyOnServer(activePawn.PawnSlot, activePawn.DisplayName, endPreRollWindow: !changeTurnPhase);
                }

                yield return new WaitForSeconds(pawnMoveDuration);
            }
            else
            {
                int taxAmount = ResolveTaxAmountOnServer(activePawn, result, out string taxDiscountSource);
                _turnResolution.ResolveTaxPayment(activePawn, result, taxAmount, taxDiscountSource);

                BoardSpaceView rentSpace = boardManager != null && result != null
                    ? boardManager.GetSpace(result.SpaceIndex)
                    : null;
                bool fullSetRent = rentSpace != null &&
                                   result.HousesBuilt == 0 &&
                                   OwnsFullColorSet(_economyService.GetPropertyOwnerPawnSlot(result.SpaceIndex), rentSpace.colorGroup);
                _turnResolution.ResolveRent(activePawn, result, rentSpace != null ? rentSpace.rentTable : null, fullSetRent);

                // A debt that triggered bankruptcy ends the landing here; the turn
                // was already handed to the next player by the elimination path.
                if (IsServer && activePawn != null && IsParticipantEliminated(activePawn.PawnSlot))
                {
                    yield return new WaitForSeconds(resolveDelay);
                    yield break;
                }

                _turnResolution.ResolveSpecialSpaceMessage(result);
                ResolveActionCardLanding(activePawn, result);
                ResolveEventCardLanding(activePawn, result);

                if (activePawn.PawnSlot == CurrentTurnIndex)
                {
                    _turnResolution.UpdatePendingPurchase(result, boardManager);
                }
            }

            yield return new WaitForSeconds(resolveDelay);
        }

        private void ResolvePassStartActionCard(PlayerPawnNetworkSync pawn, bool passedStart)
        {
            if (!IsServer || pawn == null || !passedStart || _actionCardService == null)
            {
                return;
            }

            ActionCardGrantResult grant = GrantActionCard(pawn.PawnSlot);
            string playerName = ResolvePawnName(pawn);
            string reward = PassStartReward > 0 ? $" (+{PassStartReward})" : string.Empty;

            switch (grant.Outcome)
            {
                case ActionCardGrantOutcome.Added:
                    _turnResolution.SetEconomyMessage($"{playerName} passed Start{reward} and drew {grant.Card.Definition.DisplayName}.");
                    break;

                case ActionCardGrantOutcome.HandFullDiscarded:
                    _turnResolution.SetEconomyMessage($"{playerName} passed Start{reward}; hand full, {grant.Card.Definition.DisplayName} discarded.");
                    break;

                case ActionCardGrantOutcome.DeckEmpty:
                    _turnResolution.SetEconomyMessage($"{playerName} passed Start{reward}, but the action deck is empty.");
                    break;

                default:
                    _turnResolution.SetEconomyMessage($"{playerName} passed Start{reward}.");
                    break;
            }
        }

        private int ResolveTaxAmountOnServer(
            PlayerPawnNetworkSync pawn,
            BoardLandingResult result,
            out string discountSource)
        {
            discountSource = string.Empty;

            if (result == null)
            {
                return 0;
            }

            if (!IsServer || pawn == null || _actionCardService == null ||
                result.SpaceType != BoardSpaceType.Tax || result.Price <= 0)
            {
                return result.Price;
            }

            int discounted = 0;
            bool triggered = _actionCardService.TryRunPassiveTrigger(
                pawn.PawnSlot,
                passive =>
                {
                    discounted = passive.ApplyTaxDiscount(result.Price);
                    return discounted > 0;
                },
                out ActionCardDefinition used);

            if (!triggered)
            {
                return result.Price;
            }

            discountSource = used.DisplayName;
            return discounted;
        }

        private static string ResolvePawnName(PlayerPawnNetworkSync pawn)
        {
            if (pawn == null)
            {
                return "Player";
            }

            return string.IsNullOrWhiteSpace(pawn.DisplayName)
                ? $"Player {pawn.PawnSlot + 1}"
                : pawn.DisplayName;
        }

        private void ApplyJailPenaltyOnServer(int pawnSlot, string displayName, bool endPreRollWindow)
        {
            if (!IsServer)
            {
                return;
            }

            int turns = jailPenaltyTurns < 1 ? 1 : jailPenaltyTurns;
            turnStateMachine.SendToJail(pawnSlot, turns);
            SyncParticipantNetState(pawnSlot);

            string playerName = string.IsNullOrWhiteSpace(displayName)
                ? turnStateMachine.GetParticipantName(pawnSlot)
                : displayName;
            _turnResolution.SetEconomyMessage(
                $"{playerName} was sent to Jail for {turns} {(turns == 1 ? "turn" : "turns")}.");

            bool canStillRoll = CurrentPhase == TurnPhase.AwaitingRoll || turnStateMachine.State.ExtraRollPending;

            // Prevent rolling after a pre-roll card or debug land sends the active player to GoToJail.
            if (endPreRollWindow && CurrentTurnIndex == pawnSlot && canStillRoll)
            {
                turnStateMachine.BeginWaitingForEndTurn();
                SetServerState(turnStateMachine.State);
            }

            ParticipantsChanged?.Invoke();
        }

        private void AdvanceTurnServer()
        {
            if (!IsInitialized || Registry.Count == 0) return;
            if (IsGameOver) return;

            int previousTurnIndex = turnStateMachine.State.TurnIndex;
            
            pendingPurchaseSpaceIndexNet.Value = -1;
            ClearActiveAuctionServer();
            pendingCardMoves.Clear();
            pendingCardSwaps.Clear();
            queuedPayments.Clear();
            pendingPaymentNet.Value = default;

            if (cardResolutionCoroutine != null)
            {
                StopCoroutine(cardResolutionCoroutine);
            }

            if (isResolvingCard || cardResolutionNet.Value)
            {
                EndCardResolution();
            }

            if (turnStateMachine.ParticipantCount == 0)
            {
                turnStateMachine.SetParticipants(Registry.BuildParticipants());
            }
            
            IReadOnlyList<TurnParticipant> skipped = turnStateMachine.AdvanceTurn();

            for (int i = 0; i < skipped.Count; i++)
            {
                SyncParticipantNetState(skipped[i].TurnIndex);
            }

            PlayerPawnNetworkSync activePawn = Registry.GetAtTurnIndex(turnStateMachine.State.TurnIndex);
            if (activePawn != null)
            {
                lastResolvedSpaceIndexNet.Value = activePawn.CurrentSpaceIndex;
            }
            
            SetServerState(turnStateMachine.State);

            if (skipped.Count > 0)
            {
                var names = new List<string>(skipped.Count);

                for (int i = 0; i < skipped.Count; i++)
                {
                    string name = skipped[i].DisplayName;
                    names.Add(string.IsNullOrWhiteSpace(name) ? $"Player {skipped[i].TurnIndex + 1}" : name);
                }

                _turnResolution.SetEconomyMessage(skipped.Count == 1
                    ? $"{names[0]} skips their turn."
                    : $"{string.Join(", ", names)} skip their turn.");
            }

            TryAutoReleaseFromJailOnServer(turnStateMachine.State.TurnIndex);
            HandleGamePhaseAdvanceServer(previousTurnIndex);
        }

        private void TryAutoReleaseFromJailOnServer(int pawnSlot)
        {
            if (!IsServer || _actionCardService == null || pawnSlot < 0)
            {
                return;
            }

            if (CurrentTurnIndex != pawnSlot || CurrentPhase != TurnPhase.InJail)
            {
                return;
            }

            if (!_actionCardService.TryRunPassiveTrigger(pawnSlot, passive => passive.TryEscapeJail(), out ActionCardDefinition used))
            {
                return;
            }

            turnStateMachine.ReleaseFromJail(pawnSlot);
            SyncParticipantNetState(pawnSlot);
            SetServerState(turnStateMachine.State);

            PlayerPawnNetworkSync pawn = Registry.FindBySlot(pawnSlot);
            string playerName = ResolvePawnName(pawn);
            _turnResolution.SetEconomyMessage($"{playerName}'s {used.DisplayName} got them out of Jail without bail.");
            ParticipantsChanged?.Invoke();
        }

        private void SetServerState(TurnState state)
        {
            if (state == null) return;

            currentTurnIndexNet.Value = state.TurnIndex;
            currentPhaseNet.Value     = (int)state.Phase;
            lastDiceRollNet.Value     = state.DiceRoll;
            lastDiceFirstNet.Value    = state.DiceFirst;
            lastDiceSecondNet.Value   = state.DiceSecond;
            extraRollPendingNet.Value = state.ExtraRollPending;
            activePlayerNameNet.Value = new FixedString64Bytes(
                TurnResolutionService.TruncateUtf8(state.ActivePlayerName, TurnResolutionService.MaxNameBytes));
            activeClientIdNet.Value   = state.ActiveClientId;
            initializedNet.Value      = state.IsInitialized;

            SyncLocalStateFromNetwork();
        }

        private void SyncLocalStateFromNetwork()
        {
            CurrentTurnIndex = currentTurnIndexNet.Value;
            CurrentPhase     = (TurnPhase)currentPhaseNet.Value;
            LastDiceRoll     = lastDiceRollNet.Value;
            LastDiceFirst    = lastDiceFirstNet.Value;
            LastDiceSecond   = lastDiceSecondNet.Value;
            ExtraRollPending = extraRollPendingNet.Value;
            ActivePlayerName = activePlayerNameNet.Value.ToString();
            ActiveClientId   = activeClientIdNet.Value;
            IsInitialized    = initializedNet.Value;
            turnStateMachine.SetState(new TurnState(
                CurrentTurnIndex,
                CurrentPhase,
                LastDiceRoll,
                ActivePlayerName,
                ActiveClientId,
                IsInitialized,
                LastDiceFirst,
                LastDiceSecond,
                ExtraRollPending));

            PublishTurnState();
        }

        private void HandleTurnIndexChanged(int _, int newValue)    { CurrentTurnIndex = newValue; PublishTurnState(); }
        private void HandlePhaseChanged(int _, int newValue)
        {
            CurrentPhase = (TurnPhase)newValue;
            PhaseChanged?.Invoke(CurrentPhase);

            // Server fires PawnMoved directly in ResolveAfterMoveRoutine; on
            // clients the landing is derived from the replicated phase change.
            if (CurrentPhase == TurnPhase.ResolvingSpace && !IsServer)
            {
                PlayerPawnNetworkSync activePawn = Registry.GetAtTurnIndex(CurrentTurnIndex);
                if (activePawn != null)
                {
                    PawnMoved?.Invoke(activePawn.Pawn, activePawn.CurrentSpaceIndex);
                }
            }
        }
        private void HandleDiceRollChanged(int _, int newValue)
        {
            LastDiceRoll = newValue;
            DiceRolled?.Invoke(LastDiceFirst, LastDiceSecond);
        }

        private void HandleDiceFaceChanged(int _, int newValue)
        {
            LastDiceFirst = lastDiceFirstNet.Value;
            LastDiceSecond = lastDiceSecondNet.Value;
            DiceRolled?.Invoke(LastDiceFirst, LastDiceSecond);
        }

        private void HandleExtraRollPendingChanged(bool _, bool newValue)
        {
            ExtraRollPending = newValue;
            PublishTurnState();
        }

        private void HandleActivePlayerChanged(FixedString64Bytes _, FixedString64Bytes newValue) { ActivePlayerName = newValue.ToString(); PublishTurnState(); }
        private void HandleActiveClientChanged(ulong _, ulong newValue) { ActiveClientId = newValue; PublishTurnState(); }
        private void HandleInitializedChanged(bool _, bool newValue)
        {
            IsInitialized = newValue;

            if (newValue && !IsServer)
            {
                RequestActionCardHandServerRpc();
            }
        }

        private void PublishTurnState()
        {
            string name = string.IsNullOrWhiteSpace(ActivePlayerName)
                ? turnStateMachine.GetParticipantName(CurrentTurnIndex)
                : ActivePlayerName;

            TurnChanged?.Invoke(CurrentTurnIndex, name);
            PhaseChanged?.Invoke(CurrentPhase);
        }

        private bool EnsureReadyForTurn()
        {
            if (coordinator == null || boardManager == null || pawnSpawner == null) return false;

            if (!IsInitialized)
            {
                LobbySnapshot snapshot = coordinator.CurrentLobbySnapshot;
                if (snapshot != null) InitializeFromLobbySnapshot(snapshot);
            }

            return Registry.Count > 0 && boardManager != null;
        }

        private void InitializeEconomyState()
        {
            if (!IsServer)
            {
                return;
            }

            int spaceCount = boardManager != null ? boardManager.SpaceCount : 0;
            var pawns = new List<PlayerPawnNetworkSync>();
            for (int i = 0; i < Registry.Count; i++)
            {
                pawns.Add(Registry.GetAtTurnIndex(i));
            }

            _turnResolution.InitializeEconomyState(pawns, spaceCount, startingBalance);
        }

        private void ResolveActionCardLanding(PlayerPawnNetworkSync pawn, BoardLandingResult result)
        {
            if (pawn == null || result == null || result.SpaceType != BoardSpaceType.ActionCard)
            {
                return;
            }

            ActionCardGrantResult grant = GrantActionCard(pawn.PawnSlot);
            string message = BuildActionCardMessage(pawn, grant);

            if (!string.IsNullOrEmpty(message))
            {
                _turnResolution.SetEconomyMessage(message);
            }
        }

        private static string BuildActionCardMessage(PlayerPawnNetworkSync pawn, ActionCardGrantResult grant)
        {
            string playerName = string.IsNullOrWhiteSpace(pawn.DisplayName)
                ? $"Player {pawn.PawnSlot + 1}"
                : pawn.DisplayName;
            string reshufflePrefix = grant.Reshuffled ? "Discard pile reshuffled. " : string.Empty;

            switch (grant.Outcome)
            {
                case ActionCardGrantOutcome.Added:
                    return $"{reshufflePrefix}{playerName} drew {grant.Card.Definition.DisplayName}.";

                case ActionCardGrantOutcome.HandFullDiscarded:
                    return $"{reshufflePrefix}{playerName}'s hand is full - {grant.Card.Definition.DisplayName} was discarded.";

                case ActionCardGrantOutcome.DeckEmpty:
                    return $"{reshufflePrefix}No action cards are available.";

                default:
                    return string.Empty;
            }
        }

        private void ResolveEventCardLanding(PlayerPawnNetworkSync pawn, BoardLandingResult result)
        {
            if (pawn == null || result == null || result.SpaceType != BoardSpaceType.EventCard)
            {
                return;
            }

            EventCardDrawResult draw = TriggerEventCard(pawn.PawnSlot);
            string message = BuildEventCardMessage(pawn, draw);

            if (!string.IsNullOrEmpty(message) && !IsGameOver)
            {
                _turnResolution.SetEconomyMessage(message);
            }
        }

        private static string BuildEventCardMessage(PlayerPawnNetworkSync pawn, EventCardDrawResult draw)
        {
            string reshufflePrefix = draw.Reshuffled ? "Discard pile reshuffled. " : string.Empty;

            if (draw.Outcome == EventCardOutcome.DeckEmpty)
            {
                return $"{reshufflePrefix}No event cards are available.";
            }

            string playerName = string.IsNullOrWhiteSpace(pawn.DisplayName)
                ? $"Player {pawn.PawnSlot + 1}"
                : pawn.DisplayName;
            string effect = draw.Messages.Count > 0 ? string.Join(" ", draw.Messages) : string.Empty;

            return $"{reshufflePrefix}{playerName} drew {draw.Card.Definition.DisplayName}. {effect}".Trim();
        }

        private void SendInitialActionCardHands()
        {
            if (!IsServer)
            {
                return;
            }
            for (int i = 0; i < Registry.Count; i++)
            {
                PlayerPawnNetworkSync pawn = Registry.GetAtTurnIndex(i);
                if (pawn == null)
                {
                    continue;
                }
                TurnParticipant participant = turnStateMachine.GetParticipant(pawn.PawnSlot);
                if (participant == null || participant.IsEliminated || !participant.IsConnected)
                {
                    continue;
                }
                IReadOnlyList<ActionCardHandEntry> entries = _actionCardService.GetHandEntries(pawn.PawnSlot);
                SendActionCardHandToClient(pawn.PawnSlot, entries, participant.ClientId);
                ApplyLocalActionCardHandIfOwned(pawn.PawnSlot, entries);
            }
        }

        private void HandleActionCardHandChanged(int pawnSlot, IReadOnlyList<ActionCardHandEntry> entries)
        {
            if (!IsServer)
            {
                return;
            }

            SyncPlayerActionCardHandToNet(pawnSlot, entries);

            TurnParticipant participant = turnStateMachine.GetParticipant(pawnSlot);
            
            if (participant != null && !participant.IsEliminated && participant.IsConnected)
            {
                SendActionCardHandToClient(pawnSlot, entries, participant.ClientId);
            }
            
            ApplyLocalActionCardHandIfOwned(pawnSlot, entries);
        }

        private void SendActionCardHandToClient(
            int pawnSlot,
            IReadOnlyList<ActionCardHandEntry> entries,
            ulong ownerClientId)
        {
            var payload = new ActionCardHandEntry[entries != null ? entries.Count : 0];

            for (int i = 0; i < payload.Length; i++)
            {
                payload[i] = entries[i];
            }

            SyncLocalActionCardHandClientRpc(payload, new ClientRpcParams
            {
                Send = new ClientRpcSendParams
                {
                    TargetClientIds = new[] { ownerClientId }
                }
            });
        }

        private void ApplyLocalActionCardHandIfOwned(int pawnSlot, IReadOnlyList<ActionCardHandEntry> entries)
        {
            if (pawnSlot != GetLocalPawnSlot())
            {
                return;
            }

            localActionCardHand.Clear();

            if (entries != null)
            {
                localActionCardHand.AddRange(entries);
            }

            ActionCardsChanged?.Invoke();
        }

        private void HandleActionCardPileStateChanged(CardPileState previousValue, CardPileState newValue)
        {
            ActionCardsChanged?.Invoke();
        }

        private void HandleEventCardPileStateChanged(CardPileState previousValue, CardPileState newValue)
        {
            EventCardsChanged?.Invoke();
        }

        private void HandleCardResolutionChanged(bool previousValue, bool newValue)
        {
            CardResolutionChanged?.Invoke();
        }

        private void HandlePendingPaymentChanged(PendingPaymentState previousValue, PendingPaymentState newValue)
        {
            PaymentsChanged?.Invoke();
        }

        // Payments stay pending until the payer confirms, so reactions (future cards)
        // can happen first.
        private void QueuePendingPayment(int payerPawnSlot, int recipientPawnSlot, int amount, string reason)
        {
            if (!IsServer || amount <= 0 || payerPawnSlot < 0)
            {
                return;
            }

            bool nobodyCanSettle = IsParticipantEliminated(payerPawnSlot) ||
                                   (recipientPawnSlot >= 0 && IsParticipantEliminated(recipientPawnSlot));

            if (nobodyCanSettle)
            {
                return;
            }

            var payment = new PendingPaymentState(payerPawnSlot, recipientPawnSlot, amount, reason);
            queuedPayments.Add(payment);

            if (!pendingPaymentNet.Value.HasPayment)
            {
                PromoteNextPayment();
            }
        }

        private void PromoteNextPayment()
        {
            if (queuedPayments.Count == 0)
            {
                pendingPaymentNet.Value = default;
                return;
            }

            PendingPaymentState next = queuedPayments[0];
            queuedPayments.RemoveAt(0);
            pendingPaymentNet.Value = next;
            HandlePaymentPromotedServer(next);
        }

        private void HandlePayPendingPaymentServer(ulong senderClientId)
        {
            if (!IsServer)
            {
                return;
            }

            PendingPaymentState payment = pendingPaymentNet.Value;

            if (!payment.HasPayment)
            {
                return;
            }

            int payerSlot = GetPawnSlotForClient(senderClientId);

            if (payerSlot != payment.PayerPawnSlot)
            {
                return;
            }

            if (_economyService.GetBalance(payerSlot) < payment.Amount)
            {
                TryBankruptInsolventPayerServer(payment);
                return;
            }

            SettlePendingPaymentServer(payment);
        }

        private void SettlePendingPaymentServer(PendingPaymentState payment, string messageOverride = "")
        {
            int payerSlot = payment.PayerPawnSlot;
            _economyService.DeductBalance(payerSlot, payment.Amount);

            if (payment.RecipientPawnSlot >= 0)
            {
                _economyService.AddBalance(payment.RecipientPawnSlot, payment.Amount);
            }

            PlayerEconomyState payer = _economyService.GetPlayerState(payerSlot);
            string payerName = string.IsNullOrWhiteSpace(payer.DisplayName.ToString())
                ? $"Player {payerSlot + 1}"
                : payer.DisplayName.ToString();

            string message = payment.RecipientPawnSlot >= 0
                ? $"{payerName} paid {payment.Amount} to {RecipientName(payment.RecipientPawnSlot)}. {payment.Reason}"
                : $"{payerName} paid {payment.Amount}. {payment.Reason}";
            _turnResolution.SetEconomyMessage(string.IsNullOrEmpty(messageOverride) ? message : messageOverride);
            EconomyChanged?.Invoke();
            PromoteNextPayment();
        }

        private string RecipientName(int pawnSlot)
        {
            PlayerEconomyState recipient = _economyService.GetPlayerState(pawnSlot);
            return string.IsNullOrWhiteSpace(recipient.DisplayName.ToString())
                ? $"Player {pawnSlot + 1}"
                : recipient.DisplayName.ToString();
        }

        private void HandleBuyPropertyOnServer(ulong senderClientId)
        {
            if (!EnsureReadyForTurn()) return;
            if (isResolvingCard || IsGameOver || HasActiveAuction || HasPendingPayment) return;
            if (CurrentPhase != TurnPhase.WaitingForEndTurn && CurrentPhase != TurnPhase.AwaitingRoll) return;
            if (!turnStateMachine.IsAuthorizedTurnRequest(senderClientId)) return;

            int spaceIndex = pendingPurchaseSpaceIndexNet.Value;
            if (spaceIndex < 0) return;

            PlayerPawnNetworkSync pawn = Registry.GetAtTurnIndex(CurrentTurnIndex);
            if (pawn == null) return;

            _turnResolution.TryBuyProperty(spaceIndex, pawn, boardManager);
        }

        private void HandleBuildHouseOnServer(ulong senderClientId, int spaceIndex)
        {
            if (!CanManageBuildingsOnServer(senderClientId)) return;

            PlayerPawnNetworkSync pawn = Registry.GetAtTurnIndex(CurrentTurnIndex);
            if (pawn == null) return;

            BuildingService.TryBuild(spaceIndex, pawn, out string message);

            if (!string.IsNullOrEmpty(message))
            {
                _turnResolution.SetEconomyMessage(message);
            }
        }

        private void HandleSellHouseOnServer(ulong senderClientId, int spaceIndex)
        {
            if (!EnsureReadyForTurn()) return;
            if (isResolvingCard || IsGameOver) return;

            int pawnSlot = GetPawnSlotForClient(senderClientId);
            bool isPendingPayer = HasPendingPayment && PendingPayment.PayerPawnSlot == pawnSlot;

            if (!isPendingPayer && !CanManageBuildingsOnServer(senderClientId)) return;

            PlayerPawnNetworkSync pawn = Registry.FindBySlot(pawnSlot);
            if (pawn == null) return;

            BuildingService.TrySell(spaceIndex, pawn, out string message);

            if (!string.IsNullOrEmpty(message))
            {
                _turnResolution.SetEconomyMessage(message);
            }

            AfterLiquidationSaleServer(pawnSlot);
        }

        private bool CanManageBuildingsOnServer(ulong senderClientId)
        {
            if (!EnsureReadyForTurn()) return false;
            if (isResolvingCard || HasPendingPayment || IsGameOver || HasActiveAuction) return false;
            if (CurrentPhase != TurnPhase.AwaitingRoll && CurrentPhase != TurnPhase.WaitingForEndTurn) return false;

            return turnStateMachine.IsAuthorizedTurnRequest(senderClientId);
        }
        
        private int GetPawnSlotForClient(ulong clientId)
        {
            if (IsServer && turnStateMachine.ParticipantCount > 0)
            {
                TurnParticipant connected = turnStateMachine.FindConnectedSpectatorOrParticipantByClientId(clientId);
                return connected != null ? connected.TurnIndex : -1;
            }

            if (TryGetSlotFromParticipantStatesNet(clientId, out int netSlot))
            {
                return netSlot;
            }

            IReadOnlyList<TurnParticipant> participants = Registry.BuildParticipants();

            for (int i = 0; i < participants.Count; i++)
            {
                if (participants[i].ClientId == clientId)
                {
                    return participants[i].TurnIndex;
                }
            }

            return -1;
        }
        
        private void HandleEconomyChanged(NetworkListEvent<PlayerEconomyState> changeEvent)
        {
            EconomyChanged?.Invoke();
        }

        private void HandlePropertyOwnershipChanged(NetworkListEvent<PropertyOwnershipState> changeEvent)
        {
            ApplyPropertyOwnersToBoard();
            EconomyChanged?.Invoke();
        }

        private void HandlePendingPurchaseChanged(int previousValue, int newValue)
        {
            EconomyChanged?.Invoke();
        }
        
        private void HandleLastResolvedSpaceChanged(int previousValue, int newValue)
        {
            EconomyChanged?.Invoke();
        }
        
        private void HandleLastEconomyMessageChanged(FixedString128Bytes previousValue, FixedString128Bytes newValue)
        {
            EconomyChanged?.Invoke();
        }

        private void ApplyPropertyOwnersToBoard()
        {
            if (boardManager == null)
            {
                return;
            }

            for (int i = 0; i < propertyOwnershipNet.Count; i++)
            {
                PropertyOwnershipState owner = propertyOwnershipNet[i];
                boardManager.SetSpaceOwner(owner.SpaceIndex, owner.OwnerPlayerId.ToString(), owner.OwnerPawnSlot);
                boardManager.SetSpaceBuildings(owner.SpaceIndex, owner.HousesBuilt);
            }
        }
        
        private PropertyBuildingService BuildingService =>
            _propertyBuildingService ??= new PropertyBuildingService(
                _economyService,
                boardManager,
                HousesPerLapLimit,
                sanitizedRentMultipliers);

        private GameSessionPawnRegistry Registry
        {
            get
            {
                if (pawnRegistry == null) pawnRegistry = new GameSessionPawnRegistry(pawnSpawner);
                return pawnRegistry;
            }
        }
    }
}
