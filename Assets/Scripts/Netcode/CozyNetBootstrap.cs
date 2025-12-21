using System;
using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;
using Unity.Collections;

namespace CozyMenu
{
	internal sealed class CozyNetBootstrap : MonoBehaviour
	{
		private static CozyNetBootstrap _instance;
		private static Action<ulong> _onClientConnected;
		private static GameObject _playerTemplate;
		private static readonly Dictionary<ulong, Transform> _spawnByClientId = new Dictionary<ulong, Transform>();
		private const string SpawnMsgName = "COZY_SPAWNPOSE";
		private const string ReadyMsgName = "COZY_READY";
		private const string GoMsgName = "COZY_GO";
		private static int _registeredMsgNetworkManagerId = -1;
		private static bool _pendingLocalSpawn;
		private static Vector3 _pendingLocalPos;
		private static Quaternion _pendingLocalRot;
		private static bool _localGo;
		private static bool _sentReady;
		private static float _readyDeadline;
		private static readonly HashSet<ulong> _readyOnServer = new HashSet<ulong>();
		private CozyNetLoadingScreen _loading;

		internal static bool LocalGo => _localGo;

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
		private static void Create()
		{
			if (_instance != null) return;
			var go = new GameObject("CozyNetBootstrap");
			DontDestroyOnLoad(go);
			_instance = go.AddComponent<CozyNetBootstrap>();

			// Prevent one keyboard from controlling multiple running builds.
			// Ensures the unfocused window stops processing input.
			try
			{
				// Keep networking/lobby running even when not focused.
				Application.runInBackground = true;
				// Some InputSystem background behaviors can fully disable keyboard/mouse in builds.
				// We gate local control via Application.isFocused in CozyNetOwnershipGate instead.
				if (InputSystem.settings != null)
					InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
			}
			catch
			{
				// ignore
			}
		}

		private void OnEnable()
		{
			SceneManager.sceneLoaded += OnSceneLoaded;
		}

		private void OnDisable()
		{
			SceneManager.sceneLoaded -= OnSceneLoaded;
		}

		private void Update()
		{
			if (_pendingLocalSpawn)
				ApplyPendingLocalSpawnIfReady();

			// Always tick the ready/go gate during net sessions.
			TickReadyGate();
		}

		private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
		{
			if (!CozyNetSession.Pending) return;
			if (string.IsNullOrWhiteSpace(CozyNetSession.TargetScene)) return;
			if (!string.Equals(scene.name, CozyNetSession.TargetScene, StringComparison.Ordinal)) return;

			EnsureNetworkManager();
			EnsureLoadingScreen();
			EnsureFallbackCamera();
			StartNetForScene();
		}

		private void EnsureLoadingScreen()
		{
			if (_loading == null)
				_loading = gameObject.GetComponent<CozyNetLoadingScreen>();
			if (_loading == null)
				_loading = gameObject.AddComponent<CozyNetLoadingScreen>();
			_loading.ShowImmediate();
		}

		private static void EnsureFallbackCamera()
		{
			// If the match scene has no camera until the player spawns, create a temporary one
			// so you don't see an empty skybox.
			var cams = GameObject.FindObjectsOfType<Camera>(includeInactive: false);
			for (var i = 0; i < cams.Length; i++)			{
				if (cams[i] != null && cams[i].enabled) return;
			}

			var go = new GameObject("CozyFallbackCamera");
			DontDestroyOnLoad(go);
			var cam = go.AddComponent<Camera>();
			cam.clearFlags = CameraClearFlags.Skybox;
			cam.nearClipPlane = 0.1f;
			cam.farClipPlane = 5000f;
			go.tag = "MainCamera";
			if (go.GetComponent<AudioListener>() == null)
				go.AddComponent<AudioListener>();
			go.AddComponent<CozyNetFallbackCamera>();

			// If Cinemachine is present, add a brain so the player's virtual camera can drive this fallback camera.
			TryAddCinemachineBrain(go);

			var spawns = FindSpawnPoints();
			var p1 = spawns.Count > 0 ? spawns[0].position : new Vector3(0f, 3f, -6f);
			var p2 = spawns.Count > 1 ? spawns[1].position : (spawns.Count > 0 ? (p1 + Vector3.forward) : Vector3.zero);
			go.transform.position = p1 + new Vector3(0f, 2.2f, -4.5f);
			var look = (p2 - go.transform.position);
			if (look.sqrMagnitude < 0.01f) look = Vector3.forward;
			go.transform.rotation = Quaternion.LookRotation(look.normalized, Vector3.up);
		}

		private static void TryAddCinemachineBrain(GameObject cameraGo)
		{
			try
			{
				if (cameraGo == null) return;
				var t = Type.GetType("Cinemachine.CinemachineBrain, Cinemachine");
				if (t == null) return;
				if (cameraGo.GetComponent(t) != null) return;
				cameraGo.AddComponent(t);
			}
			catch
			{
				// ignore
			}
		}

		private static void EnsureNetworkManager()
		{
			if (NetworkManager.Singleton != null) return;

			var nmGo = new GameObject("CozyNetworkManager");
			DontDestroyOnLoad(nmGo);

			var transport = nmGo.AddComponent<UnityTransport>();
			var nm = nmGo.AddComponent<NetworkManager>();

			// Set a safe baseline config.
			nm.NetworkConfig = new NetworkConfig
			{
				EnableSceneManagement = false,
				ConnectionData = Array.Empty<byte>(),
				NetworkTransport = transport,
				PlayerPrefab = null,
				TickRate = 30
			};

			RegisterRuntimePlayerPrefab(nm);
			RegisterSpawnMessageIfNeeded(nm);
		}

		private static void RegisterSpawnMessageIfNeeded(NetworkManager nm)
		{
			if (nm == null) return;
			var nmId = nm.GetInstanceID();
			if (_registeredMsgNetworkManagerId == nmId) return;
			try
			{
				// Register on this specific NetworkManager instance.
				// Duplicate registration can throw, so keep each guarded.
				try { nm.CustomMessagingManager.RegisterNamedMessageHandler(SpawnMsgName, OnSpawnPoseMessage); } catch { /* ignore */ }
				try { nm.CustomMessagingManager.RegisterNamedMessageHandler(ReadyMsgName, OnReadyMessage); } catch { /* ignore */ }
				try { nm.CustomMessagingManager.RegisterNamedMessageHandler(GoMsgName, OnGoMessage); } catch { /* ignore */ }
				_registeredMsgNetworkManagerId = nmId;
			}
			catch
			{
				// ignore
			}
		}

		private static void OnReadyMessage(ulong senderClientId, FastBufferReader reader)
		{
			var nm = NetworkManager.Singleton;
			if (nm == null || !nm.IsServer) return;
			_readyOnServer.Add(senderClientId);
			try
			{
				var total = nm.ConnectedClientsList != null ? nm.ConnectedClientsList.Count : 0;
				Debug.Log($"[CozyNetcode] READY received from {senderClientId}. ({_readyOnServer.Count}/{total})");
			}
			catch
			{
				// ignore
			}
			TrySendGoIfEveryoneReady(nm);
		}

		private static void OnGoMessage(ulong senderClientId, FastBufferReader reader)
		{
			_localGo = true;
			Debug.Log("[CozyNetcode] GO received.");

			// Hide loading screen if present.
			try
			{
				if (_instance != null)
				{
					var ls = _instance.GetComponent<CozyNetLoadingScreen>();
					if (ls != null) ls.FadeOut(0.35f);
				}
			}
			catch
			{
				// ignore
			}
		}

		private static void OnSpawnPoseMessage(ulong senderClientId, FastBufferReader reader)
		{
			try
			{
				reader.ReadValueSafe(out float px);
				reader.ReadValueSafe(out float py);
				reader.ReadValueSafe(out float pz);
				reader.ReadValueSafe(out float rx);
				reader.ReadValueSafe(out float ry);
				reader.ReadValueSafe(out float rz);
				reader.ReadValueSafe(out float rw);
				_pendingLocalPos = new Vector3(px, py, pz);
				_pendingLocalRot = new Quaternion(rx, ry, rz, rw);
				_pendingLocalSpawn = true;
				Debug.Log($"[CozyNetcode] Received spawn pose from {senderClientId}: pos={_pendingLocalPos}");
			}
			catch
			{
				// ignore
			}
		}

		private static void RegisterRuntimePlayerPrefab(NetworkManager nm)
		{
			// Prefer spawning your existing fighter prefab.
			// IMPORTANT: put it at Assets/Resources/MyPlayer.prefab so Resources.Load can find it.
			var myPlayer = Resources.Load<GameObject>("MyPlayer");
			GameObject playerPrefab;
			if (myPlayer != null && myPlayer.GetComponent<NetworkObject>() != null)
			{
				// IMPORTANT (NGO): this must be the prefab ASSET with a NetworkObject already on it,
				// otherwise the GlobalObjectIdHash won't be stable and clients won't spawn it.
				playerPrefab = myPlayer;

				if (playerPrefab.GetComponent<CozyOwnerNetworkTransform>() == null)
				{
					Debug.LogError("[CozyNetcode] MyPlayer prefab is missing CozyOwnerNetworkTransform. " +
						"An editor fixer should auto-add it, but if you see this in a build then the prefab asset wasn't saved with the component.");
				}
				if (playerPrefab.GetComponent<CozyNetOwnershipGate>() == null)
				{
					Debug.LogError("[CozyNetcode] MyPlayer prefab is missing CozyNetOwnershipGate. " +
						"An editor fixer should auto-add it, but if you see this in a build then the prefab asset wasn't saved with the component.");
				}
			}
			else
			{
				if (myPlayer != null && myPlayer.GetComponent<NetworkObject>() == null)
				{
					Debug.LogError("[CozyNetcode] MyPlayer.prefab exists but is missing NetworkObject, so Netcode cannot spawn it. Falling back to capsule player.");
				}

				// Fallback: simple capsule you can move with WASD.
				playerPrefab = GameObject.CreatePrimitive(PrimitiveType.Capsule);
				playerPrefab.name = "CozyNetPlayer";
				playerPrefab.SetActive(false);
				playerPrefab.AddComponent<NetworkObject>();
				playerPrefab.AddComponent<CozyOwnerNetworkTransform>();
				playerPrefab.AddComponent<CozyNetPlayerMotor>();
			}

			if (myPlayer == null)
				DontDestroyOnLoad(playerPrefab);
			_playerTemplate = playerPrefab;

			nm.NetworkConfig.PlayerPrefab = playerPrefab;

			// Register the prefab as spawnable.
			// NGO API differs across versions; prefer NetworkManager.AddNetworkPrefab when available.
			TryRegisterPrefab(nm, playerPrefab);

			// If the player can throw a projectile, also register that prefab as spawnable.
			try
			{
				var thrower = playerPrefab != null ? playerPrefab.GetComponentInChildren<PlayerThrow>(true) : null;
				var proj = thrower != null ? thrower.projectilePrefab : null;
				if (proj != null && proj.GetComponent<NetworkObject>() != null)
					TryRegisterPrefab(nm, proj);
			}
			catch
			{
				// ignore
			}
		}

		private static void TryRegisterPrefab(NetworkManager nm, GameObject prefab)
		{
			try
			{
				if (nm == null || prefab == null) return;
				var mi = typeof(NetworkManager).GetMethod("AddNetworkPrefab", new[] { typeof(GameObject) });
				if (mi != null)
				{
					mi.Invoke(nm, new object[] { prefab });
				}
			}
			catch
			{
				// ignore
			}
		}

		private static void StartNetForScene()
		{
			var nm = NetworkManager.Singleton;
			if (nm == null) return;
			_spawnByClientId.Clear();
			RegisterSpawnMessageIfNeeded(nm);
			_localGo = false;
			_sentReady = false;
			_readyDeadline = Time.realtimeSinceStartup + 12f;
			_readyOnServer.Clear();

			var utp = nm.NetworkConfig.NetworkTransport as UnityTransport;
			if (utp != null)
			{
				// For host, address is ignored. For client, use host IP.
				utp.SetConnectionData(CozyNetSession.HostAddress, CozyNetSession.Port);
			}

			Debug.Log($"[CozyNetcode] Starting net. Mode={CozyNetSession.CurrentMode} Scene={CozyNetSession.TargetScene} Host={CozyNetSession.HostAddress}:{CozyNetSession.Port}");

			// Spawn locations: use Spawn1/Spawn2 if present, otherwise fallback.
			var spawns = FindSpawnPoints();
			Debug.Log($"[CozyNetcode] Found {spawns.Count} spawn points in active scene '{SceneManager.GetActiveScene().name}'.");
			for (var i = 0; i < spawns.Count && i < 8; i++)
			{
				var s = spawns[i];
				if (s == null) continue;
				Debug.Log($"[CozyNetcode] Spawn[{i}] {s.name} pos={s.position}");
			}

			if (_onClientConnected != null)
				nm.OnClientConnectedCallback -= _onClientConnected;
			_onClientConnected = clientId =>
			{
				if (!nm.IsServer) return;
				var t = PickSpawnForClient(clientId, spawns);
				Debug.Log($"[CozyNetcode] Client connected: {clientId}. Spawn={(t != null ? t.name : "<none>")}");

				var pose = ComputeSpawnPose(t);

				var player = nm.SpawnManager.GetPlayerNetworkObject(clientId);
				if (player == null)
				{
					// Some NGO versions won't auto-spawn a player when starting late;
					// explicitly spawn the player object for this client.
					if (_playerTemplate == null) return;
					try
					{
						var go = GameObject.Instantiate(_playerTemplate);
						go.name = _playerTemplate.name + "_" + clientId;
						go.SetActive(true);
						go.transform.SetPositionAndRotation(pose.pos, pose.rot);
						var no = go.GetComponent<NetworkObject>();
						if (no == null)
						{
							Debug.LogError("[CozyNetcode] Player prefab instance is missing NetworkObject at spawn time.");
							return;
						}
						no.SpawnAsPlayerObject(clientId, destroyWithScene: true);

						var assign = go.GetComponent<CozyNetSpawnAssignment>();
						if (assign == null) assign = go.GetComponentInChildren<CozyNetSpawnAssignment>(true);
						if (assign != null) assign.ServerAssignPose(pose.pos, pose.rot);

						SendSpawnPoseToClient(nm, clientId, pose.pos, pose.rot);

						Debug.Log($"[CozyNetcode] Spawned player for client {clientId} ({go.name}).");
					}
					catch (Exception ex)
					{
						Debug.LogError($"[CozyNetcode] Failed to spawn player for client {clientId}: {ex}");
					}
					return;
				}

				player.transform.SetPositionAndRotation(pose.pos, pose.rot);
				var existingAssign = player.GetComponent<CozyNetSpawnAssignment>();
				if (existingAssign == null) existingAssign = player.GetComponentInChildren<CozyNetSpawnAssignment>(true);
				if (existingAssign != null) existingAssign.ServerAssignPose(pose.pos, pose.rot);
				SendSpawnPoseToClient(nm, clientId, pose.pos, pose.rot);
			};
			nm.OnClientConnectedCallback += _onClientConnected;

			if (CozyNetSession.CurrentMode == CozyNetSession.Mode.Host)
			{
				var ok = nm.StartHost();
				Debug.Log($"[CozyNetcode] StartHost() => {ok}");
				// Host is a player too; mark self ready once local spawn applied.
			}
			else if (CozyNetSession.CurrentMode == CozyNetSession.Mode.Client)
			{
				var ok = nm.StartClient();
				Debug.Log($"[CozyNetcode] StartClient() => {ok}");
			}

			CozyNetSession.Clear();
		}

		private void TickReadyGate()
		{
			var nm = NetworkManager.Singleton;
			if (nm == null) return;
			if (!nm.IsListening) return;
			if (_localGo) return;

			// Hard timeout: never keep players on a black screen forever.
			if (Time.realtimeSinceStartup > _readyDeadline)
			{
				if (nm.IsServer)
				{
					Debug.LogWarning("[CozyNetcode] Ready gate timeout on host: forcing GO for all clients.");
					try
					{
						for (var i = 0; i < nm.ConnectedClientsList.Count; i++)
						{
							var cid = nm.ConnectedClientsList[i].ClientId;
							using var w = new FastBufferWriter(1, Allocator.Temp);
							nm.CustomMessagingManager.SendNamedMessage(GoMsgName, cid, w);
						}
					}
					catch
					{
						// ignore
					}
					_localGo = true;
					if (_loading != null) _loading.FadeOut(0.35f);
				}
				else
				{
					Debug.LogWarning("[CozyNetcode] Ready gate timeout on client: forcing GO locally.");
					_localGo = true;
					if (_loading != null) _loading.FadeOut(0.35f);
				}
				return;
			}

			// Determine local readiness: local player exists AND spawn assignment applied (if present).
			var player = nm.SpawnManager?.GetPlayerNetworkObject(nm.LocalClientId);
			if (player == null)
				return;

			var spawn = player.GetComponentInChildren<CozyNetSpawnAssignment>(true);
			var spawnReady = (spawn == null || spawn.Applied);
			if (!spawnReady)
				return;

			if (!_sentReady)
			{
				_sentReady = true;
				if (nm.IsServer)
				{
					_readyOnServer.Add(nm.LocalClientId);
					TrySendGoIfEveryoneReady(nm);
				}
				else
				{
					try
					{
						using var w = new FastBufferWriter(1, Allocator.Temp);
						nm.CustomMessagingManager.SendNamedMessage(ReadyMsgName, NetworkManager.ServerClientId, w);
						Debug.Log("[CozyNetcode] READY sent.");
					}
					catch
					{
						// ignore
					}
				}
			}
		}

		private static void TrySendGoIfEveryoneReady(NetworkManager nm)
		{
			try
			{
				if (nm == null || !nm.IsServer) return;
				var total = nm.ConnectedClientsList != null ? nm.ConnectedClientsList.Count : 0;
				if (total <= 0) return;
				if (_readyOnServer.Count < total) return;
				Debug.Log($"[CozyNetcode] All clients READY ({_readyOnServer.Count}/{total}). Sending GO.");
				for (var i = 0; i < nm.ConnectedClientsList.Count; i++)
				{
					var cid = nm.ConnectedClientsList[i].ClientId;
					using var w = new FastBufferWriter(1, Allocator.Temp);
					nm.CustomMessagingManager.SendNamedMessage(GoMsgName, cid, w);
				}
				// Host should also go.
				_localGo = true;
				try
				{
					if (_instance != null)
					{
						var ls = _instance.GetComponent<CozyNetLoadingScreen>();
						if (ls != null) ls.FadeOut(0.35f);
					}
				}
				catch
				{
					// ignore
				}
			}
			catch
			{
				// ignore
			}
		}

		private static void SendSpawnPoseToClient(NetworkManager nm, ulong clientId, Vector3 pos, Quaternion rot)
		{
			try
			{
				if (nm == null) return;
				if (nm.CustomMessagingManager == null) return;
				using var writer = new FastBufferWriter(7 * sizeof(float), Allocator.Temp);
				writer.WriteValueSafe(pos.x);
				writer.WriteValueSafe(pos.y);
				writer.WriteValueSafe(pos.z);
				writer.WriteValueSafe(rot.x);
				writer.WriteValueSafe(rot.y);
				writer.WriteValueSafe(rot.z);
				writer.WriteValueSafe(rot.w);
				nm.CustomMessagingManager.SendNamedMessage(SpawnMsgName, clientId, writer);
			}
			catch
			{
				// ignore
			}
		}

		private static void ApplyPendingLocalSpawnIfReady()
		{
			var nm = NetworkManager.Singleton;
			if (nm == null || !nm.IsClient) return;

			var player = nm.SpawnManager?.GetPlayerNetworkObject(nm.LocalClientId);
			if (player == null) return;

			var pos = SnapToGroundLocal(_pendingLocalPos);
			pos += Vector3.up * 1.5f;

			var cc = player.GetComponentInChildren<CharacterController>(true);
			var nt = player.GetComponentInChildren<CozyOwnerNetworkTransform>(true);
			if (nt != null) nt.enabled = false;
			if (cc != null) cc.enabled = false;
			player.transform.SetPositionAndRotation(pos, _pendingLocalRot);
			if (cc != null) cc.enabled = true;
			if (nt != null) nt.enabled = true;

			_pendingLocalSpawn = false;
			Debug.Log($"[CozyNetcode] Applied local spawn pose at {pos}");
		}

		private static Vector3 SnapToGroundLocal(Vector3 pos)
		{
			try
			{
				var origin = pos + Vector3.up * 400f;
				if (Physics.Raycast(origin, Vector3.down, out var hit, 1200f, ~0, QueryTriggerInteraction.Ignore))
					return hit.point;
			}
			catch
			{
				// ignore
			}
			return pos;
		}

		private static Transform PickSpawnForClient(ulong clientId, List<Transform> spawns)
		{
			if (_spawnByClientId.TryGetValue(clientId, out var already) && already != null)
				return already;

			Transform picked = null;
			if (spawns != null && spawns.Count > 0)
			{
				// Deterministically pick the first unused spawn, so players never stack on the same point.
				var used = new HashSet<Transform>(_spawnByClientId.Values);
				for (var i = 0; i < spawns.Count; i++)
				{
					var t = spawns[i];
					if (t == null) continue;
					if (used.Contains(t)) continue;
					picked = t;
					break;
				}

				if (picked == null)
					picked = spawns[(int)(clientId % (ulong)spawns.Count)];
			}

			_spawnByClientId[clientId] = picked;
			return picked;
		}

		private static List<Transform> FindSpawnPoints()
		{
			// Supports Spawn1..Spawn4 (and any Spawn<digits> objects).
			var result = new List<(int order, Transform t)>();
			try
			{
				var activeScene = SceneManager.GetActiveScene();
				var all = GameObject.FindObjectsOfType<Transform>(includeInactive: true);
				for (var i = 0; i < all.Length; i++)
				{
					var t = all[i];
					if (t == null) continue;
					if (t.gameObject == null) continue;
					// Only consider spawn points that belong to the active match scene.
					if (t.gameObject.scene != activeScene) continue;
					var n = t.name;
					if (string.IsNullOrEmpty(n)) continue;
					if (!TryParseSpawnIndex(n, out var idx)) continue;
					result.Add((idx, t));
				}
			}
			catch
			{
				// ignore
			}

			result.Sort((a, b) => a.order.CompareTo(b.order));
			var outList = new List<Transform>(result.Count);
			for (var i = 0; i < result.Count; i++)
				outList.Add(result[i].t);
			return outList;
		}

		private static bool TryParseSpawnIndex(string name, out int index)
		{
			index = 0;
			if (string.IsNullOrEmpty(name)) return false;
			if (!name.StartsWith("Spawn", StringComparison.OrdinalIgnoreCase)) return false;
			if (name.Length <= 5) return false;
			var v = 0;
			for (var i = 5; i < name.Length; i++)
			{
				var c = name[i];
				if (c < '0' || c > '9') return false;
				v = (v * 10) + (c - '0');
			}
			if (v <= 0) return false;
			index = v;
			return true;
		}

		private static (Vector3 pos, Quaternion rot) ComputeSpawnPose(Transform spawn)
		{
			var pos = spawn != null ? spawn.position : Vector3.zero;
			var rot = spawn != null ? spawn.rotation : Quaternion.identity;

			// Keep the server pose safely above ground too (clients will re-snap locally).
			pos += Vector3.up * 1.5f;
			return (pos, rot);
		}
	}
}
