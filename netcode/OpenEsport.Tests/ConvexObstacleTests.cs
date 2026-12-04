using System;
using System.IO;
using OpenEsport.Core;
using Xunit;

namespace OpenEsport.Tests
{
	public class ConvexObstacleTests
	{
		private static WorldData Pyramid()
		{
			var data = WorldData.CreateFlat(30, 0);
			data.Boxes.Add(new Aabb(new Vec3(-2, 0, -2), new Vec3(2, 2, 2)));
			float n = MathF.Sqrt(.5f);
			data.Convexes.Add(new ConvexObstacle { BoxIndex = 0, Planes = new[] {
				new ConvexObstacle.Plane(new Vec3(0,-1,0), 0),
				new ConvexObstacle.Plane(new Vec3(n,n,0), 2*n), new ConvexObstacle.Plane(new Vec3(-n,n,0), 2*n),
				new ConvexObstacle.Plane(new Vec3(0,n,n), 2*n), new ConvexObstacle.Plane(new Vec3(0,n,-n), 2*n) } });
			return data;
		}

		[Fact]
		public void Shots_Pass_Through_Empty_Box_Corners_And_Hit_The_Sloped_Rock_Face()
		{
			var world = new StaticWorld(Pyramid());
			Assert.False(world.Raycast(new Vec3(1.8f, 1.5f, -5), new Vec3(0,0,1), 10, out _));
			Assert.True(world.Raycast(new Vec3(0,1,-5), new Vec3(0,0,1), 10, out float distance, out int pane, out var normal, out int hull));
			Assert.Equal(4f, distance, 4); Assert.Equal(-1, pane); Assert.Equal(0, hull);
			Assert.InRange(normal.Y, .70f, .71f); Assert.InRange(normal.Z, -.71f, -.70f);
		}

		[Fact]
		public void Player_Uses_The_Actual_Rock_Top_And_Can_Pass_Empty_Corners()
		{
			var world = new StaticWorld(Pyramid());
			Assert.Equal(1.5f, world.GroundAt(.5f, 0, 1.4f, .2f), 4);
			Assert.Equal(0f, world.GroundAt(1.8f, 0, 0, .1f));
			var outside = new Vec3(1.8f, 1f, 1.8f);
			Assert.Equal(outside, world.ResolveObstacles(outside, .2f, 1.8f, .4f));
			var inside = world.ResolveObstacles(new Vec3(0,0,0), .4f, 1.8f, .4f);
			Assert.True(inside.X * inside.X + inside.Z * inside.Z > 1f);
			Assert.Equal(inside, world.ResolveObstacles(inside, .4f, 1.8f, .4f));
		}

		[Fact]
		public void Navigation_Keeps_Empty_Corners_Open_In_Both_Navigation_Modes()
		{
			var data = Pyramid();
			Assert.True(new NavGrid(data).Walkable(1.5f, 1.5f));
			var nav = new LayeredNav(data);
			Assert.True(nav.LineClear(new Vec3(1.5f,0,1.5f), new Vec3(3.5f,0,1.5f)));
		}

		[Fact]
		public void Map_Roundtrip_Preserves_Shapes_And_Checksum_Detects_A_Changed_Plane()
		{
			var data = Pyramid();
			using var bytes = new MemoryStream(); data.Save(bytes); bytes.Position = 0;
			var copy = WorldData.Load(bytes);
			Assert.Single(copy.Convexes); Assert.Equal(data.Checksum(), copy.Checksum());
			Assert.True(new StaticWorld(copy).Raycast(new Vec3(0,1,-5), new Vec3(0,0,1), 10, out float distance));
			Assert.Equal(4f, distance, 4);
			copy.Convexes[0].Planes[0].Distance += .1f;
			Assert.NotEqual(data.Checksum(), copy.Checksum());
		}
	}
}
