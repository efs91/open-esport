using System;
using System.Collections.Generic;
using System.Linq;
using LiteNetLib;
using OpenEsport.Core;

namespace OpenEsport.Server
{
	/// <summary>
	/// Légendes (partie lancée avec l'option <see cref="ServerOptions.Legends"/>) : chaque joueur a la sienne, avec une tactique (Q) et un ultime (Z).
	/// La simulation partagée (<see cref="LegendSim"/>) gère les recharges et ce qui touche au déplacement ; ici le serveur pose les objets
	/// (failles, dômes, fumées, frappes, tyroliennes, drones, murs, capsules), décide de leurs effets et les envoie aux clients proches.
	/// </summary>
	public sealed partial class GameServer
	{
		private const int GadgetCapacity = 96;
		private const float GadgetViewRange = 260f;

		private sealed class Gadget
		{
			public bool Active;
			public ushort Id;
			public GadgetKind Kind;
			public ServerPlayer Owner;
			public byte Team;
			public Vec3 Pos, Pos2;
			/// <summary>Faille : le chemin fait par Vesper en la posant.</summary>
			public Vec3[] Route;
			public float Radius, Life, LifeMax, Timer, Health, HealthMax;
			/// <summary>Frappe : obus restants ; feu roulant : rang suivant ; tyrolienne : emplacement du câble.</summary>
			public int Count, Slot = -1;
			/// <summary>Mur de réanimation : le coéquipier relevé.</summary>
			public ServerPlayer Target;
		}

		private readonly Gadget[] _gadgets = CreateGadgets();
		private ushort _gadgetSeq;
		private readonly List<GadgetInfo> _gadgetView = new List<GadgetInfo>(GadgetCapacity);
		private readonly List<GadgetInfo> _gadgetSend = new List<GadgetInfo>(Messages.MaxGadgetsPerMessage);
		private bool _gadgetsWereSent;

		private static Gadget[] CreateGadgets() { var a = new Gadget[GadgetCapacity]; for (int i = 0; i < a.Length; i++) a[i] = new Gadget(); return a; }

		/// <summary>Partie avec légendes ?</summary>
		public bool LegendsOn => _opt.Legends;

		/// <summary>La légende d'un joueur qui entre : celle qu'il a choisie, sinon une au hasard ; aucune si la partie se joue sans légendes.</summary>
		/// <summary>
		/// Légende d'un joueur qui arrive (ou d'un bot ajouté) : avant le départ, aucune (elle se choisit pendant la phase de choix) ;
		/// en cours de partie, celle demandée si aucun coéquipier ne la joue, sinon une libre au hasard.
		/// </summary>
		private byte ChooseLegend(byte requested, byte team, ServerPlayer self)
		{
			if (!_opt.Legends) return 0;
			if (Phased && (Phase == MatchPhase.Lobby || Phase == MatchPhase.Picking)) return 0;
			return Core.Legends.Valid(requested) && !LegendTaken(team, requested, self) ? requested : FreeLegend(team, self);
		}

		// ------------------------------------------------------------------ choix des légendes (une légende au plus une fois par équipe)

		/// <summary>Vrai si un autre joueur de l'équipe joue déjà cette légende. Une équipe plus nombreuse que les légendes peut en jouer une en double.</summary>
		private bool LegendTaken(byte team, byte legend, ServerPlayer self)
		{
			int members = 0; bool taken = false;
			foreach (var q in _players)
			{
				if (q.Team != team) continue;
				if (q != self) members++;
				if (q != self && q.Legend == legend) taken = true;
			}
			return taken && members < Core.Legends.Count;
		}

		/// <summary>Une légende que personne de l'équipe ne joue, au hasard (la seule qui reste s'il n'y en a qu'une).</summary>
		private byte FreeLegend(byte team, ServerPlayer self)
		{
			var free = new List<byte>();
			for (byte id = 1; id <= Core.Legends.Count; id++) if (!LegendTaken(team, id, self)) free.Add(id);
			return free.Count > 0 ? free[_rng.Next(free.Count)] : (byte)(1 + _rng.Next(Core.Legends.Count));
		}

		/// <summary>Fin de la salle d'attente d'une partie avec légendes : bots ajoutés, personne n'a de légende, le compte à rebours du choix commence.</summary>
		private void BeginLegendPick()
		{
			Phase = MatchPhase.Picking;
			FillBots();
			foreach (var p in _players) { p.Legend = 0; p.LegendKept = false; }
			_countdown = _opt.LegendPickSeconds;
			_botLegendsPicked = false;
			Log($"Choix des légendes : {_opt.LegendPickSeconds:F0} s au plus ({_humans.Count} humain(s), {BotCount} bot(s))");
			BroadcastRoster();
			SendStatusToAll();
		}

		private bool _botLegendsPicked;

		/// <summary>
		/// Dès que tous les vrais joueurs ont choisi, les bots choisissent et le compte à rebours est ramené à <see cref="ServerOptions.LegendPickFinalSeconds"/>
		/// s'il restait plus ; la partie démarre à la fin du compte à rebours.
		/// </summary>
		private void TickLegendPick(float dt)
		{
			_countdown -= dt;
			if (!_botLegendsPicked)
			{
				bool allPicked = true;
				foreach (var h in _humans) if (h.Legend == 0) { allPicked = false; break; }
				if (allPicked)
				{
					_botLegendsPicked = true;
					foreach (var p in _players) if (p.IsBot && p.Legend == 0) p.Legend = FreeLegend(p.Team, p);
					if (_countdown > _opt.LegendPickFinalSeconds) _countdown = _opt.LegendPickFinalSeconds;
					BroadcastRoster();
					SendStatusToAll();
				}
			}
			if (_countdown <= 0f) EndLegendPick();
		}

		/// <summary>Clic sur une légende : elle est prise si aucun coéquipier ne l'a (on peut en changer, jusqu'à la fin du compte à rebours) ; 0 annule le choix.</summary>
		private void PickLegend(ServerPlayer p, byte legend)
		{
			if (Phase != MatchPhase.Picking || p.IsBot || _countdown <= 0f) return;
			if (legend == 0) { if (p.Legend != 0) { p.Legend = 0; BroadcastRoster(); } return; }
			if (!Core.Legends.Valid(legend) || p.Legend == legend || LegendTaken(p.Team, legend, p)) return;
			p.Legend = legend;
			p.LegendKept = false;
			BroadcastRoster();
		}

		/// <summary>Fin du choix : les joueurs sans légende en reçoivent une libre au hasard, puis les bots ; la partie démarre.</summary>
		private void EndLegendPick()
		{
			foreach (var p in _players) if (!p.IsBot && p.Legend == 0) p.Legend = FreeLegend(p.Team, p);
			foreach (var p in _players) if (p.IsBot && p.Legend == 0) p.Legend = FreeLegend(p.Team, p);
			foreach (var p in _players) p.LegendKept = false;
			Log($"Légendes choisies ({Math.Max(0, (int)Math.Ceiling(_countdown))} s restantes) : " + string.Join(", ", _players.Select(p => $"{p.Name}={(LegendId)p.Legend}")));
			_countdown = -1f;
			BeginPresentation();
		}

		/// <summary>
		/// Avant chaque tick du joueur : son état porte sa légende. Les réapparitions et les véhicules remettent l'état à zéro : on y remet la légende,
		/// avec les charges et l'ultime gardés du tick précédent.
		/// </summary>
		private void SyncLegend(ServerPlayer p)
		{
			if (p.Legend == 0) { if (p.State.Legend != 0) p.State.Legend = 0; return; }
			if (p.State.Legend == p.Legend) return;
			var id = (LegendId)p.Legend;
			if (!p.LegendKept) { p.KeptCharges = (byte)Core.Legends.TacticalCharges(id); p.KeptTacCd = 0f; p.KeptUlt = 0.2f; p.LegendKept = true; }
			p.State.Legend = p.Legend;
			p.State.TacCharges = p.KeptCharges;
			p.State.TacCd = p.KeptTacCd;
			p.State.UltCharge = p.KeptUlt;
			p.State.PhaseLeft = 0f; p.State.GrapplePhase = GrapplePhase.None; p.State.RiftOn = false; p.State.UltAiming = false;
		}

		/// <summary>Après un tick de déplacement : on garde les recharges, puis on fait ce que la simulation vient de déclencher.</summary>
		private void AfterLegendStep(ServerPlayer p)
		{
			if (p.Legend == 0) return;
			p.KeptCharges = p.State.TacCharges; p.KeptTacCd = p.State.TacCd; p.KeptUlt = p.State.UltCharge;
			var fired = (AbilityFired)p.State.Fired;
			if (fired == AbilityFired.None) return;
			if (Phased && Phase != MatchPhase.Playing)
			{
				// salle d'attente : rien ne se pose (la recharge reste due, pour ne pas jouer avec)
				if ((fired & AbilityFired.Ultimate) != 0) { p.State.UltCharge = 1f; p.KeptUlt = 1f; p.State.RiftOn = false; }
				return;
			}
			var def = Core.Legends.Get(p.Legend);
			if ((fired & AbilityFired.Tactical) != 0) UseTactical(p, def.Tactical);
			if ((fired & AbilityFired.Ultimate) != 0)
			{
				UseUltimate(p, def.Ultimate);
				if (def.Ultimate == AbilityKind.Zipline) p.FireLock = true;        // le clic qui pose le câble ne tire pas : l'arme attend qu'on relâche
			}
			if ((fired & AbilityFired.RiftEnd) != 0) CloseRift(p);
		}

		/// <summary>Direction du regard du joueur.</summary>
		private static Vec3 LookDir(ServerPlayer p)
		{
			var inp = p.LastInput;
			float cp = MathF.Cos(inp.Pitch), sp = MathF.Sin(inp.Pitch), sy = MathF.Sin(inp.Yaw), cy = MathF.Cos(inp.Yaw);
			return new Vec3(-sy * cp, sp, -cy * cp);
		}

		private void UseTactical(ServerPlayer p, AbilityKind kind)
		{
			p.UseId = 0;           // une capacité interrompt un soin
			switch (kind)
			{
				case AbilityKind.Phase: Log($"{p.Name} entre dans le vide"); break;
				case AbilityKind.Dome: ThrowAbility(p, AbilityKind.Dome, 5, 14f, 0.35f); break;
				case AbilityKind.Smoke: ThrowAbility(p, AbilityKind.Smoke, 6, 42f, 0.08f); break;
				case AbilityKind.HealDrone: SpawnDrone(p); break;
				case AbilityKind.Grapple: break;      // tout se passe dans la simulation partagée
			}
		}

		private void UseUltimate(ServerPlayer p, AbilityKind kind)
		{
			p.UseId = 0;
			switch (kind)
			{
				case AbilityKind.Rift:
				{
					var g = NewGadget(GadgetKind.RiftAnchor, p, p.State.Pos);
					if (g != null) { g.Life = g.LifeMax = 120f; p.RiftAnchorId = g.Id; p.RiftTrail.Clear(); p.RiftTrail.Add(p.State.Pos); }
					break;
				}
				case AbilityKind.Strike: ThrowAbility(p, AbilityKind.Strike, 7, 22f, 0.25f); break;
				case AbilityKind.Barrage: ThrowAbility(p, AbilityKind.Barrage, 8, 22f, 0.25f); break;
				case AbilityKind.SupplyPod: ThrowAbility(p, AbilityKind.SupplyPod, 9, 18f, 0.3f); break;
				case AbilityKind.Zipline: FireZipline(p); break;
			}
			Log($"{p.Name} lance son ultime ({kind})");
		}

		// ------------------------------------------------------------------ objets

		private Gadget NewGadget(GadgetKind kind, ServerPlayer owner, Vec3 pos)
		{
			foreach (var g in _gadgets)
			{
				if (g.Active) continue;
				g.Active = true; g.Id = (ushort)(++_gadgetSeq == 0 ? ++_gadgetSeq : _gadgetSeq); g.Kind = kind; g.Owner = owner; g.Team = owner?.Team ?? 255;
				g.Pos = pos; g.Pos2 = pos; g.Radius = 0f; g.Life = g.LifeMax = 10f; g.Timer = 0f; g.Health = g.HealthMax = 0f; g.Count = 0; g.Slot = -1; g.Target = null;
				return g;
			}
			return null;
		}

		private void RemoveGadget(Gadget g)
		{
			if (!g.Active) return;
			g.Active = false;
			if (g.Kind == GadgetKind.Rift) _world.ClearRift(g.Id);
			if (g.Kind == GadgetKind.Zipline && g.Slot >= 0)
			{
				_world.ClearExtraZip(g.Slot);
				// ceux qui glissaient sur ce câble le lâchent
				int line = _world.ExtraZipIndex(g.Slot) + 1;
				foreach (var q in _players) if (q.State.Zip == line) { q.State.Zip = 0; q.State.Stance = Stance.Standing; q.State.OnGround = false; }
			}
		}

		private void ClearGadgets()
		{
			_shells.Clear();
			foreach (var g in _gadgets) RemoveGadget(g);
			foreach (var p in _players) { p.LegendKept = false; p.RiftAnchorId = 0; }
		}

		/// <summary>Lance la cartouche d'une capacité (dôme, fumigène, balises) : elle vole comme une grenade et agit en touchant le sol ou un mur.</summary>
		private void ThrowAbility(ServerPlayer p, AbilityKind ability, byte netKind, float speed, float upBias)
		{
			int slot = -1;
			for (int i = 0; i < _grenades.Length; i++) if (!_grenades[i].Active) { slot = i; break; }
			if (slot < 0) return;
			var fwd = LookDir(p);
			Vec3 eye = p.State.Pos + new Vec3(0, Sim.EyeFor(p.State.Stance), 0);
			Vec3 dir = (fwd + new Vec3(0, upBias, 0)).Normalized();
			Vec3 origin = eye + fwd * 0.5f;
			if (_world.Raycast(eye, fwd, 0.5f, out _)) origin = eye;
			_grenades[slot] = new Grenade
			{
				Active = true, Id = NextGrenadeId(), Def = AbilityShellDef, Owner = p, Pos = origin, Vel = dir * speed + new Vec3(p.State.Vel.X * 0.5f, 0f, p.State.Vel.Z * 0.5f),
				Ability = ability, NetKind = netKind,
			};
		}

		/// <summary>Cartouches des capacités : pas de délai d'explosion (elles agissent au premier contact), pas d'effet de grenade.</summary>
		private static readonly GrenadeDef AbilityShellDef = new GrenadeDef { Id = ItemIds.GrenadeFrag, Effect = GrenadeEffect.Blast, Fuse = 8f, Radius = 0.5f, OnImpact = true };

		/// <summary>La cartouche touche : la capacité se déploie au sol sous le point d'impact.</summary>
		private void AbilityLanded(ServerPlayer owner, AbilityKind ability, Vec3 hit, Vec3 vel)
		{
			if (owner == null) return;
			float ground = _world.GroundAt(hit.X, hit.Z, hit.Y + 0.3f, 1.5f);
			var floor = new Vec3(hit.X, MathF.Abs(ground - hit.Y) < 3f ? ground : hit.Y, hit.Z);
			switch (ability)
			{
				case AbilityKind.Dome:
				{
					var g = NewGadget(GadgetKind.Dome, owner, floor);
					if (g == null) return;
					g.Radius = Core.Legends.F("legend.halden.domeRadius");
					g.Life = g.LifeMax = Core.Legends.F("legend.halden.domeDuration");
					break;
				}
				case AbilityKind.Smoke:
				{
					// trois nuages en ligne, dans le sens du tir
					var d = new Vec3(vel.X, 0f, vel.Z);
					var u = d.LengthSquared() > 0.01f ? d.Normalized() : new Vec3(0, 0, -1);
					float r = Core.Legends.F("legend.kestrel.smokeRadius");
					for (int k = -1; k <= 1; k++)
					{
						var c = floor + u * (k * r * 1.3f);
						float gy = _world.GroundAt(c.X, c.Z, c.Y + 1f, 2f);
						var g = NewGadget(GadgetKind.Smoke, owner, new Vec3(c.X, gy, c.Z));
						if (g == null) return;
						g.Radius = r;
						g.Life = g.LifeMax = Core.Legends.F("legend.kestrel.smokeDuration");
					}
					BroadcastExplosion(GadgetBurstKind, floor);
					break;
				}
				case AbilityKind.Strike:
				{
					var g = NewGadget(GadgetKind.Strike, owner, floor);
					if (g == null) return;
					g.Radius = Core.Legends.F("legend.halden.strikeRadius");
					g.Timer = Core.Legends.F("legend.halden.strikeDelay");
					g.Count = Math.Max(1, (int)Core.Legends.F("legend.halden.strikeShells"));
					g.Life = g.LifeMax = g.Timer + Core.Legends.F("legend.halden.strikeDuration") + 1f;
					break;
				}
				case AbilityKind.Barrage:
				{
					var d = new Vec3(floor.X - owner.State.Pos.X, 0f, floor.Z - owner.State.Pos.Z);
					var u = d.LengthSquared() > 0.25f ? d.Normalized() : new Vec3(-MathF.Sin(owner.Yaw), 0f, -MathF.Cos(owner.Yaw));
					var g = NewGadget(GadgetKind.Barrage, owner, floor);
					if (g == null) return;
					g.Pos2 = floor + u * Core.Legends.F("legend.kestrel.barrageLength");
					g.Radius = Core.Legends.F("legend.kestrel.barrageWidth") * 0.5f;
					g.Timer = Core.Legends.F("legend.kestrel.barrageDelay");
					g.Count = 0;
					int rows = Math.Max(1, (int)Core.Legends.F("legend.kestrel.barrageRows"));
					g.Life = g.LifeMax = g.Timer + rows * Core.Legends.F("legend.kestrel.barrageInterval") + 1f;
					break;
				}
				case AbilityKind.SupplyPod:
				{
					var g = NewGadget(GadgetKind.SupplyPod, owner, floor);
					if (g == null) return;
					g.Timer = g.Life = g.LifeMax = Core.Legends.F("legend.solace.podDelay");
					g.Radius = 1.2f;
					break;
				}
			}
		}

		/// <summary>Numéro d'explosion « bouffée » (fumigène) : le client fait un petit nuage, pas de dégâts.</summary>
		public const byte GadgetBurstKind = 20;

		/// <summary>
		/// Le joueur suivi par le drone : le coéquipier visé (à portée et en vue), sinon Solace elle-même. Un bot l'envoie au coéquipier
		/// le plus blessé près de lui.
		/// </summary>
		private ServerPlayer DroneTarget(ServerPlayer p)
		{
			float range = Core.Legends.F("legend.solace.droneRange");
			var eye = p.State.Pos + new Vec3(0, Sim.EyeFor(p.State.Stance), 0);
			var dir = LookDir(p);
			ServerPlayer best = null; float bestScore = float.MaxValue;
			foreach (var q in _players)
			{
				if (q == p || !q.Alive || q.Team != p.Team || q.State.Stance == Stance.Plane) continue;
				var to = q.State.Pos + new Vec3(0, 1.1f, 0) - eye;
				float d = to.Length();
				if (d > range || d < 0.5f) continue;
				if (_world.Raycast(eye, to / d, d, out float wall) && wall < d - 0.5f) continue;
				float score;
				if (p.IsBot) score = q.Health + d * 0.5f;                       // le plus blessé, de préférence proche
				else
				{
					float off = (to - dir * to.Dot(dir)).Length();           // écart au viseur, en mètres
					if (to.Dot(dir) <= 0f || off > 1.2f + d * 0.04f) continue;
					score = off;
				}
				if (score < bestScore) { bestScore = score; best = q; }
			}
			if (p.IsBot && best != null && best.Health >= 90f && p.Health < best.Health) best = null;      // personne n'en a plus besoin que lui
			return best ?? p;
		}

		private void SpawnDrone(ServerPlayer p)
		{
			var fwd = new Vec3(-MathF.Sin(p.Yaw), 0f, -MathF.Cos(p.Yaw));
			var at = p.State.Pos + fwd * 1.5f;
			if (_world.Raycast(p.State.Pos + new Vec3(0, 1.2f, 0), fwd, 1.6f, out _)) at = p.State.Pos;
			float ground = _world.GroundAt(at.X, at.Z, at.Y + 0.5f, 1.5f);
			var g = NewGadget(GadgetKind.HealDrone, p, new Vec3(at.X, ground + 1.6f, at.Z));
			if (g == null) return;
			g.Radius = Core.Legends.F("legend.solace.droneRadius");
			g.Life = g.LifeMax = Core.Legends.F("legend.solace.droneDuration");
			g.Target = DroneTarget(p);
			if (g.Target != p) Log($"{p.Name} envoie son drone sur {g.Target.Name}");
		}

		private void FireZipline(ServerPlayer p)
		{
			int slot = -1;
			for (int i = 0; i < StaticWorld.ExtraZipSlots; i++)
			{
				if (_world.HasExtraZip(i)) continue;
				bool used = false;
				foreach (var g in _gadgets) if (g.Active && g.Kind == GadgetKind.Zipline && g.Slot == i) { used = true; break; }
				if (!used) { slot = i; break; }
			}
			// le câble que montrait l'aperçu ; rien à portée (ou plus de place) : l'ultime n'est pas dépensé
			if (slot < 0 || !LegendSim.ZiplinePlan(_world, p.State, LookDir(p), out var start, out var end)) { p.State.UltCharge = 1f; p.KeptUlt = 1f; return; }
			var z = NewGadget(GadgetKind.Zipline, p, start);
			if (z == null) return;
			z.Pos2 = end; z.Slot = slot;
			z.Life = z.LifeMax = Core.Legends.F("legend.tether.zipDuration");
			_world.SetExtraZip(slot, start, end);
		}

		/// <summary>Vesper referme sa faille : un téléporteur dans chaque sens, entre le départ et l'endroit où elle se trouve.</summary>
		private void CloseRift(ServerPlayer p)
		{
			foreach (var g in _gadgets) if (g.Active && g.Kind == GadgetKind.RiftAnchor && g.Id == p.RiftAnchorId) RemoveGadget(g);
			p.RiftAnchorId = 0;
			var a = p.State.RiftStart; var b = p.State.Pos;
			if (Vec3.Distance(a, b) < 4f || (Phased && Phase != MatchPhase.Playing)) return;      // trop court : rien
			var r = NewGadget(GadgetKind.Rift, p, a);
			if (r == null) return;
			r.Pos2 = b;
			r.Radius = Core.Legends.F("legend.vesper.riftRadius");
			r.Life = r.LifeMax = Core.Legends.F("legend.vesper.riftDuration");
			p.RiftTrail.Add(b);
			r.Route = Resample(p.RiftTrail, a, GadgetInfo.MaxRoute);
			p.RiftTrail.Clear();
			_world.SetRift(r.Id, a, b, r.Radius, r.Route);
		}

		/// <summary>Le chemin, ramené à au plus <paramref name="max"/> points également espacés (du départ <paramref name="start"/> à la fin).</summary>
		private static Vec3[] Resample(List<Vec3> trail, Vec3 start, int max)
		{
			var pts = new List<Vec3> { start };
			foreach (var q in trail) if (Vec3.Distance(pts[^1], q) > 0.05f) pts.Add(q);
			if (pts.Count < 2) return null;
			var cum = new float[pts.Count];
			for (int i = 1; i < pts.Count; i++) cum[i] = cum[i - 1] + Vec3.Distance(pts[i - 1], pts[i]);
			float total = cum[^1];
			int n = Math.Clamp((int)MathF.Ceiling(total / 1.5f) + 1, 2, max);
			var res = new Vec3[n];
			int j = 1;
			for (int k = 0; k < n; k++)
			{
				float d = total * k / (n - 1);
				while (j < pts.Count - 1 && cum[j] < d) j++;
				float seg = cum[j] - cum[j - 1];
				res[k] = Vec3.Lerp(pts[j - 1], pts[j], seg > 1e-4f ? Math.Clamp((d - cum[j - 1]) / seg, 0f, 1f) : 1f);
			}
			return res;
		}

		// ------------------------------------------------------------------ simulation des objets

		private void StepGadgets(float dt)
		{
			StepShells(dt);
			foreach (var g in _gadgets)
			{
				if (!g.Active) continue;
				g.Life -= dt;
				switch (g.Kind)
				{
					case GadgetKind.RiftAnchor:
						if (g.Owner == null || !g.Owner.State.RiftOn) g.Life = 0f;
						else
						{
							// on retient le chemin de Vesper : la faille le refera
							var trail = g.Owner.RiftTrail;
							if (trail.Count == 0 || Vec3.Distance(trail[^1], g.Owner.State.Pos) >= 1f) { if (trail.Count < 2000) trail.Add(g.Owner.State.Pos); }
						}
						break;
					case GadgetKind.Strike: StepStrike(g, dt); break;
					case GadgetKind.Barrage: StepBarrage(g, dt); break;
					case GadgetKind.HealDrone: StepDrone(g, dt); break;
					case GadgetKind.SupplyPod:
						g.Timer -= dt;
						if (g.Timer <= 0f) { LandPod(g); g.Life = 0f; }
						break;
					case GadgetKind.ReviveWall:
						if (g.Health <= 0f || g.Target == null || !g.Target.Alive || !g.Target.Downed || g.Owner == null || g.Owner.ReviveTarget != g.Target) g.Life = 0f;
						break;
				}
				if (g.Life <= 0f) RemoveGadget(g);
			}
			// grappins des autres joueurs : un câble visible tant que la traction dure
			if (_tick % 3 == 0) BroadcastGadgets();
		}

		private void StepStrike(Gadget g, float dt)
		{
			g.Timer -= dt;
			if (g.Timer > 0f || g.Count <= 0) return;
			float duration = MathF.Max(0.1f, Core.Legends.F("legend.halden.strikeDuration"));
			int total = Math.Max(1, (int)Core.Legends.F("legend.halden.strikeShells"));
			// obus répartis sur la durée : autant par tick qu'il en faut pour finir à temps
			float rate = total / duration;
			g.Health += rate * dt;          // accumulateur d'obus à tirer
			while (g.Health >= 1f && g.Count > 0)
			{
				g.Health -= 1f; g.Count--;
				double a = _rng.NextDouble() * Math.PI * 2, d = Math.Sqrt(_rng.NextDouble()) * g.Radius;
				var at = new Vec3(g.Pos.X + (float)(Math.Cos(a) * d), 0f, g.Pos.Z + (float)(Math.Sin(a) * d));
				at = new Vec3(at.X, _world.GroundAt(at.X, at.Z, g.Pos.Y + 20f, 40f), at.Z);
				Shell(g.Owner, at, Core.Legends.F("legend.halden.strikeDamage"), Core.Legends.F("legend.halden.strikeBlast"), false);
			}
		}

		private void StepBarrage(Gadget g, float dt)
		{
			g.Timer -= dt;
			if (g.Timer > 0f) return;
			int rows = Math.Max(1, (int)Core.Legends.F("legend.kestrel.barrageRows"));
			if (g.Count >= rows) return;
			g.Timer = Core.Legends.F("legend.kestrel.barrageInterval");
			int perRow = Math.Max(1, (int)Core.Legends.F("legend.kestrel.barragePerRow"));
			var along = g.Pos2 - g.Pos;
			var side = new Vec3(-along.Z, 0f, along.X).Normalized();
			float t = (g.Count + 0.5f) / rows;
			var center = g.Pos + along * t;
			for (int k = 0; k < perRow; k++)
			{
				float s = perRow == 1 ? 0f : (k / (float)(perRow - 1) * 2f - 1f) * g.Radius;
				float jitter = (float)(_rng.NextDouble() - 0.5) * 3f;
				var at = center + side * s + along.Normalized() * jitter;
				at = new Vec3(at.X, _world.GroundAt(at.X, at.Z, center.Y + 25f, 50f), at.Z);
				Shell(g.Owner, at, Core.Legends.F("legend.kestrel.barrageDamage"), Core.Legends.F("legend.kestrel.barrageBlast"), true);
			}
			g.Count++;
		}

		/// <summary>Un obus part : il est annoncé tout de suite (le client fait tomber le missile), l'impact et les dégâts viennent après la chute.</summary>
		private void Shell(ServerPlayer owner, Vec3 at, float damage, float radius, bool kestrel)
		{
			BroadcastExplosion(kestrel ? Airstrike.KestrelIncoming : Airstrike.HaldenIncoming, at);
			_shells.Add(new PendingShell { Owner = owner, At = at, Damage = damage, Radius = radius, Kestrel = kestrel, Left = Airstrike.FallSeconds });
		}

		private sealed class PendingShell { public ServerPlayer Owner; public Vec3 At; public float Damage, Radius, Left; public bool Kestrel; }
		private readonly List<PendingShell> _shells = new();

		/// <summary>Chaque tick : les missiles arrivés explosent.</summary>
		private void StepShells(float dt)
		{
			for (int i = _shells.Count - 1; i >= 0; i--)
			{
				var sh = _shells[i];
				sh.Left -= dt;
				if (sh.Left > 0f) continue;
				_shells.RemoveAt(i);
				BroadcastExplosion(sh.Kestrel ? Airstrike.KestrelImpact : Airstrike.HaldenImpact, sh.At);
				Blast(sh.Owner, new GrenadeDef { Id = ItemIds.GrenadeFrag, Effect = GrenadeEffect.Blast, Radius = sh.Radius, Damage = sh.Damage }, sh.At);
			}
		}

		private void StepDrone(Gadget g, float dt)
		{
			// il suit son joueur (au-dessus de lui, un peu en retrait) ; s'il meurt, il revient à Solace, puis reste sur place
			if (g.Target == null || !g.Target.Alive) g.Target = g.Owner != null && g.Owner.Alive ? g.Owner : null;
			if (g.Target != null)
			{
				var t = g.Target.State.Pos;
				var want = new Vec3(t.X + 0.6f, t.Y + 2.3f, t.Z + 0.6f);
				var d = want - g.Pos;
				float len = d.Length(), step = Core.Legends.F("legend.solace.droneSpeed") * dt;
				if (len > 0.05f) g.Pos = len <= step ? want : g.Pos + d * (step / len);
				if (len > 40f) g.Pos = want;            // téléporté, en tyrolienne… : il le rattrape
			}
			float heal = Core.Legends.F("legend.solace.droneHeal") * dt;
			foreach (var q in _players)
			{
				if (!q.Alive || q.Downed || q.Team != g.Team || q.Health >= 100f) continue;
				var chest = q.State.Pos + new Vec3(0, 1.1f, 0);
				if (Vec3.DistanceSquared(chest, g.Pos) > g.Radius * g.Radius) continue;
				q.Health = MathF.Min(100f, q.Health + heal);
			}
		}

		/// <summary>La capsule arrive : un coffre de bonnes fournitures (soins, boucliers, munitions) à l'endroit marqué.</summary>
		private void LandPod(Gadget g)
		{
			BroadcastExplosion(GadgetBurstKind, g.Pos);
			SpawnSupplyChest(g.Pos);
		}

		// ------------------------------------------------------------------ effets sur le combat

		/// <summary>Le joueur est-il dans le vide (intouchable, ne peut pas tirer) ?</summary>
		private static bool Phasing(ServerPlayer p) => p.State.RiftDur > 0f || p.Legend != 0 && LegendSim.PhaseActive(p.State);

		/// <summary>Une balle est-elle arrêtée par un dôme ou un mur avant <paramref name="maxDist"/> ? Le mur encaisse les dégâts.</summary>
		private bool GadgetStopsBullet(Vec3 o, Vec3 d, float maxDist, float damage, out float t)
		{
			t = maxDist;
			Gadget hitWall = null;
			bool hit = false;
			foreach (var g in _gadgets)
			{
				if (!g.Active) continue;
				if (g.Kind == GadgetKind.Dome)
				{
					if (GadgetShapes.RaySphereSurface(o, d, g.Pos, g.Radius, t, out float th) && o.Y + d.Y * th >= g.Pos.Y - 0.3f) { t = th; hit = true; hitWall = null; }
				}
				else if (g.Kind == GadgetKind.ReviveWall)
				{
					if (GadgetShapes.RayWall(o, d, g.Pos, g.Pos2, t, out float tw)) { t = tw; hit = true; hitWall = g; }
				}
			}
			if (hitWall != null) hitWall.Health -= damage;
			return hit;
		}

		/// <summary>La vue entre deux points est-elle coupée par la fumée ou un dôme (bots) ?</summary>
		private bool GadgetBlocksSight(Vec3 a, Vec3 b)
		{
			foreach (var g in _gadgets)
			{
				if (!g.Active) continue;
				if (g.Kind == GadgetKind.Smoke && GadgetShapes.SegmentThroughSphere(a, b, g.Pos + new Vec3(0, g.Radius * 0.4f, 0), g.Radius)) return true;
			}
			return false;
		}

		// ------------------------------------------------------------------ Solace : réanimation

		/// <summary>Solace réanime plus vite, toute seule une fois lancée, derrière un mur de protection posé devant le coéquipier.</summary>
		private float ReviveSecondsFor(ServerPlayer p) => p.Legend switch
		{
			(byte)LegendId.Solace => _opt.ReviveSeconds * Math.Clamp(Core.Legends.F("legend.solace.reviveTime"), 0.1f, 1f),
			(byte)LegendId.Halden when InOwnDome(p) => _opt.ReviveSeconds * Math.Clamp(Core.Legends.F("legend.halden.domeReviveTime"), 0.1f, 1f),
			_ => _opt.ReviveSeconds,
		};

		/// <summary>Halden dans un de ses dômes (passif : il y réanime plus vite).</summary>
		private bool InOwnDome(ServerPlayer p)
		{
			foreach (var g in _gadgets)
				if (g.Active && g.Kind == GadgetKind.Dome && g.Owner == p && Vec3.DistanceSquared(g.Pos, p.State.Pos) < g.Radius * g.Radius) return true;
			return false;
		}

		private void StartReviveWall(ServerPlayer reviver, ServerPlayer target)
		{
			if (reviver.Legend != (byte)LegendId.Solace) return;
			var fwd = new Vec3(-MathF.Sin(reviver.Yaw), 0f, -MathF.Cos(reviver.Yaw));
			var foot = target.State.Pos + fwd * 1.3f;
			var g = NewGadget(GadgetKind.ReviveWall, reviver, new Vec3(foot.X, _world.GroundAt(foot.X, foot.Z, target.State.Pos.Y + 0.5f, 1.5f), foot.Z));
			if (g == null) return;
			g.Pos2 = fwd;
			g.Health = g.HealthMax = Core.Legends.F("legend.solace.reviveWallHealth");
			g.Life = g.LifeMax = ReviveSecondsFor(reviver) + 2f;
			g.Target = target;
		}

		// ------------------------------------------------------------------ réseau

		private byte LegendFxOf(ServerPlayer p)
		{
			if (p.Legend == 0) return 0;
			var fx = LegendFx.None;
			if (LegendSim.InVoid(p.State)) fx |= LegendFx.Phase;
			if (LegendSim.HookOut(p.State)) fx |= LegendFx.Grapple;
			if (p.State.RiftOn) fx |= LegendFx.Rift;
			return (byte)fx;
		}

		private void BroadcastGadgets()
		{
			_gadgetView.Clear();
			foreach (var g in _gadgets)
			{
				if (!g.Active) continue;
				byte value = g.Kind switch
				{
					GadgetKind.ReviveWall => (byte)Math.Clamp((int)(g.Health / MathF.Max(1f, g.HealthMax) * 255f), 0, 255),
					GadgetKind.Strike => (byte)(g.Timer > 0f ? 0 : 255),
					GadgetKind.Barrage => (byte)(g.Timer > 0f && g.Count == 0 ? 0 : 255),
					GadgetKind.SupplyPod => (byte)Math.Clamp((int)((1f - g.Timer / MathF.Max(0.1f, g.LifeMax)) * 255f), 0, 255),
					_ => (byte)Math.Clamp((int)(g.Life / MathF.Max(0.1f, g.LifeMax) * 255f), 0, 255),
				};
				_gadgetView.Add(new GadgetInfo { Id = g.Id, Kind = g.Kind, Team = g.Team, Owner = g.Owner?.Id ?? 0xFFFF, Pos = g.Pos, Pos2 = g.Pos2, Radius = g.Radius, Value = value, Aux = (byte)Math.Max(0, g.Slot), Route = g.Route });
			}
			foreach (var p in _players)
				if (p.Alive && LegendSim.HookOut(p.State))
					_gadgetView.Add(new GadgetInfo { Id = (ushort)(60000 + p.Id), Kind = GadgetKind.Grapple, Team = p.Team, Owner = p.Id, Pos = p.State.GrappleAt, Pos2 = p.State.GrappleDir, Aux = (byte)p.State.GrapplePhase });
			if (_gadgetView.Count == 0 && !_gadgetsWereSent) return;
			bool any = _gadgetView.Count > 0;
			foreach (var q in _humans)
			{
				_gadgetSend.Clear();
				// la faille et la tyrolienne servent au déplacement : toujours envoyées ; le reste, dans un rayon autour du joueur
				foreach (var gi in _gadgetView)
					if ((gi.Kind == GadgetKind.Rift || gi.Kind == GadgetKind.Zipline) && _gadgetSend.Count < Messages.MaxGadgetsPerMessage) _gadgetSend.Add(gi);
				foreach (var gi in _gadgetView)
				{
					if (_gadgetSend.Count >= Messages.MaxGadgetsPerMessage) break;
					if (gi.Kind == GadgetKind.Rift || gi.Kind == GadgetKind.Zipline) continue;
					float dx = q.State.Pos.X - gi.Pos.X, dz = q.State.Pos.Z - gi.Pos.Z;
					if (dx * dx + dz * dz <= GadgetViewRange * GadgetViewRange) _gadgetSend.Add(gi);
				}
				_tmp.Reset();
				Messages.WriteGadgets(_tmp, _gadgetSend);
				// gros message (chemins de failles) : fiable, découpé par la bibliothèque réseau au-delà d'un paquet
				q.Peer.Send(_tmp.Buffer, 0, _tmp.ByteLength, _tmp.ByteLength > 1100 ? DeliveryMethod.ReliableUnordered : DeliveryMethod.Unreliable);
			}
			if (any || _gadgetsWereSent) SendSpectatorGadgets(_gadgetView);
			_gadgetsWereSent = any;
		}
	}
}
