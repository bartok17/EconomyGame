using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EconomyGame.Bots;
using Unity.Netcode;
using Unity.Services.Core;
using Unity.Services.Lobbies;
using Unity.Services.Lobbies.Models;
using UnityEngine;

namespace EconomyGame.Multiplayer
{
    public sealed class MultiplayerFlowCoordinator : MonoBehaviour
    {
        public static MultiplayerFlowCoordinator Instance { get; private set; }
        
        private const string RelayConnectionType = "dtls";
        private const int DefaultMaxPlayers = 4;
        private const float RelayJoinCodeTimeoutSeconds = 30f;
        
        private const string LastActiveLobbyCodePrefKey = "LastActiveLobbyCode";

        private readonly MultiplayerStatusStateMachine _statusStateMachine = new MultiplayerStatusStateMachine();

        private IAuthClient _authClient;
        private ILobbyClient _lobbyClient;
        private IRelayClient _relayClient;
        private IRelayTransportService _relayTransportService;
        private IAutomaticLoginService _automaticLogin;

        private CancellationTokenSource _waitRelayCts;
        private NetworkManager _networkManager;
        private Action<MultiplayerStatus> _statusChangedForwarder;

        private string _currentLobbyHostPlayerId;
        private bool _networkStartRequested;
        private bool _isChangingBots;

        public MultiplayerStatus Status => _statusStateMachine.Status;
        public MultiplayerError LastError => _statusStateMachine.LastError;

        public string LocalPlayerId => _authClient != null ? _authClient.PlayerId : string.Empty;
        public string LocalDisplayName => _authClient != null ? _authClient.DisplayName : string.Empty;
        
        public bool IsLocalPlayerHost =>
            !string.IsNullOrWhiteSpace(_currentLobbyHostPlayerId) && _currentLobbyHostPlayerId == LocalPlayerId;
        
        public LobbySnapshot CurrentLobbySnapshot { get; private set; }
        
        public string LastActiveLobbyCode
        {
            get => PlayerPrefs.GetString(LastActiveLobbyCodePrefKey, string.Empty);
            private set
            {
                if (string.IsNullOrWhiteSpace(value))
                {
                    PlayerPrefs.DeleteKey(LastActiveLobbyCodePrefKey);
                }
                else
                {
                    PlayerPrefs.SetString(LastActiveLobbyCodePrefKey, value);
                }

                PlayerPrefs.Save();
            }
        }

        public IReadOnlyList<RememberedAccount> RememberedAccounts =>
            _automaticLogin != null ? _automaticLogin.Accounts : Array.Empty<RememberedAccount>();

        public event Action<MultiplayerStatus> StatusChanged;
        public event Action<IReadOnlyList<RememberedAccount>> RememberedAccountsChanged;
        public event Action<string, string> SignedIn;
        public event Action<IReadOnlyList<LobbySummary>> LobbyListUpdated;
        public event Action<LobbySnapshot> LobbyJoined;
        public event Action LobbyLeft;
        public event Action<RelayConnectionSummary> RelayReady;
        public event Action<MultiplayerRole> NetworkStarted;
        public event Action<MultiplayerRole> ReadyToEnterGame;
        public event Action<MultiplayerError> ErrorOccurred;

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
            }

            _statusChangedForwarder = status => StatusChanged?.Invoke(status);
            _statusStateMachine.StatusChanged += _statusChangedForwarder;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            if (_statusChangedForwarder != null)
            {
                _statusStateMachine.StatusChanged -= _statusChangedForwarder;
            }
        }

        public void InjectDependencies(
            IAuthClient authClient,
            ILobbyClient lobbyClient,
            IRelayClient relayClient,
            IRelayTransportService relayTransportService,
            IAutomaticLoginService automaticLogin)
        {
            _authClient = authClient ?? throw new ArgumentNullException(nameof(authClient));
            _lobbyClient = lobbyClient ?? throw new ArgumentNullException(nameof(lobbyClient));
            _relayClient = relayClient ?? throw new ArgumentNullException(nameof(relayClient));
            _relayTransportService = relayTransportService ?? throw new ArgumentNullException(nameof(relayTransportService));
            _automaticLogin = automaticLogin ?? throw new ArgumentNullException(nameof(automaticLogin));

            _automaticLogin.AccountsChanged -= HandleRememberedAccountsChanged;
            _automaticLogin.AccountsChanged += HandleRememberedAccountsChanged;
        }

        public async Task InitializeAsync()
        {
            _statusStateMachine.ClearLastError();
            
            if (UnityServices.State == ServicesInitializationState.Initialized)
            {
                _networkStartRequested = false;
                _lobbyClient?.StopLoops();
                _statusStateMachine.TransitionTo(_authClient != null && _authClient.IsSignedIn
                    ? MultiplayerStatus.SignedIn
                    : MultiplayerStatus.SignedOut);
                HookLobbyEvents();
                _automaticLogin?.Load();
                RememberedAccountsChanged?.Invoke(_automaticLogin != null ? _automaticLogin.Accounts : Array.Empty<RememberedAccount>());
                return;
            }

            if (Status != MultiplayerStatus.Idle)
            {
                return;
            }

            _statusStateMachine.TransitionTo(MultiplayerStatus.Initializing);

            try
            {
                await UnityServices.InitializeAsync();
                _statusStateMachine.TransitionTo(_authClient.IsSignedIn ? MultiplayerStatus.SignedIn : MultiplayerStatus.SignedOut);
                HookLobbyEvents();
                _automaticLogin.Load();
                RememberedAccountsChanged?.Invoke(_automaticLogin.Accounts);
            }
            catch (Exception ex)
            {
                RaiseError("init_failed", "Unity Services initialization failed.", ex);
            }
        }

        public async Task SignUpAsync(string username, string password, string displayName, bool remember = false)
        {
            var validationError = InputValidator.ValidateSignUp(username, password);
            if (validationError != null)
            {
                RaiseError(validationError.Code, validationError.Message, null);
                return;
            }

            _statusStateMachine.BeginWorkflowStep(MultiplayerStatus.SigningIn);

            try
            {
                // Isolate the cached session token per account before signing in.
                _authClient.SetProfile(AccountProfile.FromUsername(username));
                await _authClient.SignUpAsync(username, password, displayName);
                _statusStateMachine.TransitionTo(MultiplayerStatus.SignedIn);
                SignedIn?.Invoke(_authClient.PlayerId, _authClient.DisplayName);

                if (remember)
                {
                    _automaticLogin.RecordSuccessfulSignIn(username, _authClient.DisplayName);
                }
            }
            catch (Exception ex)
            {
                RaiseError("signup_failed", LobbySnapshotMapper.BuildAuthErrorMessage(ex, isSignUp: true), ex);
            }
        }

        public async Task SignInAsync(string username, string password, bool remember = false)
        {
            var validationError = InputValidator.ValidateSignIn(username, password);
            if (validationError != null)
            {
                RaiseError(validationError.Code, validationError.Message, null);
                return;
            }

            _statusStateMachine.BeginWorkflowStep(MultiplayerStatus.SigningIn);

            try
            {
                // Isolate the cached session token per account before signing in.
                _authClient.SetProfile(AccountProfile.FromUsername(username));
                await _authClient.SignInAsync(username, password);
                _statusStateMachine.TransitionTo(MultiplayerStatus.SignedIn);
                SignedIn?.Invoke(_authClient.PlayerId, _authClient.DisplayName);

                if (remember)
                {
                    _automaticLogin.RecordSuccessfulSignIn(username, _authClient.DisplayName);
                }
            }
            catch (Exception ex)
            {
                RaiseError("signin_failed", LobbySnapshotMapper.BuildAuthErrorMessage(ex, isSignUp: false), ex);
            }
        }

        public async Task SetDisplayNameAsync(string displayName)
        {
            _statusStateMachine.ClearLastError();

            try
            {
                await _authClient.SetDisplayNameAsync(displayName);
                if (_lobbyClient.CurrentLobby != null)
                {
                    await UpdatePlayerDataAsync(displayName);
                }
            }
            catch (Exception ex)
            {
                RaiseError("display_name_failed", "Failed to update display name.", ex);
            }
        }

        public void SignOut()
        {
            _statusStateMachine.ClearLastError();
            _authClient.SignOut();
            _statusStateMachine.TransitionTo(MultiplayerStatus.SignedOut);
        }

        public async Task TrySignInRememberedAsync(string accountId)
        {
            _statusStateMachine.ClearLastError();

            if (Status == MultiplayerStatus.SigningIn)
            {
                // Already busy; the UI also disables Use buttons while signing in.
                return;
            }

            if (Status != MultiplayerStatus.SignedOut)
            {
                RaiseError("remembered_wrong_state", "Cannot use a remembered account right now.", null);
                return;
            }

            var account = _automaticLogin.Accounts.FirstOrDefault(a => a.id == accountId);
            if (account == null)
            {
                RaiseError("remembered_account_missing", "This remembered account no longer exists.", null);
                return;
            }

            _statusStateMachine.BeginWorkflowStep(MultiplayerStatus.SigningIn);

            try
            {
                if (!_authClient.HasCachedSession(account.id))
                {
                    RaiseError("remembered_no_session",
                        $"No saved session for \"{account.username}\". Log in with your password again.", null);
                    return;
                }

                var restored = await _authClient.TryRestoreSessionAsync(account.id);
                if (!restored)
                {
                    RaiseError("remembered_restore_failed",
                        $"Could not restore the session for \"{account.username}\". It may have expired — log in with your password again.", null);
                    return;
                }

                _automaticLogin.Touch(account.id);
                _statusStateMachine.TransitionTo(MultiplayerStatus.SignedIn);
                SignedIn?.Invoke(_authClient.PlayerId, _authClient.DisplayName);
            }
            catch (Exception ex)
            {
                RaiseError("remembered_restore_failed", "Could not restore the saved session. Log in with your password again.", ex);
            }
        }

        public void ForgetRememberedAccount(string accountId)
        {
            _statusStateMachine.ClearLastError();

            if (Status != MultiplayerStatus.SignedOut)
            {
                RaiseError("forget_wrong_state", "Cannot forget an account right now.", null);
                return;
            }

            if (string.IsNullOrWhiteSpace(accountId))
            {
                RaiseError("forget_invalid_account", "Invalid remembered account.", null);
                return;
            }

            _automaticLogin.Forget(accountId);
        }

        private void HandleRememberedAccountsChanged(IReadOnlyList<RememberedAccount> accounts)
        {
            RememberedAccountsChanged?.Invoke(accounts);
        }

        public async Task QueryLobbiesAsync(int maxResults = 25)
        {
            _statusStateMachine.BeginWorkflowStep(MultiplayerStatus.LobbyQuerying);

            try
            {
                var lobbies = await _lobbyClient.QueryLobbiesAsync(maxResults);
                LobbyListUpdated?.Invoke(lobbies.Select(LobbySnapshotMapper.ToSummary).ToList());
                _statusStateMachine.TransitionTo(MultiplayerStatus.SignedIn);
            }
            catch (Exception ex)
            {
                RaiseError("lobby_query_failed", "Lobby query failed.", ex);
            }
        }
        
        public void ClearLastActiveLobbyCode()
        {
            LastActiveLobbyCode = string.Empty;
        }

        public async Task CreateLobbyAsHostAsync(string lobbyName, int maxPlayers = DefaultMaxPlayers, bool isPrivate = false)
        {
            _statusStateMachine.BeginWorkflowStep(MultiplayerStatus.LobbyJoining);
            try
            {
                var lobby = await _lobbyClient.CreateLobbyAsync(lobbyName, maxPlayers, isPrivate, _authClient.DisplayName);
                _currentLobbyHostPlayerId = lobby.HostId;
                CurrentLobbySnapshot = LobbySnapshotMapper.ToSnapshot(lobby);
                if (!string.IsNullOrWhiteSpace(CurrentLobbySnapshot.LobbyCode))
                {
                    LastActiveLobbyCode = CurrentLobbySnapshot.LobbyCode;
                }
                _lobbyClient.StartHeartbeatLoop();
                _lobbyClient.StartPollingLoop();
                _statusStateMachine.TransitionTo(MultiplayerStatus.LobbyJoined);
                LobbyJoined?.Invoke(CurrentLobbySnapshot);
            }
            catch (Exception ex)
            {
                RaiseError("lobby_create_failed", "Lobby creation failed.", ex);
            }
        }

        public async Task JoinLobbyByCodeAsync(string lobbyCode)
        {
            _statusStateMachine.BeginWorkflowStep(MultiplayerStatus.LobbyJoining);
            try
            {
                var lobby = await _lobbyClient.JoinLobbyByCodeAsync(lobbyCode, _authClient.DisplayName);
                _currentLobbyHostPlayerId = lobby.HostId;
                CurrentLobbySnapshot = LobbySnapshotMapper.ToSnapshot(lobby);
                if (!string.IsNullOrWhiteSpace(CurrentLobbySnapshot.LobbyCode))
                {
                    LastActiveLobbyCode = CurrentLobbySnapshot.LobbyCode;
                }
                _lobbyClient.StartPollingLoop();
                _statusStateMachine.TransitionTo(MultiplayerStatus.LobbyJoined);
                LobbyJoined?.Invoke(CurrentLobbySnapshot);
                if (!IsLocalPlayerHost && LobbySnapshotMapper.IsGameStarted(CurrentLobbySnapshot) && !_networkStartRequested)
                {
                    _ = StartClientFromCurrentLobbyAsync();
                }
            }
            catch (Exception ex)
            {
                RaiseError("lobby_join_failed", "Lobby join failed.", ex);
            }
        }

        public async Task JoinLobbyByIdAsync(string lobbyId)
        {
            _statusStateMachine.BeginWorkflowStep(MultiplayerStatus.LobbyJoining);
            try
            {
                var lobby = await _lobbyClient.JoinLobbyByIdAsync(lobbyId, _authClient.DisplayName);
                _currentLobbyHostPlayerId = lobby.HostId;
                CurrentLobbySnapshot = LobbySnapshotMapper.ToSnapshot(lobby);
                if (!string.IsNullOrWhiteSpace(CurrentLobbySnapshot.LobbyCode))
                {
                    LastActiveLobbyCode = CurrentLobbySnapshot.LobbyCode;
                }
                _lobbyClient.StartPollingLoop();
                _statusStateMachine.TransitionTo(MultiplayerStatus.LobbyJoined);
                LobbyJoined?.Invoke(CurrentLobbySnapshot);
                if (!IsLocalPlayerHost && LobbySnapshotMapper.IsGameStarted(CurrentLobbySnapshot) && !_networkStartRequested)
                {
                    _ = StartClientFromCurrentLobbyAsync();
                }
            }
            catch (Exception ex)
            {
                RaiseError("lobby_join_failed", "Lobby join failed.", ex);
            }
        }

        public async Task LeaveLobbyAsync()
        {
            _statusStateMachine.ClearLastError();
            _networkStartRequested = false;
            ClearLastActiveLobbyCode();
            try
            {
                _waitRelayCts?.Cancel();
                _lobbyClient?.StopLoops();
                if (_lobbyClient != null && _authClient != null && !string.IsNullOrWhiteSpace(_authClient.PlayerId))
                {
                    await _lobbyClient.LeaveLobbyAsync(_authClient.PlayerId);
                }
            }
            catch (Exception ex)
            {
                RaiseError("lobby_leave_failed", "Lobby leave failed.", ex);
            }
            finally
            {
                CurrentLobbySnapshot = null;
                _currentLobbyHostPlayerId = null;
                _statusStateMachine.TransitionTo(_authClient != null && _authClient.IsSignedIn
                    ? MultiplayerStatus.SignedIn
                    : MultiplayerStatus.SignedOut);
            }
        }

        public async Task StartHostFlowAsync(string lobbyName, int maxPlayers = DefaultMaxPlayers, bool isPrivate = false)
        {
            await CreateLobbyAsHostAsync(lobbyName, maxPlayers, isPrivate);
        }

        public async Task StartClientFlowAsync(string lobbyCode)
        {
            await JoinLobbyByCodeAsync(lobbyCode);
        }

        public async Task StartGameAsHostAsync()
        {
            _statusStateMachine.ClearLastError();
            
            if (_lobbyClient.CurrentLobby == null || CurrentLobbySnapshot == null)
            {
                RaiseError("start_game_no_lobby", "Cannot start game because no lobby is active.", null);
                return;
            }

            if (!IsLocalPlayerHost)
            {
                RaiseError("start_game_not_host", "Only the lobby host can start the game.", null);
                return;
            }
            
            if (CurrentLobbySnapshot.PlayerCount < 2)
            {
                RaiseError("start_game_not_enough_players", "At least 2 players are required to start.", null);
                return;
            }

            if (_networkStartRequested)
            {
                return;
            }

            _networkStartRequested = true;

            try
            {
                _statusStateMachine.TransitionTo(MultiplayerStatus.RelayAllocating);
                Debug.Log("[MultiplayerFlow] Allocating relay for game start.");

                var summary = await _relayTransportService.CreateAndConfigureHostAsync(
                    CurrentLobbySnapshot.MaxPlayers - 1, RelayConnectionType);

                Debug.Log($"[MultiplayerFlow] Host relay created. code={summary.JoinCode}");

                await PublishGameStartDataAsync(summary.JoinCode);
                Debug.Log("[MultiplayerFlow] Game start data published to lobby.");

                _statusStateMachine.TransitionTo(MultiplayerStatus.NetworkStarting);
                _networkManager.StartHost();

                RelayReady?.Invoke(summary);
                _statusStateMachine.TransitionTo(MultiplayerStatus.NetworkStarted);
                NetworkStarted?.Invoke(MultiplayerRole.Host);
                ReadyToEnterGame?.Invoke(MultiplayerRole.Host);
            }
            catch (Exception ex)
            {
                _networkStartRequested = false;
                RaiseError("start_game_failed", $"Start game failed: {ex.Message}", ex);
            }
        }

        private async Task StartClientFromCurrentLobbyAsync()
        {
            if (CurrentLobbySnapshot == null || string.IsNullOrWhiteSpace(CurrentLobbySnapshot.RelayJoinCode))
            {
                return;
            }
            
            _networkStartRequested = true;

            try
            {
                Debug.Log($"[MultiplayerFlow] Starting client from current lobby.");

                var joinCode = await WaitForRelayJoinCodeAsync(TimeSpan.FromSeconds(RelayJoinCodeTimeoutSeconds));
                Debug.Log($"[MultiplayerFlow] Relay join code received. length={joinCode?.Length ?? 0}");

                _statusStateMachine.TransitionTo(MultiplayerStatus.RelayJoining);
                
                var summary = await _relayTransportService.JoinAndConfigureClientAsync(joinCode, RelayConnectionType);
                Debug.Log($"[MultiplayerFlow] Relay allocation joined. region={summary.Region}");

                _statusStateMachine.TransitionTo(MultiplayerStatus.NetworkStarting);
                Debug.Log("[MultiplayerFlow] Starting NetworkManager client.");
                _networkManager.StartClient();

                RelayReady?.Invoke(summary);
                _statusStateMachine.TransitionTo(MultiplayerStatus.NetworkStarted);
                NetworkStarted?.Invoke(MultiplayerRole.Client);
                ReadyToEnterGame?.Invoke(MultiplayerRole.Client);
                Debug.Log("[MultiplayerFlow] Client relay/network startup completed.");
            }
            catch (Exception ex)
            {
                _networkStartRequested = false;
                RaiseError("client_start_failed", $"Client start failed: {ex.Message}", ex);
            }
        }

        public Task AddBotAsync()
        {
            return ChangeBotsAsync(bots => bots.Add(BotRoster.NextName(bots)));
        }

        public Task RemoveBotAsync(string botName)
        {
            return ChangeBotsAsync(bots => bots.Remove(botName));
        }

        private async Task ChangeBotsAsync(Action<List<string>> change)
        {
            LobbySnapshot lobby = CurrentLobbySnapshot;

            if (lobby == null || !IsLocalPlayerHost || _networkStartRequested || _isChangingBots)
            {
                return;
            }

            List<string> bots = lobby.PlayerDisplayNames.Skip(lobby.HumanCount).ToList();
            change(bots);

            if (lobby.HumanCount + bots.Count > lobby.MaxPlayers)
            {
                return;
            }

            _isChangingBots = true;

            try
            {
                await _lobbyClient.UpdateLobbyDataAsync(new Dictionary<string, DataObject>
                {
                    {
                        MultiplayerKeys.LobbyDataBotsKey,
                        new DataObject(DataObject.VisibilityOptions.Public, BotRoster.Format(bots))
                    }
                });
            }
            catch (Exception ex)
            {
                RaiseError("lobby_bots_failed", "Could not change the bots.", ex);
            }
            finally
            {
                _isChangingBots = false;
            }
        }

        private async Task PublishGameStartDataAsync(string joinCode)
        {
            await _lobbyClient.RefreshCurrentLobbyAsync();

            var data = new Dictionary<string, DataObject>
            {
                {
                    MultiplayerKeys.LobbyDataRelayJoinCodeKey,
                    new DataObject(DataObject.VisibilityOptions.Public, joinCode)
                },
                {
                    MultiplayerKeys.LobbyDataGameStartedKey,
                    new DataObject(DataObject.VisibilityOptions.Public, "true")
                }
            };

            await _lobbyClient.UpdateLobbyDataAsync(data);
        }

        public void AssignNetworkManager(NetworkManager manager)
        {
            _networkManager = manager;
            _relayTransportService.BindNetworkManager(manager);
        }

        private void HookLobbyEvents()
        {
            _lobbyClient.LobbyUpdated -= HandleLobbyUpdated;
            _lobbyClient.LobbyLeft -= HandleLobbyLeft;
            _lobbyClient.LobbyUpdated += HandleLobbyUpdated;
            _lobbyClient.LobbyLeft += HandleLobbyLeft;
        }

        private void HandleLobbyUpdated(Lobby lobby)
        {
            _currentLobbyHostPlayerId = lobby.HostId;
            CurrentLobbySnapshot = LobbySnapshotMapper.ToSnapshot(lobby);
            if (!string.IsNullOrWhiteSpace(CurrentLobbySnapshot.LobbyCode))
            {
                LastActiveLobbyCode = CurrentLobbySnapshot.LobbyCode;
            }
            Debug.Log($"[MultiplayerFlow] Lobby updated: name={CurrentLobbySnapshot.Name}, players={CurrentLobbySnapshot.PlayerCount}/{CurrentLobbySnapshot.MaxPlayers}, relayCode={(string.IsNullOrWhiteSpace(CurrentLobbySnapshot.RelayJoinCode) ? "missing" : "present")}");
            LobbyJoined?.Invoke(CurrentLobbySnapshot);

            if (!IsLocalPlayerHost && LobbySnapshotMapper.IsGameStarted(CurrentLobbySnapshot) && !_networkStartRequested)
            {
                _ = StartClientFromCurrentLobbyAsync();
            }
        }

        private void HandleLobbyLeft()
        {
            CurrentLobbySnapshot = null;
            LobbyLeft?.Invoke();
        }

        private async Task UpdatePlayerDataAsync(string displayName)
        {
            var data = new Dictionary<string, PlayerDataObject>
            {
                {
                    MultiplayerKeys.PlayerDataDisplayNameKey,
                    new PlayerDataObject(PlayerDataObject.VisibilityOptions.Member, displayName)
                }
            };

            await Unity.Services.Lobbies.LobbyService.Instance.UpdatePlayerAsync(
                _lobbyClient.CurrentLobby.Id,
                _authClient.PlayerId,
                new UpdatePlayerOptions { Data = data });
        }

        private async Task<string> WaitForRelayJoinCodeAsync(TimeSpan timeout)
        {
            _waitRelayCts?.Cancel();
            _waitRelayCts = new CancellationTokenSource(timeout);
            var waitStart = Time.time;

            while (!_waitRelayCts.IsCancellationRequested)
            {
                var joinCode = CurrentLobbySnapshot?.RelayJoinCode;
                if (!string.IsNullOrWhiteSpace(joinCode))
                {
                    return joinCode;
                }

                Debug.Log($"[MultiplayerFlow] Relay join code not ready yet after {Time.time - waitStart:0.0}s. Current lobby snapshot present={CurrentLobbySnapshot != null}");

                await Task.Delay(250, _waitRelayCts.Token);
            }

            throw new TimeoutException("Relay join code was not set in time.");
        }

        private void RaiseError(string code, string message, Exception exception)
        {
            _statusStateMachine.RaiseError(code, message, exception);
            ErrorOccurred?.Invoke(_statusStateMachine.LastError);
        }
    }
}
