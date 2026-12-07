using System;

namespace OpenEsport.Core
{
	/// <summary>
	/// Les légendes : des personnages avec une capacité tactique (touche Q) et une capacité ultime (touche Z) qui se recharge avec le temps.
	/// Elles se jouent dans tous les modes quand la partie est lancée « avec légendes » (option du serveur) ; sans légendes, on joue son personnage
	/// habituel, sans capacité. Tous les réglages sont dans <see cref="GameBalance"/> (« legend.* » dans balance.json, onglet Réglages du panneau Open Esport).
	/// </summary>
	public enum LegendId : byte
	{
		None = 0,
		/// <summary>Éclaireuse du vide : traverse le vide quelques secondes (intouchable, plus rapide, sans tirer) ; ultime : faille entre deux points.</summary>
		Vesper = 1,
		/// <summary>Ingénieur défensif : dôme protecteur qui arrête les balles ; ultime : frappe d'obus sur une zone.</summary>
		Halden = 2,
		/// <summary>Artilleuse : lance-fumigènes (deux charges) ; ultime : feu roulant d'obus qui avance sur une large bande.</summary>
		Kestrel = 3,
		/// <summary>Robot éclaireur : grappin ; ultime : canon à tyrolienne.</summary>
		Tether = 4,
		/// <summary>Médecin de terrain : réanimation rapide et autonome derrière un mur de protection ; drone de soin ; ultime : capsule de ravitaillement.</summary>
		Solace = 5,
	}

	/// <summary>Ce que fait chaque capacité (la logique est côté serveur, sauf ce qui touche au déplacement, simulé des deux côtés).</summary>
	public enum AbilityKind : byte
	{
		None = 0,
		Phase, Rift,
		Dome, Strike,
		Smoke, Barrage,
		Grapple, Zipline,
		HealDrone, SupplyPod,
	}

	public sealed class LegendDef
	{
		public LegendId Id;
		/// <summary>Clé des réglages (« vesper » → legend.vesper.*), et nom affiché.</summary>
		public string Key, Name;
		public AbilityKind Tactical, Ultimate;
		/// <summary>Couleur d'accent (interface, effets) : 0xRRGGBB.</summary>
		public uint Color;
	}

	public static class Legends
	{
		public const int Count = 5;
		private static readonly LegendDef[] _defs =
		{
			null,
			new LegendDef { Id = LegendId.Vesper, Key = "vesper", Name = "Vesper", Tactical = AbilityKind.Phase, Ultimate = AbilityKind.Rift, Color = 0x9B6BFF },
			new LegendDef { Id = LegendId.Halden, Key = "halden", Name = "Halden", Tactical = AbilityKind.Dome, Ultimate = AbilityKind.Strike, Color = 0x4FA3FF },
			new LegendDef { Id = LegendId.Kestrel, Key = "kestrel", Name = "Kestrel", Tactical = AbilityKind.Smoke, Ultimate = AbilityKind.Barrage, Color = 0xFF8A3D },
			new LegendDef { Id = LegendId.Tether, Key = "tether", Name = "Tether", Tactical = AbilityKind.Grapple, Ultimate = AbilityKind.Zipline, Color = 0xF5C518 },
			new LegendDef { Id = LegendId.Solace, Key = "solace", Name = "Solace", Tactical = AbilityKind.HealDrone, Ultimate = AbilityKind.SupplyPod, Color = 0x3DDBB0 },
		};

		public static LegendDef Get(LegendId id) => (int)id > 0 && (int)id < _defs.Length ? _defs[(int)id] : null;
		public static LegendDef Get(byte id) => Get((LegendId)id);
		public static bool Valid(byte id) => id >= 1 && id <= Count;

		// ---------------------------------------------------------------- réglages (balance.json, onglet Réglages)

		internal static void Define(GameBalance.Definer define)
		{
			// Vesper : traversée du vide et faille
			define("legend.vesper.phaseCooldown", 20, "s", "Vesper — recharge de la traversée du vide (tactique).");
			define("legend.vesper.phaseDelay", 0.6, "s", "Vesper — délai avant d'entrer dans le vide après l'appui.");
			define("legend.vesper.phaseDuration", 5, "s", "Vesper — durée dans le vide : intouchable, ne peut pas tirer.");
			define("legend.vesper.phaseSpeed", 1.35, "x", "Vesper — multiplicateur de vitesse dans le vide.");
			define("legend.vesper.riftCooldown", 150, "s", "Vesper — recharge de la faille (ultime).");
			define("legend.vesper.riftDistance", 75, "m", "Vesper — distance maximale parcourue entre les deux bouts de la faille.");
			define("legend.vesper.riftDuration", 60, "s", "Vesper — durée de vie de la faille une fois posée.");
			define("legend.vesper.riftSpeed", 1.25, "x", "Vesper — multiplicateur de vitesse pendant la pose de la faille.");
			define("legend.vesper.riftRadius", 1.0, "m", "Vesper — rayon d'entrée de chaque bout de la faille.");
			define("legend.vesper.riftTravelSpeed", 45, "m/s", "Vesper — vitesse de la traversée de la faille (dans le vide, comme Wraith).");
			// Halden : dôme et frappe
			define("legend.halden.domeCooldown", 15, "s", "Halden — recharge du dôme (tactique).");
			define("legend.halden.domeDuration", 12, "s", "Halden — durée du dôme.");
			define("legend.halden.domeRadius", 5.5, "m", "Halden — rayon du dôme (les balles ne le traversent pas, dans les deux sens).");
			define("legend.halden.domeReviveTime", 0.6, "x", "Halden — passif : durée de réanimation dans son dôme (fraction de la durée normale).");
			define("legend.halden.strikeCooldown", 180, "s", "Halden — recharge de la frappe d'obus (ultime).");
			define("legend.halden.strikeDelay", 3, "s", "Halden — délai entre la pose de la balise et les premiers obus.");
			define("legend.halden.strikeDuration", 6, "s", "Halden — durée du bombardement.");
			define("legend.halden.strikeRadius", 15, "m", "Halden — rayon de la zone bombardée.");
			define("legend.halden.strikeShells", 30, "obus", "Halden — nombre d'obus.", true);
			define("legend.halden.strikeDamage", 40, "PV", "Halden — dégâts d'un obus au centre de son explosion.");
			define("legend.halden.strikeBlast", 3.5, "m", "Halden — rayon d'explosion d'un obus.");
			// Kestrel : fumigènes et feu roulant
			define("legend.kestrel.smokeCooldown", 30, "s", "Kestrel — recharge d'une charge du lance-fumigènes (tactique).");
			define("legend.kestrel.smokeCharges", 2, "charges", "Kestrel — charges du lance-fumigènes.", true);
			define("legend.kestrel.smokeDuration", 14, "s", "Kestrel — durée de la fumée.");
			define("legend.kestrel.smokeRadius", 4.5, "m", "Kestrel — rayon d'un nuage (trois nuages en ligne par tir).");
			define("legend.kestrel.barrageCooldown", 210, "s", "Kestrel — recharge du feu roulant (ultime).");
			define("legend.kestrel.barrageDelay", 2.5, "s", "Kestrel — délai entre la pose de la balise et la première salve.");
			define("legend.kestrel.barrageLength", 60, "m", "Kestrel — longueur de la bande bombardée (elle avance depuis la balise).");
			define("legend.kestrel.barrageWidth", 26, "m", "Kestrel — largeur de la bande bombardée.");
			define("legend.kestrel.barrageRows", 6, "rangs", "Kestrel — nombre de rangs d'obus.", true);
			define("legend.kestrel.barragePerRow", 5, "obus", "Kestrel — obus par rang.", true);
			define("legend.kestrel.barrageInterval", 0.8, "s", "Kestrel — temps entre deux rangs.");
			define("legend.kestrel.barrageDamage", 40, "PV", "Kestrel — dégâts d'un obus au centre de son explosion.");
			define("legend.kestrel.barrageBlast", 4.5, "m", "Kestrel — rayon d'explosion d'un obus.");
			// Tether : grappin et tyrolienne
			define("legend.tether.grappleCooldownMin", 10, "s", "Tether — recharge du grappin après une accroche toute proche (tactique).");
			define("legend.tether.grappleCooldownMax", 30, "s", "Tether — recharge du grappin après une accroche à longueur maximale.");
			define("legend.tether.grappleMissCooldown", 3, "s", "Tether — recharge quand le grappin n'accroche rien (il revient au poignet).");
			define("legend.tether.grappleRange", 21, "m", "Tether — longueur maximale de la corde : au-delà, le grappin n'accroche rien.");
			define("legend.tether.grappleHookSpeed", 70, "m/s", "Tether — vitesse du crochet en vol (il met un temps à atteindre sa cible).");
			define("legend.tether.grapplePullSpeed", 24, "m/s", "Tether — vitesse de traction en regardant le point d'accroche.");
			define("legend.tether.grapplePullMin", 0.6, "x", "Tether — part de la traction gardée en regardant ailleurs (tant que la corde est plus longue que le rayon de balancier).");
			define("legend.tether.grapplePullAccel", 60, "m/s²", "Tether — accélération de la traction.");
			define("legend.tether.grappleSwingRadius", 3.5, "m", "Tether — en regardant ailleurs, la corde ne rentre pas en dessous de cette longueur : on tourne autour du point.");
			define("legend.tether.grappleSwingAccel", 18, "m/s²", "Tether — contrôle du balancier : accélération vers où l'on regarde, perpendiculaire à la corde.");
			define("legend.tether.grappleGravity", 0.45, "x", "Tether — part de la gravité pendant la traction.");
			define("legend.tether.grappleMaxSpeed", 30, "m/s", "Tether — vitesse maximale au bout de la corde.");
			define("legend.tether.grappleLift", 6, "m/s", "Tether — décollage : vitesse vers le haut donnée au sol quand le crochet accroche.");
			define("legend.tether.grappleAttachPush", 5, "m/s", "Tether — poussée dans la direction visée quand le crochet accroche.");
			define("legend.tether.grappleReleaseBoost", 1.2, "x", "Tether — fin de balancier : la vitesse à plat est multipliée par ce facteur (lancer).");
			define("legend.tether.grappleReleaseLift", 5, "m/s", "Tether — fin de balancier : vitesse vers le haut ajoutée au lâcher (lancer en cloche).");
			define("legend.tether.grappleAirControl", 6, "m/s²", "Tether — lancé par le grappin, contrôle en l'air jusqu'à l'atterrissage (l'élan n'est pas freiné).");
			define("legend.tether.grappleJumpBoost", 6, "m/s", "Tether — élan ajouté en sautant juste après l'accroche (vers le point et vers le haut).");
			define("legend.tether.grappleJumpWindow", 0.5, "s", "Tether — temps après l'accroche pendant lequel le saut donne l'élan bonus.");
			define("legend.tether.grappleReleaseAngle", 90, "°", "Tether — en balancier, la corde lâche quand on a tourné de cet angle autour du point (l'élan est gardé).");
			define("legend.tether.grappleArrive", 1.4, "m", "Tether — distance au point d'accroche où la corde lâche.");
			define("legend.tether.grappleTime", 5, "s", "Tether — durée maximale de traction.");
			define("legend.tether.zipCooldown", 120, "s", "Tether — recharge du canon à tyrolienne (ultime).");
			define("legend.tether.zipRange", 75, "m", "Tether — portée du canon à tyrolienne.");
			define("legend.tether.zipDuration", 120, "s", "Tether — durée de vie d'une tyrolienne posée.");
			// Solace : réanimation, drone, capsule
			define("legend.solace.reviveTime", 0.65, "x", "Solace — durée de réanimation (fraction de la durée normale) ; la réanimation continue seule une fois lancée.");
			define("legend.solace.reviveWallHealth", 250, "PV", "Solace — résistance du mur de protection posé devant le coéquipier réanimé.");
			define("legend.solace.droneCooldown", 45, "s", "Solace — recharge du drone de soin (tactique).");
			define("legend.solace.droneDuration", 20, "s", "Solace — durée du drone.");
			define("legend.solace.droneRadius", 5.5, "m", "Solace — rayon de soin du drone.");
			define("legend.solace.droneHeal", 8, "PV/s", "Solace — soin par seconde de chaque coéquipier à portée.");
			define("legend.solace.droneRange", 35, "m", "Solace — portée pour envoyer le drone sur le coéquipier visé (sinon il suit Solace).");
			define("legend.solace.droneSpeed", 9, "m/s", "Solace — vitesse du drone qui suit son joueur.");
			define("legend.solace.podCooldown", 240, "s", "Solace — recharge de la capsule de ravitaillement (ultime).");
			define("legend.solace.podDelay", 6, "s", "Solace — temps de descente de la capsule.");
		}

		/// <summary>Réglage d'une légende (déjà déclaré).</summary>
		public static float F(string key) => (float)GameBalance.Get(key);

		/// <summary>Recharge de la tactique (une charge) et nombre de charges.</summary>
		public static float TacticalCooldown(LegendId id) => id switch
		{
			LegendId.Vesper => F("legend.vesper.phaseCooldown"),
			LegendId.Halden => F("legend.halden.domeCooldown"),
			LegendId.Kestrel => F("legend.kestrel.smokeCooldown"),
			LegendId.Tether => F("legend.tether.grappleCooldownMax"),
			LegendId.Solace => F("legend.solace.droneCooldown"),
			_ => 0f,
		};

		public static int TacticalCharges(LegendId id) => id == LegendId.Kestrel ? Math.Clamp((int)F("legend.kestrel.smokeCharges"), 1, 3) : 1;

		/// <summary>Recharge complète de l'ultime (s).</summary>
		public static float UltimateCooldown(LegendId id) => MathF.Max(1f, id switch
		{
			LegendId.Vesper => F("legend.vesper.riftCooldown"),
			LegendId.Halden => F("legend.halden.strikeCooldown"),
			LegendId.Kestrel => F("legend.kestrel.barrageCooldown"),
			LegendId.Tether => F("legend.tether.zipCooldown"),
			LegendId.Solace => F("legend.solace.podCooldown"),
			_ => 1f,
		});
	}

	/// <summary>Bits de <see cref="PlayerState.Fired"/> : ce que la simulation vient de déclencher pendant ce tick (le serveur fait le reste).</summary>
	[Flags]
	public enum AbilityFired : byte
	{
		None = 0,
		Tactical = 1,
		Ultimate = 2,
		/// <summary>Vesper : la faille se referme (second appui, distance maximale atteinte, ou pose interrompue).</summary>
		RiftEnd = 4,
		/// <summary>Tether : le crochet part.</summary>
		GrappleStart = 8,
		/// <summary>Tether : le crochet accroche (début de traction).</summary>
		GrappleAttach = 16,
		/// <summary>Tether : la corde lâche (arrivée, saut, annulation, balancier au bout).</summary>
		GrappleRelease = 32,
	}

	/// <summary>
	/// La part des capacités qui touche au déplacement ou aux temps de recharge : exécutée dans <see cref="PlayerMovement.Step"/>, à l'identique
	/// sur le serveur et dans la prédiction du client (pas d'à-coup). Les effets sur le monde (dôme, fumée, frappe, drone…) sont décidés par le serveur
	/// d'après <see cref="PlayerState.Fired"/>.
	/// </summary>
	public static class LegendSim
	{
		/// <summary>Écart vertical entre les pieds et la main qui tire le grappin.</summary>
		public const float GrappleHandHeight = 1.45f;

		/// <summary>Dans le vide : phase de Vesper ou traversée d'une faille (intouchable, ne peut pas tirer).</summary>
		public static bool InVoid(in PlayerState s) => s.RiftDur > 0f || PhaseActive(s);
		public static bool PhaseActive(in PlayerState s) => s.PhaseLeft > 0f && s.PhaseLeft <= Legends.F("legend.vesper.phaseDuration") + 1e-4f;
		/// <summary>Accroché : la corde tire (le déplacement normal est suspendu).</summary>
		public static bool Grappling(in PlayerState s) => s.GrapplePhase == GrapplePhase.Attached;
		/// <summary>Le crochet est sorti (en vol, accroché ou en retour) : corde et crochet visibles.</summary>
		public static bool HookOut(in PlayerState s) => s.GrapplePhase != GrapplePhase.None;
		public static Vec3 Hand(in PlayerState s) => s.Pos + new Vec3(0, GrappleHandHeight, 0);
		public static Vec3 ViewDir(in PlayerInput inp)
		{
			float cp = MathF.Cos(inp.Pitch), sp = MathF.Sin(inp.Pitch), sy = MathF.Sin(inp.Yaw), cy = MathF.Cos(inp.Yaw);
			return new Vec3(-sy * cp, sp, -cy * cp);
		}

		/// <summary>Multiplicateur de vitesse apporté par une capacité en cours.</summary>
		public static float SpeedScale(in PlayerState s)
		{
			float k = 1f;
			if (PhaseActive(s)) k *= Legends.F("legend.vesper.phaseSpeed");
			if (s.RiftOn) k *= Legends.F("legend.vesper.riftSpeed");
			return k;
		}

		private static bool CanAct(Stance st) => st != Stance.Plane && st != Stance.Diving && st != Stance.Downed && st != Stance.Climbing;

		/// <summary>Temps de recharge, charges, ultime ; déclenchement sur appui (Q : tactique, Z : ultime).</summary>
		public static void Tick(ref PlayerState s, in PlayerInput inp, IWorld world, float dt, bool tacPressed, bool ultPressed, bool firePressed = false)
		{
			s.Fired = 0;
			var id = (LegendId)s.Legend;
			if (id == LegendId.None) return;
			// recharge : une charge à la fois
			int maxCharges = Legends.TacticalCharges(id);
			if (s.TacCharges < maxCharges)
			{
				s.TacCd -= dt;
				if (s.TacCd <= 0f)
				{
					s.TacCharges++;
					s.TacCd = s.TacCharges < maxCharges ? Legends.TacticalCooldown(id) : 0f;
				}
			}
			else s.TacCd = 0f;
			if (s.Stance != Stance.Plane && s.Stance != Stance.Diving) s.UltCharge = MathF.Min(1f, s.UltCharge + dt / Legends.UltimateCooldown(id));
			if (s.PhaseLeft > 0f) s.PhaseLeft = MathF.Max(0f, s.PhaseLeft - dt);

			// faille en cours de pose : le chemin parcouru se mesure à chaque tick
			if (s.RiftOn)
			{
				float dx = s.Pos.X - s.RiftLast.X, dy = s.Pos.Y - s.RiftLast.Y, dz = s.Pos.Z - s.RiftLast.Z;
				s.RiftPath += MathF.Sqrt(dx * dx + dy * dy + dz * dz);
				s.RiftLast = s.Pos;
				if (s.RiftPath >= Legends.F("legend.vesper.riftDistance") || !CanAct(s.Stance) || ultPressed)
				{
					s.RiftOn = false;
					s.Fired |= (byte)AbilityFired.RiftEnd;
				}
				ultPressed = false;
			}

			if ((!CanAct(s.Stance) || s.Zip != 0) && HookOut(s)) s.GrapplePhase = GrapplePhase.None;
			if (!CanAct(s.Stance)) { s.UltAiming = false; return; }
			if (id == LegendId.Tether && HookOut(s))
			{
				// second appui pendant la traction : on lâche (comme accroupi ou au tir) ; sinon le crochet avance ou revient
				if (tacPressed && Grappling(s)) Release(ref s);
				else StepHook(ref s, inp, world, dt);
				tacPressed = false;
			}
			// Tether, canon à tyrolienne en main : le tir pose le câble (s'il accroche quelque chose), l'ultime ou une arme annule
			if (s.UltAiming)
			{
				if (s.Zip != 0 || ultPressed || inp.Slot != 0) s.UltAiming = false;
				else if (firePressed && ZiplinePlan(world, s, ViewDir(inp), out _, out _))
				{
					s.UltAiming = false;
					s.UltCharge = 0f;
					s.Fired |= (byte)AbilityFired.Ultimate;
				}
				ultPressed = false;
			}
			if (tacPressed && s.TacCharges > 0 && s.PhaseLeft <= 0f) TryTactical(ref s, inp, world, id);
			if (ultPressed && s.UltCharge >= 1f) TryUltimate(ref s, id);
		}

		private static void Spend(ref PlayerState s, LegendId id, float cooldown)
		{
			bool wasFull = s.TacCharges >= Legends.TacticalCharges(id);
			s.TacCharges--;
			if (wasFull || s.TacCd <= 0f) s.TacCd = cooldown;
			s.Fired |= (byte)AbilityFired.Tactical;
		}

		private static void TryTactical(ref PlayerState s, in PlayerInput inp, IWorld world, LegendId id)
		{
			switch (id)
			{
				case LegendId.Vesper:
					s.PhaseLeft = Legends.F("legend.vesper.phaseDelay") + Legends.F("legend.vesper.phaseDuration");
					Spend(ref s, id, Legends.TacticalCooldown(id));
					break;
				case LegendId.Tether:
				{
					if (s.Zip != 0 || HookOut(s)) return;
					// le crochet part de l'œil, dans l'axe du viseur ; la recharge définitive dépend de la longueur de corde à l'accroche
					s.GrapplePhase = GrapplePhase.Flying;
					s.GrappleAt = s.Pos + new Vec3(0, Sim.EyeFor(s.Stance), 0);
					s.GrappleDir = ViewDir(inp);
					s.GrappleLen = 0f;
					s.GrappleLeft = 0f;
					Spend(ref s, id, Legends.F("legend.tether.grappleMissCooldown"));
					s.Fired |= (byte)AbilityFired.GrappleStart;
					break;
				}
				default:
					Spend(ref s, id, Legends.TacticalCooldown(id));
					break;
			}
		}

		/// <summary>
		/// Le câble que poserait le canon à tyrolienne dans la direction <paramref name="dir"/> : départ au-dessus du joueur (hauteur de poignée),
		/// arrivée sur la première surface à portée (à hauteur de main au-dessus si l'on vise vers le sol). Faux si rien n'est à portée ou si c'est
		/// trop près ; <paramref name="end"/> est alors le bout de la portée (pour l'aperçu). Même calcul pour l'aperçu du client et pour le serveur.
		/// </summary>
		public static bool ZiplinePlan(IWorld world, in PlayerState s, Vec3 dir, out Vec3 start, out Vec3 end)
		{
			var eye = s.Pos + new Vec3(0, Sim.EyeFor(s.Stance), 0);
			float range = Legends.F("legend.tether.zipRange");
			start = s.Pos + new Vec3(0, Sim.ZipHoldHeight, 0);
			if (!world.Raycast(eye, dir, range, out float dist) || dist < 4f)
			{
				end = eye + dir * (dist < 4f && dist > 0f ? dist : range);
				return false;
			}
			var hit = eye + dir * (dist - 0.4f);
			end = new Vec3(hit.X, hit.Y + (dir.Y < -0.3f ? Sim.ZipHoldHeight : 0f), hit.Z);      // vers le sol : l'arrivée est à hauteur de main au-dessus
			return true;
		}

		private static void TryUltimate(ref PlayerState s, LegendId id)
		{
			if (id == LegendId.Tether)
			{
				// le canon passe en main : l'aperçu du câble s'affiche, le tir le pose (voir Tick)
				if (s.Zip == 0) s.UltAiming = true;
				return;
			}
			s.UltCharge = 0f;
			s.Fired |= (byte)AbilityFired.Ultimate;
			if (id == LegendId.Vesper)
			{
				s.RiftOn = true;
				s.RiftStart = s.Pos;
				s.RiftLast = s.Pos;
				s.RiftPath = 0f;
			}
		}

		/// <summary>
		/// Le crochet en vol avance à vitesse fixe et accroche la première surface rencontrée ; au bout de la corde sans rien toucher, il revient
		/// au poignet. En retour : il rejoint la main. Accroché : voir <see cref="StepGrapple"/>.
		/// </summary>
		public static void StepHook(ref PlayerState s, in PlayerInput inp, IWorld world, float dt)
		{
			if (s.GrapplePhase == GrapplePhase.Retracting)
			{
				var hand = Hand(s);
				float k = s.GrappleLeft > dt ? dt / s.GrappleLeft : 1f;
				s.GrappleAt = s.GrappleAt + (hand - s.GrappleAt) * k;
				s.GrappleLeft -= dt;
				if (s.GrappleLeft <= 0f) s.GrapplePhase = GrapplePhase.None;
				return;
			}
			if (s.GrapplePhase != GrapplePhase.Flying) return;
			float range = Legends.F("legend.tether.grappleRange");
			float step = MathF.Max(0f, MathF.Min(Legends.F("legend.tether.grappleHookSpeed") * dt, range - s.GrappleLen));
			if (world.HookRaycast(s.GrappleAt, s.GrappleDir, MathF.Max(step, 0.05f), out float hit))
			{
				var at = s.GrappleAt + s.GrappleDir * MathF.Max(0f, hit - 0.05f);
				// relief interdit (montagnes) : le crochet n'y accroche pas, il revient au poignet
				if (world.Forbidden(at.X, at.Z) && at.Y > world.HeightAt(at.X, at.Z) - 1f && at.Y < world.HeightAt(at.X, at.Z) + 1.5f)
				{
					s.GrappleAt = at;
					s.GrapplePhase = GrapplePhase.Retracting;
					s.GrappleLeft = MathF.Min(0.4f, Legends.F("legend.tether.grappleRange") / (Legends.F("legend.tether.grappleHookSpeed") * 1.5f));
					return;
				}
				Attach(ref s, inp, at);
				return;
			}
			s.GrappleAt = s.GrappleAt + s.GrappleDir * step;
			s.GrappleLen += step;
			if (s.GrappleLen >= range - 1e-3f)
			{
				// raté : le crochet revient au poignet (petite recharge, déjà comptée au départ)
				s.GrapplePhase = GrapplePhase.Retracting;
				s.GrappleLeft = MathF.Min(0.4f, range / (Legends.F("legend.tether.grappleHookSpeed") * 1.5f));
			}
		}

		private static void Attach(ref PlayerState s, in PlayerInput inp, Vec3 at)
		{
			var rope = at - Hand(s);
			float len = rope.Length();
			s.GrapplePhase = GrapplePhase.Attached;
			s.GrappleAt = at;
			s.GrappleLen = MathF.Max(Legends.F("legend.tether.grappleArrive"), len);
			s.GrappleLeft = Legends.F("legend.tether.grappleTime");
			// sens de départ, à plat : la corde lâche quand on a tourné de l'angle réglé autour du point
			var view = ViewDir(inp);
			var flat = new Vec3(rope.X, 0, rope.Z);
			float fl = flat.Length();
			s.GrappleDir = fl > 0.3f ? flat / fl : Normalized(new Vec3(view.X, 0, view.Z));
			// recharge selon la longueur de corde : accroche proche, recharge courte
			float range = Legends.F("legend.tether.grappleRange");
			float lo = Legends.F("legend.tether.grappleCooldownMin"), hi = Legends.F("legend.tether.grappleCooldownMax");
			if (s.TacCharges < Legends.TacticalCharges(LegendId.Tether)) s.TacCd = lo + (hi - lo) * Math.Clamp(len / range, 0f, 1f);
			// petite poussée dans l'axe visé
			s.Vel = s.Vel + view * Legends.F("legend.tether.grappleAttachPush");
			// on décolle franchement
			if (s.OnGround || s.Vel.Y < Legends.F("legend.tether.grappleLift"))
				s.Vel = new Vec3(s.Vel.X, MathF.Max(s.Vel.Y, Legends.F("legend.tether.grappleLift")), s.Vel.Z);
			s.OnGround = false;
			if (s.Stance == Stance.Sliding || s.Stance == Stance.Crouching) s.Stance = Stance.Standing;
			s.Fired |= (byte)AbilityFired.GrappleAttach;
		}

		private static Vec3 Normalized(Vec3 v)
		{
			float l = v.Length();
			return l > 1e-5f ? v / l : new Vec3(0, 0, -1);
		}

		/// <summary>La corde lâche : l'élan est gardé, le crochet revient au poignet.</summary>
		public static void Release(ref PlayerState s)
		{
			s.GrapplePhase = GrapplePhase.Retracting;
			s.GrappleLeft = 0.25f;
			s.OnGround = false;
			s.Launched = true;          // l'élan est gardé en l'air jusqu'à l'atterrissage
			s.Fired |= (byte)AbilityFired.GrappleRelease;
		}

		/// <summary>
		/// Accroché : la corde se raccourcit et tire vers le point. En regardant le point, traction franche ; en regardant ailleurs, la traction
		/// faiblit et la corde sert de balancier (la vitesse qui éloigne du point au-delà de la longueur de corde est annulée, on accélère vers
		/// où l'on regarde). La corde lâche, élan gardé : à l'arrivée, au bout de la durée maximale, après avoir tourné de l'angle réglé autour
		/// du point, au saut (élan bonus juste après l'accroche), accroupi, au tir, ou au second appui sur la tactique.
		/// </summary>
		public static void StepGrapple(ref PlayerState s, in PlayerInput inp, IWorld world, float dt, bool jumpPressed, bool crouchPressed, bool firePressed)
		{
			float maxTime = Legends.F("legend.tether.grappleTime");
			float elapsed = maxTime - s.GrappleLeft;
			s.GrappleLeft -= dt;
			var to = s.GrappleAt - Hand(s);
			float dist = to.Length();
			var rope = dist > 1e-4f ? to / dist : new Vec3(0, 1, 0);
			var v = s.Vel;
			float arrive = Legends.F("legend.tether.grappleArrive");

			if (jumpPressed)
			{
				float vy = MathF.Max(v.Y, Sim.JumpSpeed);
				if (elapsed <= Legends.F("legend.tether.grappleJumpWindow"))
				{
					float boost = Legends.F("legend.tether.grappleJumpBoost");
					v = v + Normalized(new Vec3(rope.X, 0, rope.Z)) * boost;
					vy += boost * 0.5f;
				}
				s.Vel = new Vec3(v.X, vy, v.Z);
				Release(ref s);
				return;
			}
			var flat = new Vec3(to.X, 0, to.Z);
			float flatLen = flat.Length();
			float releaseCos = MathF.Cos(Legends.F("legend.tether.grappleReleaseAngle") * MathF.PI / 180f);
			bool swungPast = flatLen > 0.6f && (flat / flatLen).Dot(s.GrappleDir) < releaseCos;
			// arrivée : le point d'accroche touche le corps (des pieds à la main), pas seulement la main — un crochet planté au sol compte aussi
			float footY = s.Pos.Y + 0.2f, handY = s.Pos.Y + GrappleHandHeight;
			float cy = Math.Clamp(s.GrappleAt.Y, footY, handY);
			var near = new Vec3(s.Pos.X, cy, s.Pos.Z);
			// en regardant ailleurs, on frôle le point sans lâcher : la corde se retend et on tourne autour
			bool arrived = (s.GrappleAt - near).Length() < arrive && ViewDir(inp).Dot(rope) > 0.5f;
			if (crouchPressed || firePressed || s.GrappleLeft <= 0f || swungPast || arrived)
			{
				// arrivée sous un rebord : petit coup de pouce vers le haut pour passer par-dessus
				if (arrived && to.Y > 0.3f) s.Vel = new Vec3(v.X, MathF.Max(v.Y, 4.5f), v.Z);
				// fin de balancier : on est lancé, en cloche
				if (swungPast)
				{
					float k = Legends.F("legend.tether.grappleReleaseBoost");
					s.Vel = new Vec3(v.X * k, MathF.Max(v.Y, 0f) + Legends.F("legend.tether.grappleReleaseLift"), v.Z * k);
				}
				Release(ref s);
				return;
			}

			var view = ViewDir(inp);
			float align = Math.Clamp(view.Dot(rope), 0f, 1f);
			float pullMin = Math.Clamp(Legends.F("legend.tether.grapplePullMin"), 0f, 1f);
			float f = pullMin + (1f - pullMin) * align * align;
			float pullSpeed = Legends.F("legend.tether.grapplePullSpeed");
			// la corde rentre ; en regardant ailleurs, pas en dessous du rayon de balancier : on tourne autour du point (l'élan grandit en raccourcissant)
			float minLen = align > 0.75f ? arrive * 0.5f : MathF.Max(arrive * 0.5f, Legends.F("legend.tether.grappleSwingRadius"));
			s.GrappleLen = MathF.Max(MathF.Min(minLen, s.GrappleLen), MathF.Min(s.GrappleLen, dist) - pullSpeed * f * dt);
			// traction le long de la corde (plus de traction une fois au rayon de balancier : la corde tient seulement)
			float vr = v.Dot(rope), target = dist > minLen + 0.3f ? pullSpeed * f : 0f;
			if (vr < target) v = v + rope * (MathF.Min(target, vr + Legends.F("legend.tether.grapplePullAccel") * dt) - vr);
			// balancier : accélération vers où l'on regarde, perpendiculaire à la corde
			var side = view - rope * view.Dot(rope);
			float sl = side.Length();
			if (sl > 0.05f) v = v + side / sl * (Legends.F("legend.tether.grappleSwingAccel") * (1f - align) * dt);
			v = new Vec3(v.X, v.Y - Sim.Gravity * Legends.F("legend.tether.grappleGravity") * dt, v.Z);
			// corde tendue : on ne s'éloigne pas du point au-delà de sa longueur
			if (dist >= s.GrappleLen - 0.02f)
			{
				vr = v.Dot(rope);
				if (vr < 0f) v = v - rope * vr;
				// trop loin (la corde vient de rentrer) : on rattrape, sans dépasser la vitesse de traction
				float need = MathF.Min(pullSpeed, (dist - s.GrappleLen) / dt * 0.5f);
				if (dist > s.GrappleLen + 0.05f && vr < need) v = v + rope * (need - MathF.Max(vr, 0f));
			}
			float vmax = Legends.F("legend.tether.grappleMaxSpeed"), vl = v.Length();
			if (vl > vmax) v = v * (vmax / vl);
			s.OnGround = false;
			if (s.Stance != Stance.Standing) s.Stance = Stance.Standing;
			PlayerMovement.Integrate(ref s, new Vec3(v.X, 0, v.Z), v.Y, world, dt);
		}
	}
}
