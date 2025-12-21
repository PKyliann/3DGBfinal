using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using UnityEngine;

namespace CozyMenu.LanRooms
{
	internal sealed class LanRoomDiscovery : IDisposable
	{
		private readonly int _discoveryPort;
		private UdpClient _listener;
		private bool _listening;
		private float _nextProbeAt;
		private static readonly byte[] _probeBytes = Encoding.UTF8.GetBytes(LanRoomProtocol.BuildQuery());

		private readonly Dictionary<string, (LanRoomInfo info, float lastSeen)> _rooms = new();

		public LanRoomDiscovery(int discoveryPort)
		{
			_discoveryPort = discoveryPort;
		}

		public bool IsListening => _listening;

		public IReadOnlyCollection<LanRoomInfo> GetRooms(float timeoutSeconds = 3.0f)
		{
			var now = Time.realtimeSinceStartup;
			var list = new List<LanRoomInfo>(_rooms.Count);
			var toRemove = new List<string>();

			foreach (var kv in _rooms)
			{
				if (now - kv.Value.lastSeen > timeoutSeconds)
				{
					toRemove.Add(kv.Key);
					continue;
				}
				list.Add(kv.Value.info);
			}

			foreach (var id in toRemove)
				_rooms.Remove(id);

			return list;
		}

		public void StartListening()
		{
			if (_listening) return;

			try
			{
				// Allow multiple instances on the same machine to bind the discovery port.
				// Note: Windows will load-balance packets across listeners; host should stop listening while hosting.
				_listener = new UdpClient();
				_listener.EnableBroadcast = true;
				try { _listener.ExclusiveAddressUse = false; } catch { }
				try { _listener.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true); } catch { }
				_listener.Client.Bind(new IPEndPoint(IPAddress.Any, _discoveryPort));
				_listening = true;
				Debug.Log($"[CozyLan] Discovery listening on UDP {_discoveryPort}");
				_nextProbeAt = 0f;
				BeginReceive();
			}
			catch
			{
				_listening = false;
				Debug.LogWarning($"[CozyLan] Discovery failed to bind UDP {_discoveryPort}. This is usually a firewall or port conflict issue.");
				try { _listener?.Close(); } catch { }
				_listener = null;
			}
		}

		public void TickProbe(float now)
		{
			if (!_listening || _listener == null) return;
			if (now < _nextProbeAt) return;
			_nextProbeAt = now + 1.0f;

			try
			{
				var port = _discoveryPort + 1;
				_listener.Send(_probeBytes, _probeBytes.Length, new IPEndPoint(IPAddress.Loopback, port));
				_listener.Send(_probeBytes, _probeBytes.Length, new IPEndPoint(IPAddress.Broadcast, port));
				foreach (var addr in GetSubnetBroadcastAddresses())
				{
					try { _listener.Send(_probeBytes, _probeBytes.Length, new IPEndPoint(addr, port)); } catch { }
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

		public void StopListening()
		{
			_listening = false;
			try { _listener?.Close(); } catch { }
			_listener = null;
			Debug.Log("[CozyLan] Discovery stopped");
		}

		private void BeginReceive()
		{
			if (!_listening || _listener == null) return;
			try
			{
				_listener.BeginReceive(OnReceive, null);
			}
			catch
			{
				// ignore
			}
		}

		private void OnReceive(IAsyncResult ar)
		{
			if (!_listening || _listener == null) return;

			IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
			byte[] data;
			try
			{
				data = _listener.EndReceive(ar, ref remote);
			}
			catch
			{
				return;
			}
			finally
			{
				BeginReceive();
			}

			try
			{
				var payload = Encoding.UTF8.GetString(data);
				if (LanRoomProtocol.TryParseAnnounce(payload, remote, out var info))
				{
					var key = MakeRoomKey(remote.Address, info.Port);
					var isNew = !_rooms.ContainsKey(key);

					// If we already have a local room entry from loopback, prefer a non-loopback local address.
					if (!isNew)
					{
						var existing = _rooms[key].info;
						var existingLoopback = Equals(existing.Address, IPAddress.Loopback);
						var incomingLoopback = Equals(info.Address, IPAddress.Loopback);
						if (existingLoopback && !incomingLoopback)
							_rooms[key] = (info, Time.realtimeSinceStartup);
						else
							_rooms[key] = (existing, Time.realtimeSinceStartup);
					}
					else
					{
						_rooms[key] = (info, Time.realtimeSinceStartup);
						Debug.Log($"[CozyLan] Room found: {info.Name} {info.Players}/{info.MaxPlayers} {info.Address}:{info.Port}");
					}
				}
			}
			catch
			{
				// ignore
			}
		}

		private static string MakeRoomKey(IPAddress remoteAddress, int tcpPort)
		{
			// If the packet is from our own machine (loopback or local NIC), collapse multiple interface announcements
			// into a single logical room so you don't see duplicates.
			if (remoteAddress != null && (Equals(remoteAddress, IPAddress.Loopback) || IsLocalInterfaceAddress(remoteAddress)))
				return "LOCAL:" + tcpPort;
			return (remoteAddress?.ToString() ?? "?") + ":" + tcpPort;
		}

		private static bool IsLocalInterfaceAddress(IPAddress addr)
		{
			try
			{
				var nics = NetworkInterface.GetAllNetworkInterfaces();
				for (var i = 0; i < nics.Length; i++)
				{
					var ni = nics[i];
					if (ni == null) continue;
					if (ni.OperationalStatus != OperationalStatus.Up) continue;

					IPInterfaceProperties props;
					try { props = ni.GetIPProperties(); } catch { continue; }
					if (props == null) continue;
					foreach (var ua in props.UnicastAddresses)
					{
						if (ua?.Address == null) continue;
						if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
						if (Equals(ua.Address, addr)) return true;
					}
				}
			}
			catch
			{
				// ignore
			}

			return false;
		}

		public void Dispose()
		{
			StopListening();
			_rooms.Clear();
		}
	}
}
