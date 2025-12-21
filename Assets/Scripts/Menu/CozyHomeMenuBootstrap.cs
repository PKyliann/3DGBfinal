using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace CozyMenu
{
	public static class CozyHomeMenuBootstrap
	{
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		private static void Init()
		{
			var go = new GameObject("CozyHomeMenuSystem");
			go.hideFlags = HideFlags.DontSave;
			Object.DontDestroyOnLoad(go);
			go.AddComponent<CozyHomeMenuSystem>();
		}
	}

	internal sealed class CozyHomeMenuSystem : MonoBehaviour
	{
		private static CozyHomeMenuSystem s_instance;

		private CozyHomeMenuUI _ui;
		private string _lastSceneName;

		private void Awake()
		{
			// Robust singleton: with Enter Play Mode Options, events/statics can survive.
			// Ensure only one system runs, and destroy any duplicates.
			if (s_instance != null && s_instance != this)
			{
				Destroy(gameObject);
				return;
			}
			s_instance = this;
			Object.DontDestroyOnLoad(gameObject);

			SceneManager.sceneLoaded += OnSceneLoaded;
			SceneManager.activeSceneChanged += OnActiveSceneChanged;
			// In Editor, pressing Play does not necessarily trigger sceneLoaded.
			SyncForActiveScene();
		}

		private void Start()
		{
			// Safety net for projects with unusual initialization order.
			SyncForActiveScene();
		}

		private void OnDestroy()
		{
			SceneManager.sceneLoaded -= OnSceneLoaded;
			SceneManager.activeSceneChanged -= OnActiveSceneChanged;
			if (s_instance == this) s_instance = null;
		}

		private void SyncForActiveScene()
		{
			var scene = SceneManager.GetActiveScene();
			HandleSceneChange(scene);
		}

		private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
		{
			HandleSceneChange(scene);
		}

		private void OnActiveSceneChanged(Scene oldScene, Scene newScene)
		{
			HandleSceneChange(newScene);
		}

		private void Update()
		{
			// Extra safety: when scene reload is disabled, callbacks can be inconsistent.
			var active = SceneManager.GetActiveScene();
			var name = active.name;
			if (!string.Equals(name, _lastSceneName, StringComparison.Ordinal))
			{
				HandleSceneChange(active);
			}
		}

		private void HandleSceneChange(Scene scene)
		{
			_lastSceneName = scene.name;

			var isMenuScene = scene.name == CozyHomeMenuConfig.MenuSceneName;
			if (isMenuScene)
			{
				if (_ui == null)
				{
					_ui = gameObject.AddComponent<CozyHomeMenuUI>();
					_ui.BuildIfNeeded();
				}

				_ui.Show();
				return;
			}

			// Outside the menu scene, teardown so it never covers gameplay.
			CleanupStrayMenuUIRoots();
			if (_ui != null)
			{
				try { _ui.Teardown(); } catch { }
				Destroy(_ui);
				_ui = null;
			}
		}

		private static void CleanupStrayMenuUIRoots()
		{
			// Safety net for Editor edge-cases where the UI root can survive without a live component reference.
			var canvases = Resources.FindObjectsOfTypeAll<Canvas>();
			if (canvases == null || canvases.Length == 0) return;

			for (var i = 0; i < canvases.Length; i++)
			{
				var c = canvases[i];
				if (c == null) continue;
				var go = c.gameObject;
				if (go == null) continue;

				if (string.Equals(go.name, "CozyHomeMenuUIRoot", StringComparison.Ordinal) ||
					string.Equals(go.name, "CozyHomeMenuSystem", StringComparison.Ordinal))
				{
					Destroy(go);
				}
			}
		}
	}
}
