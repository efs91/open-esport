using System;
using System.Collections.Generic;
using OpenEsport.Core;

namespace Openesport.Online
{
	public enum ShotSurface : byte { Wall, Glass, Shield }

	public struct ShotContact
	{
		public float Distance;
		public Vec3 Position, Normal;
		public ShotSurface Surface;
		public int SurfaceId;
	}

	/// <summary>Collision purement visuelle : réutilise le monde et les états déjà reçus, sans requête réseau ni dégâts.</summary>
	public sealed class ShotCollision
	{
		public readonly StaticWorld World;
		public IReadOnlyList<GadgetInfo> Gadgets { get; set; } = Array.Empty<GadgetInfo>();
		public ShotCollision(StaticWorld world) { World = world; }

		public bool Raycast(Vec3 origin, Vec3 direction, float distance, out ShotContact contact)
		{
			contact = default;
			if (distance <= 0.0001f) return false;
			bool hit = World.Raycast(origin, direction, distance, out float nearest, out int pane, out var surfaceNormal, out int convexBox);
			if (hit)
			{
				contact = new ShotContact { Distance = nearest, Position = origin + direction * nearest,
					Normal = surfaceNormal, Surface = pane >= 0 ? ShotSurface.Glass : ShotSurface.Wall, SurfaceId = pane >= 0 ? pane : convexBox };
			}
			else nearest = distance;
			for (int i = 0; i < Gadgets.Count; i++)
			{
				var g = Gadgets[i]; float t; Vec3 normal;
				if (g.Kind == GadgetKind.Dome)
				{
					if (!GadgetShapes.RaySphereSurface(origin, direction, g.Pos, g.Radius, nearest, out t) || origin.Y + direction.Y * t < g.Pos.Y - .3f) continue;
					normal = (origin + direction * t - g.Pos).Normalized();
				}
				else if (g.Kind == GadgetKind.ReviveWall)
				{
					if (!GadgetShapes.RayWall(origin, direction, g.Pos, g.Pos2, nearest, out t)) continue;
					normal = new Vec3(g.Pos2.X, 0, g.Pos2.Z).Normalized();
				}
				else continue;
				if (normal.Dot(direction) > 0) normal = normal * -1f;
				nearest = t; hit = true;
				contact = new ShotContact { Distance = t, Position = origin + direction * t, Normal = normal, Surface = ShotSurface.Shield, SurfaceId = g.Id };
			}
			return hit;
		}

		/// <summary>Sorte du gadget touché (dôme, mur de réanimation), pour le son de l'impact.</summary>
		public GadgetKind GadgetKindOf(int id)
		{
			for (int i = 0; i < Gadgets.Count; i++)
				if (Gadgets[i].Id == id) return Gadgets[i].Kind;
			return GadgetKind.None;
		}

		public bool SurfaceExists(ShotSurface surface, int id)
		{
			if (surface == ShotSurface.Wall) return true;
			if (surface == ShotSurface.Glass) return id >= 0 && id < World.Windows.Length && World.Windows[id].Health > 0;
			for (int i = 0; i < Gadgets.Count; i++)
				if (Gadgets[i].Id == id && (Gadgets[i].Kind == GadgetKind.Dome || Gadgets[i].Kind == GadgetKind.ReviveWall)) return true;
			return false;
		}
	}
}
