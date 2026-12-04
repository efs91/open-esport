using System;
using System.Diagnostics;
using System.IO;
using Godot;
using OpenEsport.Core;
using Openesport.Online;

/// <summary>Vérification hors ligne des volumes réels de Frontier et de la projection des impacts.</summary>
public partial class RockCollisionCheck : Node
{
	public override void _Ready()
	{
		try
		{
			const string path = "res://assets/maps/frontiere01.world";
			var watch = Stopwatch.StartNew();
			var geometry = RockImpactGeometry.Load(path);
			long preparation = watch.ElapsedMilliseconds;
			var data = WorldData.Load(new MemoryStream(Godot.FileAccess.GetFileAsBytes(path)));
			var world = new StaticWorld(data);
			var collision = new ShotCollision(world);
			int hits = 0, refined = 0, checkedFaces = 0, invalid = 0;
			watch.Restart();
			for (int i = 0; i < data.Convexes.Count; i += 5)
			{
				var box = data.Boxes[data.Convexes[i].BoxIndex];
				var center = (box.Min + box.Max) * .5f;
				var origin = new Vector3(box.Min.X - 2, center.Y, center.Z);
				var direction = Vector3.Right;
				if (!collision.Raycast(C(origin), new Vec3(1,0,0), box.Max.X - box.Min.X + 4, out var contact) || contact.Surface != ShotSurface.Wall || contact.SurfaceId < 0) continue;
				hits++;
				if (!geometry.Refine(ref contact, origin, direction, origin, out bool found) || !found) continue;
				refined++;
				var p = V(contact.Position); var n = V(contact.Normal);
				var second = contact;
				// Le point doit bien être sur un triangle, pas simplement sur le volume simplifié.
				if (geometry.Refine(ref second, p + n * .02f, -n, p + n * .02f, out found) && found)
				{
					checkedFaces++;
					// Un triangle voisin peut masquer le point à moins des 2 cm de recul de cette sonde.
					if (V(second.Position).DistanceTo(p) > .0205f || MathF.Abs(n.Length() - 1f) > .001f) invalid++;
				}
			}
			GD.Print($"ROCK_CHECK hulls={data.Convexes.Count} rayHits={hits} projected={refined} verifiedOnMesh={checkedFaces} invalid={invalid} cacheMs={preparation} queriesMs={watch.ElapsedMilliseconds}");
			GetTree().Quit(invalid == 0 && refined > 100 && checkedFaces > 100 ? 0 : 1);
		}
		catch (Exception error) { GD.PrintErr(error); GetTree().Quit(1); }
	}
	private static Vec3 C(Vector3 v) => new Vec3(v.X, v.Y, v.Z);
	private static Vector3 V(Vec3 v) => new Vector3(v.X, v.Y, v.Z);
}
