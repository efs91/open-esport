using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using OpenEsport.Core;

namespace Openesport.Online
{
	/// <summary>
	/// Outil (hors jeu) : exporte le relief d'une carte Godot (Terrain3D) vers le fichier .world que le serveur et les clients
	/// chargent pour calculer exactement les mêmes collisions.
	///
	/// Lancement :  Godot --headless --path . res://tools/export_world.tscn -- --map=res://demo/Demo.tscn --out=res://assets/maps/demo.world
	/// </summary>
	public partial class WorldExporter : Node
	{
		private const float Cell = 2f;

		public override async void _Ready()
		{
			string map = "res://scenes/maps/Frontiere01.tscn", output = "res://assets/maps/frontiere01.world";
			string extras = "res://maps/frontiere01/data/buildings_final.json", nature = "res://maps/frontiere01/data/nature_boxes.json";
			foreach (var arg in OS.GetCmdlineUserArgs())
			{
				if (arg.StartsWith("--map=")) map = arg.Substring(6);
				else if (arg.StartsWith("--out=")) output = arg.Substring(6);
				else if (arg.StartsWith("--extras=")) extras = arg.Substring(9);
				else if (arg.StartsWith("--nature=")) nature = arg.Substring(9);
			}

			try
			{
				var scene = GD.Load<PackedScene>(map).Instantiate();
				AddChild(scene);
				for (int i = 0; i < 10; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
				Export(scene, output, extras, nature);
			}
			catch (Exception e)
			{
				GD.PrintErr("[WorldExporter] " + e);
			}
			GetTree().Quit();
		}

		private static float Height(GodotObject source, Vector3 p)
		{
			return source.Call("get_height", p).AsSingle();
		}

		/// <summary>Carte simple d'un mode de jeu (sans Terrain3D) : sol plat, obstacles <see cref="CoverBox"/>, points d'attention <see cref="MapMarker"/>.</summary>
		private static void ExportSimple(SimpleMap map, Node sceneRoot, string output)
		{
			const float cell = 2f;
			float minX = -map.Size.X / 2f, minZ = -map.Size.Y / 2f;
			int width = (int)(map.Size.X / cell) + 1, depth = (int)(map.Size.Y / cell) + 1;
			var data = new WorldData { OriginX = minX, OriginZ = minZ, CellSize = cell, Width = width, Depth = depth, Heights = new float[width * depth] };
			var terrain = map.GetNodeOrNull("Terrain3D");
			if (terrain != null)
			{
				var source = terrain.Call("get_data").AsGodotObject();
				for (int z = 0; z < depth; z++)
					for (int x = 0; x < width; x++)
					{
						float h = Height(source, new Vector3(minX + x * cell, 0, minZ + z * cell));
						if (!float.IsFinite(h)) throw new InvalidOperationException("Région Terrain3D manquante dans la zone jouable.");
						data.Heights[z * width + x] = h;
					}
			}
			data.Quantize();
			int boxes = 0;
			void Walk(Node n)
			{
				foreach (var c in n.GetChildren())
				{
					if (c is CoverBox cb && cb.Solid)         // une dalle de sol (non solide) n'est pas un obstacle
					{
						var b = cb.WorldBounds();
						data.Boxes.Add(new OpenEsport.Core.Aabb(new Vec3(b.Position.X, b.Position.Y, b.Position.Z), new Vec3(b.End.X, b.End.Y, b.End.Z)));
						boxes++;
					}
					else if (c is ArenaJumpPad jp) data.Jumps.Add(jp.ToPad());
					else if (c is ArenaTeleporter tp) data.Teleports.Add(tp.ToTeleporter());
					else if (c is LootPoint lp)
					{
						if (lp.Activation != LootPoint.ActivationEnum.Désactivé) { var g = lp.GlobalPosition; data.LootSpawns.Add(lp.ToSpawn(new Vec3(g.X, g.Y, g.Z))); }
					}
					else if (c is MapMarker mm)
					{
						var g = mm.GlobalPosition;
						var pt = mm.ToPoint(new Vec3(g.X, g.Y, g.Z));
						data.Points.Add(pt);
						if (pt.Kind == MapPointKind.SpawnFfa || pt.Kind == MapPointKind.SpawnTeam) data.SpawnPoints.Add(pt.Pos);
					}
					Walk(c);
				}
			}
			Walk(sceneRoot);
			ExportBuildingColliders(sceneRoot, data);
			string path = ProjectSettings.GlobalizePath(output);
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			using (var fs = File.Create(path)) data.Save(fs);
			GD.Print($"[WorldExporter] carte simple écrite : {path} ({new FileInfo(path).Length / 1024} Ko), {boxes} obstacles, {data.Points.Count} points d'attention, {data.LootSpawns.Count} objets, {data.Jumps.Count} tremplins, {data.Teleports.Count} téléporteurs, empreinte {data.Checksum():X8}");
		}

		private static void ExportBuildingColliders(Node scene, WorldData data)
		{
			var zonesNode = scene.GetNodeOrNull<Node>("Zones");
			if (zonesNode != null)
			{
				int sceneBoxes = 0;
				void WalkBoxes(Node n)
				{
					foreach (var c in n.GetChildren())
					{
						if (c is CollisionShape3D cs && cs.Shape is BoxShape3D bs && !cs.Disabled)
						{
							var xf = cs.GlobalTransform;
							var h = bs.Size / 2f;
							var mn = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
							var mx = new Vector3(float.MinValue, float.MinValue, float.MinValue);
							for (int k = 0; k < 8; k++)
							{
								var p = xf * new Vector3((k & 1) == 0 ? -h.X : h.X, (k & 2) == 0 ? -h.Y : h.Y, (k & 4) == 0 ? -h.Z : h.Z);
								mn = new Vector3(MathF.Min(mn.X, p.X), MathF.Min(mn.Y, p.Y), MathF.Min(mn.Z, p.Z));
								mx = new Vector3(MathF.Max(mx.X, p.X), MathF.Max(mx.Y, p.Y), MathF.Max(mx.Z, p.Z));
							}
							var collection = cs.IsInGroup("window_panes") ? data.Panes : data.Boxes;
							collection.Add(new OpenEsport.Core.Aabb(new Vec3(mn.X, mn.Y, mn.Z), new Vec3(mx.X, mx.Y, mx.Z)));
							sceneBoxes++;
						}
						WalkBoxes(c);
					}
				}
				WalkBoxes(zonesNode);
				if (sceneBoxes > 0) GD.Print($"[WorldExporter] boîtes des scènes de bâtiments (Zones) : {sceneBoxes}");
			}
		}

		private static SimpleMap FindSimple(Node n)
		{
			if (n is SimpleMap sm) return sm;
			foreach (var c in n.GetChildren()) { var r = FindSimple(c); if (r != null) return r; }
			return null;
		}

		private void Export(Node scene, string output, string extras, string nature)
		{
			var simple = FindSimple(scene);
			if (simple != null) { ExportSimple(simple, scene, output); return; }
			if (scene.HasMethod("export_info")) { ExportRelief(scene, output); return; }
			var terrain = scene.FindChild("Terrain3D", true, false);
			if (terrain == null) throw new InvalidOperationException("Aucun nœud Terrain3D dans la carte");
			GodotObject source = terrain.HasMethod("get_data") ? terrain.Call("get_data").AsGodotObject()
				: terrain.HasMethod("get_storage") ? terrain.Call("get_storage").AsGodotObject() : terrain;
			GD.Print($"[WorldExporter] source des hauteurs : {source.GetClass()}");

			// étendue du relief : sondage grossier de part et d'autre de l'origine
			float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
			const float probeStep = 16f, probeRange = 3000f;
			for (float z = -probeRange; z <= probeRange; z += probeStep)
				for (float x = -probeRange; x <= probeRange; x += probeStep)
				{
					float h = Height(source, new Vector3(x, 0, z));
					if (float.IsNaN(h)) continue;
					minX = MathF.Min(minX, x); maxX = MathF.Max(maxX, x);
					minZ = MathF.Min(minZ, z); maxZ = MathF.Max(maxZ, z);
				}
			if (minX > maxX) throw new InvalidOperationException("Le terrain ne renvoie aucune hauteur");
			minX = MathF.Floor(minX / Cell) * Cell; minZ = MathF.Floor(minZ / Cell) * Cell;
			int width = (int)((maxX - minX) / Cell) + 2, depth = (int)((maxZ - minZ) / Cell) + 2;
			GD.Print($"[WorldExporter] étendue : x {minX}..{maxX}, z {minZ}..{maxZ} -> grille {width}x{depth}");

			var data = new WorldData { OriginX = minX, OriginZ = minZ, CellSize = Cell, Width = width, Depth = depth, Heights = new float[width * depth] };
			float fallback = float.MaxValue;
			var holes = new List<int>();
			for (int z = 0; z < depth; z++)
				for (int x = 0; x < width; x++)
				{
					float h = Height(source, new Vector3(minX + x * Cell, 0, minZ + z * Cell));
					if (float.IsNaN(h)) { holes.Add(z * width + x); h = 0; }
					else fallback = MathF.Min(fallback, h);
					data.Heights[z * width + x] = h;
				}
			foreach (int i in holes) data.Heights[i] = fallback; // trous : on pose le sol au point le plus bas
			data.Quantize();
			GD.Print($"[WorldExporter] hauteurs : {data.MinHeight:F1} à {data.MaxHeight:F1} m, {holes.Count} trous comblés");

			// bâtiments : boîtes de collision, butin à l'intérieur et points d'apparition (produits par tools/map/gen_buildings.py)
			bool hasExtras = Godot.FileAccess.FileExists(extras);
			var lootPoints = LootPoint.FindAll(scene);
			bool hasLootPoints = lootPoints.Count > 0;
			var rng = new Random(7);
			var spawnNode = scene.GetNodeOrNull<Node3D>("SpawnPoint");
			Vector3 origin = spawnNode != null ? spawnNode.GlobalPosition : new Vector3((minX + maxX) / 2, 0, (minZ + maxZ) / 2);
			if (hasExtras)
			{
				var dict = Godot.Json.ParseString(Godot.FileAccess.GetFileAsString(extras)).AsGodotDictionary();
				foreach (var v in dict["boxes"].AsGodotArray())
				{
					var bx = v.AsGodotArray();
					data.Boxes.Add(new OpenEsport.Core.Aabb(new Vec3(bx[0].AsSingle(), bx[1].AsSingle(), bx[2].AsSingle()), new Vec3(bx[3].AsSingle(), bx[4].AsSingle(), bx[5].AsSingle())));
				}
				foreach (var v in dict["spawns"].AsGodotArray())
				{
					var sp = v.AsGodotArray();
					data.SpawnPoints.Add(new Vec3(sp[0].AsSingle(), sp[1].AsSingle(), sp[2].AsSingle()));
				}
				// le butin vient des points de la scène (nœuds LootPoint) ; l'ancien fichier ne sert que si la carte n'en a pas
				if (!hasLootPoints)
					foreach (var v in dict["loot"].AsGodotArray())
					{
						var lp = v.AsGodotArray();
						data.LootSpawns.Add(new LootSpawn { Pos = new Vec3(lp[0].AsSingle(), lp[1].AsSingle(), lp[2].AsSingle()), ItemId = ItemIds.None, Count = 0 });
					}
				GD.Print($"[WorldExporter] bâtiments : {data.Boxes.Count} boîtes, {data.LootSpawns.Count} objets, {data.SpawnPoints.Count} apparitions");
			}
			else
			{
				data.SpawnPoints.Add(new Vec3(origin.X, data.HeightAt(origin.X, origin.Z), origin.Z));
				for (int i = 0; i < 40; i++)
				{
					float a = (float)(rng.NextDouble() * Math.PI * 2), r = 8f + (float)rng.NextDouble() * 70f;
					float x = origin.X + MathF.Cos(a) * r, z = origin.Z + MathF.Sin(a) * r;
					data.SpawnPoints.Add(new Vec3(x, data.HeightAt(x, z), z));
				}
				ScatterLoot(data, rng, origin.X, origin.Z, 90f, 140);
			}

			// arbres, rochers et falaises (tools/map/gen_nature_boxes.py)
			if (Godot.FileAccess.FileExists(nature))
			{
				var nd = Godot.Json.ParseString(Godot.FileAccess.GetFileAsString(nature)).AsGodotDictionary();
				int natureStart = data.Boxes.Count;
				foreach (var v in nd["boxes"].AsGodotArray())
				{
					var bx = v.AsGodotArray();
					data.Boxes.Add(new OpenEsport.Core.Aabb(new Vec3(bx[0].AsSingle(), bx[1].AsSingle(), bx[2].AsSingle()), new Vec3(bx[3].AsSingle(), bx[4].AsSingle(), bx[5].AsSingle())));
				}
				if (nd.ContainsKey("convex"))
					foreach (var value in nd["convex"].AsGodotArray())
					{
						var item = value.AsGodotDictionary();
						var model = nd["convex_models"].AsGodotDictionary()[item["model"]].AsGodotDictionary();
						var planes = model["planes"].AsGodotArray(); var t = item["transform"].AsGodotArray();
						var basis = new Basis(new Vector3(t[0].AsSingle(), t[3].AsSingle(), t[6].AsSingle()), new Vector3(t[1].AsSingle(), t[4].AsSingle(), t[7].AsSingle()), new Vector3(t[2].AsSingle(), t[5].AsSingle(), t[8].AsSingle()));
						var normals = basis.Inverse().Transposed(); var rockOrigin = new Vector3(t[9].AsSingle(), t[10].AsSingle(), t[11].AsSingle());
						var hull = new ConvexObstacle { BoxIndex = natureStart + item["box"].AsInt32(), Planes = new ConvexObstacle.Plane[planes.Count] };
						for (int i = 0; i < planes.Count; i++)
						{
							var p = planes[i].AsGodotArray();
							var normal = normals * new Vector3(p[0].AsSingle(), p[1].AsSingle(), p[2].AsSingle()); float length = normal.Length();
							float offset = (p[3].AsSingle() + normal.Dot(rockOrigin)) / length; normal /= length;
							hull.Planes[i] = new ConvexObstacle.Plane(new Vec3(normal.X, normal.Y, normal.Z), offset);
						}
						data.Convexes.Add(hull);
					}
				GD.Print($"[WorldExporter] avec la nature : {data.Boxes.Count} enveloppes, {data.Convexes.Count} rochers convexes");
			}

			// bâtiments éditables dans Godot (Zones/A_Orion…) : les boîtes de collision (CollisionShape3D + BoxShape3D) posées dans les scènes
			// de bâtiments sont lues directement, avec leur transformation dans la carte. Sans ces nœuds, rien n'est ajouté.
			ExportBuildingColliders(scene, data);

			// tyroliennes : câbles, tremplins et piliers (tools/map/gen_ziplines.py)
			string zipPath = "res://maps/frontiere01/data/ziplines.json";
			if (Godot.FileAccess.FileExists(zipPath))
			{
				var zd = Godot.Json.ParseString(Godot.FileAccess.GetFileAsString(zipPath)).AsGodotDictionary();
				foreach (var lv in zd["lines"].AsGodotArray())
				{
					var pts = lv.AsGodotDictionary()["points"].AsGodotArray();
					var zl = new ZipLine { Points = new Vec3[pts.Count] };
					for (int i = 0; i < pts.Count; i++) { var pp = pts[i].AsGodotArray(); zl.Points[i] = new Vec3(pp[0].AsSingle(), pp[1].AsSingle(), pp[2].AsSingle()); }
					zl.Build();
					data.Ziplines.Add(zl);
				}
				foreach (var pv in zd["pads"].AsGodotArray())
				{
					var pd = pv.AsGodotDictionary(); var pos = pd["pos"].AsGodotArray();
					data.Pads.Add(new LaunchPad { Pos = new Vec3(pos[0].AsSingle(), pos[1].AsSingle(), pos[2].AsSingle()), Line = (ushort)pd["line"].AsInt32(), Dist = pd["dist"].AsSingle() });
				}
				string pbPath = "res://maps/frontiere01/data/zipline_boxes.json";
				if (Godot.FileAccess.FileExists(pbPath))
					foreach (var v in Godot.Json.ParseString(Godot.FileAccess.GetFileAsString(pbPath)).AsGodotDictionary()["boxes"].AsGodotArray())
					{
						var bx = v.AsGodotArray();
						data.Boxes.Add(new OpenEsport.Core.Aabb(new Vec3(bx[0].AsSingle(), bx[1].AsSingle(), bx[2].AsSingle()), new Vec3(bx[3].AsSingle(), bx[4].AsSingle(), bx[5].AsSingle())));
					}
				GD.Print($"[WorldExporter] tyroliennes : {data.Ziplines.Count} câbles, {data.Pads.Count} tremplins");
			}

			if (hasLootPoints)
			{
				// butin et coffres : les points posés dans la scène (dossier Loot) ; les points désactivés ne sont pas exportés
				int off = 0, chests = 0, random = 0;
				foreach (var lp in lootPoints)
				{
					if (lp.Activation == LootPoint.ActivationEnum.Désactivé) { off++; continue; }
					var g = lp.GlobalPosition;
					float y = lp.SnapToTerrain ? data.HeightAt(g.X, g.Z) : g.Y;
					var spawn = lp.ToSpawn(new Vec3(g.X, y, g.Z));
					data.LootSpawns.Add(spawn);
					if (spawn.IsChest) chests++;
					if (spawn.Mode == LootSpawn.ModeRandom) random++;
				}
				GD.Print($"[WorldExporter] points de butin de la scène : {data.LootSpawns.Count} exportés ({chests} coffres, {random} au hasard), {off} désactivés");
			}
			else
			{
				// butin en extérieur, réparti sur la carte jouable (hors bâtiments et pentes raides)
				float cx = (minX + maxX) / 2, cz = (minZ + maxZ) / 2;
				ScatterLoot(data, rng, cx, cz, MathF.Min(maxX - minX, maxZ - minZ) * 0.38f, hasExtras ? 420 : 500);
				// anciennes cartes sans points : un emplacement sur douze devient un coffre
				for (int i = 0; i < data.LootSpawns.Count; i += 12) { var l = data.LootSpawns[i]; l.Kind = LootSpawn.KindChest; data.LootSpawns[i] = l; }
			}

			string path = ProjectSettings.GlobalizePath(output);
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			using (var fs = File.Create(path)) data.Save(fs);
			GD.Print($"[WorldExporter] carte écrite : {path} ({new FileInfo(path).Length / 1024} Ko), {data.LootSpawns.Count} objets, empreinte {data.Checksum():X8}");
		}

		// ------------------------------------------------------------------ carte à relief maillé (Frontière V3)

		/// <summary>
		/// Carte dont le relief est un maillage construit par son script (Frontière V3, scripts/maps/frontiere_v3.gd) : la grille de hauteurs vient des triangles
		/// du nœud « Relief », les obstacles de toutes les formes de collision des bâtiments, ponts, couverts, arbres et rochers, le butin des nœuds LootPoint (dossier Loot).
		/// Le script fournit export_info() : demi-côté, hauteur mortelle (ravins, mer), zones praticables pour la zone du battle royale.
		/// Écrit aussi le dessin de la carte (même nom, .png), calé sur l'étendue du fichier.
		/// </summary>
		private static void ExportRelief(Node scene, string output)
		{
			var info = scene.Call("export_info").AsGodotDictionary();
			float half = info["half"].AsSingle(), sea = info["sea"].AsSingle();
			var relief = scene.GetNode<MeshInstance3D>("Relief");
			int n = (int)(2 * half / Cell) + 1;
			var data = new WorldData { OriginX = -half, OriginZ = -half, CellSize = Cell, Width = n, Depth = n, Heights = new float[n * n] };
			Array.Fill(data.Heights, float.NegativeInfinity);

			// relief : chaque triangle pose sa hauteur sur les points de la grille qu'il couvre (le plus haut l'emporte : dessus des falaises)
			var faces = relief.Mesh.GetFaces();
			var xf = relief.GlobalTransform;
			for (int t = 0; t + 2 < faces.Length; t += 3)
			{
				Vector3 a = xf * faces[t], b = xf * faces[t + 1], c = xf * faces[t + 2];
				float area = (b.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (b.Z - a.Z);
				if (MathF.Abs(area) < 1e-6f) continue;          // triangle vertical (paroi) : pas de dessus
				int x0 = Math.Max(0, (int)MathF.Floor((MathF.Min(a.X, MathF.Min(b.X, c.X)) + half) / Cell));
				int x1 = Math.Min(n - 1, (int)MathF.Ceiling((MathF.Max(a.X, MathF.Max(b.X, c.X)) + half) / Cell));
				int z0 = Math.Max(0, (int)MathF.Floor((MathF.Min(a.Z, MathF.Min(b.Z, c.Z)) + half) / Cell));
				int z1 = Math.Min(n - 1, (int)MathF.Ceiling((MathF.Max(a.Z, MathF.Max(b.Z, c.Z)) + half) / Cell));
				for (int iz = z0; iz <= z1; iz++)
					for (int ix = x0; ix <= x1; ix++)
					{
						float px = -half + ix * Cell, pz = -half + iz * Cell;
						float w1 = ((b.X - px) * (c.Z - pz) - (c.X - px) * (b.Z - pz)) / area;
						float w2 = ((c.X - px) * (a.Z - pz) - (a.X - px) * (c.Z - pz)) / area;
						float w3 = 1f - w1 - w2;
						const float eps = -1e-4f;
						if (w1 < eps || w2 < eps || w3 < eps) continue;
						float y = w1 * a.Y + w2 * b.Y + w3 * c.Y;
						int i = iz * n + ix;
						if (y > data.Heights[i]) data.Heights[i] = y;
					}
			}
			int holes = 0;
			for (int i = 0; i < data.Heights.Length; i++) if (float.IsNegativeInfinity(data.Heights[i])) { data.Heights[i] = sea; holes++; }
			data.Quantize();
			// montagnes : le relief nettement au-dessus du sol praticable est interdit (ni pose, ni grappin, ni atterrissage)
			int forbidden = 0;
			if (scene.HasMethod("ground_height_at"))
				for (int iz = 0; iz < n; iz++)
					for (int ix = 0; ix < n; ix++)
					{
						int i = iz * n + ix;
						if (data.Heights[i] <= sea + 1f) continue;
						float ground = scene.Call("ground_height_at", new Vector2(-half + ix * Cell, -half + iz * Cell)).AsSingle();
						if (data.Heights[i] > ground + 4f) { data.SetForbidden(ix, iz, true); forbidden++; }
					}
			GD.Print($"[WorldExporter] relief interdit (montagnes) : {forbidden} points ({forbidden * Cell * Cell / 10000f:F1} ha)");
			GD.Print($"[WorldExporter] relief maillé : grille {n}x{n} de {Cell} m, hauteurs {data.MinHeight:F1} à {data.MaxHeight:F1} m, {holes} points en mer");

			// obstacles : toutes les formes de collision des corps statiques, sauf le relief lui-même
			var reliefBodies = new HashSet<Node>();
			foreach (var c in relief.GetChildren()) reliefBodies.Add(c);
			int boxes = 0, convexes = 0;
			void Walk(Node node)
			{
				foreach (var c in node.GetChildren())
				{
					if (reliefBodies.Contains(c) || c is LootPoint) continue;
					if (c is CollisionShape3D cs && !cs.Disabled && cs.Shape != null && cs.GetParent() is StaticBody3D)
						if (AddShape(cs, data)) convexes++; else boxes++;
					Walk(c);
				}
			}
			Walk(scene);
			// arbres (groupe hook_tree) : leur feuillage est une prise du grappin seulement (on ne s'y cogne pas, les balles passent)
			foreach (var node in scene.GetTree().GetNodesInGroup("hook_tree"))
			{
				if (node is not Node3D tree || !scene.IsAncestorOf(tree)) continue;
				Godot.Aabb? all = null;
				foreach (var m in tree.FindChildren("*", "MeshInstance3D", true, false))
					if (m is MeshInstance3D mi && mi.Mesh != null) { var bb = mi.GlobalTransform * mi.GetAabb(); all = all == null ? bb : all.Value.Merge(bb); }
				if (all == null) continue;
				var box = all.Value; var center = box.GetCenter(); var size = box.Size * new Vector3(0.55f, 1f, 0.55f);
				float bottom = tree.GlobalPosition.Y + MathF.Min(2.5f, box.Size.Y * 0.3f), top = box.End.Y;
				if (top - bottom < 1f) continue;
				data.HookBoxes.Add(new OpenEsport.Core.Aabb(new Vec3(center.X - size.X / 2, bottom, center.Z - size.Z / 2), new Vec3(center.X + size.X / 2, top, center.Z + size.Z / 2)));
			}
			GD.Print($"[WorldExporter] arbres : {data.HookBoxes.Count} couronnes où le grappin accroche");
			GD.Print($"[WorldExporter] obstacles : {data.Boxes.Count} enveloppes ({convexes} en volumes convexes), {data.Panes.Count} vitres");

			// butin : les nœuds LootPoint (dossier Loot), à déplacer, copier et multiplier dans l'éditeur
			int off = 0, chests = 0, buried = 0;
			foreach (var lp in LootPoint.FindAll(scene))
			{
				if (lp.Activation == LootPoint.ActivationEnum.Désactivé) { off++; continue; }
				var g = lp.GlobalPosition;
				float y = lp.SnapToTerrain ? data.HeightAt(g.X, g.Z) : g.Y;
				var spawn = lp.ToSpawn(new Vec3(g.X, y, g.Z));
				data.LootSpawns.Add(spawn);
				if (spawn.IsChest) chests++;
				foreach (var bx in data.Boxes)
					if (g.X > bx.Min.X && g.X < bx.Max.X && g.Z > bx.Min.Z && g.Z < bx.Max.Z && y + 0.3f > bx.Min.Y && y + 0.3f < bx.Max.Y)
					{
						buried++;
						GD.Print($"[WorldExporter]   dans un obstacle : {scene.GetPathTo(lp)} ({g.X:F1}, {y:F1}, {g.Z:F1}), boîte {bx.Min.X:F1},{bx.Min.Y:F1},{bx.Min.Z:F1} -> {bx.Max.X:F1},{bx.Max.Y:F1},{bx.Max.Z:F1}");
						break;
					}
			}
			GD.Print($"[WorldExporter] butin : {data.LootSpawns.Count} points ({chests} coffres), {off} désactivés" + (buried > 0 ? $", {buried} dans une enveloppe d'obstacle (à déplacer)" : ""));

			// apparitions : SpawnPoint, puis les points de butin en plein air (hors battle royale)
			var spawnNode = scene.GetNodeOrNull<Node3D>("SpawnPoint");
			if (spawnNode != null) { var s = spawnNode.GlobalPosition; data.SpawnPoints.Add(new Vec3(s.X, data.HeightAt(s.X, s.Z), s.Z)); }
			for (int i = 0; i < data.LootSpawns.Count && data.SpawnPoints.Count < 120; i += 7)
			{
				var p = data.LootSpawns[i].Pos;
				data.SpawnPoints.Add(new Vec3(p.X + 1.5f, data.HeightAt(p.X + 1.5f, p.Z), p.Z));
			}

			// marqueurs posés dans la scène (balises de réanimation…)
			foreach (var node in scene.FindChildren("*", "Marker3D", true, false))
				if (node is MapMarker mm)
				{
					var g = mm.GlobalPosition;
					data.Points.Add(mm.ToPoint(new Vec3(g.X, g.Y, g.Z)));
				}
			GD.Print($"[WorldExporter] balises de réanimation : {data.Points.FindAll(p => p.Kind == MapPointKind.RespawnBeacon).Count}");

			// ravins et mer, zones praticables (battle royale)
			data.Points.Add(new MapPoint { Kind = MapPointKind.DeathFloor, Pos = new Vec3(0, info["death_floor"].AsSingle(), 0) });
			foreach (var v in info["play_areas"].AsGodotArray())
			{
				var a = v.AsVector3();
				data.Points.Add(new MapPoint { Kind = MapPointKind.PlayArea, Pos = new Vec3(a.X, data.HeightAt(a.X, a.Y), a.Y), Radius = a.Z });
			}

			string path = ProjectSettings.GlobalizePath(output);
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			using (var fs = File.Create(path)) data.Save(fs);
			GD.Print($"[WorldExporter] carte écrite : {path} ({new FileInfo(path).Length / 1024} Ko), {data.LootSpawns.Count} objets, {data.Points.Count} points, empreinte {data.Checksum():X8}");
			DrawMinimap(scene, data, info, output.GetBaseName() + ".png");
		}

		/// <summary>Une forme de collision devient une boîte alignée (boîte, cylindre, sphère…) ou, si elle est tournée ou en pente, une enveloppe convexe (plans d'appui) dans sa boîte.</summary>
		private static bool AddShape(CollisionShape3D cs, WorldData data)
		{
			var xf = cs.GlobalTransform;
			var points = new List<Vector3>();
			var normals = new List<Vector3>();
			switch (cs.Shape)
			{
				case BoxShape3D bs:
				{
					var h = bs.Size / 2f;
					for (int k = 0; k < 8; k++) points.Add(new Vector3((k & 1) == 0 ? -h.X : h.X, (k & 2) == 0 ? -h.Y : h.Y, (k & 4) == 0 ? -h.Z : h.Z));
					normals.AddRange(new[] { Vector3.Right, Vector3.Left, Vector3.Up, Vector3.Down, Vector3.Back, Vector3.Forward });
					break;
				}
				case CylinderShape3D cy:
					for (int k = 0; k < 8; k++) points.Add(new Vector3((k & 1) == 0 ? -cy.Radius : cy.Radius, (k & 2) == 0 ? -cy.Height / 2 : cy.Height / 2, (k & 4) == 0 ? -cy.Radius : cy.Radius));
					break;
				case CapsuleShape3D cp:
					for (int k = 0; k < 8; k++) points.Add(new Vector3((k & 1) == 0 ? -cp.Radius : cp.Radius, (k & 2) == 0 ? -cp.Height / 2 : cp.Height / 2, (k & 4) == 0 ? -cp.Radius : cp.Radius));
					break;
				case SphereShape3D sp:
					for (int k = 0; k < 8; k++) points.Add(new Vector3((k & 1) == 0 ? -sp.Radius : sp.Radius, (k & 2) == 0 ? -sp.Radius : sp.Radius, (k & 4) == 0 ? -sp.Radius : sp.Radius));
					break;
				case ConvexPolygonShape3D cv:
					points.AddRange(cv.Points);
					break;
				case ConcavePolygonShape3D cc when cc.GetFaces().Length > 36:
				{
					// maillage creux ou bosselé (rocher, carrosserie…) : une seule enveloppe convexe le gonflerait (on butait sur du vide),
					// il est découpé en plusieurs volumes convexes qui suivent sa forme
					var parts = Decompose(cc);
					if (parts.Count > 1)
					{
						bool any = false;
						foreach (var part in parts) any |= AddHull(cs, xf, new List<Vector3>(part), new List<Vector3>(), data);
						return any;
					}
					points.AddRange(cc.GetFaces());
					break;
				}
				case ConcavePolygonShape3D cc:
				{
					var f = cc.GetFaces();
					points.AddRange(f);
					for (int t = 0; t + 2 < f.Length; t += 3)
					{
						var nrm = (f[t + 1] - f[t]).Cross(f[t + 2] - f[t]);
						if (nrm.LengthSquared() > 1e-10f) normals.Add(nrm.Normalized());
					}
					break;
				}
				default:
					return false;
			}
			return AddHull(cs, xf, points, normals, data);
		}

		private static readonly Dictionary<string, List<Vector3[]>> _decomposed = new();

		/// <summary>Découpe un maillage de collision en volumes convexes (V-HACD de Godot) ; même maillage, même découpe (cache).</summary>
		private static List<Vector3[]> Decompose(ConcavePolygonShape3D shape)
		{
			var faces = shape.GetFaces();
			string key = $"{faces.Length}:{faces[0]}:{faces[faces.Length / 2]}:{faces[^1]}";
			if (_decomposed.TryGetValue(key, out var cached)) return cached;
			var result = new List<Vector3[]>();
			var arrays = new Godot.Collections.Array();
			arrays.Resize((int)Mesh.ArrayType.Max);
			arrays[(int)Mesh.ArrayType.Vertex] = faces;
			var mesh = new ArrayMesh();
			mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
			var holder = new MeshInstance3D { Mesh = mesh };
			holder.CreateMultipleConvexCollisions(new MeshConvexDecompositionSettings { MaxConvexHulls = 10, MaxConcavity = 0.03f, Resolution = 20000 });
			foreach (var c in holder.FindChildren("*", "CollisionShape3D", true, false))
				if (c is CollisionShape3D part && part.Shape is ConvexPolygonShape3D hull && hull.Points.Length >= 4) result.Add(hull.Points);
			holder.Free();
			_decomposed[key] = result;
			return result;
		}

		/// <summary>Un volume (points dans le repère de la forme) devient une boîte alignée, ou une enveloppe convexe dans sa boîte s'il est tourné ou en pente.</summary>
		private static bool AddHull(CollisionShape3D cs, Transform3D xf, List<Vector3> points, List<Vector3> normals, WorldData data)
		{
			if (points.Count == 0) return false;
			var world = new List<Vector3>(points.Count);
			foreach (var p in points) world.Add(xf * p);
			var mn = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
			var mx = new Vector3(float.MinValue, float.MinValue, float.MinValue);
			foreach (var p in world) { mn = mn.Min(p); mx = mx.Max(p); }
			var box = new OpenEsport.Core.Aabb(new Vec3(mn.X, mn.Y, mn.Z), new Vec3(mx.X, mx.Y, mx.Z));
			if (cs.IsInGroup("window_panes")) { data.Panes.Add(box); return false; }
			data.Boxes.Add(box);

			// directions des plans d'appui : les faces du volume (tournées comme lui), sinon 26 directions régulières
			var basis = xf.Basis.Inverse().Transposed();
			var dirs = new List<Vector3>();
			void AddDir(Vector3 d)
			{
				d = d.Normalized();
				foreach (var e in dirs) if (e.Dot(d) > 0.999f) return;
				dirs.Add(d);
			}
			foreach (var nrm in normals) { AddDir(basis * nrm); if (dirs.Count > 40) break; }
			if (normals.Count == 0 || dirs.Count > 40)
			{
				dirs.Clear();
				for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++) if (x != 0 || y != 0 || z != 0) AddDir(new Vector3(x, y, z));
			}
			// boîte alignée sur les axes : la boîte suffit
			bool aligned = true;
			foreach (var d in dirs) if (MathF.Abs(d.X) < 0.999f && MathF.Abs(d.Y) < 0.999f && MathF.Abs(d.Z) < 0.999f) { aligned = false; break; }
			if (aligned) return false;
			// les six faces de la boîte bornent toujours le volume (le format veut de 4 à 64 plans)
			foreach (var axis in new[] { Vector3.Right, Vector3.Left, Vector3.Up, Vector3.Down, Vector3.Back, Vector3.Forward }) AddDir(axis);
			if (dirs.Count > 64) dirs.RemoveRange(64, dirs.Count - 64);
			var planes = new List<ConvexObstacle.Plane>();
			foreach (var d in dirs)
			{
				float dist = float.MinValue;
				foreach (var p in world) dist = MathF.Max(dist, d.Dot(p));
				planes.Add(new ConvexObstacle.Plane(new Vec3(d.X, d.Y, d.Z), dist));
			}
			data.Convexes.Add(new ConvexObstacle { BoxIndex = data.Boxes.Count - 1, Planes = planes.ToArray() });
			return true;
		}

		/// <summary>Dessin de la carte (minicarte et grande carte) : la même étendue que le fichier .world, donc calé sur la scène et sur la zone.</summary>
		private static void DrawMinimap(Node scene, WorldData data, Godot.Collections.Dictionary info, string output)
		{
			const int size = 1024;
			var colors = info["colors"].AsGodotArray();
			var img = Image.CreateEmpty(size, size, false, Image.Format.Rgb8);
			float span = data.MaxX - data.MinX;
			Color forest = new Color(0.22f, 0.38f, 0.22f), trail = new Color(0.74f, 0.66f, 0.50f), rock = new Color(0.50f, 0.47f, 0.43f);
			Color water = new Color(0.16f, 0.30f, 0.40f), seaColor = new Color(0.10f, 0.20f, 0.30f);
			for (int py = 0; py < size; py++)
				for (int px = 0; px < size; px++)
				{
					float x = data.MinX + (px + 0.5f) / size * span, z = data.MinZ + (py + 0.5f) / size * span;
					int kind = scene.Call("terrain_kind_at", new Vector2(x, z)).AsInt32();
					Color col;
					if (kind == -4) col = seaColor;
					else if (kind == -2) col = water;
					else if (kind == -3) col = rock;
					else
					{
						float d = scene.Call("path_distance_at", new Vector2(x, z)).AsSingle();
						col = kind >= 0 ? forest.Lerp(colors[kind].AsColor(), 0.55f) : forest;
						if (d < 6f) col = col.Lerp(trail, 0.85f);
					}
					// ombrage du relief et courbes de niveau
					float h = data.HeightAt(x, z);
					if (kind != -4 && kind != -2)
					{
						float gx = data.HeightAt(x + 2, z) - data.HeightAt(x - 2, z), gz = data.HeightAt(x, z + 2) - data.HeightAt(x, z - 2);
						float shade = Math.Clamp(1f + (-gx - gz) * 0.06f, 0.55f, 1.3f);
						col = new Color(col.R * shade, col.G * shade, col.B * shade);
						if (((h % 10f) + 10f) % 10f < 0.6f) col = col.Darkened(0.12f);
					}
					img.SetPixel(px, py, col);
				}
			// bâtiments et ouvrages : le dessus des enveloppes (ni arbres ni petits objets)
			int Px(float x) => Math.Clamp((int)((x - data.MinX) / span * size), 0, size - 1);
			int Py(float z) => Math.Clamp((int)((z - data.MinZ) / span * size), 0, size - 1);
			foreach (var b in data.Boxes)
			{
				float w = b.Max.X - b.Min.X, d = b.Max.Z - b.Min.Z, tall = b.Max.Y - b.Min.Y;
				if (w * d < 6f || tall < 1.2f) continue;
				var fill = tall > 2.5f ? new Color(0.13f, 0.14f, 0.17f) : new Color(0.30f, 0.30f, 0.33f);
				for (int y = Py(b.Min.Z); y <= Py(b.Max.Z); y++)
					for (int x = Px(b.Min.X); x <= Px(b.Max.X); x++) img.SetPixel(x, y, fill);
			}
			// ponts : tablier de 10 m au-dessus des ravins
			if (info.ContainsKey("bridges"))
				foreach (var v in info["bridges"].AsGodotArray())
				{
					var br = v.AsVector4();
					var deck = new Color(0.62f, 0.40f, 0.22f);
					float len = new Vector2(br.Z - br.X, br.W - br.Y).Length();
					for (float t = 0; t <= len; t += span / size * 0.5f)
						for (float w = -5f; w <= 5f; w += span / size * 0.5f)
						{
							var dir = new Vector2(br.Z - br.X, br.W - br.Y) / len;
							float x = br.X + dir.X * t - dir.Y * w, z = br.Y + dir.Y * t + dir.X * w;
							img.SetPixel(Px(x), Py(z), MathF.Abs(w) > 4.2f ? deck.Darkened(0.35f) : deck);
						}
				}
			string path = ProjectSettings.GlobalizePath(output);
			img.SavePng(path);
			GD.Print($"[WorldExporter] dessin de la carte : {path}");
		}

		private static void ScatterLoot(WorldData data, Random rng, float centerX, float centerZ, float radius, int count)
		{
			for (int i = 0; i < count; i++)
			{
				float a = (float)(rng.NextDouble() * Math.PI * 2), r = MathF.Sqrt((float)rng.NextDouble()) * radius;
				float x = centerX + MathF.Cos(a) * r, z = centerZ + MathF.Sin(a) * r;
				if (x < data.MinX + 4 || x > data.MaxX - 4 || z < data.MinZ + 4 || z > data.MaxZ - 4) continue;
				// pas sur une pente raide
				float slope = MathF.Abs(data.HeightAt(x + 2, z) - data.HeightAt(x - 2, z)) / 4f + MathF.Abs(data.HeightAt(x, z + 2) - data.HeightAt(x, z - 2)) / 4f;
				if (slope > 0.6f) continue;
				bool inside = false;
				foreach (var b in data.Boxes)
					if (x > b.Min.X - 0.5f && x < b.Max.X + 0.5f && z > b.Min.Z - 0.5f && z < b.Max.Z + 0.5f && b.Max.Y > data.HeightAt(x, z) + 0.3f) { inside = true; break; }
				if (inside) continue;
				data.LootSpawns.Add(new LootSpawn { Pos = new Vec3(x, data.HeightAt(x, z), z), ItemId = ItemIds.None, Count = 0 });
			}
		}
	}
}
