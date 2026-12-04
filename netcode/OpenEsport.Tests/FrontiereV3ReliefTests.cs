using System;
using System.IO;
using System.Linq;
using OpenEsport.Core;
using Xunit;
using Xunit.Abstractions;

namespace OpenEsport.Tests
{
	/// <summary>Frontière V3 : montagnes interdites (grappin, chute libre, pose), arbres où le grappin accroche.</summary>
	public class FrontiereV3ReliefTests
	{
		private readonly ITestOutputHelper _out;
		public FrontiereV3ReliefTests(ITestOutputHelper output) { _out = output; }

		private static WorldData LoadV3()
		{
			for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
			{
				string path = Path.Combine(dir.FullName, "assets", "maps", "frontierev3.world");
				if (File.Exists(path)) return WorldData.LoadFile(path);
			}
			return null;
		}

		/// <summary>Un point de montagne (interdit) à moins de <paramref name="reach"/> m d'un sol praticable.</summary>
		private static Vec3 MountainNearEdge(WorldData w, float reach)
		{
			for (float z = -300; z <= 300; z += 6)
				for (float x = -300; x <= 300; x += 6)
					if (w.IsForbidden(x, z, true) && w.NearestAllowed(x, z, out float ax, out float az) && MathF.Sqrt((ax - x) * (ax - x) + (az - z) * (az - z)) is > 12f and < 40f && reach > 0)
						return new Vec3(x, w.HeightAt(x, z), z);
			throw new InvalidOperationException("pas de montagne");
		}

		[Fact]
		public void Mountains_Are_Forbidden_But_Never_Where_Players_Play()
		{
			var w = LoadV3();
			if (w == null) return;
			Assert.NotNull(w.Forbidden);
			Assert.True(w.IsForbidden(-560, 0, true), "massif de bordure");
			Assert.All(w.LootSpawns, l => Assert.False(w.IsForbidden(l.Pos.X, l.Pos.Z, true) && l.Pos.Y < w.HeightAt(l.Pos.X, l.Pos.Z) + 1f, $"butin sur la montagne : {l.Pos}"));
			Assert.All(w.PointsOf(MapPointKind.PlayArea), p => Assert.False(w.IsForbidden(p.Pos.X, p.Pos.Z), $"zone de jeu sur la montagne : {p.Pos}"));
			var m = MountainNearEdge(w, 40);
			Assert.True(w.NearestAllowed(m.X, m.Z, out float ax, out float az));
			Assert.False(w.IsForbidden(ax, az));
			Assert.True(w.HeightAt(ax, az) > -15f, "replacé hors du ravin");
			// rechargé à l'identique (format 11)
			var copy = new MemoryStream(); w.Save(copy); copy.Position = 0;
			var back = WorldData.Load(copy);
			Assert.Equal(w.Checksum(), back.Checksum());
			Assert.Equal(w.HookBoxes.Count, back.HookBoxes.Count);
		}

		[Fact]
		public void The_Grapple_Catches_Trees_But_Bullets_And_Players_Pass_Through_Their_Foliage()
		{
			var w = LoadV3();
			if (w == null) return;
			var world = new StaticWorld(w);
			Assert.True(w.HookBoxes.Count > 100, $"arbres : {w.HookBoxes.Count}");
			int caught = 0;
			foreach (var tree in w.HookBoxes.Take(40))
			{
				var target = (tree.Min + tree.Max) * 0.5f;
				var from = new Vec3(target.X - 15f, target.Y, target.Z);
				var dir = (target - from).Normalized();
				if (world.Raycast(from, dir, 15f, out _)) continue;                 // un mur ou du relief entre les deux : sans intérêt ici
				Assert.True(world.HookRaycast(from, dir, 15f, out float d), $"arbre {target}");
				Assert.True(d < 15f);
				caught++;
			}
			Assert.True(caught > 10, $"arbres visés : {caught}");
		}

		[Fact]
		public void The_Grapple_Does_Not_Catch_A_Mountain()
		{
			var w = LoadV3();
			if (w == null) return;
			var world = new StaticWorld(w);
			var m = MountainNearEdge(w, 40);
			var s = new PlayerState { Pos = new Vec3(m.X, m.Y + 12f, m.Z), Legend = (byte)LegendId.Tether, GrapplePhase = GrapplePhase.Flying,
				GrappleAt = new Vec3(m.X, m.Y + 6f, m.Z), GrappleDir = new Vec3(0, -1, 0) };
			var inp = new PlayerInput();
			for (int i = 0; i < 30 && s.GrapplePhase == GrapplePhase.Flying; i++) LegendSim.StepHook(ref s, inp, world, 1f / 60f);
			Assert.NotEqual(GrapplePhase.Attached, s.GrapplePhase);
		}

		[Fact]
		public void Diving_Over_A_Mountain_Pushes_Toward_Playable_Ground()
		{
			var w = LoadV3();
			if (w == null) return;
			var world = new StaticWorld(w);
			var m = MountainNearEdge(w, 40);
			var s = new PlayerState { Pos = new Vec3(m.X, m.Y + 40f, m.Z), Stance = Stance.Diving };
			var inp = new PlayerInput();
			for (int i = 0; i < 60 * 20 && s.Stance == Stance.Diving; i++) PlayerMovement.Step(ref s, inp, world, 1f / 60f);
			Assert.NotEqual(Stance.Diving, s.Stance);
			Assert.False(w.IsForbidden(s.Pos.X, s.Pos.Z, true), $"posé en {s.Pos}");
		}
	}
}
