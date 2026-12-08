using System;
using System.Collections.Generic;
using OpenEsport.Core;

namespace OpenEsport.Server
{
	/// <summary>
	/// La zone d'une partie battle royale : le serveur déroule le réglage (<see cref="ServerOptions.Zones"/>) avec <see cref="ZoneRunner"/>, diffuse l'état aux joueurs
	/// et inflige des dégâts périodiques à quiconque est hors de la zone sûre.
	/// </summary>
	public sealed partial class GameServer
	{
		/// <summary>Identifiant d'« arme » des dégâts de zone dans les événements (fil des éliminations).</summary>
		public const byte ZoneWeaponId = 250;

		private ZoneRunner _zone;
		private float _zoneSendTimer;
		private int _chestResetStage;

		/// <summary>Zones 3 et 5 : les coffres ouverts se referment et seront de nouveau garnis à l'ouverture ; ce qui restait dedans tombe au sol devant le coffre.</summary>
		private void ResetChests()
		{
			int n = 0;
			var fallen = new List<(LootItem Item, Vec3 Pos)>();
			for (int i = 0; i < _lootHigh; i++)
			{
				if (!_loot[i].Active || _loot[i].Item.ItemId != ItemIds.Chest || _loot[i].Item.Count == 0) continue;
				var c = _loot[i].Pos;
				int sp = _loot[i].SpawnPlusOne;
				float yaw = sp > 0 ? _data.LootSpawns[sp - 1].Yaw : 0f;
				int k = 0;
				for (int j = 0; j < _lootHigh; j++)
				{
					if (j == i || !_loot[j].Active || _loot[j].Item.ItemId == ItemIds.Chest) continue;
					var d = _loot[j].Pos;
					if (MathF.Abs(d.Y - c.Y) > 1.2f || (d.X - c.X) * (d.X - c.X) + (d.Z - c.Z) * (d.Z - c.Z) > 0.9f * 0.9f) continue;
					// devant le coffre (hors de sa boîte pleine), côte à côte, posé sur le sol
					var o = WorldData.ChestOffset(new Vec3(-0.6f + 0.4f * (k % 4), 0f, 0.95f + 0.4f * (k / 4)), yaw);
					float x = c.X + o.X, z = c.Z + o.Z;
					fallen.Add((_loot[j].Item, new Vec3(x, LootGroundY(x, z, c.Y), z)));
					k++;
					_loot[j].Active = false;
					_freeLoot.Push(j);
				}
				var item = _loot[i].Item; item.Count = 0; _loot[i].Item = item;
				n++;
			}
			foreach (var (it, pos) in fallen) AddLoot(it, pos);
			_lootDirty = true;
			Log($"Zone {_zone.Stage} : {n} coffre(s) refermé(s) et regarni(s), {fallen.Count} objet(s) tombé(s) au sol");
		}

		public ZoneRunner Zone => _zone;

		private void StartZone()
		{
			var cfg = _opt.Zones ?? ZonePresets.Apex();
			_chestResetStage = 0;
			_zone = new ZoneRunner(cfg, _data.MinX, _data.MaxX, _data.MinZ, _data.MaxZ, _rng.Next(), _m.TickRate);
			// carte avec des zones praticables : chaque cercle se centre près de l'une d'elles (pas sur une falaise ni au-dessus d'un ravin)
			var areas = new List<MapPoint>(_data.PointsOf(MapPointKind.PlayArea));
			if (areas.Count > 0)
				_zone.Allowed = (x, z, r) =>
				{
					foreach (var a in areas)
					{
						float dx = x - a.Pos.X, dz = z - a.Pos.Z, reach = a.Radius + 0.5f * r;
						if (dx * dx + dz * dz <= reach * reach) return true;
					}
					return false;
				};
			_zone.Start();
			foreach (var p in _players) p.ZoneTimer = 0f;
			Log($"Zones « {cfg.Name} » : zone 1 de {_zone.ReferenceRadius * cfg.FirstRadius / 100f:F0} m de rayon, {cfg.Stages.Count} étape(s){(cfg.Cycle ? ", puis cyclique" : "")}");
			BroadcastZone();
		}

		/// <summary>Identifiant d'« arme » d'une chute mortelle (ravin, mer) dans les événements.</summary>
		public const byte FallWeaponId = 251;

		/// <summary>Ravins et mer : qui touche le sol plus bas que la hauteur mortelle de la carte est éliminé, même s'il a des coéquipiers debout.</summary>
		private void TickDeathFloor()
		{
			if (!Royale || Phase != MatchPhase.Playing) return;
			float floor = float.NegativeInfinity;
			foreach (var p in _data.PointsOf(MapPointKind.DeathFloor)) floor = MathF.Max(floor, p.Pos.Y);
			if (float.IsNegativeInfinity(floor)) return;
			for (int i = _players.Count - 1; i >= 0; i--)
			{
				var p = _players[i];
				// au sol, bien au-dessus du fond : la rive où sa carte tombera s'il chute
				if (p.Alive && p.State.OnGround && !InAir(p) && p.State.Pos.Y > floor + 4f) { p.SafePos = p.State.Pos; p.HasSafePos = true; }
				if (!p.Alive || InAir(p) || p.State.Pos.Y > floor) continue;
				p.FellOff = true;
				Log($"{p.Name} tombe dans un ravin ({p.State.Pos.X:F0}, {p.State.Pos.Y:F0}, {p.State.Pos.Z:F0})");
				p.LastAttacker = null;
				Eliminate(p, null, FallWeaponId);
			}
		}

		/// <summary>
		/// Relief interdit (montagnes de Frontière V3) : qui y reste posé plus d'une seconde (grimpé, glissé, poussé) est replacé sur le sol praticable
		/// le plus proche. Le grappin n'y accroche pas et la chute libre en écarte (simulation partagée) ; ceci rattrape le reste.
		/// </summary>
		private void TickForbidden(float dt)
		{
			if (_data.Forbidden == null) return;
			for (int i = _players.Count - 1; i >= 0; i--)
			{
				var p = _players[i];
				if (!p.Alive || !p.State.OnGround || !_data.IsForbidden(p.State.Pos.X, p.State.Pos.Z, true)
					|| p.State.Pos.Y < _world.HeightAt(p.State.Pos.X, p.State.Pos.Z) - 1.5f) { p.ForbiddenTimer = 0f; continue; }
				p.ForbiddenTimer += dt;
				if (p.ForbiddenTimer < 1f || !_world.NearestAllowed(p.State.Pos.X, p.State.Pos.Z, out float x, out float z)) continue;
				p.ForbiddenTimer = 0f;
				p.State = PlayerMovement.Spawn(new Vec3(x, _world.HeightAt(x, z) + 0.1f, z), _world);
				Log($"{p.Name} replacé hors du relief interdit ({x:F0}, {z:F0})");
			}
		}

		private void TickZone(float dt)
		{
			TickDeathFloor();
			TickForbidden(dt);
			if (_zone == null) return;
			_zone.Update(dt);
			_zoneSendTimer -= dt;
			if (_zone.Changed || _zoneSendTimer <= 0f) { _zoneSendTimer = 1f; BroadcastZone(); }
			if (_zone.Stage != _chestResetStage && (_zone.Stage == 3 || _zone.Stage == 5)) { _chestResetStage = _zone.Stage; ResetChests(); }
			if (_zone.Phase == ZonePhase.None) return;

			float tick = _opt.Zones?.TickSeconds ?? 1.5f;
			for (int i = _players.Count - 1; i >= 0; i--)
			{
				var p = _players[i];
				if (!p.Alive || p.State.Stance == Stance.Plane) { p.ZoneTimer = 0f; p.ZoneTicks = 0; continue; }
				if (_zone.Inside(p.State.Pos.X, p.State.Pos.Z)) { p.ZoneTimer = 0f; p.ZoneTicks = 0; continue; }
				p.ZoneTimer += dt;
				// premier coup presque tout de suite après être sorti, puis la cadence normale de la zone
				float due = p.ZoneTicks == 0 ? MathF.Min(GameBalance.ZoneFirstHit, tick) : tick;
				if (p.ZoneTimer >= due)
				{
					p.ZoneTimer -= due;
					// les dégâts dépendent de la zone (de plus en plus forts à chaque zone) et montent encore tant qu'on reste dehors
					float ramp = MathF.Min(GameBalance.ZoneRampMax, 1f + GameBalance.ZoneRampPerTick * p.ZoneTicks);
					p.ZoneTicks++;
					ApplyZoneDamage(p, _zone.Damage * ramp);
				}
			}
		}

		/// <summary>Un coup de zone : il passe à travers le bouclier si le réglage le demande (Apex), et peut mettre à terre ou éliminer.</summary>
		private void ApplyZoneDamage(ServerPlayer victim, float damage)
		{
			if (damage <= 0f || Phase != MatchPhase.Playing) return;
			if (!(_opt.Zones?.IgnoreShield ?? true))
			{
				float absorbed = MathF.Min(victim.Shield, damage);
				victim.Shield -= absorbed;
				damage -= absorbed;
			}
			victim.Health -= damage;
			byte dmg = (byte)Math.Clamp((int)MathF.Round(damage), 0, 255);
			SendEvent(victim, new ServerEvent { Type = EventType.Damaged, A = victim.Id, C = dmg, D = (byte)(victim.Health <= 0f ? 1 : 0), Pos = victim.State.Pos });
			if (victim.Health <= 0f)
			{
				victim.LastAttacker = null;          // la zone ne donne de points à personne
				OnLethal(null, victim, ZoneWeaponId);
			}
		}

		private void BroadcastZone()
		{
			if (_zone == null) return;
			var st = _zone.ToState(_tick);
			foreach (var s in _spectators) { _tmp.Reset(); st.Write(_tmp); s.Peer.Send(_tmp.Buffer, 0, _tmp.ByteLength, LiteNetLib.DeliveryMethod.ReliableOrdered); }
			for (int i = 0; i < _humans.Count; i++)
			{
				var p = _humans[i];
				if (p.Peer == null) continue;
				_tmp.Reset();
				st.Write(_tmp);
				p.Peer.Send(_tmp.Buffer, 0, _tmp.ByteLength, LiteNetLib.DeliveryMethod.ReliableOrdered);
			}
		}

		// ------------------------------------------------------------------ bots

		/// <summary>
		/// Le point vers lequel un bot doit aller pour rester en vie : dans la zone visée (la zone suivante quand elle est annoncée, sinon la zone actuelle).
		/// Retourne faux si le bot est déjà bien placé.
		/// </summary>
		private bool BotZoneGoal(ServerPlayer p, BotBrain b, out Vec3 goal)
		{
			goal = default;
			if (_zone == null || _zone.Phase == ZonePhase.None) return false;
			float cx, cz, cr;
			_zone.CurrentCircle(out float ccx, out float ccz, out float ccr);
			if (_zone.Phase == ZonePhase.Collapsed) { cx = ccx; cz = ccz; cr = 30f; }
			else if (_zone.NextVisible) _zone.NextCircle(out cx, out cz, out cr);
			else { cx = ccx; cz = ccz; cr = ccr; }
			float dx = p.State.Pos.X - cx, dz = p.State.Pos.Z - cz;
			float dist = MathF.Sqrt(dx * dx + dz * dz);
			bool outsideNow = !_zone.Inside(p.State.Pos.X, p.State.Pos.Z);
			// il part vers la prochaine zone dès qu'elle est annoncée, sans attendre d'être touché ; avec une marge pour ne pas rester au bord
			if (!outsideNow && dist <= cr * 0.8f) return false;
			// le point visé est tiré une fois par cercle : le retirer à chaque tick relançait sans cesse la recherche de chemin
			// (lag) et ramenait le bot au début d'un nouveau chemin, ou tout droit vers la zone, à travers les montagnes
			var c = b.ZoneCircle;
			if (float.IsNaN(c.X) || MathF.Abs(c.X - cx) > 1f || MathF.Abs(c.Y - cz) > 1f || MathF.Abs(c.Z - cr) > 1f)
			{
				float a = (float)(b.Rng.NextDouble() * Math.PI * 2.0), rr = cr * 0.55f * MathF.Sqrt((float)b.Rng.NextDouble());
				b.ZoneGoal = new Vec3(cx + MathF.Cos(a) * rr, 0, cz + MathF.Sin(a) * rr);
				b.ZoneCircle = new Vec3(cx, cz, cr);
			}
			goal = b.ZoneGoal;
			return true;
		}

		/// <summary>Ramène un but d'errance dans la zone visée (un bot ne se promène pas hors de la zone).</summary>
		private Vec3 ZoneClamp(Vec3 g)
		{
			if (_zone == null || _zone.Phase == ZonePhase.None) return g;
			float cx, cz, cr;
			if (_zone.NextVisible) _zone.NextCircle(out cx, out cz, out cr); else _zone.CurrentCircle(out cx, out cz, out cr);
			if (_zone.Phase == ZonePhase.Collapsed) cr = 30f;
			float dx = g.X - cx, dz = g.Z - cz, d = MathF.Sqrt(dx * dx + dz * dz), lim = MathF.Max(5f, cr * 0.8f);
			if (d <= lim || d < 1e-3f) return g;
			return new Vec3(cx + dx / d * lim, g.Y, cz + dz / d * lim);
		}
	}
}
