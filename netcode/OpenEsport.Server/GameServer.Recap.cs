using System;
using System.Collections.Generic;
using LiteNetLib;
using OpenEsport.Core;

namespace OpenEsport.Server
{
	/// <summary>Un échange de dégâts gardé pour le récapitulatif de mort (les coups rapprochés d'une même arme sont regroupés).</summary>
	public sealed class DamageRecord
	{
		public ServerPlayer Other;
		public byte Weapon;
		public float Damage;
		public int Hits;
		public bool Received;
		public uint Tick;
	}

	/// <summary>
	/// Assistances, mises à terre, réanimations ; récapitulatif de mort et résumé du match ; joueur mort qui suit un coéquipier (battle royale).
	/// Assistance (comme Apex Legends) : avoir blessé un adversaire dans les 10 s avant qu'un coéquipier le mette à terre ou l'élimine,
	/// une seule fois par adversaire et par vie de celui-ci.
	/// </summary>
	public sealed partial class GameServer
	{
		private const int MaxDamageLog = 40;
		/// <summary>Coups d'une même arme sur la même personne à moins de 3 s d'intervalle : une seule ligne.</summary>
		private const float MergeSeconds = 3f;

		/// <summary>Un coup qui porte : il entre dans le journal des deux joueurs et compte pour les assistances.</summary>
		private void RecordHit(ServerPlayer attacker, ServerPlayer victim, float damage, byte weaponId)
		{
			if (attacker == null || attacker == victim || damage <= 0f) return;
			AddDamage(attacker.DamageLog, victim, weaponId, damage, false);
			AddDamage(victim.DamageLog, attacker, weaponId, damage, true);
			if (attacker.Team != victim.Team) victim.HurtBy[attacker] = _tick;
		}

		private void AddDamage(List<DamageRecord> log, ServerPlayer other, byte weapon, float damage, bool received)
		{
			uint merge = (uint)(MergeSeconds * _m.TickRate);
			for (int i = log.Count - 1; i >= 0 && i >= log.Count - 4; i--)
			{
				var r = log[i];
				if (r.Other == other && r.Weapon == weapon && r.Received == received && _tick - r.Tick <= merge)
				{
					r.Damage += damage; r.Hits++; r.Tick = _tick;
					return;
				}
			}
			log.Add(new DamageRecord { Other = other, Weapon = weapon, Damage = damage, Hits = 1, Received = received, Tick = _tick });
			if (log.Count > MaxDamageLog) log.RemoveAt(0);
		}

		/// <summary>Un adversaire est mis à terre ou éliminé par <paramref name="credit"/> : ses coéquipiers qui l'ont blessé récemment ont une assistance.</summary>
		private void CreditAssists(ServerPlayer victim, ServerPlayer credit)
		{
			if (credit == null || credit == victim || credit.Team == victim.Team) return;
			uint window = (uint)(AssistRules.WindowSeconds * _m.TickRate);
			foreach (var kv in victim.HurtBy)
			{
				var q = kv.Key;
				if (q == credit || q.Team != credit.Team || _tick - kv.Value > window) continue;
				if (victim.Assisted.Add(q)) q.Assists++;
			}
		}

		/// <summary>Nouvelle vie (apparition, réanimation) : les blessures passées ne donnent plus d'assistance.</summary>
		private static void NewLife(ServerPlayer p, bool clearLog)
		{
			p.HurtBy.Clear();
			p.Assisted.Clear();
			if (clearLog) p.DamageLog.Clear();
		}

		/// <summary>Début de partie : bilans remis à zéro.</summary>
		private static void ResetStats(ServerPlayer p)
		{
			p.Assists = 0; p.Knocks = 0; p.Revives = 0; p.Watch = 0xFFFF; p.KilledBy = 0xFFFF;
			NewLife(p, true);
		}

		/// <summary>Récapitulatif de mort envoyé au joueur éliminé.</summary>
		private void SendRecap(ServerPlayer victim, ServerPlayer killer, byte weaponId)
		{
			if (victim.Peer == null) return;
			var recap = new DeathRecap { Killer = killer != null && killer != victim ? killer.Id : (ushort)0xFFFF, Weapon = weaponId };
			for (int i = victim.DamageLog.Count - 1; i >= 0 && recap.Lines.Count < DeathRecap.MaxLines; i--)
			{
				var r = victim.DamageLog[i];
				if (r.Other == null) continue;
				recap.Lines.Add(new DamageLine
				{
					Other = r.Other.Id, Weapon = r.Weapon, Received = r.Received,
					Damage = (ushort)Math.Clamp((int)MathF.Round(r.Damage), 0, 65535), Hits = (byte)Math.Clamp(r.Hits, 0, 255),
				});
			}
			_tmp.Reset();
			recap.Write(_tmp);
			victim.Peer.Send(_tmp.Buffer, 0, _tmp.ByteLength, DeliveryMethod.ReliableOrdered);
		}

		/// <summary>Résumé du match de l'équipe <paramref name="team"/>, envoyé à ses joueurs.</summary>
		private void SendTeamSummary(byte team)
		{
			var s = new TeamSummary();
			uint now = _tick;
			foreach (var p in _players)
			{
				if (p.Team != team) continue;
				if (p.Placement != 0) s.Placement = p.Placement;
				uint end = p.OutTick != 0 ? p.OutTick : now;
				uint from = Math.Max(_playStartTick, p.JoinTick);      // le temps passé au lobby ne compte pas
				float seconds = from != 0 && end > from ? (end - from) / (float)_m.TickRate : 0f;
				s.Members.Add(new MemberSummary
				{
					Id = p.Id, Kills = (ushort)Math.Min(65535, p.Kills), Assists = (ushort)Math.Min(65535, p.Assists), Knocks = (ushort)Math.Min(65535, p.Knocks),
					Damage = (ushort)Math.Min(65535f, p.DamageDealt), Seconds = (ushort)Math.Min(65535f, seconds), Revives = (byte)Math.Min(255, p.Revives),
				});
			}
			_tmp.Reset();
			s.Write(_tmp);
			foreach (var p in _players)
				if (p.Team == team && p.Peer != null) p.Peer.Send(_tmp.Buffer, 0, _tmp.ByteLength, DeliveryMethod.ReliableOrdered);
		}

		private void SendAllTeamSummaries()
		{
			var teams = new HashSet<byte>();
			foreach (var p in _players) if (p.Peer != null) teams.Add(p.Team);
			foreach (var t in teams) SendTeamSummary(t);
		}

		// ------------------------------------------------------------------ joueur mort qui suit la partie

		/// <summary>« Joueur suivant » : on passe au suivant parmi ceux qu'on a le droit de regarder.</summary>
		private void HandlePlayerWatch(ServerPlayer p)
		{
			_reader.ReadUInt16();      // le client ne choisit pas qui : seulement « le suivant »
			if (_reader.Overflow || p.Alive || !Royale) return;
			p.Watch = NextWatch(p, p.Watch);
		}

		/// <summary>
		/// Qui un joueur mort a le droit de regarder, et le suivant après <paramref name="current"/> :
		/// ses coéquipiers en vie ; une fois son équipe tombée, l'équipe qui l'a éliminé (son tueur d'abord) ;
		/// quand celle-ci tombe à son tour, l'équipe qui l'a éliminée, et ainsi de suite. En solo : son tueur, puis le tueur de son tueur…
		/// </summary>
		private ushort NextWatch(ServerPlayer p, ushort current)
		{
			var list = new List<ServerPlayer>();
			ServerPlayer first = null;
			foreach (var q in _players) if (q != p && q.Alive && q.Team == p.Team) list.Add(q);
			if (list.Count == 0)
			{
				// l'équipe suivie : celle du joueur regardé ; s'il n'y a plus personne en vie, on remonte les tueurs
				var from = current != 0xFFFF ? GetPlayer(current) : null;
				if (from == null || from.Team == p.Team) from = p.KilledBy != 0xFFFF ? GetPlayer(p.KilledBy) : null;
				for (int guard = 0; from != null && guard < 64; guard++)
				{
					foreach (var q in _players) if (q != p && q.Alive && q.Team == from.Team) list.Add(q);
					if (list.Count > 0) { first = from.Alive ? from : null; break; }
					// toute cette équipe est tombée : l'équipe qui a éliminé son dernier survivant
					ServerPlayer last = from;
					foreach (var q in _players) if (q.Team == from.Team && !q.Alive && q.OutTick > last.OutTick) last = q;
					from = last.KilledBy != 0xFFFF ? GetPlayer(last.KilledBy) : null;
				}
				// chaîne rompue (tué par la zone ou une chute, joueur parti) : n'importe qui en vie, pour ne pas rester dans le noir
				if (list.Count == 0) foreach (var q in _players) if (q != p && q.Alive) list.Add(q);
			}
			if (list.Count == 0) return 0xFFFF;
			list.Sort((a, b) => a.Id.CompareTo(b.Id));
			int at = list.FindIndex(q => q.Id == current);
			if (at < 0) return (first ?? list[0]).Id;      // nouvelle équipe suivie : son tueur d'abord
			return list[(at + 1) % list.Count].Id;
		}

		/// <summary>Chaque tick : un joueur mort qui suit quelqu'un est placé sur lui (il reçoit ce qui l'entoure) ; si le suivi meurt, on passe au suivant.</summary>
		private void UpdateWatchers()
		{
			if (!Royale || Phase != MatchPhase.Playing) return;
			foreach (var p in _humans)
			{
				if (p.Alive || p.Watch == 0xFFFF) continue;
				var t = GetPlayer(p.Watch);
				if (t == null || !t.Alive) { p.Watch = NextWatch(p, p.Watch); t = p.Watch != 0xFFFF ? GetPlayer(p.Watch) : null; }
				if (t == null) continue;
				p.State.Pos = t.State.Pos;
				p.State.Vel = Vec3.Zero;
				p.State.Stance = Stance.Standing;
			}
		}
	}
}
