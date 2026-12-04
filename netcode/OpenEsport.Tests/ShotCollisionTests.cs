using System;
using System.Collections.Generic;
using OpenEsport.Core;
using Openesport.Online;
using Xunit;

namespace OpenEsport.Tests
{
	public class ShotCollisionTests
	{
		private static ShotCollision Scene()
		{
			var data = WorldData.CreateFlat(100, 0);
			data.Panes.Add(new Aabb(new Vec3(-2, .55f, -3.04f), new Vec3(2, 2.35f, -2.96f)));
			data.Boxes.Add(new Aabb(new Vec3(-5, 0, -8.2f), new Vec3(5, 5, -8f)));
			return new ShotCollision(new StaticWorld(data));
		}
		private static readonly Vec3 Eye = new Vec3(0, 1.5f, 0), Forward = new Vec3(0, 0, -1);

		[Fact]
		public void Intact_Glass_Stops_The_Trace_Broken_Glass_Passes_And_Repair_Stops_Again()
		{
			var scene = Scene();
			Assert.True(scene.Raycast(Eye, Forward, 20, out var hit));
			Assert.Equal(ShotSurface.Glass, hit.Surface); Assert.Equal(2.96f, hit.Distance, 3);
			scene.World.SetWindow(0, WindowState.New.Hit(100));
			Assert.False(scene.SurfaceExists(hit.Surface, hit.SurfaceId));
			Assert.True(scene.Raycast(Eye, Forward, 20, out hit));
			Assert.Equal(ShotSurface.Wall, hit.Surface); Assert.Equal(8f, hit.Distance, 3);
			scene.World.SetWindow(0, WindowState.New.RestoreOrReinforce());
			Assert.True(scene.Raycast(Eye, Forward, 20, out hit));
			Assert.Equal(ShotSurface.Glass, hit.Surface); Assert.Equal(2.92f, hit.Distance, 3);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void Dome_Stops_Bullets_Entering_And_Leaving_And_Its_Removal_Restores_The_Trail(bool inside)
		{
			var scene = Scene();
			var dome = new GadgetInfo { Id = 7, Kind = GadgetKind.Dome, Pos = new Vec3(0, 0, -5), Radius = 3f };
			scene.Gadgets = new[] { dome };
			var origin = inside ? new Vec3(0, 1.5f, -5) : Eye;
			Assert.True(scene.Raycast(origin, Forward, 20, out var hit));
			Assert.Equal(ShotSurface.Shield, hit.Surface); Assert.Equal(7, hit.SurfaceId);
			Assert.True(hit.Normal.Dot(Forward) < 0); Assert.True(scene.SurfaceExists(hit.Surface, hit.SurfaceId));
			scene.Gadgets = Array.Empty<GadgetInfo>();
			Assert.False(scene.SurfaceExists(hit.Surface, hit.SurfaceId));
			Assert.True(scene.Raycast(origin, Forward, 20, out hit));
			Assert.Equal(inside ? ShotSurface.Wall : ShotSurface.Glass, hit.Surface);
		}

		[Fact]
		public void Closest_Surface_Wins_And_A_Dome_Does_Not_Block_Below_Its_Base()
		{
			var scene = Scene();
			// Entrée du dôme derrière le mur, et non devant la vitre.
			scene.Gadgets = new[] { new GadgetInfo { Id = 9, Kind = GadgetKind.Dome, Pos = new Vec3(0, 0, -20), Radius = 3 } };
			Assert.True(scene.Raycast(Eye, Forward, 30, out var hit)); Assert.Equal(ShotSurface.Glass, hit.Surface);
			scene.World.SetWindow(0, default);
			Assert.True(scene.Raycast(Eye, Forward, 30, out hit)); Assert.Equal(ShotSurface.Wall, hit.Surface);
			var elevated = new GadgetInfo { Id = 10, Kind = GadgetKind.Dome, Pos = new Vec3(0, 5, -5), Radius = 6 };
			scene.Gadgets = new[] { elevated };
			Assert.True(scene.Raycast(Eye, Forward, 30, out hit)); Assert.Equal(ShotSurface.Wall, hit.Surface);
		}

		[Fact]
		public void Solace_Wall_Uses_Its_Rectangle_And_An_Empty_Segment_Has_No_Impact()
		{
			var scene = Scene();
			scene.Gadgets = new[] { new GadgetInfo { Id = 11, Kind = GadgetKind.ReviveWall, Pos = new Vec3(0, 0, -2), Pos2 = new Vec3(0, 0, 1) } };
			Assert.True(scene.Raycast(Eye, Forward, 20, out var hit));
			Assert.Equal(ShotSurface.Shield, hit.Surface); Assert.Equal(2f, hit.Distance, 3);
			Assert.False(scene.Raycast(Eye, Forward, 0, out _));
			Assert.True(scene.Raycast(new Vec3(3, 1.5f, 0), Forward, 20, out hit));
			Assert.Equal(ShotSurface.Wall, hit.Surface);
		}
	}
}
