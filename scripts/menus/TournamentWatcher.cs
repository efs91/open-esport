using System;
using System.Linq;
using Godot;
using Openesport.Online;
using Openesport.Utils;

namespace Openesport.Menus
{
	/// <summary>
	/// Toujours actif, en menu comme en partie : tient la liste des tournois à jour (toutes les 3 s, le service ne répond en entier que si quelque chose a changé)
	/// et propose aux inscrits de rejoindre le lobby de leur tournoi dès qu'il ouvre : 3 minutes avant le départ, ou quand l'organisateur l'ouvre, ou tout de suite
	/// si l'heure est passée sans que le tournoi soit lancé. Un bandeau demande d'abord (au menu comme en partie) : rejoindre, ou se désinscrire ;
	/// sans réponse au bout de 30 s, on y va. Après une partie de tournoi (jouée ou regardée), il ramène au lobby du tournoi.
	/// </summary>
	public partial class TournamentWatcher : Node
	{
		public const double PollSeconds = 3.0, FullSeconds = 30.0;
		/// <summary>Le lobby ouvre ce délai avant le départ (TournamentConfig.LobbySeconds côté service) ; en partie, le bandeau prévient <see cref="WarnSeconds"/> avant.</summary>
		public const int MoveSeconds = 180, WarnSeconds = 30;

		public static TournamentWatcher Instance { get; private set; }
		/// <summary>Première liste reçue ; dernière erreur du service (null : tout va bien).</summary>
		public static bool Ready { get; private set; }
		public static string Error { get; private set; }
		/// <summary>Tournoi dont on rejoindra le lobby à la fin de la partie en cours (0 : aucun).</summary>
		public static long ReturnToLobby;

		private double _poll = PollSeconds, _full;
		private bool _busy;
		private string _login = "";
		/// <summary>
		/// Tournois dont on a déjà ouvert le lobby dans cette session, avec le rappel de l'organisateur alors en vigueur : un rappel plus récent y renvoie.
		/// Une nouvelle session (redémarrage après un crash) repart de zéro : on retourne au lobby d'un tournoi ouvert ou en cours.
		/// </summary>
		private readonly System.Collections.Generic.Dictionary<long, long> _moved = new();
		/// <summary>Tournois qu'on a quittés pour rester en partie (on ne les impose plus).</summary>
		private readonly System.Collections.Generic.HashSet<long> _released = new();
		/// <summary>En partie : heure (Unix) à laquelle on part vers le lobby de ce tournoi, fixée au premier préavis.</summary>
		private readonly System.Collections.Generic.Dictionary<long, long> _deadline = new();
		private CanvasLayer _banner;
		private Label _bannerText;
		private long _bannerFor;
		private bool _bannerRunning, _bannerInGame;

		public override void _Ready()
		{
			Instance = this;
			ProcessMode = ProcessModeEnum.Always;
		}

		public override void _ExitTree() { if (Instance == this) Instance = null; }

		/// <summary>Redemande la liste au prochain passage (après une action : inscription, check-in…).</summary>
		public static void RefreshNow() { if (Instance != null) { Instance._poll = PollSeconds; Instance._full = FullSeconds; } }

		public override void _Process(double delta)
		{
			_poll += delta; _full += delta;
			string login = AccountClient.LoggedIn ? AccountClient.Login : "";
			if (login != _login) { _login = login; Ready = false; Error = null; _moved.Clear(); _released.Clear(); _deadline.Clear(); _poll = PollSeconds; _full = FullSeconds; }
			if (_poll >= PollSeconds && !_busy) { _poll = 0; Refresh(); }
			CheckReturn();
			CheckStart();
		}

		private async void Refresh()
		{
			_busy = true;
			bool full = _full >= FullSeconds;
			if (full) _full = 0;
			string error;
			try { error = await SocialClient.RefreshTournamentsAsync(full); }
			finally { _busy = false; }
			if (!IsInstanceValid(this)) return;
			if (error == null) Ready = true;
			Error = error;
		}

		public static bool InGame => OnlineGame.Instance != null && GodotObject.IsInstanceValid(OnlineGame.Instance);

		/// <summary>Entre le lobby et la partie (recherche du serveur, choix du personnage) : ni retour au lobby, ni nouvelle partie.</summary>
		private bool Launching
		{
			get
			{
				var root = GetTree().Root;
				return root.GetNodeOrNull("MatchmakingScreen") != null || root.GetNodeOrNull("PartyCharacterPanel") != null;
			}
		}

		/// <summary>La partie de tournoi est finie (ou on l'a quittée) : retour au lobby du tournoi.</summary>
		private void CheckReturn()
		{
			if (ReturnToLobby == 0 || InGame || Launching) return;
			long id = ReturnToLobby;
			ReturnToLobby = 0;
			if (AccountClient.LoggedIn) TournamentLobbyScreen.Open(this, id);
		}

		/// <summary>
		/// Le lobby d'un de mes tournois est ouvert (3 min avant le départ, ou plus tôt par l'organisateur ; heure passée sans lancement : toujours),
		/// ou le tournoi est en cours : direction son lobby, une fois par session et à chaque rappel de l'organisateur. En partie, après 30 s de préavis.
		/// </summary>
		private void CheckStart()
		{
			if (!AccountClient.LoggedIn) { HideBanner(); return; }
			long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
			// l'organisateur a arrêté l'étape : on quitte tout de suite la partie de ce tournoi (son serveur est coupé) pour son lobby
			if (InGame && ReturnToLobby != 0 && SocialClient.Tournaments.Games.Any(g => g.Id == ReturnToLobby && g.Halted)) { GoNow(ReturnToLobby); return; }
			var next = SocialClient.Tournaments.Games
				.Where(g => g.Joined && !_released.Contains(g.Id) && Pending(g)
					&& (g.State == "running" || g.State == "open" && g.LobbyAt > 0 && g.LobbyAt - now <= WarnSeconds))
				.OrderBy(g => g.State == "running" ? 0 : g.LobbyAt).FirstOrDefault();
			if (next == null) { HideBanner(); return; }
			if (!InGame)
			{
				// au menu : à l'ouverture du lobby (ou tournoi lancé), on demande d'abord : rejoindre ou se désinscrire, 30 s pour répondre, puis on y va
				if (next.State == "open" && now < next.LobbyAt) { HideBanner(); return; }
				if (TournamentLobbyScreen.OpenId == next.Id) { Handled(next.Id); HideBanner(); return; }
				if (Launching) return;
				if (!_deadline.TryGetValue(next.Id, out long menuDeadline) || _bannerInGame)
				{
					_deadline[next.Id] = menuDeadline = now + WarnSeconds;
					Openesport.Online.SoundBank.PlayUi("tournoi_lobby");
				}
				ShowBanner(next, Math.Max(0, menuDeadline - now), next.StartAt - now);
				if (menuDeadline - now > 0) return;
				Join(next.Id);
				return;
			}
			// déjà dans une partie (ou en observateur) de ce tournoi : on reviendra au lobby à la fin
			if (ReturnToLobby == next.Id) { Handled(next.Id); HideBanner(); return; }
			// en partie : préavis de 30 s (à compter de l'ouverture prévue, ou du moment où on apprend l'ouverture ou le rappel), puis départ vers le lobby
			if (!_deadline.TryGetValue(next.Id, out long deadline) || !_bannerInGame && _banner != null)
			{
				_deadline[next.Id] = deadline = Math.Max(next.State == "open" ? next.LobbyAt : 0, now + WarnSeconds);
				Openesport.Online.SoundBank.PlayUi("tournoi_rappel");      // le bandeau apparaît en partie
			}
			long moveIn = deadline - now;
			ShowBanner(next, Math.Max(0, moveIn), next.StartAt - now);
			if (moveIn > 0) return;
			GoNow(next.Id);
		}

		/// <summary>Pas encore emmené au lobby de ce tournoi dans cette session, ou l'organisateur a rappelé les inscrits depuis.</summary>
		private bool Pending(GameTournamentDto g) => !_moved.TryGetValue(g.Id, out long seen) || seen < g.LobbyCalledAt;

		/// <summary>Emmené (ou resté en partie) : on attend le prochain rappel de l'organisateur.</summary>
		private void Handled(long id)
		{
			var g = SocialClient.Tournaments.Games.FirstOrDefault(x => x.Id == id);
			_moved[id] = g?.LobbyCalledAt ?? 0;
			_deadline.Remove(id);
		}

		// ------------------------------------------------------------------ bandeau en partie

		private void ShowBanner(GameTournamentDto g, long moveIn, long left)
		{
			bool running = g.State == "running";
			if (_banner == null || !IsInstanceValid(_banner) || _bannerFor != g.Id || _bannerRunning != running || _bannerInGame != InGame) BuildBanner(g);
			if (!InGame)
			{
				_bannerText.Text = running
					? I18n.T("« {0} » a commencé : rejoins le lobby du tournoi. Tu y vas dans {1} s.", g.Title, moveIn)
					: I18n.T("« {0} » débute : rejoins le lobby du tournoi ou désinscris-toi. Tu y vas dans {1} s.", g.Title, moveIn);
				return;
			}
			_bannerText.Text = running
				? I18n.T("« {0} » est en cours : l'organisateur te rappelle au lobby du tournoi. Tu le rejoins dans {1} s (ta partie sera quittée).", g.Title, moveIn)
				: left > 0 && left <= MoveSeconds + WarnSeconds
				? I18n.T("« {0} » commence dans {1} : tu rejoins le lobby du tournoi dans {2} s (ta partie sera quittée).", g.Title, Clock(left), moveIn)
				: I18n.T("Le lobby de « {0} » est ouvert : tu le rejoins dans {1} s (ta partie sera quittée).", g.Title, moveIn);
		}

		private void BuildBanner(GameTournamentDto g)
		{
			HideBanner();
			_bannerFor = g.Id;
			_bannerRunning = g.State == "running";
			_bannerInGame = InGame;
			long id = g.Id;
			_banner = new CanvasLayer { Layer = 120, ProcessMode = ProcessModeEnum.Always };
			var box = new VBoxContainer { Theme = MenuStyle.SharedTheme };
			box.AddThemeConstantOverride("separation", 8);
			_bannerText = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, HorizontalAlignment = HorizontalAlignment.Center, CustomMinimumSize = new Vector2(560, 0) };
			_bannerText.AddThemeFontSizeOverride("font_size", 17);
			_bannerText.AddThemeColorOverride("font_color", new Color(1f, 0.85f, 0.35f));
			box.AddChild(_bannerText);
			var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
			row.AddThemeConstantOverride("separation", 10);
			// tournoi en cours : on ne se désinscrit plus, on peut seulement rester (jusqu'au prochain rappel)
			var stay = new Button { Text = !_bannerInGame ? (_bannerRunning ? I18n.T("Plus tard (F8)") : I18n.T("Me désinscrire (F8)"))
				: _bannerRunning ? I18n.T("Rester dans ma partie (F8)") : I18n.T("Me désinscrire et continuer ma partie (F8)") };
			stay.Pressed += () => Stay(id);
			var go = new Button { Text = _bannerInGame ? I18n.T("Y aller maintenant (F9)") : I18n.T("Rejoindre (F9)") };
			go.Pressed += () => GoNow(id);
			row.AddChild(stay);
			row.AddChild(go);
			box.AddChild(row);
			var card = MenuStyle.Card(box, margin: 12);
			card.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
			card.GrowHorizontal = Control.GrowDirection.Both;
			card.OffsetTop = 70;
			_banner.AddChild(card);
			GetTree().Root.AddChild(_banner);
		}

		public override void _Input(InputEvent e)
		{
			if (_banner == null || !IsInstanceValid(_banner) || e is not InputEventKey { Pressed: true, Echo: false } k) return;
			if (k.Keycode == Key.F8) { Stay(_bannerFor); GetViewport().SetInputAsHandled(); }
			else if (k.Keycode == Key.F9) { GoNow(_bannerFor); GetViewport().SetInputAsHandled(); }
		}

		private void Stay(long id)
		{
			if (_bannerRunning) { Handled(id); HideBanner(); }
			else Unregister(id);
		}

		private async void Unregister(long id)
		{
			_released.Add(id);
			HideBanner();
			string error = await SocialClient.TournamentActionAsync(id, "leave");
			if (error != null) { _released.Remove(id); GD.PrintErr("[Tournois] désinscription impossible : " + error); }
			RefreshNow();
		}

		/// <summary>Au menu : direction le lobby du tournoi.</summary>
		private void Join(long id)
		{
			HideBanner();
			Handled(id);
			if (TournamentLobbyScreen.OpenId != id) TournamentLobbyScreen.Open(this, id);
		}

		private void GoNow(long id)
		{
			if (!InGame) { Join(id); return; }
			HideBanner();
			Handled(id);
			ReturnToLobby = id;
			GetNodeOrNull<MenuManager>(GlobalPaths.Managers.MENU_MANAGER)?.LeaveGameNow();
		}

		private void HideBanner()
		{
			if (_banner != null && IsInstanceValid(_banner)) _banner.QueueFree();
			_banner = null; _bannerText = null; _bannerFor = 0; _bannerRunning = _bannerInGame = false;
		}

		private static string Clock(long seconds) { seconds = Math.Max(0, seconds); return $"{seconds / 60}:{seconds % 60:00}"; }
	}
}
