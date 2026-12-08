using Openesport.Utils;
using System;
using Godot;
using OpenEsport.Core;
using Openesport.Online;

namespace Openesport.Menus
{
	/// <summary>
	/// Page « Mode de jeu » du menu Multijoueur : on choisit le mode (Battle Royale, Deathmatch, Team Deathmatch, Capture du drapeau, Sabotage, Contrôle) puis la taille
	/// d'équipe proposée par ce mode. « Continuer » ouvre le choix du personnage, puis le matchmaking cherche une partie de ce mode.
	/// </summary>
	public partial class ModeScreen : CanvasLayer
	{
		public Action OnContinue;
		public Action OnBack;

		private GameMode _mode;
		private int _teamSize;
		/// <summary>Jouer avec les légendes (capacités) ou avec son personnage.</summary>
		private bool _legends;
		private Button _go;
		private Label _description, _sizeTitle;
		private HBoxContainer _sizes;
		private readonly System.Collections.Generic.Dictionary<GameMode, Button> _modeButtons = new();
		private readonly System.Collections.Generic.Dictionary<GameMode, Label> _modeLive = new();
		private Control _card;
		/// <summary>Parties en ligne (matchmaking) : en cours et salles d'attente occupées, par mode.</summary>
		private MatchmakerLiveClient _live;
		private Label _liveText;
		private double _liveRefresh;

		public ModeScreen() { Layer = 110; }

		public override void _Ready()
		{
			Input.MouseMode = Input.MouseModeEnum.Visible;
			_mode = MatchSettings.Mode;
			_teamSize = MatchSettings.TeamSize;
			_legends = MatchSettings.Legends;

			var root = new Control { Theme = MenuStyle.SharedTheme };
			root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			MenuStyle.FitToScreen(root);      // tout tient à l'écran, quelle que soit la résolution
			AddChild(root);
			root.AddChild(MenuStyle.Backdrop());
			// la carte est centrée et réduite à la main (FitToWindow) : un CenterContainer la replacerait sans tenir compte de la réduction
			var center = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
			center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			root.AddChild(center);
			var box = new VBoxContainer { CustomMinimumSize = new Vector2(760, 0) };
			box.AddThemeConstantOverride("separation", 14);
			_card = MenuStyle.Card(box, margin: 28);
			center.AddChild(_card);

			var title = new Label { Text = I18n.T("Mode de jeu"), HorizontalAlignment = HorizontalAlignment.Center };
			title.AddThemeFontSizeOverride("font_size", 34);
			box.AddChild(title);

			var grid = new GridContainer { Columns = 3 };
			grid.AddThemeConstantOverride("h_separation", 10);
			grid.AddThemeConstantOverride("v_separation", 10);
			box.AddChild(grid);
			var group = new ButtonGroup();
			foreach (var info in Modes.All)
			{
				var m = info.Mode;
				var b = new Button { Text = I18n.T(info.Label), ToggleMode = true, ButtonGroup = group, CustomMinimumSize = new Vector2(240, 64), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, ButtonPressed = m == _mode };
				b.AddThemeFontSizeOverride("font_size", 20);
				b.Pressed += () => SelectMode(m);
				grid.AddChild(b);
				_modeButtons[m] = b;
				// en bas du bouton : parties en cours et joueurs qui attendent dans ce mode
				var live = new Label { HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore, Modulate = new Color(0.55f, 0.95f, 0.7f) };
				live.AddThemeFontSizeOverride("font_size", 12);
				live.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomWide);
				live.OffsetTop = -18; live.OffsetBottom = -2;
				b.AddChild(live);
				_modeLive[m] = live;
			}

			_description = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(0, 54), HorizontalAlignment = HorizontalAlignment.Center };
			_description.AddThemeFontSizeOverride("font_size", 17);
			box.AddChild(_description);

			_sizeTitle = new Label { HorizontalAlignment = HorizontalAlignment.Center };
			box.AddChild(_sizeTitle);
			_sizes = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
			_sizes.AddThemeConstantOverride("separation", 8);
			box.AddChild(_sizes);

			// façon de jouer : avec son personnage, ou avec une légende et ses capacités (dans tous les modes)
			var styleTitle = new Label { Text = I18n.T("Façon de jouer"), HorizontalAlignment = HorizontalAlignment.Center };
			box.AddChild(styleTitle);
			var styles = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
			styles.AddThemeConstantOverride("separation", 8);
			var styleGroup = new ButtonGroup();
			foreach (var (legends, label) in new[] { (false, I18n.T("Classique : mon personnage")), (true, I18n.T("Légendes : capacités tactique et ultime")) })
			{
				bool l = legends;
				var b = new Button { Text = label, ToggleMode = true, ButtonGroup = styleGroup, ButtonPressed = l == _legends, CustomMinimumSize = new Vector2(300, 42) };
				b.Pressed += () => { _legends = l; UpdateGo(); RefreshLive(); };
				styles.AddChild(b);
			}
			box.AddChild(styles);

			_liveText = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(0, 44), Modulate = new Color(0.75f, 0.85f, 0.95f) };
			_liveText.AddThemeFontSizeOverride("font_size", 15);
			box.AddChild(_liveText);
			MatchSettings.MatchmakerAddress(out string mmHost, out int mmPort);
			_live = new MatchmakerLiveClient();
			_live.Start(mmHost, mmPort);

			var go = _go = new Button { ThemeTypeVariation = "MenuPrimary", CustomMinimumSize = new Vector2(0, 52) };
			go.AddThemeFontSizeOverride("font_size", 20);
			go.Pressed += () => { MatchSettings.Mode = _mode; MatchSettings.TeamSize = _teamSize; MatchSettings.Legends = _legends; MatchSettings.ForcedLegends = null; var next = OnContinue; QueueFree(); next?.Invoke(); };
			box.AddChild(go);
			UpdateGo();
			var back = new Button { Text = I18n.T("Retour"), CustomMinimumSize = new Vector2(0, 40) };
			back.Pressed += () => { var cb = OnBack; QueueFree(); cb?.Invoke(); };
			box.AddChild(back);

			SelectMode(_mode);
			_card.Modulate = new Color(1, 1, 1, 0);       // invisible jusqu'à ce qu'elle soit placée et réduite (sinon elle saute à la première image)
			FitToWindow();
		}

		private void UpdateGo() { if (IsInstanceValid(_go)) _go.Text = _legends ? I18n.T("Continuer : trouver une partie") : I18n.T("Continuer : choisir mon personnage"); }      // avec légendes : la légende se choisit dans la partie

		/// <summary>La carte se réduit au besoin pour tenir en hauteur dans la fenêtre (« Continuer » et « Retour » toujours visibles).</summary>
		private void FitToWindow()
		{
			if (!IsInstanceValid(_card)) return;
			var need = _card.GetCombinedMinimumSize();
			var screen = GetViewport().GetVisibleRect().Size;
			float s = Mathf.Min(1f, Mathf.Min(screen.Y * 0.96f / Mathf.Max(need.Y, 1f), screen.X * 0.96f / Mathf.Max(need.X, 1f)));
			_card.Size = need;
			_card.PivotOffset = Vector2.Zero;
			_card.Scale = new Vector2(s, s);
			_card.Position = ((screen - need * s) / 2f).Round();
		}

		public override void _Process(double delta)
		{
			FitToWindow();
			if (IsInstanceValid(_card)) _card.Modulate = Colors.White;
			_live?.Poll();
			_liveRefresh -= delta;
			if (_liveRefresh <= 0) { _liveRefresh = 0.25; RefreshLive(); }
		}

		public override void _ExitTree() { _live?.Dispose(); _live = null; }

		/// <summary>Compte à rebours d'une salle, avancé depuis la dernière réponse du matchmaking.</summary>
		private int Left(LiveLobby l) => l.Countdown <= 0 ? 0 : Math.Max(0, (int)Math.Ceiling(l.Countdown - (_live.Now - _live.ReceivedAt)));

		private void RefreshLive()
		{
			if (_live == null || !IsInstanceValid(_liveText)) return;
			var groups = _live.Groups;
			foreach (var kv in _modeLive)
			{
				if (groups == null) { kv.Value.Text = ""; continue; }
				int running = 0, waiting = 0;
				foreach (var g in groups) if (g.Mode == kv.Key) { running += g.Running; foreach (var l in g.Lobbies) waiting += l.Humans; }
				var parts = new System.Collections.Generic.List<string>();
				if (running > 0) parts.Add(I18n.T("{0} en cours", running));
				if (waiting > 0) parts.Add(I18n.T("{0} en attente", waiting));
				kv.Value.Text = string.Join("  ·  ", parts);
			}
			if (groups == null) { _liveText.Text = I18n.T("Recherche des parties en ligne…"); return; }
			// le détail du mode et de la taille d'équipe choisis : parties en cours et chaque salle d'attente occupée
			int ts = Modes.ValidTeamSize(_mode, _teamSize);
			var mine = groups.Find(g => g.Mode == _mode && g.TeamSize == ts && g.Legends == _legends);
			var lines = new System.Collections.Generic.List<string> { $"{GameText.Label(_mode, ts)}{(_legends ? " · " + I18n.T("Légendes") : "")} — " + I18n.T("Parties en cours : {0}", mine?.Running ?? 0) };
			if (mine == null || mine.Lobbies.Count == 0) lines.Add(I18n.T("Personne n'attend en ce moment : lance une partie !"));
			else
				foreach (var l in mine.Lobbies)
				{
					int left = Left(l);
					lines.Add(left > 0 ? I18n.T("Salle d'attente : {0} joueur(s), départ dans {1}", l.Humans, $"{left / 60}:{left % 60:00}")
						: I18n.T("Salle d'attente : {0} joueur(s), en attente d'autres joueurs", l.Humans));
				}
			_liveText.Text = string.Join("\n", lines);
		}

		private void SelectMode(GameMode mode)
		{
			if (_mode != mode && mode == GameMode.Control) _teamSize = 10;
			_mode = mode;
			var info = Modes.Get(mode);
			_teamSize = Modes.ValidTeamSize(mode, _teamSize);
			_description.Text = I18n.T(info.Description);
			foreach (var kv in _modeButtons) kv.Value.SetPressedNoSignal(kv.Key == mode);
			RebuildSizes(info);
			RefreshLive();
		}

		private void RebuildSizes(ModeInfo info)
		{
			foreach (var c in _sizes.GetChildren()) c.QueueFree();
			if (info.TeamSizes.Length <= 1)
			{
				_sizeTitle.Text = info.Mode == GameMode.Deathmatch ? I18n.T("Chacun pour soi (2 à 20 joueurs, complétés par des bots)")
					: info.Mode == GameMode.Duel ? I18n.T("Un contre un (contre un bot si personne d'autre n'attend)") : "";
				return;
			}
			_sizeTitle.Text = info.Mode == GameMode.BattleRoyale ? I18n.T("Taille d'équipe") : I18n.T("Joueurs par équipe (deux équipes, complétées par des bots)");
			var group = new ButtonGroup();
			foreach (int size in info.TeamSizes)
			{
				int s = size;
				string label = info.Mode == GameMode.BattleRoyale ? GameText.Team(s) : I18n.T("{0} contre {0}", s);
				var b = new Button { Text = label, ToggleMode = true, ButtonGroup = group, ButtonPressed = s == _teamSize, CustomMinimumSize = new Vector2(120, 40) };
				b.Pressed += () => { _teamSize = s; RefreshLive(); };
				_sizes.AddChild(b);
			}
		}
	}
}
