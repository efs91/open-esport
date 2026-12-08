using System;
using System.Collections.Generic;
using LiteNetLib;
using OpenEsport.Core;

namespace OpenEsport.Server
{
	/// <summary>
	/// Réanimation des éliminés (battle royale en équipe), comme les bannières d'Apex : un joueur éliminé laisse tomber sa carte de réanimation.
	/// Seuls ses coéquipiers peuvent la ramasser (elle ne prend pas de place dans l'inventaire). À une balise de réanimation (points de la carte),
	/// celui qui porte des cartes maintient la touche d'action : au bout de <see cref="BeaconSeconds"/>, leurs propriétaires reviennent à côté de la balise,
	/// les mains vides. Tant que quelqu'un s'en sert, le faisceau de la balise clignote pour tout le monde. Un porteur éliminé laisse tomber les cartes qu'il portait.
	/// </summary>
	public sealed partial class GameServer
	{
		private readonly List<RespawnCard> _cards = new();
		private List<MapPoint> _beacons;
		private WorldData _beaconsOf;
		private bool _respawnDirty;
		private readonly RespawnState _respawnSend = new();

		private float BeaconSeconds => GameBalance.F("respawn.beaconSeconds");

		/// <summary>On réanime à une balise : battle royale en équipe, en cours de partie.</summary>
		private bool RespawnRules => Royale && !Modal && _m.TeamSize > 1;

		private List<MapPoint> Beacons
		{
			get
			{
				if (_beaconsOf != _data) { _beacons = RespawnState.Beacons(_data); _beaconsOf = _data; }
				return _beacons;
			}
		}

		private void ClearRespawn()
		{
			if (_cards.Count > 0) _respawnDirty = true;
			_cards.Clear();
			foreach (var p in _players) p.BeaconIndex = -1;
		}

		/// <summary>Éliminé : sa carte tombe là où il meurt, avec celles qu'il portait.</summary>
		private void DropCards(ServerPlayer victim)
		{
			// tombé dans un ravin : les cartes tombent sur la rive (là où il tenait encore debout), pas au fond où personne ne peut aller
			var at = victim.FellOff && victim.HasSafePos ? victim.SafePos : victim.State.Pos;
			victim.FellOff = false;
			if (!RespawnRules || Phase != MatchPhase.Playing) return;
			for (int i = 0; i < _cards.Count; i++)
				if (_cards[i].Carrier == victim.Id)
				{
					var c = _cards[i];
					c.Carrier = RespawnCard.Ground;
					c.Pos = CardSpot(at, i);
					_cards[i] = c;
				}
			_cards.RemoveAll(c => c.Owner == victim.Id);
			_cards.Add(new RespawnCard { Owner = victim.Id, Team = victim.Team, Carrier = RespawnCard.Ground, Pos = CardSpot(at, _cards.Count) });
			if (victim.BeaconIndex >= 0) victim.BeaconIndex = -1;
			_respawnDirty = true;
		}

		/// <summary>Place d'une carte au sol, un peu décalée pour que plusieurs cartes ne se cachent pas.</summary>
		private Vec3 CardSpot(Vec3 at, int k)
		{
			float a = k * 2.4f, r = k == 0 ? 0f : 0.6f;
			float x = at.X + MathF.Cos(a) * r, z = at.Z + MathF.Sin(a) * r;
			return new Vec3(x, _world.GroundAt(x, z, at.Y + 1f, 2f), z);
		}

		/// <summary>Équipe éliminée : ses cartes ne servent plus à rien.</summary>
		private void ForgetTeamCards(byte team)
		{
			if (_cards.RemoveAll(c => c.Team == team) > 0) _respawnDirty = true;
		}

		/// <summary>Joueur parti : sa carte disparaît, celles qu'il portait tombent.</summary>
		private void ForgetCards(ServerPlayer p)
		{
			int before = _cards.Count;
			_cards.RemoveAll(c => c.Owner == p.Id);
			for (int i = 0; i < _cards.Count; i++)
				if (_cards[i].Carrier == p.Id) { var c = _cards[i]; c.Carrier = RespawnCard.Ground; c.Pos = CardSpot(p.State.Pos, i); _cards[i] = c; _respawnDirty = true; }
			if (_cards.Count != before) _respawnDirty = true;
		}

		/// <summary>Touche d'action près de la carte d'un coéquipier : il la prend. Faux s'il n'y en a pas (l'action sert alors au butin).</summary>
		private bool TryPickCard(ServerPlayer p)
		{
			if (!RespawnRules || Phase != MatchPhase.Playing || !p.Alive || p.Downed || _cards.Count == 0) return false;
			int best = -1;
			float bestD = RespawnState.CardReach * RespawnState.CardReach;
			for (int i = 0; i < _cards.Count; i++)
			{
				var c = _cards[i];
				if (!c.OnGround || c.Team != p.Team || c.Owner == p.Id) continue;
				if (MathF.Abs(c.Pos.Y - p.State.Pos.Y) > 2.5f) continue;
				float dx = c.Pos.X - p.State.Pos.X, dz = c.Pos.Z - p.State.Pos.Z, d = dx * dx + dz * dz;
				if (d < bestD) { bestD = d; best = i; }
			}
			if (best < 0) return false;
			var card = _cards[best];
			card.Carrier = p.Id;
			_cards[best] = card;
			_respawnDirty = true;
			var owner = card.Owner < _slots.Length ? _slots[card.Owner] : null;
			Log($"{p.Name} ramasse la carte de {owner?.Name ?? card.Owner.ToString()}");
			return true;
		}

		private int CarriedCards(ServerPlayer p)
		{
			int n = 0;
			foreach (var c in _cards) if (c.Carrier == p.Id) n++;
			return n;
		}

		/// <summary>Balise à portée de ce joueur (-1 aucune).</summary>
		private int BeaconNear(ServerPlayer p)
		{
			var list = Beacons;
			for (int i = 0; i < list.Count; i++)
			{
				var b = list[i].Pos;
				float dx = b.X - p.State.Pos.X, dz = b.Z - p.State.Pos.Z;
				if (dx * dx + dz * dz <= RespawnState.BeaconReach * RespawnState.BeaconReach && MathF.Abs(b.Y - p.State.Pos.Y) < 3f) return i;
			}
			return -1;
		}

		/// <summary>Il peut réanimer à une balise maintenant (pour l'état envoyé au joueur : la touche d'action est maintenue).</summary>
		private bool CanUseBeacon(ServerPlayer p) =>
			RespawnRules && Phase == MatchPhase.Playing && p.Alive && !p.Downed && CarriedCards(p) > 0 && BeaconNear(p) >= 0 && FindDownedTeammate(p) == null;

		/// <summary>Touche d'action maintenue à une balise avec des cartes : au bout du temps, les coéquipiers reviennent.</summary>
		private void TickBeacon(ServerPlayer p, bool holding, float dt)
		{
			int beacon = holding && CanUseBeacon(p) ? BeaconNear(p) : -1;
			if (beacon < 0)
			{
				if (p.BeaconIndex >= 0) { p.BeaconIndex = -1; _respawnDirty = true; }
				return;
			}
			if (p.BeaconIndex != beacon) { p.BeaconIndex = beacon; p.BeaconLeft = BeaconSeconds; _respawnDirty = true; }
			p.BeaconLeft -= dt;
			if (p.BeaconLeft > 0f) return;
			p.BeaconIndex = -1;
			_respawnDirty = true;
			var at = Beacons[beacon].Pos;
			int k = 0;
			for (int i = _cards.Count - 1; i >= 0; i--)
			{
				var c = _cards[i];
				if (c.Carrier != p.Id) continue;
				_cards.RemoveAt(i);
				var owner = c.Owner < _slots.Length ? _slots[c.Owner] : null;
				if (owner == null || owner.Alive || owner.Team != p.Team) continue;
				BringBack(owner, at, k++);
				Log($"{p.Name} réanime {owner.Name} à une balise");
			}
			if (k > 0) { SendTeamSummary(p.Team); SendStatusToAll(); }
		}

		/// <summary>Le coéquipier revient à côté de la balise, sans rien (comme au départ de la partie).</summary>
		private void BringBack(ServerPlayer t, Vec3 beacon, int k)
		{
			// il revient du ciel comme au départ : en chute libre, de la hauteur de l'avion, au-dessus de la balise
			float a = 0.8f + k * 1.9f;
			var pos = new Vec3(beacon.X + MathF.Cos(a) * 2.6f, _data.MaxHeight + Sim.PlaneHeightAboveMap, beacon.Z + MathF.Sin(a) * 2.6f);
			t.Alive = true; t.Downed = false; t.Health = 100f;
			t.UseId = 0; t.Reloading = false; t.ReviveTarget = null; t.LastAttacker = null;
			t.OutTick = 0; t.Placement = 0; t.KilledBy = 0xFFFF; t.Watch = 0xFFFF; t.BeaconIndex = -1;
			t.Inventory = new InventoryState();
			t.Shield = Consumables.ShieldMaxOf(t.Inventory.ShieldTier);
			t.State = new PlayerState { Pos = pos, Stance = Stance.Diving, OnGround = false, Vel = new Vec3(0f, -6f, 0f) };
			t.ShotCooldown = 0f;
			NewLife(t, false);
			SendInventory(t);
			SendEvent(t, new ServerEvent { Type = EventType.Respawned, Pos = t.State.Pos });
		}

		/// <summary>Cartes et balises en cours d'utilisation, à tous, quand ça change.</summary>
		private void BroadcastRespawn()
		{
			if (!_respawnDirty) return;
			_respawnDirty = false;
			_respawnSend.Cards.Clear();
			_respawnSend.Cards.AddRange(_cards);
			_respawnSend.ActiveBeacons.Clear();
			foreach (var p in _players)
				if (p.BeaconIndex >= 0 && p.BeaconIndex < 255 && !_respawnSend.ActiveBeacons.Contains((byte)p.BeaconIndex)) _respawnSend.ActiveBeacons.Add((byte)p.BeaconIndex);
			_tmp.Reset();
			_respawnSend.Write(_tmp);
			foreach (var h in _humans) h.Peer?.Send(_tmp.Buffer, 0, _tmp.ByteLength, DeliveryMethod.ReliableOrdered);
			foreach (var s in _spectators) s.Peer.Send(_tmp.Buffer, 0, _tmp.ByteLength, DeliveryMethod.ReliableOrdered);
		}
	}
}
