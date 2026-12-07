using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OpenEsport.Core;
using Openesport.Menus;
using Openesport.Utils;

namespace Openesport.Online
{
	/// <summary>
	/// Carte joueur (1024×1536, mise à l'échelle) : fond du thème, personnage en pied à gauche (sa légende, ou son apparence ; il respire),
	/// cadre transparent par-dessus, à droite son nom, ses niveaux, ses 3 badges et ses statistiques du mode (victoires, éliminations, dégâts).
	/// La carte se montre tout de suite avec ce que dit la liste des joueurs, puis se complète avec la carte du compte (service de comptes) ;
	/// un bot ou un joueur sans compte garde la carte de base.
	/// </summary>
	public partial class PlayerBannerCard : Control
	{
		/// <summary>Taille de référence (la carte est dessinée à cette taille puis mise à l'échelle).</summary>
		public static readonly Vector2 Reference = new Vector2(400, 600);

		private static readonly Dictionary<string, PlayerBanner> Cache = new();

		private readonly RosterEntry _entry;
		private readonly GameMode _mode;
		private readonly bool _legends, _champion;
		private TextureRect _background, _frame;
		private Label _name, _level, _wins, _kills, _damage;
		/// <summary>Emplacement 0 : badge de niveau (niveau général) ; les suivants : badges de succès.</summary>
		private readonly TextureRect[] _badges = new TextureRect[BannerCatalog.BadgeSlots];
		private readonly BadgeSlot[] _slots = new BadgeSlot[BannerCatalog.BadgeSlots];
		private readonly Label[] _levelNumbers = new Label[BannerCatalog.BadgeSlots];
		/// <summary>Carte modifiable (écran « Mes cartes ») : un badge déposé sur un emplacement (emplacement, badge, emplacement d'origine ou -1) ; le badge qu'on en sort se dépose sur la liste.</summary>
		public Action<int, string, int> BadgeDropped;
		private Node3D _model;
		private CharacterAnimator _animator;
		private Camera3D _camera;
		private SubViewportContainer _portrait;
		private SubViewport _viewport;
		/// <summary>Images rendues avant de figer le personnage (le temps qu'il prenne sa pose de repos) : sur la carte, il est immobile.</summary>
		private const int FramesBeforeFreeze = 12;
		private int _frames;

		/// <summary>Bilan d'une partie (résumé du match) : la carte affiche éliminations, assistances et dégâts de cette partie au lieu des statistiques du mode.</summary>
		public (int Kills, int Assists, int Damage)? MatchStats;

		/// <param name="champion">Meilleur dernier résultat : la carte est bordée d'or.</param>
		public PlayerBannerCard(RosterEntry entry, GameMode mode, bool legends, bool champion = false)
		{
			_entry = entry; _mode = mode; _legends = legends; _champion = champion;
			Size = Reference;
			CustomMinimumSize = Reference;
			MouseFilter = MouseFilterEnum.Ignore;
		}

		public override void _Ready()
		{
			// le fond s'arrête au cadre (le cadre occupe le milieu de son image, le reste est transparent)
			_background = Layer(BannerCatalog.Themes[0].Background);
			Place(_background, 0.105f, 0.075f, 0.895f, 0.925f);
			AddChild(_background);
			_portrait = BuildPortrait();
			Place(_portrait, 0.125f, 0.19f, 0.575f, 0.905f);
			AddChild(_portrait);
			_frame = Layer(BannerCatalog.Frames[0].Image);
			AddChild(_frame);

			// en haut, sur toute la largeur : nom et niveaux
			_name = Text(this, _entry.Name, 24);
			_name.ClipText = true;
			_name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
			Place(_name, 0.17f, 0.105f, 0.84f, 0.16f);
			_level = Text(this, _entry.IsBot ? I18n.T("Bot") : "", 14);
			_level.Modulate = new Color(1, 1, 1, 0.75f);
			Place(_level, 0.17f, 0.158f, 0.84f, 0.19f);

			// à droite du personnage : badges, statistiques
			var side = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
			side.AddThemeConstantOverride("separation", 4);
			Place(side, 0.585f, 0.215f, 0.86f, 0.89f);
			AddChild(side);
			var badges = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
			badges.AddThemeConstantOverride("separation", 8);
			side.AddChild(badges);
			for (int i = 0; i < _badges.Length; i++)
			{
				// emplacement rond ; le badge (recadré sur son dessin) le remplit entièrement
				var slot = _slots[i] = new BadgeSlot { Index = i, Dropped = BadgeDropped, CustomMinimumSize = new Vector2(64, 64), SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
					MouseFilter = BadgeDropped != null ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore };
				var empty = new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.3f), BorderColor = new Color(1, 1, 1, 0.16f) };
				empty.SetBorderWidthAll(1); empty.SetCornerRadiusAll(32);
				slot.AddThemeStyleboxOverride("panel", empty);
				_badges[i] = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore };
				slot.Picture = _badges[i];
				slot.AddChild(_badges[i]);
				badges.AddChild(slot);
				// le badge de niveau peut être sur n'importe quel emplacement : chacun a de quoi afficher le nombre
				_levelNumbers[i] = BadgeDrag.LevelNumber(18);
				_badges[i].AddChild(_levelNumbers[i]);
			}
			side.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
			if (MatchStats is { } match)
			{
				_kills = Stat(side, I18n.T("Éliminations"));
				_wins = Stat(side, I18n.T("Assistances"));
				_damage = Stat(side, I18n.T("Dégâts"));
				_kills.Text = match.Kills.ToString("N0");
				_wins.Text = match.Assists.ToString("N0");
				_damage.Text = match.Damage.ToString("N0");
			}
			else
			{
				_wins = Stat(side, I18n.T("Victoires"));
				_kills = Stat(side, I18n.T("Éliminations"));
				_damage = Stat(side, I18n.T("Dégâts"));
			}

			if (_champion)
			{
				var glow = new Panel { MouseFilter = MouseFilterEnum.Ignore };
				glow.AddThemeStyleboxOverride("panel", new StyleBoxFlat { DrawCenter = false, BorderColor = new Color("ffd166"), BorderWidthBottom = 4, BorderWidthTop = 4, BorderWidthLeft = 4, BorderWidthRight = 4, CornerRadiusBottomLeft = 18, CornerRadiusBottomRight = 18, CornerRadiusTopLeft = 18, CornerRadiusTopRight = 18, ShadowColor = new Color(1f, 0.82f, 0.4f, 0.55f), ShadowSize = 18 });
				Place(glow, 0.105f, 0.075f, 0.895f, 0.925f);
				AddChild(glow);
			}
			_ = LoadAsync();
		}

		private static TextureRect Layer(string path)
		{
			var t = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale, MouseFilter = MouseFilterEnum.Ignore };
			t.SetAnchorsPreset(LayoutPreset.FullRect);
			if (path != null && ResourceLoader.Exists(path)) t.Texture = GD.Load<Texture2D>(path);
			return t;
		}

		private static void Place(Control c, float left, float top, float right, float bottom)
		{
			c.AnchorLeft = left; c.AnchorTop = top; c.AnchorRight = right; c.AnchorBottom = bottom;
			c.OffsetLeft = c.OffsetTop = c.OffsetRight = c.OffsetBottom = 0;
		}

		private static Label Text(Control parent, string text, int size)
		{
			var l = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore };
			l.AddThemeFontSizeOverride("font_size", size);
			l.AddThemeConstantOverride("outline_size", 4);
			l.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.7f));
			parent.AddChild(l);
			return l;
		}

		private static Label Stat(Control parent, string title)
		{
			var head = Text(parent, title.ToUpper(), 11);
			head.Modulate = new Color(1, 1, 1, 0.65f);
			var value = Text(parent, "—", 22);
			return value;
		}

		// ------------------------------------------------------------------ personnage en pied

		private SubViewportContainer BuildPortrait()
		{
			var box = new SubViewportContainer { Stretch = true, MouseFilter = MouseFilterEnum.Ignore };
			var vp = _viewport = new SubViewport { OwnWorld3D = true, Msaa3D = Viewport.Msaa.Msaa4X, TransparentBg = true, GuiDisableInput = true };
			box.AddChild(vp);
			vp.AddChild(new WorldEnvironment { Environment = new Godot.Environment { AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = Colors.White, AmbientLightEnergy = 0.7f } });
			vp.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-35, 30, 0), LightEnergy = 1.15f });
			vp.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-15, -150, 0), LightEnergy = 0.4f });
			_model = new Node3D { Rotation = new Vector3(0, Mathf.Pi - 0.35f, 0) };      // de face (le modèle regarde vers -Z), légèrement tourné
			vp.AddChild(_model);
			_animator = _entry.Legend != 0
				? new CharacterAnimator { Legend = _entry.Legend, UseNinjaIdle = true }
				: new CharacterAnimator { Appearance = CharacterAppearance.Unpack(_entry.Appearance ?? Array.Empty<byte>()), UseNinjaIdle = true };
			_model.AddChild(_animator);
			_camera = new Camera3D { Current = true, Fov = 30f, Position = new Vector3(0, 0.95f, 4.5f) };
			vp.AddChild(_camera);
			return box;
		}

		public override void _Process(double delta)
		{
			if (_frames > FramesBeforeFreeze) return;
			if (_animator != null && GodotObject.IsInstanceValid(_animator)) _animator.Tick(Vector3.Zero, true, false, 0.0);      // pose de repos, sans avancer l'animation
			if (_camera == null || _portrait == null || _portrait.Size.Y < 1f) return;
			if (++_frames > FramesBeforeFreeze)
			{
				// la pose de repos est prise : l'animation s'arrête là, le personnage reste immobile sur la carte
				if (_animator != null)
					foreach (var n in _animator.FindChildren("*", "AnimationPlayer", true, false))
						if (n is AnimationPlayer ap) ap.Pause();
				_animator?.SetProcess(false);
				_viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
			}
			// le personnage entier dans la fenêtre (haute et étroite)
			float aspect = _portrait.Size.X / _portrait.Size.Y;
			float t = Mathf.Tan(Mathf.DegToRad(_camera.Fov * 0.5f));
			_camera.Position = new Vector3(0, 0.92f, Mathf.Max(1.0f / t, 0.5f / (t * Mathf.Max(aspect, 0.1f))));
		}

		// ------------------------------------------------------------------ carte du compte

		private async Task LoadAsync()
		{
			if (_entry.IsBot || _entry.AccountId == 0 || !AccountClient.LoggedIn) return;
			// la carte de ce qu'il joue, dans ce mode : sa légende, sinon son personnage
			string subject = _entry.Legend != 0 ? CardSubject.OfLegend(_entry.Legend) : CardSubject.OfCharacter(_entry.CharacterId);
			string key = $"{_entry.AccountId}|{(int)_mode}|{_legends}|{subject}";
			if (!Cache.TryGetValue(key, out var banner))
			{
				var (b, _) = await PlayerBannerClient.GetAsync(_mode, _legends, _entry.AccountId, subject);
				if (b == null || !GodotObject.IsInstanceValid(this)) return;
				Cache[key] = banner = b;
			}
			if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;
			Apply(banner);
		}

		private void Apply(PlayerBanner b)
		{
			if (b.Theme?.Background != null && ResourceLoader.Exists(b.Theme.Background)) _background.Texture = GD.Load<Texture2D>(b.Theme.Background);
			if (b.Frame?.Image != null && ResourceLoader.Exists(b.Frame.Image)) _frame.Texture = GD.Load<Texture2D>(b.Frame.Image);
			var accent = Color.FromString(b.AccentColor ?? b.Theme?.AccentColor ?? "#6CD6DE", new Color("6cd6de"));
			var text = Color.FromString(b.Theme?.TextColor ?? "#F0FAFF", Colors.White);
			_name.AddThemeColorOverride("font_color", accent);
			foreach (var l in new[] { _wins, _kills, _damage }) l.AddThemeColorOverride("font_color", text);
			// le niveau général est sur le badge : ici, le mode de la carte en toutes lettres et le niveau dans ce mode
			string modeName = I18n.T(Modes.Get(_mode).Label);
			_level.Text = b.ModeLevel.HasValue ? I18n.T("{0} · niveau {1}", modeName, b.ModeLevel.Value) : modeName;
			// les badges à leur place ; le badge de niveau montre l'image de son palier et le niveau (général) au centre
			var level = BannerCatalog.LevelBadge(b.GeneralLevel);
			var chosen = b.Badges ?? Array.Empty<BannerBadge>();
			for (int i = 0; i < _badges.Length; i++)
			{
				var badge = i < chosen.Length ? chosen[i] : null;
				bool isLevel = badge?.Id == BannerCatalog.LevelBadgeId;
				string icon = isLevel ? level.Icon : badge?.Icon;
				_badges[i].Texture = icon != null && ResourceLoader.Exists(icon) ? BadgeDrag.Crop(GD.Load<Texture2D>(icon)) : null;
				_levelNumbers[i].Visible = isLevel;
				_levelNumbers[i].Text = level.DisplayLevel.ToString();
				_slots[i].TooltipText = isLevel ? I18n.T("Badge de niveau") : badge?.Name ?? "";
				_slots[i].BadgeId = badge?.Id;
			}
			if (b.Stats != null && MatchStats == null)
			{
				_wins.Text = b.Stats.Wins.ToString("N0");
				_kills.Text = b.Stats.Kills.ToString("N0");
				_damage.Text = b.Stats.Damage.ToString("N0");
			}
		}

		/// <summary>Oublie les cartes déjà lues (elles changent après une partie).</summary>
		public static void ForgetCache() => Cache.Clear();
	}
}
