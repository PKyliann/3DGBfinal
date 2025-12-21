using System;
using StarterAssets;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CozyMenu
{
	public sealed class CozyNetOwnershipGate : NetworkBehaviour
	{
		private bool _lastEnabled;
		private bool _hasLastEnabled;
		private bool _cameraFollowInitialized;
		private Transform _mainCam;
		private float _ownerUnlockDeadline;

		public override void OnNetworkSpawn()
		{
			Apply(IsOwner);
			if (IsOwner)
				_ownerUnlockDeadline = Time.realtimeSinceStartup + 3.0f;
		}

		private void LateUpdate()
		{
			if (!IsSpawned || !IsOwner) return;
			RefreshOwnerEnablement();
			TryOwnerFollowCamera();
		}

		private void RefreshOwnerEnablement()
		{
			// Wait for the Ready/Go gate so both clients start simultaneously.
			if (!CozyNetBootstrap.LocalGo)
			{
				SetOwnerEnabled(false, "waiting for GO");
				return;
			}

			var spawn = GetComponent<CozyNetSpawnAssignment>();
			if (spawn == null) spawn = GetComponentInChildren<CozyNetSpawnAssignment>(true);
			var spawnReady = (spawn == null || spawn.Applied);
			// Fail-safe: if spawn assignment never completes (network var ordering/late spawn), don't soft-lock input forever.
			if (!spawnReady && Time.realtimeSinceStartup >= _ownerUnlockDeadline)
				spawnReady = true;
			var focused = Application.isFocused;
			var ready = spawnReady && focused;
			var reason = !spawnReady ? "waiting for spawn apply" : (!focused ? "window not focused" : "ready");
			SetOwnerEnabled(ready, reason);
		}

		private void SetOwnerEnabled(bool enabled, string reason)
		{
			if (!_hasLastEnabled || _lastEnabled != enabled)
			{
				_hasLastEnabled = true;
				_lastEnabled = enabled;
				if (IsOwner)
					Debug.Log($"[CozyNetcode] Owner controls {(enabled ? "ENABLED" : "DISABLED")}: {reason}");
			}

			var nt = GetComponent<CozyOwnerNetworkTransform>();
			if (nt == null) nt = GetComponentInChildren<CozyOwnerNetworkTransform>(true);
			if (nt != null) nt.enabled = enabled;

			var playerInput = GetComponent<PlayerInput>();
			if (playerInput == null) playerInput = GetComponentInChildren<PlayerInput>(true);
			if (playerInput != null)
			{
				// Important: toggling the PlayerInput component itself can leave action maps in a bad state
				// (especially across multiple build instances). Keep it enabled for the owner and gate via actions.
				playerInput.enabled = true;
				try
				{
					if (enabled)
					{
						playerInput.ActivateInput();
						// Force a valid gameplay action map.
						var map = !string.IsNullOrEmpty(playerInput.defaultActionMap) ? playerInput.defaultActionMap : "Player";
						try { playerInput.SwitchCurrentActionMap(map); } catch { /* ignore */ }
						if (playerInput.actions != null) playerInput.actions.Enable();
						if (playerInput.currentActionMap != null) playerInput.currentActionMap.Enable();
					}
					else
					{
						if (playerInput.actions != null) playerInput.actions.Disable();
						playerInput.DeactivateInput();
					}
				}
				catch
				{
					// ignore
				}
			}

			var controller = GetComponent<ThirdPersonController>();
			if (controller == null) controller = GetComponentInChildren<ThirdPersonController>(true);
			if (controller != null) controller.enabled = enabled;

			var inputs = GetComponent<StarterAssetsInputs>();
			if (inputs == null) inputs = GetComponentInChildren<StarterAssetsInputs>(true);
			if (inputs != null)
			{
				// Keep enabled so PlayerInput callbacks reliably update it.
				inputs.enabled = true;
				if (!enabled)
				{
					inputs.move = Vector2.zero;
					inputs.look = Vector2.zero;
					inputs.jump = false;
					inputs.sprint = false;
				}
			}

			var thrower = GetComponent<PlayerThrow>();
			if (thrower == null) thrower = GetComponentInChildren<PlayerThrow>(true);
			if (thrower != null) thrower.enabled = enabled;

			// Match StarterAssets third-person feel.
			try
			{
				if (enabled)
				{
					Cursor.lockState = CursorLockMode.Locked;
					Cursor.visible = false;
				}
				else
				{
					Cursor.lockState = CursorLockMode.None;
					Cursor.visible = true;
				}
			}
			catch
			{
				// ignore
			}
		}

		private void Apply(bool isOwner)
		{
			// Only the owning client should run local input/camera.
			var nt = GetComponent<CozyOwnerNetworkTransform>();
			if (nt == null) nt = GetComponentInChildren<CozyOwnerNetworkTransform>(true);
			if (nt != null) nt.enabled = !isOwner; // owner will re-enable after spawn assignment

			var playerInput = GetComponent<PlayerInput>();
			if (playerInput == null) playerInput = GetComponentInChildren<PlayerInput>(true);
			if (playerInput != null) playerInput.enabled = isOwner;

			var controller = GetComponent<ThirdPersonController>();
			if (controller == null) controller = GetComponentInChildren<ThirdPersonController>(true);
			if (controller != null) controller.enabled = isOwner;

			var inputs = GetComponent<StarterAssetsInputs>();
			if (inputs == null) inputs = GetComponentInChildren<StarterAssetsInputs>(true);
			if (inputs != null) inputs.enabled = isOwner;

			var thrower = GetComponent<PlayerThrow>();
			if (thrower == null) thrower = GetComponentInChildren<PlayerThrow>(true);
			if (thrower != null) thrower.enabled = isOwner;

			// Avoid CharacterController fighting network transform on non-owners.
			var cc = GetComponent<CharacterController>();
			if (cc == null) cc = GetComponentInChildren<CharacterController>(true);
			if (cc != null) cc.enabled = isOwner;

			// Always disable player-prefab cameras/audio listeners.
			// We keep a single stable MainCamera (fallback) so StarterAssets stays camera-relative.
			var cams = GetComponentsInChildren<Camera>(true);
			for (var i = 0; i < cams.Length; i++) cams[i].enabled = false;

			var listeners = GetComponentsInChildren<AudioListener>(true);
			for (var i = 0; i < listeners.Length; i++) listeners[i].enabled = false;

			// If Cinemachine is in use, only the owner should have active virtual cameras.
			var behaviours = GetComponentsInChildren<Behaviour>(true);
			for (var i = 0; i < behaviours.Length; i++)
			{
				var b = behaviours[i];
				if (b == null) continue;
				var tn = b.GetType().FullName;
				if (string.IsNullOrEmpty(tn)) continue;
				if (!tn.StartsWith("Cinemachine.", StringComparison.Ordinal)) continue;
				b.enabled = isOwner;
			}

			_cameraFollowInitialized = false;
			_mainCam = null;

			// If we're the owner, we will re-enable these once spawn assignment is applied.
			if (isOwner)
				SetOwnerEnabled(false, "initial owner gate");
		}

		private void TryOwnerFollowCamera()
		{
			var spawn = GetComponent<CozyNetSpawnAssignment>();
			if (spawn == null) spawn = GetComponentInChildren<CozyNetSpawnAssignment>(true);
			if (spawn != null && !spawn.Applied) return;

			// If Cinemachine is actively driving the camera, do nothing.
			if (IsAnyCinemachineCameraActive()) return;

			var cam = Camera.main;
			if (cam == null || !cam.enabled) return;
			_mainCam = cam.transform;

			// Prefer StarterAssets' assigned camera target (best compatibility).
			Transform camTarget = null;
			var tpc = GetComponentInChildren<ThirdPersonController>(true);
			if (tpc != null && tpc.CinemachineCameraTarget != null)
				camTarget = tpc.CinemachineCameraTarget.transform;
			if (camTarget == null)
			{
				var all = GetComponentsInChildren<Transform>(true);
				for (var i = 0; i < all.Length; i++)
				{
					var t = all[i];
					if (t == null) continue;
					if (string.Equals(t.name, "CinemachineCameraTarget", StringComparison.Ordinal))
					{
						camTarget = t;
						break;
					}
				}
			}

			Vector3 targetPos;
			Vector3 lookAt;
			if (camTarget != null)
			{
				// Fortnite-ish: fixed behind + above, using the camera target yaw.
				const float distance = 4.5f;
				const float height = 2.0f;
				var yawForward = camTarget.forward;
				yawForward.y = 0f;
				if (yawForward.sqrMagnitude < 0.001f) yawForward = transform.forward;
				yawForward.Normalize();
				var back = -yawForward;
				targetPos = camTarget.position + (back * distance) + (Vector3.up * height);
				lookAt = camTarget.position + Vector3.up * 0.5f;
			}
			else
			{
				const float distance = 3.2f;
				const float height = 1.6f;
				const float lookHeight = 1.4f;
				targetPos = transform.position - (transform.forward * distance) + (Vector3.up * height);
				lookAt = transform.position + (Vector3.up * lookHeight);
			}

			if (!_cameraFollowInitialized)
			{
				_mainCam.position = targetPos;
				_mainCam.rotation = Quaternion.LookRotation((lookAt - _mainCam.position).normalized, Vector3.up);
				_cameraFollowInitialized = true;
				return;
			}

			_mainCam.position = Vector3.Lerp(_mainCam.position, targetPos, 12f * Time.deltaTime);
			var desiredRot = Quaternion.LookRotation((lookAt - _mainCam.position).normalized, Vector3.up);
			_mainCam.rotation = Quaternion.Slerp(_mainCam.rotation, desiredRot, 12f * Time.deltaTime);
		}

		private static bool IsAnyCinemachineCameraActive()
		{
			try
			{
				// Only treat Cinemachine as active if the package exists AND there's an enabled CM behaviour.
				var brainType = Type.GetType("Cinemachine.CinemachineBrain, Cinemachine");
				if (brainType == null) return false;
				var main = Camera.main;
				if (main == null) return false;
				if (main.GetComponent(brainType) == null) return false;

				// Consider it active only if there's an enabled Cinemachine virtual camera.
				var vcamBaseType = Type.GetType("Cinemachine.CinemachineVirtualCameraBase, Cinemachine");
				if (vcamBaseType == null) return false;

				var allBehaviours = GameObject.FindObjectsOfType<Behaviour>(includeInactive: false);
				for (var i = 0; i < allBehaviours.Length; i++)
				{
					var b = allBehaviours[i];
					if (b == null || !b.enabled) continue;
					if (!vcamBaseType.IsInstanceOfType(b)) continue;
					return true;
				}
			}
			catch
			{
				// ignore
			}

			return false;
		}
	}
}
