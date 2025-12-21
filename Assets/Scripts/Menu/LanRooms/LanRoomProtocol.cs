using System;
using System.Globalization;
using System.Net;

namespace CozyMenu.LanRooms
{
	internal static class LanRoomProtocol
	{
		public const string Magic = "COZYROOM";
		public const int Version = 1;
		public const string QueryMagic = "COZYROOMQ";

		// UDP announce: COZYROOM|1|roomName|players|max|isPrivate|tcpPort
		public static string BuildAnnounce(string roomName, int players, int maxPlayers, bool isPrivate, int tcpPort)
		{
			roomName = Sanitize(roomName);
			players = Math.Clamp(players, 0, 999);
			maxPlayers = Math.Clamp(maxPlayers, 1, 999);
			return string.Join("|", Magic, Version.ToString(CultureInfo.InvariantCulture), roomName,
				players.ToString(CultureInfo.InvariantCulture), maxPlayers.ToString(CultureInfo.InvariantCulture),
				isPrivate ? "1" : "0", tcpPort.ToString(CultureInfo.InvariantCulture));
		}

		public static bool TryParseAnnounce(string payload, IPEndPoint remote, out LanRoomInfo info)
		{
			info = default;
			if (string.IsNullOrWhiteSpace(payload)) return false;

			var parts = payload.Split('|');
			if (parts.Length != 7) return false;
			if (!string.Equals(parts[0], Magic, StringComparison.Ordinal)) return false;
			if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var version)) return false;
			if (version != Version) return false;

			var roomName = parts[2];
			if (!int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var players)) return false;
			if (!int.TryParse(parts[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out var maxPlayers)) return false;
			var isPrivate = parts[5] == "1";
			if (!int.TryParse(parts[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out var tcpPort)) return false;
			if (tcpPort is < 1 or > 65535) return false;

			info = new LanRoomInfo(remote.Address, tcpPort, roomName, players, maxPlayers, isPrivate);
			return true;
		}

		// UDP query: COZYROOMQ|1
		public static string BuildQuery()
			=> string.Join("|", QueryMagic, Version.ToString(CultureInfo.InvariantCulture));

		public static bool IsQuery(string payload)
		{
			if (string.IsNullOrWhiteSpace(payload)) return false;
			payload = payload.Trim();
			if (!payload.StartsWith(QueryMagic, StringComparison.Ordinal)) return false;
			var parts = payload.Split('|');
			if (parts.Length != 2) return false;
			if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var version)) return false;
			return version == Version;
		}

		// TCP handshake:
		// Client -> HELLO|playerName|password
		// Server -> OK|welcomeMessage  OR  ERR|reason
		// Client -> READY|0 or READY|1
		// Host -> START|sceneName|gamePort
		// Server (after OK, and when roster changes) -> ROSTER|maxPlayers|name~0,name2~1
		public static string BuildHello(string playerName, string password)
			=> $"HELLO|{Sanitize(playerName)}|{Sanitize(password)}\n";

		public static string BuildOk(string message) => $"OK|{Sanitize(message)}\n";
		public static string BuildErr(string reason) => $"ERR|{Sanitize(reason)}\n";
		public static string BuildReady(bool ready) => $"READY|{(ready ? "1" : "0")}\n";
		public static string BuildStart(string sceneName, int gamePort)
		{
			gamePort = Math.Clamp(gamePort, 1, 65535);
			return $"START|{Sanitize(sceneName)}|{gamePort.ToString(CultureInfo.InvariantCulture)}\n";
		}
		public static string BuildRoster(int maxPlayers, string[] names)
		{
			maxPlayers = Math.Clamp(maxPlayers, 1, 999);
			if (names == null || names.Length == 0)
				return $"ROSTER|{maxPlayers.ToString(CultureInfo.InvariantCulture)}|\n";

			for (var i = 0; i < names.Length; i++)
				names[i] = Sanitize(names[i]).Replace(",", " ").Replace("~", " ");
			var csv = string.Join(",", names);
			return $"ROSTER|{maxPlayers.ToString(CultureInfo.InvariantCulture)}|{csv}\n";
		}

		public static string BuildRosterWithReady(int maxPlayers, string[] names, bool[] ready)
		{
			maxPlayers = Math.Clamp(maxPlayers, 1, 999);
			if (names == null || names.Length == 0)
				return $"ROSTER|{maxPlayers.ToString(CultureInfo.InvariantCulture)}|\n";

			var parts = new string[names.Length];
			for (var i = 0; i < names.Length; i++)
			{
				var n = Sanitize(names[i]).Replace(",", " ").Replace("~", " ");
				var r = ready != null && i < ready.Length && ready[i];
				parts[i] = n + "~" + (r ? "1" : "0");
			}
			return $"ROSTER|{maxPlayers.ToString(CultureInfo.InvariantCulture)}|{string.Join(",", parts)}\n";
		}

		public static bool TryParseLine(string line, out string cmd, out string arg1, out string arg2)
		{
			cmd = arg1 = arg2 = string.Empty;
			if (string.IsNullOrWhiteSpace(line)) return false;
			line = line.Trim();
			var parts = line.Split('|');
			if (parts.Length < 1) return false;
			cmd = parts[0];
			arg1 = parts.Length > 1 ? parts[1] : string.Empty;
			arg2 = parts.Length > 2 ? parts[2] : string.Empty;
			return true;
		}

		private static string Sanitize(string input)
		{
			if (string.IsNullOrEmpty(input)) return string.Empty;
			input = input.Replace("|", " ").Replace("\n", " ").Replace("\r", " ");
			return input.Trim();
		}
	}
}
