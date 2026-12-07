using System.Collections.Generic;

namespace OpenEsport.Core
{
	/// <summary>
	/// Carte de réanimation (battle royale en équipe) : un joueur éliminé la laisse tomber là où il meurt. Seuls ses coéquipiers peuvent la ramasser
	/// (elle ne va pas dans l'inventaire) ; à une balise de réanimation, celui qui porte des cartes fait revenir leurs propriétaires.
	/// </summary>
	public struct RespawnCard
	{
		/// <summary>Le joueur éliminé à qui elle appartient.</summary>
		public ushort Owner;
		public byte Team;
		/// <summary>Qui la porte ; <see cref="Ground"/> = au sol, à <see cref="Pos"/>.</summary>
		public ushort Carrier;
		public Vec3 Pos;
		public const ushort Ground = 0xFFFF;
		public readonly bool OnGround => Carrier == Ground;
	}

	/// <summary>Toutes les cartes de réanimation de la partie et les balises en cours d'utilisation (leur faisceau clignote).</summary>
	public sealed class RespawnState
	{
		public const int MaxCards = 200;
		public readonly List<RespawnCard> Cards = new List<RespawnCard>();
		/// <summary>Numéros des balises (ordre des points <see cref="MapPointKind.RespawnBeacon"/> de la carte) où quelqu'un réanime en ce moment.</summary>
		public readonly List<byte> ActiveBeacons = new List<byte>();

		public void Write(BitWriter w)
		{
			w.WriteByte((byte)MsgType.Respawn);
			int n = System.Math.Min(Cards.Count, MaxCards);
			w.WriteByte((byte)n);
			for (int i = 0; i < n; i++)
			{
				var c = Cards[i];
				w.WriteUInt16(c.Owner); w.WriteByte(c.Team); w.WriteUInt16(c.Carrier);
				if (c.OnGround) w.WriteVec3(c.Pos);
			}
			int b = System.Math.Min(ActiveBeacons.Count, 255);
			w.WriteByte((byte)b);
			for (int i = 0; i < b; i++) w.WriteByte(ActiveBeacons[i]);
		}

		public static RespawnState Read(BitReader r)
		{
			var s = new RespawnState();
			int n = r.ReadByte();
			for (int i = 0; i < n && !r.Overflow; i++)
			{
				var c = new RespawnCard { Owner = r.ReadUInt16(), Team = r.ReadByte(), Carrier = r.ReadUInt16() };
				if (c.OnGround) c.Pos = r.ReadVec3();
				s.Cards.Add(c);
			}
			int b = r.ReadByte();
			for (int i = 0; i < b && !r.Overflow; i++) s.ActiveBeacons.Add(r.ReadByte());
			return s;
		}

		/// <summary>Balises de réanimation de la carte, dans l'ordre (le numéro sert dans <see cref="ActiveBeacons"/>).</summary>
		public static List<MapPoint> Beacons(WorldData data)
		{
			var list = new List<MapPoint>();
			if (data != null) foreach (var p in data.PointsOf(MapPointKind.RespawnBeacon)) list.Add(p);
			return list;
		}

		/// <summary>Distance à laquelle on se sert d'une balise.</summary>
		public const float BeaconReach = 3.2f;
		/// <summary>Distance à laquelle on ramasse une carte.</summary>
		public const float CardReach = 2.5f;
	}
}
