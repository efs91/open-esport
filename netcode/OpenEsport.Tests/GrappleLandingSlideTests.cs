using System;
using OpenEsport.Core;
using Xunit;
using Xunit.Abstractions;

namespace OpenEsport.Tests
{
	/// <summary>Grappin : à l'atterrissage d'un saut lancé par la corde, on enchaîne par une glissade (sprint + accroupi), élan gardé.</summary>
	public class GrappleLandingSlideTests
	{
		private readonly ITestOutputHelper _out;
		public GrappleLandingSlideTests(ITestOutputHelper output) { _out = output; }

		private static PlayerState Launched(IWorld world)
		{
			var s = PlayerMovement.Spawn(new Vec3(0, 0, 0), world);
			s.Pos = new Vec3(0, s.Pos.Y + 4f, 0);
			s.OnGround = false;
			s.Launched = true;
			s.Legend = (byte)LegendId.Tether;
			s.Vel = new Vec3(0, -2f, -16f);        // lâché de la corde : élan vers l'avant (-Z), en descente
			return s;
		}

		[Theory]
		[InlineData(0, false)]    // accroupi tenu pendant le vol, sans sprint
		[InlineData(12, false)]   // accroupi pressé 0,2 s après s'être posé, sans sprint
		[InlineData(0, true)]     // sprint + accroupi
		public void Landing_From_A_Grapple_Launch_Chains_Into_A_Slide(int crouchTicksAfterLanding, bool sprint)
		{
			var world = new StaticWorld(WorldData.CreateFlat(200));
			var s = Launched(world);
			int landedAt = -1;
			float landSpeed = 0f;
			bool slid = false;
			for (int i = 0; i < 60 * 4; i++)
			{
				bool crouch = crouchTicksAfterLanding == 0 || (landedAt >= 0 && i - landedAt >= crouchTicksAfterLanding);
				var b = (crouch ? Buttons.Crouch : Buttons.None) | (sprint ? Buttons.Sprint : Buttons.None);
				var inp = PlayerInput.Create((ushort)i, 1f, 0f, b, 0, 0f, 0f, 0);
				bool before = s.OnGround;
				PlayerMovement.Step(ref s, inp, world, 1f / 60f);
				if (landedAt < 0 && s.OnGround && !before) { landedAt = i; landSpeed = new Vec3(s.Vel.X, 0, s.Vel.Z).Length(); }
				if (landedAt >= 0 && s.Stance == Stance.Sliding) { slid = true; break; }
			}
			_out.WriteLine($"atterri à {landSpeed:F1} m/s, posture {s.Stance}, glissade {s.SlideSpeed:F1} m/s (sprint {Sim.BaseSpeed * Sim.SprintMultiplier:F1})");
			Assert.True(landedAt >= 0);
			Assert.True(slid, "glissade enchaînée");
			Assert.True(s.SlideSpeed > Sim.BaseSpeed * Sim.SprintMultiplier, $"l'élan du grappin passe dans la glissade : {s.SlideSpeed:F1}");
			// sans sprint, la glissade d'élan s'arrête d'elle-même une fois revenue à la vitesse de course
			for (int i = 0; i < 60 * 6 && s.Stance == Stance.Sliding; i++)
				PlayerMovement.Step(ref s, PlayerInput.Create((ushort)(500 + i), 1f, 0f, Buttons.Crouch | (sprint ? Buttons.Sprint : Buttons.None), 0, 0f, 0f, 0), world, 1f / 60f);
			Assert.NotEqual(Stance.Sliding, s.Stance);
		}

		[Fact]
		public void Crouching_At_Running_Speed_Without_Sprint_Does_Not_Slide()
		{
			var world = new StaticWorld(WorldData.CreateFlat(200));
			var s = PlayerMovement.Spawn(new Vec3(0, 0, 0), world);
			for (int i = 0; i < 120; i++) PlayerMovement.Step(ref s, PlayerInput.Create((ushort)i, 1f, 0f, Buttons.None, 0, 0f, 0f, 0), world, 1f / 60f);
			for (int i = 0; i < 30; i++) PlayerMovement.Step(ref s, PlayerInput.Create((ushort)(200 + i), 1f, 0f, Buttons.Crouch, 0, 0f, 0f, 0), world, 1f / 60f);
			Assert.Equal(Stance.Crouching, s.Stance);
		}
	}
}
