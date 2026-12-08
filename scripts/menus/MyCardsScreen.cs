using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenEsport.Core;
using Openesport.Online;
using Openesport.Utils;

namespace Openesport.Menus
{
	/// <summary>
	/// « Mes cartes » (profil) : une carte joueur par personnage ou légende et par mode. On choisit la façon de jouer (classique : ses personnages,
	/// légendes : les légendes), le mode, le personnage ou la légende ; la carte s'affiche telle que les autres la verront, avec ses statistiques.
	/// On y pose jusqu'à deux badges parmi ceux débloqués (le premier emplacement est toujours le badge de niveau) ; chaque changement est enregistré.
	/// </summary>
	public partial class MyCardsScreen : CanvasLayer
	{
		private const int MaxChosenBadges = BannerCatalog.BadgeSlots;

		private bool _legends;
		private GameMode _mode = GameMode.BattleRoyale;
		private int _character;
		private byte _legend = 1;

		private GridContainer _subjects;
		private BadgeShelf _badges;
		private Control _cardHolder;
		private Label _cardTitle, _status, _badgeHint;
		private Button _classic, _legendsButton;
		private readonly Dictionary<GameMode, Button> _modeButtons = new();
		private BannerOptions _options;
		/// <summary>Niveaux du compte (chargés à l'ouverture) et l'encart qui les montre : général, puis le mode choisi (classique ou légendes).</summary>
		private ProgressInfo _progress;
		private VBoxContainer _levels;
		private int _request;

		public MyCardsScreen() { Layer = 125; }

		public override void _Ready()
		{
			Input.MouseMode = Input.MouseModeEnum.Visible;
			_character = CharacterLibrary.SelectedIndex;
			_legends = MatchSettings.Legends;
			_mode = MatchSettings.Mode;
			_legend = MatchSettings.Legend;

			var root = new Control { Theme = MenuStyle.SharedTheme };
			root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			MenuStyle.FitToScreen(root);      // tout tient à l'écran, quelle que soit la résolution
			AddChild(root);
			root.AddChild(MenuStyle.Backdrop());
			var margin = new MarginContainer();
			margin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			foreach (var side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 18);
			root.AddChild(margin);
			var page = new VBoxContainer();
			page.AddThemeConstantOverride("separation", 8);
			margin.AddChild(page);

			var title = new Label { Text = I18n.T("Mes cartes") };
			title.AddThemeFontSizeOverride("font_size", 30);
			page.AddChild(title);

			var body = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
			body.AddThemeConstantOverride("separation", 12);
			page.AddChild(body);

			// à gauche : mes personnages ou les légendes, puis la carte
			var left = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
			left.AddThemeConstantOverride("separation", 10);
			body.AddChild(left);
			var who = Heading(I18n.T("Mes personnages / Légendes"));
			left.AddChild(who);
			_subjects = new GridContainer { Columns = 7 };
			_subjects.AddThemeConstantOverride("h_separation", 8);
			_subjects.AddThemeConstantOverride("v_separation", 8);
			left.AddChild(_subjects);
			_cardTitle = Heading("");
			left.AddChild(_cardTitle);
			_cardHolder = new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
			left.AddChild(_cardHolder);

			// au milieu : les badges débloqués
			var middle = new VBoxContainer();
			middle.AddThemeConstantOverride("separation", 10);
			middle.AddChild(Heading(I18n.T("Badges disponibles")));
			_badgeHint = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
			_badgeHint.AddThemeColorOverride("font_color", MenuStyle.Muted);
			middle.AddChild(_badgeHint);
			var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
			_badges = new BadgeShelf { Columns = 4, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill, Removed = RemoveSlot };
			_badges.AddThemeConstantOverride("h_separation", 10);
			_badges.AddThemeConstantOverride("v_separation", 10);
			scroll.AddChild(_badges);
			middle.AddChild(scroll);
			_status = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
			_status.AddThemeColorOverride("font_color", MenuStyle.Muted);
			middle.AddChild(_status);
			var middleCard = MenuStyle.Card(middle, 290, 12);
			middleCard.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
			middleCard.SizeFlagsStretchRatio = 0.8f;
			body.AddChild(middleCard);

			// à droite : classique / légendes, les modes, retour
			var right = new VBoxContainer { CustomMinimumSize = new Vector2(230, 0) };
			right.AddThemeConstantOverride("separation", 6);
			var style = new HBoxContainer();
			style.AddThemeConstantOverride("separation", 0);
			var group = new ButtonGroup();
			_classic = new Button { Text = I18n.T("Classique"), ToggleMode = true, ButtonGroup = group, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 36) };
			_legendsButton = new Button { Text = I18n.T("Légendes"), ToggleMode = true, ButtonGroup = group, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 36) };
			_classic.AddThemeFontSizeOverride("font_size", 16); _legendsButton.AddThemeFontSizeOverride("font_size", 16);
			_classic.Pressed += () => { _legends = false; Rebuild(); };
			_legendsButton.Pressed += () => { _legends = true; Rebuild(); };
			style.AddChild(_classic); style.AddChild(_legendsButton);
			right.AddChild(style);
			right.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
			var modes = new ButtonGroup();
			foreach (var m in Modes.All)
			{
				var b = new Button { Text = I18n.T(m.Label), ToggleMode = true, ButtonGroup = modes, CustomMinimumSize = new Vector2(0, 36) };
				b.AddThemeFontSizeOverride("font_size", 17);
				var mode = m.Mode;
				b.Pressed += () => { _mode = mode; Rebuild(); };
				_modeButtons[mode] = b;
				right.AddChild(b);
			}
			right.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill });
			_levels = new VBoxContainer();
			_levels.AddThemeConstantOverride("separation", 10);
			right.AddChild(MenuStyle.Card(_levels, 0, 10));
			var back = new Button { Text = I18n.T("Retour"), CustomMinimumSize = new Vector2(0, 40) };
			back.Pressed += () => QueueFree();
			right.AddChild(back);
			body.AddChild(right);

			if (!AccountClient.LoggedIn) _status.Text = I18n.T("Connecte-toi pour voir et préparer tes cartes.");
			Rebuild();
			LoadLevels();
		}

		private static Label Heading(string text)
		{
			var l = new Label { Text = text };
			l.AddThemeFontSizeOverride("font_size", 18);
			return l;
		}

		private SavedCharacter Character => CharacterLibrary.All.Count == 0 ? null : CharacterLibrary.All[Math.Clamp(_character, 0, CharacterLibrary.All.Count - 1)];

		/// <summary>La carte affichée : la légende choisie (légendes), sinon le personnage choisi ; null si ce personnage n'est pas encore enregistré sur le compte.</summary>
		private string Subject => _legends ? CardSubject.OfLegend(_legend) : CardSubject.OfCharacter(Character?.Id ?? 0);

		private void Rebuild()
		{
			_classic.SetPressedNoSignal(!_legends);
			_legendsButton.SetPressedNoSignal(_legends);
			foreach (var kv in _modeButtons) kv.Value.SetPressedNoSignal(kv.Key == _mode);
			_cardTitle.Text = I18n.T("Ma carte {0}", I18n.T(Modes.Get(_mode).Label));
			BuildSubjects();
			BuildCard();
			ShowLevels();
			_ = LoadBadgesAsync();
		}

		// ------------------------------------------------------------------ niveaux

		private async void LoadLevels()
		{
			if (!AccountClient.LoggedIn) return;
			var progress = await AccountClient.ProgressAsync();
			if (!IsInstanceValid(this)) return;
			_progress = progress;
			ShowLevels();
		}

		/// <summary>Le niveau général et celui du mode choisi, dans la façon de jouer choisie (classique ou légendes).</summary>
		private void ShowLevels()
		{
			if (_levels == null) return;
			foreach (var c in _levels.GetChildren()) c.QueueFree();
			_levels.GetParent<Control>().Visible = _progress != null;
			if (_progress == null) return;
			_levels.AddChild(XpBar.Build(I18n.T("Niveau général"), _progress.General, 14));
			string key = Modes.Get(_mode).Key;
			var track = _progress.Tracks.Find(t => t.Mode == key && t.Legends == _legends) ?? new LevelStat();
			string label = I18n.T(Modes.Get(_mode).Label) + "  ·  " + (_legends ? I18n.T("Légendes") : I18n.T("Classique"));
			_levels.AddChild(XpBar.Build(label, track, 14));
		}

		// ------------------------------------------------------------------ personnages et légendes

		private void BuildSubjects()
		{
			foreach (Node c in _subjects.GetChildren()) c.QueueFree();
			if (_legends)
			{
				for (byte id = 1; id <= Legends.Count; id++)
				{
					var d = Legends.Get(id);
					string path = $"res://assets/legends/{d.Key}/{d.Key}_portrait.png";
					byte pick = id;
					_subjects.AddChild(SubjectButton(ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null, d.Name, id == _legend, () => { _legend = pick; Rebuild(); }));
				}
				return;
			}
			var all = CharacterLibrary.All;
			for (int i = 0; i < all.Count; i++)
			{
				int pick = i;
				_subjects.AddChild(SubjectButton(TeamPortraits.Get(all[i].Appearance.Pack()), all[i].Name, i == _character, () => { _character = pick; Rebuild(); }));
			}
		}

		private static Control SubjectButton(Texture2D picture, string name, bool chosen, Action pick)
		{
			var b = new Button { Icon = picture, ExpandIcon = true, TooltipText = name, CustomMinimumSize = new Vector2(58, 58), IconAlignment = HorizontalAlignment.Center };
			if (chosen)
			{
				var frame = new StyleBoxFlat { BgColor = new Color(0.1f, 0.3f, 0.4f, 0.6f), BorderColor = MenuStyle.Cyan };
				frame.SetBorderWidthAll(3); frame.SetCornerRadiusAll(6); frame.SetContentMarginAll(4);
				b.AddThemeStyleboxOverride("normal", frame);
				b.AddThemeStyleboxOverride("hover", frame);
			}
			b.Pressed += pick;
			return b;
		}

		// ------------------------------------------------------------------ la carte

		private void BuildCard()
		{
			foreach (Node c in _cardHolder.GetChildren()) c.QueueFree();
			var ch = Character;
			if (!_legends && (ch == null || ch.Id == 0))
			{
				_status.Text = I18n.T("Ce personnage n'est pas encore enregistré sur ton compte : réessaie dans un instant.");
				return;
			}
			var entry = new RosterEntry
			{
				Name = AccountClient.Login, Legend = _legends ? _legend : (byte)0, Appearance = ch?.Appearance.Pack(),
				AccountId = (uint)Math.Max(0, AccountClient.Profile?.Id ?? 0), CharacterId = (uint)Math.Max(0, ch?.Id ?? 0),
			};
			var card = new PlayerBannerCard(entry, _mode, _legends) { BadgeDropped = PlaceBadge };
			_cardHolder.AddChild(card);
			FitCard(card);
			_cardHolder.Resized += () => { if (GodotObject.IsInstanceValid(card)) FitCard(card); };
		}

		private void FitCard(Control card)
		{
			var area = _cardHolder.Size;
			if (area.Y < 10f) area = new Vector2(500, 560);
			float scale = Mathf.Clamp(Mathf.Min(area.Y / PlayerBannerCard.Reference.Y, area.X / PlayerBannerCard.Reference.X), 0.4f, 1.3f);
			card.Scale = new Vector2(scale, scale);
			card.Position = new Vector2((area.X - PlayerBannerCard.Reference.X * scale) * 0.5f, 0);
		}

		// ------------------------------------------------------------------ badges

		/// <summary>Les badges posés sur la carte, à leur place (emplacements 1 et 2 ; null = vide).</summary>
		private string[] Chosen
		{
			get
			{
				var ids = new string[MaxChosenBadges];
				var stored = _options?.Loadout?.BadgeIds ?? new string[0];
				for (int i = 0; i < ids.Length && i < stored.Length; i++) ids[i] = stored[i];
				// carte jamais personnalisée : elle montre le badge de niveau, on part de là
				if (_options?.Loadout != null && _options.Loadout.AutoBadges && ids.All(x => x == null)) ids[0] = BannerCatalog.LevelBadgeId;
				return ids;
			}
		}

		private async System.Threading.Tasks.Task LoadBadgesAsync()
		{
			foreach (Node c in _badges.GetChildren()) c.QueueFree();
			_options = null;
			string subject = Subject;
			if (!AccountClient.LoggedIn || subject == null) return;
			int request = ++_request;
			var (options, error) = await PlayerBannerClient.GetOptionsAsync(subject, _mode);
			if (!GodotObject.IsInstanceValid(this) || request != _request) return;
			if (options == null) { _status.Text = error ?? ""; return; }
			_options = options;
			ShowBadges();
		}

		private void ShowBadges()
		{
			foreach (Node c in _badges.GetChildren()) c.QueueFree();
			var chosen = Chosen;
			_badgeHint.Text = I18n.T("Glisse jusqu'à {0} badges sur ta carte, le même plusieurs fois si tu veux. Ressors-les de la carte pour les retirer.", MaxChosenBadges);
			if (_options.Badges.Count == 0) { _status.Text = I18n.T("Aucun badge débloqué pour l'instant : joue et gagne des parties pour en obtenir."); return; }
			_status.Text = "";
			foreach (var badge in _options.Badges)
			{
				bool on = chosen.Contains(badge.Id);
				var icon = ResourceLoader.Exists(badge.Icon) ? GD.Load<Texture2D>(badge.Icon) : null;
				// l'image remplit la tuile
				var b = new BadgeTile
				{
					BadgeId = badge.Id, Picture = icon, CustomMinimumSize = new Vector2(64, 64),
					TooltipText = badge.Name + (string.IsNullOrEmpty(badge.Description) ? "" : System.Environment.NewLine + badge.Description),
				};
				var frame = new StyleBoxFlat { BgColor = on ? new Color(0.35f, 0.28f, 0.08f, 0.6f) : new Color(0, 0, 0, 0.25f), BorderColor = on ? new Color("ffd166") : new Color(1, 1, 1, 0.12f) };
				frame.SetBorderWidthAll(on ? 3 : 1); frame.SetCornerRadiusAll(10); frame.SetContentMarginAll(6);
				b.AddThemeStyleboxOverride("normal", frame);
				b.AddThemeStyleboxOverride("hover", frame);
				b.AddThemeStyleboxOverride("pressed", frame);
				var pic = BadgeDrag.Fill(icon);
				pic.OffsetLeft = pic.OffsetTop = 4; pic.OffsetRight = pic.OffsetBottom = -4;
				b.AddChild(pic);
				if (badge.Id == BannerCatalog.LevelBadgeId)
				{
					// le badge de niveau : l'image de son palier et le niveau général au centre
					var number = BadgeDrag.LevelNumber(16);
					number.Text = BannerCatalog.LevelBadge(_options.GeneralLevel).DisplayLevel.ToString();
					number.Visible = true;
					pic.AddChild(number);
					b.TooltipText = I18n.T("Badge de niveau");
				}
				string id = badge.Id;
				b.Pressed += () =>
				{
					// clic : sur le premier emplacement libre (carte pleine : à la place du dernier)
					var ids = Chosen;
					int free = Array.IndexOf(ids, null);
					ids[free >= 0 ? free : ids.Length - 1] = id;
					SaveBadges(ids);
				};
				_badges.AddChild(b);
			}
		}

		/// <summary>
		/// Un badge déposé sur l'emplacement <paramref name="slot"/> de la carte : venu de la liste, il s'y pose (le même badge peut être sur plusieurs emplacements) ;
		/// venu d'un autre emplacement, les deux emplacements échangent leur badge.
		/// </summary>
		private void PlaceBadge(int slot, string id, int from)
		{
			if (_options == null || slot < 0 || slot >= MaxChosenBadges || from == slot) return;
			SoundBank.Play(this, "badge_pose", null, 0f, 0f);
			var ids = Chosen;
			if (from >= 0 && from < ids.Length) ids[from] = ids[slot];
			ids[slot] = id;
			SaveBadges(ids);
		}

		/// <summary>Un badge sorti de la carte et déposé sur la liste : son emplacement se vide.</summary>
		private void RemoveSlot(int slot)
		{
			if (_options == null || slot < 0 || slot >= MaxChosenBadges) return;
			SoundBank.Play(this, "badge_retire", null, 0f, 0f);
			var ids = Chosen;
			ids[slot] = null;
			SaveBadges(ids);
		}

		/// <summary>La carte montre désormais exactement ces badges (aucun si tous sont vides).</summary>
		private async void SaveBadges(string[] ids)
		{
			string subject = Subject;
			if (_options == null || subject == null) return;
			var loadout = _options.Loadout;
			loadout.BadgeIds = new string[BannerCatalog.BadgeSlots];
			for (int i = 0; i < ids.Length && i < MaxChosenBadges; i++) loadout.BadgeIds[i] = ids[i];      // chacun à sa place
			loadout.AutoBadges = false;
			ShowBadges();
			string error = await PlayerBannerClient.SaveAsync(loadout, subject, _mode);
			if (!GodotObject.IsInstanceValid(this)) return;
			if (error != null) { _status.Text = error; return; }
			PlayerBannerCard.ForgetCache();
			BuildCard();                // la carte se met à jour
		}
	}
}
