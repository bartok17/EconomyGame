using System;
using TMPro;
using UnityEngine;

namespace MonopolyGame.Multiplayer.UI
{
    public sealed class AuthScreenPresenter : MonoBehaviour
    {
        [SerializeField] private GameObject loginPanel;
        [SerializeField] private GameObject lobbyPanel;
        [SerializeField] private TMP_InputField passwordInput;
        [SerializeField] private Sprite showPasswordIcon;
        [SerializeField] private Sprite hidePasswordIcon;

        private PasswordVisibilityToggle _passwordToggle;

        private void Awake()
        {
            EnsurePasswordToggle();
        }

        public void OnStatusChanged(MultiplayerStatus status)
        {
            var isSignedIn = status == MultiplayerStatus.SignedIn;

            if (loginPanel != null) loginPanel.SetActive(!isSignedIn);
            if (lobbyPanel != null) lobbyPanel.SetActive(isSignedIn);
            
            if (!isSignedIn)
            {
                EnsurePasswordToggle();
                _passwordToggle?.SetPasswordVisible(false);
            }
        }

        public void OnSignedIn(string playerId, string displayName)
        {
            if (loginPanel != null) loginPanel.SetActive(false);
        }
        
        private void EnsurePasswordToggle()
        {
            if (passwordInput == null && loginPanel != null)
            {
                TMP_InputField[] inputs = loginPanel.GetComponentsInChildren<TMP_InputField>(true);
                for (int i = 0; i < inputs.Length; i++)
                {
                    if (inputs[i] != null &&
                        inputs[i].name.IndexOf("password", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        passwordInput = inputs[i];
                        break;
                    }
                }
            }

            if (passwordInput == null)
            {
                return;
            }

            if (_passwordToggle == null)
            {
                _passwordToggle = passwordInput.GetComponent<PasswordVisibilityToggle>();
            }

            if (_passwordToggle == null)
            {
                _passwordToggle = passwordInput.gameObject.AddComponent<PasswordVisibilityToggle>();
            }
            
            _passwordToggle.ConfigureIcons(showPasswordIcon, hidePasswordIcon);
        }
    }
}