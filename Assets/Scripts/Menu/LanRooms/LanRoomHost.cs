using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace CozyMenu.LanRooms
{
	internal sealed class LanRoomHost : IDisposable
	{
		private readonly int _discoveryPort;
		private readonly int _tcpPort;

		private UdpClient _broadcaster;
		private UdpClient _responder;
		private TcpListener _listener;

		private CancellationTokenSource _cts;
		private Task _acceptLoop;

		private readonly object _playersLock = new();
		private readonly List<string> _playerNames = new();
		private readonly Dictionary<string, bool> _readyByName = new();
		private readonly List<StreamWriter> _clientWriters = new();
		private volatile int _connectedPlayers;

		public string RoomName { get; private set; } = "";
		public int MaxPlayers { get; private set; } = 4;
		public bool IsPrivate { get; private set; }
		private string _password = "";

		public int ConnectedPlayers => _connectedPlayers;
		public int TcpPort => _tcpPort;

		public string[] GetPlayerNamesSnapshot()
		{
			lock (_playersLock)
			{
				return _playerNames.ToArray();
			}
		}

		public (string[] names, bool[] ready, int maxPlayers) GetRosterSnapshot()
		{
			lock (_playersLock)
			{
				var names = _playerNames.ToArray();
				var ready = new bool[names.Length];
				for (var i = 0; i < names.Length; i++)
					ready[i] = _readyByName.TryGetValue(names[i], out var r) && r;
				return (names, ready, MaxPlayers);
			}
		}

		public bool AreAllNonHostReady()
		{
			lock (_playersLock)
			{
				// index 0 is host
				for (var i = 1; i < _playerNames.Count; i++)
				{
					var name = _playerNames[i];
					if (!_readyByName.TryGetValue(name, out var r) || !r)
						return false;
				}
				return true;
			}
		}

		public LanRoomHost(int discoveryPort, int tcpPort)
		{
			_discoveryPort = discoveryPort;
			_tcpPort = tcpPort;
		}

		public void Start(string roomName, int maxPlayers, bool isPrivate, string password, string hostName)
		{
			RoomName = roomName ?? "Room";
			MaxPlayers = Mathf.Clamp(maxPlayers, 1, 16);
			IsPrivate = isPrivate;
			_password = password ?? "";

			lock (_playersLock)
			{
				_playerNames.Clear();
				_readyByName.Clear();
				_clientWriters.Clear();
				var hn = string.IsNullOrWhiteSpace(hostName) ? "Host" : hostName.Trim();
				_playerNames.Add(hn);
				_readyByName[hn] = true; // host implicitly ready
				_connectedPlayers = _playerNames.Count;
			}

			_broadcaster = new UdpClient();
			_broadcaster.EnableBroadcast = true;

			// Listen for active discovery probes on a separate port so the host can still be found
			// even when it has stopped listening on the announce port (Windows UDP load-balancing).
			try
			{
				_responder = new UdpClient();
				_responder.EnableBroadcast = true;
				try { _responder.ExclusiveAddressUse = false; } catch { }
				try { _responder.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true); } catch { }
				_responder.Client.Bind(new IPEndPoint(IPAddress.Any, _discoveryPort + 1));
				_responder.BeginReceive(OnProbeReceive, null);
			}
			catch
			{
				try { _responder?.Close(); } catch { }
				_responder = null;
			}

			_listener = new TcpListener(IPAddress.Any, _tcpPort);
			_listener.Start();

			_cts = new CancellationTokenSource();
			_acceptLoop = Task.Run(() => AcceptLoop(_cts.Token));
		}

		private void OnProbeReceive(IAsyncResult ar)
		{
			if (_responder == null) return;
			IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
			byte[] data;
			try
			{
				data = _responder.EndReceive(ar, ref remote);
			}
			catch
			{
				return;
			}
			finally
			{
				try { _responder?.BeginReceive(OnProbeReceive, null); } catch { }
			}

			try
			{
				var payload = Encoding.UTF8.GetString(data);
				if (!LanRoomProtocol.IsQuery(payload)) return;

				var announce = LanRoomProtocol.BuildAnnounce(RoomName, ConnectedPlayers, MaxPlayers, IsPrivate, _tcpPort);
				var bytes = Encoding.UTF8.GetBytes(announce);
				// Reply to the sender's source port. If the client sends from its bound discovery port,
				// this response will land on the existing listener.
				_responder.Send(bytes, bytes.Length, remote);
			}
			catch
			{
				// ignore
			}
		}

		public void TickAnnounce()
		{
			if (_broadcaster == null) return;
			try
			{
				var payload = LanRoomProtocol.BuildAnnounce(RoomName, ConnectedPlayers, MaxPlayers, IsPrivate, _tcpPort);
				var bytes = Encoding.UTF8.GetBytes(payload);
				// Limited broadcast (often works on simple LANs)
				_broadcaster.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Broadcast, _discoveryPort));

				// Same-machine discovery (two builds on one PC). Some Windows setups don't loop broadcast back.
				_broadcaster.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Loopback, _discoveryPort));

				// Subnet broadcasts (helps on multi-NIC setups / when limited broadcast is filtered)
				foreach (var addr in GetSubnetBroadcastAddresses())
				{
					try
					{
						_broadcaster.Send(bytes, bytes.Length, new IPEndPoint(addr, _discoveryPort));
					}
					catch
					{
						// ignore
					}
				}
			}
			catch
			{
				// ignore
			}
		}

		private static IEnumerable<IPAddress> GetSubnetBroadcastAddresses()
		{
			var result = new HashSet<string>(StringComparer.Ordinal);
			IPAddress loopback = IPAddress.Loopback;

			NetworkInterface[] nics;
			try { nics = NetworkInterface.GetAllNetworkInterfaces(); }
			catch { yield break; }

			for (var i = 0; i < nics.Length; i++)
			{
				var ni = nics[i];
				if (ni == null) continue;
				if (ni.OperationalStatus != OperationalStatus.Up) continue;
				if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

				IPInterfaceProperties props;
				try { props = ni.GetIPProperties(); }
				catch { continue; }
				if (props == null) continue;

				foreach (var ua in props.UnicastAddresses)
				{
					if (ua?.Address == null || ua.IPv4Mask == null) continue;
					if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
					if (Equals(ua.Address, loopback)) continue;

					var bcast = ComputeBroadcast(ua.Address, ua.IPv4Mask);
					if (bcast == null) continue;
					var key = bcast.ToString();
					if (result.Add(key))
						yield return bcast;
				}
			}
		}

		private static IPAddress ComputeBroadcast(IPAddress address, IPAddress mask)
		{
			try
			{
				var ip = address.GetAddressBytes();
				var m = mask.GetAddressBytes();
				if (ip.Length != 4 || m.Length != 4) return null;
				var b = new byte[4];
				for (var i = 0; i < 4; i++)
					b[i] = (byte)(ip[i] | (byte)~m[i]);
				return new IPAddress(b);
			}
			catch
			{
				return null;
			}
		}

		private async Task AcceptLoop(CancellationToken token)
		{
			while (!token.IsCancellationRequested)
			{
				TcpClient client = null;
				try
				{
					client = await _listener.AcceptTcpClientAsync();
					_ = Task.Run(() => HandleClient(client, token), token);
				}
				catch
				{
					try { client?.Close(); } catch { }
					await Task.Delay(50, token).ContinueWith(_ => { });
				}
			}
		}

		private void HandleClient(TcpClient client, CancellationToken token)
		{
			using (client)
			{
				client.ReceiveTimeout = 1000;
				client.SendTimeout = 4000;

				using var stream = client.GetStream();
				using var reader = new StreamReader(stream, Encoding.UTF8, false, 1024, leaveOpen: true);
				using var writer = new StreamWriter(stream, Encoding.UTF8, 1024, leaveOpen: true) { AutoFlush = true };

				string line;
				try { line = reader.ReadLine(); } catch { return; }

				if (!LanRoomProtocol.TryParseLine(line, out var cmd, out var playerName, out var password))
				{
					TryWrite(writer, LanRoomProtocol.BuildErr("Bad handshake"));
					return;
				}

				if (!string.Equals(cmd, "HELLO", StringComparison.Ordinal))
				{
					TryWrite(writer, LanRoomProtocol.BuildErr("Bad handshake"));
					return;
				}

				if (IsPrivate && !string.Equals(password ?? "", _password ?? "", StringComparison.Ordinal))
				{
					TryWrite(writer, LanRoomProtocol.BuildErr("Wrong password"));
					return;
				}

				string finalName;
				lock (_playersLock)
				{
					if (_playerNames.Count >= MaxPlayers)
					{
						TryWrite(writer, LanRoomProtocol.BuildErr("Room is full"));
						return;
					}

					finalName = string.IsNullOrWhiteSpace(playerName) ? "Player" : playerName.Trim();
					finalName = finalName.Length > CozyHomeMenuConfig.MaxPlayerNameLength
						? finalName.Substring(0, CozyHomeMenuConfig.MaxPlayerNameLength)
						: finalName;

					finalName = MakeUniqueName_NoAlloc(finalName);
					_playerNames.Add(finalName);
					_readyByName[finalName] = false;
					_connectedPlayers = _playerNames.Count;
				}

				TryWrite(writer, LanRoomProtocol.BuildOk($"Welcome {finalName}"));
				RegisterClientWriter(writer);
				BroadcastRoster();

				// Keep connection open so the host can display live lobby slots/names.
				while (!token.IsCancellationRequested)
				{
					try
					{
						var l = reader.ReadLine();
						if (l == null) break; // disconnected
						if (LanRoomProtocol.TryParseLine(l, out var c, out var a1, out _))
						{
							if (string.Equals(c, "READY", StringComparison.Ordinal))
							{
								var isReady = string.Equals(a1, "1", StringComparison.Ordinal);
								lock (_playersLock)
								{
									_readyByName[finalName] = isReady;
								}
								BroadcastRoster();
							}
						}
					}
					catch
					{
						// timeout/other: allow loop to continue and check token
					}
				}

				UnregisterClientWriter(writer);
				lock (_playersLock)
				{
					_playerNames.Remove(finalName);
					_readyByName.Remove(finalName);
					_connectedPlayers = _playerNames.Count;
				}
				BroadcastRoster();
			}
		}

		private void RegisterClientWriter(StreamWriter writer)
		{
			lock (_playersLock)
			{
				if (writer != null && !_clientWriters.Contains(writer))
					_clientWriters.Add(writer);
			}
		}

		private void UnregisterClientWriter(StreamWriter writer)
		{
			lock (_playersLock)
			{
				if (writer != null) _clientWriters.Remove(writer);
			}
		}

		private void BroadcastRoster()
		{
			StreamWriter[] writers;
			string[] names;
			bool[] ready;
			int maxPlayers;
			lock (_playersLock)
			{
				writers = _clientWriters.ToArray();
				names = _playerNames.ToArray();
				ready = new bool[names.Length];
				for (var i = 0; i < names.Length; i++)
					ready[i] = _readyByName.TryGetValue(names[i], out var r) && r;
				maxPlayers = MaxPlayers;
			}

			var msg = LanRoomProtocol.BuildRosterWithReady(maxPlayers, names, ready);
			for (var i = 0; i < writers.Length; i++)
				TryWrite(writers[i], msg);
		}

		public void BroadcastStart(string sceneName, int gamePort)
		{
			StreamWriter[] writers;
			lock (_playersLock)
			{
				writers = _clientWriters.ToArray();
			}
			var msg = LanRoomProtocol.BuildStart(sceneName, gamePort);
			for (var i = 0; i < writers.Length; i++)
				TryWrite(writers[i], msg);
		}

		private string MakeUniqueName_NoAlloc(string baseName)
		{
			// Called under _playersLock.
			if (!_playerNames.Contains(baseName)) return baseName;
			for (var i = 2; i < 1000; i++)
			{
				var candidate = baseName + "#" + i;
				if (!_playerNames.Contains(candidate)) return candidate;
			}
			return baseName + "#" + UnityEngine.Random.Range(1000, 9999);
		}

		private static void TryWrite(StreamWriter writer, string msg)
		{
			try { writer.Write(msg); } catch { }
		}

		public void Dispose()
		{
			try { _cts?.Cancel(); } catch { }
			try { _listener?.Stop(); } catch { }
			try { _broadcaster?.Close(); } catch { }
			try { _responder?.Close(); } catch { }
			lock (_playersLock)
			{
				_playerNames.Clear();
				_readyByName.Clear();
				_clientWriters.Clear();
				_connectedPlayers = 0;
			}

			_listener = null;
			_broadcaster = null;
			_responder = null;
			_cts = null;
			_acceptLoop = null;
		}
	}
}
