using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace CozyMenu
{
	internal sealed class CozyNetLoadingScreen : MonoBehaviour
	{
		private CanvasGroup _group;
		private bool _shown;
		private Coroutine _fade;

		public void EnsureCreated()
		{
			if (_group != null) return;

			var canvasGo = new GameObject("CozyNetLoadingCanvas");
			// Must be a root object for DontDestroyOnLoad.
			DontDestroyOnLoad(canvasGo);

			var canvas = canvasGo.AddComponent<Canvas>();
			canvas.renderMode = RenderMode.ScreenSpaceOverlay;
			canvas.sortingOrder = short.MaxValue;

			canvasGo.AddComponent<CanvasScaler>();
			canvasGo.AddComponent<GraphicRaycaster>();

			_group = canvasGo.AddComponent<CanvasGroup>();
			_group.alpha = 0f;
			_group.interactable = false;
			_group.blocksRaycasts = false;

			var panelGo = new GameObject("Panel");
			panelGo.transform.SetParent(canvasGo.transform, false);
			var img = panelGo.AddComponent<Image>();
			img.color = Color.black;

			var rt = panelGo.GetComponent<RectTransform>();
			rt.anchorMin = Vector2.zero;
			rt.anchorMax = Vector2.one;
			rt.offsetMin = Vector2.zero;
			rt.offsetMax = Vector2.zero;
		}

		public void ShowImmediate()
		{
			EnsureCreated();
			_shown = true;
			if (_fade != null) StopCoroutine(_fade);
			_group.alpha = 1f;
			_group.blocksRaycasts = true;
			_group.interactable = true;
		}

		public void FadeOut(float duration)
		{
			EnsureCreated();
			if (!_shown) return;
			if (_fade != null) StopCoroutine(_fade);
			_fade = StartCoroutine(FadeOutRoutine(duration));
		}

		private IEnumerator FadeOutRoutine(float duration)
		{
			var start = _group.alpha;
			var t = 0f;
			while (t < duration)
			{
				t += Time.unscaledDeltaTime;
				_group.alpha = Mathf.Lerp(start, 0f, Mathf.Clamp01(t / Mathf.Max(0.0001f, duration)));
				yield return null;
			}
			_group.alpha = 0f;
			_group.blocksRaycasts = false;
			_group.interactable = false;
			_shown = false;
			_fade = null;
		}
	}
}
