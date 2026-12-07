using System.Linq;
using Godot;
using OpenEsport.Core;

namespace Openesport.Online
{
	/// <summary>
	/// Sons générés (<see cref="SoundBank"/>) branchés sur la partie : chaque événement appelle son identifiant. Tant que le fichier
	/// n'est pas dans le jeu, l'ancien son (ou le silence) reste en place : les sons arrivent un à un sans toucher au code.
	/// </summary>
	public partial class OnlineGame
	{
		private Node _lowHealthLoop, _phaseLoop, _riftPoseLoop, _grappleLoop, _grappleFlyLoop;
		private bool _sndRiftFar, _sndDoor;
		private bool _sndTransit;
		private Node _transitLoop;
		private bool _sndReloading, _sndAiming, _sndPhase, _sndRift, _sndUltAiming;
		private string _sndHeld;
		private byte _sndUsing, _sndTacCharges = 255, _sndCountdown;
		private float _sndUseProgress, _sndUlt = -1f;
		private Stance _sndStance;
		private GrapplePhase _sndGrapple;
		private MatchPhase _sndPhaseMatch = MatchPhase.Lobby;
		private bool _sndChampion;

		/// <summary>Nom du son d'une arme (« tir_&lt;nom&gt; », « recharge_&lt;nom&gt; »), ou null si elle n'en a pas.</summary>
		private static string WeaponSoundKey(byte weapon) => weapon switch
		{
			ItemIds.C19 => "c19",
			ItemIds.P2020 => "p2020",
			ItemIds.Smg45 => "smg45",
			ItemIds.Ak => "ak",
			ItemIds.Lmg63 => "lmg63",
			ItemIds.Sawnoff => "canon_scie",
			ItemIds.Sniper => "sniper",
			_ => null,
		};

		/// <summary>Armes qui ont déjà leurs sons (animations fps-hands, PeaceMaker) (rechargement, sortie, rangement) : pas de son généré par-dessus.</summary>
		private static bool HandsHaveSounds(byte weapon) => weapon is ItemIds.C19 or ItemIds.Smg45 or ItemIds.Ak or ItemIds.Lmg63 or ItemIds.Sawnoff or ItemIds.Knife or ItemIds.Peacemaker;

		private Vector3 ListenerPosition => _head?.GetNodeOrNull<Camera3D>("Camera")?.GlobalPosition ?? _player?.GlobalPosition ?? Vector3.Zero;

		private bool IsMate(ushort id) => id != Client.PlayerId && Client.Roster.Any(r => r.Id == id && r.Team == MyTeam);

		/// <summary>Coup de feu : le son de l'arme (SoundBank l'étouffe et le retarde avec la distance). Vrai si un son généré a été joué (sinon l'ancien son est joué).</summary>
		private bool PlayShotSound(byte weapon, Vector3 muzzle, bool mine)
		{
			if (mine && weapon == ItemIds.Sniper)
				GetTree().CreateTimer(0.45).Timeout += () => SoundBank.Play(this, "culasse_sniper", null, -2f, 0.02f);
			if (mine && weapon != ItemIds.Peacemaker && HandsHaveSounds(weapon)) return true;   // ses propres tirs : l'animation fps-hands joue déjà le son
			if (weapon == ItemIds.Knife) return SoundBank.Play(_worldRoot, "couteau_vide", muzzle);
			string key = WeaponSoundKey(weapon);
			return key != null && SoundBank.Play(_worldRoot, "tir_" + key, muzzle, mine ? -3f : 0f);
		}

		/// <summary>Touche confirmée par le serveur : élimination, tête, bouclier ou simple touche.</summary>
		private void PlayHitSound(bool kill, bool head, bool onShield, bool broke)
		{
			if (broke && !SoundBank.Play(this, "bouclier_ennemi_casse")) GameAudio.ShieldBreak(this);
			if (_weapons?.HeldWeapon?.ItemId == "knife") SoundBank.Play(this, "couteau_touche", null, 0f, 0.06f);
			if (kill) { }          // le son d'élimination part avec l'annonce du serveur (KillFeed), qui compte aussi les achevés et les morts différées
			else if (head) SoundBank.Play(this, "touche_tete", null, 0f, 0f);
			else if (onShield) SoundBank.Play(this, "touche_bouclier", null, -2f, 0.03f);
			else SoundBank.Play(this, "touche", null, -2f, 0.03f);
		}

		/// <summary>Événements du serveur qui n'avaient pas de son.</summary>
		private void PlayEventSound(ServerEvent e)
		{
			switch (e.Type)
			{
				case EventType.Damaged:
					if (_grenadeView != null && _player != null && _grenadeView.FireNear(_player.GlobalPosition)) SoundBank.Play(this, "brulure");   // dans le feu d'une incendiaire
					else if (e.A == Client.PlayerId) SoundBank.Play(this, "zone_degats");          // dégâts de la zone (on est son propre « auteur »)
					else SoundBank.Play(this, Client.Shield > 0 ? "degats_bouclier" : "degats_vie");
					break;
				case EventType.Downed:
					if (e.B == Client.PlayerId) SoundBank.Play(this, "a_terre");
					else if (IsMate(e.B)) SoundBank.Play(this, "coequipier_a_terre", null, 0f, 0f);
					break;
				case EventType.KillFeed:
					if (e.A == Client.PlayerId && e.B != Client.PlayerId) SoundBank.Play(this, "elimination", null, 0f, 0f);       // j'ai éliminé quelqu'un
					if (e.B != Client.PlayerId && IsMate(e.B)) SoundBank.Play(this, "coequipier_elimine", null, 0f, 0f);
					break;
				case EventType.Flashed:
					if (e.D > 40) SoundBank.Play(this, "acouphene", null, 0f, 0f);
					break;
			}
		}

		/// <summary>Explosion de grenade : le son généré de ce type, sinon l'ancien (faux).</summary>
		private bool PlayExplosionSound(byte kind, Vector3 pos) => kind switch
		{
			0 => SoundBank.Play(_worldRoot, "explosion_frag", pos),
			1 => SoundBank.Play(_worldRoot, "explosion_collante", pos),
			2 => SoundBank.Play(_worldRoot, "incendiaire_allume", pos),
			3 => SoundBank.Play(_worldRoot, "explosion_flash", pos),
			Airstrike.HaldenImpact => SoundBank.Play(_worldRoot, "halden_frappe_impact", pos),
			Airstrike.KestrelImpact => SoundBank.Play(_worldRoot, "kestrel_barrage_impact", pos),
			_ => false,
		};

		/// <summary>À chaque image : ce qui change dans l'état du joueur et de la partie (rechargement, soins, capacités, avion, compte à rebours…).</summary>
		private void UpdateSoundCues(MatchStatus m)
		{
			if (Client == null || Client.State != NetState.Playing || Spectating) return;
			var st = Client.Predicted;

			// rechargement de l'arme en main
			bool reloading = Client.Reloading;
			if (reloading && !_sndReloading && !HandsHaveSounds(Client.MagazineWeapon) && WeaponSoundKey(Client.MagazineWeapon) is { } rk) SoundBank.Play(this, "recharge_" + rk);
			_sndReloading = reloading;

			// arme sortie
			string held = _weapons?.HeldWeapon?.ItemId;
			if (held != _sndHeld && held != null && _sndHeld != null && held is "p2020" or "sniper")   // les autres armes ont déjà leur son (fps-hands, PeaceMaker)
			{
				string kind = held == "p2020" ? "sortir_pistolet" : "sortir_fusil";
				SoundBank.Play(this, kind);
			}
			_sndHeld = held;

			// visée
			bool aiming = _weapons != null && _weapons.IsAiming;
			if (aiming != _sndAiming) SoundBank.Play(this, aiming ? "visee_entree" : "visee_sortie", null, -4f);
			_sndAiming = aiming;

			// soins et boucliers : début, fin (réussi ou annulé)
			byte using_ = Client.UsingItem;
			if (using_ != _sndUsing)
			{
				if (_sndUsing != 0)
				{
					bool done = _sndUseProgress > 0.85f;
					bool shield = _sndUsing is ItemIds.ShieldSmall or ItemIds.ShieldBig;
					SoundBank.Play(this, !done ? "utilisation_annulee" : shield ? "bouclier_plein" : "soin_fini", null, 0f, 0f);
				}
				if (using_ != 0)
				{
					string id = using_ switch
					{
						ItemIds.HealSmall => "soin_petit",
						ItemIds.HealBig => "soin_grand",
						ItemIds.ShieldSmall => "bouclier_petit",
						ItemIds.ShieldBig => "bouclier_grand",
						_ => "soin_bouclier",
					};
					SoundBank.Play(this, id);
				}
			}
			_sndUsing = using_;
			_sndUseProgress = Client.UseProgress;

			// vie basse
			SoundBank.Keep(ref _lowHealthLoop, Client.Alive && Client.Health > 0 && Client.Health < 30, this, "vie_basse", null, -4f);

			// avion, saut, atterrissage
			if (_sndStance == Stance.Plane && st.Stance == Stance.Diving) SoundBank.Play(this, "avion_saut");
			// la porte de l'avion s'ouvre : on peut sauter
			bool door = st.Stance == Stance.Plane && st.FlightT >= st.PlaneEnter;
			if (door && !_sndDoor) SoundBank.Play(this, "avion_porte", null, 0f, 0f);
			_sndDoor = door;
			_sndStance = st.Stance;

			UpdateAbilitySounds(st);
			UpdateMatchSounds(m);
			UpdateMoveSounds(st, m);
			UpdateInventorySounds(m);
			UpdateModeSounds(m);
			UpdateAmbienceSounds(st, m);
		}

		/// <summary>Capacités de ma légende (lues dans ma prédiction : le son part sans attendre le serveur).</summary>
		private void UpdateAbilitySounds(PlayerState st)
		{
			var legend = (LegendId)st.Legend;
			if (legend == 0) { _sndTacCharges = 255; _sndUlt = -1f; return; }

			// Vesper : le vide
			bool phase = st.PhaseLeft > 0f;
			if (phase && !_sndPhase) SoundBank.Play(this, "vesper_phase_entree");
			if (!phase && _sndPhase) SoundBank.Play(this, "vesper_phase_sortie");
			SoundBank.Keep(ref _phaseLoop, phase, this, "vesper_phase_boucle", null, -3f);
			_sndPhase = phase;
			// Vesper : pose de la faille
			if (st.RiftOn && !_sndRift) SoundBank.Play(this, "vesper_faille_debut");
			SoundBank.Keep(ref _riftPoseLoop, st.RiftOn, this, "vesper_faille_pose", null, -4f);
			_sndRift = st.RiftOn;
			// faille : bientôt à sa longueur maximale
			bool far = st.RiftOn && st.RiftPath >= 0.8f * Legends.F("legend.vesper.riftDistance");
			if (far && !_sndRiftFar) SoundBank.Play(this, "vesper_faille_alerte", null, 0f, 0f);
			_sndRiftFar = far;

			// Tether : grappin
			var g = st.GrapplePhase;
			if (g != _sndGrapple)
			{
				if (g == GrapplePhase.Flying) SoundBank.Play(this, "tether_grappin_part");
				else if (g == GrapplePhase.Attached) SoundBank.Play(this, "tether_grappin_accroche");
				else if (g == GrapplePhase.Retracting) SoundBank.Play(this, _sndGrapple == GrapplePhase.Attached ? "tether_grappin_lache" : "tether_grappin_retour");
				else if (_sndGrapple == GrapplePhase.Attached) SoundBank.Play(this, "tether_grappin_lache");
			}
			SoundBank.Keep(ref _grappleLoop, g == GrapplePhase.Attached, this, "tether_grappin_tire", null, -3f);
			SoundBank.Keep(ref _grappleFlyLoop, g == GrapplePhase.Flying, this, "tether_grappin_vol", null, -4f);
			_sndGrapple = g;
			// Tether : canon à tyrolienne en main
			if (st.UltAiming && !_sndUltAiming) SoundBank.Play(this, "tether_tyro_visee");
			_sndUltAiming = st.UltAiming;

			// tactique utilisée (une charge part) ou rechargée
			if (_sndTacCharges != 255 && st.TacCharges < _sndTacCharges)
			{
				string tac = legend switch
				{
					LegendId.Halden => "halden_dome_lancer",
					LegendId.Kestrel => "kestrel_fumi_tir",
					LegendId.Solace => "solace_drone_lance",
					_ => null,      // Vesper (le vide) et Tether (grappin) ont leurs propres sons
				};
				if (tac != null) SoundBank.Play(this, tac);
			}
			else if (_sndTacCharges != 255 && st.TacCharges > _sndTacCharges) SoundBank.Play(this, legend == LegendId.Kestrel ? "kestrel_fumi_recharge" : "tactique_prete", null, -2f, 0f);
			_sndTacCharges = st.TacCharges;

			// ultime prête, puis utilisée
			if (_sndUlt >= 0f && _sndUlt < 0.999f && st.UltCharge >= 0.999f) SoundBank.Play(this, "ultime_prete", null, 0f, 0f);
			if (_sndUlt >= 0.999f && st.UltCharge < 0.5f)
			{
				string ult = legend switch
				{
					LegendId.Halden => "halden_frappe_cible",
					LegendId.Kestrel => "kestrel_barrage_balise",
					LegendId.Tether => "tether_tyro_tir",
					LegendId.Solace => "solace_capsule_appel",
					_ => null,      // Vesper : la pose de la faille a son son
				};
				if (ult != null) SoundBank.Play(this, ult);
			}
			_sndUlt = st.UltCharge;
		}

		/// <summary>Compte à rebours, départ, présentation, fin de partie.</summary>
		private void UpdateMatchSounds(MatchStatus m)
		{
			if (!Client.MatchKnown) return;
			bool waiting = m.Phase == MatchPhase.Lobby || m.Phase == MatchPhase.Presenting || m.Phase == MatchPhase.Picking;
			byte cd = m.Countdown;
			if (waiting && cd != _sndCountdown && cd is >= 1 and <= 3) SoundBank.Play(this, "decompte_" + cd, null, 0f, 0f);
			_sndCountdown = cd;
			if (m.Phase != _sndPhaseMatch)
			{
				if (m.Phase == MatchPhase.Playing && _sndPhaseMatch != MatchPhase.Over) SoundBank.Play(this, "depart", null, 0f, 0f);
				if (m.Phase == MatchPhase.Presenting) SoundBank.Play(this, "presentation_cartes", null, 0f, 0f);
				if (m.Phase == MatchPhase.Over) SoundBank.Play(this, m.Placement == 1 || m.WinnerTeam != 255 && m.WinnerTeam == MyTeam ? "victoire" : "defaite", null, 0f, 0f);
				_sndPhaseMatch = m.Phase;
			}
			bool champion = m.Phase == MatchPhase.Presenting && m.ChampionStage;
			if (champion && !_sndChampion) SoundBank.Play(this, "presentation_champion", null, 0f, 0f);
			_sndChampion = champion;
		}

		// ------------------------------------------------------------------ déplacements, réanimation

		private Node _crawlLoop, _reviveLoop;
		private Stance _sndMoveStance;
		private float _sndVy;
		private byte _sndRevive;

		private void UpdateMoveSounds(PlayerState st, MatchStatus m)
		{
			var stance = st.Stance;
			if (stance != _sndMoveStance)
			{
				if (stance == Stance.Crouching && _sndMoveStance == Stance.Standing) SoundBank.Play(this, "accroupi", null, -6f);
				else if (stance == Stance.Standing && _sndMoveStance == Stance.Crouching) SoundBank.Play(this, "relever", null, -6f);
				else if (stance == Stance.Climbing) SoundBank.Play(this, "grimper", null, -3f);
				_sndMoveStance = stance;
			}
			// tremplin : l'élan vertical bondit d'un coup (un saut normal reste bien plus faible)
			if (st.Vel.Y - _sndVy > 11f && stance != Stance.Plane && stance != Stance.Diving) SoundBank.Play(this, "tremplin");
			_sndVy = st.Vel.Y;
			// traversée d'une faille : entrée, souffle du vide pendant le trajet, sortie
			bool transit = st.RiftDur > 0f;
			if (transit && !_sndTransit) SoundBank.Play(this, "vesper_faille_entree");
			if (!transit && _sndTransit) SoundBank.Play(this, "vesper_faille_sortie");
			SoundBank.Keep(ref _transitLoop, transit, this, "vesper_phase_boucle", null, -2f);
			_sndTransit = transit;
			// à terre : on se traîne quand on bouge
			bool crawling = stance == Stance.Downed && new Vector2(st.Vel.X, st.Vel.Z).Length() > 0.3f;
			SoundBank.Keep(ref _crawlLoop, crawling, this, "ramper", null, -6f);
			// réanimation (qu'on réanime ou qu'on soit réanimé) : début, boucle, fin réussie
			byte rv = m.Revive;
			if (rv > 0 && _sndRevive == 0) SoundBank.Play(this, "reanimation_debut");
			SoundBank.Keep(ref _reviveLoop, rv > 0, this, "reanimation_boucle", null, -4f);
			if (rv == 0 && _sndRevive >= 85) SoundBank.Play(this, "reanimation_fin", null, 0f, 0f);
			_sndRevive = rv;
			// capacité demandée mais pas prête
			var legend = (LegendId)st.Legend;
			if (legend != 0 && Client.Alive && Input.MouseMode == Input.MouseModeEnum.Captured)
			{
				if (Input.IsActionJustPressed(InputManager.Actions.TACTICAL) && st.TacCharges == 0) SoundBank.Play(this, "capacite_pas_prete", null, -4f, 0f);
				if (Input.IsActionJustPressed(InputManager.Actions.ULTIMATE) && st.UltCharge < 0.999f && !st.UltAiming) SoundBank.Play(this, "capacite_pas_prete", null, -4f, 0f);
			}
		}

		// ------------------------------------------------------------------ inventaire

		private double _invQuietUntil;
		private bool _invKnown;
		private byte _sndW0, _sndW1, _sndGrenadeHand;
		private int _sndAmmo, _sndHeals, _sndOptics, _sndGrenades, _sndBackpack, _sndShieldTier;

		/// <summary>Mes actions d'inventaire (jeter, viseur, déplacer) : leur son, et pas de son de ramassage juste après.</summary>
		private void InventoryCommandSound(CommandType type)
		{
			_invQuietUntil = Time.GetTicksMsec() / 1000.0 + 0.8;
			string id = type switch
			{
				CommandType.DropWeapon or CommandType.DropItem or CommandType.DropShield or CommandType.DropBackpack or CommandType.DropOptic => "jeter_objet",
				CommandType.EquipOptic or CommandType.EquipOpticOn => "viseur_pose",
				CommandType.UnequipOptic => "viseur_retire",
				CommandType.MoveOptic or CommandType.SwapWeapons => "inventaire_deplace",
				_ => null,
			};
			if (id != null) SoundBank.Play(this, id, null, -2f);
		}

		/// <summary>Ce qui entre dans mon inventaire (le serveur l'a pris pour moi) : son du ramassage selon l'objet.</summary>
		private void UpdateInventorySounds(MatchStatus m)
		{
			var inv = Client.Inventory;
			byte w0 = inv.Weapons[0]?.WeaponId ?? 0, w1 = inv.Weapons[1]?.WeaponId ?? 0;
			int ammo = 0, heals = 0, optics = 0, grenades = 0;
			foreach (var it in inv.Items)
			{
				var kind = ItemDefs.Get(it.Id)?.Kind ?? ItemKind.None;
				if (kind == ItemKind.Ammo) ammo += it.Count;
				else if (kind == ItemKind.Consumable) heals += it.Count;
				else if (kind == ItemKind.Optic) optics += it.Count;
				else if (kind == ItemKind.Grenade) grenades += it.Count;
			}
			for (int i = 0; i < inv.Weapons.Length; i++) if ((inv.Weapons[i]?.OpticId ?? 0) != 0) optics++;
			int backpack = inv.BackpackLevel, shield = inv.ShieldTier;

			// grenade sortie en main : on la dégoupille
			if (inv.GrenadeInHand != 0 && _sndGrenadeHand == 0) SoundBank.Play(this, "grenade_goupille", null, -2f);
			_sndGrenadeHand = inv.GrenadeInHand;

			bool quiet = !_invKnown || !Client.Alive || m.Phase != MatchPhase.Playing || Time.GetTicksMsec() / 1000.0 < _invQuietUntil
				|| Client.ModeKnown && Modes.UsesArenaRules(Client.Mode.Mode);     // arène : objets pris en marchant, déjà un son
			if (!quiet)
			{
				string id = null;
				if ((w0 != _sndW0 && w0 != 0 && w0 != _sndW1) || (w1 != _sndW1 && w1 != 0 && w1 != _sndW0)) id = "ramasser_arme";
				else if (backpack > _sndBackpack) id = "ramasser_sac";
				else if (shield > _sndShieldTier || shield != _sndShieldTier && shield > 0) id = "ramasser_bouclier";
				else if (optics > _sndOptics) id = "ramasser_viseur";
				else if (grenades > _sndGrenades) id = "ramasser_grenade";
				else if (heals > _sndHeals) id = "ramasser_soin";
				else if (ammo > _sndAmmo) id = "ramasser_munitions";
				if (id != null) SoundBank.Play(this, id, null, -2f);
			}
			_invKnown = true;
			_sndW0 = w0; _sndW1 = w1; _sndAmmo = ammo; _sndHeals = heals; _sndOptics = optics; _sndGrenades = grenades; _sndBackpack = backpack; _sndShieldTier = shield;
		}

		// ------------------------------------------------------------------ zone, modes, véhicules

		private ZonePhase _sndZone;
		private Node _zoneEdgeLoop, _zoneInsideLoop, _bombLoop, _bombActionLoop, _captureLoop;
		private byte _sndBombState = 255, _sndTeams;
		private ControlPointState[] _sndPoints;
		private readonly System.Collections.Generic.Dictionary<Node3D, Node> _engineLoops = new();
		private readonly System.Collections.Generic.Dictionary<int, (int integrity, bool fast)> _sndVehicles = new();
		private int _sndRideSeat = -2;
		private ushort _sndTimeLeft;

		private void UpdateModeSounds(MatchStatus m)
		{
			bool playing = m.Phase == MatchPhase.Playing && Client.ModeKnown;
			var mode = Client.ModeKnown ? Client.Mode.Mode : default;

			// Battle royale : annonce de la zone, bord qui approche, dans la zone, dernières équipes
			if (Client.ZoneKnown && playing)
			{
				var z = Client.Zone;
				if (z.Phase == ZonePhase.Warning && _sndZone != ZonePhase.Warning) SoundBank.Play(this, "zone_annonce", null, 0f, 0f);
				_sndZone = z.Phase;
				z.CircleAt(Client.EstimatedServerTick, out float zx, out float zz, out float zr);
				var me = ListenerPosition;
				float edge = zr - new Vector2(me.X - zx, me.Z - zz).Length();      // > 0 : dedans
				bool active = z.Phase != ZonePhase.None && zr > 0f;
				SoundBank.Keep(ref _zoneEdgeLoop, active && Client.Alive && Mathf.Abs(edge) < 25f, this, "zone_bord", null, -8f);
				SoundBank.Keep(ref _zoneInsideLoop, active && Client.Alive && edge < 0f, this, "zone_dedans", null, -6f);
			}
			else { SoundBank.Stop(ref _zoneEdgeLoop); SoundBank.Stop(ref _zoneInsideLoop); }
			if (playing && mode == GameMode.BattleRoyale && m.TeamsAlive == 2 && _sndTeams > 2 && m.Placement == 0) SoundBank.Play(this, "top2", null, 0f, 0f);
			_sndTeams = m.TeamsAlive;

			// fin du temps (modes à minuteur)
			var ms = Client.Mode;
			if (playing && ms.TimeLeft == 0 && _sndTimeLeft > 0 && _sndTimeLeft <= 3) SoundBank.Play(this, "fin_temps", null, 0f, 0f);
			_sndTimeLeft = ms.TimeLeft;

			UpdateBombSounds(playing && mode == GameMode.Sabotage, ms);
			UpdateControlSounds(playing && mode == GameMode.Control, ms);
		}

		/// <summary>Sabotage : bombe ramassée, posée (tic-tac de plus en plus rapide), pose et désamorçage, désamorcée, explosion.</summary>
		private void UpdateBombSounds(bool on, ModeState ms)
		{
			if (!on) { SoundBank.Stop(ref _bombLoop); SoundBank.Stop(ref _bombActionLoop); _sndBombState = 255; return; }
			var at = new Vector3(ms.BombPos.X, ms.BombPos.Y, ms.BombPos.Z);
			byte b = ms.BombState;
			if (b != _sndBombState && _sndBombState != 255)
			{
				if (b == 0 && ms.BombCarrier == Client.PlayerId) SoundBank.Play(this, "bombe_ramassee", null, 0f, 0f);
				else if (b == 2) SoundBank.Play(_worldRoot, "bombe_posee", at);
				else if (b == 3) SoundBank.Play(_worldRoot, "bombe_desamorcee", at);
				else if (b == 4) SoundBank.Play(_worldRoot, "bombe_explosion", at);
			}
			_sndBombState = b;
			bool planted = b == 2;
			bool hurry = planted && ms.BombTimer > 0f && ms.BombTimer < 10f;
			string tick = hurry ? "bombe_tictac_rapide" : "bombe_tictac";
			if (_bombLoop != null && GodotObject.IsInstanceValid(_bombLoop) && _bombLoop.Name != "Son_" + tick) SoundBank.Stop(ref _bombLoop);
			SoundBank.Keep(ref _bombLoop, planted, _worldRoot, tick, at, -2f);
			string action = ms.BombAction == 1 ? "bombe_pose" : ms.BombAction == 2 ? "bombe_desamorcage" : null;
			if (_bombActionLoop != null && GodotObject.IsInstanceValid(_bombActionLoop) && (action == null || _bombActionLoop.Name != "Son_" + action)) SoundBank.Stop(ref _bombActionLoop);
			if (action != null) SoundBank.Keep(ref _bombActionLoop, true, _worldRoot, action, at, -2f);
		}

		/// <summary>Contrôle : points capturés ou perdus, capture en cours sous mes pieds ; véhicules (moteur, monter, descendre, détruit).</summary>
		private void UpdateControlSounds(bool on, ModeState ms)
		{
			if (!on) { SoundBank.Stop(ref _captureLoop); _sndPoints = null; StopEngines(); return; }
			var pts = ms.Points;
			bool capturing = false;
			if (pts != null)
			{
				if (_sndPoints != null && _sndPoints.Length == pts.Length)
					for (int i = 0; i < pts.Length; i++)
					{
						if (pts[i].Owner == _sndPoints[i].Owner) continue;
						if (pts[i].Owner == ms.MySide) SoundBank.Play(this, "zone_capturee", null, 0f, 0f);
						else if (_sndPoints[i].Owner == ms.MySide) SoundBank.Play(this, "zone_perdue", null, 0f, 0f);
					}
				for (int i = 0; i < pts.Length; i++)
					if (_sndPoints != null && i < _sndPoints.Length && pts[i].Progress != _sndPoints[i].Progress && !pts[i].Contested) capturing = true;
				_sndPoints = (ControlPointState[])pts.Clone();
			}
			SoundBank.Keep(ref _captureLoop, capturing, this, "zone_capture", null, -10f);

			// véhicules
			var fleet = ms.Vehicles;
			if (fleet == null) return;
			for (int i = 0; i < fleet.Length && i < _vehicleModels.Count; i++)
			{
				var v = fleet[i]; var model = _vehicleModels[i];
				if (model == null || !GodotObject.IsInstanceValid(model)) continue;
				bool alive = v.Integrity > 0;
				_engineLoops.TryGetValue(model, out var loop);
				SoundBank.Keep(ref loop, alive && model.IsInsideTree(), model, "vehicule_ralenti", model.GlobalPosition, -4f);
				_engineLoops[model] = loop;
				bool fast = new Vector2(v.Velocity.X, v.Velocity.Z).Length() > 6f;
				if (_sndVehicles.TryGetValue(i, out var was))
				{
					if (fast && !was.fast && alive) SoundBank.Play(_worldRoot, "vehicule_accelere", model.GlobalPosition);
					if (!alive && was.integrity > 0) SoundBank.Play(_worldRoot, "vehicule_detruit", model.GlobalPosition);
				}
				_sndVehicles[i] = (v.Integrity, fast);
			}
			int seat = ms.Ride(Client.PlayerId, out int s) != null ? s : -1;
			if (_sndRideSeat != -2 && seat != _sndRideSeat)
				SoundBank.Play(this, seat >= 0 && _sndRideSeat < 0 ? "vehicule_monter" : seat < 0 ? "vehicule_descendre" : "vehicule_monter", null, 0f, 0f);
			_sndRideSeat = seat;
		}

		private void StopEngines()
		{
			foreach (var key in new System.Collections.Generic.List<Node3D>(_engineLoops.Keys)) { var l = _engineLoops[key]; SoundBank.Stop(ref l); }
			_engineLoops.Clear(); _sndVehicles.Clear(); _sndRideSeat = -2;
		}

		// ------------------------------------------------------------------ ambiances et musique

		private Node _ambienceLoop, _lobbyMusic;
		private string _ambienceId;
		private bool _sndOverMusic;

		/// <summary>Zones de Frontière 01 (centre x, z et rayon, voir tools/map/layout.py) et leur ambiance.</summary>
		private static readonly (float x, float z, float r, string id)[] FrontiereZones =
		{
			(-372f, -288f, 150f, "ambiance_base"),        // A : Complexe Orion
			(336f, -288f, 150f, "ambiance_aeroport"),     // B : Terminal Delta
			(0f, 340f, 190f, "ambiance_desert"),          // C : Bassin Nama
		};

		private void UpdateAmbienceSounds(PlayerState st, MatchStatus m)
		{
			// ambiance du lieu : intérieur pour les arènes (deathmatch, 1 VS 1…), zone de Frontière où l'on se trouve
			string id = null;
			if (Client.ModeKnown && !OutdoorAmbience) id = "ambiance_interieur";
			else if (_mapName == "frontiere01" && st.Stance != Stance.Plane)
				foreach (var z in FrontiereZones)
					if (new Vector2(st.Pos.X - z.x, st.Pos.Z - z.z).Length() < z.r) { id = z.id; break; }
			if (id != _ambienceId) { SoundBank.Stop(ref _ambienceLoop); _ambienceId = id; }
			if (id != null) SoundBank.Keep(ref _ambienceLoop, true, this, id, null, -10f);

			// musique : salle d'attente, puis écran de fin (après le son de victoire ou de défaite)
			SoundBank.Keep(ref _lobbyMusic, m.Phase == MatchPhase.Lobby, this, "musique_lobby", null, -8f);
			bool over = m.Phase == MatchPhase.Over;
			if (over && !_sndOverMusic) GetTree().CreateTimer(2.5).Timeout += () => { if (Client != null && Client.Match.Phase == MatchPhase.Over) SoundBank.Play(this, "musique_fin", null, -6f, 0f); };
			_sndOverMusic = over;
		}
	}
}
