using System;

namespace CozyMenu
{
	internal static class CozyNetSession
	{
		internal enum Mode
		{
			None,
			Host,
			Client
		}

		public static Mode CurrentMode { get; private set; } = Mode.None;
		public static string TargetScene { get; private set; } = string.Empty;
		public static string HostAddress { get; private set; } = string.Empty;
		public static ushort Port { get; private set; }
		public static bool Pending { get; private set; }

		public static void BeginHost(string sceneName, int port)
		{
			TargetScene = sceneName ?? string.Empty;
			HostAddress = "0.0.0.0";
			Port = (ushort)Math.Clamp(port, 1, 65535);
			CurrentMode = Mode.Host;
			Pending = true;
		}

		public static void BeginClient(string sceneName, string hostAddress, int port)
		{
			TargetScene = sceneName ?? string.Empty;
			HostAddress = hostAddress ?? string.Empty;
			Port = (ushort)Math.Clamp(port, 1, 65535);
			CurrentMode = Mode.Client;
			Pending = true;
		}

		public static void Clear()
		{
			TargetScene = string.Empty;
			HostAddress = string.Empty;
			Port = 0;
			CurrentMode = Mode.None;
			Pending = false;
		}
	}
}
