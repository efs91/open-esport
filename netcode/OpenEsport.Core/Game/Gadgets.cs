using System;

namespace OpenEsport.Core
{
	/// <summary>Objets posés par les capacités des légendes, tels que les voient les clients (le serveur décide de tout).</summary>
	public enum GadgetKind : byte
	{
		None = 0,
		/// <summary>Vesper : faille posée. Pos et Pos2 = les deux bouts ; Value = vie restante (0-255).</summary>
		Rift = 1,
		/// <summary>Vesper : départ d'une faille en cours de pose (Owner la pose).</summary>
		RiftAnchor = 2,
		/// <summary>Halden : dôme. Pos = centre au sol, Radius ; Value = vie restante.</summary>
		Dome = 3,
		/// <summary>Kestrel : nuage de fumée. Pos = centre, Radius.</summary>
		Smoke = 4,
		/// <summary>Halden : zone bombardée. Pos = centre, Radius ; Value = 0 tant que les obus ne tombent pas encore, puis 255.</summary>
		Strike = 5,
		/// <summary>Kestrel : bande bombardée. Pos = balise, Pos2 = bout de la bande, Radius = demi-largeur.</summary>
		Barrage = 6,
		/// <summary>Tether : tyrolienne. Pos = départ du câble, Pos2 = arrivée ; Aux = emplacement (index du câble = câbles de la carte + Aux).</summary>
		Zipline = 7,
		/// <summary>Solace : drone de soin. Pos = drone, Radius ; Value = vie restante.</summary>
		HealDrone = 8,
		/// <summary>Solace : mur de protection pendant une réanimation. Pos = pied du mur, Pos2 = direction vers laquelle il fait face ; Value = résistance (0-255).</summary>
		ReviveWall = 9,
		/// <summary>Solace : capsule de ravitaillement en descente. Pos = point d'arrivée ; Value = descente (0 en haut, 255 posée).</summary>
		SupplyPod = 10,
		/// <summary>Tether : câble du grappin d'un autre joueur. Pos = point d'accroche ; Owner = le joueur.</summary>
		Grapple = 11,
	}

	public struct GadgetInfo
	{
		public ushort Id;
		public GadgetKind Kind;
		public byte Team;
		/// <summary>Joueur qui l'a posé (0xFFFF = aucun).</summary>
		public ushort Owner;
		public Vec3 Pos, Pos2;
		public float Radius;
		public byte Value, Aux;
		/// <summary>Faille : le chemin de Vesper (au plus <see cref="MaxRoute"/> points).</summary>
		public Vec3[] Route;
		public const int MaxRoute = 32;

		private static bool HasPos2(GadgetKind k) => k == GadgetKind.Rift || k == GadgetKind.Barrage || k == GadgetKind.Zipline || k == GadgetKind.ReviveWall || k == GadgetKind.Grapple;

		public void Write(BitWriter w)
		{
			w.WriteUInt16(Id);
			w.WriteByte((byte)Kind);
			w.WriteByte(Team);
			w.WriteUInt16(Owner);
			w.WriteVec3(Pos);
			if (HasPos2(Kind)) w.WriteVec3(Pos2);
			w.WriteFloat(Radius);
			w.WriteByte(Value);
			w.WriteByte(Aux);
			if (Kind == GadgetKind.Rift)
			{
				int n = Route == null ? 0 : Math.Min(Route.Length, MaxRoute);
				w.WriteByte((byte)n);
				// en décimètres par rapport à Pos
				for (int i = 0; i < n; i++)
				{
					w.WriteUInt16((ushort)(short)Math.Clamp(MathF.Round((Route[i].X - Pos.X) * 10f), short.MinValue, short.MaxValue));
					w.WriteUInt16((ushort)(short)Math.Clamp(MathF.Round((Route[i].Y - Pos.Y) * 10f), short.MinValue, short.MaxValue));
					w.WriteUInt16((ushort)(short)Math.Clamp(MathF.Round((Route[i].Z - Pos.Z) * 10f), short.MinValue, short.MaxValue));
				}
			}
		}

		public static GadgetInfo Read(BitReader r)
		{
			var g = new GadgetInfo { Id = r.ReadUInt16(), Kind = (GadgetKind)r.ReadByte(), Team = r.ReadByte(), Owner = r.ReadUInt16() };
			g.Pos = r.ReadVec3();
			if (HasPos2(g.Kind)) g.Pos2 = r.ReadVec3();
			g.Radius = r.ReadFloat();
			g.Value = r.ReadByte();
			g.Aux = r.ReadByte();
			if (g.Kind == GadgetKind.Rift)
			{
				int n = Math.Min((int)r.ReadByte(), MaxRoute);
				if (n >= 2)
				{
					g.Route = new Vec3[n];
					for (int i = 0; i < n; i++)
						g.Route[i] = new Vec3(g.Pos.X + (short)r.ReadUInt16() / 10f, g.Pos.Y + (short)r.ReadUInt16() / 10f, g.Pos.Z + (short)r.ReadUInt16() / 10f);
				}
				else for (int i = 0; i < n; i++) { r.ReadUInt16(); r.ReadUInt16(); r.ReadUInt16(); }
			}
			return g;
		}
	}

	/// <summary>Géométrie commune au serveur (balles arrêtées, vue des bots) et au client (dessin) : dôme, mur, fumée.</summary>
	public static class GadgetShapes
	{
		/// <summary>Demi-largeur et hauteur du mur de protection de Solace.</summary>
		public const float WallHalfWidth = 1.4f, WallHeight = 1.9f;

		/// <summary>Premier passage d'un segment à travers la surface d'une sphère (entrée ou sortie), à une distance ≤ maxDist.</summary>
		public static bool RaySphereSurface(Vec3 o, Vec3 d, Vec3 c, float r, float maxDist, out float t)
		{
			t = 0f;
			var oc = o - c;
			float b = oc.Dot(d), cc = oc.Dot(oc) - r * r;
			float disc = b * b - cc;
			if (disc < 0f) return false;
			float s = MathF.Sqrt(disc);
			float t1 = -b - s, t2 = -b + s;
			if (t1 > 1e-4f && t1 <= maxDist) { t = t1; return true; }
			if (t2 > 1e-4f && t2 <= maxDist) { t = t2; return true; }
			return false;
		}

		/// <summary>Le segment traverse-t-il l'intérieur d'une sphère (fumée) ?</summary>
		public static bool SegmentThroughSphere(Vec3 a, Vec3 b, Vec3 c, float r)
		{
			var ab = b - a;
			float len2 = ab.Dot(ab);
			float t = len2 > 1e-6f ? Math.Clamp((c - a).Dot(ab) / len2, 0f, 1f) : 0f;
			var p = a + ab * t;
			return (p - c).LengthSquared() < r * r;
		}

		/// <summary>Le mur : rectangle vertical au pied <paramref name="foot"/>, tourné vers <paramref name="facing"/> (horizontal).</summary>
		public static bool RayWall(Vec3 o, Vec3 d, Vec3 foot, Vec3 facing, float maxDist, out float t)
		{
			t = 0f;
			var n = new Vec3(facing.X, 0f, facing.Z).Normalized();
			float denom = n.Dot(d);
			if (MathF.Abs(denom) < 1e-5f) return false;
			t = (foot - o).Dot(n) / denom;
			if (t <= 1e-4f || t > maxDist) return false;
			var p = o + d * t - foot;
			var side = new Vec3(-n.Z, 0f, n.X);
			return MathF.Abs(p.Dot(side)) <= WallHalfWidth && p.Y >= -0.1f && p.Y <= WallHeight;
		}
	}
}
