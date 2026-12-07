using System;
using System.Linq;
using Godot;
using Openesport.Online;
using Openesport.Utils;

namespace Openesport.Menus
{
	/// <summary>
	/// Encart en haut à gauche du menu principal : les tournois programmés (publiés dans ManageComp), le groupe de joueurs (invitations, membres)
	/// et la liste d'amis avec ceux qui sont en ligne. Interroge le service de comptes toutes les quelques secondes tant qu'il est visible ;
	/// les tournois viennent de <see cref="TournamentWatcher"/>, qui les tient à jour toutes les 3 secondes.
	/// Quand le chef du groupe lance une partie, les autres membres la rejoignent automatiquement.
	/// Les trois cadres sont là dès l'ouverture, avec un anneau de chargement ; chacun se remplit dès que ses données arrivent.
	/// </summary>
	public partial class MenuSocial : Control
	{
		private const double PollSeconds = 3.0;
		private VBoxContainer _box;
		private double _poll = PollSeconds;
		private int _tournamentsVersion = -1;
		private bool _busyParty, _busyFriends;
		/// <summary>Premier chargement de chaque cadre : fait, ou en échec (message affiché à la place de l'anneau, nouvel essai à chaque passage).</summary>
		private bool _tournamentsReady, _partyReady, _friendsReady;
		private string _tournamentsError, _partyError, _friendsError;
		private string _login;
		private string _signature = "", _message = "";
		private int _joinedSeq;
		private LineEdit _addField;

		public override void _Ready()
		{
			MouseFilter = MouseFilterEnum.Ignore;
			SetAnchorsPreset(LayoutPreset.TopLeft);
			OffsetLeft = 18; OffsetTop = 18; OffsetRight = 400; OffsetBottom = 700;
			_box = new VBoxContainer { MouseFilter = MouseFilterEnum.Pass, CustomMinimumSize = new Vector2(300, 0) };      // largeur fixe : les cadres ne bougent pas en se remplissant
			_box.AddThemeConstantOverride("separation", 8);
			AddChild(_box);
			_box.SetAnchorsPreset(LayoutPreset.TopWide);
			VisibilityChanged += () => { if (IsVisibleInTree()) { _poll = PollSeconds; TournamentWatcher.RefreshNow(); } else CloseFriendsPanel(); };
			_login = AccountClient.LoggedIn ? AccountClient.Login : "";
			Rebuild();
		}

		public override void _Process(double delta)
		{
			if (!IsVisibleInTree()) return;
			_poll += delta;
			// connexion ou changement de compte : tout est à recharger, tout de suite
			string login = AccountClient.LoggedIn ? AccountClient.Login : "";
			if (login != _login)
			{
				_login = login;
				SocialClient.Clear();
				_tournamentsReady = _partyReady = _friendsReady = false;
				_tournamentsError = _partyError = _friendsError = null;
				_poll = PollSeconds;
				Rebuild();
			}
			// tournois : la liste tenue à jour par le veilleur ; on reconstruit dès qu'elle change
			if (TournamentWatcher.Ready != _tournamentsReady || TournamentWatcher.Error != _tournamentsError || SocialClient.TournamentsVersion != _tournamentsVersion)
			{
				_tournamentsReady = TournamentWatcher.Ready; _tournamentsError = TournamentWatcher.Error; _tournamentsVersion = SocialClient.TournamentsVersion;
				Rebuild();
			}
			if (_poll < PollSeconds) return;
			_poll = 0;
			// les deux demandes partent ensemble : un cadre lent ne retarde pas l'autre
			if (!AccountClient.LoggedIn) { SocialClient.Clear(); Rebuild(); return; }
			if (!_busyParty) RefreshParty();
			if (!_busyFriends) RefreshFriends();
		}

		private async void RefreshParty()
		{
			_busyParty = true;
			string login = _login, error;
			try { error = await SocialClient.RefreshPartyAsync(); }
			finally { _busyParty = false; }
			if (!IsInstanceValid(this)) return;
			if (login != _login) { _poll = PollSeconds; return; }      // réponse pour l'ancien compte : on redemande
			if (error == null) _partyReady = true;
			_partyError = error;
			CheckPartyMatch();
			Rebuild();
		}

		private async void RefreshFriends()
		{
			_busyFriends = true;
			string login = _login, error;
			try { error = await SocialClient.RefreshFriendsAsync(); }
			finally { _busyFriends = false; }
			if (!IsInstanceValid(this)) return;
			if (login != _login) { _poll = PollSeconds; return; }      // réponse pour l'ancien compte : on redemande
			if (error == null) _friendsReady = true;
			_friendsError = error;
			Rebuild();
		}

		/// <summary>Cadre pas encore rempli : son titre et l'anneau de chargement, ou le message si le service ne répond pas.</summary>
		private void AddLoading(string title, string error)
		{
			var v = new VBoxContainer();
			v.AddThemeConstantOverride("separation", 4);
			v.AddChild(Title(title));
			if (string.IsNullOrEmpty(error)) v.AddChild(new LoadingRing());
			else v.AddChild(Muted(error));
			_box.AddChild(MenuStyle.Card(v, margin: 12));
		}

		/// <summary>Le chef a publié une partie : les autres membres la rejoignent une seule fois.</summary>
		private void CheckPartyMatch()
		{
			var p = SocialClient.Party?.Party;
			var m = p?.Match;
			if (m == null || p.IsLeader || m.Seq == _joinedSeq || !IsVisibleInTree()) return;
			_joinedSeq = m.Seq;
			_message = I18n.T("Ton groupe lance une partie…");
			SocialClient.JoinPartyGame?.Invoke(m.Host, m.Port, m.Mode, m.TeamSize);
		}

		private static int _soundInvites, _soundMembers;
		private static bool _soundKnown;

		private static string Signature()
		{
			var s = SocialClient.Party; var f = SocialClient.Friends; var t = SocialClient.Tournaments;
			return string.Join("|", s.Party == null ? "-" : $"{s.Party.Id}:{s.Party.Leader}:{string.Join(",", s.Party.Members.Select(x => x.Login))}:{string.Join(",", s.Party.Pending)}",
				string.Join(",", s.Invites.Select(i => i.PartyId + i.From)),
				string.Join(",", f.Friends.Select(x => x.Login + x.State + x.Online + x.PartyId)),
				string.Join(",", t.Tournaments.Take(4).Select(x => x.Id + x.Date)), string.Join(",", t.Games.Select(g => g.Id + g.State + g.Players + g.Joined + g.Race + g.CheckedIn + g.StartAt + g.Invitations.Count + (g.MyTeam == null ? "" : g.MyTeam.Members.Count + "/" + g.MyTeam.Invites.Count))), AccountClient.LoggedIn);
		}

		private void Rebuild()
		{
			string sig = Signature() + _message + _tournamentsReady + _partyReady + _friendsReady + _tournamentsError + _partyError + _friendsError + (DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60);      // les comptes à rebours avancent
			if (sig == _signature) return;
			// on ne reconstruit pas pendant la saisie d'un nom d'ami
			if (_addField != null && IsInstanceValid(_addField) && _addField.HasFocus()) return;
			_signature = sig;
			// invitation de groupe reçue, joueur qui rejoint mon groupe
			int invites = SocialClient.Party?.Invites?.Count ?? 0, members = SocialClient.Party?.Party?.Members.Count ?? 0;
			if (_soundKnown && invites > _soundInvites) Openesport.Online.SoundBank.PlayUi("groupe_invitation");
			else if (_soundKnown && members > _soundMembers && _soundMembers > 0) Openesport.Online.SoundBank.PlayUi("groupe_rejoint");
			_soundInvites = invites; _soundMembers = members; _soundKnown = true;
			foreach (var c in _box.GetChildren()) c.QueueFree();

			if (_tournamentsReady) BuildTournaments(); else AddLoading(I18n.T("Tournois"), _tournamentsError);
			if (!AccountClient.LoggedIn) return;
			if (_partyReady) BuildParty(); else AddLoading(I18n.T("Groupe"), _partyError);
			if (_friendsReady) BuildFriends(); else AddLoading(I18n.T("Amis"), _friendsError);
		}

		/// <summary>Tournois : rappels de ses tournois (date, check-in, manche à jouer), les prochains, la page dédiée.</summary>
		private void BuildTournaments()
		{
			var tv = new VBoxContainer();
			tv.AddThemeConstantOverride("separation", 4);
			tv.AddChild(Title(I18n.T("Tournois")));
			var all = SocialClient.Tournaments.Games;
			var mine = all.Where(g => (g.Joined || g.IsObserver) && (g.State == "open" || g.State == "running")).OrderBy(g => g.StartAt).Take(3).ToList();
			var upcoming = all.Where(g => !g.Joined && g.State == "open").OrderBy(g => g.StartAt).Take(Math.Max(1, 3 - mine.Count)).ToList();
			var published = SocialClient.Tournaments.Tournaments.Take(Math.Max(0, 3 - mine.Count - upcoming.Count)).ToList();
			// invitations dans une équipe de tournoi : accepter ou refuser tout de suite
			foreach (var g in all.Where(g => g.State == "open" && !g.Joined))
				foreach (var inv in g.Invitations)
				{
					long id = g.Id; int reference = inv.Reference;
					tv.AddChild(Alert(I18n.T("✉ {0} t'invite dans son équipe pour « {1} » ({2}).", inv.Captain, g.Title, DateTimeOffset.FromUnixTimeSeconds(g.StartAt).ToLocalTime().ToString("dd/MM HH:mm"))));
					var row = new HBoxContainer();
					row.AddThemeConstantOverride("separation", 6);
					row.AddChild(Small(I18n.T("Accepter"), () => Act(SocialClient.TournamentActionAsync(id, "accept", reference: reference))));
					row.AddChild(Small(I18n.T("Refuser"), () => Act(SocialClient.TournamentActionAsync(id, "decline", reference: reference))));
					row.AddChild(Small(I18n.T("Voir"), () => OpenTournaments(id)));
					tv.AddChild(row);
				}
			if (mine.Count > 0) tv.AddChild(Muted(I18n.T("Tes tournois")));
			foreach (var g in mine)
			{
				long id = g.Id;
				string when = g.State == "running" ? (g.PhaseRaces > 0 ? I18n.T("en cours · {0} {1}/{2}", TournamentsScreen.PhaseLabel(g), g.PhaseRace, g.PhaseRaces) : I18n.T("en cours · {0}", TournamentsScreen.PhaseLabel(g)))
					: $"{DateTimeOffset.FromUnixTimeSeconds(g.StartAt).ToLocalTime():dd/MM HH:mm} · {TournamentsScreen.Countdown(g.StartAt)}";
				tv.AddChild(Link($"★ {g.Title}\n{when}", () => OpenTournaments(id)));
				var row = new HBoxContainer();
				row.AddThemeConstantOverride("separation", 6);
				// le jour J : le lobby du tournoi (règles, déroulé, tchat, parties à jouer)
				bool soon = g.State == "running" || g.CheckInOpen || g.LobbyOpen || g.StartAt - DateTimeOffset.UtcNow.ToUnixTimeSeconds() <= 3600;
				if (soon) row.AddChild(Small(I18n.T("Rejoindre le lobby du tournoi"), () => TournamentLobbyScreen.Open(this, id)));
				if (g.State == "open" && g.CheckInOpen && !g.CheckedIn) row.AddChild(Small(I18n.T("Je suis présent"), () => Act(SocialClient.TournamentActionAsync(id, "checkin"))));
				if (row.GetChildCount() > 0) tv.AddChild(row);
			}
			if (upcoming.Count > 0) tv.AddChild(Muted(I18n.T("À venir")));
			foreach (var g in upcoming)
			{
				long id = g.Id;
				tv.AddChild(Link($"{DateTimeOffset.FromUnixTimeSeconds(g.StartAt).ToLocalTime():dd/MM HH:mm}  {g.Title}\n{TournamentsScreen.FormatLabel(g)} · {TournamentsScreen.StateLabel(g)}", () => OpenTournaments(id)));
			}
			foreach (var t in published)
			{
				var b = new Button { Text = $"{Pretty(t.Date)}{t.Title}", Alignment = HorizontalAlignment.Left, ClipText = true, Flat = true, TooltipText = t.Subtitle ?? "" };
				string url = t.Url;
				b.Pressed += () => { if (!string.IsNullOrEmpty(url) && (url.StartsWith("https://") || url.StartsWith("http://"))) OS.ShellOpen(url); };
				tv.AddChild(b);
			}
			if (mine.Count == 0 && upcoming.Count == 0 && published.Count == 0)
				tv.AddChild(Muted(SocialClient.Tournaments.Configured ? I18n.T("Aucun tournoi programmé pour le moment.") : I18n.T("Les tournois arrivent bientôt.")));
			var buttons = new HBoxContainer();
			buttons.AddThemeConstantOverride("separation", 6);
			buttons.AddChild(Small(I18n.T("Tous les tournois"), () => OpenTournaments(0)));
			if (AccountClient.LoggedIn && SocialClient.Tournaments.Configured) buttons.AddChild(Small(I18n.T("Créer"), () => OpenTournaments(0, create: true)));
			tv.AddChild(buttons);
			string reminder = Reminder(mine);
			if (reminder != null) tv.AddChild(Alert(reminder));
			_box.AddChild(MenuStyle.Card(tv, margin: 12));
		}

		private void BuildParty()
		{
			var gv = new VBoxContainer();
			gv.AddThemeConstantOverride("separation", 4);
			var party = SocialClient.Party.Party;
			gv.AddChild(Title(party == null ? I18n.T("Groupe") : I18n.T("Groupe ({0}/5)", party.Members.Count)));
			foreach (var inv in SocialClient.Party.Invites)
			{
				var row = new HBoxContainer();
				row.AddChild(new Label { Text = I18n.T("{0} t'invite", inv.From), SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true });
				long id = inv.PartyId;
				row.AddChild(Small(I18n.T("Accepter"), () => Act(SocialClient.PartyActionAsync("accept", partyId: id))));
				row.AddChild(Small("✕", () => Act(SocialClient.PartyActionAsync("decline", partyId: id))));
				gv.AddChild(row);
			}
			if (party != null)
			{
				foreach (var m in party.Members)
				{
					var row = new HBoxContainer();
					bool leader = string.Equals(m.Login, party.Leader, StringComparison.OrdinalIgnoreCase);
					row.AddChild(new Label { Text = (leader ? "★ " : "• ") + m.Login, SizeFlagsHorizontal = SizeFlags.ExpandFill });
					if (party.IsLeader && !leader)
					{
						string who = m.Login;
						row.AddChild(Small(I18n.T("Chef"), () => Act(SocialClient.PartyActionAsync("promote", who))));
						row.AddChild(Small("✕", () => Act(SocialClient.PartyActionAsync("kick", who))));
					}
					gv.AddChild(row);
				}
				foreach (var w in party.Pending) gv.AddChild(Muted(I18n.T("Invitation envoyée à {0}…", w)));
				gv.AddChild(Small(I18n.T("Quitter le groupe"), () => Act(SocialClient.PartyActionAsync("leave"))));
				if (!party.IsLeader) gv.AddChild(Muted(I18n.T("Le chef du groupe lance la partie.")));
			}
			else if (SocialClient.Party.Invites.Count == 0) gv.AddChild(Muted(I18n.T("Invite un ami pour jouer en équipe.")));
			if (!string.IsNullOrEmpty(_message)) gv.AddChild(Muted(_message));
			_box.AddChild(MenuStyle.Card(gv, margin: 12));
		}

		/// <summary>Amis en ligne montrés dans le cadre de l'accueil (les autres sont dans le panneau « Parcourir les amis »).</summary>
		private const int FriendsShown = 5;
		/// <summary>Panneau de la liste complète des amis (null : fermé).</summary>
		private Control _friendsPanel;
		private VBoxContainer _friendsPanelList;

		/// <summary>Cadre de l'accueil, compact : les demandes reçues, quelques amis en ligne, et le bouton qui ouvre la liste complète.</summary>
		private void BuildFriends()
		{
			var friends = SocialClient.Friends.Friends;
			var fv = new VBoxContainer();
			fv.AddThemeConstantOverride("separation", 4);
			int online = friends.Count(f => f.State == "friend" && f.Online);
			fv.AddChild(Title(I18n.T("Amis ({0} en ligne)", online)));
			foreach (var f in friends.Where(f => f.State == "received")) fv.AddChild(FriendRow(f));
			var shown = friends.Where(f => f.State == "friend" && f.Online).Take(FriendsShown).ToList();
			foreach (var f in shown) fv.AddChild(FriendRow(f));
			if (shown.Count == 0 && !friends.Any(f => f.State == "received")) fv.AddChild(Muted(I18n.T("Aucun ami en ligne")));
			fv.AddChild(Small(I18n.T("Parcourir les amis ({0})", friends.Count(f => f.State == "friend")), OpenFriendsPanel));
			_box.AddChild(MenuStyle.Card(fv, margin: 12));
			if (_friendsPanel != null && IsInstanceValid(_friendsPanel)) FillFriendsPanel();
		}

		/// <summary>Une ligne d'ami : son état, et les actions possibles (accepter, inviter dans le groupe, retirer).</summary>
		private Control FriendRow(FriendDto f)
		{
			var party = SocialClient.Party.Party;
			var row = new HBoxContainer();
			string dot = f.State == "friend" ? (f.Online ? "● " : "○ ") : "";
			var name = new Label { Text = dot + f.Login + (f.State == "sent" ? "  " + I18n.T("(demande envoyée)") : ""), SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true };
			name.AddThemeColorOverride("font_color", f.State == "friend" && f.Online ? new Color(0.45f, 0.95f, 0.55f) : MenuStyle.Muted);
			row.AddChild(name);
			string who = f.Login;
			if (f.State == "received")
			{
				row.AddChild(Small(I18n.T("Accepter"), () => Act(SocialClient.FriendActionAsync("accept", who))));
				row.AddChild(Small("✕", () => Act(SocialClient.FriendActionAsync("remove", who))));
			}
			else
			{
				if (f.State == "friend" && f.Online && (party == null || party.IsLeader) && !(party?.Members.Any(m => m.Login == who) ?? false))
					row.AddChild(Small(I18n.T("Inviter"), () => Act(SocialClient.PartyActionAsync("invite", who))));
				row.AddChild(Small("✕", () => Act(SocialClient.FriendActionAsync("remove", who))));
			}
			return row;
		}

		/// <summary>Panneau au milieu de l'écran : tous les amis (en ligne d'abord), qu'on fait défiler, et l'ajout d'un ami.</summary>
		private void OpenFriendsPanel()
		{
			if (_friendsPanel != null && IsInstanceValid(_friendsPanel)) return;
			var overlay = new Control { Name = "AmisPanneau", MouseFilter = MouseFilterEnum.Stop };
			overlay.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
			var dim = new ColorRect { Color = new Color(0f, 0f, 0f, 0.55f), MouseFilter = MouseFilterEnum.Stop };
			dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
			dim.GuiInput += e => { if (e is InputEventMouseButton { Pressed: true }) CloseFriendsPanel(); };
			overlay.AddChild(dim);

			var v = new VBoxContainer();
			v.AddThemeConstantOverride("separation", 8);
			var head = new HBoxContainer();
			var title = Title(I18n.T("Amis"));
			title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
			head.AddChild(title);
			head.AddChild(Small(I18n.T("Fermer"), CloseFriendsPanel));
			v.AddChild(head);
			var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(420, 380), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
			_friendsPanelList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
			_friendsPanelList.AddThemeConstantOverride("separation", 4);
			scroll.AddChild(_friendsPanelList);
			v.AddChild(scroll);
			var add = new HBoxContainer();
			_addField = new LineEdit { PlaceholderText = I18n.T("Ajouter un ami (identifiant)"), SizeFlagsHorizontal = SizeFlags.ExpandFill, MaxLength = 20 };
			void Send() { string n = _addField.Text.Trim(); if (n.Length > 0) { _addField.Text = ""; Act(SocialClient.FriendActionAsync("add", n)); } }
			_addField.TextSubmitted += _ => Send();
			add.AddChild(_addField);
			add.AddChild(Small("+", Send));
			v.AddChild(add);

			var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
			center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
			center.AddChild(MenuStyle.Card(v, minWidth: 460, margin: 16));
			overlay.AddChild(center);
			_friendsPanel = overlay;
			GetTree().Root.AddChild(overlay);
			FillFriendsPanel();
		}

		private void FillFriendsPanel()
		{
			if (_friendsPanelList == null || !IsInstanceValid(_friendsPanelList)) return;
			foreach (var c in _friendsPanelList.GetChildren()) c.QueueFree();
			var list = SocialClient.Friends.Friends
				.OrderBy(f => f.State == "received" ? 0 : f.State == "friend" && f.Online ? 1 : f.State == "friend" ? 2 : 3)
				.ThenBy(f => f.Login, StringComparer.OrdinalIgnoreCase).ToList();
			foreach (var f in list) _friendsPanelList.AddChild(FriendRow(f));
			if (list.Count == 0) _friendsPanelList.AddChild(Muted(I18n.T("Ajoute tes amis avec leur identifiant.")));
			if (!string.IsNullOrEmpty(_message)) _friendsPanelList.AddChild(Muted(_message));
		}

		private void CloseFriendsPanel()
		{
			if (_friendsPanel != null && IsInstanceValid(_friendsPanel)) _friendsPanel.QueueFree();
			_friendsPanel = null; _friendsPanelList = null; _addField = null;
		}

		public override void _ExitTree() => CloseFriendsPanel();

		/// <summary>Ouvre la page Tournois (sur un tournoi, ou sur la création).</summary>
		private void OpenTournaments(long id, bool create = false)
		{
			var root = GetTree().Root;
			root.GetNodeOrNull("TournamentsScreen")?.QueueFree();
			var screen = new TournamentsScreen { Name = "TournamentsScreen", Focus = id, StartWithCreate = create };
			screen.Closed += () => { TournamentWatcher.RefreshNow(); _signature = ""; };
			root.AddChild(screen);
		}

		/// <summary>Rappel du moment : check-in ouvert, départ imminent, manche à jouer.</summary>
		private static string Reminder(System.Collections.Generic.List<GameTournamentDto> mine)
		{
			foreach (var g in mine.Where(x => x.Joined))
			{
				if (g.State == "running") return I18n.T("« {0} » est en cours : rejoins son lobby pour jouer.", g.Title);
				if (g.MyTeam != null && !g.MyTeam.Complete && g.State == "open")
					return g.MyTeam.Captain ? I18n.T("Ton équipe pour « {0} » est incomplète ({1}/{2}) : invite tes coéquipiers depuis la page du tournoi.", g.Title, g.MyTeam.Members.Count, g.TeamSize)
						: I18n.T("L'équipe de {0} pour « {1} » est incomplète ({2}/{3}).", g.MyTeam.CaptainName, g.Title, g.MyTeam.Members.Count, g.TeamSize);
				if (g.CheckInOpen && !g.CheckedIn) return I18n.T("Check-in ouvert pour « {0} » : confirme ta présence, sinon ton inscription sera retirée.", g.Title);
				if (g.LobbyOpen) return I18n.T("Le lobby de « {0} » est ouvert : rejoins-le, le départ approche.", g.Title);
				long s = g.StartAt - DateTimeOffset.UtcNow.ToUnixTimeSeconds();
				if (g.StartMode != "manual" && s > 0 && s <= 3600) return I18n.T("« {0} » commence {1}.", g.Title, TournamentsScreen.Countdown(g.StartAt));
			}
			return null;
		}

		private async void Act(System.Threading.Tasks.Task<string> task)
		{
			string error = await task;
			_message = error ?? "";
			TournamentWatcher.RefreshNow();          // la liste des tournois se recharge tout de suite
			_signature = "";
			Rebuild();
		}

		private static string Pretty(string iso)
		{
			if (string.IsNullOrEmpty(iso)) return "";
			return DateTime.TryParse(iso, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var d)
				? d.ToLocalTime().ToString(iso.Length > 10 ? "dd/MM HH:mm" : "dd/MM") + "  " : iso + "  ";
		}

		private static Label Title(string text) { var l = new Label { Text = text }; l.AddThemeFontSizeOverride("font_size", 18); return l; }
		private static Label Muted(string text) { var l = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart }; l.AddThemeColorOverride("font_color", MenuStyle.Muted); l.AddThemeFontSizeOverride("font_size", 14); return l; }
		private static Button Small(string text, Action onPressed) { var b = new Button { Text = text }; b.Pressed += onPressed; return b; }
		private static Button Link(string text, Action onPressed)
		{
			var b = new Button { Text = text, Flat = true, Alignment = HorizontalAlignment.Left, ClipText = true, SizeFlagsHorizontal = SizeFlags.ExpandFill };
			b.AddThemeFontSizeOverride("font_size", 14);
			b.Pressed += onPressed;
			return b;
		}
		private static Label Alert(string text) { var l = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart }; l.AddThemeColorOverride("font_color", new Color(1f, 0.82f, 0.35f)); l.AddThemeFontSizeOverride("font_size", 14); return l; }
	}
}
