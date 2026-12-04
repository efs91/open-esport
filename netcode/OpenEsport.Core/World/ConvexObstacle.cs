using System;

namespace OpenEsport.Core
{
	/// <summary>Volume convexe statique, défini par quelques demi-espaces normal·point ≤ distance.
	/// BoxIndex désigne uniquement son enveloppe dans la grille ; la boîte n'est jamais utilisée comme collision pleine.</summary>
	public sealed class ConvexObstacle
	{
		public int BoxIndex;
		public Plane[] Planes = Array.Empty<Plane>();
		public struct Plane
		{
			public Vec3 Normal;
			public float Distance;
			public Plane(Vec3 normal, float distance) { Normal = normal; Distance = distance; }
		}

		public bool Raycast(Vec3 origin, Vec3 direction, float maximum, out float distance, out Vec3 normal)
		{
			float enter = 0f, exit = maximum; normal = -direction;
			foreach (var plane in Planes)
			{
				float denominator = plane.Normal.Dot(direction), available = plane.Distance - plane.Normal.Dot(origin);
				if (MathF.Abs(denominator) < 1e-7f) { if (available < -1e-5f) { distance = 0; return false; } continue; }
				float t = available / denominator;
				if (denominator < 0) { if (t > enter) { enter = t; normal = plane.Normal; } }
				else exit = MathF.Min(exit, t);
				if (enter > exit) { distance = 0; return false; }
			}
			distance = enter;
			return exit >= 0f && enter <= maximum;
		}

		public bool TopAt(float x, float z, out float top)
		{
			float low = float.NegativeInfinity; top = float.PositiveInfinity;
			foreach (var plane in Planes)
			{
				var n = plane.Normal; float available = plane.Distance - n.X * x - n.Z * z;
				if (MathF.Abs(n.Y) < 1e-7f) { if (available < -1e-5f) return false; continue; }
				float y = available / n.Y;
				if (n.Y > 0) top = MathF.Min(top, y); else low = MathF.Max(low, y);
				if (low > top) return false;
			}
			return float.IsFinite(top) && low <= top;
		}

		/// <summary>Repousse horizontalement le cylindre du joueur, avec une marge de marche verticale.</summary>
		public void PushOut(ref Vec3 feet, float radius, float height, float stepHeight)
		{
			if (TopAt(feet.X, feet.Z, out float top) && top <= feet.Y + stepHeight + .0001f) return;
			float best = float.MaxValue; Vec3 direction = Vec3.Zero;
			foreach (var plane in Planes)
			{
				var n = plane.Normal;
				float horizontal = MathF.Sqrt(n.X * n.X + n.Z * n.Z);
				float expanded = plane.Distance + radius * horizontal - (n.Y >= 0 ? n.Y * stepHeight : n.Y * height);
				float penetration = expanded - n.Dot(feet);
				if (penetration <= 0f) return;
				if (horizontal < 1e-5f) continue;
				float move = penetration / horizontal;
				if (move < best) { best = move; direction = new Vec3(n.X / horizontal, 0, n.Z / horizontal); }
			}
			if (best < float.MaxValue) feet += direction * (best + .0001f);
		}
	}
}
