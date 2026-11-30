using System;
using OpenEsport.Core;

namespace OpenEsport.Server
{
	/// <summary>
	/// Pings : un joueur désigne un endroit (ici, danger, ennemi) ; le serveur le valide puis le renvoie à toute son équipe (l'auteur compris).
	/// Valable dans tous les modes : l'équipe est celle du joueur (en Sabotage : son camp). Seul un joueur en vie peut pinger, et pas plus de trois fois par seconde.
	/// Type 3 : un objet au sol (« target » = son entité) ; l'évènement renvoyé porte l'objet (B) et son niveau (D) pour l'afficher au-dessus du ping.
	/// </summary>
	public sealed partial class GameServer
	{
		private const float PingMaxDistance = 900f;
		/// <summary>Type de ping « objet au sol ».</summary>
		public const byte PingItem = 3;

		private void HandlePing(ServerPlayer p)
		{
			byte type = _reader.ReadByte();
			Vec3 pos = _reader.ReadVec3();
			ushort target = _reader.ReadUInt16();
			if (_reader.Overflow || !p.Alive) return;
			if (type == PingCancel)
			{
				// retirer un ping (le sien, ou celui d'un équipier désigné par « target ») : l'ordre des bots tombe avec lui
				ushort who = target == 0xFFFF ? p.Id : target;
				var owner = GetPlayer(who);
				if (owner == null || owner.Team != p.Team) return;
				if (_orders.TryGetValue(p.Team, out var ord) && ord.Owner == who) _orders.Remove(p.Team);
				NotifyPingCleared(p.Team, who);
				return;
			}
			if (float.IsNaN(pos.X) || float.IsNaN(pos.Y) || float.IsNaN(pos.Z)) return;
			if (_tick < p.NextPingTick) return;
			p.NextPingTick = _tick + (uint)Math.Max(1, _m.TickRate / 3);
			// l'endroit désigné doit être sur la carte et à une distance raisonnable du joueur
			if (pos.X < _data.MinX - 5f || pos.X > _data.MaxX + 5f || pos.Z < _data.MinZ - 5f || pos.Z > _data.MaxZ + 5f) return;
			if (Vec3.Distance(pos, p.State.Pos) > PingMaxDistance) return;
			ushort item = 0; byte tier = 0;
			if (type == PingItem)
			{
				// l'objet désigné doit exister et être là où le joueur vise : le ping se pose dessus
				int idx = target - LootIdBase;
				if (target != 0xFFFF && idx >= 0 && idx < _lootHigh && _loot[idx].Active && _loot[idx].Item.ItemId != ItemIds.Chest && Vec3.Distance(_loot[idx].Pos, pos) < 4f)
				{
					pos = _loot[idx].Pos;
					item = _loot[idx].Item.ItemId;
					tier = Tiers.Of(_loot[idx].Item.ItemId, _loot[idx].Item.Tier);
				}
				else type = 0;
			}
			else if (type > 2) type = 0;
			SetOrder(p, type == PingItem ? (byte)0 : type, pos, target);

			var ev = new ServerEvent { Type = EventType.Ping, A = p.Id, C = type, Pos = pos, B = item, D = tier };
			foreach (var q in _humans)
				if (q.Team == p.Team) SendEvent(q, ev);
		}
	}
}
