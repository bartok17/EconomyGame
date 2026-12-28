using EconomyGame.DesignSystem;
using EconomyGame.UI.DesignSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

namespace EconomyGame.Multiplayer.UI
{
    public class LobbyWaitingRoomPresenter : MonoBehaviour
    {
        [SerializeField] private TextMeshProUGUI lobbyNameText;
        [SerializeField] private TextMeshProUGUI roleBadgeText;
        [SerializeField] private TextMeshProUGUI variantText;
        [SerializeField] private TextMeshProUGUI maxPlayersText;
        [SerializeField] private TextMeshProUGUI privateStatusText;

        [SerializeField] private Transform playerSlotContainer;
        [SerializeField] private GameObject playerSlotPrefab;
        [SerializeField] private int maxDisplaySlots = 4;

        [SerializeField] private Button readyButton;
        [SerializeField] private Button startGameButton;
        [SerializeField] private Button leaveLobbyButton;

        [SerializeField] private MultiplayerUiCommands uiCommands;
        [SerializeField] private MultiplayerFlowCoordinator coordinator;

        private LobbySnapshot _currentLobby;
        private MultiplayerRole _playerRole;
        private bool _isPlayerReady = false;
        private Dictionary<int, GameObject> _playerSlots = new();

        private ThemedButton _readyThemed;
        private ThemedText _roleBadgeThemed;

        private void OnEnable()
        {
            if (MultiplayerFlowCoordinator.Instance != null)
            {
                coordinator = MultiplayerFlowCoordinator.Instance;
            }
            
            _readyThemed = readyButton != null ? readyButton.GetComponent<ThemedButton>() : null;
            _roleBadgeThemed = roleBadgeText != null ? roleBadgeText.GetComponent<ThemedText>() : null;

            ApplyReadyState();

            if (coordinator != null)
            {
                coordinator.LobbyJoined += OnLobbyUpdated;
                coordinator.ErrorOccurred += OnError;
            }

            if (readyButton != null)
                readyButton.onClick.AddListener(HandleReadyToggle);

            if (startGameButton != null)
                startGameButton.onClick.AddListener(HandleStartGame);

            if (leaveLobbyButton != null)
                leaveLobbyButton.onClick.AddListener(HandleLeaveLobby);
        }

        private void OnDisable()
        {
            if (coordinator != null)
            {
                coordinator.LobbyJoined -= OnLobbyUpdated;
                coordinator.ErrorOccurred -= OnError;
            }

            if (readyButton != null)
                readyButton.onClick.RemoveListener(HandleReadyToggle);

            if (startGameButton != null)
                startGameButton.onClick.RemoveListener(HandleStartGame);

            if (leaveLobbyButton != null)
                leaveLobbyButton.onClick.RemoveListener(HandleLeaveLobby);
        }

        private void OnLobbyUpdated(LobbySnapshot lobbySnapshot)
        {
            _currentLobby = lobbySnapshot;

            if (coordinator != null)
            {
                _playerRole = coordinator.IsLocalPlayerHost ? MultiplayerRole.Host : MultiplayerRole.Client;
            }
            
            DisplayLobbyInfo(lobbySnapshot);
            UpdatePlayerList(lobbySnapshot);
            UpdateRoleBadge();
            UpdateControlsForRole();
        }

        private void OnError(MultiplayerError error)
        {
            Debug.LogError($"[WaitingRoom] Error: {error.Message}");
        }

        public void SetPlayerRole(MultiplayerRole role)
        {
            _playerRole = role;
            UpdateRoleBadge();
            UpdateControlsForRole();
        }

        private void DisplayLobbyInfo(LobbySnapshot lobby)
        {
            string codeSuffix = !string.IsNullOrWhiteSpace(lobby.LobbyCode) ? $"  ·  CODE: {lobby.LobbyCode}" : string.Empty;

            if (lobbyNameText != null)
                lobbyNameText.text = $"{lobby.Name}{codeSuffix}";

            if (variantText != null)
            {
                string variant = "Classic";
                if (lobby.Data != null && lobby.Data.ContainsKey("gameVariant"))
                    variant = lobby.Data["gameVariant"];
                variantText.text = $"Variant: {variant}";
            }

            if (maxPlayersText != null)
                maxPlayersText.text = $"Max Players: {lobby.MaxPlayers}";

            if (privateStatusText != null)
                privateStatusText.text = (lobby.IsPrivate ? "Private" : "Public") + codeSuffix;
        }

        private void UpdatePlayerList(LobbySnapshot lobby)
        {
            int totalSlots = Mathf.Min(lobby.MaxPlayers, maxDisplaySlots);

            bool canReuseSlots = _playerSlots.Count == totalSlots;

            if (!canReuseSlots)
            {
                ClearPlayerSlots();

                for (int i = 0; i < totalSlots; i++)
                {
                    _playerSlots[i] = Instantiate(playerSlotPrefab, playerSlotContainer);
                }
            }

            bool canManageBots = _playerRole == MultiplayerRole.Host && uiCommands != null;

            for (int i = 0; i < totalSlots; i++)
            {
                var slotUI = _playerSlots[i].GetComponent<PlayerSlotItem>();
                if (slotUI != null)
                {
                    if (i < lobby.PlayerDisplayNames.Count)
                    {
                        string playerName = lobby.PlayerDisplayNames[i];
                        bool isReady = IsPlayerReady(i, lobby);
                        slotUI.SetPlayer(playerName, isReady, i);

                        if (canManageBots && lobby.IsBotSeat(i))
                        {
                            slotUI.ReplaceReadyTextWithAction("Remove", ButtonRole.Danger, () => uiCommands.RemoveBot(playerName));
                        }
                    }
                    else
                    {
                        slotUI.SetEmpty();

                        if (canManageBots)
                        {
                            slotUI.ReplaceReadyTextWithAction("Add bot", ButtonRole.Primary, uiCommands.AddBot);
                        }
                    }
                }
            }
        }
        
        private void ClearPlayerSlots()
        {
            _playerSlots.Clear();

            if (playerSlotContainer == null)
            {
                return;
            }

            for (int i = playerSlotContainer.childCount - 1; i >= 0; i--)
            {
                SafeDestroy(playerSlotContainer.GetChild(i).gameObject);
            }
        }

        private bool IsPlayerReady(int playerIndex, LobbySnapshot lobby)
        {
            return true;
        }

        private void UpdateRoleBadge()
        {
            if (roleBadgeText == null) return;

            roleBadgeText.text = _playerRole == MultiplayerRole.Host ? "HOST" : "PLAYER";

            _roleBadgeThemed ??= roleBadgeText.GetComponent<ThemedText>();
            if (_roleBadgeThemed != null)
            {
                _roleBadgeThemed.SetTextStyle(_playerRole == MultiplayerRole.Host
                    ? TextStyle.Success
                    : TextStyle.Accent);
            }
        }

        private void UpdateControlsForRole()
        {
            if (readyButton != null)
                readyButton.gameObject.SetActive(_playerRole == MultiplayerRole.Client);

            if (startGameButton != null)
                startGameButton.gameObject.SetActive(_playerRole == MultiplayerRole.Host);

            if (startGameButton != null && _currentLobby != null)
            {
                startGameButton.interactable = _currentLobby.PlayerCount >= 2;
            }
        }

        private void HandleReadyToggle()
        {
            _isPlayerReady = !_isPlayerReady;
            ApplyReadyState();

            Debug.Log($"[WaitingRoom] Player ready state: {_isPlayerReady}");
        }

        private void ApplyReadyState()
        {
            if (readyButton == null) return;

            TextMeshProUGUI label = readyButton.GetComponentInChildren<TextMeshProUGUI>();
            if (label != null)
                label.text = _isPlayerReady ? "Ready" : "Not Ready";

            _readyThemed ??= readyButton.GetComponent<ThemedButton>();
            if (_readyThemed != null)
            {
                _readyThemed.SetRole(_isPlayerReady ? ButtonRole.Success : ButtonRole.Neutral);
            }
        }

        private void HandleStartGame()
        {
            if (_playerRole != MultiplayerRole.Host)
            {
                Debug.LogWarning("[WaitingRoom] Only host can start game");
                return;
            }

            if (_currentLobby == null || _currentLobby.PlayerCount < 2)
            {
                Debug.LogWarning("[WaitingRoom] Not enough players to start");
                return;
            }

            if (uiCommands != null)
            {
                uiCommands.StartGame();
            }
        }

        private void HandleLeaveLobby()
        {
            if (uiCommands != null)
                uiCommands.LeaveLobby();
        }

        private static void SafeDestroy(Object target)
        {
            if (target == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Destroy(target);
            }
            else
            {
                DestroyImmediate(target);
            }
        }
    }

}
