using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace CozyMenu
{
	[RequireComponent(typeof(NetworkTransform))]
	internal sealed class CozyNetPlayerMotor : NetworkBehaviour
	{
		[SerializeField] private float moveSpeed = 5f;
		[SerializeField] private float turnSpeed = 180f;

		public override void OnNetworkSpawn()
		{
			// Give each player a slightly different tint for quick debugging.
			var r = GetComponentInChildren<Renderer>();
			if (r != null)
			{
				var mat = r.material;
				if (IsOwner) mat.color = new Color(0.30f, 0.75f, 1.00f, 1f);
				else mat.color = new Color(1.00f, 0.55f, 0.35f, 1f);
			}
		}

		private void Update()
		{
			if (!IsSpawned || !IsOwner) return;

			var h = Input.GetAxisRaw("Horizontal");
			var v = Input.GetAxisRaw("Vertical");
			var dir = new Vector3(h, 0f, v);
			if (dir.sqrMagnitude > 1f) dir.Normalize();

			transform.position += dir * (moveSpeed * Time.deltaTime);

			if (dir.sqrMagnitude > 0.001f)
			{
				var target = Quaternion.LookRotation(dir, Vector3.up);
				transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * Time.deltaTime);
			}
		}
	}
}
