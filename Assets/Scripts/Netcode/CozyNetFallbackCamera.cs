using UnityEngine;

namespace CozyMenu
{
	internal sealed class CozyNetFallbackCamera : MonoBehaviour
	{
		private Camera _cam;

		private void Awake()
		{
			_cam = GetComponent<Camera>();
		}
	}
}
