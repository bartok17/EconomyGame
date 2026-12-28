using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace EconomyGame.Multiplayer.UI
{
    public sealed class MultiplayerUiCommands : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private MultiplayerFlowCoordinator coordinator;

        [Header("Form State (set via UI events)")]
        [SerializeField] private string username;
        [SerializeField] private string password;
        [SerializeField] private string displayName;
        [SerializeField] private bool remember = true;
        [SerializeField] private string lobbyName;
        [SerializeField] private string lobbyCode;
        [SerializeField] private int maxPlayers = 4;
        [SerializeField] private bool isPrivate;

        [Header("Optional UX")]
        [SerializeField] private bool autoInitializeOnEnable = true;
        [SerializeField] private GameObject busyRoot;
        [SerializeField] private List<Selectable> disableWhileBusy = new List<Selectable>();

        private static readonly HashSet<MultiplayerStatus> BusyStatuses = new()
        {
            MultiplayerStatus.Initializing,
            MultiplayerStatus.SigningIn,
            MultiplayerStatus.LobbyQuerying,
            MultiplayerStatus.LobbyJoining,
            MultiplayerStatus.RelayAllocating,
            MultiplayerStatus.RelayJoining,
            MultiplayerStatus.NetworkStarting
        };
        
        private void Awake()
        {
            if (MultiplayerFlowCoordinator.Instance != null)
            {
                coordinator = MultiplayerFlowCoordinator.Instance;
            }
            else if (coordinator == null)
            {
                coordinator = FindAnyObjectByType<MultiplayerFlowCoordinator>();
            }
        }

        private void OnEnable()
        {
            if (MultiplayerFlowCoordinator.Instance != null)
            {
                coordinator = MultiplayerFlowCoordinator.Instance;
            }
            
            if (coordinator == null)
            {
                Debug.LogError("[MultiplayerUiCommands] MultiplayerFlowCoordinator not assigned. Wire it in the inspector.");
                enabled = false;
                return;
            }

            coordinator.StatusChanged += HandleStatusChanged;
            HandleStatusChanged(coordinator.Status);

            if (autoInitializeOnEnable)
            {
                Initialize();
            }
        }

        private void OnDisable()
        {
            if (coordinator != null)
            {
                coordinator.StatusChanged -= HandleStatusChanged;
            }
        }

        public void SetUsername(string value) => username = value;
        public void SetPassword(string value) => password = value;
        public void SetDisplayName(string value) => displayName = value;
        public void SetRemember(bool value) => remember = value;
        public bool Remember => remember;
        public void SetLobbyName(string value) => lobbyName = value;
        public void SetLobbyCode(string value) => lobbyCode = value;

        public void SetMaxPlayers(string value)
        {
            if (int.TryParse(value, out var parsed))
            {
                maxPlayers = Mathf.Clamp(parsed, 2, 16);
            }
        }

        public void SetMaxPlayers(int value)
        {
            maxPlayers = Mathf.Clamp(value, 2, 16);
        }

        public void SetIsPrivate(bool value) => isPrivate = value;

        public void Initialize() => Run(coordinator.InitializeAsync);

        public void SignIn() => Run(() => coordinator.SignInAsync(username, password, remember));

        public void SignUp() => Run(() => coordinator.SignUpAsync(username, password, displayName, remember));

        public void SetName() => Run(() => coordinator.SetDisplayNameAsync(displayName));

        public void SignOut() => coordinator.SignOut();

        public void RefreshLobbies() => Run(() => coordinator.QueryLobbiesAsync());

        public void Host()
        {
            Run(() => coordinator.CreateLobbyAsHostAsync(lobbyName, maxPlayers, isPrivate));
        }

        public void Join()
        {
            Run(() => coordinator.JoinLobbyByCodeAsync(lobbyCode));
        }

        public void StartGame()
        {
            Run(coordinator.StartGameAsHostAsync);
        }

        public void AddBot() => Run(coordinator.AddBotAsync);

        public void RemoveBot(string botName) => Run(() => coordinator.RemoveBotAsync(botName));

        public void Join(string joinCodeOrId)
        {
            if (string.IsNullOrWhiteSpace(joinCodeOrId))
                return;

            lobbyCode = joinCodeOrId;

            if (joinCodeOrId.Length == 6)
            {
                Join();
                return;
            }

            Run(() => coordinator.JoinLobbyByIdAsync(joinCodeOrId));
        }

        public void LeaveLobby() => Run(coordinator.LeaveLobbyAsync);

        private void HandleStatusChanged(MultiplayerStatus status)
        {
            var isBusy = BusyStatuses.Contains(status);

            if (busyRoot != null)
            {
                busyRoot.SetActive(isBusy);
            }

            if (disableWhileBusy != null)
            {
                for (var i = 0; i < disableWhileBusy.Count; i++)
                {
                    var selectable = disableWhileBusy[i];
                    if (selectable != null)
                    {
                        selectable.interactable = !isBusy;
                    }
                }
            }
        }

        private static void Run(Func<Task> action)
        {
            _ = RunAsync(action);
        }

        private static async Task RunAsync(Func<Task> action)
        {
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }
    }
}
