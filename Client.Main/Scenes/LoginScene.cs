using Client.Main.Controllers; // Needed for SoundController
using Client.Main.Controls.UI;
using Client.Main.Controls.UI.Login;
using Client.Main.Controls.UI.Game.Common;
using Client.Main.Core.Client;
using Client.Main.Core.Models;   // For ServerInfo
using Client.Main.Models;
using Client.Main.Networking;
using Client.Main.Worlds;
using Client.Main.Graphics;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework;
using MUnique.OpenMU.Network.Packets; // Needed for CharacterClassNumber
using MUnique.OpenMU.Network.Packets.ServerToClient;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Client.Main.Scenes
{
    public class LoginScene : BaseScene
    {
        // Fields
        private LoginDialog _loginDialog;
        private ServerGroupSelector _nonEventGroup;
        private ServerGroupSelector _eventGroup;
        private ServerList _serverList;
        private LabelControl _statusLabel;
        private ClientConnectionState _previousStateHandled = ClientConnectionState.Initial;

        private bool _previousDayNightEnabled;
        private Vector3 _previousSunDirection;
        private bool _dayNightPatched;

        private NetworkManager _networkManager;
        private ILogger<LoginScene> _logger;
        private bool _uiInitialized = false; // Flag for one-time UI initialization
        private bool _loginSubmitted = false;
        private int _manualRetryCount = 0;
        private string _lastAttemptUser = string.Empty;
        private string _lastAttemptPass = string.Empty;
        private CancellationTokenSource _manualRetryCts;
        private bool _isReconnecting = false;
        private RequestDialog _reconnectDialog;
        private double _disconnectedIdleSeconds;

        // Constructors
        public LoginScene()
        {
            _logger = MuGame.AppLoggerFactory?.CreateLogger<LoginScene>() ??
                      throw new InvalidOperationException("LoggerFactory not initialized in MuGame");
            _logger.LogInformation("LoginScene constructor called.");

            _statusLabel = new LabelControl
            {
                Text = Localization.Loc.IsChinese ? "状态：正在初始化..." : "Status: Initializing...",
                X = 10,
                Y = 10,
                FontSize = 14,
                TextColor = Color.Yellow,
                Visible = true // Status label usually always visible
            };
            Controls.Add(_statusLabel);

            _loginDialog = new LoginDialog()
            {
                Visible = false, // Will be set by HandleConnectionStateChange
                Align = ControlAlign.HorizontalCenter | ControlAlign.VerticalCenter
            };
            _loginDialog.LoginAttempt += LoginDialog_LoginAttempt;
            _loginDialog.CancelAttempt += LoginDialog_CancelAttempt;
            Controls.Add(_loginDialog);
            UiThemeManager.ThemeChanged += LoginScene_ThemeChanged;

            // Server selection UI elements are initialized later in InitializeServerSelectionUI
            _nonEventGroup = null;
            _eventGroup = null;
            _serverList = null;
        }

        private void DisableDayNightCycleForScene()
        {
            if (_dayNightPatched) return;

            _dayNightPatched = true;
            _previousDayNightEnabled = Constants.ENABLE_DAY_NIGHT_CYCLE;
            _previousSunDirection = Constants.SUN_DIRECTION;
            Constants.ENABLE_DAY_NIGHT_CYCLE = false;
            SunCycleManager.ResetToDefault();
        }

        private void RestoreDayNightCycle()
        {
            if (!_dayNightPatched) return;

            Constants.ENABLE_DAY_NIGHT_CYCLE = _previousDayNightEnabled;
            Constants.SUN_DIRECTION = _previousSunDirection;
            _dayNightPatched = false;
        }

        // This method is now part of the new progress reporting system
        protected override async Task LoadSceneContentWithProgress(Action<string, float> progressCallback)
        {
            // Overall LoginScene progress: 0.0 to 1.0
            // Let's say Network Init is 0% to 20% (0.0 to 0.2 progress)
            // World Loading is 20% to 70% (0.2 to 0.7 progress)
            // Sound & UI checks are 70% to 90% (0.7 to 0.9 progress)

            DisableDayNightCycleForScene();
            progressCallback?.Invoke("Initializing Network Manager...", 0.05f);
            _networkManager = MuGame.Network ?? throw new InvalidOperationException("NetworkManager not initialized in MuGame");
            SubscribeToNetworkEvents();
            progressCallback?.Invoke("Network Manager Ready.", 0.20f);

            progressCallback?.Invoke("Loading Login World...", 0.21f);

            World?.Dispose();
            bool hasWorld95 = System.IO.Directory.Exists(System.IO.Path.Combine(Constants.DataPath, "World95"));
            Controls.WorldControl loginWorld = hasWorld95
                ? new NewLoginWorld { Visible = false }
                : new LoginWorld { Visible = false };
            Controls.Add(loginWorld);
            // Assuming NewLoginWorld.Initialize() is relatively fast.
            // If it were slow, it would need its own progress reporting that this method would scale.
            await loginWorld.Initialize();
            await MuGame.YieldToNextFrameAsync(
                "LoginScene.AttachWorld",
                MainThreadDispatcher.WorkPriority.Critical);
            World = loginWorld;

            // Ambient light is part of the static terrain vertex data. Set it before prewarm so
            // the first visible Draw does not immediately rebuild both terrain vertex buffers.
            if (loginWorld.Terrain != null)
                loginWorld.Terrain.AmbientLight = 0.2f;

            await MuGame.YieldToNextFrameAsync(
                "LoginScene.PrewarmWorld",
                MainThreadDispatcher.WorkPriority.High);
            await loginWorld.PrepareInitialRenderResourcesAsync("LoginScene.PrewarmModel");
            await MuGame.YieldToNextFrameAsync(
                "LoginScene.ActivateWorld",
                MainThreadDispatcher.WorkPriority.Critical);
            loginWorld.Visible = true;

            progressCallback?.Invoke("Login World Loaded.", 0.70f);

            progressCallback?.Invoke("Playing Login Theme...", 0.75f);
            SoundController.Instance.PlayBackgroundMusic("Music/login_theme.mp3");

            UpdateStatusLabel(_networkManager.CurrentState);

            progressCallback?.Invoke("Checking Connection State...", 0.80f);
            if (_networkManager.CurrentState == ClientConnectionState.Initial ||
                _networkManager.CurrentState == ClientConnectionState.Disconnected)
            {
                _logger.LogInformation("LoginScene loaded, initiating connection to Connect Server...");
                _ = RetryConnectToServerAsync();
            }
            else if (_networkManager.CurrentState >= ClientConnectionState.ConnectedToConnectServer)
            {
                _logger.LogInformation("LoginScene loaded, NetworkManager already connected or connecting. State: {State}", _networkManager.CurrentState);

                if (!_uiInitialized && _networkManager.CurrentState >= ClientConnectionState.ReceivedServerList)
                {
                    InitializeServerSelectionUI(); // Ensure UI exists before applying visibility rules
                }

                HandleConnectionStateChange(this, _networkManager.CurrentState);

                EnsureServerListPopulatedFromCache();
            }
            progressCallback?.Invoke("Login Scene Setup Complete.", 0.90f);

            // Prevent parent scene-finalization continuations from running inline in the world
            // activation dispatcher action.
            await Task.Yield();
        }

        // Public Methods
        public override Task Load()
        {
            // This will be called by base.InitializeWithProgressReporting if LoadSceneContentWithProgress isn't overridden
            // or if super.Load() is called. For our new structure, direct work is in LoadSceneContentWithProgress.
            _logger.LogDebug("LoginScene.Load() was called (likely by base). Main work in LoadSceneContentWithProgress.");
            return Task.CompletedTask;
        }

        public override void Dispose()
        {
            _logger?.LogDebug("Disposing LoginScene, unsubscribing from network events.");
            if (_loginDialog != null)
            {
                _manualRetryCts?.Cancel();
            _manualRetryCts?.Dispose();
            _manualRetryCts = null;
            _loginDialog.LoginAttempt -= LoginDialog_LoginAttempt;
                _loginDialog.CancelAttempt -= LoginDialog_CancelAttempt;
            }
            UiThemeManager.ThemeChanged -= LoginScene_ThemeChanged;
            UnsubscribeFromNetworkEvents();
            RestoreDayNightCycle();
            base.Dispose();
        }

        private void LoginScene_ThemeChanged(object sender, UiThemeChangedEventArgs e)
        {
            _statusLabel.TextColor = Color.Yellow;
            ApplyServerSelectionLayout();
        }

        // Private Methods
        private void InitializeServerSelectionUI()
        {
            if (_uiInitialized) return;
            _logger.LogInformation("Initializing Server Selection UI...");

            _nonEventGroup = new ServerGroupSelector(false)
            {
                Align = ControlAlign.HorizontalCenter | ControlAlign.VerticalCenter,
                Margin = new Margin { Left = -220 },
                Visible = true // Initial visibility handled by HandleConnectionStateChange
            };
            for (byte i = 0; i < 1; i++) _nonEventGroup.AddServer(i, Localization.Loc.IsChinese ? "公网服" : "Servers");

            _eventGroup = new ServerGroupSelector(true)
            {
                Align = ControlAlign.HorizontalCenter | ControlAlign.VerticalCenter,
                Margin = new Margin { Right = -250 },
                Visible = true // Initial visibility handled by HandleConnectionStateChange
            };
            for (byte i = 0; i < 1; i++) _eventGroup.AddServer(i, Localization.Loc.IsChinese ? "活动区" : "Events");

            _serverList = new ServerList
            {
                Align = ControlAlign.VerticalCenter | ControlAlign.HorizontalCenter,
                Visible = false // Initial visibility handled by HandleConnectionStateChange
            };

            _nonEventGroup.SelectedIndexChanged += NonEventGroup_SelectedIndexChanged;
            _eventGroup.SelectedIndexChanged += EventGroup_SelectedIndexChanged;
            _serverList.ServerClick += ServerList_ServerClick;

            Controls.Add(_nonEventGroup);
            Controls.Add(_eventGroup);
            Controls.Add(_serverList);

            _uiInitialized = true;
            ApplyServerSelectionLayout();
            _logger.LogInformation("Server Selection UI Initialized and added to scene controls.");
        }

        private void ApplyServerSelectionLayout()
        {
            const int groupOffset = 250;

            if (_nonEventGroup != null)
            {
                _nonEventGroup.Margin = new Margin { Left = -groupOffset };
            }

            if (_eventGroup != null)
            {
                _eventGroup.Margin = new Margin { Right = -groupOffset };
            }
        }

        private void SubscribeToNetworkEvents()
        {
            if (_networkManager != null)
            {
                _networkManager.ConnectionStateChanged += HandleConnectionStateChange;
                _networkManager.ServerListReceived += HandleServerListReceived;
                _networkManager.CharacterListReceived += HandleCharacterListReceived;
                _networkManager.LoginSuccess += HandleLoginSuccess;
                _networkManager.LoginFailed += HandleLoginFailed;
                _networkManager.ErrorOccurred += HandleNetworkError;
                _logger.LogDebug("Subscribed to NetworkManager events.");
            }
            else
            {
                _logger.LogError("Cannot subscribe to NetworkManager events: NetworkManager is null.");
            }
        }

        private void UnsubscribeFromNetworkEvents()
        {
            if (_networkManager != null)
            {
                _networkManager.ConnectionStateChanged -= HandleConnectionStateChange;
                _networkManager.ServerListReceived -= HandleServerListReceived;
                _networkManager.CharacterListReceived -= HandleCharacterListReceived;
                _networkManager.LoginSuccess -= HandleLoginSuccess;
                _networkManager.LoginFailed -= HandleLoginFailed;
                _networkManager.ErrorOccurred -= HandleNetworkError;
                _logger.LogDebug("Unsubscribed from NetworkManager events.");
            }
        }

        // --- Network Event Handlers ---
        private void HandleConnectionStateChange(object sender, ClientConnectionState newState)
        {
            MuGame.ScheduleOnMainThread(() =>
            {
                _logger.LogDebug(">>> HandleConnectionStateChange (UI Thread): Received state {NewState} (Previous handled: {PrevState})", newState, _previousStateHandled);
                UpdateStatusLabel(newState);

                bool showServerSelectionUi = false;
                bool showLoginDialog = false;
                bool hideAll = false;
                bool showErrorAndExit = false;

                switch (newState)
                {
                    case ClientConnectionState.ConnectedToConnectServer:
                    case ClientConnectionState.RequestingServerList:
                    case ClientConnectionState.ReceivedServerList:
                        if (!_uiInitialized) InitializeServerSelectionUI();
                        showServerSelectionUi = true;
                        _logger.LogDebug("HandleConnectionStateChange: Setting showServerSelectionUi = true");
                        break;
                    case ClientConnectionState.RequestingConnectionInfo:
                    case ClientConnectionState.ReceivedConnectionInfo:
                    case ClientConnectionState.ConnectingToGameServer:
                        showLoginDialog = _loginDialog?.Visible == true;
                        _logger.LogDebug("HandleConnectionStateChange: Keeping login dialog visible during connection");
                        break;
                    case ClientConnectionState.ConnectedToGameServer:
                        showLoginDialog = true;
                        _logger.LogDebug("HandleConnectionStateChange: Setting showLoginDialog = true (ConnectedToGameServer).");
                        break;
                    case ClientConnectionState.Authenticating:
                        showLoginDialog = true;
                        _logger.LogDebug("HandleConnectionStateChange: Setting showLoginDialog = true (Authenticating)");
                        break;
                    case ClientConnectionState.SelectingCharacter:
                    case ClientConnectionState.InGame:
                        hideAll = true;
                        _logger.LogDebug("HandleConnectionStateChange: Setting hideAll = true (Post-Login/SelectingCharacter)");
                        break;
                    case ClientConnectionState.Disconnected:
                    case ClientConnectionState.Initial:
                        _loginSubmitted = false;
                        ResetServerSelectionUI();
                        hideAll = true;
                        if (newState == ClientConnectionState.Disconnected && !_isReconnecting)
                        {
                            showErrorAndExit = true;
                        }
                        _logger.LogDebug("HandleConnectionStateChange: Setting hideAll = true (Disconnected/Initial). ShowError: {ShowError}", showErrorAndExit);
                        break;
                }

                if (newState >= ClientConnectionState.ConnectedToConnectServer && newState < ClientConnectionState.Disconnected)
                {
                    _disconnectedIdleSeconds = 0;
                    DismissReconnectDialog();
                }

                UpdateUIVisibility(showServerSelectionUi, showLoginDialog, hideAll);

                if (showErrorAndExit)
                {
                    ShowReconnectOrExitDialog();
                }

                _previousStateHandled = newState;
                _logger.LogDebug("<<< HandleConnectionStateChange (UI Thread): Finished applying visibility. State handled: {NewState}", newState);
            });
        }

        private void DismissReconnectDialog()
        {
            if (_reconnectDialog != null)
            {
                Controls.Remove(_reconnectDialog);
                _reconnectDialog.Dispose();
                _reconnectDialog = null;
            }
        }

        private void ShowReconnectOrExitDialog(string reason = null)
        {
            if (MuGame.Instance?.ActiveScene != this || Status == GameControlStatus.Disposed)
                return;

            // Avoid stacking duplicate reconnect dialogs while one is already visible.
            if (_reconnectDialog != null && _reconnectDialog.Visible && Controls.Contains(_reconnectDialog))
            {
                _reconnectDialog.BringToFront();
                Cursor?.BringToFront();
                return;
            }

            DismissReconnectDialog();

            // Close any stray non-actionable MessageWindow so the user sees one clean choice.
            foreach (var mw in Controls.OfType<MessageWindow>().ToList())
            {
                Controls.Remove(mw);
                mw.Dispose();
            }

            string text = string.IsNullOrWhiteSpace(reason)
                ? (Localization.Loc.IsChinese
                    ? "与服务器断开连接，或重连失败。\n请检查网络状态或稍后重试。"
                    : "Disconnected from server or reconnect failed.\nPlease check your connection and try again.")
                : (Localization.Loc.IsChinese
                    ? $"连接服务器失败：\n{reason}\n\n请选择重新连接或退出游戏。"
                    : $"Connection failed:\n{reason}\n\nChoose Reconnect or Exit.");

            string retryLabel = Localization.Loc.IsChinese ? "重新连接" : "Reconnect";
            string exitLabel = Localization.Loc.IsChinese ? "退出游戏" : "Exit";

            _reconnectDialog = RequestDialog.Show(
                text,
                onAccept: () =>
                {
                    _reconnectDialog = null;
                    _ = RetryConnectToServerAsync();
                },
                onReject: () =>
                {
                    _reconnectDialog = null;
                    ExitApplication();
                },
                acceptText: retryLabel,
                rejectText: exitLabel);
            _reconnectDialog?.BringToFront();
            Cursor?.BringToFront();
        }

        private async Task RetryConnectToServerAsync()
        {
            if (_isReconnecting || _networkManager == null)
                return;

            _isReconnecting = true;
            _disconnectedIdleSeconds = 0;
            MuGame.ScheduleOnMainThread(() =>
            {
                DismissReconnectDialog();
                if (_statusLabel != null)
                    _statusLabel.Text = Localization.Loc.IsChinese ? "状态：正在重新连接登录服..." : "Status: Reconnecting...";
            });

            string failureReason = null;
            try
            {
                await _networkManager.ConnectToConnectServerAsync();
            }
            catch (Exception ex)
            {
                failureReason = ex.Message;
                _logger.LogWarning(ex, "RetryConnectToServerAsync failed.");
            }
            finally
            {
                _isReconnecting = false;
            }

            MuGame.ScheduleOnMainThread(() =>
            {
                if (MuGame.Instance?.ActiveScene != this || Status == GameControlStatus.Disposed)
                    return;

                if (_networkManager.CurrentState == ClientConnectionState.Disconnected ||
                    _networkManager.CurrentState == ClientConnectionState.Initial)
                {
                    UpdateStatusLabel(ClientConnectionState.Disconnected);
                    ShowReconnectOrExitDialog(failureReason);
                }
            });
        }

        private static void ExitApplication()
        {
#if !IOS
            MuGame.ScheduleOnMainThread(() =>
            {
                MuGame.Instance?.Exit();
                if (OperatingSystem.IsAndroid())
                    Environment.Exit(0);
            });
#endif
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);

            if (Status != GameControlStatus.Ready || _networkManager == null)
                return;

            bool isDisconnected = _networkManager.CurrentState == ClientConnectionState.Disconnected;
            bool hasVisibleDialog =
                (_reconnectDialog != null && _reconnectDialog.Visible && Controls.Contains(_reconnectDialog)) ||
                Controls.OfType<RequestDialog>().Any(d => d.Visible) ||
                Controls.OfType<MessageWindow>().Any(m => m.Visible);
            bool hasVisibleLoginUi =
                (_loginDialog != null && _loginDialog.Visible) ||
                (_nonEventGroup != null && _nonEventGroup.Visible) ||
                (_eventGroup != null && _eventGroup.Visible) ||
                (_serverList != null && _serverList.Visible);

            if (isDisconnected && !_isReconnecting && !hasVisibleDialog && !hasVisibleLoginUi)
            {
                _disconnectedIdleSeconds += gameTime.ElapsedGameTime.TotalSeconds;
                if (_disconnectedIdleSeconds >= 1.2)
                {
                    _disconnectedIdleSeconds = 0;
                    ShowReconnectOrExitDialog();
                }
            }
            else
            {
                _disconnectedIdleSeconds = 0;
            }
        }

        private void UpdateUIVisibility(bool showServerSelectionUi, bool showLoginDialog, bool hideAll)
        {
            bool showSelection = showServerSelectionUi && !hideAll;
            bool showLogin = showLoginDialog && !hideAll;

            if (_nonEventGroup != null) _nonEventGroup.Visible = showSelection && !showLogin;
            if (_eventGroup != null) _eventGroup.Visible = showSelection && !showLogin;
            if (_loginDialog != null)
            {
                bool wasVisible = _loginDialog.Visible;
                _loginDialog.Visible = showLogin;
                if (showLogin && !wasVisible)
                {
                    _loginDialog.RefreshSavedAccounts();
                    _loginDialog.BringToFront();
                }
            }

            // Always keep active alert / message dialogs above the login box
            foreach (var modal in Controls.OfType<MessageWindow>().ToList())
            {
                if (modal.Visible)
                    modal.BringToFront();
            }
            foreach (var modal in Controls.OfType<RequestDialog>().ToList())
            {
                if (modal.Visible)
                    modal.BringToFront();
            }

            if (_serverList != null)
            {
                bool groupSelected = (_nonEventGroup?.ActiveIndex != -1) || (_eventGroup?.ActiveIndex != -1);
                _serverList.Visible = showSelection && !showLogin && groupSelected &&
                                      _serverList.Controls.Count > 0 && !hideAll;
            }
        }

        private void ResetServerSelectionUI()
        {
            if (_uiInitialized)
            {
                if (_nonEventGroup != null) Controls.Remove(_nonEventGroup);
                if (_eventGroup != null) Controls.Remove(_eventGroup);
                if (_serverList != null) Controls.Remove(_serverList);
                _nonEventGroup = null;
                _eventGroup = null;
                _serverList = null;
                _uiInitialized = false;
                _logger.LogDebug("HandleConnectionStateChange: Resetting Server Selection UI.");
            }
        }

        private void LoginDialog_LoginAttempt(object sender, EventArgs e)
        {
            if (_loginSubmitted || _networkManager.CurrentState == ClientConnectionState.Authenticating)
            {
                _logger.LogDebug("Ignoring duplicate login attempt while authentication is already in progress.");
                return;
            }

            if (_networkManager.CurrentState == ClientConnectionState.ConnectedToGameServer)
            {
                string username = (_loginDialog.Username ?? string.Empty).Trim();
                string password = _loginDialog.Password ?? string.Empty;
                if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
                {
                    MessageWindow.Show(Localization.Loc.IsChinese ? "请输入账号和密码。" : "Please enter Username and Password.");
                    return;
                }
                _manualRetryCts?.Cancel();
                _manualRetryCts?.Dispose();
                _manualRetryCts = new CancellationTokenSource();
                _manualRetryCount = 0;
                _lastAttemptUser = username;
                _lastAttemptPass = password;
                _loginSubmitted = true;
                _logger.LogInformation("Login attempt from dialog for user: {Username}", username);
                _ = _networkManager.SendLoginRequestAsync(username, password);
            }
            else
            {
                _logger.LogWarning("Login attempt ignored, invalid state: {State}", _networkManager.CurrentState);
                MessageWindow.Show(Localization.Loc.IsChinese ? "正在连接服务器，请稍后再试。" : $"Cannot login in state: {_networkManager.CurrentState}");
            }
        }

        private void LoginDialog_CancelAttempt(object sender, EventArgs e)
        {
            _manualRetryCts?.Cancel();
            _loginSubmitted = false;
            _manualRetryCount = 0;
            if (_loginDialog != null)
                _loginDialog.Visible = false;

            bool hasServers = _serverList != null && _serverList.Controls.Count > 0;
            if (_nonEventGroup != null)
                _nonEventGroup.Visible = true;
            if (_eventGroup != null)
                _eventGroup.Visible = true;
            if (_serverList != null)
                _serverList.Visible = hasServers;
        }

        private void HandleServerListReceived(object sender, List<ServerInfo> servers)
        {
            MuGame.ScheduleOnMainThread(() =>
            {
                _logger.LogInformation("UI processing ServerListReceived: {Count} servers", servers.Count);
                if (!_uiInitialized)
                {
                    InitializeServerSelectionUI();
                }
                // Visibility is now handled by HandleConnectionStateChange after state update
                PopulateServerList(servers);
                HandleConnectionStateChange(this, _networkManager.CurrentState);
            });
        }

        private void EnsureServerListPopulatedFromCache()
        {
            var cachedServers = _networkManager.GetCachedServerList();
            if (cachedServers == null || cachedServers.Count == 0)
            {
                return;
            }

            MuGame.ScheduleOnMainThread(() =>
            {
                if (!_uiInitialized)
                {
                    InitializeServerSelectionUI();
                }

                PopulateServerList(cachedServers.ToList());
                HandleConnectionStateChange(this, _networkManager.CurrentState);
            });
        }

        private void PopulateServerList(List<ServerInfo> servers)
        {
            if (_serverList == null)
            {
                return;
            }

            _serverList.SetServers(servers);
        }

        private void HandleCharacterListReceived(object sender,
            List<(string Name, CharacterClassNumber Class, ushort Level, byte[] Appearance)> characters)
        {
            MuGame.ScheduleOnMainThread(() =>
            {
                if (_networkManager.CurrentState < ClientConnectionState.ConnectedToGameServer)
                {
                    _logger.LogWarning("HandleCharacterListReceived (UI Thread): Received character list but current state is {State}. Ignoring.", _networkManager.CurrentState);
                    return;
                }

                _logger.LogInformation(">>> HandleCharacterListReceived (UI Thread) for {Count} characters. Current State: {State}",
                    characters?.Count ?? 0, _networkManager.CurrentState);

                if (MuGame.Instance.ActiveScene != this)
                {
                    _logger.LogWarning("HandleCharacterListReceived (UI Thread): Scene changed. Aborting.");
                    return;
                }

                if (characters != null)
                {
                    try
                    {
                        _logger.LogInformation("--- Creating SelectCharacterScene instance...");
                        var newScene = new SelectCharacterScene(characters, _networkManager);
                        _logger.LogInformation("--- SelectCharacterScene instance created.");
                        _logger.LogInformation("--- Calling ChangeScene...");
                        MuGame.Instance.ChangeScene(newScene);
                        _logger.LogInformation("--- ChangeScene call finished (async void).");
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "!!! Exception DURING scene creation or ChangeScene call.");
                        MessageWindow.Show("Error preparing character selection scene.");
                        _networkManager?.UpdateState(ClientConnectionState.ConnectedToGameServer);
                    }
                }
                else
                {
                    _logger.LogError("<<< Received null character list reference.");
                    MessageWindow.Show("Error receiving character list data.");
                    _networkManager?.UpdateState(ClientConnectionState.ConnectedToGameServer);
                }
                _logger.LogInformation("<<< HandleCharacterListReceived (UI Thread) finished.");
            });
        }

        private void HandleLoginSuccess(object sender, EventArgs e)
        {
            MuGame.ScheduleOnMainThread(() =>
            {
                _logger.LogInformation("UI received LoginSuccess.");
                if (!string.IsNullOrWhiteSpace(_lastAttemptUser))
                {
                    MuGame.SaveLoginAccount(_lastAttemptUser, _lastAttemptPass);
                }
                if (_statusLabel != null) _statusLabel.Text = Localization.Loc.IsChinese ? "状态：登录成功，正在读取角色..." : "Status: Logged In - Requesting Characters...";
            });
        }

        private void HandleLoginFailed(object sender, LoginResponse.LoginResult reason)
        {
            MuGame.ScheduleOnMainThread(() =>
            {
                if (MuGame.Instance.ActiveScene != this || _networkManager.CurrentState >= ClientConnectionState.SelectingCharacter)
                {
                    _loginSubmitted = false;
                    _logger.LogDebug("Ignoring late LoginFailed ({Reason}) after leaving LoginScene.", reason);
                    return;
                }

                if (reason == LoginResponse.LoginResult.AccountAlreadyConnected &&
                    _manualRetryCount < 15 &&
                    !string.IsNullOrEmpty(_lastAttemptUser) &&
                    _networkManager.CurrentState == ClientConnectionState.ConnectedToGameServer)
                {
                    _manualRetryCount++;
                    int attempt = _manualRetryCount;
                    if (_statusLabel != null)
                    {
                        _statusLabel.Text = Localization.Loc.IsChinese
                            ? $"状态：旧连接释放中，正在自动重试登录... ({attempt}/15)"
                            : $"Status: Waiting for previous session release... ({attempt}/15)";
                    }

                    var token = _manualRetryCts?.Token ?? CancellationToken.None;
                    string user = _lastAttemptUser;
                    string pass = _lastAttemptPass;
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            await Task.Delay(3000, token).ConfigureAwait(false);
                            if (token.IsCancellationRequested) return;
                            if (MuGame.Instance.ActiveScene == this &&
                                _networkManager.IsConnected &&
                                _networkManager.CurrentState == ClientConnectionState.ConnectedToGameServer)
                            {
                                await _networkManager.SendLoginRequestAsync(user, pass).ConfigureAwait(false);
                            }
                        }
                        catch (OperationCanceledException) { }
                        catch (Exception ex)
                        {
                            _logger.LogDebug("Delayed login retry skipped: {Message}", ex.Message);
                        }
                    }, token);
                    return;
                }

                _loginSubmitted = false;
                _manualRetryCount = 0;
                _logger.LogWarning("UI received LoginFailed. Reason: {Reason} (Value: {ReasonByte})", reason, (byte)reason);
                if (_statusLabel != null) _statusLabel.Text = Localization.Loc.IsChinese ? "状态：登录失败！" : "Status: Login Failed!";

                string messageToShow = reason == LoginResponse.LoginResult.AccountAlreadyConnected
                    ? (Localization.Loc.IsChinese ? "该账号已在线，请确认没有在其它设备/离线挂机中，或稍后再试。" : "Account is already connected. Please check other devices or try again later.")
                    : (Localization.Loc.IsChinese ? "登录失败，请检查账号密码或服务器状态。" : "Login Failed. Check credentials or server status.");
                MessageWindow.Show(messageToShow);
                // Visibility of login dialog, etc., is handled by HandleConnectionStateChange after state update
            });
        }

        private void HandleNetworkError(object sender, string errorMessage)
        {
            MuGame.ScheduleOnMainThread(() =>
            {
                _loginSubmitted = false;
                _logger.LogError("UI received NetworkError: {Error}", errorMessage);
                UpdateStatusLabel(ClientConnectionState.Disconnected);
                ShowReconnectOrExitDialog(errorMessage);
            });
        }

        // --- UI Event Handlers ---
        private void NonEventGroup_SelectedIndexChanged(object sender, EventArgs e)
        {
            MuGame.ScheduleOnMainThread(() =>
            {
                if (_nonEventGroup == null || _serverList == null || _eventGroup == null)
                {
                    _logger.LogWarning("NonEventGroup_SelectedIndexChanged: UI controls are null.");
                    return;
                }

                if (_nonEventGroup.ActiveIndex != -1)
                {
                    _logger.LogInformation("Non-Event Group selected: {Index}", _nonEventGroup.ActiveIndex);
                    _eventGroup.UnselectServer();

                    var currentServerList = _networkManager.GetCachedServerList();
                    _serverList.Clear();
                    foreach (var server in currentServerList)
                    {
                        // The current server list is shared by the regular group.
                        _serverList.AddServer((byte)server.ServerId, Localization.Loc.IsChinese ? $"线路 {server.ServerId + 1}" : $"Server {server.ServerId}", server.LoadPercentage);
                    }
                    _serverList.Visible = true;
                    if (_loginDialog != null) _loginDialog.Visible = false;
                }
                else
                {
                    _serverList.Clear();
                    _serverList.Visible = false;
                }
            });
        }

        private void EventGroup_SelectedIndexChanged(object sender, EventArgs e)
        {
            MuGame.ScheduleOnMainThread(() =>
            {
                if (_eventGroup == null || _serverList == null || _nonEventGroup == null)
                {
                    _logger.LogWarning("EventGroup_SelectedIndexChanged: UI controls are null.");
                    return;
                }

                if (_eventGroup.ActiveIndex != -1)
                {
                    _logger.LogInformation("Event Group selected: {Index}", _eventGroup.ActiveIndex);
                    _nonEventGroup.UnselectServer();

                    var currentServerList = _networkManager.GetCachedServerList();
                    _serverList.Clear();
                    foreach (var server in currentServerList)
                    {
                        // The current server list is shared by the event group.
                        _serverList.AddServer((byte)server.ServerId, Localization.Loc.IsChinese ? $"活动线 {server.ServerId + 1}" : $"Event Srv {server.ServerId}", server.LoadPercentage);
                    }
                    _serverList.Visible = true;
                    if (_loginDialog != null) _loginDialog.Visible = false;
                }
                else
                {
                    _serverList.Clear();
                    _serverList.Visible = false;
                }
            });
        }

        private void ServerList_ServerClick(object sender, ServerSelectEventArgs e)
        {
            _logger.LogInformation("Server selected: ID={ServerId}, Name={ServerName}. Requesting connection info...",
                e.Index, e.Name);
            if (_loginDialog != null) _loginDialog.ServerName = e.Name;

            // UI visibility will be handled by HandleConnectionStateChange when state changes to RequestingConnectionInfo
            _ = _networkManager.RequestGameServerConnectionAsync(e.Index);

            // Show the dialog immediately and ensure it's on top.
            // On some Android devices the state change event can be delayed,
            // leaving the server list visible and drawn above the dialog.
            if (_loginDialog != null)
            {
                _loginDialog.Visible = true;
                _loginDialog.BringToFront();
                _loginDialog.FocusUsername();
            }

            // Proactively hide server selection UI right away to avoid overlap if the
            // connection state change is delayed (observed on Android builds).
            if (_serverList != null) _serverList.Visible = false;
            if (_nonEventGroup != null) _nonEventGroup.Visible = false;
            if (_eventGroup != null) _eventGroup.Visible = false;
        }

        // --- Helper Methods ---
        private void UpdateStatusLabel(ClientConnectionState state)
        {
            MuGame.ScheduleOnMainThread(() =>
            {
                if (_statusLabel == null) return;
                if (!Localization.Loc.IsChinese)
                {
                    _statusLabel.Text = $"Status: {state}";
                    return;
                }
                string zh = state switch
                {
                    ClientConnectionState.Initial => "初始化中",
                    ClientConnectionState.ConnectingToConnectServer => "正在连接登录服...",
                    ClientConnectionState.ConnectedToConnectServer => "已连接登录服",
                    ClientConnectionState.RequestingServerList => "正在获取服务器列表...",
                    ClientConnectionState.ReceivedServerList => "请选择服务器线路",
                    ClientConnectionState.RequestingConnectionInfo => "正在获取游戏服地址...",
                    ClientConnectionState.ConnectingToGameServer => "正在连接游戏服...",
                    ClientConnectionState.ConnectedToGameServer => "已连接游戏服，请输入账号密码",
                    ClientConnectionState.Authenticating => "正在验证账号...",
                    ClientConnectionState.SelectingCharacter => "正在进入角色选择...",
                    ClientConnectionState.InGame => "游戏中",
                    ClientConnectionState.Disconnected => "已断开连接",
                    _ => state.ToString()
                };
                _statusLabel.Text = $"状态：{zh}";
            });
        }
    }
}
