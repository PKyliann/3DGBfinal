using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace CozyMenu.LanRooms
{
	internal sealed class LanRoomClient : IDisposable
	{
		public bool IsConnected { get; private set; }
		public string LastError { get; private set; } = "";
		public string LastWelcome { get; private set; } = "";
		public int LobbyMaxPlayers { get; private set; }
		public IPAddress ConnectedHost { get; private set; }

		public event Action RosterChanged;
		public event Action<string, int> StartRequested;

		private TcpClient _client;
		private NetworkStream _stream;
		private StreamReader _reader;
		private StreamWriter _writer;
		private Task _readLoop;
		private volatile string[] _roster = Array.Empty<string>();
		private volatile bool[] _ready = Array.Empty<bool>();

		public string[] GetRosterSnapshot() => _roster ?? Array.Empty<string>();
		public bool[] GetReadySnapshot() => _ready ?? Array.Empty<bool>();

		public void SendReady(bool ready)
		{
			try
			{
				if (!IsConnected || _writer == null) return;
				_writer.Write(LanRoomProtocol.BuildReady(ready));
			}
			catch
			{
				// ignore
			}
		}

		public async Task<bool> ConnectAsync(IPAddress host, int port, string playerName, string password)
		{
			Dispose();
			LastError = "";
			LastWelcome = "";
			LobbyMaxPlayers = 0;
			ConnectedHost = host;

			try
			{
				_client = new TcpClient();
				var connectTask = _client.ConnectAsync(host, port);
				var timeout = Task.Delay(3500);
				var completed = await Task.WhenAny(connectTask, timeout);
				if (completed == timeout)
				{
					LastError = "Connection timed out";
					Dispose();
					return false;
				}

				_stream = _client.GetStream();
				_writer = new StreamWriter(_stream, Encoding.UTF8, 1024, leaveOpen: true) { AutoFlush = true };
				_reader = new StreamReader(_stream, Encoding.UTF8, false, 1024, leaveOpen: true);

				await _writer.WriteAsync(LanRoomProtocol.BuildHello(playerName, password));
				var line = await _reader.ReadLineAsync();
				if (!LanRoomProtocol.TryParseLine(line, out var cmd, out var arg1, out _))
				{
					LastError = "Bad response";
					Dispose();
					return false;
				}

				if (string.Equals(cmd, "OK", StringComparison.Ordinal))
				{
					IsConnected = true;
					LastWelcome = arg1;
					_readLoop = Task.Run(ReadLoop);
					return true;
				}

				LastError = string.IsNullOrWhiteSpace(arg1) ? "Join failed" : arg1;
				Dispose();
				return false;
			}
			catch (Exception ex)
			{
				LastError = ex.Message;
				Dispose();
				return false;
			}
		}

		private async Task ReadLoop()
		{
			try
			{
				while (_client != null && _client.Connected)
				{
					var line = await _reader.ReadLineAsync();
					if (line == null) break;
					if (!LanRoomProtocol.TryParseLine(line, out var cmd, out var arg1, out var arg2))
						continue;

					if (string.Equals(cmd, "ROSTER", StringComparison.Ordinal))
					{
						if (int.TryParse(arg1, out var mp)) LobbyMaxPlayers = mp;
						var csv = arg2 ?? string.Empty;
						if (string.IsNullOrWhiteSpace(csv))
						{
							_roster = Array.Empty<string>();
							_ready = Array.Empty<bool>();
						}
						else
						{
							var items = csv.Split(',');
							var names = new string[items.Length];
							var ready = new bool[items.Length];
							for (var i = 0; i < items.Length; i++)
							{
								var it = items[i];
								var p = it.Split('~');
								names[i] = p.Length > 0 ? p[0] : it;
								ready[i] = p.Length > 1 && p[1] == "1";
							}
							_roster = names;
							_ready = ready;
						}
						RosterChanged?.Invoke();
					}
					else if (string.Equals(cmd, "START", StringComparison.Ordinal))
					{
						if (!string.IsNullOrWhiteSpace(arg1))
						{
							var gp = 0;
							int.TryParse(arg2, out gp);
							StartRequested?.Invoke(arg1, gp);
						}
					}
				}
			}
			catch
			{
				// ignore
			}
			finally
			{
				Dispose();
			}
		}

		public void Dispose()
		{
			IsConnected = false;
			try { _stream?.Close(); } catch { }
			try { _client?.Close(); } catch { }
			_stream = null;
			_reader = null;
			_writer = null;
			_client = null;
			_readLoop = null;
			_roster = Array.Empty<string>();
			_ready = Array.Empty<bool>();
			LobbyMaxPlayers = 0;
			ConnectedHost = null;
		}
	}
}
