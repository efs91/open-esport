using System;
using System.Collections.Generic;

namespace OpenEsport.Core
{
	/// <summary>Une ligne du récapitulatif de mort : dégâts reçus de quelqu'un (Received) ou infligés à quelqu'un, avec une arme, en un ou plusieurs coups.</summary>
	public struct DamageLine
	{
		public ushort Other;
		public byte Weapon;
		public ushort Damage;
		public byte Hits;
		public bool Received;
	}

	/// <summary>
	/// Récapitulatif de mort, envoyé au joueur éliminé : qui l'a tué (et avec quoi), puis les derniers échanges de dégâts, du plus récent au plus ancien.
	/// <see cref="Killer"/> = 0xFFFF : mort sans tueur (zone, chute).
	/// </summary>
	public sealed class DeathRecap
	{
		public const int MaxLines = 12;
		public ushort Killer = 0xFFFF;
		public byte Weapon;
		public List<DamageLine> Lines = new List<DamageLine>();

		public void Write(BitWriter w)
		{
			w.WriteByte((byte)MsgType.Recap);
			w.WriteUInt16(Killer);
			w.WriteByte(Weapon);
			int n = Math.Min(Lines.Count, MaxLines);
			w.WriteByte((byte)n);
			for (int i = 0; i < n; i++)
			{
				var l = Lines[i];
				w.WriteUInt16(l.Other); w.WriteByte(l.Weapon); w.WriteUInt16(l.Damage); w.WriteByte(l.Hits); w.WriteBool(l.Received);
			}
		}

		public static DeathRecap Read(BitReader r)
		{
			var d = new DeathRecap { Killer = r.ReadUInt16(), Weapon = r.ReadByte() };
			int n = Math.Min((int)r.ReadByte(), MaxLines);
			for (int i = 0; i < n && !r.Overflow; i++)
				d.Lines.Add(new DamageLine { Other = r.ReadUInt16(), Weapon = r.ReadByte(), Damage = r.ReadUInt16(), Hits = r.ReadByte(), Received = r.ReadBool() });
			return d;
		}
	}

	/// <summary>Bilan d'un joueur de l'équipe (résumé du match).</summary>
	public struct MemberSummary
	{
		public ushort Id;
		public ushort Kills, Assists, Knocks, Damage;
		/// <summary>Temps de survie (s).</summary>
		public ushort Seconds;
		public byte Revives;
	}

	/// <summary>Résumé du match pour une équipe : son classement (0 = encore en jeu) et le bilan de chacun. Envoyé à l'équipe à chaque élimination d'un des siens et à la fin.</summary>
	public sealed class TeamSummary
	{
		public byte Placement;
		public List<MemberSummary> Members = new List<MemberSummary>();

		public void Write(BitWriter w)
		{
			w.WriteByte((byte)MsgType.TeamSummary);
			w.WriteByte(Placement);
			int n = Math.Min(Members.Count, 16);
			w.WriteByte((byte)n);
			for (int i = 0; i < n; i++)
			{
				var m = Members[i];
				w.WriteUInt16(m.Id); w.WriteUInt16(m.Kills); w.WriteUInt16(m.Assists); w.WriteUInt16(m.Knocks); w.WriteUInt16(m.Damage); w.WriteUInt16(m.Seconds); w.WriteByte(m.Revives);
			}
		}

		public static TeamSummary Read(BitReader r)
		{
			var s = new TeamSummary { Placement = r.ReadByte() };
			int n = Math.Min((int)r.ReadByte(), 16);
			for (int i = 0; i < n && !r.Overflow; i++)
				s.Members.Add(new MemberSummary { Id = r.ReadUInt16(), Kills = r.ReadUInt16(), Assists = r.ReadUInt16(), Knocks = r.ReadUInt16(), Damage = r.ReadUInt16(), Seconds = r.ReadUInt16(), Revives = r.ReadByte() });
			return s;
		}
	}

	/// <summary>Assistances (comme dans Apex Legends) : avoir blessé un adversaire dans les 10 s avant qu'un coéquipier le mette à terre ou l'élimine.</summary>
	public static class AssistRules
	{
		public const float WindowSeconds = 10f;
	}
}
