using System;
using System.Net;

namespace CozyMenu.LanRooms
{
	public readonly struct LanRoomInfo : IEquatable<LanRoomInfo>
	{
		public readonly IPAddress Address;
		public readonly int Port;
		public readonly string Name;
		public readonly int Players;
		public readonly int MaxPlayers;
		public readonly bool IsPrivate;

		public LanRoomInfo(IPAddress address, int port, string name, int players, int maxPlayers, bool isPrivate)
		{
			Address = address;
			Port = port;
			Name = name ?? string.Empty;
			Players = players;
			MaxPlayers = maxPlayers;
			IsPrivate = isPrivate;
		}

		public string RoomId => $"{Address}:{Port}";

		public bool Equals(LanRoomInfo other)
			=> Equals(Address, other.Address) && Port == other.Port;

		public override bool Equals(object obj)
			=> obj is LanRoomInfo other && Equals(other);

		public override int GetHashCode()
			=> HashCode.Combine(Address?.ToString() ?? string.Empty, Port);

		public override string ToString()
			=> $"{Name} ({Players}/{MaxPlayers}) @ {Address}:{Port}";
	}
}
