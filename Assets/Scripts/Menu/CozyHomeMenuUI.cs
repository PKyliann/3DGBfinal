using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using CozyMenu.LanRooms;

namespace CozyMenu
{
	internal sealed class CozyHomeMenuUI : MonoBehaviour
	{
		private enum Page
		{
			Main,
			Multiplayer,
			Settings
		}

		private GameObject _root;
		private Canvas _canvas;
		private CanvasGroup _canvasGroup;
		private AudioSource _uiAudio;
		private RectTransform _overlayRoot;
		private GameObject _mainPage;
		private GameObject _multiPage;
		private GameObject _settingsPage;

		private Text _multiStatusText;
		private RectTransform _roomsListContent;
		private InputField _playerNameInput;
		private InputField _joinPasswordInput;
		private GameObject _joinPasswordRow;
		private GameObject _hostSetupPanel;
		private GameObject _hostLobbyPanel;
		private Text _hostLobbyHeaderText;
		private RectTransform _hostPlayersListContent;
		private Button _hostPlayButton;
		private float _nextHostLobbyRefreshAt;
		private float _nextClientLobbyRefreshAt;
		private bool _clientRosterDirty;
		private string _pendingStartScene;
		private bool _pendingStartDirty;
		private int _pendingStartPort;

		private GameObject _clientLobbyPanel;
		private Text _clientLobbyHeaderText;
		private RectTransform _clientPlayersListContent;
		private Button _clientReadyButton;
		private bool _clientReady;
		private string _clientRoomName;
		private int _clientRoomMaxPlayers;

		private GameObject _passwordPopup;
		private InputField _passwordPopupInput;
		private Button _passwordPopupOk;
		private Button _passwordPopupCancel;
		private bool _joining;
		private InputField _hostRoomNameInput;
		private InputField _hostPasswordInput;
		private Toggle _hostPrivateToggle;
		private Text _hostMaxPlayersText;
		private int _hostMaxPlayers = 4;

		private Text _resolutionValue;
		private Dropdown _resolutionDropdown;
		private Dropdown _windowModeDropdown;
		private Toggle _fullscreenToggle;
		private Slider _volumeSlider;
		private Text _volumeValue;

		private readonly List<(int w, int h, int rr)> _resolutions = new();
		private int _resolutionIndex;

		private Page _currentPage;
		private bool _built;

		private LanRoomDiscovery _discovery;
		private LanRoomHost _host;
		private LanRoomClient _client;
		private LanRoomInfo? _selectedRoom;

		private float _nextRoomsRefreshAt;
		private float _nextAnnounceAt;
		private string _roomsUiHash = "";

		public void BuildIfNeeded()
		{
			if (_built) return;
			_built = true;

			EnsureEventSystem();

			_root = new GameObject("CozyHomeMenuUIRoot");
			_root.transform.SetParent(transform, false);
			_root.hideFlags = HideFlags.DontSave;

			_uiAudio = _root.AddComponent<AudioSource>();
			_uiAudio.playOnAwake = false;
			_uiAudio.loop = false;
			_uiAudio.spatialBlend = 0f;
			CozyUIHoverSound.Ensure(_uiAudio);

			_canvas = _root.AddComponent<Canvas>();
			_canvas.renderMode = RenderMode.ScreenSpaceOverlay;
			_canvas.sortingOrder = 1000;
			_root.AddComponent<GraphicRaycaster>();

			var scaler = _root.AddComponent<CanvasScaler>();
			scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
			scaler.referenceResolution = new Vector2(1920, 1080);
			scaler.matchWidthOrHeight = 0.5f;

			_canvasGroup = _root.AddComponent<CanvasGroup>();
			_canvasGroup.alpha = 1;
			_canvasGroup.interactable = true;
			_canvasGroup.blocksRaycasts = true;

			// Full-screen overlay layer for popups (must NOT be under any LayoutGroup).
			var overlayGo = new GameObject("CozyOverlay");
			overlayGo.transform.SetParent(_root.transform, false);
			overlayGo.hideFlags = HideFlags.DontSave;
			_overlayRoot = overlayGo.AddComponent<RectTransform>();
			_overlayRoot.anchorMin = Vector2.zero;
			_overlayRoot.anchorMax = Vector2.one;
			_overlayRoot.offsetMin = Vector2.zero;
			_overlayRoot.offsetMax = Vector2.zero;

			BuildBackground(_root.transform);
			BuildPages(_root.transform);
			_overlayRoot.SetAsLastSibling();

			LoadAndApplySettings();

			_discovery = new LanRoomDiscovery(CozyHomeMenuConfig.DiscoveryPort);
			_client = new LanRoomClient();
			_client.RosterChanged += OnClientRosterChanged;
			_client.StartRequested += OnClientStartRequested;

			GoTo(Page.Main);
		}

		public void Show()
		{
			BuildIfNeeded();
			if (_root != null && !_root.activeSelf) _root.SetActive(true);
			if (_canvasGroup != null)
			{
				_canvasGroup.alpha = 1;
				_canvasGroup.interactable = true;
				_canvasGroup.blocksRaycasts = true;
			}
			if (_canvas != null) _canvas.enabled = true;
		}

		public void Hide()
		{
			if (_canvasGroup != null)
			{
				_canvasGroup.alpha = 0;
				_canvasGroup.interactable = false;
				_canvasGroup.blocksRaycasts = false;
			}
			if (_canvas != null) _canvas.enabled = false;
			if (_root != null && _root.activeSelf) _root.SetActive(false);
		}

		public void Teardown()
		{
			// Idempotent cleanup; safe to call multiple times.
			try { _host?.Dispose(); } catch { }
			try { _client?.Dispose(); } catch { }
			try { _discovery?.Dispose(); } catch { }
			_host = null;
			_client = null;
			_discovery = null;
			_selectedRoom = null;
			_discoveryStarted = false;

			if (_root != null)
			{
				Destroy(_root);
				_root = null;
			}

			_canvas = null;
			_canvasGroup = null;
			_mainPage = null;
			_multiPage = null;
			_settingsPage = null;
			_built = false;
		}

		private void OnDestroy()
		{
			// If we weren't explicitly torn down, do it now.
			Teardown();
		}

		private void OnClientRosterChanged()
		{
			// Called from a background Task; marshal to main thread by flagging refresh.
			_clientRosterDirty = true;
		}

		private void OnClientStartRequested(string scene, int port)
		{
			_pendingStartScene = scene;
			_pendingStartPort = port;
			_pendingStartDirty = true;
		}

		private System.Net.IPAddress _lastJoinedHost;

		private void Update()
		{
			if (!_built) return;
			if (_currentPage == Page.Multiplayer)
			{
				if (_pendingStartDirty && !string.IsNullOrWhiteSpace(_pendingStartScene))
				{
					_pendingStartDirty = false;
					var hostIp = _client?.ConnectedHost ?? _lastJoinedHost;
					if (hostIp == null && _selectedRoom.HasValue)
						hostIp = _selectedRoom.Value.Address;
					var port = _pendingStartPort;
					if (hostIp == null || port <= 0)
					{
						_multiStatusText.text = "Start failed: missing host address/port.";
						return;
					}

					CozyNetSession.BeginClient(_pendingStartScene, hostIp.ToString(), port);
					StartGameLocal(_pendingStartScene);
					return;
				}

				// On Windows, if both instances listen on the discovery UDP port, packets can be load-balanced.
				// When hosting, stop listening so the client instance reliably receives the host announcements.
				if (_host == null)
				{
					if (!_discoveryStarted)
					{
						_discoveryStarted = true;
						_discovery.StartListening();
					}

					// Actively probe for rooms (works even if UDP broadcast is filtered).
					_discovery?.TickProbe(Time.realtimeSinceStartup);
				}
				else
				{
					if (_discoveryStarted)
					{
						_discoveryStarted = false;
						_discovery.StopListening();
					}
				}

				if (_host != null && Time.realtimeSinceStartup >= _nextAnnounceAt)
				{
					_nextAnnounceAt = Time.realtimeSinceStartup + 1.0f;
					_host.TickAnnounce();
				}

				if (Time.realtimeSinceStartup >= _nextRoomsRefreshAt)
				{
					_nextRoomsRefreshAt = Time.realtimeSinceStartup + 3.0f;
					RefreshRoomsUI();
				}

				if (_host != null && Time.realtimeSinceStartup >= _nextHostLobbyRefreshAt)
				{
					_nextHostLobbyRefreshAt = Time.realtimeSinceStartup + 0.5f;
					RefreshHostLobbyUI();
				}

				if (_client != null && _client.IsConnected)
				{
					if (_clientRosterDirty || Time.realtimeSinceStartup >= _nextClientLobbyRefreshAt)
					{
						_clientRosterDirty = false;
						_nextClientLobbyRefreshAt = Time.realtimeSinceStartup + 0.5f;
						RefreshClientLobbyPanels();
						RefreshClientLobbyUI();
					}
				}
			}
		}

		private bool _discoveryStarted;

		private void GoTo(Page page)
		{
			_currentPage = page;
			SetActive(_mainPage, page == Page.Main);
			SetActive(_multiPage, page == Page.Multiplayer);
			SetActive(_settingsPage, page == Page.Settings);

			if (page == Page.Multiplayer)
			{
				_multiStatusText.text = "Searching for rooms on your LAN…";
				_nextRoomsRefreshAt = 0;
				_nextAnnounceAt = 0;
				_nextHostLobbyRefreshAt = 0;
				_roomsUiHash = "";
				RefreshJoinPasswordVisibility();
				RefreshHostPanels();
				RefreshClientLobbyPanels();
			}
		}

		private static void SetActive(GameObject go, bool active)
		{
			if (go != null && go.activeSelf != active) go.SetActive(active);
		}

		private void BuildBackground(Transform parent)
		{
			var bg = new GameObject("Background");
			bg.transform.SetParent(parent, false);
			var rt = bg.AddComponent<RectTransform>();
			rt.anchorMin = Vector2.zero;
			rt.anchorMax = Vector2.one;
			rt.offsetMin = Vector2.zero;
			rt.offsetMax = Vector2.zero;

			var raw = bg.AddComponent<RawImage>();
			raw.texture = BuildGradientTexture();
			raw.raycastTarget = false;

			var glow = new GameObject("Glow");
			glow.transform.SetParent(parent, false);
			var grt = glow.AddComponent<RectTransform>();
			grt.anchorMin = Vector2.zero;
			grt.anchorMax = Vector2.one;
			grt.offsetMin = Vector2.zero;
			grt.offsetMax = Vector2.zero;
			var glowImg = glow.AddComponent<RawImage>();
			glowImg.texture = CozySpriteFactory.SoftRadialGlow(256);
			glowImg.color = new Color(0.72f, 0.56f, 0.86f, 0.18f);
			glowImg.raycastTarget = false;

			var vignette = new GameObject("Vignette");
			vignette.transform.SetParent(parent, false);
			var vrt = vignette.AddComponent<RectTransform>();
			vrt.anchorMin = Vector2.zero;
			vrt.anchorMax = Vector2.one;
			vrt.offsetMin = Vector2.zero;
			vrt.offsetMax = Vector2.zero;
			var img = vignette.AddComponent<Image>();
			img.sprite = CozySpriteFactory.RoundedRect(64, 18);
			img.type = Image.Type.Sliced;
			img.color = new Color(0f, 0f, 0f, 0.28f);
			img.raycastTarget = false;
		}

		private static Texture2D BuildGradientTexture()
		{
			var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
			tex.wrapMode = TextureWrapMode.Clamp;
			tex.filterMode = FilterMode.Bilinear;

			// Cozy dusk palette.
			tex.SetPixel(0, 0, new Color(0.06f, 0.08f, 0.14f, 1f));
			tex.SetPixel(1, 0, new Color(0.10f, 0.10f, 0.20f, 1f));
			tex.SetPixel(0, 1, new Color(0.14f, 0.10f, 0.18f, 1f));
			tex.SetPixel(1, 1, new Color(0.18f, 0.14f, 0.22f, 1f));
			tex.Apply();
			return tex;
		}

		private void BuildPages(Transform parent)
		{
			_mainPage = BuildMainPage(parent);
			_multiPage = BuildMultiplayerPage(parent);
			_settingsPage = BuildSettingsPage(parent);
		}

		private GameObject BuildMainPage(Transform parent)
		{
			var page = CreateFullScreenPage(parent, "MainPage");

			var center = CreatePanel(page.transform, "CenterCard", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(840, 520));
			var vlg = center.AddComponent<VerticalLayoutGroup>();
			vlg.padding = new RectOffset(54, 54, 52, 52);
			vlg.spacing = 18;
			vlg.childAlignment = TextAnchor.UpperCenter;
			vlg.childControlHeight = true;
			vlg.childControlWidth = true;
			vlg.childForceExpandHeight = false;
			vlg.childForceExpandWidth = true;

			CreateSpacer(center.transform, 6);
			CreateText(center.transform, "Title", "3DGB", 54, FontStyle.Bold, new Color(0.96f, 0.94f, 0.98f, 1f), TextAnchor.MiddleCenter);
			CreateText(center.transform, "Subtitle", "A cozy survival adventure", 20, FontStyle.Italic, new Color(0.85f, 0.84f, 0.92f, 0.95f), TextAnchor.MiddleCenter);
			CreateSpacer(center.transform, 22);

			CreateMenuButton(center.transform, "SOLO", () => LoadScene(CozyHomeMenuConfig.SoloSceneName));
			CreateMenuButton(center.transform, "MULTIPLAYER", () => GoTo(Page.Multiplayer));
			CreateMenuButton(center.transform, "SETTINGS", () => GoTo(Page.Settings));

			return page;
		}

		private GameObject BuildMultiplayerPage(Transform parent)
		{
			var page = CreateFullScreenPage(parent, "MultiplayerPage");
			var card = CreatePanel(page.transform, "MultiplayerCard", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(1120, 680));

			var rootLayout = card.AddComponent<VerticalLayoutGroup>();
			rootLayout.padding = new RectOffset(44, 44, 40, 40);
			rootLayout.spacing = 16;
			rootLayout.childAlignment = TextAnchor.UpperCenter;
			rootLayout.childForceExpandHeight = false;
			rootLayout.childControlHeight = true;
			rootLayout.childForceExpandWidth = true;

			CreateText(card.transform, "Header", "MULTIPLAYER", 36, FontStyle.Bold, new Color(0.96f, 0.94f, 0.98f, 1f), TextAnchor.MiddleCenter);
			_multiStatusText = CreateText(card.transform, "Status", "", 18, FontStyle.Normal, new Color(0.85f, 0.84f, 0.92f, 0.95f), TextAnchor.MiddleCenter);

			var body = new GameObject("Body");
			body.transform.SetParent(card.transform, false);
			var bodyRt = body.AddComponent<RectTransform>();
			bodyRt.sizeDelta = new Vector2(0, 520);
			var hlg = body.AddComponent<HorizontalLayoutGroup>();
			hlg.spacing = 18;
			hlg.childForceExpandHeight = true;
			hlg.childForceExpandWidth = true;
			hlg.childAlignment = TextAnchor.UpperCenter;

			BuildRoomsList(body.transform);
			BuildHostJoinPanel(body.transform);

			var footer = new GameObject("Footer");
			footer.transform.SetParent(card.transform, false);
			var frt = footer.AddComponent<RectTransform>();
			frt.sizeDelta = new Vector2(0, 64);
			var fh = footer.AddComponent<HorizontalLayoutGroup>();
			fh.childAlignment = TextAnchor.MiddleCenter;
			fh.spacing = 14;
			fh.childForceExpandWidth = false;
			fh.childForceExpandHeight = true;

			CreateSmallButton(footer.transform, "Back", () => GoTo(Page.Main));
			CreateSmallButton(footer.transform, "Refresh", () => RefreshRoomsUI(force: true));

			return page;
		}

		private void BuildRoomsList(Transform parent)
		{
			var listPanel = CreatePanel(parent, "RoomsPanel", new Vector2(0, 1), new Vector2(0, 1), new Vector2(560, 520));
			var v = listPanel.AddComponent<VerticalLayoutGroup>();
			v.padding = new RectOffset(22, 22, 18, 18);
			v.spacing = 10;
			v.childAlignment = TextAnchor.UpperCenter;
			v.childForceExpandWidth = true;
			v.childForceExpandHeight = false;

			CreateText(listPanel.transform, "RoomsTitle", "Rooms", 22, FontStyle.Bold, new Color(0.96f, 0.94f, 0.98f, 1f), TextAnchor.MiddleCenter);

			var scroll = CreateScrollView(listPanel.transform, out _roomsListContent);
			var le = scroll.GetComponent<LayoutElement>();
			le.preferredHeight = 420;
		}

		private void BuildHostJoinPanel(Transform parent)
		{
			var panel = CreatePanel(parent, "HostJoinPanel", new Vector2(1, 1), new Vector2(1, 1), new Vector2(500, 520));
			var v = panel.AddComponent<VerticalLayoutGroup>();
			v.padding = new RectOffset(22, 22, 18, 18);
			v.spacing = 10;
			v.childAlignment = TextAnchor.UpperCenter;
			v.childForceExpandWidth = true;
			v.childForceExpandHeight = false;

			CreateText(panel.transform, "JoinTitle", "Join", 22, FontStyle.Bold, new Color(0.96f, 0.94f, 0.98f, 1f), TextAnchor.MiddleCenter);

			_playerNameInput = CreateInput(panel.transform, "Player Name", Mathf.Min(CozyHomeMenuConfig.MaxPlayerNameLength, 16), false);
			_playerNameInput.text = string.IsNullOrWhiteSpace(_playerNameInput.text) ? ("Player" + UnityEngine.Random.Range(10, 999)) : _playerNameInput.text;

			_joinPasswordRow = new GameObject("JoinPasswordRow");
			_joinPasswordRow.transform.SetParent(panel.transform, false);
			var jpr = _joinPasswordRow.AddComponent<VerticalLayoutGroup>();
			jpr.childAlignment = TextAnchor.UpperCenter;
			jpr.childForceExpandWidth = true;
			jpr.childForceExpandHeight = false;
			jpr.spacing = 6;
			_joinPasswordInput = CreateInput(_joinPasswordRow.transform, "Room Password", 32, true);
			SetActive(_joinPasswordRow, false); // password handled via popup

			CreateSmallButton(panel.transform, "Join Selected Room", JoinSelectedRoom);
			CreateSpacer(panel.transform, 10);

			_hostSetupPanel = new GameObject("HostSetup");
			_hostSetupPanel.transform.SetParent(panel.transform, false);
			var hsv = _hostSetupPanel.AddComponent<VerticalLayoutGroup>();
			hsv.childAlignment = TextAnchor.UpperCenter;
			hsv.childForceExpandWidth = true;
			hsv.childForceExpandHeight = false;
			hsv.spacing = 10;

			CreateText(_hostSetupPanel.transform, "HostTitle", "Host", 22, FontStyle.Bold, new Color(0.96f, 0.94f, 0.98f, 1f), TextAnchor.MiddleCenter);
			_hostRoomNameInput = CreateInput(_hostSetupPanel.transform, "Room Name", CozyHomeMenuConfig.MaxRoomNameLength, false);
			_hostRoomNameInput.text = "Cozy Room";

			_hostPrivateToggle = CreateToggle(_hostSetupPanel.transform, "Private Room", false);
			_hostPasswordInput = CreateInput(_hostSetupPanel.transform, "Room Password", 32, true);

			var maxRow = new GameObject("MaxPlayersRow");
			maxRow.transform.SetParent(_hostSetupPanel.transform, false);
			var h = maxRow.AddComponent<HorizontalLayoutGroup>();
			h.childAlignment = TextAnchor.MiddleCenter;
			h.spacing = 10;
			h.childForceExpandHeight = false;
			h.childForceExpandWidth = false;

			CreateTinyButton(maxRow.transform, "-", () => { _hostMaxPlayers = Mathf.Max(2, _hostMaxPlayers - 1); _hostMaxPlayersText.text = $"Max Players: {_hostMaxPlayers}"; });
			_hostMaxPlayersText = CreateText(maxRow.transform, "MaxPlayers", $"Max Players: {_hostMaxPlayers}", 18, FontStyle.Normal, new Color(0.90f, 0.90f, 0.96f, 1f), TextAnchor.MiddleCenter);
			CreateTinyButton(maxRow.transform, "+", () => { _hostMaxPlayers = Mathf.Min(16, _hostMaxPlayers + 1); _hostMaxPlayersText.text = $"Max Players: {_hostMaxPlayers}"; });

			CreateSmallButton(_hostSetupPanel.transform, "Host Room", HostRoom);

			_hostLobbyPanel = new GameObject("HostLobby");
			_hostLobbyPanel.transform.SetParent(panel.transform, false);
			var hlv = _hostLobbyPanel.AddComponent<VerticalLayoutGroup>();
			hlv.childAlignment = TextAnchor.UpperCenter;
			hlv.childForceExpandWidth = true;
			hlv.childForceExpandHeight = false;
			hlv.spacing = 10;

			_hostLobbyHeaderText = CreateText(_hostLobbyPanel.transform, "LobbyHeader", "Hosting…", 20, FontStyle.Bold, new Color(0.92f, 0.92f, 0.98f, 1f), TextAnchor.MiddleCenter);
			var scroll = CreateScrollView(_hostLobbyPanel.transform, out _hostPlayersListContent);
			var le = scroll.GetComponent<LayoutElement>();
			le.preferredHeight = 160;
			_hostPlayButton = CreateSmallButton(_hostLobbyPanel.transform, "PLAY", HostPressPlay);
			CreateSmallButton(_hostLobbyPanel.transform, "Stop Hosting", StopHosting);

			_clientLobbyPanel = new GameObject("ClientLobby");
			_clientLobbyPanel.transform.SetParent(panel.transform, false);
			var clv = _clientLobbyPanel.AddComponent<VerticalLayoutGroup>();
			clv.childAlignment = TextAnchor.UpperCenter;
			clv.childForceExpandWidth = true;
			clv.childForceExpandHeight = false;
			clv.spacing = 10;
			_clientLobbyHeaderText = CreateText(_clientLobbyPanel.transform, "ClientLobbyHeader", "Joined…", 20, FontStyle.Bold, new Color(0.92f, 0.92f, 0.98f, 1f), TextAnchor.MiddleCenter);
			var cscroll = CreateScrollView(_clientLobbyPanel.transform, out _clientPlayersListContent);
			var cle = cscroll.GetComponent<LayoutElement>();
			cle.preferredHeight = 160;
			_clientReadyButton = CreateSmallButton(_clientLobbyPanel.transform, "Ready", ToggleClientReady);
			SetActive(_clientLobbyPanel, false);

			BuildPasswordPopup(_overlayRoot != null ? _overlayRoot.transform : panel.transform);

			RefreshHostPanels();
			RefreshClientLobbyPanels();
		}

		private void BuildPasswordPopup(Transform parent)
		{
			if (_passwordPopup != null) return;
			_passwordPopup = new GameObject("PasswordPopup");
			_passwordPopup.transform.SetParent(parent, false);
			var rt = _passwordPopup.AddComponent<RectTransform>();
			rt.anchorMin = Vector2.zero;
			rt.anchorMax = Vector2.one;
			rt.offsetMin = Vector2.zero;
			rt.offsetMax = Vector2.zero;
			_passwordPopup.transform.SetAsLastSibling();
			var bg = _passwordPopup.AddComponent<Image>();
			bg.sprite = BuiltinSprite("UI/Skin/Background.psd");
			bg.type = Image.Type.Sliced;
			bg.color = new Color(0f, 0f, 0f, 0.55f);
			bg.raycastTarget = true;

			var cg = _passwordPopup.AddComponent<CanvasGroup>();
			cg.interactable = true;
			cg.blocksRaycasts = true;

			var card = CreatePanel(_passwordPopup.transform, "PopupCard", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(520, 260));
			var v = card.AddComponent<VerticalLayoutGroup>();
			v.padding = new RectOffset(28, 28, 24, 24);
			v.spacing = 12;
			v.childAlignment = TextAnchor.UpperCenter;
			v.childForceExpandWidth = true;
			v.childForceExpandHeight = false;

			CreateText(card.transform, "PopupTitle", "Room Password", 22, FontStyle.Bold, new Color(0.96f, 0.94f, 0.98f, 1f), TextAnchor.MiddleCenter);
			_passwordPopupInput = CreateInput(card.transform, "Enter password", 32, true);

			var row = new GameObject("PopupButtons");
			row.transform.SetParent(card.transform, false);
			var h = row.AddComponent<HorizontalLayoutGroup>();
			h.childAlignment = TextAnchor.MiddleCenter;
			h.spacing = 14;
			h.childForceExpandWidth = false;
			h.childForceExpandHeight = false;
			_passwordPopupOk = CreateSmallButton(row.transform, "OK", ConfirmPasswordPopup);
			_passwordPopupCancel = CreateSmallButton(row.transform, "Cancel", HidePasswordPopup);

			SetActive(_passwordPopup, false);
		}

		private GameObject BuildSettingsPage(Transform parent)
		{
			var page = CreateFullScreenPage(parent, "SettingsPage");
			var card = CreatePanel(page.transform, "SettingsCard", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(980, 640));

			var v = card.AddComponent<VerticalLayoutGroup>();
			v.padding = new RectOffset(44, 44, 40, 40);
			v.spacing = 16;
			v.childAlignment = TextAnchor.UpperCenter;
			v.childForceExpandWidth = true;
			v.childForceExpandHeight = false;

			CreateText(card.transform, "Header", "SETTINGS", 36, FontStyle.Bold, new Color(0.96f, 0.94f, 0.98f, 1f), TextAnchor.MiddleCenter);
			CreateSpacer(card.transform, 8);

			BuildResolutionRow(card.transform);
			_fullscreenToggle = CreateToggle(card.transform, "Fullscreen", Screen.fullScreen);

			BuildVolumeRow(card.transform);

			CreateSpacer(card.transform, 10);
			var footer = new GameObject("Footer");
			footer.transform.SetParent(card.transform, false);
			var fh = footer.AddComponent<HorizontalLayoutGroup>();
			fh.childAlignment = TextAnchor.MiddleCenter;
			fh.spacing = 14;
			fh.childForceExpandWidth = false;
			fh.childForceExpandHeight = false;

			CreateSmallButton(footer.transform, "Apply", ApplySettings);
			CreateSmallButton(footer.transform, "Back", () => GoTo(Page.Main));

			return page;
		}

		private void BuildResolutionRow(Transform parent)
		{
			RefreshResolutions();
			BuildWindowModeRow(parent);

			var row = new GameObject("ResolutionRow");
			row.transform.SetParent(parent, false);
			var h = row.AddComponent<HorizontalLayoutGroup>();
			h.childAlignment = TextAnchor.MiddleCenter;
			h.spacing = 12;
			h.childForceExpandWidth = false;
			h.childForceExpandHeight = false;

			CreateText(row.transform, "ResLabel", "Resolution", 20, FontStyle.Bold, new Color(0.92f, 0.92f, 0.98f, 1f), TextAnchor.MiddleCenter);

			_resolutionDropdown = CreateDropdown(row.transform, GetResolutionOptions(), _resolutionIndex);
			var le = _resolutionDropdown.gameObject.AddComponent<LayoutElement>();
			le.preferredWidth = 420;
			le.preferredHeight = 44;
			_resolutionDropdown.onValueChanged.AddListener(i =>
			{
				_resolutionIndex = Mathf.Clamp(i, 0, _resolutions.Count - 1);
			});
		}

		private void BuildWindowModeRow(Transform parent)
		{
			var row = new GameObject("WindowModeRow");
			row.transform.SetParent(parent, false);
			var h = row.AddComponent<HorizontalLayoutGroup>();
			h.childAlignment = TextAnchor.MiddleCenter;
			h.spacing = 12;
			h.childForceExpandWidth = false;
			h.childForceExpandHeight = false;

			CreateText(row.transform, "ModeLabel", "Window Mode", 20, FontStyle.Bold, new Color(0.92f, 0.92f, 0.98f, 1f), TextAnchor.MiddleCenter);

			var options = new List<string>
			{
				"Windowed",
				"Fullscreen Window",
				"Exclusive Fullscreen",
			};

			_windowModeDropdown = CreateDropdown(row.transform, options, GetCurrentModeIndex());
			var le = _windowModeDropdown.gameObject.AddComponent<LayoutElement>();
			le.preferredWidth = 420;
			le.preferredHeight = 44;
		}

		private void BuildVolumeRow(Transform parent)
		{
			var row = new GameObject("VolumeRow");
			row.transform.SetParent(parent, false);
			var v = row.AddComponent<VerticalLayoutGroup>();
			v.childAlignment = TextAnchor.UpperCenter;
			v.spacing = 8;
			v.childForceExpandWidth = true;
			v.childForceExpandHeight = false;

			var labelRow = new GameObject("VolumeLabelRow");
			labelRow.transform.SetParent(row.transform, false);
			var hl = labelRow.AddComponent<HorizontalLayoutGroup>();
			hl.childAlignment = TextAnchor.MiddleCenter;
			hl.spacing = 12;
			hl.childForceExpandWidth = false;
			hl.childForceExpandHeight = false;

			CreateText(labelRow.transform, "VolLabel", "Master Volume", 20, FontStyle.Bold, new Color(0.92f, 0.92f, 0.98f, 1f), TextAnchor.MiddleCenter);
			_volumeValue = CreateText(labelRow.transform, "VolValue", "100%", 18, FontStyle.Normal, new Color(0.90f, 0.90f, 0.96f, 1f), TextAnchor.MiddleCenter);

			_volumeSlider = CreateSlider(row.transform, 0f, 1f, AudioListener.volume);
			_volumeSlider.onValueChanged.AddListener(vv =>
			{
				AudioListener.volume = vv;
				_volumeValue.text = $"{Mathf.RoundToInt(vv * 100f)}%";
			});
		}

		private void LoadScene(string sceneName)
		{
			StopHosting();
			Hide();
			SceneManager.LoadScene(sceneName);
		}

		private void RefreshRoomsUI(bool force = false)
		{
			if (_roomsListContent == null) return;

			var rooms = _discovery?.GetRooms() ?? Array.Empty<LanRoomInfo>();
			var sorted = rooms.OrderByDescending(r => r.Players).ThenBy(r => r.IsPrivate).ThenBy(r => r.Name).ToList();
			var newHash = BuildRoomsHash(sorted);
			if (!force && string.Equals(newHash, _roomsUiHash, StringComparison.Ordinal))
			{
				// Still update host lobby text even if room list didn't change.
				RefreshHostLobbyUI();
				return;
			}
			_roomsUiHash = newHash;

			foreach (Transform child in _roomsListContent)
				Destroy(child.gameObject);

			if (sorted.Count == 0)
			{
				_multiStatusText.text = _host == null
					? "No rooms found yet. Ask a friend to host, or host one yourself."
					: $"Hosting: {_host.RoomName} ({_host.ConnectedPlayers}/{_host.MaxPlayers})";
				return;
			}

			_multiStatusText.text = _host == null
				? $"Found {sorted.Count} room(s). Select one to join."
				: $"Found {sorted.Count} room(s). Hosting: {_host.RoomName} ({_host.ConnectedPlayers}/{_host.MaxPlayers})";

			foreach (var room in sorted)
				CreateRoomRow(_roomsListContent, room);

			// Keep selection if still available.
			if (_selectedRoom.HasValue)
			{
				var selectedId = _selectedRoom.Value.RoomId;
				var idx = sorted.FindIndex(r => r.RoomId == selectedId);
				_selectedRoom = idx >= 0 ? sorted[idx] : (LanRoomInfo?)null;
				RefreshJoinPasswordVisibility();
			}

			RefreshHostLobbyUI();
		}

		private static string BuildRoomsHash(List<LanRoomInfo> rooms)
		{
			if (rooms == null || rooms.Count == 0) return "";
			// Small stable signature to avoid rebuilding UI every tick.
			var sb = new System.Text.StringBuilder(rooms.Count * 24);
			for (var i = 0; i < rooms.Count; i++)
			{
				var r = rooms[i];
				sb.Append(r.RoomId).Append('|').Append(r.Players).Append('|').Append(r.MaxPlayers).Append('|').Append(r.IsPrivate ? '1' : '0').Append('|');
			}
			return sb.ToString();
		}

		private void CreateRoomRow(RectTransform parent, LanRoomInfo room)
		{
			var row = new GameObject("RoomRow");
			row.transform.SetParent(parent, false);
			var bg = row.AddComponent<Image>();
			bg.sprite = BuiltinSprite("UI/Skin/Background.psd");
			bg.type = Image.Type.Sliced;
			bg.color = room.IsPrivate ? new Color(0.25f, 0.20f, 0.30f, 0.40f) : new Color(0.20f, 0.24f, 0.34f, 0.35f);

			var rt = row.GetComponent<RectTransform>();
			rt.sizeDelta = new Vector2(0, 64);
			var h = row.AddComponent<HorizontalLayoutGroup>();
			h.padding = new RectOffset(14, 14, 10, 10);
			h.spacing = 10;
			h.childAlignment = TextAnchor.MiddleLeft;
			h.childForceExpandWidth = true;
			h.childForceExpandHeight = true;

			var labelText = room.IsPrivate
				? $"[LOCKED] {room.Name}  -  {room.Players}/{room.MaxPlayers}"
				: $"{room.Name}  -  {room.Players}/{room.MaxPlayers}";
			var label = CreateText(row.transform, "Label", labelText, 18, FontStyle.Normal, new Color(0.94f, 0.94f, 0.98f, 1f), TextAnchor.MiddleLeft);

			var selectBtn = CreateTinyButton(row.transform, "Select", () =>
			{
				OnRoomSelected(room);
			});

			var le = selectBtn.gameObject.AddComponent<LayoutElement>();
			le.preferredWidth = 110;
		}

		private void OnRoomSelected(LanRoomInfo room)
		{
			_selectedRoom = room;
			_multiStatusText.text = room.IsPrivate
				? $"Selected: {room.Name} ({room.Players}/{room.MaxPlayers}) - Private room, enter password."
				: $"Selected: {room.Name} ({room.Players}/{room.MaxPlayers})";
			RefreshJoinPasswordVisibility();
			if (_host == null && room.IsPrivate)
				ShowPasswordPopup(room.Name);
		}

		private void RefreshJoinPasswordVisibility()
		{
			var show = _selectedRoom.HasValue && _selectedRoom.Value.IsPrivate;
			if (_joinPasswordRow != null) SetActive(_joinPasswordRow, false); // popup handles this
			if (!show && _joinPasswordInput != null) _joinPasswordInput.text = "";
		}

		private void ShowPasswordPopup(string roomName)
		{
			if (_passwordPopup == null) return;
			SetActive(_passwordPopup, true);
			_passwordPopup.transform.SetAsLastSibling();
			if (_passwordPopupInput != null)
			{
				_passwordPopupInput.text = _joinPasswordInput != null ? _joinPasswordInput.text : "";
				if (EventSystem.current != null)
					EventSystem.current.SetSelectedGameObject(_passwordPopupInput.gameObject);
			}
		}

		private void HidePasswordPopup()
		{
			if (_passwordPopup == null) return;
			SetActive(_passwordPopup, false);
		}

		private void ConfirmPasswordPopup()
		{
			if (_joinPasswordInput != null && _passwordPopupInput != null)
				_joinPasswordInput.text = (_passwordPopupInput.text ?? "").Trim();
			HidePasswordPopup();

			// Auto-join after entering password.
			if (!_joining && _host == null && _selectedRoom.HasValue && _selectedRoom.Value.IsPrivate)
			{
				JoinSelectedRoom();
			}
		}

		private async void JoinSelectedRoom()
		{
			if (_joining) return;
			if (!_selectedRoom.HasValue)
			{
				_multiStatusText.text = "Select a room first.";
				return;
			}

			var room = _selectedRoom.Value;
			var playerName = (_playerNameInput?.text ?? "Player").Trim();
			if (playerName.Length == 0) playerName = "Player";
			if (playerName.Length > CozyHomeMenuConfig.MaxPlayerNameLength)
				playerName = playerName.Substring(0, CozyHomeMenuConfig.MaxPlayerNameLength);

			var password = (_joinPasswordInput?.text ?? "").Trim();
			if (room.IsPrivate && string.IsNullOrWhiteSpace(password))
			{
				_multiStatusText.text = "This room is private. Please enter the room password.";
				ShowPasswordPopup(room.Name);
				return;
			}
			if (!room.IsPrivate) password = "";

			_multiStatusText.text = $"Joining {room.Name}…";
			_joining = true;
			var ok = await _client.ConnectAsync(room.Address, room.Port, playerName, password);
			_joining = false;
			if (!ok)
			{
				_multiStatusText.text = $"Join failed: {_client.LastError}";
				return;
			}

			_clientRoomName = room.Name;
			_clientRoomMaxPlayers = room.MaxPlayers;
			_lastJoinedHost = _client?.ConnectedHost ?? room.Address;
			_multiStatusText.text = $"Connected. {_client.LastWelcome}";
			RefreshClientLobbyPanels();
			RefreshClientLobbyUI();
		}

		private void HostRoom()
		{
			StopHosting();

			var roomName = (_hostRoomNameInput?.text ?? "Room").Trim();
			if (roomName.Length == 0) roomName = "Room";
			if (roomName.Length > CozyHomeMenuConfig.MaxRoomNameLength)
				roomName = roomName.Substring(0, CozyHomeMenuConfig.MaxRoomNameLength);

			var password = (_hostPasswordInput?.text ?? "").Trim();
			var isPrivate = (_hostPrivateToggle != null && _hostPrivateToggle.isOn) || !string.IsNullOrEmpty(password);
			if (!isPrivate) password = "";
			var hostName = (_playerNameInput?.text ?? "Host").Trim();

			// Pick a TCP port that is free on this machine so you can run multiple instances.
			var tcpPort = FindAvailableTcpPort(CozyHomeMenuConfig.DefaultRoomPort, 24);
			_host = new LanRoomHost(CozyHomeMenuConfig.DiscoveryPort, tcpPort);
			try
			{
				_host.Start(roomName, _hostMaxPlayers, isPrivate, password, hostName);
				_nextAnnounceAt = 0;
				_nextHostLobbyRefreshAt = 0;
				_multiStatusText.text = $"Hosting: {roomName} ({_host.ConnectedPlayers}/{_host.MaxPlayers})";
				RefreshHostPanels();
				RefreshHostLobbyUI();
				RefreshJoinPasswordVisibility();
				// Stop listening on the host instance to avoid consuming discovery broadcasts.
				if (_discoveryStarted)
				{
					_discoveryStarted = false;
					_discovery.StopListening();
				}
			}
			catch (Exception ex)
			{
				_multiStatusText.text = "Failed to host: " + ex.Message;
				StopHosting();
			}
		}

		private static int FindAvailableTcpPort(int startPort, int attempts)
		{
			attempts = Mathf.Clamp(attempts, 1, 256);
			for (var i = 0; i < attempts; i++)
			{
				var port = startPort + i;
				System.Net.Sockets.TcpListener l = null;
				try
				{
					l = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, port);
					l.Start();
					return port;
				}
				catch
				{
					// try next
				}
				finally
				{
					try { l?.Stop(); } catch { }
				}
			}
			return startPort;
		}

		private void StopHosting()
		{
			try { _host?.Dispose(); } catch { }
			_host = null;
			RefreshHostPanels();
			RefreshRoomsUI(force: true);
		}

		private void RefreshHostPanels()
		{
			var hosting = _host != null;
			if (_hostSetupPanel != null) SetActive(_hostSetupPanel, !hosting);
			if (_hostLobbyPanel != null) SetActive(_hostLobbyPanel, hosting);
		}

		private void RefreshClientLobbyPanels()
		{
			var joined = _host == null && _client != null && _client.IsConnected;
			if (_clientLobbyPanel != null) SetActive(_clientLobbyPanel, joined);
			// If joined as client, hide host setup to avoid confusion.
			if (_hostSetupPanel != null) SetActive(_hostSetupPanel, _host == null && !joined);
			if (_hostLobbyPanel != null) SetActive(_hostLobbyPanel, _host != null);
		}

		private void ToggleClientReady()
		{
			_clientReady = !_clientReady;
			_client?.SendReady(_clientReady);
			if (_clientReadyButton != null)
			{
				var t = _clientReadyButton.GetComponentInChildren<Text>();
				if (t != null) t.text = _clientReady ? "Ready (ON)" : "Ready";
			}
		}

		private void RefreshClientLobbyUI()
		{
			if (_client == null || !_client.IsConnected) return;
			if (_clientLobbyHeaderText != null)
			{
				var mp = _client.LobbyMaxPlayers > 0 ? _client.LobbyMaxPlayers : _clientRoomMaxPlayers;
				_clientLobbyHeaderText.text = $"Joined: {_clientRoomName} ({Mathf.Max(1, _client.GetRosterSnapshot().Length)}/{Mathf.Max(1, mp)})";
			}

			if (_clientPlayersListContent == null) return;
			foreach (Transform child in _clientPlayersListContent)
				Destroy(child.gameObject);

			var names = _client.GetRosterSnapshot();
			var ready = _client.GetReadySnapshot();
			var max = _client.LobbyMaxPlayers > 0 ? _client.LobbyMaxPlayers : _clientRoomMaxPlayers;
			max = Mathf.Max(1, max);
			for (var i = 0; i < max; i++)
			{
				var text = i < names.Length ? names[i] : "(Empty Slot)";
				var col = i < names.Length ? new Color(0.92f, 0.92f, 0.98f, 1f) : new Color(0.92f, 0.92f, 0.98f, 0.55f);
				var isHost = i == 0;
				var isReady = i < ready.Length && ready[i];
				var suffix = isHost ? " (Host)" : (i < names.Length ? (isReady ? "  [READY]" : "") : "");
				CreateText(_clientPlayersListContent, "CP" + i, $"Slot {i + 1}: {text}{suffix}", 18, FontStyle.Normal, col, TextAnchor.MiddleLeft);
			}
		}

		private void RefreshHostLobbyUI()
		{
			if (_host == null) return;
			if (_hostLobbyHeaderText != null)
				_hostLobbyHeaderText.text = $"Hosting: {_host.RoomName} ({_host.ConnectedPlayers}/{_host.MaxPlayers})";

			if (_hostPlayersListContent == null) return;
			foreach (Transform child in _hostPlayersListContent)
				Destroy(child.gameObject);

			var snap = _host.GetRosterSnapshot();
			var names = snap.names;
			var ready = snap.ready;
			var max = Mathf.Max(1, snap.maxPlayers);
			for (var i = 0; i < max; i++)
			{
				var text = i < names.Length ? names[i] : "(Empty Slot)";
				var col = i < names.Length ? new Color(0.92f, 0.92f, 0.98f, 1f) : new Color(0.92f, 0.92f, 0.98f, 0.55f);
				var isHost = i == 0;
				var isReady = i < ready.Length && ready[i];
				var suffix = isHost ? " (Host)" : (i < names.Length ? (isReady ? "  [READY]" : "") : "");
				CreateText(_hostPlayersListContent, "P" + i, $"Slot {i + 1}: {text}{suffix}", 18, FontStyle.Normal, col, TextAnchor.MiddleLeft);
			}

			if (_hostPlayButton != null)
				_hostPlayButton.interactable = _host.ConnectedPlayers > 1 && _host.AreAllNonHostReady();
		}

		private void HostPressPlay()
		{
			if (_host == null) return;
			if (!(_host.ConnectedPlayers > 1 && _host.AreAllNonHostReady()))
			{
				if (_multiStatusText != null) _multiStatusText.text = "Waiting for players to be ready…";
				return;
			}

			var pool = CozyHomeMenuConfig.MultiplayerScenePool;
			if (pool == null || pool.Length == 0)
			{
				if (_multiStatusText != null) _multiStatusText.text = "No multiplayer scenes configured.";
				return;
			}

			var scene = pool[UnityEngine.Random.Range(0, pool.Length)];
			PlayerPrefs.SetString(CozyHomeMenuConfig.PlayerPrefs_LastMultiplayerScene, scene);
			PlayerPrefs.Save();

			var gamePort = _host.TcpPort;
			CozyNetSession.BeginHost(scene, gamePort);
			_host.BroadcastStart(scene, gamePort);
			StartGameLocal(scene);
		}

		private void StartGameLocal(string scene)
		{
			// Leave lobby networking behind. (This project does not implement gameplay netcode.)
			try { _client?.Dispose(); } catch { }
			try { _host?.Dispose(); } catch { }
			_host = null;
			_clientReady = false;
			Hide();
			SceneManager.LoadScene(scene);
		}

		private void RefreshResolutions()
		{
			_resolutions.Clear();
			var unique = new HashSet<string>();
			foreach (var r in Screen.resolutions)
			{
				var key = $"{r.width}x{r.height}@{r.refreshRateRatio.value:0}";
				if (!unique.Add(key)) continue;
				_resolutions.Add((r.width, r.height, Mathf.RoundToInt((float)r.refreshRateRatio.value)));
			}

			// Fallback list if platform doesn't report.
			if (_resolutions.Count == 0)
			{
				_resolutions.Add((1280, 720, 60));
				_resolutions.Add((1600, 900, 60));
				_resolutions.Add((1920, 1080, 60));
			}

			// Pick current.
			_resolutionIndex = 0;
			for (var i = 0; i < _resolutions.Count; i++)
			{
				if (_resolutions[i].w == Screen.width && _resolutions[i].h == Screen.height)
				{
					_resolutionIndex = i;
					break;
				}
			}
		}

		private string GetResolutionLabel()
		{
			if (_resolutions.Count == 0) return $"{Screen.width}x{Screen.height}";
			var r = _resolutions[Mathf.Clamp(_resolutionIndex, 0, _resolutions.Count - 1)];
			return $"{r.w}x{r.h} @ {r.rr}Hz";
		}

		private void PrevResolution()
		{
			if (_resolutions.Count == 0) return;
			_resolutionIndex = (_resolutionIndex - 1 + _resolutions.Count) % _resolutions.Count;
			_resolutionValue.text = GetResolutionLabel();
		}

		private void NextResolution()
		{
			if (_resolutions.Count == 0) return;
			_resolutionIndex = (_resolutionIndex + 1) % _resolutions.Count;
			_resolutionValue.text = GetResolutionLabel();
		}

		private void ApplySettings()
		{
			var modeIndex = _windowModeDropdown != null ? _windowModeDropdown.value : (_fullscreenToggle != null && _fullscreenToggle.isOn ? 1 : 0);
			var fsMode = modeIndex switch
			{
				0 => FullScreenMode.Windowed,
				1 => FullScreenMode.FullScreenWindow,
				_ => FullScreenMode.ExclusiveFullScreen,
			};

			var isFullscreen = fsMode != FullScreenMode.Windowed;
			var vol = _volumeSlider != null ? _volumeSlider.value : AudioListener.volume;
			AudioListener.volume = vol;

			if (_resolutions.Count > 0)
			{
				var r = _resolutions[Mathf.Clamp(_resolutionIndex, 0, _resolutions.Count - 1)];
				Screen.fullScreenMode = fsMode;
				Screen.SetResolution(r.w, r.h, isFullscreen);
				PlayerPrefs.SetString(CozyHomeMenuConfig.PlayerPrefs_Resolution, $"{r.w}x{r.h}@{r.rr}");
			}

			PlayerPrefs.SetInt(CozyHomeMenuConfig.PlayerPrefs_Fullscreen, isFullscreen ? 1 : 0);
			PlayerPrefs.SetInt("CozyMenu_WindowMode", modeIndex);
			PlayerPrefs.SetFloat(CozyHomeMenuConfig.PlayerPrefs_MasterVolume, vol);
			PlayerPrefs.Save();
		}

		private void LoadAndApplySettings()
		{
			var vol = PlayerPrefs.GetFloat(CozyHomeMenuConfig.PlayerPrefs_MasterVolume, 1f);
			AudioListener.volume = Mathf.Clamp01(vol);

			var modeIndex = PlayerPrefs.GetInt("CozyMenu_WindowMode", -1);
			if (modeIndex < 0)
				modeIndex = PlayerPrefs.GetInt(CozyHomeMenuConfig.PlayerPrefs_Fullscreen, Screen.fullScreen ? 1 : 0) == 1 ? 1 : 0;

			var fsMode = modeIndex switch
			{
				0 => FullScreenMode.Windowed,
				1 => FullScreenMode.FullScreenWindow,
				_ => FullScreenMode.ExclusiveFullScreen,
			};
			Screen.fullScreenMode = fsMode;
			Screen.fullScreen = fsMode != FullScreenMode.Windowed;

			// Best-effort restore resolution.
			var resKey = PlayerPrefs.GetString(CozyHomeMenuConfig.PlayerPrefs_Resolution, "");
			RefreshResolutions();
			if (!string.IsNullOrWhiteSpace(resKey))
			{
				for (var i = 0; i < _resolutions.Count; i++)
				{
					var r = _resolutions[i];
					var key = $"{r.w}x{r.h}@{r.rr}";
					if (string.Equals(key, resKey, StringComparison.Ordinal))
					{
						_resolutionIndex = i;
						break;
					}
				}
			}

			// Reflect loaded values into UI controls (once built).
			if (_volumeSlider != null) _volumeSlider.value = AudioListener.volume;
			if (_fullscreenToggle != null) _fullscreenToggle.isOn = Screen.fullScreen;
			if (_windowModeDropdown != null) _windowModeDropdown.value = GetCurrentModeIndex();
			if (_resolutionDropdown != null) _resolutionDropdown.value = Mathf.Clamp(_resolutionIndex, 0, Mathf.Max(0, _resolutions.Count - 1));
		}

		private int GetCurrentModeIndex()
		{
			return Screen.fullScreenMode switch
			{
				FullScreenMode.Windowed => 0,
				FullScreenMode.FullScreenWindow => 1,
				FullScreenMode.ExclusiveFullScreen => 2,
				_ => Screen.fullScreen ? 1 : 0,
			};
		}

		// ---------- UI helpers ----------
		private static Font _uiFont;

		private static Font GetUIFont()
		{
			if (_uiFont != null) return _uiFont;
			try
			{
				// Newer Unity versions: Arial.ttf is not a valid built-in font.
				_uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
			}
			catch
			{
				_uiFont = null;
			}

			if (_uiFont == null)
			{
				try { _uiFont = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { _uiFont = null; }
			}

			if (_uiFont == null)
			{
				// Last resort: OS font (works in Editor/Standalone).
				try { _uiFont = Font.CreateDynamicFontFromOSFont("Arial", 18); } catch { _uiFont = null; }
				if (_uiFont == null)
					try { _uiFont = Font.CreateDynamicFontFromOSFont("Segoe UI", 18); } catch { _uiFont = null; }
			}
			return _uiFont;
		}

		private static Sprite BuiltinSprite(string path)
			=> CozySpriteFactory.RoundedRect(64, 14);

		private static GameObject CreateFullScreenPage(Transform parent, string name)
		{
			var go = new GameObject(name);
			go.transform.SetParent(parent, false);
			var rt = go.AddComponent<RectTransform>();
			rt.anchorMin = Vector2.zero;
			rt.anchorMax = Vector2.one;
			rt.offsetMin = Vector2.zero;
			rt.offsetMax = Vector2.zero;
			return go;
		}

		private static GameObject CreatePanel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 size)
		{
			var go = new GameObject(name);
			go.transform.SetParent(parent, false);

			var rt = go.AddComponent<RectTransform>();
			rt.anchorMin = anchorMin;
			rt.anchorMax = anchorMax;
			rt.anchoredPosition = Vector2.zero;
			rt.sizeDelta = size;

			var img = go.AddComponent<Image>();
			img.sprite = CozySpriteFactory.RoundedRect(64, 16);
			img.type = Image.Type.Sliced;
			img.color = new Color(0.10f, 0.12f, 0.20f, 0.72f);

			var outline = go.AddComponent<Outline>();
			outline.effectColor = new Color(0f, 0f, 0f, 0.28f);
			outline.effectDistance = new Vector2(2, -2);

			return go;
		}

		private static void CreateSpacer(Transform parent, float height)
		{
			var go = new GameObject("Spacer");
			go.transform.SetParent(parent, false);
			var le = go.AddComponent<LayoutElement>();
			le.preferredHeight = height;
		}

		private static Text CreateText(Transform parent, string name, string text, int size, FontStyle style, Color color, TextAnchor anchor)
		{
			var go = new GameObject(name);
			go.transform.SetParent(parent, false);

			var t = go.AddComponent<Text>();
			t.font = GetUIFont();
			t.text = text;
			t.fontSize = size;
			t.fontStyle = style;
			t.color = color;
			t.alignment = anchor;
			t.raycastTarget = false;
			t.horizontalOverflow = HorizontalWrapMode.Overflow;
			t.verticalOverflow = VerticalWrapMode.Overflow;

			var shadow = go.AddComponent<Shadow>();
			shadow.effectColor = new Color(0f, 0f, 0f, 0.45f);
			shadow.effectDistance = new Vector2(1.5f, -1.5f);

			return t;
		}

		private void CreateMenuButton(Transform parent, string label, Action onClick)
		{
			var btn = CreateButton(parent, label, 28, new Color(0.23f, 0.28f, 0.40f, 0.92f));
			btn.onClick.AddListener(() => onClick?.Invoke());
			var le = btn.gameObject.AddComponent<LayoutElement>();
			le.preferredHeight = 74;
		}

		private static Button CreateSmallButton(Transform parent, string label, Action onClick)
		{
			var btn = CreateButton(parent, label, 18, new Color(0.20f, 0.24f, 0.34f, 0.88f));
			btn.onClick.AddListener(() => onClick?.Invoke());
			var le = btn.gameObject.AddComponent<LayoutElement>();
			le.preferredHeight = 44;
			le.preferredWidth = 160;
			return btn;
		}

		private static Button CreateTinyButton(Transform parent, string label, Action onClick)
		{
			var btn = CreateButton(parent, label, 16, new Color(0.18f, 0.20f, 0.28f, 0.92f));
			btn.onClick.AddListener(() => onClick?.Invoke());
			var le = btn.gameObject.AddComponent<LayoutElement>();
			le.preferredHeight = 34;
			le.preferredWidth = 90;
			return btn;
		}

		private static Button CreateButton(Transform parent, string label, int fontSize, Color baseColor)
		{
			var go = new GameObject($"Button_{label}");
			go.transform.SetParent(parent, false);

			var img = go.AddComponent<Image>();
			img.sprite = CozySpriteFactory.RoundedRect(64, 14);
			img.type = Image.Type.Sliced;
			img.color = baseColor;

			var btn = go.AddComponent<Button>();
			btn.targetGraphic = img;
			btn.transition = Selectable.Transition.ColorTint;
			btn.colors = new ColorBlock
			{
				normalColor = baseColor,
				highlightedColor = baseColor * 1.12f,
				pressedColor = baseColor * 0.92f,
				selectedColor = baseColor * 1.08f,
				disabledColor = new Color(0.2f, 0.2f, 0.2f, 0.5f),
				colorMultiplier = 1f,
				fadeDuration = 0.08f
			};

			go.AddComponent<CozyUIHoverSound>();

			var txt = CreateText(go.transform, "Text", label, fontSize, FontStyle.Bold, new Color(0.96f, 0.95f, 0.99f, 1f), TextAnchor.MiddleCenter);
			txt.raycastTarget = false;
			var trt = txt.GetComponent<RectTransform>();
			trt.anchorMin = Vector2.zero;
			trt.anchorMax = Vector2.one;
			trt.offsetMin = new Vector2(10, 6);
			trt.offsetMax = new Vector2(-10, -6);

			return btn;
		}

		private static InputField CreateInput(Transform parent, string placeholder, int charLimit, bool isPassword)
		{
			var go = new GameObject("Input");
			go.transform.SetParent(parent, false);

			var img = go.AddComponent<Image>();
			img.sprite = CozySpriteFactory.RoundedRect(64, 12);
			img.type = Image.Type.Sliced;
			img.color = new Color(0.12f, 0.14f, 0.20f, 0.78f);

			var rt = go.GetComponent<RectTransform>();
			rt.sizeDelta = new Vector2(0, 44);
			var le = go.AddComponent<LayoutElement>();
			le.preferredHeight = 44;

			var textGo = new GameObject("Text");
			textGo.transform.SetParent(go.transform, false);
			var text = textGo.AddComponent<Text>();
			text.font = GetUIFont();
			text.fontSize = 18;
			text.color = new Color(0.96f, 0.95f, 0.99f, 1f);
			text.alignment = TextAnchor.MiddleLeft;
			text.horizontalOverflow = HorizontalWrapMode.Overflow;
			text.verticalOverflow = VerticalWrapMode.Overflow;

			var placeholderGo = new GameObject("Placeholder");
			placeholderGo.transform.SetParent(go.transform, false);
			var ph = placeholderGo.AddComponent<Text>();
			ph.font = GetUIFont();
			ph.fontSize = 18;
			ph.text = placeholder;
			ph.color = new Color(0.78f, 0.78f, 0.86f, 0.65f);
			ph.alignment = TextAnchor.MiddleLeft;
			ph.horizontalOverflow = HorizontalWrapMode.Overflow;
			ph.verticalOverflow = VerticalWrapMode.Overflow;

			foreach (var t in new[] { textGo.GetComponent<RectTransform>(), placeholderGo.GetComponent<RectTransform>() })
			{
				t.anchorMin = Vector2.zero;
				t.anchorMax = Vector2.one;
				t.offsetMin = new Vector2(14, 8);
				t.offsetMax = new Vector2(-14, -8);
			}

			var input = go.AddComponent<InputField>();
			input.textComponent = text;
			input.placeholder = ph;
			input.characterLimit = Mathf.Clamp(charLimit, 0, 999);
			input.contentType = isPassword ? InputField.ContentType.Password : InputField.ContentType.Standard;

			return input;
		}

		private static Toggle CreateToggle(Transform parent, string label, bool initial)
		{
			var go = new GameObject("Toggle");
			go.transform.SetParent(parent, false);

			var h = go.AddComponent<HorizontalLayoutGroup>();
			h.childAlignment = TextAnchor.MiddleCenter;
			h.spacing = 10;
			h.childForceExpandWidth = false;
			h.childForceExpandHeight = false;

			var box = new GameObject("Box");
			box.transform.SetParent(go.transform, false);
			var img = box.AddComponent<Image>();
			img.sprite = CozySpriteFactory.RoundedRect(64, 8);
			img.type = Image.Type.Sliced;
			img.color = new Color(0.12f, 0.14f, 0.20f, 0.78f);
			var brt = box.GetComponent<RectTransform>();
			brt.sizeDelta = new Vector2(24, 24);

			var check = new GameObject("Checkmark");
			check.transform.SetParent(box.transform, false);
			var checkImg = check.AddComponent<Image>();
			checkImg.sprite = CozySpriteFactory.Circle(32);
			checkImg.color = new Color(0.92f, 0.92f, 0.98f, 0.95f);
			var crt = check.GetComponent<RectTransform>();
			crt.anchorMin = Vector2.zero;
			crt.anchorMax = Vector2.one;
			crt.offsetMin = new Vector2(4, 4);
			crt.offsetMax = new Vector2(-4, -4);

			var t = go.AddComponent<Toggle>();
			t.graphic = checkImg;
			t.targetGraphic = img;
			t.isOn = initial;

			var text = CreateText(go.transform, "Label", label, 18, FontStyle.Normal, new Color(0.90f, 0.90f, 0.96f, 1f), TextAnchor.MiddleLeft);

			return t;
		}

		private static Slider CreateSlider(Transform parent, float min, float max, float value)
		{
			var go = new GameObject("Slider");
			go.transform.SetParent(parent, false);
			var le = go.AddComponent<LayoutElement>();
			le.preferredHeight = 30;

			var slider = go.AddComponent<Slider>();
			slider.minValue = min;
			slider.maxValue = max;
			slider.value = Mathf.Clamp(value, min, max);

			var bgGo = new GameObject("Background");
			bgGo.transform.SetParent(go.transform, false);
			var bg = bgGo.AddComponent<Image>();
			bg.sprite = CozySpriteFactory.RoundedRect(64, 10);
			bg.type = Image.Type.Sliced;
			bg.color = new Color(0.12f, 0.14f, 0.20f, 0.78f);

			var fillArea = new GameObject("FillArea");
			fillArea.transform.SetParent(go.transform, false);
			var faRt = fillArea.AddComponent<RectTransform>();

			var fillGo = new GameObject("Fill");
			fillGo.transform.SetParent(fillArea.transform, false);
			var fill = fillGo.AddComponent<Image>();
			fill.sprite = CozySpriteFactory.RoundedRect(64, 10);
			fill.type = Image.Type.Sliced;
			fill.color = new Color(0.70f, 0.56f, 0.86f, 0.85f);

			var handleGo = new GameObject("Handle");
			handleGo.transform.SetParent(go.transform, false);
			var handle = handleGo.AddComponent<Image>();
			handle.sprite = CozySpriteFactory.Circle(64);
			handle.color = new Color(0.96f, 0.95f, 0.99f, 1f);

			var rt = go.GetComponent<RectTransform>();
			rt.sizeDelta = new Vector2(0, 30);

			// Layout.
			var bgRt = bgGo.GetComponent<RectTransform>();
			bgRt.anchorMin = new Vector2(0, 0.25f);
			bgRt.anchorMax = new Vector2(1, 0.75f);
			bgRt.offsetMin = new Vector2(8, 0);
			bgRt.offsetMax = new Vector2(-8, 0);

			faRt.anchorMin = new Vector2(0, 0.25f);
			faRt.anchorMax = new Vector2(1, 0.75f);
			faRt.offsetMin = new Vector2(8, 0);
			faRt.offsetMax = new Vector2(-8, 0);

			var fillRt = fillGo.GetComponent<RectTransform>();
			fillRt.anchorMin = Vector2.zero;
			fillRt.anchorMax = Vector2.one;
			fillRt.offsetMin = Vector2.zero;
			fillRt.offsetMax = Vector2.zero;

			var handleRt = handleGo.GetComponent<RectTransform>();
			handleRt.sizeDelta = new Vector2(20, 20);

			slider.targetGraphic = handle;
			slider.fillRect = fillRt;
			slider.handleRect = handleRt;

			return slider;
		}

		private List<string> GetResolutionOptions()
		{
			if (_resolutions.Count == 0) RefreshResolutions();
			var list = new List<string>(_resolutions.Count);
			for (var i = 0; i < _resolutions.Count; i++)
			{
				var r = _resolutions[i];
				list.Add($"{r.w} x {r.h}  ({r.rr}Hz)");
			}
			return list;
		}

		private static Dropdown CreateDropdown(Transform parent, List<string> options, int initialIndex)
		{
			var root = new GameObject("Dropdown");
			root.transform.SetParent(parent, false);
			var rt = root.AddComponent<RectTransform>();
			rt.sizeDelta = new Vector2(360, 44);

			var bg = root.AddComponent<Image>();
			bg.sprite = CozySpriteFactory.RoundedRect(64, 12);
			bg.type = Image.Type.Sliced;
			bg.color = new Color(0.12f, 0.14f, 0.20f, 0.78f);

			var dropdown = root.AddComponent<Dropdown>();
			dropdown.targetGraphic = bg;
			dropdown.options = options.Select(o => new Dropdown.OptionData(o)).ToList();
			dropdown.value = Mathf.Clamp(initialIndex, 0, Mathf.Max(0, dropdown.options.Count - 1));

			// Label
			var label = new GameObject("Label");
			label.transform.SetParent(root.transform, false);
			var labelText = label.AddComponent<Text>();
			labelText.font = GetUIFont();
			labelText.fontSize = 18;
			labelText.color = new Color(0.96f, 0.95f, 0.99f, 1f);
			labelText.alignment = TextAnchor.MiddleLeft;
			labelText.horizontalOverflow = HorizontalWrapMode.Overflow;
			labelText.verticalOverflow = VerticalWrapMode.Overflow;
			var labelRt = label.GetComponent<RectTransform>();
			labelRt.anchorMin = Vector2.zero;
			labelRt.anchorMax = Vector2.one;
			labelRt.offsetMin = new Vector2(14, 8);
			labelRt.offsetMax = new Vector2(-40, -8);
			dropdown.captionText = labelText;

			// Arrow
			var arrow = new GameObject("Arrow");
			arrow.transform.SetParent(root.transform, false);
			var arrowText = arrow.AddComponent<Text>();
			arrowText.font = GetUIFont();
			arrowText.fontSize = 18;
			arrowText.text = "▼";
			arrowText.color = new Color(0.90f, 0.90f, 0.96f, 0.9f);
			arrowText.alignment = TextAnchor.MiddleCenter;
			var arrowRt = arrow.GetComponent<RectTransform>();
			arrowRt.anchorMin = new Vector2(1, 0);
			arrowRt.anchorMax = new Vector2(1, 1);
			arrowRt.sizeDelta = new Vector2(34, 0);
			arrowRt.anchoredPosition = new Vector2(-14, 0);

			// Template
			var template = new GameObject("Template");
			template.transform.SetParent(root.transform, false);
			var templateRt = template.AddComponent<RectTransform>();
			templateRt.anchorMin = new Vector2(0, 0);
			templateRt.anchorMax = new Vector2(1, 0);
			templateRt.pivot = new Vector2(0.5f, 1);
			templateRt.anchoredPosition = new Vector2(0, -4);
			templateRt.sizeDelta = new Vector2(0, 220);
			template.SetActive(false);

			var templateImg = template.AddComponent<Image>();
			templateImg.sprite = CozySpriteFactory.RoundedRect(64, 12);
			templateImg.type = Image.Type.Sliced;
			templateImg.color = new Color(0.08f, 0.10f, 0.16f, 0.92f);
			var templateScrollRect = template.AddComponent<ScrollRect>();
			templateScrollRect.horizontal = false;

			var viewport = new GameObject("Viewport");
			viewport.transform.SetParent(template.transform, false);
			var viewportRt = viewport.AddComponent<RectTransform>();
			viewportRt.anchorMin = Vector2.zero;
			viewportRt.anchorMax = Vector2.one;
			viewportRt.offsetMin = new Vector2(10, 10);
			viewportRt.offsetMax = new Vector2(-10, -10);
			var viewportImg = viewport.AddComponent<Image>();
			viewportImg.color = new Color(1, 1, 1, 0.02f);
			var mask = viewport.AddComponent<Mask>();
			mask.showMaskGraphic = false;

			var content = new GameObject("Content");
			content.transform.SetParent(viewport.transform, false);
			var contentRt = content.AddComponent<RectTransform>();
			contentRt.anchorMin = new Vector2(0, 1);
			contentRt.anchorMax = new Vector2(1, 1);
			contentRt.pivot = new Vector2(0.5f, 1);
			contentRt.anchoredPosition = Vector2.zero;
			contentRt.sizeDelta = new Vector2(0, 0);
			var vlg = content.AddComponent<VerticalLayoutGroup>();
			vlg.childAlignment = TextAnchor.UpperLeft;
			vlg.spacing = 6;
			vlg.childForceExpandWidth = true;
			vlg.childForceExpandHeight = false;
			content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

			templateScrollRect.viewport = viewportRt;
			templateScrollRect.content = contentRt;

			// Item
			var item = new GameObject("Item");
			item.transform.SetParent(content.transform, false);
			var itemToggle = item.AddComponent<Toggle>();
			var itemBg = item.AddComponent<Image>();
			itemBg.sprite = CozySpriteFactory.RoundedRect(64, 10);
			itemBg.type = Image.Type.Sliced;
			itemBg.color = new Color(0.12f, 0.14f, 0.20f, 0.65f);
			itemToggle.targetGraphic = itemBg;
			itemToggle.graphic = null;
			var itemLe = item.AddComponent<LayoutElement>();
			itemLe.preferredHeight = 38;

			var itemLabel = new GameObject("Item Label");
			itemLabel.transform.SetParent(item.transform, false);
			var itemText = itemLabel.AddComponent<Text>();
			itemText.font = GetUIFont();
			itemText.fontSize = 18;
			itemText.color = new Color(0.96f, 0.95f, 0.99f, 1f);
			itemText.alignment = TextAnchor.MiddleLeft;
			var itemTextRt = itemLabel.GetComponent<RectTransform>();
			itemTextRt.anchorMin = Vector2.zero;
			itemTextRt.anchorMax = Vector2.one;
			itemTextRt.offsetMin = new Vector2(12, 6);
			itemTextRt.offsetMax = new Vector2(-12, -6);

			dropdown.template = templateRt;
			dropdown.itemText = itemText;
			dropdown.RefreshShownValue();

			return dropdown;
		}

		private static GameObject CreateScrollView(Transform parent, out RectTransform content)
		{
			var root = new GameObject("ScrollView");
			root.transform.SetParent(parent, false);
			var le = root.AddComponent<LayoutElement>();
			le.preferredHeight = 400;

			var img = root.AddComponent<Image>();
			img.sprite = CozySpriteFactory.RoundedRect(64, 14);
			img.type = Image.Type.Sliced;
			img.color = new Color(0.08f, 0.10f, 0.16f, 0.55f);

			var mask = root.AddComponent<Mask>();
			mask.showMaskGraphic = false;

			var viewport = new GameObject("Viewport");
			viewport.transform.SetParent(root.transform, false);
			var vrt = viewport.AddComponent<RectTransform>();
			vrt.anchorMin = Vector2.zero;
			vrt.anchorMax = Vector2.one;
			vrt.offsetMin = new Vector2(10, 10);
			vrt.offsetMax = new Vector2(-10, -10);

			var contentGo = new GameObject("Content");
			contentGo.transform.SetParent(viewport.transform, false);
			content = contentGo.AddComponent<RectTransform>();
			content.anchorMin = new Vector2(0, 1);
			content.anchorMax = new Vector2(1, 1);
			content.pivot = new Vector2(0.5f, 1);
			content.anchoredPosition = Vector2.zero;
			content.sizeDelta = new Vector2(0, 0);

			var vlg = contentGo.AddComponent<VerticalLayoutGroup>();
			vlg.childAlignment = TextAnchor.UpperCenter;
			vlg.spacing = 10;
			vlg.childForceExpandWidth = true;
			vlg.childForceExpandHeight = false;

			contentGo.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

			var scroll = root.AddComponent<ScrollRect>();
			scroll.viewport = vrt;
			scroll.content = content;
			scroll.horizontal = false;

			return root;
		}

		private static void EnsureEventSystem()
		{
			if (FindAnyObjectByType<EventSystem>() != null) return;

			var es = new GameObject("EventSystem");
			es.hideFlags = HideFlags.DontSave;
			es.AddComponent<EventSystem>();

#if ENABLE_INPUT_SYSTEM
			es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
			es.AddComponent<StandaloneInputModule>();
#endif
		}
	}
}
