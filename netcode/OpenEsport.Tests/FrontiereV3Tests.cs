using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenEsport.Core;
using Xunit;
using Xunit.Abstractions;

namespace OpenEsport.Tests
{
	/// <summary>
	/// Frontière V3 telle que l'exporte Godot (assets/maps/frontierev3.world) : un vrai serveur battle royale et un client réseau sur 127.0.0.1 —
	/// largage, déplacement, collisions des bâtiments, butin, ravins, zone qui se referme sur des endroits praticables.
	/// </summary>
	[Collection("Network")]
	public class FrontiereV3Tests
	{
		private readonly ITestOutputHelper _out;
		public FrontiereV3Tests(ITestOutputHelper output) { _out = output; }

		private static WorldData LoadV3()
		{
			for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
			{
				string path = Path.Combine(dir.FullName, "assets", "maps", "frontierev3.world");
				if (File.Exists(path)) return WorldData.LoadFile(path);
			}
			return null;
		}

		[Fact]
		public void The_Exported_Map_Has_Its_Relief_Ravines_Loot_And_Playable_Areas()
		{
			var w = LoadV3();
			if (w == null) return;
			Assert.Equal(-600f, w.MinX); Assert.Equal(600f, w.MaxX);
			Assert.True(w.LootSpawns.Count > 800, $"butin : {w.LootSpawns.Count}");
			Assert.True(w.LootSpawns.Count(l => l.IsChest) > 100);
			Assert.True(w.Boxes.Count > 4000, $"obstacles : {w.Boxes.Count}");      // bâtiments, arbres et couverts des liaisons (caisses, rochers, plateformes, abris)
			var floor = w.PointsOf(MapPointKind.DeathFloor).Single().Pos.Y;
			Assert.True(w.HeightAt(0, -470) > floor);                       // le Massif et le chemin nord : on y marche
			Assert.True(w.HeightAt(20, 380) < floor, $"ravin sud : {w.HeightAt(20, 380)}");  // sous le pont sud : le ravin
			Assert.True(w.HeightAt(590, 590) < floor);                      // coin de la carte : la mer
			Assert.True(w.PointsOf(MapPointKind.PlayArea).Count() >= 10);
			// tout le butin est au-dessus du sol mortel, dans la carte
			Assert.All(w.LootSpawns, l => Assert.True(l.Pos.Y > floor && MathF.Abs(l.Pos.X) < 600 && MathF.Abs(l.Pos.Z) < 600));
		}

		[Fact]
		public void The_Game_Asks_The_Server_Which_Map_It_Runs_Before_Loading_It()
		{
			string path = null;
			for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null && path == null; dir = dir.Parent)
				if (File.Exists(Path.Combine(dir.FullName, "assets", "maps", "frontierev3.world"))) path = Path.Combine(dir.FullName, "assets", "maps", "frontierev3.world");
			if (path == null) return;
			using var rig = new Rig(o => { o.WorldPath = path; o.Royale = true; o.MinPlayers = 1; }, WorldData.LoadFile(path));
			Assert.Equal("frontierev3", ServerMapQuery.Ask("127.0.0.1", rig.Port, 3000));
			Assert.Equal("res://scenes/maps/FrontiereV3.tscn", Maps.Resolve(ServerMapQuery.Ask("127.0.0.1", rig.Port, 3000), GameMode.BattleRoyale).Scene);
			Assert.Null(ServerMapQuery.Ask("127.0.0.1", 1, 300));               // pas de serveur : carte par défaut du mode
		}

		[Fact]
		public void The_Zone_Always_Closes_On_Playable_Ground()
		{
			var w = LoadV3();
			if (w == null) return;
			var areas = w.PointsOf(MapPointKind.PlayArea).ToList();
			bool Ok(float x, float z, float r) => areas.Any(a => { float dx = x - a.Pos.X, dz = z - a.Pos.Z, reach = a.Radius + 0.5f * r; return dx * dx + dz * dz <= reach * reach; });
			int bad = 0;
			for (int seed = 1; seed <= 40; seed++)
			{
				var zone = new ZoneRunner(ZonePresets.Apex(), w.MinX, w.MaxX, w.MinZ, w.MaxZ, seed, 60) { Allowed = Ok };
				zone.Start();
				for (int step = 0; step < 4000 && zone.Phase != ZonePhase.Collapsed; step++)
				{
					zone.Update(1f);
					zone.NextCircle(out float x, out float z, out float r);
					if (zone.Changed && r > 0f && !Ok(x, z, r)) bad++;
				}
				zone.CurrentCircle(out float fx, out float fz, out _);
				float floor = w.PointsOf(MapPointKind.DeathFloor).Single().Pos.Y;
				if (w.HeightAt(fx, fz) < floor) bad++;
			}
			Assert.Equal(0, bad);
		}

		[Fact]
		public void Drop_Walk_Collide_Loot_And_Fall_Into_A_Ravine_On_Frontier_V3()
		{
			var w = LoadV3();
			if (w == null) return;
			using var rig = new Rig(o => { o.Royale = true; o.MinPlayers = 1; o.LobbyCountdown = 0.3f; o.FillBots = true; o.Match.MaxPlayers = 8; o.EndLinger = 100f; }, w);
			var a = rig.Connect("Testeur");
			Assert.True(rig.WaitPlaying(a));
			Assert.True(rig.WaitUntil(() => rig.Server.GetPlayer(a.C.PlayerId)?.State.Stance == Stance.Plane, 5), "dans l'avion");
			_out.WriteLine($"butin posé au départ : {rig.Server.LootCount}");
			Assert.True(rig.Server.LootCount > 200);

			// 1) largage : on saute dès que possible, on plonge vers le sol, on se pose vivant sur le relief ou un toit
			var me = rig.Server.GetPlayer(a.C.PlayerId);
			// piqué vers le Massif central (au centre de la carte)
			a.Driver = b => { b.Buttons = Buttons.Jump; b.Forward = 1f; b.Pitch = -1.2f; b.Yaw = MathF.Atan2(me.State.Pos.X, me.State.Pos.Z); return true; };
			Assert.True(rig.WaitUntil(() => { rig.Run(0.25); return me.State.Stance != Stance.Plane && me.State.Stance != Stance.Diving && me.State.OnGround; }, 90), $"atterrissage : {me.State.Stance} {me.State.Pos}");
			a.Driver = null; a.Buttons = Buttons.None; a.Forward = 0; a.Pitch = 0;
			_out.WriteLine($"posé en {me.State.Pos} (sol {w.HeightAt(me.State.Pos.X, me.State.Pos.Z):F1})");
			Assert.True(me.Alive);
			Assert.True(me.State.Pos.Y >= w.HeightAt(me.State.Pos.X, me.State.Pos.Z) - 0.5f);
			Assert.True(MathF.Abs(me.State.Pos.X) < 500 && MathF.Abs(me.State.Pos.Z) < 500, "posé sur l'île");

			// 2) déplacement et collisions : on court droit dans un mur de bâtiment, on ne le traverse pas
			var wall = w.Boxes.Where(bx => bx.Max.X - bx.Min.X > 6 && bx.Max.Z - bx.Min.Z > 6 && bx.Max.Y - bx.Min.Y > 3.5f
					&& MathF.Abs(bx.Min.Y - w.HeightAt((bx.Min.X + bx.Max.X) / 2, (bx.Min.Z + bx.Max.Z) / 2)) < 1.5f)
				.Select(bx => (bx, start: new Vec3(bx.Min.X - 4f, 0, (bx.Min.Z + bx.Max.Z) / 2)))
				.First(t => !w.Boxes.Any(o => t.start.X > o.Min.X - 1 && t.start.X < o.Max.X + 1 && t.start.Z > o.Min.Z - 1 && t.start.Z < o.Max.Z + 1));
			var startPos = new Vec3(wall.start.X, w.HeightAt(wall.start.X, wall.start.Z) + 0.1f, wall.start.Z);
			rig.Teleport(a, startPos);
			a.Yaw = MathF.Atan2(-1f, 0f);           // vers +X
			a.Forward = 1f; rig.Run(3.0); a.Forward = 0f;
			_out.WriteLine($"mur x={wall.bx.Min.X:F1} : arrêté en x={me.State.Pos.X:F2}");
			Assert.True(me.State.Pos.X > startPos.X + 1f, "on avance");
			Assert.True(me.State.Pos.X < wall.bx.Min.X + 0.05f || me.State.Pos.Y > wall.bx.Max.Y - 0.2f, "le mur arrête le joueur");

			// 3) butin : un objet posé par la carte, ramassé
			var samples = new List<InterpolatedEntity>();
			var groundLoot = w.LootSpawns.Where(l => !l.IsChest && l.Pos.Y > 0).OrderBy(l => MathF.Abs(l.Pos.X) + MathF.Abs(l.Pos.Z)).First();
			rig.Teleport(a, new Vec3(groundLoot.Pos.X, groundLoot.Pos.Y + 0.1f, groundLoot.Pos.Z + 1.5f));
			rig.OnServer(() => rig.Server.SpawnLootAt(LootItem.Of(ItemIds.Ak), new Vec3(groundLoot.Pos.X, w.HeightAt(groundLoot.Pos.X, groundLoot.Pos.Z), groundLoot.Pos.Z)));
			rig.Run(1.0);
			a.Yaw = 0f; a.Pitch = -0.7f;            // face à l'objet (vers -Z), le regard vers le sol
			int before = 0; rig.OnServer(() => before = rig.Server.LootCount);
			a.Buttons = Buttons.Interact; rig.Run(0.15); a.Buttons = Buttons.None;
			// l'AK, ou l'objet de la carte posé au même endroit : un objet quitte le sol et arrive dans l'inventaire
			Assert.True(rig.WaitUntil(() => { int now = 0; rig.OnServer(() => now = rig.Server.LootCount); return now < before; }, 3), "un objet est ramassé");
			Assert.True(a.C.Inventory.Weapons.Any(x => x != null) || a.C.Inventory.Items.Count > 0 || a.C.Inventory.ShieldTier > 0 || a.C.Inventory.BackpackLevel > 0, "inventaire rempli");

			// 4) ravin : tomber sous le pont sud élimine
			rig.Teleport(a, new Vec3(20, w.HeightAt(20, 380) + 0.1f, 380));
			rig.Run(1.0);
			Assert.False(me.Alive, "chute dans le ravin");
			Assert.Contains(a.Events, e => e.Type == EventType.KillFeed && e.B == a.C.PlayerId && e.C == 251);
		}

		[Fact]
		public void A_Player_Standing_On_A_Mountain_Is_Moved_Back_To_Playable_Ground()
		{
			var w = LoadV3();
			if (w == null) return;
			Vec3 m = default;
			for (float z = -300; z <= 300 && m.Equals(default(Vec3)); z += 6)
				for (float x = -300; x <= 300; x += 6)
					if (w.IsForbidden(x, z, true) && w.HeightAt(x, z) > 20f) { m = new Vec3(x, w.HeightAt(x, z) + 0.1f, z); break; }
			using var rig = new Rig(o => { o.Royale = true; o.MinPlayers = 1; o.LobbyCountdown = 0.3f; o.FillBots = false; o.EndLinger = 100f; o.Dropship = false; }, w);
			var a = rig.Connect("Grimpeur");
			Assert.True(rig.WaitPlaying(a));
			rig.Run(0.5);
			var me = rig.Server.GetPlayer(a.C.PlayerId);
			rig.Teleport(a, m);
			rig.Run(2.0);
			Assert.True(me.Alive);
			Assert.False(w.IsForbidden(me.State.Pos.X, me.State.Pos.Z, true), $"toujours sur la montagne : {me.State.Pos}");
			Assert.True(new Vec3(me.State.Pos.X - m.X, 0, me.State.Pos.Z - m.Z).Length() < 320f);
		}
	}
}
