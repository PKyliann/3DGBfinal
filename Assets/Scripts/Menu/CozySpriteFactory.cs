using System.Collections.Generic;
using UnityEngine;

namespace CozyMenu
{
	internal static class CozySpriteFactory
	{
		private static readonly Dictionary<string, Sprite> Cache = new();

		public static Sprite RoundedRect(int size, int radiusPx)
		{
			size = Mathf.Clamp(size, 16, 256);
			radiusPx = Mathf.Clamp(radiusPx, 0, size / 2);
			var key = $"rr_{size}_{radiusPx}";
			if (Cache.TryGetValue(key, out var s) && s != null) return s;

			var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
			tex.name = key;
			tex.wrapMode = TextureWrapMode.Clamp;
			tex.filterMode = FilterMode.Bilinear;

			var pixels = new Color32[size * size];
			var r = radiusPx;
			var r2 = r * r;

			for (var y = 0; y < size; y++)
			{
				for (var x = 0; x < size; x++)
				{
					var inside = true;

					if (r > 0)
					{
						var dx = x < r ? (r - x) : x >= size - r ? (x - (size - r - 1)) : 0;
						var dy = y < r ? (r - y) : y >= size - r ? (y - (size - r - 1)) : 0;
						if (dx != 0 && dy != 0)
							inside = (dx * dx + dy * dy) <= r2;
					}

					pixels[y * size + x] = inside ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
				}
			}

			tex.SetPixels32(pixels);
			tex.Apply(false, true);

			// 9-slice border = radius so corners stay round.
			var border = new Vector4(radiusPx, radiusPx, radiusPx, radiusPx);
			s = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
			s.name = key;
			Cache[key] = s;
			return s;
		}

		public static Sprite Circle(int size)
		{
			size = Mathf.Clamp(size, 16, 256);
			var key = $"circle_{size}";
			if (Cache.TryGetValue(key, out var s) && s != null) return s;

			var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
			tex.name = key;
			tex.wrapMode = TextureWrapMode.Clamp;
			tex.filterMode = FilterMode.Bilinear;

			var pixels = new Color32[size * size];
			var c = (size - 1) * 0.5f;
			var r = c;
			var r2 = r * r;

			for (var y = 0; y < size; y++)
			{
				for (var x = 0; x < size; x++)
				{
					var dx = x - c;
					var dy = y - c;
					var inside = (dx * dx + dy * dy) <= r2;
					pixels[y * size + x] = inside ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
				}
			}

			tex.SetPixels32(pixels);
			tex.Apply(false, true);

			s = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
			s.name = key;
			Cache[key] = s;
			return s;
		}

		public static Texture2D SoftRadialGlow(int size)
		{
			size = Mathf.Clamp(size, 32, 512);
			var key = $"glow_{size}";
			if (Cache.TryGetValue(key, out var cached) && cached != null && cached.texture is Texture2D t2)
				return t2;

			var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
			tex.name = key;
			tex.wrapMode = TextureWrapMode.Clamp;
			tex.filterMode = FilterMode.Bilinear;

			var pixels = new Color32[size * size];
			var c = (size - 1) * 0.5f;
			var max = c;
			for (var y = 0; y < size; y++)
			{
				for (var x = 0; x < size; x++)
				{
					var dx = x - c;
					var dy = y - c;
					var d = Mathf.Sqrt(dx * dx + dy * dy) / max;
					var a = Mathf.Clamp01(1f - d);
					a = a * a * a;
					pixels[y * size + x] = new Color(1f, 1f, 1f, a);
				}
			}
			tex.SetPixels32(pixels);
			tex.Apply(false, true);

			return tex;
		}
	}
}
