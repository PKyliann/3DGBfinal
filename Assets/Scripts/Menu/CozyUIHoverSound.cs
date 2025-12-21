using UnityEngine;
using UnityEngine.EventSystems;

namespace CozyMenu
{
	internal sealed class CozyUIHoverSound : MonoBehaviour, IPointerEnterHandler
	{
		private static AudioClip s_clip;
		private static AudioSource s_source;

		public static void Ensure(AudioSource source)
		{
			if (s_source == null) s_source = source;
			if (s_clip != null) return;

			// Very soft, short tone (no external assets).
			const int sampleRate = 44100;
			var length = Mathf.RoundToInt(sampleRate * 0.035f);
			var data = new float[length];
			var freq = 880f;
			for (var i = 0; i < length; i++)
			{
				var t = i / (float)sampleRate;
				var env = Mathf.Exp(-t * 40f);
				data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.22f;
			}

			s_clip = AudioClip.Create("CozyHover", length, 1, sampleRate, false);
			s_clip.SetData(data, 0);
		}

		public void OnPointerEnter(PointerEventData eventData)
		{
			if (s_source == null || s_clip == null) return;
			s_source.PlayOneShot(s_clip, 0.35f);
		}
	}
}
