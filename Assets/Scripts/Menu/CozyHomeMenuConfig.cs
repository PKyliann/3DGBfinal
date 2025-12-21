using UnityEngine;

namespace CozyMenu
{
	public static class CozyHomeMenuConfig
	{
		// Edit these if your scene names differ.
		public const string MenuSceneName = "MainMenu";
		public const string SoloSceneName = "3Dsurvival";
        public const string OctogoneSceneName   = "OctogoneBattle";

		// LAN lobby ports.
		public const int DiscoveryPort = 47777;
		public const int DefaultRoomPort = 47778;

		public const int MaxRoomNameLength = 28;
		public const int MaxPlayerNameLength = 16;

		public const string PlayerPrefs_MasterVolume = "CozyMenu_MasterVolume";
		public const string PlayerPrefs_Fullscreen = "CozyMenu_Fullscreen";
		public const string PlayerPrefs_Resolution = "CozyMenu_Resolution"; // "{w}x{h}@{rr}"
		public const string PlayerPrefs_LastMultiplayerScene = "CozyMenu_LastMultiplayerScene";

		// Scenes used when the host presses PLAY in the lobby.
		// Add your multiplayer-capable scenes here (names must match Build Settings).
		public static readonly string[] MultiplayerScenePool =
		{
			OctogoneSceneName,
		};
	}
}
