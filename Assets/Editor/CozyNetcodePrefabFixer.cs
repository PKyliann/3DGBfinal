#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace CozyMenu
{
	internal static class CozyNetcodePrefabFixer
	{
		private const string MyPlayerPrefabPath = "Assets/Resources/MyPlayer.prefab";

		[InitializeOnLoadMethod]
		private static void EnsureMyPlayerIsNetworkPrefabOnLoad()
		{
			// Run once per editor launch; keep it quiet unless something needs fixing.
			TryFixMyPlayerPrefab(logIfNoChange: false);
		}

		[MenuItem("Tools/Cozy/Fix MyPlayer Network Prefab")]
		private static void FixFromMenu()
		{
			TryFixMyPlayerPrefab(logIfNoChange: true);
		}

		private static void TryFixMyPlayerPrefab(bool logIfNoChange)
		{
			var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MyPlayerPrefabPath);
			if (prefab == null)
			{
				if (logIfNoChange)
					Debug.LogWarning($"[CozyNetcode] Could not find {MyPlayerPrefabPath}.");
				return;
			}

			var root = PrefabUtility.LoadPrefabContents(MyPlayerPrefabPath);
			var changed = false;
			try
			{
				if (root.GetComponent<Unity.Netcode.NetworkObject>() == null)
				{
					root.AddComponent<Unity.Netcode.NetworkObject>();
					changed = true;
				}

				if (root.GetComponent<CozyOwnerNetworkTransform>() == null)
				{
					root.AddComponent<CozyOwnerNetworkTransform>();
					changed = true;
				}

				if (root.GetComponent<CozyNetOwnershipGate>() == null)
				{
					root.AddComponent<CozyNetOwnershipGate>();
					changed = true;
				}

				if (root.GetComponent<CozyNetSpawnAssignment>() == null)
				{
					root.AddComponent<CozyNetSpawnAssignment>();
					changed = true;
				}

				if (root.GetComponent<CozyNetAnimatorSync>() == null)
				{
					root.AddComponent<CozyNetAnimatorSync>();
					changed = true;
				}

				// PlayerHealth is now a NetworkBehaviour; ensure it exists on the prefab root or children already.
				// (We don't auto-add it here because your prefab likely already contains it.)

				// Sync animations for remote players.
				var na = root.GetComponent<Unity.Netcode.Components.NetworkAnimator>();
				if (na == null)
				{
					na = root.AddComponent<Unity.Netcode.Components.NetworkAnimator>();
					changed = true;
				}

				// Ensure NetworkAnimator targets the Animator on the rig (usually a child on StarterAssets characters).
				var anim = root.GetComponentInChildren<Animator>(true);
				if (na != null && anim != null)
				{
					var so = new SerializedObject(na);
					var prop = so.FindProperty("m_Animator");
					if (prop != null && prop.objectReferenceValue != anim)
					{
						prop.objectReferenceValue = anim;
						so.ApplyModifiedPropertiesWithoutUndo();
						changed = true;
					}
				}

				// Fix the projectile prefab referenced by PlayerThrow (if any) so throws can be synchronized.
				var thrower = root.GetComponentInChildren<PlayerThrow>(true);
				if (thrower != null && thrower.projectilePrefab != null)
				{
					changed |= TryFixProjectilePrefab(thrower.projectilePrefab);
				}

				if (changed)
				{
					PrefabUtility.SaveAsPrefabAsset(root, MyPlayerPrefabPath);
					Debug.Log($"[CozyNetcode] Updated {MyPlayerPrefabPath}: added Netcode components.");
				}
				else if (logIfNoChange)
				{
					Debug.Log($"[CozyNetcode] {MyPlayerPrefabPath} already contains required Netcode components.");
				}
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
		}

		private static bool TryFixProjectilePrefab(GameObject projectilePrefab)
		{
			try
			{
				var path = AssetDatabase.GetAssetPath(projectilePrefab);
				if (string.IsNullOrEmpty(path)) return false;
				var pr = PrefabUtility.LoadPrefabContents(path);
				var changed = false;
				try
				{
					if (pr.GetComponent<Unity.Netcode.NetworkObject>() == null)
					{
						pr.AddComponent<Unity.Netcode.NetworkObject>();
						changed = true;
					}

					// Server-authoritative transform sync for projectiles.
					if (pr.GetComponent<Unity.Netcode.Components.NetworkTransform>() == null)
					{
						pr.AddComponent<Unity.Netcode.Components.NetworkTransform>();
						changed = true;
					}

					// If it uses Rigidbody physics, also sync rigidbody state.
					if (pr.GetComponent<Rigidbody>() != null && pr.GetComponent<Unity.Netcode.Components.NetworkRigidbody>() == null)
					{
						pr.AddComponent<Unity.Netcode.Components.NetworkRigidbody>();
						changed = true;
					}

					if (changed)
					{
						PrefabUtility.SaveAsPrefabAsset(pr, path);
						Debug.Log($"[CozyNetcode] Updated projectile prefab for Netcode: {path}");
					}
				}
				finally
				{
					PrefabUtility.UnloadPrefabContents(pr);
				}
				return changed;
			}
			catch
			{
				return false;
			}
		}
	}
}
#endif
