using Godot;
using System.Collections.Generic;

namespace Openesport.Online
{
	/// <summary>Petites icônes du HUD, dessinées (pas d'image) : joueurs vivants, équipes, éliminations, dégâts, zone, minuteurs.</summary>
	public partial class HudIcon : Control
	{
		public enum Kind { Alive, Teams, Kills, Damage, Zone, Shrinking, Waiting, ZoneDamage }

		public Kind Icon;
		public Color Tint = Colors.White;
		private const float S = 18f;

		public HudIcon() { CustomMinimumSize = new Vector2(S, S); MouseFilter = MouseFilterEnum.Ignore; SizeFlagsVertical = SizeFlags.ShrinkCenter; }

		public override void _Draw()
		{
			var c = new Vector2(S, S) * 0.5f;
			var shadow = new Color(0, 0, 0, 0.8f);
			void Disc(Vector2 p, float r, Color col) { DrawCircle(p, r + 1.2f, shadow); DrawCircle(p, r, col); }
			void Line(Vector2 a, Vector2 b, float w) { DrawLine(a, b, shadow, w + 2f, true); DrawLine(a, b, Tint, w, true); }
			void Ring(Vector2 p, float r, float w) { DrawArc(p, r, 0, Mathf.Tau, 24, shadow, w + 2f, true); DrawArc(p, r, 0, Mathf.Tau, 24, Tint, w, true); }
			switch (Icon)
			{
				case Kind.Alive:       // silhouette : tête et épaules
					Disc(c + new Vector2(0, -4f), 3.6f, Tint);
					DrawColoredPolygon(new[] { c + new Vector2(-7f, 8f), c + new Vector2(-5.5f, 1.5f), c + new Vector2(5.5f, 1.5f), c + new Vector2(7f, 8f) }, Tint);
					break;
				case Kind.Teams:       // trois têtes
					foreach (float x in new[] { -5.5f, 0f, 5.5f }) Disc(c + new Vector2(x, x == 0f ? -2f : 1f), 2.8f, Tint);
					DrawRect(new Rect2(c + new Vector2(-8f, 5f), new Vector2(16f, 3f)), Tint);
					break;
				case Kind.Kills:       // viseur
					Ring(c, 5.5f, 1.6f);
					Line(c + new Vector2(0, -8.5f), c + new Vector2(0, -3f), 1.6f); Line(c + new Vector2(0, 3f), c + new Vector2(0, 8.5f), 1.6f);
					Line(c + new Vector2(-8.5f, 0), c + new Vector2(-3f, 0), 1.6f); Line(c + new Vector2(3f, 0), c + new Vector2(8.5f, 0), 1.6f);
					break;
				case Kind.Damage:      // éclat
				{
					var pts = new List<Vector2>();
					for (int i = 0; i < 16; i++) { float a = i * Mathf.Tau / 16f, r = i % 2 == 0 ? 8.5f : 3.6f; pts.Add(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r); }
					DrawColoredPolygon(pts.ToArray(), Tint);
					break;
				}
				case Kind.Zone:        // cercle de zone
					Ring(c, 7f, 2f);
					Disc(c, 2f, Tint);
					break;
				case Kind.Shrinking:   // flèches vers le centre
					Ring(c, 7.5f, 1.4f);
					Line(c + new Vector2(-6f, 0), c + new Vector2(-1.5f, 0), 1.8f); Line(c + new Vector2(6f, 0), c + new Vector2(1.5f, 0), 1.8f);
					DrawColoredPolygon(new[] { c + new Vector2(-1f, 0), c + new Vector2(-3.8f, -2.6f), c + new Vector2(-3.8f, 2.6f) }, Tint);
					DrawColoredPolygon(new[] { c + new Vector2(1f, 0), c + new Vector2(3.8f, -2.6f), c + new Vector2(3.8f, 2.6f) }, Tint);
					break;
				case Kind.Waiting:     // chronomètre
					Ring(c + new Vector2(0, 1f), 6.5f, 1.6f);
					Line(c + new Vector2(0, 1f), c + new Vector2(0, -3.5f), 1.6f); Line(c + new Vector2(0, 1f), c + new Vector2(3f, 2.5f), 1.6f);
					Line(c + new Vector2(-2f, -7.5f), c + new Vector2(2f, -7.5f), 1.6f);
					break;
				case Kind.ZoneDamage:  // goutte
					DrawColoredPolygon(new[] { c + new Vector2(0, -8f), c + new Vector2(4.6f, 1f), c + new Vector2(0, 7.5f), c + new Vector2(-4.6f, 1f) }, shadow);
					Disc(c + new Vector2(0, 2.4f), 4.6f, Tint);
					DrawColoredPolygon(new[] { c + new Vector2(0, -7f), c + new Vector2(4.2f, 1.5f), c + new Vector2(-4.2f, 1.5f) }, Tint);
					break;
			}
		}
	}

	/// <summary>Une ligne d'icônes avec leur valeur, en petit (remplace les longs textes : vivants, éliminations, dégâts, zone).</summary>
	public partial class HudIconStrip : HBoxContainer
	{
		private readonly List<(HudIcon Icon, Label Value)> _items = new();

		public HudIconStrip() { MouseFilter = MouseFilterEnum.Ignore; AddThemeConstantOverride("separation", 4); }

		/// <summary>Remplace le contenu (icône, texte, couleur) ; ne recrée rien si le nombre d'éléments ne change pas.</summary>
		public void Set(params (HudIcon.Kind Icon, string Text, Color Color)[] items)
		{
			while (_items.Count < items.Length)
			{
				var icon = new HudIcon();
				var value = new Label { MouseFilter = MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center };
				value.AddThemeFontSizeOverride("font_size", 15);
				value.AddThemeColorOverride("font_outline_color", Colors.Black);
				value.AddThemeConstantOverride("outline_size", 5);
				if (_items.Count > 0) AddChild(new Control { CustomMinimumSize = new Vector2(8, 0), MouseFilter = MouseFilterEnum.Ignore });
				AddChild(icon); AddChild(value);
				_items.Add((icon, value));
			}
			for (int i = 0; i < _items.Count; i++)
			{
				bool on = i < items.Length;
				_items[i].Icon.Visible = on; _items[i].Value.Visible = on;
				if (!on) continue;
				var (k, text, col) = items[i];
				if (_items[i].Icon.Icon != k || _items[i].Icon.Tint != col) { _items[i].Icon.Icon = k; _items[i].Icon.Tint = col; _items[i].Icon.QueueRedraw(); }
				if (_items[i].Value.Text != text) _items[i].Value.Text = text;
				_items[i].Value.AddThemeColorOverride("font_color", col);
			}
		}
	}
}
