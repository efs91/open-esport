using System;
using System.Collections.Generic;
using Godot;

namespace Openesport.Online
{
	/// <summary>Projection locale des impacts sur les triangles des rochers instanciés de Frontier.
	/// Géométrie visuelle en cache et grille de proximité ; aucun corps physique ni message réseau ajouté.</summary>
	public sealed class RockImpactGeometry
	{
		private const float Cell = 16f;
		private sealed class Rock
		{
			public TriangleMesh Mesh;
			public Transform3D Transform, Inverse;
			public Basis NormalBasis;
			public Aabb Proxy;
			public float Probe;
		}
		private readonly Dictionary<(int, int), List<Rock>> _cells = new();
		private const string Data = "res://maps/frontiere01/data/";

		public static RockImpactGeometry Load(string worldPath)
		{
			var geometry = new RockImpactGeometry();
			if (worldPath.GetFile().ToLowerInvariant() != "frontiere01.world") return geometry;
			string path = Data + "rock_impact_geometry.json";
			if (!Godot.FileAccess.FileExists(path)) return geometry;
			var manifest = Json.ParseString(Godot.FileAccess.GetFileAsString(path)).AsGodotArray();
			var models = new Dictionary<string, (TriangleMesh Mesh, Aabb Bounds)>();
			foreach (var entry in manifest)
			{
				var m = entry.AsGodotDictionary(); var name = m["model"].AsString();
				if (!models.TryGetValue(name, out var model))
				{
					var scene = GD.Load<PackedScene>("res://maps/frontiere01/models/" + name + ".glb");
					if (scene == null) continue;
					var node = scene.Instantiate(); var faces = new List<Vector3>();
					Collect(node, Transform3D.Identity, faces); node.Free();
					if (faces.Count == 0) continue;
					var triangles = new TriangleMesh(); triangles.CreateFromFaces(faces.ToArray());
					var bounds = new Aabb(faces[0], Vector3.Zero);
					foreach (var v in faces) bounds = bounds.Expand(v);
					model = (triangles, bounds); models[name] = model;
				}
				var mesh = model.Mesh; var localBounds = model.Bounds;
				var packed = m["instances"].AsGodotArray(); var values = new float[packed.Count];
				for (int n = 0; n < values.Length; n++) values[n] = packed[n].AsSingle();
				for (int i = 0; i + 11 < values.Length; i += 12)
				{
					var basis = new Basis(new Vector3(values[i], values[i + 3], values[i + 6]), new Vector3(values[i + 1], values[i + 4], values[i + 7]), new Vector3(values[i + 2], values[i + 5], values[i + 8]));
					float scale = basis.X.Length();
					if (scale < .0001f || MathF.Abs(basis.Determinant()) < .000001f) continue;
					var at = new Vector3(values[i + 9], values[i + 10], values[i + 11]);
					var transform = new Transform3D(basis, at);
					// Même proxy que gen_nature_boxes.py, uniquement pour reconnaître le volume touché.
					var proxy = (transform * localBounds).Grow(.005f);
					if (proxy.End.Y - at.Y < .25f) continue;
					var rock = new Rock { Mesh = mesh, Transform = transform, Inverse = transform.AffineInverse(), NormalBasis = basis.Inverse().Transposed(),
						Proxy = proxy, Probe = (transform * localBounds).Size.Length() + .2f };
					for (int z = Key(proxy.Position.Z - .05f); z <= Key(proxy.End.Z + .05f); z++)
						for (int x = Key(proxy.Position.X - .05f); x <= Key(proxy.End.X + .05f); x++)
						{
							if (!geometry._cells.TryGetValue((x, z), out var list)) geometry._cells[(x, z)] = list = new List<Rock>();
							list.Add(rock);
						}
				}
			}
			return geometry;
		}

		/// <summary>Vrai si le contact correspond à un proxy de rocher ; found indique si une surface visible existe sur ce rayon.</summary>
		public bool Refine(ref ShotContact contact, Vector3 origin, Vector3 direction, Vector3 shotOrigin, out bool found)
		{
			found = false;
			var coarse = V(contact.Position);
			if (!_cells.TryGetValue((Key(coarse.X), Key(coarse.Z)), out var rocks)) return false;
			bool recognized = false; float nearest = float.MaxValue; int probes = 0;
			foreach (var rock in rocks)
			{
				var box = rock.Proxy;
				if (!box.Grow(.035f).HasPoint(coarse)) continue;

				recognized = true;
				if (++probes > 16) break;
				// Reculer jusqu'avant la surface visible : le proxy peut être plus petit que le modèle.
				float back = MathF.Min(rock.Probe, MathF.Max(0, (origin - shotOrigin).Dot(direction)));
				var start = origin - direction * back;
				var hit = rock.Mesh.IntersectSegment(rock.Inverse * start, rock.Inverse * (coarse + direction * rock.Probe));
				if (hit.Count == 0) continue;
				var p = rock.Transform * hit["position"].AsVector3();
				float along = (p - shotOrigin).Dot(direction);
				if (along < -.01f || along >= nearest) continue;
				var normal = (rock.NormalBasis * hit["normal"].AsVector3()).Normalized();
				if (normal.Dot(direction) > 0) normal = -normal;
				nearest = along; found = true; contact.Position = C(p); contact.Normal = C(normal);
			}
			return recognized;
		}

		private static void Collect(Node node, Transform3D parent, List<Vector3> faces)
		{
			var transform = node is Node3D spatial ? parent * spatial.Transform : parent;
			if (node is MeshInstance3D mi && mi.Mesh != null)
				foreach (var v in mi.Mesh.GetFaces()) faces.Add(transform * v);
			foreach (var child in node.GetChildren()) Collect(child, transform, faces);
		}
		private static int Key(float value) => (int)MathF.Floor(value / Cell);
		private static Vector3 V(OpenEsport.Core.Vec3 v) => new Vector3(v.X, v.Y, v.Z);
		private static OpenEsport.Core.Vec3 C(Vector3 v) => new OpenEsport.Core.Vec3(v.X, v.Y, v.Z);
	}
}
