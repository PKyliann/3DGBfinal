using System;
using System.Collections;
using Unity.Netcode;
using UnityEngine;

namespace CozyMenu
{
	// Server assigns a spawn pose; owning client applies it locally.
	// This is important when using owner-authoritative transforms.
	public sealed class CozyNetSpawnAssignment : NetworkBehaviour
	{
		private readonly NetworkVariable<uint> _poseSeq = new NetworkVariable<uint>(0,
			NetworkVariableReadPermission.Everyone,
			NetworkVariableWritePermission.Server);

		private readonly NetworkVariable<bool> _hasPose = new NetworkVariable<bool>(false,
			NetworkVariableReadPermission.Everyone,
			NetworkVariableWritePermission.Server);

		private readonly NetworkVariable<Vector3> _spawnPos = new NetworkVariable<Vector3>(Vector3.zero,
			NetworkVariableReadPermission.Everyone,
			NetworkVariableWritePermission.Server);

		private readonly NetworkVariable<Quaternion> _spawnRot = new NetworkVariable<Quaternion>(Quaternion.identity,
			NetworkVariableReadPermission.Everyone,
			NetworkVariableWritePermission.Server);

		private bool _applied;
		private Coroutine _applyRoutine;

		public bool Applied => _applied;

		public override void OnNetworkSpawn()
		{
			Debug.Log($"[CozyNetcode] SpawnAssignment spawned. IsOwner={IsOwner} IsServer={IsServer} Owner={OwnerClientId} HasPose={_hasPose.Value} PoseSeq={_poseSeq.Value}");
			_poseSeq.OnValueChanged += OnPoseSeqChanged;
			TryApply();
		}

		public override void OnNetworkDespawn()
		{
			_poseSeq.OnValueChanged -= OnPoseSeqChanged;
		}

		private void OnPoseSeqChanged(uint previous, uint current)
		{
			TryApply();
		}

		public void ServerAssignPose(Vector3 pos, Quaternion rot)
		{
			if (!IsServer) return;
			Debug.Log($"[CozyNetcode] Assign spawn pose to Owner={OwnerClientId} pos={pos} rotY={rot.eulerAngles.y:0.0}");
			_spawnPos.Value = pos;
			_spawnRot.Value = rot;
			_hasPose.Value = true;
			_poseSeq.Value = _poseSeq.Value + 1u;
		}

		private void TryApply()
		{
			if (_applied) return;
			if (!IsOwner) return;
			// _poseSeq is bumped after the server writes pose values.
			if (_poseSeq.Value == 0u) return;
			if (_applyRoutine != null) return;

			_applyRoutine = StartCoroutine(ApplyWhenReady());
		}

		private IEnumerator ApplyWhenReady()
		{
			// Give NGO a couple of frames to deliver the position/rotation variables after poseSeq.
			yield return null;
			yield return null;

			// Wait a short time for the scene to finish enabling colliders/physics.
			// This avoids raycasts missing or snapping into the wrong surface on clients.
			var deadline = Time.realtimeSinceStartup + 1.0f;
			var pos = _spawnPos.Value;
			var rot = _spawnRot.Value;

			while (Time.realtimeSinceStartup < deadline)
			{
				// Keep reading latest values in case they arrive late.
				pos = _spawnPos.Value;
				rot = _spawnRot.Value;
				if (TrySnapToGround(pos, out _))
					break;
				yield return null;
			}

			pos = _spawnPos.Value;
			rot = _spawnRot.Value;
			ApplyPoseSafely(pos, rot);
			_applied = true;
			Debug.Log($"[CozyNetcode] Applied spawn pose for Owner={OwnerClientId} finalPos={transform.position}");
			_applyRoutine = null;
		}

		private void ApplyPoseSafely(Vector3 pos, Quaternion rot)
		{
			var nt = GetComponent<CozyOwnerNetworkTransform>();
			if (nt == null) nt = GetComponentInChildren<CozyOwnerNetworkTransform>(true);
			if (nt != null) nt.enabled = false;

			// Snap to ground locally (colliders are authoritative in this scene).
			pos = SnapToGround(pos);

			// Lift to avoid starting inside the floor.
			var cc = GetComponentInChildren<CharacterController>();
			var lift = 0.5f;
			if (cc != null)
				lift = Mathf.Max(0.5f, (cc.height * 0.5f) + cc.skinWidth + 0.05f);
			pos += Vector3.up * lift;

			if (cc != null) cc.enabled = false;
			transform.SetPositionAndRotation(pos, rot);
			if (cc != null) cc.enabled = true;

			if (nt != null) nt.enabled = true;
		}

		private static Vector3 SnapToGround(Vector3 pos)
		{
			return TrySnapToGround(pos, out var snapped) ? snapped : pos;
		}

		private static bool TrySnapToGround(Vector3 pos, out Vector3 snapped)
		{
			snapped = pos;
			try
			{
				var origin = pos + Vector3.up * 200f;
				if (Physics.Raycast(origin, Vector3.down, out var hit, 700f, ~0, QueryTriggerInteraction.Ignore))
				{
					snapped = hit.point;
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
