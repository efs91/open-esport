using System;
using Godot;

namespace Openesport.Online
{
	/// <summary>Données glissées : un badge, et d'où il vient (emplacement de la carte, ou -1 = la liste des badges).</summary>
	public static class BadgeDrag
	{
		public static Variant Data(string id, int from) => new Godot.Collections.Dictionary { { "badge", id }, { "from", from } };

		public static bool Read(Variant data, out string id, out int from)
		{
			id = null; from = -1;
			if (data.VariantType != Variant.Type.Dictionary) return false;
			var d = data.AsGodotDictionary();
			if (!d.ContainsKey("badge") || !d.ContainsKey("from")) return false;
			id = d["badge"].AsString(); from = d["from"].AsInt32();
			return !string.IsNullOrEmpty(id);
		}

		/// <summary>Ce qui suit la souris pendant le glisser : l'image du badge.</summary>
		public static Control Preview(Texture2D icon, float size)
		{
			var t = new TextureRect { Texture = Crop(icon), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, Size = new Vector2(size, size), Modulate = new Color(1, 1, 1, 0.85f) };
			t.Position = -t.Size * 0.5f;
			var holder = new Control();
			holder.AddChild(t);
			return holder;
		}

		private static readonly System.Collections.Generic.Dictionary<Texture2D, Texture2D> Cropped = new();

		/// <summary>L'image recadrée sur son dessin (les badges ont des marges transparentes) : affichée, le badge remplit tout son emplacement.</summary>
		public static Texture2D Crop(Texture2D icon)
		{
			if (icon == null) return null;
			if (Cropped.TryGetValue(icon, out var done)) return done;
			var image = icon.GetImage();
			Texture2D result = icon;
			if (image != null)
			{
				if (image.IsCompressed()) image.Decompress();
				var used = image.GetUsedRect();
				if (used.Size.X > 0 && used.Size.Y > 0 && used.Size != image.GetSize())
				{
					// carré centré sur le dessin : le badge garde ses proportions
					int side = Math.Max(used.Size.X, used.Size.Y);
					var center = used.Position + used.Size / 2;
					result = new AtlasTexture { Atlas = icon, Region = new Rect2(center.X - side / 2f, center.Y - side / 2f, side, side), FilterClip = true };
				}
			}
			Cropped[icon] = result;
			return result;
		}

		/// <summary>Le nombre posé au centre du badge de niveau (les étoiles sont dans le dessin, en dessous) ; taille relative au badge.</summary>
		public static Label LevelNumber(int fontSize)
		{
			var l = new Label { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
			l.AddThemeFontSizeOverride("font_size", fontSize);
			l.AddThemeConstantOverride("outline_size", 4);
			l.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.8f));
			l.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			l.OffsetBottom = -fontSize * 0.4f;
			return l;
		}

		/// <summary>Image qui remplit tout son parent.</summary>
		public static TextureRect Fill(Texture2D icon)
		{
			var t = new TextureRect { Texture = Crop(icon), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = Control.MouseFilterEnum.Ignore };
			t.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			return t;
		}
	}

	/// <summary>Emplacement de badge d'une carte : reçoit un badge déposé, et (carte modifiable) se vide quand on en sort son badge.</summary>
	public partial class BadgeSlot : PanelContainer
	{
		public int Index;
		public string BadgeId;
		public TextureRect Picture;
		/// <summary>Un badge est déposé ici (emplacement, badge, emplacement d'où il vient ou -1 = la liste) ; null = carte non modifiable.</summary>
		public Action<int, string, int> Dropped;

		public override bool _CanDropData(Vector2 atPosition, Variant data) => Dropped != null && BadgeDrag.Read(data, out _, out _);

		public override void _DropData(Vector2 atPosition, Variant data)
		{
			if (BadgeDrag.Read(data, out string id, out int from)) Dropped?.Invoke(Index, id, from);
		}

		public override Variant _GetDragData(Vector2 atPosition)
		{
			if (Dropped == null || BadgeId == null || Picture?.Texture == null) return default;
			SetDragPreview(BadgeDrag.Preview(Picture.Texture, Size.X * GetGlobalTransform().Scale.X));
			return BadgeDrag.Data(BadgeId, Index);
		}
	}

	/// <summary>Un badge de la liste des badges débloqués : on le glisse sur la carte, ou on clique pour le poser ou le retirer.</summary>
	public partial class BadgeTile : Button
	{
		public string BadgeId;
		public Texture2D Picture;

		public override Variant _GetDragData(Vector2 atPosition)
		{
			if (Picture == null) return default;
			SetDragPreview(BadgeDrag.Preview(Picture, Size.X * GetGlobalTransform().Scale.X));
			return BadgeDrag.Data(BadgeId, -1);
		}
	}

	/// <summary>La liste des badges : y déposer un badge sorti de la carte le retire de la carte.</summary>
	public partial class BadgeShelf : GridContainer
	{
		public Action<int> Removed;

		public override bool _CanDropData(Vector2 atPosition, Variant data) => BadgeDrag.Read(data, out _, out int from) && from >= 0;

		public override void _DropData(Vector2 atPosition, Variant data)
		{
			if (BadgeDrag.Read(data, out _, out int from) && from >= 0) Removed?.Invoke(from);
		}
	}
}
