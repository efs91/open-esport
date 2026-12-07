using Openesport.Utils;
using Godot;
using System.Collections.Generic;

namespace Openesport.Online
{
	/// <summary>Interface propre au mode en ligne : état de connexion, marqueur de touche, dégâts reçus, éliminations et équipe.</summary>
	public partial class OnlineHud : CanvasLayer
	{
		private Label _status, _hit, _dead;
		private ColorRect _flash;
		private VBoxContainer _feed, _team;
		private Minimap _radar;
		private FullMap _fullMap;
		/// <summary>Capacités de la légende jouée (tactique, ultime).</summary>
		public AbilityHud Abilities { get; private set; }
		private Vitals _vitals;
		private Label _grenade, _carriedCards;
		private HudIconStrip _statsStrip, _zoneStrip;
		private Label _hint, _flight, _stats, _downText, _zoneLabel, _zoneWarn;
		private ColorRect _zoneVignette;
		private ProgressBar _reviveBar;
		private Control _endPanel;
		private Button _leave;
		/// <summary>Texte du bouton de l'écran de fin (« Retour au lobby du tournoi » pour une partie de tournoi).</summary>
		public void SetLeaveText(string text) => _leave.Text = text;
		public bool EndShown => _endPanel.Visible;
		private Label _endTitle, _endDetail;
		private ColorRect _downVignette;
		/// <summary>Appelé par le bouton « Retour au menu » de l'écran de fin de partie.</summary>
		public System.Action OnLeave;
		private bool _loading;
		private Input.MouseModeEnum _mapPrevMouse = Input.MouseModeEnum.Captured;
		/// <summary>Clic gauche sur un ping dans la grande carte : l'identifiant de son auteur (pour retirer son ping).</summary>
		public System.Action<ushort> OnPingCancel;
		private UseBar _useBar;
		private double _hitTime, _flashTime;
		private Color _flashColor = new Color(0.8f, 0.05f, 0.05f);
		private readonly List<(Label label, double until)> _feedItems = new();

		public override void _Ready()
		{
			AddToGroup("game_hud");
			Layer = 3;
			var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
			root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
			AddChild(root);
			_root = root;
			// au-dessus du HUD : ce qui reste affiché quand le HUD est caché (mort)
			var deadRoot = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
			deadRoot.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
			AddChild(deadRoot);

			_flash = new ColorRect { Color = new Color(0.8f, 0.05f, 0.05f, 0f), MouseFilter = Control.MouseFilterEnum.Ignore };
			_flash.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
			root.AddChild(_flash);

			_status = MakeLabel(root, 16, Colors.White);
			_status.AnchorLeft = 0; _status.AnchorRight = 1; _status.OffsetTop = 6; _status.OffsetBottom = 34;
			_status.HorizontalAlignment = HorizontalAlignment.Center;

			_hit = MakeLabel(root, 34, Colors.White);
			_hit.Text = "✕";
			_hit.AnchorLeft = 0.5f; _hit.AnchorRight = 0.5f; _hit.AnchorTop = 0.5f; _hit.AnchorBottom = 0.5f;
			_hit.OffsetLeft = -20; _hit.OffsetRight = 20; _hit.OffsetTop = -22; _hit.OffsetBottom = 22;
			_hit.HorizontalAlignment = HorizontalAlignment.Center;
			_hit.Modulate = new Color(1, 1, 1, 0);

			_holdRing = new HoldRing { Name = "Maintien" };
			_holdRing.AnchorLeft = 0.5f; _holdRing.AnchorRight = 0.5f; _holdRing.AnchorTop = 0.5f; _holdRing.AnchorBottom = 0.5f;
			_holdRing.OffsetLeft = -40; _holdRing.OffsetRight = 40; _holdRing.OffsetTop = -40; _holdRing.OffsetBottom = 40;
			root.AddChild(_holdRing);

			_dead = MakeLabel(deadRoot, 30, new Color(1f, 0.4f, 0.35f));
			_dead.AnchorLeft = 0; _dead.AnchorRight = 1; _dead.AnchorTop = 0.35f; _dead.AnchorBottom = 0.35f; _dead.OffsetBottom = 60;
			_dead.HorizontalAlignment = HorizontalAlignment.Center;
			_dead.Visible = false;

			_feed = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
			root.AddChild(_feed);
			_feed.AnchorLeft = 1; _feed.AnchorRight = 1; _feed.OffsetLeft = -430; _feed.OffsetRight = -14; _feed.OffsetTop = 16 + Minimap.Size + 32;      // juste sous la ligne de la zone
			_feed.Alignment = BoxContainer.AlignmentMode.Begin;

			// minimap en haut à droite (dessin de la carte autour du joueur) et grande carte sur M
			_radar = new Minimap { MouseFilter = Control.MouseFilterEnum.Ignore };
			root.AddChild(_radar);
			_radar.AnchorLeft = 1; _radar.AnchorRight = 1; _radar.AnchorTop = 0; _radar.AnchorBottom = 0;
			_radar.OffsetLeft = -16 - Minimap.Size; _radar.OffsetRight = -16; _radar.OffsetTop = 16; _radar.OffsetBottom = 16 + Minimap.Size;
			// vie + bouclier en bas à gauche, barre d'utilisation d'un soin au centre en bas
			_vitals = new Vitals { MouseFilter = Control.MouseFilterEnum.Ignore };
			root.AddChild(_vitals);
			_vitals.AnchorLeft = 0; _vitals.AnchorRight = 0; _vitals.AnchorTop = 1; _vitals.AnchorBottom = 1;
			_vitals.OffsetLeft = 22; _vitals.OffsetRight = 22 + Vitals.W; _vitals.OffsetTop = -150; _vitals.OffsetBottom = -150 + Vitals.H;
			_useBar = new UseBar { MouseFilter = Control.MouseFilterEnum.Ignore };
			root.AddChild(_useBar);
			_useBar.AnchorLeft = 0.5f; _useBar.AnchorRight = 0.5f; _useBar.AnchorTop = 1; _useBar.AnchorBottom = 1;
			_useBar.OffsetLeft = -UseBar.W / 2f; _useBar.OffsetRight = UseBar.W / 2f; _useBar.OffsetTop = -190; _useBar.OffsetBottom = -190 + UseBar.H;
			_grenade = MakeLabel(root, 18, new Color(1f, 0.85f, 0.55f));
			_grenade.AnchorLeft = 1; _grenade.AnchorRight = 1; _grenade.AnchorTop = 0.78f; _grenade.AnchorBottom = 0.78f;
			_grenade.OffsetLeft = -380; _grenade.OffsetRight = -18; _grenade.OffsetBottom = 30;
			_grenade.HorizontalAlignment = HorizontalAlignment.Right;
			_carriedCards = MakeLabel(root, 18, new Color(0.55f, 0.85f, 1f));
			_carriedCards.AnchorLeft = 1; _carriedCards.AnchorRight = 1; _carriedCards.AnchorTop = 0.74f; _carriedCards.AnchorBottom = 0.74f;
			_carriedCards.OffsetLeft = -480; _carriedCards.OffsetRight = -18; _carriedCards.OffsetBottom = 30;
			_carriedCards.HorizontalAlignment = HorizontalAlignment.Right;
			_hint = MakeLabel(root, 22, Colors.White);
			_hint.AnchorLeft = 0; _hint.AnchorRight = 1; _hint.AnchorTop = 0.62f; _hint.AnchorBottom = 0.62f; _hint.OffsetBottom = 34;
			_hint.HorizontalAlignment = HorizontalAlignment.Center;
			_flight = MakeLabel(root, 26, new Color(1f, 0.93f, 0.55f));
			_flight.AnchorLeft = 0; _flight.AnchorRight = 1; _flight.AnchorTop = 0; _flight.AnchorBottom = 0; _flight.OffsetTop = 52; _flight.OffsetBottom = 90;
			_flight.HorizontalAlignment = HorizontalAlignment.Center;
			// zone : voile violet et alerte quand on est dehors, minuteur sous la minimap
			_zoneVignette = new ColorRect { Color = new Color(0.45f, 0.1f, 0.8f, 0f), MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
			_zoneVignette.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
			root.AddChild(_zoneVignette);
			root.MoveChild(_zoneVignette, 0);
			_zoneWarn = MakeLabel(root, 28, new Color(0.85f, 0.55f, 1f));
			_zoneWarn.AnchorLeft = 0; _zoneWarn.AnchorRight = 1; _zoneWarn.AnchorTop = 0.2f; _zoneWarn.AnchorBottom = 0.2f; _zoneWarn.OffsetBottom = 70;
			_zoneWarn.HorizontalAlignment = HorizontalAlignment.Center;
			_zoneWarn.Visible = false;
			_zoneLabel = MakeLabel(root, 18, Colors.White);
			_zoneLabel.AnchorLeft = 1; _zoneLabel.AnchorRight = 1; _zoneLabel.OffsetLeft = -16 - Minimap.Size; _zoneLabel.OffsetRight = -16;
			_zoneLabel.OffsetTop = 16 + Minimap.Size + 4; _zoneLabel.OffsetBottom = 16 + Minimap.Size + 112;
			_zoneLabel.HorizontalAlignment = HorizontalAlignment.Right;
			_zoneLabel.GrowHorizontal = Control.GrowDirection.Begin;      // un texte plus large que la minimap déborde vers la gauche, jamais hors de l'écran
			// statistiques de la partie : vivants, éliminations, dégâts
			_stats = MakeLabel(root, 22, Colors.White);
			_stats.Visible = false;       // remplacé par la ligne d'icônes
			_statsStrip = new HudIconStrip { Position = new Vector2(16, 12), Visible = false };
			root.AddChild(_statsStrip);
			_zoneStrip = new HudIconStrip { Alignment = BoxContainer.AlignmentMode.End, Visible = false };
			root.AddChild(_zoneStrip);
			_zoneStrip.AnchorLeft = 1; _zoneStrip.AnchorRight = 1; _zoneStrip.OffsetLeft = -16 - Minimap.Size - 120; _zoneStrip.OffsetRight = -16;
			_zoneStrip.OffsetTop = 16 + Minimap.Size + 4; _zoneStrip.OffsetBottom = 16 + Minimap.Size + 26;
			// à terre : voile rouge, compte à rebours avant la mort, barre de réanimation
			_downVignette = new ColorRect { Color = new Color(0.7f, 0.02f, 0.02f, 0.22f), MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
			_downVignette.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
			root.AddChild(_downVignette);
			root.MoveChild(_downVignette, 0);
			_downText = MakeLabel(root, 30, new Color(1f, 0.45f, 0.4f));
			_downText.AnchorLeft = 0; _downText.AnchorRight = 1; _downText.AnchorTop = 0.3f; _downText.AnchorBottom = 0.3f; _downText.OffsetBottom = 90;
			_downText.HorizontalAlignment = HorizontalAlignment.Center;
			_downText.Visible = false;
			_reviveBar = new ProgressBar { MinValue = 0, MaxValue = 100, ShowPercentage = false, MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
			root.AddChild(_reviveBar);
			_reviveBar.AnchorLeft = 0.5f; _reviveBar.AnchorRight = 0.5f; _reviveBar.AnchorTop = 0.68f; _reviveBar.AnchorBottom = 0.68f;
			_reviveBar.OffsetLeft = -150; _reviveBar.OffsetRight = 150; _reviveBar.OffsetTop = 0; _reviveBar.OffsetBottom = 18;

			// écran de fin : victoire ou élimination, avec le bilan
			_endPanel = new Control { Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
			_endPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
			root.AddChild(_endPanel);
			_endPanel.AddChild(new ColorRect { Color = new Color(0, 0, 0, 0.72f), AnchorRight = 1, AnchorBottom = 1, MouseFilter = Control.MouseFilterEnum.Ignore });
			var endCenter = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
			endCenter.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
			_endPanel.AddChild(endCenter);
			var endBox = new VBoxContainer { CustomMinimumSize = new Vector2(520, 0) };
			endBox.AddThemeConstantOverride("separation", 14);
			endCenter.AddChild(endBox);
			_endTitle = new Label { HorizontalAlignment = HorizontalAlignment.Center };
			_endTitle.AddThemeFontSizeOverride("font_size", 54);
			endBox.AddChild(_endTitle);
			_endDetail = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };
			_endDetail.AddThemeFontSizeOverride("font_size", 24);
			endBox.AddChild(_endDetail);
			_leave = new Button { Text = I18n.T("Retour au menu"), CustomMinimumSize = new Vector2(0, 50) };
			_leave.Pressed += () => OnLeave?.Invoke();
			endBox.AddChild(_leave);

			_fullMap = new FullMap { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
			_fullMap.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
			_fullMap.OnPingClick = id => OnPingCancel?.Invoke(id);
			// légendes : capacités en bas de l'écran, teinte violette dans le vide (sous la grande carte)
			Abilities = new AbilityHud { Name = "Capacites" };
			Abilities.AttachTint(root);
			root.AddChild(Abilities);
			root.AddChild(_fullMap);

			_team = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
			root.AddChild(_team);
			_team.OffsetLeft = 14; _team.OffsetTop = 130;
			_team.AddThemeConstantOverride("separation", 6);
		}

		private static Label MakeLabel(Control parent, int size, Color color)
		{
			var l = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
			l.AddThemeFontSizeOverride("font_size", size);
			l.AddThemeColorOverride("font_color", color);
			l.AddThemeColorOverride("font_outline_color", Colors.Black);
			l.AddThemeConstantOverride("outline_size", 6);
			parent.AddChild(l);
			return l;
		}

		/// <summary>Met à jour la minimap : ma position, mon cap (radians, 0 = nord = -Z) et les joueurs vivants alentour.</summary>
		public void SetRadar(Vector3 me, float yaw, List<MapMark> marks) { _radar.Set(me, yaw, marks); if (_fullMap.Visible) _fullMap.Set(me, yaw, marks); }

		/// <summary>Image de la carte et étendue du monde qu'elle couvre (mètres).</summary>
		public void SetMap(Texture2D tex, float minX, float maxX, float minZ, float maxZ) { _radar.SetMap(tex, minX, maxX, minZ, maxZ); _fullMap.SetMap(tex, minX, maxX, minZ, maxZ); }

		/// <summary>Légende de la grande carte : symboles du dessin de <paramref name="map"/> (nom du fichier) et, en battle royale, avion et zone.</summary>
		public void SetLegend(string map, bool royale) => _fullMap.SetLegend(map, royale);

		/// <summary>Partie de tournoi : infos affichées sur l'écran de chargement et la salle d'attente (tournoi, étape, adversaires).</summary>
		public void SetTournamentInfo(List<string> lines) { _fullMap.Info = lines ?? new List<string>(); _fullMap.QueueRedraw(); }

		/// <summary>Véhicules (mode Contrôle) sur la minimap et la grande carte.</summary>
		public void SetVehicles(List<VehicleMark> vehicles) { _radar.SetVehicles(vehicles); if (_fullMap.Visible) _fullMap.SetVehicles(vehicles); }

		/// <summary>Trajectoire de l'avion (départ et arrivée, en mètres) sur la minimap et la grande carte.</summary>
		public void SetFlightPath(Vector3 from, Vector3 to, bool show) { _radar.SetFlight(from, to, show); _fullMap.SetFlight(from, to, show); }

		/// <summary>Écran de chargement : la carte en plein écran avec la trajectoire de l'avion, à la place d'un écran figé.</summary>
		/// <summary>Écran de chargement affiché : les autres interfaces (scores, annonces) restent cachées.</summary>
		public bool IsLoading => _loading;

		public void SetLoading(bool on, string text = "")
		{
			_loading = on;
			_fullMap.Loading = on;
			_fullMap.LoadingText = text;
			_fullMap.Visible = on || _fullMap.Visible;
			if (!on) _fullMap.Visible = false;
			_fullMap.QueueRedraw();
		}

		/// <summary>La zone : cercle sûr actuel, zone suivante (si annoncée) et texte du minuteur ; <paramref name="outside"/> : le joueur est hors de la zone.</summary>
		public void SetZone(bool show, float cx, float cz, float r, bool nextVisible, float nx, float nz, float nr, string timer, bool outside, string warning)
		{
			_radar.SetZone(show, cx, cz, r, nextVisible, nx, nz, nr);
			_fullMap.SetZone(show, cx, cz, r, nextVisible, nx, nz, nr);
			if (_zoneLabel.Text != timer) _zoneLabel.Text = timer;
			_zoneLabel.Visible = false;       // remplacé par la ligne d'icônes (SetZoneInfo)
			_zoneStrip.Visible = show;
			_zoneWarn.Visible = show && outside;
			if (_zoneWarn.Text != warning) _zoneWarn.Text = warning;
			_zoneVignette.Visible = show && outside;
			if (outside) _zoneVignette.Color = new Color(0.45f, 0.1f, 0.8f, 0.14f + 0.08f * Mathf.Sin(Time.GetTicksMsec() / 180f));
		}

		/// <summary>Vivants, éliminations et dégâts (partie battle royale).</summary>
		public void SetMatchStats(bool show, int playersAlive, int teamsAlive, int teamSize, int kills, int damage)
		{
			_statsStrip.Visible = show;
			if (!show) return;
			var white = Colors.White;
			if (teamSize > 1)
				_statsStrip.Set((HudIcon.Kind.Alive, playersAlive.ToString(), white), (HudIcon.Kind.Teams, teamsAlive.ToString(), white),
					(HudIcon.Kind.Kills, kills.ToString(), new Color(1f, 0.55f, 0.45f)), (HudIcon.Kind.Damage, damage.ToString(), new Color(1f, 0.85f, 0.4f)));
			else
				_statsStrip.Set((HudIcon.Kind.Alive, playersAlive.ToString(), white),
					(HudIcon.Kind.Kills, kills.ToString(), new Color(1f, 0.55f, 0.45f)), (HudIcon.Kind.Damage, damage.ToString(), new Color(1f, 0.85f, 0.4f)));
		}

		/// <summary>Zone en petit sous la mini-carte : numéro (et suivante), minuteur (avant ou pendant le rétrécissement), dégâts hors zone.</summary>
		public void SetZoneInfo(string stage, bool shrinking, string clock, string damage)
		{
			var purple = new Color(0.8f, 0.6f, 1f);
			_zoneStrip.Set((HudIcon.Kind.Zone, stage, new Color(0.55f, 0.8f, 1f)),
				(shrinking ? HudIcon.Kind.Shrinking : HudIcon.Kind.Waiting, clock, shrinking ? new Color(1f, 0.75f, 0.4f) : Colors.White),
				(HudIcon.Kind.ZoneDamage, damage, purple));
		}

		/// <summary>À terre : temps restant avant la mort, réanimation en cours (0-100) ; ou réanimation possible d'un coéquipier à portée.</summary>
		public void SetDowned(bool down, int secondsLeft, int revive, bool canRevive)
		{
			_downVignette.Visible = down;
			_downText.Visible = down;
			if (down) _downText.Text = revive > 0 ? I18n.T("Un coéquipier te relève…") : I18n.T("À TERRE — un coéquipier peut te relever") + "\n" + I18n.T("Il te reste {0} s", secondsLeft);
			_reviveBar.Visible = revive > 0;
			_reviveBar.Value = revive;
		}

		/// <summary>Écran de fin (victoire, élimination ou partie terminée) avec le bilan ; la souris est libérée pour le bouton.</summary>
		public void ShowEnd(bool show, string title = "", string detail = "", Color? color = null)
		{
			if (show == _endPanel.Visible && (!show || _endTitle.Text == title)) return;
			_endPanel.Visible = show;
			if (!show) return;
			_endTitle.Text = title;
			_endTitle.AddThemeColorOverride("font_color", color ?? Colors.White);
			_endDetail.Text = detail;
			Input.MouseMode = Input.MouseModeEnum.Visible;
		}

		/// <summary>Texte du largage (compte à rebours, consignes de chute).</summary>
		public void SetFlight(string text) { if (_flight.Text != text) _flight.Text = text; }

		public override void _UnhandledInput(InputEvent e)
		{
			if (_loading) return;
			if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.M })
			{
				_fullMap.Visible = !_fullMap.Visible;
				// carte ouverte : le curseur est libéré pour cliquer sur un ping (le retirer) ; à la fermeture on reprend la souris si elle était capturée
				_fullMap.MouseFilter = _fullMap.Visible ? Control.MouseFilterEnum.Stop : Control.MouseFilterEnum.Ignore;
				if (_fullMap.Visible) { _mapPrevMouse = Input.MouseMode; if (_mapPrevMouse == Input.MouseModeEnum.Captured) Input.MouseMode = Input.MouseModeEnum.Visible; }
				else if (_mapPrevMouse == Input.MouseModeEnum.Captured) Input.MouseMode = Input.MouseModeEnum.Captured;
				GetViewport().SetInputAsHandled();
			}
		}

		/// <summary>Indication contextuelle au centre de l'écran (ex. « E : prendre la tyrolienne »).</summary>
		public void SetHint(string text) { if (_hint.Text != text) _hint.Text = text; }
		/// <summary>Cartes de réanimation que je porte (vide : aucune).</summary>
		public void SetCarriedCards(string text) { if (_carriedCards.Text != text) _carriedCards.Text = text; }
		/// <summary>Cartes de réanimation de mes coéquipiers au sol, balises de réanimation et celles où quelqu'un réanime.</summary>
		public void SetRespawn(List<Vector3> cards, List<Vector3> beacons, List<bool> active) { _radar.SetRespawn(cards, beacons, active); _fullMap.SetRespawn(cards, beacons, active); }

		/// <summary>Message d'état : il s'efface tout seul après <paramref name="seconds"/> secondes (0 = reste affiché : connexion, erreur).</summary>
		public void SetStatus(string text, float seconds = 4f)
		{
			_status.Text = text;
			_statusUntil = seconds > 0f ? Time.GetTicksMsec() / 1000.0 + seconds : 0.0;
		}

		private double _statusUntil;

		/// <summary>Pings de l'équipe, dessinés sur la minimap et sur la grande carte.</summary>
		public void SetPings(List<PingMark> pings) { _radar.SetPings(pings); _fullMap.SetPings(pings); }

		/// <summary>Modes à scores : les scores et le bandeau d'annonce occupent le haut de l'écran, le message d'état passe plus bas.</summary>
		public void MoveStatusForMode()
		{
			_status.AnchorTop = 0.7f; _status.AnchorBottom = 0.7f; _status.OffsetTop = 0; _status.OffsetBottom = 24;
		}

		/// <summary>Grenade choisie et son nombre (vide : aucune grenade dans le sac).</summary>
		public void SetGrenade(string text) { if (_grenade.Text != text) _grenade.Text = text; }

		/// <summary>Marqueur de touche : de la couleur du bouclier touché (blanc sur la vie), rouge pour une élimination, plus gros quand le bouclier casse.</summary>
		private HoldRing _holdRing;

		/// <summary>Anneau de maintien autour du viseur (échange d'arme ou de bouclier) : 0 = caché ; couleur de l'objet visé.</summary>
		public void SetHoldProgress(float progress, Color tint)
		{
			_holdRing.Tint = tint;
			_holdRing.Progress = progress;
		}

		public void HitMarker(bool kill, Color color, bool shieldBreak = false)
		{
			_hit.Modulate = kill ? new Color(1f, 0.25f, 0.2f, 1f) : new Color(color.R, color.G, color.B, 1f);
			_hit.Scale = shieldBreak && !kill ? new Vector2(1.5f, 1.5f) : Vector2.One;
			_hit.PivotOffset = _hit.Size / 2f;
			_hitTime = kill ? 0.5 : shieldBreak ? 0.35 : 0.2;
		}

		/// <summary>Dégât reçu : flash rouge (la vie est touchée) ou bleu clair (le bouclier a tout absorbé).</summary>
		public void DamageFlash(bool shieldOnly = false) { _flashTime = 0.35; _flashColor = shieldOnly ? new Color(0.2f, 0.55f, 1f) : new Color(0.8f, 0.05f, 0.05f); }

		public void SetWalkerDisplay(bool mounted) => _vitals.Visible = !mounted;

		public void SetVitals(float health, float shield, int tier, byte usingId, float progress)
		{
			_vitals.Set(health, shield, tier, usingId, progress);
			_useBar.Set(usingId, progress);
		}

		private Control _root;

		/// <summary>Cache tout le HUD (mort) ; le message de mort reste.</summary>
		public void SetHudHidden(bool hidden) { if (_root != null && _root.Visible == hidden) _root.Visible = !hidden; }

		public void SetDead(bool dead) { _dead.Visible = dead; _dead.Text = I18n.T("ÉLIMINÉ — réapparition…"); }

		public void AddFeed(string text)
		{
			var l = MakeLabelIn(_feed, text);
			_feedItems.Add((l, Time.GetTicksMsec() / 1000.0 + 6.0));
			while (_feedItems.Count > 6) { _feedItems[0].label.QueueFree(); _feedItems.RemoveAt(0); }
		}

		private static Label MakeLabelIn(Container parent, string text)
		{
			var l = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Right, MouseFilter = Control.MouseFilterEnum.Ignore };
			l.AddThemeFontSizeOverride("font_size", 16);
			l.AddThemeColorOverride("font_outline_color", Colors.Black);
			l.AddThemeConstantOverride("outline_size", 5);
			parent.AddChild(l);
			return l;
		}

		/// <summary>
		/// Les équipiers, en permanence à gauche de l'écran : portrait, nom, barres de vie et de bouclier, et leur état (à terre, mort).
		/// Une carte par équipier ; elles sont reconstruites seulement quand la composition de l'équipe change.
		/// </summary>
		public void SetTeam(IList<MateView> mates)
		{
			string sig = string.Join("|", System.Linq.Enumerable.Select(mates, m => m.Id + ":" + (m.Appearance == null ? 0 : m.Appearance.Length)));
			if (sig != _teamSig)
			{
				_teamSig = sig;
				foreach (var c in _team.GetChildren()) { _team.RemoveChild(c); c.QueueFree(); }
				_cards.Clear();
				foreach (var m in mates) { var card = new MateCard(); _team.AddChild(card); _cards.Add(card); }
			}
			for (int i = 0; i < mates.Count && i < _cards.Count; i++) _cards[i].Set(mates[i]);
		}

		private string _teamSig = "";
		private readonly List<MateCard> _cards = new();

		public override void _Process(double delta)
		{
			// écran de fin affiché : la souris reste libre pour le bouton, même si la reprise du jeu (sortie du menu) vient de la capturer
			if (_endPanel.Visible && Input.MouseMode == Input.MouseModeEnum.Captured) Input.MouseMode = Input.MouseModeEnum.Visible;
			if (_statusUntil > 0.0 && Time.GetTicksMsec() / 1000.0 > _statusUntil) { _status.Text = ""; _statusUntil = 0.0; }
			if (_hitTime > 0)
			{
				_hitTime -= delta;
				_hit.Modulate = new Color(_hit.Modulate.R, _hit.Modulate.G, _hit.Modulate.B, Mathf.Clamp((float)(_hitTime / 0.2), 0f, 1f));
			}
			if (_flashTime > 0)
			{
				_flashTime -= delta;
				_flash.Color = new Color(_flashColor.R, _flashColor.G, _flashColor.B, Mathf.Clamp((float)(_flashTime / 0.35) * 0.35f, 0f, 0.35f));
			}
			double now = Time.GetTicksMsec() / 1000.0;
			for (int i = _feedItems.Count - 1; i >= 0; i--)
				if (now > _feedItems[i].until) { _feedItems[i].label.QueueFree(); _feedItems.RemoveAt(i); }
		}
	}

	/// <summary>Un point de la carte : joueur (équipier ou ennemi qui fait du bruit).</summary>
	public struct MapMark
	{
		public Vector3 Pos;
		public bool Friendly;
		public float Alpha;
		public string Name;
	}

	public struct VehicleMark
	{
		public Vector3 Pos;
		public float Yaw;
		public bool Hover, Friendly;
	}

	/// <summary>Dessin de la carte avec la conversion monde -> image (mètres vers pixels).</summary>
	public abstract partial class MapBase : Control
	{
		protected Texture2D Tex;
		protected float MinX, MaxX, MinZ, MaxZ;
		protected Vector3 Me;
		protected float Yaw;
		protected List<MapMark> Marks = new();

		public void SetMap(Texture2D tex, float minX, float maxX, float minZ, float maxZ) { Tex = tex; MinX = minX; MaxX = maxX; MinZ = minZ; MaxZ = maxZ; QueueRedraw(); }
		public void Set(Vector3 me, float yaw, List<MapMark> marks) { Me = me; Yaw = yaw; Marks = marks; QueueRedraw(); }
		protected List<PingMark> Pings = new();
		protected List<VehicleMark> Vehicles = new();
		public void SetVehicles(List<VehicleMark> v) { Vehicles = v; QueueRedraw(); }

		/// <summary>Un véhicule de mon équipe : triangle orienté (hover) ou carré (mécha).</summary>
		protected void DrawVehicle(Vector2 p, VehicleMark v, float size)
		{
			var col = v.Friendly ? new Color(0.35f, 0.6f, 1f) : new Color(1f, 0.38f, 0.32f);
			if (v.Hover)
			{
				var dir = new Vector2(-Mathf.Sin(v.Yaw), -Mathf.Cos(v.Yaw)); var perp = new Vector2(-dir.Y, dir.X);
				DrawColoredPolygon(new[] { p + dir * size * 1.5f, p - dir * size + perp * size * 1.1f, p - dir * size - perp * size * 1.1f }, new Color(0, 0, 0, 0.85f));
				DrawColoredPolygon(new[] { p + dir * size * 1.1f, p - dir * size * 0.7f + perp * size * 0.8f, p - dir * size * 0.7f - perp * size * 0.8f }, col);
			}
			else
			{
				DrawRect(new Rect2(p - Vector2.One * (size + 2f), Vector2.One * (size + 2f) * 2f), new Color(0, 0, 0, 0.85f));
				DrawRect(new Rect2(p - Vector2.One * size, Vector2.One * size * 2f), col);
			}
		}

		public void SetPings(List<PingMark> pings) { Pings = pings; QueueRedraw(); }

		protected List<Vector3> Cards = new(), BeaconsAt = new();
		protected List<bool> BeaconsActive = new();
		public void SetRespawn(List<Vector3> cards, List<Vector3> beacons, List<bool> active) { Cards = cards; BeaconsAt = beacons; BeaconsActive = active; QueueRedraw(); }

		/// <summary>Balise de réanimation : petite antenne cyan ; elle clignote quand quelqu'un s'en sert.</summary>
		protected void DrawBeacon(Vector2 p, bool active, float size)
		{
			float t = (float)(Time.GetTicksMsec() / 1000.0);
			float a = active ? 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(t * 8f)) : 0.9f;
			var col = new Color(0.3f, 0.95f, 1f, a);
			DrawColoredPolygon(new[] { p + new Vector2(0, -size * 1.4f), p + new Vector2(size, size), p + new Vector2(-size, size) }, new Color(0, 0, 0, 0.8f));
			DrawColoredPolygon(new[] { p + new Vector2(0, -size * 1.05f), p + new Vector2(size * 0.7f, size * 0.75f), p + new Vector2(-size * 0.7f, size * 0.75f) }, col);
			if (active) DrawArc(p, size * (1.8f + 0.6f * Mathf.Abs(Mathf.Sin(t * 4f))), 0, Mathf.Tau, 24, col, 2f, true);
		}

		/// <summary>Carte de réanimation d'un coéquipier au sol : petit rectangle blanc bordé de bleu.</summary>
		protected void DrawCard(Vector2 p, float size)
		{
			var r = new Rect2(p - new Vector2(size * 0.7f, size), new Vector2(size * 1.4f, size * 2f));
			DrawRect(r.Grow(2f), new Color(0, 0, 0, 0.85f));
			DrawRect(r, new Color(0.35f, 0.78f, 1f));
			DrawRect(r.Grow(-size * 0.35f), Colors.White);
		}

		/// <summary>Un losange de ping (pulsation douce) en <paramref name="p"/>, de la couleur de son type.</summary>
		protected void DrawPing(Vector2 p, PingMark m, float size)
		{
			var col = PingView.ColorOf(m.Type, m.Tier) with { A = m.Alpha };
			float t = (float)(Time.GetTicksMsec() / 1000.0);
			if (m.Icon != null)
			{
				// ping d'objet : son image au-dessus du losange, sur un fond sombre bordé de la couleur de son niveau
				float s = size * 3.2f;
				var box = new Rect2(p + new Vector2(-s / 2f, -size * 1.6f - s - 4f), new Vector2(s, s));
				DrawRect(box.Grow(2f), new Color(0, 0, 0, 0.7f * m.Alpha));
				DrawTextureRect(m.Icon, box, false, new Color(1, 1, 1, m.Alpha));
				DrawRect(box.Grow(2f), col, false, 1.5f);
			}
			DrawArc(p, size * (1.5f + 0.5f * Mathf.Abs(Mathf.Sin(t * 3f))), 0, Mathf.Tau, 24, col with { A = m.Alpha * 0.55f }, 2f, true);
			var d = new[] { p + new Vector2(0, -size), p + new Vector2(size * 0.75f, 0), p + new Vector2(0, size), p + new Vector2(-size * 0.75f, 0) };
			DrawColoredPolygon(new[] { d[0] + (d[0] - p) * 0.25f, d[1] + (d[1] - p) * 0.25f, d[2] + (d[2] - p) * 0.25f, d[3] + (d[3] - p) * 0.25f }, new Color(0, 0, 0, 0.8f * m.Alpha));
			DrawColoredPolygon(d, col);
		}

		protected float ZCx, ZCz, ZR, ZNx, ZNz, ZNr;
		protected bool ZShow, ZNextVisible;
		public void SetZone(bool show, float cx, float cz, float r, bool nextVisible, float nx, float nz, float nr)
		{ ZShow = show; ZCx = cx; ZCz = cz; ZR = r; ZNextVisible = nextVisible; ZNx = nx; ZNz = nz; ZNr = nr; QueueRedraw(); }

		/// <summary>La zone : tout ce qui est hors du cercle sûr est teinté de violet, le cercle sûr est bleu, la zone suivante (annoncée) est blanche.</summary>
		protected void DrawZone(System.Func<float, float, Vector2> w2p, float pxPerMeter)
		{
			if (!ZShow) return;
			var c = w2p(ZCx, ZCz); float r = ZR * pxPerMeter;
			const float Big = 6000f;
			if (r > 0.5f) DrawArc(c, r + Big * 0.5f, 0f, Mathf.Tau, 160, new Color(0.45f, 0.1f, 0.8f, 0.28f), Big, false);
			else DrawRect(new Rect2(c - new Vector2(Big, Big) * 0.5f, new Vector2(Big, Big)), new Color(0.45f, 0.1f, 0.8f, 0.28f));
			if (r > 0.5f) DrawArc(c, r, 0f, Mathf.Tau, 128, new Color(0.25f, 0.6f, 1f, 0.95f), 3f, true);
			if (ZNextVisible && ZNr > 0.5f / pxPerMeter) DrawArc(w2p(ZNx, ZNz), ZNr * pxPerMeter, 0f, Mathf.Tau, 128, new Color(1f, 1f, 1f, 0.95f), 2.5f, true);

			// hors de la zone à rejoindre (la suivante si elle est annoncée, sinon l'actuelle) : un trait du joueur vers le point le plus proche
			// de son bord, de la couleur de son cercle (blanc : zone suivante, bleu : zone actuelle)
			bool toNext = ZNextVisible;
			float tx = toNext ? ZNx : ZCx, tz = toNext ? ZNz : ZCz, tr = toNext ? ZNr : ZR;
			var away = new Vector2(Me.X - tx, Me.Z - tz);
			float dist = away.Length();
			if (dist > tr + 0.5f)
			{
				var edge = dist > 0.001f ? new Vector2(tx, tz) + away / dist * tr : new Vector2(tx, tz);
				var from = w2p(Me.X, Me.Z); var to = w2p(edge.X, edge.Y);
				var color = toNext ? new Color(1f, 1f, 1f, 0.95f) : new Color(0.25f, 0.6f, 1f, 0.95f);
				DrawLine(from, to, new Color(0f, 0f, 0f, 0.6f), 4.5f, true);
				DrawLine(from, to, color, 2.5f, true);
				DrawCircle(to, 4f, new Color(0f, 0f, 0f, 0.6f));
				DrawCircle(to, 3f, color);
			}
		}

		protected Vector3 FlightFrom, FlightTo;
		protected bool ShowFlight;
		public void SetFlight(Vector3 from, Vector3 to, bool show) { FlightFrom = from; FlightTo = to; ShowFlight = show; QueueRedraw(); }

		/// <summary>Trajectoire de l'avion : trait pointillé jaune avec des flèches dans le sens du vol. <paramref name="w2p"/> convertit un point du monde en pixels.</summary>
		protected void DrawFlight(System.Func<Vector3, Vector2> w2p, float width, float dash)
		{
			if (!ShowFlight) return;
			var a = w2p(FlightFrom); var b = w2p(FlightTo);
			var d = b - a; float len = d.Length();
			if (len < 1f) return;
			var u = d / len; var n = new Vector2(-u.Y, u.X);
			var col = new Color(1f, 0.9f, 0.3f, 0.95f);
			for (float t = 0; t < len; t += dash * 2f)
				DrawLine(a + u * t, a + u * Mathf.Min(t + dash, len), col, width, true);
			for (float t = dash * 6f; t < len - dash * 3f; t += dash * 12f)
			{
				var c = a + u * t;
				DrawColoredPolygon(new[] { c + u * dash * 1.6f, c - u * dash * 0.6f + n * dash, c - u * dash * 0.6f - n * dash }, col);
			}
		}
	}

	/// <summary>Ce que le HUD montre d'un équipier.</summary>
	public struct MateView
	{
		public ushort Id;
		public string Name;
		public int Health, Shield;
		public float ShieldMax;
		public bool Downed, Dead, Bot;
		public byte[] Appearance;
		/// <summary>Légende jouée (0 = personnage habituel) : son portrait remplace celui de l'apparence.</summary>
		public byte Legend;
	}

	/// <summary>Carte d'un équipier : portrait, nom, barre de vie (rouge si à terre), barre de bouclier, état.</summary>
	public partial class MateCard : PanelContainer
	{
		private const float BarW = 120f;
		private TextureRect _portrait;
		private Label _name, _state;
		private ColorRect _health, _shield, _shieldBack;
		private byte[] _look;
		private byte _lookLegend = 255;

		public MateCard()
		{
			MouseFilter = MouseFilterEnum.Ignore;
			AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0.03f, 0.04f, 0.07f, 0.55f), CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6, ContentMarginLeft = 4, ContentMarginRight = 8, ContentMarginTop = 4, ContentMarginBottom = 4 });
			var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
			row.AddThemeConstantOverride("separation", 8);
			AddChild(row);
			_portrait = new TextureRect { CustomMinimumSize = new Vector2(52, 52), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, MouseFilter = MouseFilterEnum.Ignore };
			row.AddChild(_portrait);
			var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
			col.AddThemeConstantOverride("separation", 3);
			row.AddChild(col);
			var top = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
			_name = new Label { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(BarW - 40, 0), ClipText = true };
			_name.AddThemeFontSizeOverride("font_size", 15);
			_name.AddThemeColorOverride("font_outline_color", Colors.Black); _name.AddThemeConstantOverride("outline_size", 4);
			_state = new Label { MouseFilter = MouseFilterEnum.Ignore };
			_state.AddThemeFontSizeOverride("font_size", 13);
			_state.AddThemeColorOverride("font_outline_color", Colors.Black); _state.AddThemeConstantOverride("outline_size", 4);
			top.AddChild(_name); top.AddChild(_state);
			col.AddChild(top);
			col.AddChild(Bar(new Color(0.15f, 0.15f, 0.15f, 0.8f), new Color(0.35f, 0.9f, 0.4f), 7, out _health, out _));
			col.AddChild(Bar(new Color(0.15f, 0.15f, 0.15f, 0.8f), new Color(0.45f, 0.75f, 1f), 5, out _shield, out _shieldBack));
		}

		private static Control Bar(Color back, Color fill, float h, out ColorRect front, out ColorRect bg)
		{
			var holder = new Control { CustomMinimumSize = new Vector2(BarW, h), MouseFilter = MouseFilterEnum.Ignore };
			bg = new ColorRect { Color = back, Size = new Vector2(BarW, h), MouseFilter = MouseFilterEnum.Ignore };
			front = new ColorRect { Color = fill, Size = new Vector2(BarW, h), MouseFilter = MouseFilterEnum.Ignore };
			holder.AddChild(bg); holder.AddChild(front);
			return holder;
		}

		public void Set(in MateView m)
		{
			_name.Text = m.Name;
			if ((m.Appearance != null || m.Legend != 0) && (m.Legend != _lookLegend || _look == null || m.Appearance != null && !System.Linq.Enumerable.SequenceEqual(_look, m.Appearance)))
			{
				_look = m.Appearance ?? System.Array.Empty<byte>();
				_lookLegend = m.Legend;
				_portrait.Texture = TeamPortraits.Get(m.Appearance, m.Legend);
			}
			float hp = m.Dead ? 0f : Mathf.Clamp(m.Health / 100f, 0f, 1f);
			_health.Size = new Vector2(BarW * hp, _health.Size.Y);
			// à terre : la barre devient rouge et se vide (le temps qu'il reste avant la mort)
			_health.Color = m.Downed ? new Color(0.95f, 0.3f, 0.2f) : new Color(0.35f, 0.9f, 0.4f);
			bool hasShield = m.ShieldMax > 0.5f && !m.Dead && !m.Downed;
			_shieldBack.Visible = _shield.Visible = hasShield;
			if (hasShield) _shield.Size = new Vector2(BarW * Mathf.Clamp(m.Shield / m.ShieldMax, 0f, 1f), _shield.Size.Y);
			_state.Text = m.Dead ? I18n.T("MORT") : m.Downed ? I18n.T("À TERRE") : "";
			_state.Modulate = m.Dead ? new Color(0.7f, 0.7f, 0.7f) : new Color(1f, 0.55f, 0.2f);
			_portrait.Modulate = m.Dead ? new Color(0.35f, 0.35f, 0.35f, 0.8f) : m.Downed ? new Color(1f, 0.6f, 0.5f) : Colors.White;
			_name.Modulate = m.Dead ? new Color(0.6f, 0.6f, 0.6f) : new Color(0.55f, 0.85f, 1f);
		}
	}

	/// <summary>Minimap carrée en haut à droite : le dessin de la carte autour du joueur (nord en haut). Équipiers en bleu, ennemis bruyants en rouge.</summary>
	public partial class Minimap : MapBase
	{
		public const float Size = 210f;
		private const float HalfRange = 105f;        // mètres visibles de chaque côté

		public override void _Ready() { ClipContents = true; }

		public override void _Draw()
		{
			var c = new Vector2(Size, Size) * 0.5f;
			DrawRect(new Rect2(0, 0, Size, Size), new Color(0.04f, 0.06f, 0.08f, 0.9f));
			float k = Size * 0.5f / HalfRange;                       // pixels par mètre
			if (Tex != null)
			{
				DrawSetTransform(c, 0f, new Vector2(k, k));           // le monde en mètres, nord en haut (les noms restent lisibles)
				DrawTextureRect(Tex, new Rect2(MinX - Me.X, MinZ - Me.Z, MaxX - MinX, MaxZ - MinZ), false);
				DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
			}
			DrawZone((x, z) => c + new Vector2(x - Me.X, z - Me.Z) * k, k);
			DrawFlight(w => c + new Vector2(w.X - Me.X, w.Z - Me.Z) * k, 2.5f, 8f);
			foreach (var v in Vehicles)
			{
				var p = new Vector2(v.Pos.X - Me.X, v.Pos.Z - Me.Z) * k;
				if (Mathf.Abs(p.X) < Size * 0.5f - 6f && Mathf.Abs(p.Y) < Size * 0.5f - 6f) DrawVehicle(c + p, v, 5f);
			}
			foreach (var m in Marks)
			{
				var rel = m.Pos - Me;
				var p = new Vector2(rel.X, rel.Z) * k;
				var half = Size * 0.5f - 6f;
				if (Mathf.Abs(p.X) > half || Mathf.Abs(p.Y) > half)   // hors cadre : collé au bord
					p = p * (half / Mathf.Max(Mathf.Abs(p.X), Mathf.Abs(p.Y)));
				var col = m.Friendly ? new Color(0.35f, 0.78f, 1f, m.Alpha) : new Color(1f, 0.22f, 0.18f, m.Alpha);
				DrawCircle(c + p, 6.5f, new Color(0, 0, 0, 0.75f * m.Alpha));
				DrawCircle(c + p, 4.8f, col);
				if (!m.Friendly) DrawArc(c + p, 9f + (1f - m.Alpha) * 6f, 0, Mathf.Tau, 20, new Color(1f, 0.3f, 0.2f, m.Alpha * 0.6f), 1.5f, true);
			}
			for (int i = 0; i < BeaconsAt.Count; i++)
			{
				var p = new Vector2(BeaconsAt[i].X - Me.X, BeaconsAt[i].Z - Me.Z) * k;
				if (Mathf.Abs(p.X) < Size * 0.5f - 6f && Mathf.Abs(p.Y) < Size * 0.5f - 6f) DrawBeacon(c + p, i < BeaconsActive.Count && BeaconsActive[i], 5f);
			}
			foreach (var cd in Cards)
			{
				var p = new Vector2(cd.X - Me.X, cd.Z - Me.Z) * k;
				var half = Size * 0.5f - 8f;
				if (Mathf.Abs(p.X) > half || Mathf.Abs(p.Y) > half) p = p * (half / Mathf.Max(Mathf.Abs(p.X), Mathf.Abs(p.Y)));      // hors cadre : collé au bord
				DrawCard(c + p, 5f);
			}
			foreach (var pg in Pings)
			{
				var rel = pg.Pos - Me;
				var p = new Vector2(rel.X, rel.Z) * k;
				var half = Size * 0.5f - 9f;
				if (Mathf.Abs(p.X) > half || Mathf.Abs(p.Y) > half) p = p * (half / Mathf.Max(Mathf.Abs(p.X), Mathf.Abs(p.Y)));      // hors cadre : collé au bord
				DrawPing(c + p, pg, 7.5f);
			}
			// moi : flèche blanche au centre, tournée comme mon regard, avec un cône de vision
			var dir = new Vector2(-Mathf.Sin(Yaw), -Mathf.Cos(Yaw));
			var perp = new Vector2(-dir.Y, dir.X);
			DrawColoredPolygon(new[] { c, c + (dir * 1.0f + perp * 0.62f) * 62f, c + (dir * 1.0f - perp * 0.62f) * 62f }, new Color(1, 1, 1, 0.16f));
			DrawColoredPolygon(new[] { c + dir * 10f, c - dir * 7f + perp * 7f, c - dir * 2.5f, c - dir * 7f - perp * 7f }, new Color(0, 0, 0, 0.85f));
			DrawColoredPolygon(new[] { c + dir * 8f, c - dir * 5.5f + perp * 5.5f, c - dir * 2f, c - dir * 5.5f - perp * 5.5f }, Colors.White);
			DrawRect(new Rect2(0, 0, Size, Size), new Color(1, 1, 1, 0.85f), false, 2.5f);
			DrawString(ThemeDB.FallbackFont, new Vector2(Size / 2f - 4f, 15f), "N", HorizontalAlignment.Left, -1, 13, new Color(1, 1, 1, 0.9f));
		}
	}

	/// <summary>Grande carte (touche M) : toute la carte, ma position et celle de mes équipiers.</summary>
	public partial class FullMap : MapBase
	{
		public bool Loading;
		public string LoadingText = "";
		public System.Action<ushort> OnPingClick;
		private Vector2 _origin;
		private float _side;
		private List<LegendEntry> _legend = new(), _common = new();
		private string _legendMap;
		private bool _legendRoyale;

		public void SetLegend(string map, bool royale)
		{
			if (map == _legendMap && royale == _legendRoyale && _common.Count > 0) return;
			_legendMap = map; _legendRoyale = royale;
			_legend = MapLegend.For(map);
			_common = MapLegend.Common(royale);
			QueueRedraw();
		}

		public override void _GuiInput(InputEvent e)
		{
			if (Loading || e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } mb || _side <= 0f) return;
			float best = 22f; ushort who = 0; bool found = false;
			foreach (var pg in Pings)
			{
				var pp = _origin + new Vector2((pg.Pos.X - MinX) / (MaxX - MinX), (pg.Pos.Z - MinZ) / (MaxZ - MinZ)) * _side;
				float d = pp.DistanceTo(mb.Position);
				if (d < best) { best = d; who = pg.Owner; found = true; }
			}
			if (found) { OnPingClick?.Invoke(who); AcceptEvent(); }
		}

		public override void _Draw()
		{
			var vp = Size;
			DrawRect(new Rect2(Vector2.Zero, vp), new Color(0.02f, 0.03f, 0.05f, Loading ? 1f : 0.82f));
			// écran d'attente : la ligne sous la carte (joueurs, départ dans…) doit rester dans l'écran
			float reserve = Loading && !string.IsNullOrEmpty(LoadingText) ? 64f : 0f;
			float side = Mathf.Min(vp.X, vp.Y - reserve) * 0.88f;
			var origin = new Vector2((vp.X - side) / 2f, (vp.Y - reserve - side) / 2f + 10f);
			_origin = origin; _side = side;
			if (Tex != null) DrawTextureRect(Tex, new Rect2(origin, new Vector2(side, side)), false);
			DrawRect(new Rect2(origin, new Vector2(side, side)), new Color(1, 1, 1, 0.9f), false, 3f);
			Vector2 ToMap(Vector3 w) => origin + new Vector2((w.X - MinX) / (MaxX - MinX), (w.Z - MinZ) / (MaxZ - MinZ)) * side;

			DrawZone((x, z) => ToMap(new Vector3(x, 0, z)), side / (MaxX - MinX));
			DrawFlight(ToMap, 4f, 14f);
			foreach (var v in Vehicles) DrawVehicle(ToMap(v.Pos), v, 8f);
			foreach (var m in Marks)
			{
				if (!m.Friendly) continue;
				var p = ToMap(m.Pos);
				DrawCircle(p, 9f, new Color(0, 0, 0, 0.8f));
				DrawCircle(p, 7f, new Color(0.35f, 0.78f, 1f));
				if (!string.IsNullOrEmpty(m.Name))
					DrawString(ThemeDB.FallbackFont, p + new Vector2(11, 5), m.Name, HorizontalAlignment.Left, -1, 15, new Color(0.7f, 0.9f, 1f));
			}
			for (int i = 0; i < BeaconsAt.Count; i++) DrawBeacon(ToMap(BeaconsAt[i]), i < BeaconsActive.Count && BeaconsActive[i], 8f);
			foreach (var cd in Cards) DrawCard(ToMap(cd), 8f);
			foreach (var pg in Pings)
			{
				var pp = ToMap(pg.Pos);
				DrawPing(pp, pg, 11f);
				if (!string.IsNullOrEmpty(pg.Label))
					DrawString(ThemeDB.FallbackFont, pp + new Vector2(16, 5), pg.Label, HorizontalAlignment.Left, -1, 16, PingView.ColorOf(pg.Type, pg.Tier) with { A = pg.Alpha });
			}
			// moi : flèche orientée comme mon regard (0 = nord = -Z)
			var me = ToMap(Me);
			var dir = new Vector2(-Mathf.Sin(Yaw), -Mathf.Cos(Yaw));
			var perp = new Vector2(-dir.Y, dir.X);
			DrawColoredPolygon(new[] { me + dir * 15, me - dir * 9 + perp * 9, me - dir * 3, me - dir * 9 - perp * 9 }, new Color(0, 0, 0, 0.85f));
			DrawColoredPolygon(new[] { me + dir * 12, me - dir * 7 + perp * 7, me - dir * 2.5f, me - dir * 7 - perp * 7 }, new Color(1f, 0.92f, 0.3f));
			string title = Loading ? (ShowFlight ? I18n.T("CHARGEMENT  —  trajectoire de l'avion en jaune, vous êtes dessus") : I18n.T("CHARGEMENT  —  la carte de la partie")) : I18n.T("CARTE   (M pour fermer)");
			DrawString(ThemeDB.FallbackFont, new Vector2(origin.X, origin.Y - 8), title, HorizontalAlignment.Left, -1, 17, Colors.White);
			if (Loading && !string.IsNullOrEmpty(LoadingText))
				DrawString(ThemeDB.FallbackFont, new Vector2(origin.X, origin.Y + side + 30), LoadingText, HorizontalAlignment.Left, side, 18, new Color(1f, 0.93f, 0.55f));
			DrawLegend(origin, side, vp);
		}

		/// <summary>Partie de tournoi : le tournoi, l'étape, l'adversaire ou les adversaires (première ligne : le titre).</summary>
		public List<string> Info = new();

		/// <summary>Cadre des infos du tournoi (lignes coupées à la largeur) ; retourne sa hauteur.</summary>
		private float DrawInfo(Vector2 pos, float w, int fs, bool outside)
		{
			var font = ThemeDB.FallbackFont;
			float row = fs + 8f, textW = w - 20f;
			var lines = new List<(string text, bool head)>();
			for (int i = 0; i < Info.Count; i++)
			{
				string current = "";
				foreach (var word in (Info[i] ?? "").Split(' '))
				{
					string next = current.Length == 0 ? word : current + " " + word;
					if (current.Length > 0 && font.GetStringSize(next, HorizontalAlignment.Left, -1, fs).X > textW) { lines.Add((current, i == 0)); current = word; }
					else current = next;
				}
				if (current.Length > 0) lines.Add((current, i == 0));
			}
			float h = (lines.Count + 1) * row + 12f;
			DrawRect(new Rect2(pos, new Vector2(w, h)), new Color(0.02f, 0.03f, 0.05f, outside ? 0.7f : 0.85f));
			DrawRect(new Rect2(pos, new Vector2(w, h)), new Color(1f, 0.85f, 0.35f, 0.6f), false, 1.5f);
			float y = pos.Y + 6f;
			DrawString(font, new Vector2(pos.X + 10f, y + fs), I18n.T("TOURNOI"), HorizontalAlignment.Left, textW, fs + 1, new Color(1f, 0.93f, 0.55f));
			y += row;
			foreach (var (text, head) in lines)
			{
				DrawString(font, new Vector2(pos.X + 10f, y + fs), text, HorizontalAlignment.Left, textW, fs, head ? new Color(0.55f, 0.85f, 1f) : Colors.White);
				y += row;
			}
			return h;
		}

		/// <summary>Légende à droite de la carte (ou par-dessus son coin haut droit si l'écran est trop étroit).</summary>
		private void DrawLegend(Vector2 origin, float side, Vector2 vp)
		{
			if (_legend.Count + _common.Count == 0) return;
			var font = ThemeDB.FallbackFont;
			float room = vp.X - (origin.X + side) - 24f;
			bool outside = room >= 220f;
			int fs = outside && room >= 300f ? 16 : 13;
			float row = fs + 10f, sym = fs + 4f;
			float w = outside ? Mathf.Min(room, 440f) : Mathf.Min(300f, side * 0.45f);
			float h = (_legend.Count + _common.Count + 1 + (_legend.Count > 0 ? 0.35f : 0f)) * row + 16f;
			var pos = outside ? new Vector2(origin.X + side + 16f, origin.Y) : new Vector2(origin.X + side - w - 8f, origin.Y + 8f);
			if (Loading && Info.Count > 0) pos.Y += DrawInfo(pos, w, fs, outside) + 10f;      // partie de tournoi : où on en est et contre qui, au-dessus de la légende
			DrawRect(new Rect2(pos, new Vector2(w, h)), new Color(0.02f, 0.03f, 0.05f, outside ? 0.7f : 0.85f));
			DrawRect(new Rect2(pos, new Vector2(w, h)), new Color(1, 1, 1, 0.35f), false, 1.5f);
			float y = pos.Y + 8f;
			float textW = w - sym - 26f;
			DrawString(font, new Vector2(pos.X + 10f, y + fs), I18n.T("LÉGENDE"), HorizontalAlignment.Left, w - 20f, fs + 1, new Color(1f, 0.93f, 0.55f));
			y += row;
			void Line(LegendEntry e)
			{
				DrawSymbol(e, new Vector2(pos.X + 10f + sym / 2f, y + row / 2f - 1f), sym);
				int f = fs;      // texte trop long (selon la langue) : police réduite plutôt que coupé
				while (f > 10 && font.GetStringSize(e.Text, HorizontalAlignment.Left, -1, f).X > textW) f--;
				DrawString(font, new Vector2(pos.X + 18f + sym, y + fs), e.Text, HorizontalAlignment.Left, -1, f, Colors.White);
				y += row;
			}
			foreach (var e in _legend) Line(e);
			if (_legend.Count > 0) y += row * 0.35f;
			foreach (var e in _common) Line(e);
		}

		private void DrawSymbol(LegendEntry e, Vector2 c, float s)
		{
			float r = s * 0.42f;
			var black = new Color(0, 0, 0, 0.8f);
			bool two = e.Color2 != e.Color;
			switch (e.Kind)
			{
				case LegendEntry.Shape.Disc:
					if (two) { DrawCircle(c - new Vector2(r * 0.6f, 0), r * 0.75f, e.Color); DrawCircle(c + new Vector2(r * 0.6f, 0), r * 0.75f, e.Color2); }
					else { DrawCircle(c, r + 1.5f, black); DrawCircle(c, r, e.Color); }
					break;
				case LegendEntry.Shape.Ring:
					if (two)
					{
						foreach (var (o, col) in new[] { (-r * 0.6f, e.Color), (r * 0.6f, e.Color2) })
						{
							DrawCircle(c + new Vector2(o, 0), r * 0.7f, col);
							DrawArc(c + new Vector2(o, 0), r * 0.7f, 0, Mathf.Tau, 16, Colors.White, 1.5f, true);
						}
					}
					else DrawArc(c, r, 0, Mathf.Tau, 24, e.Color, 3f, true);
					break;
				case LegendEntry.Shape.Square:
				{
					float q = e.Glyph == "big" ? r : r * 0.7f;
					if (two)
					{
						DrawRect(new Rect2(c + new Vector2(-r - q * 0.2f, -q * 0.8f), new Vector2(q * 1.6f, q * 1.6f)), e.Color);
						DrawRect(new Rect2(c + new Vector2(r * 0.15f, -q * 0.8f), new Vector2(q * 1.6f, q * 1.6f)), e.Color2);
					}
					else
					{
						DrawRect(new Rect2(c - Vector2.One * (q + 1.5f), Vector2.One * (q + 1.5f) * 2f), black);
						DrawRect(new Rect2(c - Vector2.One * q, Vector2.One * q * 2f), e.Color);
					}
					break;
				}
				case LegendEntry.Shape.Frame:
					DrawRect(new Rect2(c - Vector2.One * r, Vector2.One * r * 2f), e.Color, false, 3f);
					break;
				case LegendEntry.Shape.Area:
				case LegendEntry.Shape.Stairs:
				{
					var box = new Rect2(c - new Vector2(r * 1.1f, r * 0.8f), new Vector2(r * 2.2f, r * 1.6f));
					DrawRect(box, e.Color);
					if (e.Kind == LegendEntry.Shape.Stairs)
						for (int i = 1; i < 5; i++) { float x = box.Position.X + box.Size.X * i / 5f; DrawLine(new Vector2(x, box.Position.Y), new Vector2(x, box.End.Y), new Color(0.35f, 0.35f, 0.4f), 1f); }
					DrawRect(box, new Color(1, 1, 1, 0.4f), false, 1f);
					break;
				}
				case LegendEntry.Shape.Line:
					DrawLine(c - new Vector2(r * 1.2f, 0), c + new Vector2(r * 1.2f, 0), e.Color, 3.5f, true);
					break;
				case LegendEntry.Shape.Dashed:
					for (float x = -r * 1.2f; x < r * 1.2f; x += r * 0.7f) DrawLine(c + new Vector2(x, 0), c + new Vector2(Mathf.Min(x + r * 0.4f, r * 1.2f), 0), e.Color, 3.5f, true);
					break;
				case LegendEntry.Shape.Arrow:
				{
					var d = new Vector2(0, -1); var p = new Vector2(1, 0); float k = r * 0.95f;
					DrawColoredPolygon(new[] { c + d * k, c - d * k * 0.75f + p * k * 0.75f, c - d * k * 0.25f, c - d * k * 0.75f - p * k * 0.75f }, e.Color);
					break;
				}
				case LegendEntry.Shape.Diamond:
					DrawColoredPolygon(new[] { c + new Vector2(0, -r), c + new Vector2(r * 0.75f, 0), c + new Vector2(0, r), c + new Vector2(-r * 0.75f, 0) }, e.Color);
					break;
				case LegendEntry.Shape.Triangle:
					foreach (var (o, col) in two ? new[] { (-r * 0.6f, e.Color), (r * 0.6f, e.Color2) } : new[] { (0f, e.Color) })
					{
						var a = c + new Vector2(o, 0);
						DrawColoredPolygon(new[] { a + new Vector2(0, -r * 0.8f), a + new Vector2(r * 0.55f, r * 0.6f), a + new Vector2(-r * 0.55f, r * 0.6f) }, col);
					}
					break;
				case LegendEntry.Shape.Letter:
				{
					var box = new Rect2(c - Vector2.One * r, Vector2.One * r * 2f);
					DrawRect(box, new Color(0.08f, 0.09f, 0.12f));
					DrawRect(box, e.Color, false, 2f);
					var f = ThemeDB.FallbackFont; int fs = Mathf.RoundToInt(r * 1.5f);
					string g = e.Glyph ?? "";
					float tw = f.GetStringSize(g, HorizontalAlignment.Left, -1, fs).X;
					DrawString(f, new Vector2(c.X - tw / 2f, c.Y + fs * 0.36f), g, HorizontalAlignment.Left, -1, fs, Colors.White);
					break;
				}
			}
		}

	}
}

